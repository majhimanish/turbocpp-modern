using System.Runtime.InteropServices;
namespace Mtc.Engine;

/// On Windows, keeps a private copy of DOSBox-X that carries this app's icon, so the
/// taskbar matches the editor. The installed DOSBox-X is never changed.
static class Player
{
    delegate bool EnumRes(nint m, nint type, nint name, nint l);
    delegate bool EnumLang(nint m, nint type, nint name, ushort lang, nint l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint LoadLibraryExW(string f, nint h, uint fl);
    [DllImport("kernel32.dll")] static extern bool FreeLibrary(nint m);
    [DllImport("kernel32.dll")] static extern bool EnumResourceNamesW(nint m, nint type, EnumRes f, nint l);
    [DllImport("kernel32.dll")] static extern bool EnumResourceLanguagesW(nint m, nint type, nint name, EnumLang f, nint l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern nint BeginUpdateResourceW(string f, bool del);
    [DllImport("kernel32.dll")] static extern bool UpdateResourceW(nint u, nint type, nint name, ushort lang, byte[] d, int n);
    [DllImport("kernel32.dll")] static extern bool EndUpdateResourceW(nint u, bool discard);

    public static string? Prepare(string? emulator, string home, Stream icon)
    {
        if (!OperatingSystem.IsWindows() || emulator == null) return emulator;
        try
        {
            var dir = Path.Combine(home, "player"); var exe = Path.Combine(dir, "Modern Turbo C++ Program.exe"); var mark = Path.Combine(dir, "source.txt");
            var src = new FileInfo(emulator); var sig = $"v3|{src.FullName}|{src.Length}|{src.LastWriteTimeUtc:O}";
            if (File.Exists(exe) && File.Exists(mark) && File.ReadAllText(mark) == sig) return exe;
            Directory.CreateDirectory(dir); var tmp = exe + ".new"; File.Copy(emulator, tmp, true); File.SetAttributes(tmp, FileAttributes.Normal);
            var ms = new MemoryStream(); icon.CopyTo(ms); var ico = ms.ToArray(); int n = BitConverter.ToUInt16(ico, 4);
            var names = new List<(nint Id, string? S, ushort Lang)>(); var mod = LoadLibraryExW(tmp, 0, 2); if (mod == 0) return emulator;
            EnumResourceNamesW(mod, 14, (m, t, name, _) => { string? s = name >> 16 == 0 ? null : Marshal.PtrToStringUni(name); EnumResourceLanguagesW(m, t, name, (_, _, _, lang, _) => { names.Add((name, s, lang)); return true; }, 0); return true; }, 0);
            FreeLibrary(mod); if (names.Count == 0) return emulator;
            var up = BeginUpdateResourceW(tmp, false); if (up == 0) return emulator; bool ok = true;
            foreach (var lang in names.Select(x => x.Lang).Distinct())
                for (int i = 0; i < n; i++) { int len = BitConverter.ToInt32(ico, 6 + i * 16 + 8), off = BitConverter.ToInt32(ico, 6 + i * 16 + 12); ok &= UpdateResourceW(up, 3, 900 + i, lang, ico[off..(off + len)], len); }
            var grp = new MemoryStream(); grp.Write(ico, 0, 6); for (int i = 0; i < n; i++) { grp.Write(ico, 6 + i * 16, 12); grp.Write(BitConverter.GetBytes((ushort)(900 + i))); }
            foreach (var x in names) { var p = x.S == null ? x.Id : Marshal.StringToHGlobalUni(x.S); ok &= UpdateResourceW(up, 14, p, x.Lang, grp.ToArray(), (int)grp.Length); if (x.S != null) Marshal.FreeHGlobal(p); }
            if (!EndUpdateResourceW(up, !ok) || !ok) return emulator;
            File.Move(tmp, exe, true); File.WriteAllText(mark, sig); return exe;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return emulator; }
    }
}
