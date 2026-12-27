using System.Text;
namespace Mtc.Engine;

public sealed record Span(string Text, int Link = -1, bool Code = false);
public sealed record Topic(int Id, string Title, List<List<Span>> Lines);

/// Reads TCHELP.TCH, the help file in the user's own copy of Turbo C++.
public sealed class HelpBook(Func<string> path)
{
    byte[] _d = []; int[] _at = []; byte[] _tab = []; int _main; string? _loaded;
    readonly SortedDictionary<string, int> _index = new(StringComparer.Ordinal);
    int W(int p) => p + 1 < _d.Length ? _d[p] | _d[p + 1] << 8 : 0;
    bool Load()
    {
        var f = path(); if (_loaded == f && _at.Length > 0) return true; if (!File.Exists(f)) return false;
        try
        {
            _d = File.ReadAllBytes(f); _index.Clear(); _at = []; int p = _d.AsSpan().IndexOf((ReadOnlySpan<byte>)[0x34, 0x01]) + 2; if (p < 2) return false;
            while (p + 3 < _d.Length && _d[p] != 2)
            {
                int type = _d[p], len = W(p + 1), b = p + 3;
                if (type == 0) _main = W(b + 2);
                else if (type == 5) _tab = _d[(b + 1)..(b + 15)];
                else if (type == 1) { _at = new int[W(b)]; for (int i = 0; i < _at.Length; i++) { int q = b + 2 + i * 3; _at[i] = _d[q] | _d[q + 1] << 8 | _d[q + 2] << 16; } }
                else if (type == 4) { int q = b + 2; var prev = ""; for (int i = W(b); i > 0; i--) { int n = _d[q] & 31, keep = _d[q] >> 5; prev = prev[..Math.Min(keep, prev.Length)] + Dos.Cp437.GetString(_d, q + 1, n); q += n + 1; _index.TryAdd(prev, W(q)); q += 2; } }
                p = b + len;
            }
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or IOException) { _at = []; return false; }
        _loaded = f; return _at.Length > 0;
    }
    public IReadOnlyList<string> Index => Load() ? _index.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList() : [];
    public Topic? Contents => Load() ? Get(_main) : null;
    public Topic? Word(string w)
    {
        if (w == "" || !Load()) return null; if (_index.TryGetValue(w, out var c)) return Get(c);
        var k = _index.Keys.FirstOrDefault(x => x.Equals(w, StringComparison.OrdinalIgnoreCase)); return k == null ? null : Get(_index[k]);
    }
    /// Finds the help page for a compiler message, by the words in its page title.
    public Topic? Message(string msg)
    {
        if (!Load()) return null; msg = System.Text.RegularExpressions.Regex.Replace(msg, "^Undefined symbol .* in module .*$", "Undefined symbol in module"); _messages ??= Messages(); static string Key(string s) => new(s.ToLowerInvariant().Where(char.IsLetter).ToArray());
        var m = Key(System.Text.RegularExpressions.Regex.Replace(msg, @"'[^']*'|\bin function .*$", "")); if (m.Length < 5) return null;
        foreach (var fit in new Func<string, bool>[] { k => k == m, m.StartsWith, k => k.StartsWith(m) })
            if (_messages.Where(x => x.Key.Length >= 5 && fit(x.Key)).OrderByDescending(x => x.Key.Length).FirstOrDefault() is { Key: not null } hit) return Get(hit.Id);
        return null;
    }
    List<(string Key, int Id)>? _messages;
    List<(string, int)> Messages()
    {
        // Message pages have a one-line title with a line of blocks under it.
        var r = new List<(string, int)>();
        for (int i = 1; i < _at.Length; i++)
        {
            int p = _at[i]; if (p <= 0 || p + 3 > _d.Length || _d[p] != 2 || W(p + 1) > 1200) continue; var l = Decode(p).Split('\0'); int t = Array.FindIndex(l, x => x.Contains('▀')) - 1;
            if (t is < 0 or > 3 || l[t].Contains('▌')) continue;
            var title = System.Text.RegularExpressions.Regex.Replace(l[t], @"'[^']*'|\bXXXX+\b", "").ToLowerInvariant(); r.Add((new string(title.Where(char.IsLetter).ToArray()), i));
        }
        return r;
    }
    string Decode(int p)
    {
        int len = W(p + 1), i = (p + 3) * 2, end = Math.Min(_d.Length, p + 3 + len) * 2, rep = 1; var o = new List<byte>();
        int Nib() { if (i >= end) return 0; int v = (i & 1) == 0 ? _d[i / 2] & 15 : _d[i / 2] >> 4; i++; return v; }
        while (i < end)
        {
            int n = Nib(); byte c; if (n == 14) { rep = Nib() + 2; continue; }
            if (n == 15) { if (i + 1 >= end) break; int lo = Nib(); c = (byte)(lo | Nib() << 4); } else c = _tab[n];
            for (; rep > 0; rep--) o.Add(c); rep = 1;
        }
        return Dos.Cp437.GetString(o.ToArray());
    }
    public Topic? Get(int id)
    {
        if (!Load() || id < 0 || id >= _at.Length) return null; int p = _at[id]; if (p <= 0 || p + 3 > _d.Length || _d[p] != 2) return null;
        var links = new Queue<int>(); int k = p + 3 + W(p + 1); if (k + 9 < _d.Length && _d[k] == 3) for (int i = 0, n = W(k + 7); i < n; i++) links.Enqueue(W(k + 9 + i * 2));
        var lines = new List<List<Span>>(); var title = ""; 
        bool link = false, code = false;
        foreach (var raw in Decode(p).TrimEnd('\0', '\x01', ' ').Split('\0'))
        {
            var row = new List<Span>(); var sb = new StringBuilder();
            void Flush() { if (sb.Length > 0) row.Add(new(sb.ToString(), link && links.Count > 0 ? links.Dequeue() : -1, code)); sb.Clear(); }
            foreach (var ch in raw) switch (ch) { case '\x02': Flush(); link = !link; break; case '\x05': Flush(); code = !code; break; case < ' ': break; default: sb.Append(ch); break; }
            Flush(); link = false; lines.Add(row); var plain = string.Concat(row.Select(s => s.Text)); if (title == "" && plain.Contains("■■ -w")) { } else if (title == "" && plain.Any(char.IsLetterOrDigit)) title = plain.Split('▐')[0].Trim(' ', '▌', '.', '■');
        }
        return new(id, title, lines);
    }
}
