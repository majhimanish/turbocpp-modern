using System.Text;
using System.Text.RegularExpressions;
namespace Mtc.Engine;

public static class Dos
{
    public static readonly Encoding Cp437 = Init();
    static Encoding Init() { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(437); }
    public static string ReadSource(string path)
    {
        var b = File.ReadAllBytes(path);
        if (b.Length > 2 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
        int end = Array.IndexOf(b, (byte)0x1A); // DOS end-of-file mark
        return Cp437.GetString(b, 0, end < 0 ? b.Length : end);
    }
    public static bool CanEncode(string s) => Cp437.GetString(Cp437.GetBytes(s)) == s;
    public static List<string> SplitLines(string s)
    {
        var l = s.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        if (l.Count > 1 && l[^1] == "") l.RemoveAt(l.Count - 1);
        return l;
    }
    static readonly Regex Name83 = new(@"^[A-Za-z0-9_\-!#$~]{1,8}(\.[A-Za-z0-9_\-!#$~]{1,3})?$");
    static readonly Regex Device = new(@"^(CON|PRN|AUX|NUL|CLOCK\$|COM\d|LPT\d)$", RegexOptions.IgnoreCase);
    public static bool IsShortName(string name) => Name83.IsMatch(name) && !Device.IsMatch(Path.GetFileNameWithoutExtension(name));
    /// A DOS 8.3 stem for a file, different from every stem already in use.
    public static string ShortStem(string file, ISet<string> used)
    {
        var s = Regex.Replace(Path.GetFileNameWithoutExtension(file).ToUpperInvariant(), "[^A-Z0-9_]", ""); if (s == "") s = "PROGRAM"; if (s.Length > 8) s = s[..8];
        if (Device.IsMatch(s)) s = "_" + s;
        var r = s; for (int i = 1; !used.Add(r); i++) { var n = "~" + i; r = s[..Math.Min(s.Length, 8 - n.Length)] + n; }
        return r;
    }
}
