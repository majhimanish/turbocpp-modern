using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
namespace Mtc.Engine;

public enum Severity { Error, Warning, Note }
public sealed record Diagnostic(string File, int Line, int Column, string Message, Severity Severity)
{
    public override string ToString() => Line > 0 ? $"{Severity} {Path.GetFileName(File).ToUpperInvariant()} {Line}: {Message}" : $"{(Severity == Severity.Error ? "Linker Error" : Severity)}: {Message}";
}
public sealed record BuildResult(bool Ok, List<Diagnostic> Diagnostics, string WorkDir, string Exe);
/// Screen holds 80x25 pairs of character and colour, as the program left it. Null if it ended in graphics mode.
public sealed record RunResult(int? ExitCode, byte[]? Screen, bool Graphics, string? Trouble);
public sealed record BuildOptions(char Model = 's', bool AllWarnings = false, bool StackCheck = false, bool Graphics = true);
public sealed class TurboException(string m) : Exception(m);

public sealed class TurboEngine
{
    public string Home { get; }
    public string Toolchain => Path.Combine(Home, "turbo3");
    string Tc => Path.Combine(Toolchain, "TC");
    public string HelpFile => Path.Combine(Tc, "BIN", "TCHELP.TCH");
    public string Examples => Path.Combine(Tc, "EXAMPLES");
    public bool FullSpeed { get; set; }
    public bool HoldAtEnd { get; set; }
    public BuildOptions Options { get; set; } = new();
    string? _player;
    public TurboEngine(string? home = null)
    {
        Home = home ?? Environment.GetEnvironmentVariable("MTC_HOME")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "ModernTurboCpp");
        Directory.CreateDirectory(Home);
    }
    public bool HasToolchain => File.Exists(Path.Combine(Tc, "BIN", "TCC.EXE"));
    public bool HasOriginalIde => File.Exists(Path.Combine(Tc, "BIN", "TC.EXE"));

    public static string? FindEmulator()
    {
        var exe = OperatingSystem.IsWindows() ? "dosbox-x.exe" : "dosbox-x";
        var c = new List<string?> { Environment.GetEnvironmentVariable("MTC_DOSBOX"), Path.Combine(AppContext.BaseDirectory, "dosbox-x", exe) };
        if (OperatingSystem.IsWindows()) c.AddRange([@"C:\DOSBox-X\dosbox-x.exe", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DOSBox-X", exe)]);
        if (OperatingSystem.IsMacOS()) c.AddRange(["/Applications/dosbox-x.app/Contents/MacOS/dosbox-x", "/opt/homebrew/bin/dosbox-x"]);
        c.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Where(d => d != "").Select(d => Path.Combine(d, exe)));
        return c.FirstOrDefault(x => !string.IsNullOrEmpty(x) && File.Exists(x));
    }

    public async Task ImportAsync(string source, CancellationToken ct = default)
    {
        var tmp = Path.Combine(Home, "import-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            await Task.Run(() => Importer.Run(source, Path.Combine(tmp, "TC"), ct), ct);
            // Many school programs look for the graphics drivers here.
            var bgi = Path.Combine(tmp, "TC", "BGI"); var school = Path.Combine(tmp, "TURBOC3", "BGI"); Directory.CreateDirectory(school);
            if (Directory.Exists(bgi)) foreach (var f in Directory.GetFiles(bgi)) File.Copy(f, Path.Combine(school, Path.GetFileName(f)));
            if (Directory.Exists(Toolchain)) Directory.Delete(Toolchain, true);
            Directory.Move(tmp, Toolchain);
        }
        finally { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); }
        var probe = Path.Combine(NewWorkDir(), "HELLO.C");
        if (!(await BuildAsync(probe, new Dictionary<string, string> { [probe] = "int main()\n{\n  return 0;\n}\n" }, true, ct)).Ok) throw new TurboException("Turbo C++ was copied, but it could not compile a test program. The copy may be damaged.");
    }

    static string NewWorkDir()
    {
        var root = Path.Combine(Path.GetTempPath(), "modern-turbo-cpp"); Directory.CreateDirectory(root);
        foreach (var old in Directory.GetDirectories(root))
            try { if (Directory.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddDays(-1)) Directory.Delete(old, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var d = Path.Combine(root, Guid.NewGuid().ToString("N")[..10]); Directory.CreateDirectory(d); return d;
    }

    // ---- programs made of several files: NAME.files lists the extra source files, one per line ----
    public static string ListFile(string main) => OnDisk(Path.ChangeExtension(Path.GetFullPath(main), ".files"));
    public static bool IsSource(string f) => Path.GetExtension(f).ToLowerInvariant() is ".c" or ".cpp" or ".cc" or ".cxx";
    public static List<string> ExtraFiles(string main)
    {
        var l = ListFile(main); if (!File.Exists(l)) return []; var dir = Path.GetDirectoryName(Path.GetFullPath(main))!;
        return File.ReadAllLines(l).Select(x => x.Trim()).Where(x => x != "").Select(x => OnDisk(Path.GetFullPath(Path.Combine(dir, x.Replace('\\', Path.DirectorySeparatorChar))))).Where(x => !x.Equals(Path.GetFullPath(main), StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    /// The program a file belongs to: itself, or the program whose list names it.
    public static string MainOf(string file)
    {
        if (File.Exists(ListFile(file)) && IsSource(file)) return file; var dir = Path.GetDirectoryName(Path.GetFullPath(file))!; if (!Directory.Exists(dir)) return file;
        foreach (var l in Directory.EnumerateFiles(dir, "*.files"))
            foreach (var ext in new[] { ".cpp", ".c", ".cc", ".cxx" })
                if (OnDisk(Path.ChangeExtension(l, ext)) is var m && File.Exists(m) && ExtraFiles(m).Contains(Path.GetFullPath(file), StringComparer.OrdinalIgnoreCase)) return m;
        return file;
    }

    /// DOS ignores upper and lower case in file names but Linux does not, so find the file's real name.
    static string OnDisk(string path)
    {
        var d = Path.GetDirectoryName(path)!; if (File.Exists(path) || !Directory.Exists(d)) return path;
        return Directory.EnumerateFiles(d).FirstOrDefault(f => Path.GetFileName(f).Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase)) ?? path;
    }

    /// Compiles with the original TCC.EXE and TLINK.EXE. texts holds the unsaved text of open files, by full path.
    public async Task<BuildResult> BuildAsync(string main, IReadOnlyDictionary<string, string> texts, bool link, CancellationToken ct = default, IEnumerable<string>? also = null)
    {
        if (!HasToolchain) throw new TurboException("Your copy of Turbo C++ 3.0 has not been imported yet.");
        main = Path.GetFullPath(main); var work = NewWorkDir(); var dir = Path.GetDirectoryName(main)!;
        var open = texts.ToDictionary(t => Path.GetFullPath(t.Key), t => t.Value, StringComparer.OrdinalIgnoreCase);
        var sources = new List<string> { main }; if (link) sources.AddRange(ExtraFiles(main)); else if (also != null) sources.AddRange(also.Select(Path.GetFullPath));
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var staged = new List<(string Dos, string Path, List<string> Lines)>();
        foreach (var s in sources)
        {
            if (!open.TryGetValue(s, out var text)) text = File.Exists(s) ? Dos.ReadSource(s) : throw new TurboException($"{Path.GetFileName(s)} is part of this program, but it was not found.");
            if (!Dos.CanEncode(text)) throw new TurboException($"{Path.GetFileName(s)} contains characters that DOS does not have, such as curly quotes. Please replace them first.");
            var name = Dos.ShortStem(s, used) + (Path.GetExtension(s).Equals(".c", StringComparison.OrdinalIgnoreCase) ? ".C" : ".CPP"); var lines = Dos.SplitLines(text); staged.Add((name, s, lines));
            // "..\\bgi" only works when a program starts in Turbo C++'s own BIN folder, so point it at the drivers.
            File.WriteAllText(Path.Combine(work, name), string.Join("\r\n", lines.Select(l => Regex.Replace(l, @"""\.\.(\\\\|/)bgi(\\\\|/)?""", "\"C:\\\\TC\\\\BGI\"", RegexOptions.IgnoreCase))) + "\r\n", Dos.Cp437);
        }
        foreach (var (p, text) in open) // unsaved headers win over the saved ones
            if (!IsSource(p) && Dos.IsShortName(Path.GetFileName(p)) && Dos.CanEncode(text)) File.WriteAllText(Path.Combine(work, Path.GetFileName(p).ToUpperInvariant()), string.Join("\r\n", Dos.SplitLines(text)) + "\r\n", Dos.Cp437);
        var exe = Path.GetFileNameWithoutExtension(staged[0].Dos) + ".EXE"; var o = Options;
        var rsp = new List<string> { "-m" + o.Model, @"-IE:\;D:\;C:\TC\INCLUDE", @"-LC:\TC\LIB" };
        if (o.AllWarnings) rsp.Add("-w"); if (o.StackCheck) rsp.Add("-N"); rsp.Add(link ? "-e" + exe : "-c"); rsp.AddRange(staged.Select(s => s.Dos)); if (link && o.Graphics) rsp.Add("GRAPHICS.LIB");
        File.WriteAllText(Path.Combine(work, "BUILD.RSP"), string.Join("\r\n", rsp) + "\r\n");
        File.WriteAllText(Path.Combine(work, "BUILD.BAT"), "@echo off\r\nset PATH=C:\\TC\\BIN;Z:\\\r\nset TMP=E:\\\r\nE:\r\nTCC @BUILD.RSP > BUILD.LOG\r\necho done > DONE.TXT\r\n");
        int code = await EmulateAsync(work, dir, "call E:\\BUILD.BAT", null, ct, 120);
        // The exit code alone is not trusted: DOSBox-X can crash while closing after finishing its work.
        if (!File.Exists(Path.Combine(work, "DONE.TXT"))) throw new TurboException($"DOSBox-X could not run the compiler (code {code}). Check that DOSBox-X is installed and starts on its own.");

        var log = File.ReadAllLines(Path.Combine(work, "BUILD.LOG"), Dos.Cp437); var diags = new List<Diagnostic>();
        string Real(string dos)
        {
            var n = dos[(dos.LastIndexOfAny(['\\', ':']) + 1)..]; foreach (var s in staged) if (s.Dos.Equals(n, StringComparison.OrdinalIgnoreCase)) return s.Path;
            if (dos.StartsWith(@"C:\TC\", StringComparison.OrdinalIgnoreCase)) return Path.Combine(Toolchain, dos[3..].ToUpperInvariant().Replace('\\', Path.DirectorySeparatorChar));
            return open.Keys.FirstOrDefault(k => Path.GetFileName(k).Equals(n, StringComparison.OrdinalIgnoreCase)) ?? OnDisk(Path.Combine(dir, n));
        }
        foreach (var l in log)
        {
            if (Regex.Match(l, @"^(Error|Warning|Fatal) (\S+) (\d+): (.*)$") is { Success: true } m)
            {
                var msg = m.Groups[4].Value.Trim(); var inc = Regex.Match(msg, @"^Unable to open include file '([^']+)'"); var f = Real(m.Groups[2].Value);
                if (inc.Success && !Dos.IsShortName(Path.GetFileName(inc.Groups[1].Value.Replace('\\', '/')))) msg += " (DOS file names have at most 8 letters, a dot and 3 letters)";
                diags.Add(new(f, int.Parse(m.Groups[3].Value), 1, msg, m.Groups[1].Value == "Warning" ? Severity.Warning : Severity.Error));
            }
            else if (Regex.Match(l, @"^(?:Linker )?(Error|Warning|Fatal)(?: error)?: (.*)$") is { Success: true } k)
            {
                var msg = k.Groups[2].Value.Trim(); var at = Regex.Match(msg, @"^Undefined symbol (.+?) in module (\S+)"); var sev = k.Groups[1].Value == "Warning" ? Severity.Warning : Severity.Error;
                if (at.Success && Locate(at.Groups[1].Value, at.Groups[2].Value) is var (f, line)) diags.Add(new(f, line, 1, msg, sev)); else diags.Add(new(main, 0, 1, msg, sev));
            }
        }
        (string, int)? Locate(string symbol, string module)
        {
            var name = Regex.Match(symbol, @"([A-Za-z_]\w*)\s*(\(|$)").Groups[1].Value; var s = staged.FirstOrDefault(x => Path.GetFileNameWithoutExtension(x.Dos).Equals(Path.GetFileNameWithoutExtension(module), StringComparison.OrdinalIgnoreCase)); if (s.Path == null) return null;
            foreach (var n in new[] { name, name.TrimStart('_') })
            {
                bool c = false; int first = 0, last = 0;
                for (int i = 0; i < s.Lines.Count; i++) if (Lexer.Scan(s.Lines[i], ref c).Any(t => t.Text == n)) { if (first == 0) first = i + 1; last = i + 1; }
                if (last > 0) return (s.Path, last);
            }
            return null;
        }
        if (!link)
            foreach (var x in staged) if (!File.Exists(Path.Combine(work, Path.ChangeExtension(x.Dos, ".OBJ"))) && !diags.Any(d => d.Severity == Severity.Error && d.File.Equals(x.Path, StringComparison.OrdinalIgnoreCase))) diags.Add(new(x.Path, 0, 1, Path.GetFileName(x.Path) + " was not compiled because of the other errors", Severity.Error));
        bool ok = !diags.Any(d => d.Severity == Severity.Error) && File.Exists(Path.Combine(work, link ? exe : Path.ChangeExtension(staged[0].Dos, ".OBJ")));
        if (!ok && !diags.Any(d => d.Severity == Severity.Error)) diags.Add(new(main, 0, 1, log.LastOrDefault(l => l.Trim() != "" && !l.Contains("Available memory"))?.Trim() ?? "The program could not be built.", Severity.Error));
        return new(ok, diags, work, exe);
    }

    // Tiny DOS program: saves the text screen and the video mode to E:\SCR.BIN.
    static readonly byte[] ScreenSaver = [0xB4, 0x3C, 0x31, 0xC9, 0xBA, 0x33, 0x01, 0xCD, 0x21, 0x89, 0xC3, 0x1E, 0xB8, 0x00, 0xB8, 0x8E, 0xD8, 0x31, 0xD2, 0xB9, 0xA0, 0x0F, 0xB4, 0x40, 0xCD, 0x21,
        0xB8, 0x40, 0x00, 0x8E, 0xD8, 0xBA, 0x49, 0x00, 0xB9, 0x01, 0x00, 0xB4, 0x40, 0xCD, 0x21, 0x1F, 0xB4, 0x3E, 0xCD, 0x21, 0xB8, 0x00, 0x4C, 0xCD, 0x21, .. "E:\\SCR.BIN\0"u8];
    static readonly string[] Troubles = ["Null pointer assignment", "Divide error", "Stack overflow!", "Floating point error: Overflow", "Floating point error: Divide by 0", "Floating point error: Domain", "Floating point error", "Abnormal program termination", "Assertion failed", "BGI Error"];

    // DOSBox-X has no %ERRORLEVEL%, so the exit code is found by trying every value.
    static readonly string ExitCode = "set EL=0\r\n" + string.Concat(Enumerable.Range(1, 255).Chunk(20).Select(c => $"for %%i in ({string.Join(' ', c)}) do if errorlevel %%i set EL=%%i\r\n"));

    /// Runs a built program. keys is for tests: it hides the window and types these keys.
    public async Task<RunResult> RunAsync(BuildResult build, string main, string title, string arguments = "", string? keys = null, CancellationToken ct = default)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(main))!; var w = build.WorkDir; foreach (var f in new[] { "READY.TXT", "HELD.TXT", "EXIT.TXT", "SCR.BIN" }) File.Delete(Path.Combine(w, f));
        File.WriteAllBytes(Path.Combine(w, "SCR.COM"), ScreenSaver); arguments = Regex.Replace(arguments, @"[\r\n%]", " ").Trim(); if (arguments.Length > 100) throw new TurboException("The program arguments are too long for DOS.");
        File.WriteAllText(Path.Combine(w, "RUN.BAT"), $"@echo off\r\necho ready > E:\\READY.TXT\r\nset PATH=C:\\TC\\BIN;Z:\\\r\nD:\r\n{(string.IsNullOrEmpty(keys) ? "" : $"AUTOTYPE -w 2 -p 0.5 {keys}\r\n")}cls\r\nE:\\{build.Exe} {arguments}\r\n{ExitCode}echo %EL%> E:\\EXIT.TXT\r\nE:\\SCR.COM\r\n{(HoldAtEnd && keys == null ? "echo held > E:\\HELD.TXT\r\npause > NUL\r\n" : "")}", Dos.Cp437);
        await EmulateAsync(w, dir, "call E:\\RUN.BAT", keys != null ? null : title, ct, keys != null ? 20 : 0);
        int? exit = File.Exists(Path.Combine(w, "EXIT.TXT")) && int.TryParse(File.ReadAllText(Path.Combine(w, "EXIT.TXT")).Trim(), out var x) ? x : null;
        var bin = Path.Combine(w, "SCR.BIN"); if (!File.Exists(bin)) return new(exit, null, false, null);
        var b = File.ReadAllBytes(bin); if (b.Length < 4001 || b[4000] is not (2 or 3 or 7)) return new(exit, null, true, null);
        var text = ScreenText(b); return new(exit, b[..4000], false, Troubles.FirstOrDefault(t => text.Contains(t, StringComparison.Ordinal)));
    }
    public static string ScreenText(byte[] screen)
    {
        var c = new byte[2000]; for (int i = 0; i < 2000; i++) c[i] = screen[i * 2] == 0 ? (byte)32 : screen[i * 2]; var s = Dos.Cp437.GetString(c);
        return string.Join("\n", Enumerable.Range(0, 25).Select(r => s.Substring(r * 80, 80).TrimEnd())).TrimEnd();
    }

    /// Opens a saved file in the original Turbo C++ IDE, for stepping and watching variables.
    public async Task OriginalIdeAsync(string? file, string dir, CancellationToken ct = default)
    {
        if (!HasOriginalIde) throw new TurboException("Your imported copy does not include the original IDE (TC.EXE).");
        if (file != null && !Dos.IsShortName(Path.GetFileName(file))) throw new TurboException($"The original IDE cannot open {Path.GetFileName(file)}. DOS file names have at most 8 letters, a dot and 3 letters. Save it under a shorter name first.");
        var w = NewWorkDir(); File.WriteAllText(Path.Combine(w, "RUN.BAT"), $"@echo off\r\necho ready > E:\\READY.TXT\r\nset PATH=C:\\TC\\BIN;Z:\\\r\nset TMP=E:\\\r\nD:\r\n{(Environment.GetEnvironmentVariable("MTC_KEYS") is { Length: > 0 } keys ? $"AUTOTYPE -w 3 -p 2 {keys}\r\n" : "")}C:\\TC\\BIN\\TC.EXE {(file == null ? "" : Path.GetFileName(file).ToUpperInvariant())}\r\n");
        await EmulateAsync(w, dir, "call E:\\RUN.BAT", "Original Turbo C++ - " + (file == null ? "" : Path.GetFileName(file) + " - ") + "Alt+X to return", ct, 0, true);
    }

    async Task<int> EmulateAsync(string work, string? userDir, string command, string? title, CancellationToken ct, int timeoutSeconds, bool original = false)
    {
        var emu = FindEmulator() ?? throw new TurboException("DOSBox-X was not found. Install it from https://dosbox-x.com/ and try again.");
        bool show = title != null;
        if (show) emu = _player ??= await Task.Run(() => Player.Prepare(emu, Home, typeof(TurboEngine).Assembly.GetManifestResourceStream("icon.ico")!), ct) ?? emu;
        var c = new StringBuilder();
        c.Append("[sdl]\r\nautolock=false\r\nshowmenu=false\r\nshowdetails=false\r\nmapperfile_sdl1=\r\n");
        c.Append(show ? "output=opengl\r\nwindowresolution=960x720\r\n" : "output=surface\r\n");
        if (show) c.Append("titlebar=").Append(Regex.Replace(title!, @"[\r\n]", " ")).Append("\r\nshowbasic=false\r\n");
        c.Append("[dosbox]\r\nmemsize=16\r\nquit warning=false\r\nstartbanner=false\r\nfastbioslogo=true\r\n");
        // Otherwise DOSBox-X sleeps whenever the original IDE looks at the keyboard, which makes its compiler crawl.
        c.Append("[dos]\r\ndos idle api=false\r\n");
        c.Append("[render]\r\naspect=true\r\nscaler=none\r\n");
        c.Append(show && !FullSpeed ? "[cpu]\r\ncycles=fixed 30000\r\n" : "[cpu]\r\ncycles=max\r\n");
        c.Append("[autoexec]\r\n@echo off\r\n");
        // Programs cannot change the compiler; only the original IDE may write there, to keep its settings.
        c.Append($"mount c \"{Toolchain}\"{(original ? "" : " -ro")} > NUL\r\n");
        if (userDir != null) c.Append($"mount d \"{userDir}\" > NUL\r\n");
        c.Append($"mount e \"{work}\" > NUL\r\n{command}\r\nexit\r\n");
        var conf = Path.Combine(work, "dosbox.conf"); File.WriteAllText(conf, c.ToString(), new UTF8Encoding(false));
        var si = new ProcessStartInfo(emu) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = work };
        foreach (var a in new[] { "-conf", conf, "-fastlaunch", "-nopromptfolder" }) si.ArgumentList.Add(a);
        if (!show) si.ArgumentList.Add("-silent");
        if (OperatingSystem.IsWindows()) si.ArgumentList.Add("-noconsole");
        else if (!show) si.Environment["SDL_VIDEODRIVER"] = "dummy";
        // Groups the program window with this app in Linux docks and taskbars.
        if (OperatingSystem.IsLinux() && show) si.Environment["SDL_VIDEO_X11_WMCLASS"] = si.Environment["SDL_VIDEO_WAYLAND_WMCLASS"] = "ModernTurboCpp";
        using var p = Process.Start(si)!;
        p.OutputDataReceived += static (_, _) => { }; p.ErrorDataReceived += static (_, _) => { };
        p.BeginOutputReadLine(); p.BeginErrorReadLine();
        if (show) _ = WindowDress.FollowAsync(p, title!, work, emu);
        if (show && OperatingSystem.IsLinux()) LinuxTitle.Follow(p, title!, work);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (timeoutSeconds > 0) cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch (InvalidOperationException) { }
            if (ct.IsCancellationRequested) throw;
            throw new TurboException("The hidden DOS session took too long and was stopped.");
        }
        return p.ExitCode;
    }
}
