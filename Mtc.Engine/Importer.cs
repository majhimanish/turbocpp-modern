using SharpCompress.Archives;
using SharpCompress.Common;
namespace Mtc.Engine;

/// Sets up Turbo C++ 3.0 from the user's own copy: the install disks (loose, as disk images,
/// or packed in a .7z or .zip) or a folder where it is already installed.
static class Importer
{
    const int MaxFiles = 20000; const long MaxSize = 256L << 20; // far more than Turbo C++ ever needs
    static readonly (string Zip, string Dir)[] Sets =
    [
        ("CMDLINE", "BIN"), ("IDE", "BIN"), ("HELP", "BIN"), ("BIN", "BIN"), ("INCLUDE", "INCLUDE"), ("SLIB", "LIB"), ("MLIB", "LIB"), ("CLIB", "LIB"),
        ("LLIB", "LIB"), ("HLIB", "LIB"), ("XLIB", "LIB"), ("BGI", "BGI"), ("DOC", "DOC"), ("EXAMPLES", "EXAMPLES")
    ];
    static readonly string[] SysHeaders = ["STAT.H", "TIMEB.H", "TYPES.H", "LOCKING.H"];
    static readonly string[] Needed = ["BIN/TCC.EXE", "BIN/TLINK.EXE", "INCLUDE/STDIO.H", "INCLUDE/SYS/STAT.H", "LIB/C0S.OBJ", "LIB/CS.LIB", "LIB/GRAPHICS.LIB", "LIB/EMU.LIB"];

    public static void Run(string source, string tc, CancellationToken ct)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase); long total = 0;
        void Add(string path, byte[] data)
        {
            ct.ThrowIfCancellationRequested(); total += data.Length;
            if (files.Count >= MaxFiles || total > MaxSize) throw new TurboException("That is much larger than Turbo C++ 3.0. Choose only the Turbo C++ file or folder.");
            var ext = Path.GetExtension(path).ToUpperInvariant();
            if (ext is ".IMG" or ".IMA" or ".VFD" or ".FLP" or ".DSK" && data.Length >= 160 * 1024) foreach (var (n, d) in Floppy.Read(data)) files[n] = d;
            else files[path.Replace('\\', '/')] = data;
        }
        if (Directory.Exists(source))
            foreach (var f in Directory.EnumerateFiles(source, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                if (new FileInfo(f).Length > MaxSize) continue;
                Add(Path.GetRelativePath(source, f), File.ReadAllBytes(f));
            }
        else if (File.Exists(source))
        {
            if (Path.GetExtension(source).ToUpperInvariant() is ".IMG" or ".IMA" or ".VFD") throw new TurboException("Turbo C++ 3.0 comes on several disks. Put all the disk images in one folder and choose that folder.");
            foreach (var (n, d) in Unpack(File.ReadAllBytes(source), ct)) Add(n, d);
        }
        else throw new TurboException("File not found: " + source);

        string? At(string end) => files.Keys.FirstOrDefault(k => ("/" + k).EndsWith("/" + end, StringComparison.OrdinalIgnoreCase));
        // A folder can hold the packed download itself.
        if (At("TCC.EXE") == null && At("CMDLINE.CA1") == null)
            foreach (var k in files.Keys.Where(k => k.EndsWith(".7z", StringComparison.OrdinalIgnoreCase) || k.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)).ToList())
                try { foreach (var (n, d) in Unpack(files[k], ct)) Add(n, d); } catch (TurboException) when (files.Count > 1) { }

        var root = Path.GetFullPath(tc) + Path.DirectorySeparatorChar;
        void Put(string rel, byte[] data)
        {
            var target = Path.GetFullPath(Path.Combine(root, rel.ToUpperInvariant()));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!); File.WriteAllBytes(target, data);
        }
        if (At("BIN/TCC.EXE") is { } tcc)
        {
            var cut = tcc.Length - "BIN/TCC.EXE".Length;
            foreach (var (k, d) in files.Where(f => f.Key.Length > cut && f.Key[..cut].Equals(tcc[..cut], StringComparison.OrdinalIgnoreCase)))
                if (k[cut..].Split('/') is [var top, _, ..] && Sets.Any(s => s.Dir.Equals(top, StringComparison.OrdinalIgnoreCase))) Put(k[cut..], d);
        }
        else if (At("CMDLINE.CA1") is { } first)
        {
            var dir = first[..^"CMDLINE.CA1".Length];
            byte[]? Get(string n) => files.TryGetValue(dir + n, out var d) ? d : At(n) is { } k ? files[k] : null;
            foreach (var (zip, to) in Sets)
            {
                var data = Get(zip + ".ZIP") ?? Join(zip, Get); if (data == null) continue;
                foreach (var (n, d) in Unpack(data, ct)) Put(to + "/" + (to == "INCLUDE" && SysHeaders.Contains(n, StringComparer.OrdinalIgnoreCase) ? "SYS/" : "") + n, d);
            }
        }
        else throw new TurboException("Turbo C++ 3.0 was not found there. Choose the .7z or .zip file, a folder with all its disks, or the folder where it is installed.");
        foreach (var need in Needed) if (!File.Exists(Path.Combine(root, need))) throw new TurboException("That copy is incomplete: " + need + " is missing. All the install disks are needed.");
    }

    /// Big archives are split over several disks as .CA1, .CA2...; each part starts with a 4-byte header.
    static byte[]? Join(string name, Func<string, byte[]?> get)
    {
        var all = new MemoryStream(); for (int i = 1; get($"{name}.CA{i}") is { Length: > 4 } part; i++) all.Write(part, 4, part.Length - 4);
        return all.Length == 0 ? null : all.ToArray();
    }

    static List<(string Name, byte[] Data)> Unpack(byte[] data, CancellationToken ct)
    {
        var r = new List<(string, byte[])>(); long total = 0;
        try
        {
            using var a = ArchiveFactory.OpenArchive(new MemoryStream(data), new SharpCompress.Readers.ReaderOptions());
            foreach (var e in a.Entries)
            {
                ct.ThrowIfCancellationRequested(); if (e.IsDirectory || e.Key == null) continue;
                using var s = e.OpenEntryStream(); var m = new MemoryStream(); var buf = new byte[65536]; int n;
                while ((n = s.Read(buf)) > 0) { total += n; if (total > MaxSize) throw new TurboException("That file is much larger than Turbo C++ 3.0."); m.Write(buf, 0, n); }
                if (e.Size > 0 && m.Length != e.Size) throw new TurboException("That copy is damaged: " + e.Key + " could not be unpacked.");
                r.Add((e.Key, m.ToArray()));
            }
        }
        catch (Exception x) when (x is SharpCompressException or InvalidOperationException or EndOfStreamException or NotSupportedException or InvalidDataException) { throw new TurboException("That file could not be unpacked: " + x.Message); }
        return r;
    }
}

/// Reads the files in the root folder of a DOS floppy disk image (FAT12).
static class Floppy
{
    public static IEnumerable<(string Name, byte[] Data)> Read(byte[] d)
    {
        int W(int at) => d[at] | d[at + 1] << 8;
        int sec = W(11), clu = d[13] * sec, fat = W(14) * sec, rootDir = fat + d[16] * W(22) * sec, count = W(17), data = rootDir + count * 32;
        if (sec != 512 || clu == 0 || data > d.Length) throw new TurboException("One of the disk images is not a DOS disk.");
        for (int i = 0; i < count; i++)
        {
            int e = rootDir + i * 32; if (d[e] == 0) break; if (d[e] == 0xE5 || (d[e + 11] & 0x18) != 0) continue;
            var ext = Dos.Cp437.GetString(d, e + 8, 3).Trim(); var name = Dos.Cp437.GetString(d, e, 8).Trim() + (ext == "" ? "" : "." + ext);
            int size = W(e + 28) | W(e + 30) << 16, c = W(e + 26), done = 0; if (size < 0 || size > d.Length) continue;
            var b = new byte[size];
            while (done < size && c is >= 2 and < 0xFF0)
            {
                int at = data + (c - 2) * clu, n = Math.Min(clu, size - done); if (at + n > d.Length) break;
                Array.Copy(d, at, b, done, n); done += n; int f = fat + c + c / 2; c = (c & 1) == 0 ? W(f) & 0xFFF : W(f) >> 4;
            }
            if (done < size) throw new TurboException("A disk image is damaged: " + name + " could not be read.");
            yield return (name, b);
        }
    }
}
