using System.Diagnostics;
using System.Runtime.InteropServices;
namespace Mtc.Engine;

/// On Windows, gives the program's output window this app's icon and title.
static partial class WindowDress
{
    delegate bool EnumProc(nint h, nint l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, nint l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowTextW(nint h, string s);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint h, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll")] static extern nint SendMessageTimeoutW(nint h, uint m, nint w, nint l, uint flags, uint ms, out nint r);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern uint ExtractIconExW(string f, int i, out nint big, out nint small, uint n);

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int a, ref int v, int n);

    public static async Task FollowAsync(Process p, string name, string work, string iconFile)
    {
        if (!OperatingSystem.IsWindows()) return;
        ExtractIconExW(iconFile, 0, out var big, out var small, 1);
        int pid = p.Id; nint done = 0;
        while (true)
        {
            try { if (p.HasExited) return; } catch (InvalidOperationException) { return; }
            // Touching the window while the emulator starts can freeze it, so wait until DOS is up.
            if (!File.Exists(Path.Combine(work, "READY.TXT"))) { await Task.Delay(15); continue; }
            nint w = 0; EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var q); if (q == pid && IsWindowVisible(h)) { w = h; return false; } return true; }, 0);
            if (w != 0)
            {
                if (w != done) { SendMessageTimeoutW(w, 0x80, 1, big, 2, 500, out _); SendMessageTimeoutW(w, 0x80, 0, small, 2, 500, out _); int dark = 1; DwmSetWindowAttribute(w, 20, ref dark, 4); SetForegroundWindow(w); done = w; }
                var want = File.Exists(Path.Combine(work, "HELD.TXT")) ? name + " - finished, press any key to return" : name;
                var sb = new System.Text.StringBuilder(300); GetWindowTextW(w, sb, 300); if (sb.ToString() != want) SetWindowTextW(w, want);
            }
            await Task.Delay(done == 0 ? 15 : 120);
        }
    }
}
