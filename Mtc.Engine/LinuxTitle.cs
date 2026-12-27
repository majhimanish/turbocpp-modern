using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace Mtc.Engine;

/// On Linux (X11 or XWayland), keeps the program window's title clean.
/// It runs as a small separate process, because X11 ends a process if a window vanishes mid-call.
public static class LinuxTitle
{
    const string X = "libX11.so.6";
    [DllImport(X)] static extern nint XOpenDisplay(nint name);
    [DllImport(X)] static extern nint XDefaultRootWindow(nint d);
    [DllImport(X)] static extern int XQueryTree(nint d, nint w, out nint root, out nint parent, out nint kids, out uint n);
    [DllImport(X)] static extern int XFree(nint p);
    [DllImport(X)] static extern int XFlush(nint d);
    [DllImport(X)] static extern nint XInternAtom(nint d, string name, bool only);
    [DllImport(X)] static extern int XGetWindowProperty(nint d, nint w, nint prop, nint off, nint len, bool del, nint req, out nint type, out int fmt, out nint n, out nint left, out nint data);
    [DllImport(X)] static extern int XChangeProperty(nint d, nint w, nint prop, nint type, int fmt, int mode, byte[] data, int n);

    internal static void Follow(Process p, string name, string work)
    {
        var tool = Path.Combine(AppContext.BaseDirectory, "mtc"); if (!File.Exists(tool)) return;
        var si = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in new[] { "window-title", p.Id.ToString(), name, work }) si.ArgumentList.Add(a);
        try { Process.Start(si)?.Dispose(); } catch (System.ComponentModel.Win32Exception) { }
    }

    public static void Run(int pid, string name, string work)
    {
        nint d; try { d = XOpenDisplay(0); } catch (DllNotFoundException) { return; }
        if (d == 0) return;
        nint pidAtom = XInternAtom(d, "_NET_WM_PID", false), title = XInternAtom(d, "_NET_WM_NAME", false), utf8 = XInternAtom(d, "UTF8_STRING", false), found = 0;
        byte[] Get(nint w, nint prop)
        {
            if (XGetWindowProperty(d, w, prop, 0, 256, false, 0, out _, out int fmt, out nint n, out _, out nint data) != 0 || data == 0) return [];
            var b = new byte[(int)n * (fmt == 32 ? nint.Size : Math.Max(1, fmt / 8))]; Marshal.Copy(data, b, 0, b.Length); XFree(data); return b;
        }
        nint Find(nint w, int depth)
        {
            if (Get(w, pidAtom) is { Length: >= 4 } b && BitConverter.ToInt32(b) == pid && Get(w, title).Length > 0) return w;
            if (depth == 0 || XQueryTree(d, w, out _, out _, out nint kids, out uint n) == 0 || kids == 0) return 0;
            var list = new nint[n]; Marshal.Copy(kids, list, 0, (int)n); XFree(kids);
            foreach (var k in list) if (Find(k, depth - 1) is var hit and not 0) return hit;
            return 0;
        }
        while (Directory.Exists($"/proc/{pid}"))
        {
            if (File.Exists(Path.Combine(work, "READY.TXT")) && (found != 0 || (found = Find(XDefaultRootWindow(d), 3)) != 0))
            {
                var want = Encoding.UTF8.GetBytes(File.Exists(Path.Combine(work, "HELD.TXT")) ? name + " - finished, press any key to return" : name);
                if (!Get(found, title).AsSpan().SequenceEqual(want)) { XChangeProperty(d, found, title, utf8, 8, 0, want, want.Length); XChangeProperty(d, found, 39, utf8, 8, 0, want, want.Length); XFlush(d); }
            }
            Thread.Sleep(found == 0 ? 40 : 120);
        }
    }
}
