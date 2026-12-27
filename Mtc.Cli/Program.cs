using System.Runtime.InteropServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mtc.Engine;
if (args is ["window-title", var pid, var name, var work] && OperatingSystem.IsLinux()) { LinuxTitle.Run(int.Parse(pid), name, work); return 0; } // internal
Console.OutputEncoding = new System.Text.UTF8Encoding(false);
var a = args.ToList(); bool Flag(string f) => a.Remove(f); string? Value(string f) { int i = a.IndexOf(f); if (i < 0 || i + 1 >= a.Count) return null; var v = a[i + 1]; a.RemoveRange(i, 2); return v; }
bool json = Flag("--json"), fast = Flag("--full-speed"), warn = Flag("-w"), stack = Flag("-N"), pause = Flag("--pause"), notes = Flag("--modern-notes"); var model = Value("-m") ?? "s"; var outp = Value("-o"); var keys = Value("--keys"); if (Flag("--hidden")) keys ??= ""; // for tests: no window
if (a.Count < 1 || a[0] is not ("import" or "check" or "run" or "build" or "help" or "status" or "debug") || (a[0] != "status" && a.Count < 2) || model is not ("t" or "s" or "m" or "c" or "l" or "h"))
{ Console.Error.WriteLine("usage: mtc import <file or folder>\n       mtc check <file>...\n       mtc run|build <file> [-o out.exe] [-w] [-N] [-m s|m|c|l|h] [--modern-notes] [--full-speed] [--pause] [--json]\n       mtc debug <file>      open it in the original Turbo C++ IDE\n       mtc help <word>\n       mtc status"); return 2; }
var e = new TurboEngine { FullSpeed = fast, HoldAtEnd = pause, Options = new(model[0], warn, stack) };
var opt = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
// Stopping mtc also stops the DOS session it started.
using var stop = new CancellationTokenSource(); void Cancel(PosixSignalContext c) { c.Cancel = true; stop.Cancel(); }
using var s1 = PosixSignalRegistration.Create(PosixSignal.SIGINT, Cancel); using var s2 = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Cancel);
void Report(bool ok, List<Diagnostic> d, RunResult? r = null)
{
    var screen = r?.Screen == null ? null : TurboEngine.ScreenText(r.Screen);
    if (json) { Console.WriteLine(JsonSerializer.Serialize(new { ok, output = outp, exitCode = r?.ExitCode, trouble = r?.Trouble, screen, diagnostics = d }, opt)); return; }
    foreach (var x in d) Console.WriteLine(x); if (screen != null) Console.WriteLine(screen); if (r?.Trouble != null) Console.WriteLine("** " + r.Trouble); Console.WriteLine(!ok ? "Failed" : r != null ? $"Exit code {r.ExitCode}{(r.Graphics ? " (ended in graphics mode)" : "")}" : outp ?? "OK");
}
try
{
    switch (a[0])
    {
        case "status": Console.WriteLine(JsonSerializer.Serialize(new { imported = e.HasToolchain, emulator = TurboEngine.FindEmulator(), home = e.Home }, opt)); return 0;
        case "import": await e.ImportAsync(a[1], stop.Token); if (json) Report(true, []); else Console.WriteLine("Imported."); return 0;
        case "help":
            var book = new HelpBook(() => e.HelpFile); if ((book.Word(a[1]) ?? book.Message(a[1])) is not { } t) { Console.Error.WriteLine($"No help found for {a[1]}."); return 1; }
            Console.WriteLine($"[{t.Title}]"); foreach (var l in t.Lines) Console.WriteLine(string.Concat(l.Select(x => x.Text)).TrimEnd()); return 0;
    }
    var file = Path.GetFullPath(a[1]); if (!File.Exists(file)) throw new TurboException("File not found: " + file);
    if (a[0] == "debug") { await e.OriginalIdeAsync(file, Path.GetDirectoryName(file)!, stop.Token); if (json) Report(true, []); return 0; }
    if (a[0] is "run" or "build") file = TurboEngine.MainOf(file); // a part of a program builds the whole program
    var b = await e.BuildAsync(file, new Dictionary<string, string>(), a[0] != "check", stop.Token, a[0] == "check" ? a.Skip(2) : null);
    if (notes) b.Diagnostics.AddRange(ModernNotes.For(file, Dos.SplitLines(Dos.ReadSource(file))));
    if (b.Ok && a[0] == "build") { outp = Path.GetFullPath(outp ?? Path.ChangeExtension(file, ".EXE")); File.Copy(Path.Combine(b.WorkDir, b.Exe), outp, true); }
    RunResult? r = b.Ok && a[0] == "run" ? await e.RunAsync(b, file, Path.GetFileName(file), string.Join(' ', a.Skip(2)), keys, stop.Token) : null;
    Report(b.Ok, b.Diagnostics, r); return b.Ok ? 0 : 1;
}
catch (OperationCanceledException) { return 130; }
catch (Exception x) when (x is TurboException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
{ if (json) Report(false, [new(a.Count > 1 ? a[1] : "", 0, 1, x.Message, Severity.Error)]); else Console.Error.WriteLine(x.Message); return 1; }
