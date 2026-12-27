using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Mtc.Engine;
namespace Mtc.Ide;

public sealed record Settings(double Zoom = 18, bool Colours = true, bool FullSpeed = false, bool Hold = false, bool Modern = false, string Args = "", BuildOptions? Build = null);

/// One open file. Path is null until it is first saved.
sealed class Doc { public Editor Ed = new(); public string? Path; public string Untitled = "NONAME00.CPP"; public string Name => Path == null ? Untitled : System.IO.Path.GetFileName(Path); }

public sealed class IdeView : Screen
{
    sealed record Item(string Text, string Keys, Action? Do, Func<bool>? Mark = null);
    readonly TurboEngine _eng = new(); readonly HelpBook _help; readonly List<Doc> _docs = [new()]; int _cur;
    readonly (string Name, Item[] Items)[] _menus; int _menu = -1, _item; bool _bar, _altDown;
    Dialog? _dlg; Topic? _topic; readonly Stack<(Topic, int, int)> _back = new(); int _hTop, _hLink; Settings _set;
    List<Diagnostic> _msgs = []; int _msg, _msgTop; bool _showMsgs, _inMsgs; (string File, int Line)? _errorLine;
    RunResult? _last; bool _userScreen; string? _status, _busy; CancellationTokenSource? _cts; string _find = ""; bool _case; int _drag;
    string SettingsPath => Path.Combine(_eng.Home, "settings.json");
    Window Win => (Window)TopLevel.GetTopLevel(this)!;
    Doc D => _docs[_cur]; Editor E => D.Ed;
    BuildOptions B { get => _set.Build ?? new(); set => Set(_set with { Build = value }); }
    static string Programs { get { var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Turbo C++ Programs"); Directory.CreateDirectory(d); return d; } }
    string Dir => D.Path == null ? Programs : Path.GetDirectoryName(D.Path)!;
    string Full(Doc d) => d.Path ?? Path.Combine(Programs, d.Untitled);

    public IdeView()
    {
        try { _set = JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new(); } catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { _set = new(); }
        _help = new(() => _eng.HelpFile); Zoom = _set.Zoom; Apply(); Item Sep = new("-", "", null);
        _menus =
        [
            ("≡", [new("About...", "", About)]),
            ("File", [new("New", "Ctrl+N", New), new("Open...", "F3", () => _ = OpenAsync(null)), new("Borland Examples...", "", () => _ = OpenAsync(_eng.Examples)), new("Save", "F2", () => _ = SaveAsync(D)), new("Save As...", "", () => _ = SaveAsync(D, true)), Sep, new("Quit", "Alt+X", () => Win.Close())]),
            ("Edit", [new("Undo", "Ctrl+Z", () => E.Undo()), new("Redo", "Ctrl+Y", () => E.Redo()), Sep, new("Cut", "Ctrl+X", () => _ = CopyAsync(true)), new("Copy", "Ctrl+C", () => _ = CopyAsync(false)), new("Paste", "Ctrl+V", () => _ = PasteAsync()), new("Clear", "Del", () => E.Delete()), Sep, new("Select All", "Ctrl+A", SelectAll)]),
            ("Search", [new("Find...", "Ctrl+F", FindBox), new("Replace...", "Ctrl+H", ReplaceBox), new("Search Again", "Ctrl+L", FindNext), Sep, new("Go to Line...", "Ctrl+G", GoTo), new("Previous Error", "Alt+F7", () => NextError(-1)), new("Next Error", "Alt+F8", () => NextError(1))]),
            ("Run", [new("Run", "Ctrl+F9", () => _ = BuildAsync(Goal.Run)), new("Arguments...", "", Arguments), new("User Screen", "Alt+F5", UserScreen)]),
            ("Compile", [new("Compile", "Alt+F9", () => _ = BuildAsync(Goal.Compile)), new("Make", "F9", () => _ = BuildAsync(Goal.Make)), new("Save EXE File...", "", () => _ = BuildAsync(Goal.Exe))]),
            ("Debug", [new("Step in Original IDE", "F7", () => _ = DebugAsync())]),
            ("Project", [new("Add File...", "", () => _ = AddFileAsync()), new("Remove File...", "", RemoveFile)]),
            ("Options", [new("Memory Model...", "", Model), new("All Warnings", "", () => B = B with { AllWarnings = !B.AllWarnings }, () => B.AllWarnings), new("Test Stack Overflow", "", () => B = B with { StackCheck = !B.StackCheck }, () => B.StackCheck), new("Graphics Library", "", () => B = B with { Graphics = !B.Graphics }, () => B.Graphics), Sep,
                new("Pause When Program Ends", "", () => Set(_set with { Hold = !_set.Hold }), () => _set.Hold), new("Run at Full Speed", "", () => Set(_set with { FullSpeed = !_set.FullSpeed }), () => _set.FullSpeed), Sep,
                new("Modern C++ Notes", "", () => Set(_set with { Modern = !_set.Modern }), () => _set.Modern), new("Syntax Colours", "", () => Set(_set with { Colours = !_set.Colours }), () => _set.Colours), Sep, new("Import Turbo C++ 3.0...", "", AskImport)]),
            ("Window", [new("Next", "F6", NextWindow), new("Close", "Alt+F3", CloseDoc), new("List...", "Alt+0", ListWindows), new("Message", "", () => { _showMsgs = _inMsgs = !_showMsgs; }, () => _showMsgs), Sep, new("Larger Text", "Ctrl++", () => SetZoom(2)), new("Smaller Text", "Ctrl+-", () => SetZoom(-2)), new("Full Screen", "F11", FullScreen)]),
            ("Help", [new("Contents", "F1", () => ShowTopic(_help.Contents)), new("Index", "Shift+F1", HelpIndex), new("Topic Search", "Ctrl+F1", HelpHere), new("Previous Topic", "Alt+F1", HelpBack), Sep, new("About...", "", About)])
        ];
        base.Cursor = (0, 0, false);
        var blink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; blink.Tick += (_, _) => { CursorOn = !CursorOn; InvalidateVisual(); }; blink.Start();
    }
    void Apply() { _eng.FullSpeed = _set.FullSpeed; _eng.HoldAtEnd = _set.Hold; _eng.Options = B; }
    void Set(Settings s) { _set = s; Apply(); try { File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    void SetZoom(double d) { Zoom += d; Set(_set with { Zoom = Zoom }); }
    void FullScreen() => Win.WindowState = Win.WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen;
    void Retitle() => Win.Title = $"{D.Name}{(E.Dirty ? " *" : "")} - Modern Turbo C++";
    void Tell(string title, params string[] text) { _dlg = new() { Title = title, Text = text.SelectMany(t => Wrap(t, 60)).ToList() }; Redraw(); }
    static IEnumerable<string> Wrap(string s, int w)
    {
        foreach (var para in s.Split('\n')) { var l = ""; foreach (var x in para.TrimEnd('\r').Split(' ')) { if (l != "" && l.Length + x.Length + 1 > w) { yield return l; l = ""; } l += (l == "" ? "" : " ") + x; } yield return l; }
    }

    // ---- files and windows ----
    public void Start(string? file)
    {
        if (file != null) Load(file); else Retitle();
        if (!_eng.HasToolchain) AskImport(); else if (file == null) Tell("Welcome", "Modern Turbo C++", "", "Runs the original Turbo C++ 3.0 compiler from your own copy.", "", "Ctrl+F9 runs your program. Alt+F5 shows its output.");
        Redraw();
    }
    void New() { var n = Enumerable.Range(0, 100).Select(i => $"NONAME{i:00}.CPP").First(x => _docs.All(d => d.Path != null || d.Untitled != x)); _docs.Add(new() { Untitled = n }); Show(_docs.Count - 1); }
    void Show(int i) { _cur = Math.Clamp(i, 0, _docs.Count - 1); _inMsgs = false; Retitle(); Redraw(); }
    public bool Load(string f)
    {
        f = Path.GetFullPath(f); int have = _docs.FindIndex(d => f.Equals(d.Path, StringComparison.OrdinalIgnoreCase)); if (have >= 0) { Show(have); return true; }
        try
        {
            var t = Dos.ReadSource(f); var blank = D.Path == null && !E.Dirty && E.Lines is [""]; if (!blank) { _docs.Add(new()); _cur = _docs.Count - 1; }
            D.Path = f; E.Load(t); Show(_cur); return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("Cannot open file", e.Message); return false; }
    }
    public void Open(string f) { _dlg = null; _topic = null; Load(f); if (!_eng.HasToolchain && _dlg == null) AskImport(); Redraw(); }
    public bool Dirty => _docs.Any(d => d.Ed.Dirty);
    /// Offers to save every changed file, one at a time, then continues.
    public void Guard(Action next)
    {
        int i = _docs.FindIndex(d => d.Ed.Dirty); if (i < 0) { next(); Redraw(); return; } Show(i); AskSave(_docs[i], () => Guard(next));
    }
    void AskSave(Doc d, Action next)
    {
        _dlg = new() { Title = "Save changes", Text = [$"{d.Name} has not been saved. Save it now?"], Buttons = ["Yes", "No", "Cancel"], Done = async b => { if (b == 0) { if (await SaveAsync(d)) next(); } else if (b == 1) { d.Ed.Dirty = false; next(); } Redraw(); } }; Redraw();
    }
    void CloseDoc()
    {
        if (_topic != null) { _topic = null; return; } if (_inMsgs) { _showMsgs = _inMsgs = false; return; }
        var d = D; void Close() { _docs.Remove(d); if (_docs.Count == 0) _docs.Add(new()); Show(_cur); } if (d.Ed.Dirty) AskSave(d, Close); else Close();
    }
    void NextWindow() { if (_inMsgs) { Show((_cur + 1) % _docs.Count); return; } if (_showMsgs && _cur == _docs.Count - 1) { _inMsgs = true; return; } Show((_cur + 1) % _docs.Count); }
    void ListWindows() { var d = _dlg = new() { Title = "Window List", Items = _docs.Select((x, i) => $"{i + 1}  {x.Name}{(x.Ed.Dirty ? " *" : "")}").ToList(), Buttons = ["OK", "Cancel"], Pick = _cur }; d.Done = b => { if (b == 0) Show(d.Pick); }; }
    static readonly FilePickerFileType Src = new("C and C++ files") { Patterns = ["*.cpp", "*.c", "*.h", "*.hpp", "*.cc", "*.cxx"] };
    async Task<string?> PickAsync(string title, string dir, params FilePickerFileType[] types)
    {
        var r = await Win.StorageProvider.OpenFilePickerAsync(new() { Title = title, FileTypeFilter = types, SuggestedStartLocation = await Win.StorageProvider.TryGetFolderFromPathAsync(dir) }); Focus(); return r.Count > 0 ? r[0].TryGetLocalPath() : null;
    }
    async Task OpenAsync(string? dir)
    {
        if (dir != null && !Directory.Exists(dir)) { Tell("Examples", "Your copy of Turbo C++ has no examples, or it has not been imported yet."); return; }
        if (await PickAsync("Open", dir ?? Dir, Src, FilePickerFileTypes.All) is not { } p) return;
        // Examples open as unsaved copies, so the originals stay as they are.
        if (dir != null && p.StartsWith(_eng.Toolchain, StringComparison.OrdinalIgnoreCase)) { try { var t = Dos.ReadSource(p); _docs.Add(new() { Untitled = Path.GetFileName(p) }); _docs[^1].Ed.Load(t); Show(_docs.Count - 1); } catch (IOException e) { Tell("Cannot open file", e.Message); } }
        else Load(p);
    }
    async Task<bool> SaveAsync(Doc d, bool ask = false)
    {
        if (!Dos.CanEncode(d.Ed.Text)) { Tell("Cannot save", "This file contains characters that DOS does not have, such as curly quotes. Please replace them first."); return false; }
        var f = d.Path;
        if (f == null || ask)
        {
            var r = await Win.StorageProvider.SaveFilePickerAsync(new() { Title = "Save File As", DefaultExtension = "cpp", SuggestedFileName = d.Name, FileTypeChoices = [new("C++ source") { Patterns = ["*.cpp"] }, new("C source") { Patterns = ["*.c"] }, new("Header") { Patterns = ["*.h"] }], SuggestedStartLocation = await Win.StorageProvider.TryGetFolderFromPathAsync(Dir) });
            Focus(); f = r?.TryGetLocalPath(); if (f == null) return false;
        }
        try { var tmp = f + ".tmp"; File.WriteAllText(tmp, d.Ed.Text, Dos.Cp437); File.Move(tmp, f, true); d.Path = f; d.Ed.Dirty = false; Retitle(); Redraw(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("Cannot save", e.Message); return false; }
    }
    void AskImport() => _dlg = new()
    {
        Title = "Import Turbo C++ 3.0", Text = ["Modern Turbo C++ does not include any Borland files.", "Please choose your own copy of Turbo C++ 3.0:", "a .7z or .zip file, or a folder with its disks."], Buttons = ["File", "Folder", "Later"],
        Done = async b =>
        {
            string? p = null;
            if (b == 0) p = await PickAsync("Choose your Turbo C++ 3.0 file", Programs, new FilePickerFileType("Archives") { Patterns = ["*.7z", "*.zip"] });
            else if (b == 1) { var r = await Win.StorageProvider.OpenFolderPickerAsync(new() { Title = "Choose your Turbo C++ 3.0 folder" }); if (r.Count > 0) p = r[0].TryGetLocalPath(); }
            Focus(); if (p != null) await Work("Importing your copy of Turbo C++ 3.0...", async ct => { await _eng.ImportAsync(p, ct); Tell("Ready", "Turbo C++ 3.0 was imported and tested.", "", "Press Ctrl+F9 to run a program."); });
        }
    };

    // ---- programs of several files ----
    async Task<string?> MainFile()
    {
        if (D.Path == null && !await SaveAsync(D)) return null; var m = TurboEngine.MainOf(D.Path!); if (TurboEngine.IsSource(m)) return m; Tell("Project", "Open the program's main .CPP or .C file first."); return null;
    }
    async Task AddFileAsync()
    {
        if (await MainFile() is not { } main) return; if (await PickAsync("Add a source file to " + Path.GetFileName(main), Path.GetDirectoryName(main)!, Src) is not { } p) return;
        if (!TurboEngine.IsSource(p)) { Tell("Project", "Only .CPP and .C files are added. Header files are found through #include."); return; }
        SaveList(main, TurboEngine.ExtraFiles(main).Append(p)); Tell("Project", $"{Path.GetFileName(main)} is now built together with:", string.Join(", ", TurboEngine.ExtraFiles(main).Select(Path.GetFileName)));
    }
    async void RemoveFile()
    {
        if (await MainFile() is not { } main) return; var l = TurboEngine.ExtraFiles(main); if (l.Count == 0) { Tell("Project", $"{Path.GetFileName(main)} is a program of one file."); return; }
        var d = _dlg = new() { Title = "Remove from " + Path.GetFileName(main), Items = l.Select(x => Path.GetFileName(x)!).ToList(), Buttons = ["Remove", "Cancel"] }; d.Done = b => { if (b == 0) { l.RemoveAt(d.Pick); SaveList(main, l); } }; Redraw();
    }
    void SaveList(string main, IEnumerable<string> files)
    {
        var l = files.Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !f.Equals(main, StringComparison.OrdinalIgnoreCase)).Select(f => Path.GetRelativePath(Path.GetDirectoryName(main)!, f)).ToList();
        try { if (l.Count == 0) File.Delete(TurboEngine.ListFile(main)); else File.WriteAllLines(TurboEngine.ListFile(main), l); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("Problem", e.Message); }
    }

    // ---- compiling and running ----
    enum Goal { Compile, Make, Run, Exe }
    async Task Work(string what, Func<CancellationToken, Task> f)
    {
        if (_busy != null) return; _busy = what; _status = null; _cts = new(); Redraw();
        try { await f(_cts.Token); } catch (OperationCanceledException) { _status = "Stopped"; } catch (Exception e) when (e is TurboException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { Tell("Problem", e.Message); }
        finally { _busy = null; _cts.Dispose(); _cts = null; Redraw(); }
    }
    async Task BuildAsync(Goal goal)
    {
        if (_busy != null) return; if (!_eng.HasToolchain) { AskImport(); Redraw(); return; }
        var here = Full(D); var main = goal == Goal.Compile ? here : TurboEngine.MainOf(here);
        if (!TurboEngine.IsSource(main)) { Tell("Compile", $"{D.Name} is not a C or C++ source file. Switch to the program's .CPP or .C file first."); return; }
        var name = Path.GetFileName(main); var texts = _docs.ToDictionary(Full, d => d.Ed.Text, StringComparer.OrdinalIgnoreCase); _errorLine = null;
        await Work($"Compiling {name}...  (Esc = Cancel)", async ct =>
        {
            var b = await _eng.BuildAsync(main, texts, goal != Goal.Compile, ct); _msgs = b.Diagnostics;
            if (_set.Modern) _msgs.AddRange(ModernNotes.For(main, Dos.SplitLines(texts.TryGetValue(main, out var t) ? t : Dos.ReadSource(main))));
            _msgTop = 0; _msg = Math.Max(0, _msgs.FindIndex(d => d.Severity == Severity.Error)); _showMsgs = _msgs.Count > 0;
            int errors = _msgs.Count(d => d.Severity == Severity.Error), warnings = _msgs.Count(d => d.Severity == Severity.Warning); var count = $"Errors: {errors}   Warnings: {warnings}";
            if (!b.Ok) { _inMsgs = true; GoToMessage(false); Tell("Compile failed", $"{name}", "", count); return; }
            if (goal is Goal.Compile or Goal.Make) { Tell(goal == Goal.Compile ? "Compile" : "Make", name, "", count, "", "Success"); return; }
            if (goal == Goal.Exe) { SaveExe(Path.Combine(b.WorkDir, b.Exe), Path.ChangeExtension(main, ".EXE")); return; }
            _busy = $"{name} is running  (Esc = Stop)"; Redraw(); _last = null;
            _last = await _eng.RunAsync(b, main, name, _set.Args, null, ct);
            Win.Activate(); Focus(); _status = $"Program ended{(_last.ExitCode is { } x ? $", exit code {x}" : "")}.  Alt+F5 = see its output";
            if (_last.Trouble is { } bad) { _msgs.Add(new(main, 0, 1, bad + " (while the program was running)", Severity.Warning)); _msg = _msgs.Count - 1; _showMsgs = true; }
        });
    }
    void SaveExe(string from, string to)
    {
        void Copy() { try { File.Copy(from, to, true); Tell("Save EXE File", "Created " + to, "", "This is a DOS program. It runs in DOSBox-X or on a real DOS computer."); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("Problem", e.Message); } }
        if (File.Exists(to)) _dlg = new() { Title = "Save EXE File", Text = [Path.GetFileName(to) + " already exists. Replace it?"], Buttons = ["Yes", "No"], Done = x => { if (x == 0) Copy(); } }; else Copy();
    }
    void Arguments() { var d = _dlg = new() { Title = "Program Arguments", Fields = [("Arguments:", _set.Args)], Buttons = ["OK", "Cancel"] }; d.Done = b => { if (b == 0) Set(_set with { Args = d.Fields[0].Value }); }; }
    void Model()
    {
        var m = new[] { ('t', "Tiny     code + data share 64K"), ('s', "Small    64K code, 64K data"), ('m', "Medium   far code, 64K data"), ('c', "Compact  64K code, far data"), ('l', "Large    far code, far data"), ('h', "Huge     static data over 64K") };
        var d = _dlg = new() { Title = "Memory Model", Items = m.Select(x => x.Item2).ToList(), Buttons = ["OK", "Cancel"], Pick = Array.FindIndex(m, x => x.Item1 == B.Model) }; d.Done = b => { if (b == 0) B = B with { Model = m[d.Pick].Item1 }; };
    }
    void UserScreen() { if (_last == null) Tell("User Screen", "No program has finished yet. Run one with Ctrl+F9."); else if (_last.Graphics) Tell("User Screen", "The program ended while still in graphics mode, so there is no text screen to show.", "", "Tip: call getch() and then closegraph() before the program ends."); else if (_last.Screen == null) Tell("User Screen", "The program was stopped before it finished, so its last screen was not kept."); else _userScreen = true; }
    async Task DebugAsync()
    {
        if (_busy != null) return; if (!_eng.HasToolchain) { AskImport(); Redraw(); return; } if ((D.Path == null || E.Dirty) && !await SaveAsync(D)) return; var d = D;
        await Work("The original Turbo C++ is open: F7 = Step into, F8 = Step over, Alt+X = Return", async ct =>
        {
            await _eng.OriginalIdeAsync(d.Path, Dir, ct); Win.Activate(); Focus();
            foreach (var x in _docs.Where(x => x.Path != null && !x.Ed.Dirty && File.Exists(x.Path))) if (Dos.ReadSource(x.Path!) is var t && string.Join("\n", Dos.SplitLines(t)) != string.Join("\n", x.Ed.Lines)) { int r = x.Ed.Row; x.Ed.Load(t); x.Ed.Move(r, 0, false); }
        });
    }
    void GoToMessage(bool leave)
    {
        if (_msg < 0 || _msg >= _msgs.Count) return; var d = _msgs[_msg]; if (d.Line == 0) return; int i = _docs.FindIndex(x => Full(x).Equals(d.File, StringComparison.OrdinalIgnoreCase));
        if (i < 0) { if (!leave || !File.Exists(d.File) || !Load(d.File)) return; i = _cur; }
        bool stay = _inMsgs && !leave; Show(i); _inMsgs = stay; int r = Math.Clamp(d.Line - 1, 0, E.Lines.Count - 1); E.Move(r, E.Lines[r].TakeWhile(c => c == ' ').Count(), false); _errorLine = (d.File, r);
    }
    void NextError(int step) { if (_msgs.Count == 0) { _status = "No messages"; return; } _showMsgs = true; _msg = (_msg + step + _msgs.Count) % _msgs.Count; GoToMessage(true); }

    // ---- editing commands ----
    void SelectAll() { E.Move(0, 0, false); E.Anchor = (0, 0); E.Row = E.Lines.Count - 1; E.Col = E.Lines[^1].Length; }
    async Task CopyAsync(bool cut) { var s = E.Selected; if (s == "" || Win.Clipboard is not { } c) return; await c.SetTextAsync(s); if (cut) E.Delete(); Retitle(); Redraw(); }
    async Task PasteAsync() { if (Win.Clipboard is { } c && await c.TryGetTextAsync() is { Length: > 0 } t) { E.Paste(Plain(t)); _errorLine = null; Retitle(); Redraw(); } }
    /// Web pages turn quotes and dashes into characters that DOS does not have.
    static string Plain(string t) => t.Replace('“', '"').Replace('”', '"').Replace('‘', '\'').Replace('’', '\'').Replace('–', '-').Replace('—', '-').Replace('\u00A0', ' ').Replace("\u200B", "").Replace("…", "...");
    void FindBox() { var d = _dlg = new() { Title = "Find", Fields = [("Text to find:", E.Selected is { Length: > 0 and < 60 } s && !s.Contains('\n') ? s : _find)], Checks = [("Case sensitive", _case)], Buttons = ["OK", "Cancel"] }; d.Done = b => { if (b == 0) { _find = d.Fields[0].Value; _case = d.Checks[0].On; FindNext(); } }; }
    void FindNext() { if (_find == "") { FindBox(); return; } _inMsgs = false; if (!E.Find(_find, _case)) Tell("Find", "Search string not found."); }
    void ReplaceBox() { var d = _dlg = new() { Title = "Replace", Fields = [("Text to find:", _find), ("New text:    ", "")], Checks = [("Case sensitive", _case)], Buttons = ["Change All", "Cancel"] }; d.Done = b => { if (b != 0 || d.Fields[0].Value == "") return; _find = d.Fields[0].Value; Tell("Replace", $"{E.ReplaceAll(_find, d.Fields[1].Value, d.Checks[0].On)} changed"); }; }
    void GoTo() { var d = _dlg = new() { Title = "Go to Line Number", Fields = [("Line:", "")], Buttons = ["OK", "Cancel"] }; d.Done = b => { if (b == 0 && int.TryParse(d.Fields[0].Value, out var n)) { _inMsgs = false; E.Move(n - 1, 0, false); } }; }

    // ---- help ----
    void About() => Tell("About", "Modern Turbo C++ 0.1", "", "Runs the original Turbo C++ 3.0 compiler from your own copy, inside DOSBox-X.", "", "Not affiliated with Borland or Embarcadero. No Borland files are included.");
    void HelpHere() { var w = E.WordAtCaret(); if (_help.Word(w) is { } t) ShowTopic(t); else if (w == "") HelpIndex(); else Tell("Help", $"No help found for {w}."); }
    void HelpMessage() { if (_msg < _msgs.Count) { if (_help.Message(_msgs[_msg].Message) is { } t) ShowTopic(t); else Tell("Help", "The original help has no page for this message."); } }
    void HelpIndex() { var i = _help.Index; if (i.Count == 0) { ShowTopic(null); return; } var d = _dlg = new() { Title = "Help Index", Text = ["Type the first letters to find a word"], Items = i.ToList(), Buttons = ["OK", "Cancel"] }; d.Done = b => { if (b == 0) ShowTopic(_help.Word(i[d.Pick])); }; }
    void ShowTopic(Topic? t) { if (t == null) { Tell("Help", _eng.HasToolchain ? "That help page is not in your copy of Turbo C++." : "Help comes from your own copy of Turbo C++. Import it from the Options menu."); return; } if (_topic != null) _back.Push((_topic, _hTop, _hLink)); _topic = t; _hTop = 0; _hLink = -1; Redraw(); }
    List<(int Line, int X, int Len, int To)> Links() { var r = new List<(int, int, int, int)>(); for (int i = 0; i < _topic!.Lines.Count; i++) { int x = 0; foreach (var s in _topic.Lines[i]) { if (s.Link > 0) r.Add((i, x, s.Text.Length, s.Link)); x += s.Text.Length; } } return r; }
    void Go(int to) { if (_help.Get(to) is { } t) ShowTopic(t); }
    void HelpBack() { if (_back.TryPop(out var b)) (_topic, _hTop, _hLink) = b; }
    void CloseHelp() { if (_topic != null) _back.Push((_topic, _hTop, _hLink)); _topic = null; }

    // ---- drawing ----
    int MsgH => _showMsgs ? Math.Clamp(_msgs.Count + 2, 5, Math.Max(5, Rows / 3)) : 0; int MsgTop => Rows - 1 - MsgH; int EdH => MsgTop - 3;
    protected override void Paint()
    {
        if (_menus == null || _docs == null) return; base.Cursor = null;
        if (_userScreen && _last?.Screen is { } us) { DrawUser(us); return; }
        Fill(0, 0, Cols, 1, ' ', 0, 7);
        for (int i = 0; i < _menus.Length; i++) { bool on = _bar && _menu == i; Put(MenuX(i), 0, $" {_menus[i].Name} ", 0, on ? 2 : 7); if (i > 0) Put(MenuX(i) + 1, 0, _menus[i].Name[0], 4, on ? 2 : 7); }
        if (_topic != null) DrawHelp(); else { DrawEditor(); if (_showMsgs) DrawMessages(); }
        DrawStatus(); if (_bar && _menu >= 0 && _item >= 0) DrawMenu();
        _dlg?.Draw(this); if (_busy != null) base.Cursor = null;
    }
    int MenuX(int n) { int gap = Cols >= 84 ? 2 : Cols >= 76 ? 1 : 0, x = 1; for (int i = 0; i < n; i++) x += _menus[i].Name.Length + 1 + gap; return x; }
    readonly List<(int X, int W, Action Do)> _keys = [];
    void DrawStatus()
    {
        int y = Rows - 1; Fill(0, y, Cols, 1, ' ', 0, 7); _keys.Clear(); if (_busy != null || _status != null) { Put(1, y, _busy ?? _status!, 0, 7); return; }
        (string K, string T, Action Do)[] k = _topic != null ? [("F1", "Contents", () => ShowTopic(_help.Contents)), ("Shift+F1", "Index", HelpIndex), ("Alt+F1", "Previous topic", HelpBack), ("Esc", "Close help", CloseHelp)]
            : _inMsgs ? [("F1", "Explain", HelpMessage), ("Enter", "Go to line", () => GoToMessage(true)), ("Alt+F8", "Next", () => NextError(1)), ("Alt+F7", "Prev", () => NextError(-1)), ("F6", "Editor", NextWindow)]
            : [("F1", "Help", () => ShowTopic(_help.Contents)), ("F2", "Save", () => _ = SaveAsync(D)), ("F3", "Open", () => _ = OpenAsync(null)), ("Alt+F9", "Compile", () => _ = BuildAsync(Goal.Compile)), ("Ctrl+F9", "Run", () => _ = BuildAsync(Goal.Run)), ("Alt+F5", "Output", UserScreen), ("F10", "Menu", () => { _bar = true; _menu = 1; _item = -1; })];
        int x = 1; foreach (var (key, text, act) in k) { int w = key.Length + text.Length + 1; if (x + w >= Cols) break; Put(x, y, key, 4, 7); Put(x + key.Length + 1, y, text, 0, 7); _keys.Add((x, w, act)); x += w + 2; }
    }
    void DrawEditor()
    {
        var ed = E; int h = MsgTop - 1, y = 1, w = Cols - 2, eh = h - 2; bool act = !_inMsgs && _topic == null; int fr = act ? 15 : 7;
        Box(0, y, Cols, h, fr, 1, false, act); var name = $" {D.Name.ToUpperInvariant()} "; if (name.Length > Cols - 24) name = " " + name[^(Cols - 26)..]; Put((Cols - name.Length) / 2, y, name, fr, 1);
        if (act) { Put(2, y, "[■]", 15, 1); Put(3, y, '■', 10, 1); } Put(Cols - 5 - $"{_cur + 1}".Length, y, $"{_cur + 1}", fr, 1); ed.Scroll(w, eh); var sel = ed.Sel; bool comment = false; bool err = _errorLine is { } el && el.File.Equals(Full(D), StringComparison.OrdinalIgnoreCase);
        if (_set.Colours) for (int i = 0; i < ed.Top && i < ed.Lines.Count; i++) Lexer.Scan(ed.Lines[i], ref comment);
        for (int r = 0; r < eh; r++)
        {
            int n = ed.Top + r; if (n >= ed.Lines.Count) break; var l = ed.Lines[n]; bool bad = err && _errorLine!.Value.Line == n; var col = _set.Colours ? Colour(l, ref comment) : null;
            for (int c = 0; c < w; c++)
            {
                int k = ed.Left + c; bool s = sel is { } q && (n, k).CompareTo(q.A) >= 0 && (n, k).CompareTo(q.B) < 0 && (k <= l.Length || n < q.B.R && k == l.Length);
                if (k >= l.Length && !s && !bad) break; Put(1 + c, y + 1 + r, k < l.Length ? l[k] : ' ', s ? 1 : bad ? 15 : k < l.Length && col != null ? col[k] & 15 : 14, s ? 7 : bad ? 4 : k < l.Length && col != null ? col[k] >> 4 : 1);
            }
        }
        int by = y + h - 1; var pos = $"{(ed.Dirty ? "*" : "═")} {ed.Row + 1}:{ed.Col + 1} "; if (!act) pos = pos.Replace('═', '─'); Put(3, by, pos, fr, 1);
        if (act)
        {
            int x = Cols - 1, a = y + 1, b = y + h - 2; Put(x, a, '▲', 1, 3); Put(x, b, '▼', 1, 3); for (int j = a + 1; j < b; j++) Put(x, j, '▒', 1, 3); if (b - a > 1) Put(x, a + 1 + (int)((long)ed.Row * (b - a - 2) / Math.Max(1, ed.Lines.Count - 1)), '■', 1, 3);
            int hx = 18, he = Cols - 3; if (he > hx + 4) { Put(hx, by, '◄', 1, 3); Put(he, by, '►', 1, 3); for (int i = hx + 1; i < he; i++) Put(i, by, '▒', 1, 3); Put(hx + 1 + Math.Min(he - hx - 2, ed.Left * (he - hx - 2) / 255), by, '■', 1, 3); }
            if (_dlg == null && !_bar) base.Cursor = (1 + ed.Col - ed.Left, y + 1 + ed.Row - ed.Top, ed.Overwrite);
        }
    }
    /// The original's colours. Each byte holds text colour + 16 * background.
    static byte[] Colour(string l, ref bool comment)
    {
        var c = new byte[l.Length]; Array.Fill(c, (byte)(14 + 16)); var tokens = Lexer.Scan(l, ref comment); bool directive = tokens.Any(t => t.Kind == Tk.Directive); if (directive) Array.Fill(c, (byte)(1 + 48));
        foreach (var t in tokens) if (!directive || t.Kind == Tk.Comment) Array.Fill(c, (byte)(16 + t.Kind switch { Tk.Comment => 7, Tk.Str => 11, Tk.Num => 7, Tk.Keyword => 15, Tk.Word => 10, _ => 14 }), t.Start, t.Text.Length);
        return c;
    }
    void DrawMessages()
    {
        int y = MsgTop, h = MsgH, rows = h - 2; Box(0, y, Cols, h, _inMsgs ? 15 : 0, 3, false, _inMsgs); Put(Cols / 2 - 5, y, " Message ", _inMsgs ? 15 : 0, 3); if (_inMsgs) { Put(2, y, "[■]", 15, 3); Put(3, y, '■', 10, 3); }
        if (_msg < _msgTop) _msgTop = _msg; if (_msg >= _msgTop + rows) _msgTop = _msg - rows + 1; _msgTop = Math.Clamp(_msgTop, 0, Math.Max(0, _msgs.Count - rows)); if (_msgs.Count == 0) Put(2, y + 1, "No messages", 0, 3);
        for (int i = 0; i < rows && _msgTop + i < _msgs.Count; i++) { bool on = _msgTop + i == _msg; Put(1, y + 1 + i, ((on ? "•" : " ") + _msgs[_msgTop + i]).PadRight(Cols - 2)[..(Cols - 2)], on && _inMsgs ? 15 : 0, on && _inMsgs ? 2 : 3); }
    }
    void DrawMenu()
    {
        var m = _menus[_menu].Items; int w = m.Max(i => i.Text.Length + i.Keys.Length) + 9, x = Math.Min(MenuX(_menu), Cols - w - 2); Box(x, 1, w, m.Length + 2, 0, 7, true);
        for (int i = 0; i < m.Length; i++)
        {
            if (m[i].Do == null) { for (int k = 1; k < w - 1; k++) Put(x + k, 2 + i, '─', 0, 7); Put(x, 2 + i, '├', 0, 7); Put(x + w - 1, 2 + i, '┤', 0, 7); continue; }
            bool on = i == _item; int bg = on ? 2 : 7; Put(x + 1, 2 + i, ((m[i].Mark?.Invoke() == true ? "√" : " ") + " " + m[i].Text).PadRight(w - 3 - m[i].Keys.Length) + m[i].Keys + " ", 0, bg); Put(x + 3, 2 + i, m[i].Text[0], 4, bg);
        }
    }
    void DrawHelp()
    {
        int h = Rows - 4; Box(0, 1, Cols, Rows - 2, 15, 3, false, true); var t = $" Help: {_topic!.Title} "; if (t.Length > Cols - 12) t = t[..(Cols - 12)]; Put((Cols - t.Length) / 2, 1, t, 15, 3); Put(2, 1, "[■]", 15, 3); Put(3, 1, '■', 10, 3); _hTop = Math.Clamp(_hTop, 0, Math.Max(0, _topic.Lines.Count - h)); var ls = Links();
        for (int r = 0; r < h && _hTop + r < _topic.Lines.Count; r++)
        {
            int x = 0; foreach (var s in _topic.Lines[_hTop + r]) { bool cur = _hLink >= 0 && _hLink < ls.Count && ls[_hLink].Line == _hTop + r && ls[_hLink].X == x; int px = 2 + x; foreach (var ch in s.Text) { if (px < Cols - 1) Put(px, 2 + r, ch, cur ? 15 : s.Link > 0 ? 14 : s.Code ? 1 : 0, cur ? 2 : 3); px++; } x += s.Text.Length; }
        }
        if (_topic.Lines.Count > h) { Put(Cols - 1, 2, '▲', 3, 1); Put(Cols - 1, Rows - 3, '▼', 3, 1); for (int j = 3; j < Rows - 3; j++) Put(Cols - 1, j, '▒', 3, 1); Put(Cols - 1, 3 + (h - 3) * _hTop / Math.Max(1, _topic.Lines.Count - h), '■', 3, 1); }
    }
    void DrawUser(byte[] s)
    {
        Fill(0, 0, Cols, Rows, ' ', 7, 0); int ox = Math.Max(0, (Cols - 80) / 2), oy = Math.Max(0, (Rows - 26) / 2); var text = Dos.Cp437.GetString(s);
        for (int y = 0; y < 25; y++) for (int x = 0; x < 80; x++) { int i = (y * 80 + x) * 2; Put(ox + x, oy + y, s[i] == 0 ? ' ' : text[i], s[i + 1] & 15, s[i + 1] >> 4 & 7); }
        var note = " User screen - press any key to return "; Put((Cols - note.Length) / 2, Rows - 1, note, 0, 7);
    }

    // ---- input ----
    void CloseDialog(int b) { var d = _dlg; _dlg = null; d?.Done?.Invoke(b); }
    void OpenMenu(int m) { _bar = true; _menu = (m + _menus.Length) % _menus.Length; _item = 0; }
    void Choose(Item i) { _bar = false; _menu = -1; i.Do?.Invoke(); Retitle(); }
    int MenuFor(Key k) => k == Key.Space ? 0 : Array.FindIndex(_menus, x => x.Name[0] == (char)('A' + (k - Key.A)));
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key is Key.LeftAlt or Key.RightAlt) { if (_altDown && _dlg == null && _busy == null && !_userScreen) { _bar = !_bar; _menu = _bar ? 1 : -1; _item = -1; } _altDown = false; e.Handled = true; Redraw(); }
        base.OnKeyUp(e);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        CursorOn = true; var k = e.Key; var m = e.KeyModifiers; bool sh = m.HasFlag(KeyModifiers.Shift), ct = m.HasFlag(KeyModifiers.Control) || m.HasFlag(KeyModifiers.Meta), alt = m.HasFlag(KeyModifiers.Alt) && !m.HasFlag(KeyModifiers.Control);
        if (k is Key.LeftAlt or Key.RightAlt) { _altDown = true; e.Handled = true; return; }
        _altDown = false; if (alt && k is Key.F4) return; e.Handled = true; if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift) return;
        if (_busy != null) { if (k == Key.Escape) _cts?.Cancel(); return; } _status = null;
        if (_userScreen) { _userScreen = false; _swallow = true; Redraw(); return; } _swallow = false;
        if (_dlg != null) { if (_dlg.Key(k, sh) is { } b) CloseDialog(b); e.Handled = IsCommand(k); Redraw(); return; }
        // Keys that work everywhere, as in the original
        Action? hot = (k, alt, ct, sh) switch
        {
            (Key.F9, false, true, _) => () => _ = BuildAsync(Goal.Run), (Key.F9, true, _, _) => () => _ = BuildAsync(Goal.Compile), (Key.F9, false, false, _) => () => _ = BuildAsync(Goal.Make),
            (Key.F5, true, _, _) => UserScreen, (Key.F7, true, _, _) => () => NextError(-1), (Key.F8, true, _, _) => () => NextError(1), (Key.F7 or Key.F8, false, false, _) => () => _ = DebugAsync(),
            (Key.F1, true, _, _) => HelpBack, (Key.F1, _, true, _) => HelpHere, (Key.F1, _, _, true) => HelpIndex, (Key.F1, _, _, _) => _inMsgs && _topic == null ? HelpMessage : () => ShowTopic(_help.Contents),
            (Key.F2, _, _, _) => () => _ = SaveAsync(D), (Key.F3, true, _, _) => CloseDoc, (Key.F3, _, _, _) => () => _ = OpenAsync(null), (Key.F6, _, _, _) => () => { _topic = null; NextWindow(); }, (Key.F11, _, _, _) => FullScreen, (Key.X, true, _, _) => () => Win.Close(), (Key.D0, true, _, _) => ListWindows,
            _ => null
        };
        if (hot != null) { _bar = false; hot(); Redraw(); return; }
        if (alt && k is >= Key.D1 and <= Key.D9) { if (k - Key.D1 < _docs.Count) Show(k - Key.D1); return; }
        if (alt && k is >= Key.A and <= Key.Z or Key.Space && alt) { int i = MenuFor(k); if (i >= 0) OpenMenu(i); _swallow = true; Redraw(); return; }
        if (_bar) { MenuKey(k); Redraw(); return; }
        if (k == Key.F10) { _bar = true; _menu = 1; _item = -1; Redraw(); return; }
        if (_topic != null) { HelpKey(k, sh); Redraw(); return; }
        if (_inMsgs && !ct) { MsgKey(k); Redraw(); return; }
        var ed = E; int page = Math.Max(1, EdH - 1); bool edit = true;
        switch (k)
        {
            case Key.Up: ed.Move(ed.Row - 1, ed.Col, sh); break; case Key.Down: ed.Move(ed.Row + 1, ed.Col, sh); break;
            case Key.Left when ct: ed.Word(-1, sh); break; case Key.Right when ct: ed.Word(1, sh); break;
            case Key.Left: ed.Move(ed.Row, ed.Col - 1, sh); break; case Key.Right: ed.Move(ed.Row, ed.Col + 1, sh); break;
            case Key.Home: { int ind = ed.Lines[ed.Row].TakeWhile(c => c == ' ').Count(); ed.Move(ct ? 0 : ed.Row, ct || ed.Col == ind ? 0 : ind, sh); break; }
            case Key.End: { int r = ct ? ed.Lines.Count - 1 : ed.Row; ed.Move(r, ed.Lines[r].Length, sh); break; }
            case Key.PageUp: ed.Top = Math.Max(0, ed.Top - page); ed.Move(ed.Row - page, ed.Col, sh); break; case Key.PageDown: ed.Top += page; ed.Move(ed.Row + page, ed.Col, sh); break;
            case Key.Enter: ed.Enter(); break; case Key.Tab: ed.Indent(sh); break;
            case Key.Back: if (alt) ed.Undo(); else ed.Backspace(); break; case Key.Delete: if (sh) _ = CopyAsync(true); else ed.Del(); break;
            case Key.Insert: if (ct) _ = CopyAsync(false); else if (sh) _ = PasteAsync(); else ed.Overwrite = !ed.Overwrite; break;
            case Key.Escape: ed.Anchor = null; break;
            default:
                edit = false; if (!ct) { e.Handled = false; return; }
                switch (k)
                {
                    case Key.N: New(); break; case Key.O: _ = OpenAsync(null); break; case Key.S: _ = SaveAsync(D); break; case Key.Z: ed.Undo(); break; case Key.Y: ed.Redo(); break; case Key.L: FindNext(); break;
                    case Key.X: _ = CopyAsync(true); break; case Key.C: _ = CopyAsync(false); break; case Key.V: _ = PasteAsync(); break; case Key.A: SelectAll(); break; case Key.F: FindBox(); break; case Key.H: ReplaceBox(); break; case Key.G: GoTo(); break;
                    case Key.OemPlus or Key.Add: SetZoom(2); break; case Key.OemMinus or Key.Subtract: SetZoom(-2); break; case Key.D0: Zoom = 18; SetZoom(0); break; default: e.Handled = false; break;
                }
                break;
        }
        if (edit) _errorLine = null; Retitle(); Redraw();
    }
    bool _swallow; // the letter of a shortcut must not also be typed
    static bool IsCommand(Key k) => k is Key.Escape or Key.Enter or Key.Tab or Key.Up or Key.Down or Key.Left or Key.Right or Key.Back or Key.End or Key.PageUp or Key.PageDown;
    void MenuKey(Key k)
    {
        if (_item < 0) { switch (k) { case Key.Left: _menu = (_menu + _menus.Length - 1) % _menus.Length; return; case Key.Right: _menu = (_menu + 1) % _menus.Length; return; case Key.Escape: _bar = false; return; case Key.Down or Key.Enter: _item = 0; return; } if (k is >= Key.A and <= Key.Z && MenuFor(k) is >= 0 and var i) OpenMenu(i); return; }
        var m = _menus[_menu].Items;
        switch (k)
        {
            case Key.Escape: _bar = false; break; case Key.Left: OpenMenu(_menu - 1); break; case Key.Right: OpenMenu(_menu + 1); break; case Key.Enter: Choose(m[_item]); break;
            case Key.Up: do _item = (_item + m.Length - 1) % m.Length; while (m[_item].Do == null); break; case Key.Down: do _item = (_item + 1) % m.Length; while (m[_item].Do == null); break;
            case >= Key.A and <= Key.Z: { int n = Array.FindIndex(m, x => x.Do != null && x.Text[0] == (char)('A' + (k - Key.A))); if (n >= 0) { Choose(m[n]); _swallow = true; } break; }
        }
    }
    void MsgKey(Key k)
    {
        int n = _msgs.Count; switch (k) { case Key.Escape: _inMsgs = false; return; case Key.Enter: GoToMessage(true); return; case Key.Up: _msg--; break; case Key.Down: _msg++; break; case Key.PageUp: _msg -= MsgH - 2; break; case Key.PageDown: _msg += MsgH - 2; break; case Key.Home: _msg = 0; break; case Key.End: _msg = n; break; default: return; }
        _msg = Math.Clamp(_msg, 0, Math.Max(0, n - 1)); GoToMessage(false); // the editor follows the message, as in the original
    }
    void HelpKey(Key k, bool sh)
    {
        int h = Rows - 4; var l = Links();
        switch (k)
        {
            case Key.Escape: CloseHelp(); break; case Key.Up: _hTop--; break; case Key.Down: _hTop++; break; case Key.PageUp: _hTop -= h; break; case Key.PageDown: _hTop += h; break; case Key.Home: _hTop = 0; break; case Key.End: _hTop = 99999; break;
            case Key.Tab when l.Count > 0: _hLink = (_hLink + (sh ? l.Count - (_hLink < 0 ? 0 : 1) : 1)) % l.Count; if (l[_hLink].Line < _hTop || l[_hLink].Line >= _hTop + h) _hTop = l[_hLink].Line; break;
            case Key.Enter when _hLink >= 0 && _hLink < l.Count: Go(l[_hLink].To); break; case Key.Back: HelpBack(); break;
        }
    }
    protected override void OnTextInput(TextInputEventArgs e)
    {
        base.OnTextInput(e); if (_swallow) { _swallow = false; e.Handled = true; return; } if (string.IsNullOrEmpty(e.Text) || e.Text[0] < ' ' || _busy != null || _bar || _userScreen || ((_topic != null || _inMsgs) && _dlg == null)) return; e.Handled = true;
        if (_dlg != null) { if (_dlg.Input(e.Text) is { } b) CloseDialog(b); } else { _errorLine = null; E.Type(e.Text); Retitle(); } Redraw();
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e); Focus(); CursorOn = true; if (_busy != null) return; _status = null; var (x, y) = CellAt(e.GetPosition(this)); bool sh = e.KeyModifiers.HasFlag(KeyModifiers.Shift); e.Handled = true;
        if (_userScreen) { _userScreen = false; Redraw(); return; }
        if (_dlg != null) { if (_dlg.Click(x, y, e.ClickCount > 1) is { } b) CloseDialog(b); Redraw(); return; }
        if (y == 0) { int i = Enumerable.Range(0, _menus.Length).FirstOrDefault(n => x >= MenuX(n) && x < MenuX(n) + _menus[n].Name.Length + 2, -1); if (i >= 0 && !(_bar && _menu == i && _item >= 0)) OpenMenu(i); else _bar = false; Redraw(); return; }
        if (_bar) { if (_item >= 0) { var m = _menus[_menu].Items; int w = m.Max(i => i.Text.Length + i.Keys.Length) + 9, mx = Math.Min(MenuX(_menu), Cols - w - 2); if (x >= mx && x < mx + w && y >= 2 && y < 2 + m.Length) { if (m[y - 2].Do != null) Choose(m[y - 2]); Redraw(); return; } } _bar = false; Redraw(); return; }
        if (y == Rows - 1) { foreach (var (kx, kw, act) in _keys) if (x >= kx && x < kx + kw) { act(); break; } Redraw(); return; }
        if (_topic != null) { if (y == 1 && x is >= 2 and <= 4) { CloseHelp(); Redraw(); return; } foreach (var l in Links()) if (l.Line == _hTop + y - 2 && x - 2 >= l.X && x - 2 < l.X + l.Len) { Go(l.To); break; } if (x == Cols - 1) _hTop = (_topic?.Lines.Count ?? 0) * (y - 2) / Math.Max(1, Rows - 4); Redraw(); return; }
        if (_showMsgs && y >= MsgTop) { _inMsgs = true; if (y == MsgTop && x is >= 2 and <= 4) { _showMsgs = _inMsgs = false; } else if (y > MsgTop && _msgTop + y - MsgTop - 1 is var n && n < _msgs.Count && y < Rows - 2) { _msg = n; GoToMessage(e.ClickCount > 1); } Redraw(); return; }
        _inMsgs = false; if (y == 1) { if (x is >= 2 and <= 4) CloseDoc(); Redraw(); return; } if (x == Cols - 1) { _drag = 2; ScrollTo(y); Redraw(); e.Pointer.Capture(this); return; } if (y >= MsgTop - 1) { Redraw(); return; }
        var ed = E; ed.Move(ed.Top + y - 2, Math.Max(0, ed.Left + x - 1), sh); if (e.ClickCount == 2) { foreach (var q in Lexer.Scan(ed.Lines[ed.Row])) if (q.Kind is Tk.Word or Tk.Keyword && q.Start <= ed.Col && ed.Col <= q.Start + q.Text.Length) { ed.Anchor = (ed.Row, q.Start); ed.Col = q.Start + q.Text.Length; } } else { _drag = 1; e.Pointer.Capture(this); } Redraw();
    }
    void ScrollTo(int y) { int a = 2, b = MsgTop - 2; if (y <= a) E.Move(E.Row - 1, E.Col, false); else if (y >= b) E.Move(E.Row + 1, E.Col, false); else E.Move((E.Lines.Count - 1) * (y - a - 1) / Math.Max(1, b - a - 2), E.Col, false); }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e); if (_drag == 0) return; var (x, y) = CellAt(e.GetPosition(this)); if (_drag == 2) { ScrollTo(y); Redraw(); return; }
        var ed = E; int r = Math.Clamp(ed.Top + y - 2, 0, ed.Lines.Count - 1), c = Math.Max(0, ed.Left + x - 1); if ((r, c) == (ed.Row, ed.Col)) return; ed.Move(r, c, true); Redraw();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _drag = 0; e.Pointer.Capture(null); }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e); int d = e.Delta.Y > 0 ? -1 : e.Delta.Y < 0 ? 1 : 0; if (d == 0 || _busy != null || _userScreen) return; e.Handled = true;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) SetZoom(-d); else if (_dlg != null) _dlg.Key(d < 0 ? Key.Up : Key.Down, false); else if (_topic != null) _hTop += 3 * d; else { E.Top = Math.Clamp(E.Top + 3 * d, 0, Math.Max(0, E.Lines.Count - 1)); int r = Math.Clamp(E.Row, E.Top, Math.Min(E.Lines.Count - 1, E.Top + Math.Max(0, EdH - 1))); if (r != E.Row) E.Move(r, E.Col, false); }
        Redraw();
    }
}
