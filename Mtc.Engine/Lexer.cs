using System.Text.RegularExpressions;
namespace Mtc.Engine;

public enum Tk { Word, Keyword, Str, Num, Op, Comment, Directive }
public readonly record struct Token(Tk Kind, string Text, int Start);

public static class Lexer
{
    static readonly HashSet<string> Keywords = new(("asm auto break case catch cdecl char class const continue _cs default delete do double _ds else enum _es export extern far _fastcall float for friend goto " +
        "huge if inline int interrupt _loadds long near new operator pascal private protected public register return _saveregs _seg short signed sizeof _ss static struct switch template this typedef union unsigned virtual void volatile while").Split(' '));

    /// Splits one line into tokens. inComment carries a /* comment */ from line to line.
    public static List<Token> Scan(string s, ref bool inComment)
    {
        var r = new List<Token>(); int i = 0;
        while (i < s.Length)
        {
            int b = i; char c = s[i];
            if (inComment || c == '/' && i + 1 < s.Length && s[i + 1] == '*')
            {
                int e = s.IndexOf("*/", inComment ? i : i + 2, StringComparison.Ordinal); inComment = e < 0; i = e < 0 ? s.Length : e + 2; r.Add(new(Tk.Comment, s[b..i], b)); continue;
            }
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < s.Length && s[i + 1] == '/') { r.Add(new(Tk.Comment, s[i..], b)); break; }
            if (c is '"' or '\'') { i++; while (i < s.Length && s[i] != c) i += s[i] == '\\' ? 2 : 1; i = Math.Min(s.Length, i + 1); r.Add(new(Tk.Str, s[b..i], b)); continue; }
            if (c == '#' && s[..i].Trim() == "") { i++; while (i < s.Length && char.IsWhiteSpace(s[i])) i++; while (i < s.Length && char.IsAsciiLetter(s[i])) i++; r.Add(new(Tk.Directive, s[b..i], b)); continue; }
            if (char.IsAsciiLetter(c) || c == '_') { while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] == '_')) i++; var w = s[b..i]; r.Add(new(Keywords.Contains(w) ? Tk.Keyword : Tk.Word, w, b)); continue; }
            if (char.IsAsciiDigit(c) || c == '.' && i + 1 < s.Length && char.IsAsciiDigit(s[i + 1])) { while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] == '.' || s[i] is '+' or '-' && s[i - 1] is 'e' or 'E' && !s[b..i].StartsWith("0x", StringComparison.OrdinalIgnoreCase))) i++; r.Add(new(Tk.Num, s[b..i], b)); continue; }
            i++; r.Add(new(Tk.Op, s[b..i], b));
        }
        return r;
    }
    public static List<Token> Scan(string s) { bool c = false; return Scan(s, ref c); }
}

/// Optional notes on what a modern compiler would do differently.
public static class ModernNotes
{
    static readonly (Regex Find, string Note)[] Rules =
    [
        (new(@"^\s*#\s*include\s*<(iostream|fstream|iomanip|strstrea|new)\.h>", RegexOptions.IgnoreCase), "Modern C++ uses <$1> without .h, and std:: before names like cout"),
        (new(@"^\s*#\s*include\s*<(conio|graphics|dos|bios|alloc|mem|dir)\.h>", RegexOptions.IgnoreCase), "<$1.h> is not part of standard C or C++"),
        (new(@"\bvoid\s+main\s*\("), "Standard C and C++ need int main(), not void main()"),
        (new(@"^\s*main\s*\("), "Modern C++ needs a return type: int main()"),
        (new(@"\bgets\s*\("), "gets() was removed from C and C++ because it can overrun the buffer; use fgets()"),
        (new(@"\bfflush\s*\(\s*stdin\s*\)"), "fflush(stdin) is undefined in standard C"),
        (new(@"\b(far|near|huge)\b\s*\*"), "$1 pointers exist only in 16-bit DOS compilers")
    ];
    public static IEnumerable<Diagnostic> For(string file, IReadOnlyList<string> lines)
    {
        bool comment = false; var seen = new HashSet<string>(); var loops = new Dictionary<string, int>();
        for (int i = 0; i < lines.Count; i++)
        {
            var t = Lexer.Scan(lines[i], ref comment); var l = lines[i].ToCharArray();
            foreach (var x in t.Where(x => x.Kind is Tk.Comment || x.Kind == Tk.Str && t[0].Kind != Tk.Directive)) Array.Fill(l, ' ', x.Start, x.Text.Length);
            var code = new string(l);
            foreach (var (find, note) in Rules) if (find.Match(code) is { Success: true } m && m.Result(note) is var n && seen.Add(n)) yield return new(file, i + 1, 1, n, Severity.Note);
        }
    }
}
