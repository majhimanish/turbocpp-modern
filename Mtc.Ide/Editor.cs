using Mtc.Engine;
namespace Mtc.Ide;

public sealed class Editor
{
    public List<string> Lines = [""]; public int Row, Col, Top, Left; public (int R, int C)? Anchor;
    public bool Overwrite, Dirty; bool _typing;
    sealed record Snap(List<string> L, int R, int C);
    readonly Stack<Snap> _undo = new(), _redo = new();
    public string Text => string.Join("\r\n", Lines) + "\r\n";
    public void Load(string s) { Lines = Dos.SplitLines(s).Select(Expand).ToList(); Row = Col = Top = Left = 0; Anchor = null; Dirty = false; _undo.Clear(); _redo.Clear(); }
    static string Expand(string s)
    {
        if (!s.Contains('\t')) return s;
        var b = new System.Text.StringBuilder(); foreach (var c in s) if (c == '\t') b.Append(' ', 8 - b.Length % 8); else b.Append(c); return b.ToString();
    }
    long _typedAt;
    /// Typing is undone in runs; a pause starts a new run.
    void Save(bool typing = false) { long now = Environment.TickCount64; if (!(typing && _typing && now - _typedAt < 1500)) { _undo.Push(new(new(Lines), Row, Col)); _redo.Clear(); } _typing = typing; _typedAt = now; Dirty = true; }
    void Swap(Stack<Snap> a, Stack<Snap> b) { if (a.Count == 0) return; b.Push(new(new(Lines), Row, Col)); var s = a.Pop(); Lines = s.L; Row = s.R; Col = s.C; Anchor = null; _typing = false; Dirty = true; }
    public void Undo() => Swap(_undo, _redo); public void Redo() => Swap(_redo, _undo);
    public ((int R, int C) A, (int R, int C) B)? Sel => Anchor is not { } a || a == (Row, Col) ? null : a.CompareTo((Row, Col)) < 0 ? (a, (Row, Col)) : ((Row, Col), a);
    public string Selected
    {
        get
        {
            if (Sel is not { } s) return ""; var ((r1, c1), (r2, c2)) = s;
            string Cut(string l, int a, int b) => l[Math.Min(a, l.Length)..Math.Min(b, l.Length)];
            return r1 == r2 ? Cut(Lines[r1], c1, c2) : string.Join("\r\n", [Cut(Lines[r1], c1, int.MaxValue), .. Lines.GetRange(r1 + 1, r2 - r1 - 1), Cut(Lines[r2], 0, c2)]);
        }
    }
    void Remove()
    {
        if (Sel is not { } s) { Anchor = null; return; } var ((r1, c1), (r2, c2)) = s;
        var a = Lines[r1].PadRight(c1)[..c1]; var b = c2 < Lines[r2].Length ? Lines[r2][c2..] : "";
        Lines[r1] = a + b; Lines.RemoveRange(r1 + 1, r2 - r1); Row = r1; Col = c1; Anchor = null;
    }
    public void Delete() { if (Sel == null) return; Save(); Remove(); }
    public void Type(string s)
    {
        Save(Sel == null); Remove(); var l = Lines[Row].PadRight(Col);
        Lines[Row] = l[..Col] + s + (Overwrite ? l[Math.Min(l.Length, Col + s.Length)..] : l[Col..]); Col += s.Length;
    }
    public void Paste(string s)
    {
        Save(); Remove(); var p = s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(Expand).ToList(); var l = Lines[Row].PadRight(Col); var tail = l[Col..];
        Lines[Row] = l[..Col] + p[0]; Lines.InsertRange(Row + 1, p.Skip(1)); Row += p.Count - 1; Col = Lines[Row].Length; Lines[Row] += tail;
    }
    public void Enter()
    {
        Save(); Remove(); var l = Lines[Row]; int c = Math.Min(Col, l.Length); int ind = Math.Min(c, l.Length - l.TrimStart().Length);
        Lines[Row] = l[..c]; Lines.Insert(Row + 1, new string(' ', ind) + l[c..]); Row++; Col = ind;
    }
    public void Backspace()
    {
        if (Sel != null) { Delete(); return; }
        if (Col > 0) { Save(true); if (Col <= Lines[Row].Length) Lines[Row] = Lines[Row].Remove(Col - 1, 1); Col--; }
        else if (Row > 0) { Save(); Col = Lines[Row - 1].Length; Lines[Row - 1] += Lines[Row]; Lines.RemoveAt(Row); Row--; }
    }
    public void Del()
    {
        if (Sel != null) { Delete(); return; }
        if (Col < Lines[Row].Length) { Save(true); Lines[Row] = Lines[Row].Remove(Col, 1); }
        else if (Row + 1 < Lines.Count) { Save(); Lines[Row] = Lines[Row].PadRight(Col) + Lines[Row + 1]; Lines.RemoveAt(Row + 1); }
    }
    public void Indent(bool back)
    {
        if (Sel is not { } s || s.A.R == s.B.R) { if (back) { int n = Math.Min(4, Lines[Row].Length - Lines[Row].TrimStart().Length); if (n > 0) { Save(); Lines[Row] = Lines[Row][n..]; Col = Math.Max(0, Col - n); } } else Type(new string(' ', 4 - Col % 4)); return; }
        Save(); for (int r = s.A.R; r <= (s.B.C == 0 ? s.B.R - 1 : s.B.R); r++) Lines[r] = back ? Lines[r][Math.Min(4, Lines[r].Length - Lines[r].TrimStart().Length)..] : "    " + Lines[r];
    }
    public void Move(int r, int c, bool select)
    {
        if (select) Anchor ??= (Row, Col); else Anchor = null;
        r = Math.Clamp(r, 0, Lines.Count - 1); Row = r; Col = Math.Clamp(c, 0, 255); _typing = false;
    }
    public void Word(int d, bool sel)
    {
        int r = Row, c = Math.Min(Col, Lines[Row].Length); static bool W(char x) => char.IsLetterOrDigit(x) || "_".Contains(x);
        if (d > 0) { var l = Lines[r]; if (c >= l.Length) { if (r + 1 < Lines.Count) { r++; c = 0; } } else { while (c < l.Length && W(l[c])) c++; while (c < l.Length && !W(l[c])) c++; } }
        else if (c == 0) { if (r > 0) { r--; c = Lines[r].Length; } } else { var l = Lines[r]; while (c > 0 && !W(l[c - 1])) c--; while (c > 0 && W(l[c - 1])) c--; }
        Move(r, c, sel);
    }
    public string WordAtCaret()
    {
        var l = Lines[Row]; foreach (var t in Lexer.Scan(l)) if ((t.Kind is Tk.Word or Tk.Keyword or Tk.Directive) && t.Start <= Col && Col <= t.Start + t.Text.Length) return t.Text.Replace(" ", ""); return "";
    }
    public bool Find(string what, bool matchCase)
    {
        var cmp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        for (int i = 0; i <= Lines.Count; i++)
        {
            int r = (Row + i) % Lines.Count, from = i == 0 ? Math.Min(Col, Lines[r].Length) : 0; int at = Lines[r].IndexOf(what, from, cmp);
            if (at < 0) continue; Move(r, at, false); Anchor = (r, at); Col = at + what.Length; return true;
        }
        return false;
    }
    public int ReplaceAll(string a, string b, bool matchCase)
    {
        int n = 0; var cmp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase; Save();
        for (int r = 0; r < Lines.Count; r++) { int at = 0; while ((at = Lines[r].IndexOf(a, at, cmp)) >= 0) { Lines[r] = Lines[r].Remove(at, a.Length).Insert(at, b); at += b.Length; n++; } }
        Anchor = null; return n;
    }
    public void Scroll(int w, int h)
    {
        if (Row < Top) Top = Row; if (Row >= Top + h) Top = Row - h + 1; if (Col < Left) Left = Col; if (Col >= Left + w) Left = Col - w + 1;
        Top = Math.Clamp(Top, 0, Math.Max(0, Lines.Count - 1));
    }
}
