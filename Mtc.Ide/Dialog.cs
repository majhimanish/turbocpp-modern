using Avalonia.Input;
namespace Mtc.Ide;

/// A classic grey text-mode dialog: message, text fields, list, check boxes and buttons.
public sealed class Dialog
{
    public string Title = ""; public List<string> Text = []; public List<(string Label, string Value)> Fields = []; public List<string> Items = [];
    public List<(string Label, bool On)> Checks = []; public string[] Buttons = ["OK"]; public Action<int>? Done; public int Pick;
    int _focus, _x, _y, _w, _h, _top, _listH; bool _fresh = true; string _typed = ""; long _typedAt;
    int NList => Items.Count > 0 ? 1 : 0; int Total => Fields.Count + NList + Checks.Count + Buttons.Length;
    int ListAt => Fields.Count; int CheckAt => Fields.Count + NList; int BtnAt => CheckAt + Checks.Count;
    public void Draw(Screen s)
    {
        if (_fresh && Fields.Count + NList == 0) _focus = BtnAt;
        _w = Math.Clamp(new[] { 34, Title.Length + 14, Text.Select(t => t.Length + 6).DefaultIfEmpty(0).Max(), Items.Select(t => t.Length + 8).DefaultIfEmpty(0).Max(), Fields.Count > 0 ? 58 : 0, Buttons.Sum(b => b.Length + 7) + 4 }.Max(), 20, s.Cols - 4);
        _listH = NList == 0 ? 0 : Math.Min(Items.Count, Math.Max(3, s.Rows - 14 - Text.Count));
        _h = Math.Min(s.Rows - 2, 5 + Text.Count + (Text.Count > 0 ? 1 : 0) + Fields.Count * 3 + (NList == 0 ? 0 : _listH + 3) + Checks.Count);
        _x = (s.Cols - _w) / 2; _y = Math.Max(1, (s.Rows - _h) / 2); s.Box(_x, _y, _w, _h, 15, 7, true, true);
        if (Title != "") s.Put(_x + (_w - Title.Length - 2) / 2, _y, $" {Title} ", 15, 7); s.Put(_x + 2, _y, '[', 15, 7); s.Put(_x + 3, _y, '■', 10, 7); s.Put(_x + 4, _y, ']', 15, 7);
        int y = _y + 1; if (Text.Count > 0) { y++; foreach (var t in Text) s.Put(_x + (Items.Count + Fields.Count > 0 ? 3 : Math.Max(2, (_w - t.Length) / 2)), y++, t.Length > _w - 4 ? t[..(_w - 4)] : t, 0, 7); }
        s.Cursor = null;
        for (int i = 0; i < Fields.Count; i++)
        {
            int lw = Fields[i].Label.Length; s.Fill(_x + lw + 4, y + 1, _w - lw - 7, 1, ' ', 15, 1); s.Put(_x + 3, y + 1, Fields[i].Label, _focus == i ? 15 : 0, 7);
            int room = _w - lw - 10; var v = Fields[i].Value; if (v.Length > room) v = v[^room..]; bool all = _fresh && _focus == i && v != "";
            s.Put(_x + lw + 5, y + 1, v, 15, all ? 2 : 1); if (_focus == i) s.Cursor = (_x + lw + 5 + v.Length, y + 1, false); y += 3;
        }
        if (NList > 0)
        {
            if (Pick < _top) _top = Pick; if (Pick >= _top + _listH) _top = Pick - _listH + 1; s.Fill(_x + 2, y + 1, _w - 4, _listH, ' ', 0, 3);
            for (int i = 0; i < _listH && _top + i < Items.Count; i++) { bool on = _top + i == Pick; s.Put(_x + 3, y + 1 + i, (" " + Items[_top + i]).PadRight(_w - 6)[..(_w - 6)], on ? 15 : 0, on ? 2 : 3); }
            y += _listH + 3;
        }
        for (int i = 0; i < Checks.Count; i++) { s.Put(_x + 3, y, $"[{(Checks[i].On ? 'X' : ' ')}] {Checks[i].Label}", _focus == CheckAt + i ? 15 : 0, 7); y++; }
        int by = _y + _h - 3;
        for (int i = 0, bx = BtnX(0); i < Buttons.Length; bx += Buttons[i].Length + 7, i++)
        {
            bool on = _focus == BtnAt + i || _focus < BtnAt && i == 0; int bw = Buttons[i].Length + 4;
            s.Fill(bx, by, bw, 1, ' ', 0, 2); s.Put(bx + 2, by, Buttons[i], on ? 15 : 0, 2); if (!on) s.Put(bx + 2, by, Buttons[i][0], 14, 2);
            s.Put(bx + bw, by, '▄', 0, 7); for (int k = 1; k <= bw; k++) s.Put(bx + k, by + 1, '▀', 0, 7);
        }
    }
    int BtnX(int n) { int tot = Buttons.Sum(b => b.Length + 7) - 3, x = _x + (_w - tot) / 2; for (int i = 0; i < n; i++) x += Buttons[i].Length + 7; return x; }
    public int? Key(Key k, bool shift)
    {
        switch (k)
        {
            case Avalonia.Input.Key.Escape: return -1;
            case Avalonia.Input.Key.Enter: return _focus >= BtnAt ? _focus - BtnAt : 0;
            case Avalonia.Input.Key.Tab: _focus = (_focus + (shift ? Total - 1 : 1)) % Total; _fresh = _focus < Fields.Count; break;
            case Avalonia.Input.Key.Up when _focus == ListAt && NList > 0: Pick = Math.Max(0, Pick - 1); break;
            case Avalonia.Input.Key.Down when _focus == ListAt && NList > 0: Pick = Math.Min(Items.Count - 1, Pick + 1); break;
            case Avalonia.Input.Key.PageUp when _focus == ListAt && NList > 0: Pick = Math.Max(0, Pick - _listH); break;
            case Avalonia.Input.Key.PageDown when _focus == ListAt && NList > 0: Pick = Math.Min(Items.Count - 1, Pick + _listH); break;
            case Avalonia.Input.Key.Left or Avalonia.Input.Key.Up when _focus > BtnAt: _focus--; break;
            case Avalonia.Input.Key.Right or Avalonia.Input.Key.Down when _focus >= BtnAt && _focus < Total - 1: _focus++; break;
            case Avalonia.Input.Key.Back when _focus < Fields.Count: var f = Fields[_focus]; Fields[_focus] = (f.Label, _fresh || f.Value == "" ? "" : f.Value[..^1]); _fresh = false; break;
            case Avalonia.Input.Key.End or Avalonia.Input.Key.Right when _focus < Fields.Count: _fresh = false; break;
        }
        return null;
    }
    public int? Input(string t)
    {
        if (_focus < Fields.Count) { var f = Fields[_focus]; Fields[_focus] = (f.Label, (_fresh ? "" : f.Value) + t); _fresh = false; return null; }
        if (t == " " && _focus >= CheckAt && _focus < BtnAt) { var c = Checks[_focus - CheckAt]; Checks[_focus - CheckAt] = (c.Label, !c.On); return null; }
        if (t == " " && _focus >= BtnAt) return _focus - BtnAt;
        for (int i = 0; i < Buttons.Length; i++) if (_focus >= BtnAt && Buttons[i].StartsWith(t, StringComparison.OrdinalIgnoreCase)) return i;
        if (NList > 0 && _focus == ListAt) { long now = Environment.TickCount64; _typed = now - _typedAt > 1200 ? t : _typed + t; _typedAt = now; int n = Items.FindIndex(x => x.TrimStart().StartsWith(_typed, StringComparison.OrdinalIgnoreCase)); if (n >= 0) Pick = n; }
        return null;
    }
    public int? Click(int x, int y, bool dbl)
    {
        if (y == _y && x >= _x + 2 && x <= _x + 4) return -1; if (y == _y + _h - 3) for (int i = 0; i < Buttons.Length; i++) if (x >= BtnX(i) && x < BtnX(i) + Buttons[i].Length + 4) return i;
        int ly = _y + 1 + (Text.Count > 0 ? Text.Count + 1 : 0);
        for (int i = 0; i < Fields.Count; i++, ly += 3) if (y >= ly && y < ly + 3) { _focus = i; _fresh = false; return null; }
        if (NList > 0) { if (y > ly && y <= ly + _listH && x > _x + 2 && x < _x + _w - 3) { _focus = ListAt; Pick = Math.Min(Items.Count - 1, _top + y - ly - 1); return dbl ? 0 : null; } ly += _listH + 3; }
        if (y >= ly && y < ly + Checks.Count) { _focus = CheckAt + y - ly; var c = Checks[y - ly]; Checks[y - ly] = (c.Label, !c.On); }
        return null;
    }
}
