using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
namespace Mtc.Ide;

public record struct Cell(char Ch, byte Fg, byte Bg);

/// A text-mode screen drawn natively: a grid of character cells in the 16 classic colours.
public class Screen : Control
{
    static readonly IBrush[] Pal = new uint[] { 0x000000, 0x0000AA, 0x00AA00, 0x00AAAA, 0xAA0000, 0xAA00AA, 0xAA5500, 0xAAAAAA, 0x555555, 0x5555FF, 0x55FF55, 0x55FFFF, 0xFF5555, 0xFF55FF, 0xFFFF55, 0xFFFFFF }
        .Select(c => (IBrush)new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromUInt32(0xFF000000 | c))).ToArray();
    // DOS shows control codes 1-31 as symbols.
    const string Low = " ☺☻♥♦♣♠•◘○◙♂♀♪♫☼►◄↕‼¶§▬↨↑↓→←∟↔▲▼";
    static readonly Typeface Face = new(new FontFamily("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, Liberation Mono, monospace"));
    double _size = 18; protected double Cw, Ch; Cell[] _c = [];
    public int Cols { get; private set; } = 80; public int Rows { get; private set; } = 25;
    public new (int X, int Y, bool Block)? Cursor; public bool CursorOn = true;

    public Screen() { Focusable = true; Measure(); }
    void Measure() { var t = Text("MMMMMMMMMM", 7); Cw = t.WidthIncludingTrailingWhitespace / 10; Ch = Math.Ceiling(t.Height); }
    FormattedText Text(string s, int fg) => new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, _size, Pal[fg]);
    public double Zoom { get => _size; set { _size = Math.Clamp(value, 9, 48); Measure(); Layout2(Bounds.Size); } }
    protected override void OnSizeChanged(SizeChangedEventArgs e) { base.OnSizeChanged(e); Layout2(e.NewSize); }
    void Layout2(Size s) { Cols = Math.Max(40, (int)(s.Width / Cw)); Rows = Math.Max(12, (int)(s.Height / Ch)); _c = new Cell[Cols * Rows]; Redraw(); }
    public void Redraw() { if (_c.Length != Cols * Rows) _c = new Cell[Cols * Rows]; Paint(); InvalidateVisual(); }
    protected virtual void Paint() { }
    public (int X, int Y) CellAt(Point p) => (Math.Clamp((int)((p.X - Ox) / Cw), 0, Cols - 1), Math.Clamp((int)((p.Y - Oy) / Ch), 0, Rows - 1));
    double Ox => Math.Max(0, Math.Floor((Bounds.Width - Cols * Cw) / 2)); double Oy => Math.Max(0, Math.Floor((Bounds.Height - Rows * Ch) / 2));

    public void Put(int x, int y, char ch, int fg, int bg) { if (ch is > '\0' and < ' ') ch = Low[ch]; if (x >= 0 && y >= 0 && x < Cols && y < Rows) _c[y * Cols + x] = new(ch, (byte)fg, (byte)bg); }
    public void Put(int x, int y, string s, int fg, int bg) { foreach (var ch in s) Put(x++, y, ch, fg, bg); }
    public void Fill(int x, int y, int w, int h, char ch, int fg, int bg) { for (int j = y; j < y + h; j++) for (int i = x; i < x + w; i++) Put(i, j, ch, fg, bg); }
    public void Box(int x, int y, int w, int h, int fg, int bg, bool shadow = false, bool dbl = false)
    {
        Fill(x, y, w, h, ' ', fg, bg); var q = dbl ? "═║╔╗╚╝" : "─│┌┐└┘";
        for (int i = x + 1; i < x + w - 1; i++) { Put(i, y, q[0], fg, bg); Put(i, y + h - 1, q[0], fg, bg); }
        for (int j = y + 1; j < y + h - 1; j++) { Put(x, j, q[1], fg, bg); Put(x + w - 1, j, q[1], fg, bg); }
        Put(x, y, q[2], fg, bg); Put(x + w - 1, y, q[3], fg, bg); Put(x, y + h - 1, q[4], fg, bg); Put(x + w - 1, y + h - 1, q[5], fg, bg);
        if (shadow) { for (int j = y + 1; j <= y + h; j++) { Dim(x + w, j); Dim(x + w + 1, j); } for (int i = x + 2; i < x + w; i++) Dim(i, y + h); }
    }
    void Dim(int x, int y) { if (x < Cols && y < Rows) { ref var c = ref _c[y * Cols + x]; c = new(c.Ch, 8, 0); } }

    // Which arms (left, right, up, down) each line character has.
    static int Arms(char c) => c switch { '─' => 3, '│' => 12, '┌' => 10, '┐' => 9, '└' => 6, '┘' => 5, '├' => 14, '┤' => 13, '┬' => 11, '┴' => 7, '┼' => 15, _ => 0 };
    public override void Render(DrawingContext g)
    {
        g.FillRectangle(Pal[0], new Rect(Bounds.Size));
        double ox = Ox, oy = Oy;
        // Stretch edge cells to the window edge, so resizing never shows a black border.
        double X(int c) => c == 0 ? 0 : c == Cols ? Bounds.Width : Math.Round(ox + c * Cw);
        double Y(int r) => r == 0 ? 0 : r == Rows ? Bounds.Height : oy + r * Ch;
        using var _ = g.PushRenderOptions(new RenderOptions { EdgeMode = EdgeMode.Aliased });
        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Cols;)
            {
                int s = x; byte bg = _c[y * Cols + x].Bg; while (x < Cols && _c[y * Cols + x].Bg == bg) x++;
                g.FillRectangle(Pal[bg], new Rect(X(s), Y(y), X(x) - X(s), Y(y + 1) - Y(y)));
            }
        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Cols;)
            {
                var c = _c[y * Cols + x]; double px = ox + x * Cw, py = oy + y * Ch; int arms = Arms(c.Ch);
                if (arms != 0)
                {
                    double mx = Math.Floor(px + Cw / 2), my = Math.Floor(py + Ch / 2), t = Math.Max(1, Math.Round(_size / 14)); var b = Pal[c.Fg];
                    if ((arms & 1) != 0) g.FillRectangle(b, new Rect(px, my, mx + t - px, t)); if ((arms & 2) != 0) g.FillRectangle(b, new Rect(mx, my, px + Cw - mx + 1, t));
                    if ((arms & 4) != 0) g.FillRectangle(b, new Rect(mx, py, t, my + t - py)); if ((arms & 8) != 0) g.FillRectangle(b, new Rect(mx, my, t, py + Ch - my));
                    x++; continue;
                }
                if (c.Ch is '═' or '║' or '╔' or '╗' or '╚' or '╝')
                {
                    double t = Math.Max(1, Math.Round(_size / 14)), gap = t + 1, mx = Math.Floor(px + Cw / 2), my = Math.Floor(py + Ch / 2); var b = Pal[c.Fg];
                    void H(double at, double from, double to) => g.FillRectangle(b, new Rect(from, at, to - from, t)); void V(double at, double from, double to) => g.FillRectangle(b, new Rect(at, from, t, to - from));
                    if (c.Ch == '═') { H(my - gap, px, px + Cw + 1); H(my + gap, px, px + Cw + 1); } else if (c.Ch == '║') { V(mx - gap, py, py + Ch); V(mx + gap, py, py + Ch); }
                    else
                    {
                        int sx = c.Ch is '╔' or '╚' ? 1 : -1, sy = c.Ch is '╔' or '╗' ? 1 : -1; // where the corner opens
                        foreach (var k in new[] { -1, 1 }) { double cx = mx + k * sx * gap, cy = my + k * sy * gap; if (sx > 0) H(cy, cx, px + Cw + 1); else H(cy, px, cx + t); if (sy > 0) V(cx, cy, py + Ch); else V(cx, py, cy + t); }
                    }
                    x++; continue;
                }
                if (c.Ch is '▄' or '▀' or '▌' or '▐')
                {
                    double x0 = X(x), x1 = X(x + 1), y0 = Y(y), y1 = Y(y + 1), xm = Math.Round((x0 + x1) / 2), ym = Math.Round((y0 + y1) / 2);
                    g.FillRectangle(Pal[c.Fg], c.Ch switch { '▄' => new Rect(x0, ym, x1 - x0, y1 - ym), '▀' => new Rect(x0, y0, x1 - x0, ym - y0), '▌' => new Rect(x0, y0, xm - x0, y1 - y0), _ => new Rect(xm, y0, x1 - xm, y1 - y0) });
                    x++; continue;
                }
                if (c.Ch is '░' or '▒' or '█')
                {
                    using (g.PushOpacity(c.Ch == '█' ? 1 : c.Ch == '▒' ? 0.55 : 0.35)) g.FillRectangle(Pal[c.Fg], new Rect(X(x), Y(y), X(x + 1) - X(x), Y(y + 1) - Y(y)));
                    x++; continue;
                }
                if (c.Ch is ' ' or '\0') { x++; continue; }
                int s = x; bool ascii = c.Ch < 127;
                do x++; while (ascii && x < Cols && _c[y * Cols + x] is { } n && n.Fg == c.Fg && n.Ch >= ' ' && n.Ch < 127);
                g.DrawText(Text(new string(Enumerable.Range(s, x - s).Select(i => _c[y * Cols + i].Ch).ToArray()), c.Fg), new Point(px, py));
            }
        if (Cursor is { } cu && CursorOn)
        {
            double h = cu.Block ? Ch : Math.Max(2, Ch / 7);
            g.FillRectangle(Pal[15], new Rect(ox + cu.X * Cw, oy + (cu.Y + 1) * Ch - h, Cw, h));
        }
    }
}
