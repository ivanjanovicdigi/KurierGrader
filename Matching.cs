// =====================================================================
//  Matching: how close a printed line is to the text the assignment asks for.
//
//    Exact    the same text (trailing spaces ignored)                         100 %
//    Near     differs only in letter case, diacritics, spaces or punctuation   75 %
//    Content  the right values are there, the wording/format is different     50 %
//    Partial  only some of the values are there                                25 %
//    None                                                                        0 %
//
//  The percentages are in Settings.cs so they can be changed in one place.
//  "Tokens" are values that must appear: words match at the start of a word, ignoring case
//  and diacritics ("doruc" matches "doručený" but not "nedoručený"); numbers and package codes
//  match exactly ("4" never matches "14", "P1" never matches "P10"). "a|b" means either.
//  Expect.Not lists tokens that must NOT be in a line for the Content level (e.g. "už bol"
//  in the message for a package that is delivered now).
// =====================================================================

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

enum Level { None, Partial, Content, Near, Exact }

record Expect(string Text, string[] Content, string[]? Partial = null, string[]? Not = null);

record BlockMatch(Level Level, string? Problem);

static class Match
{
    public static double Factor(Level l) => l switch
    {
        Level.Exact   => Settings.Exact,
        Level.Near    => Settings.Near,
        Level.Content => Settings.Content,
        Level.Partial => Settings.Partial,
        _ => 0,
    };

    // lower case, no diacritics
    public static string Simplify(string s) =>
        new string(s.Normalize(NormalizationForm.FormD)
            .Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray())
        .ToLowerInvariant();

    // only letters and digits: "P1, 4 kg, doručený." -> "p14kgdoruceny"
    public static string Canon(string s) => new string(Simplify(s).Where(char.IsLetterOrDigit).ToArray());

    public static List<string> Lines(string? text) =>
        (text ?? "").Replace("\r", "").Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim() != "").ToList();

    public static bool Has(string? text, string token) => text != null && token.Split('|').Any(t => HasOne(text, t));

    static bool HasOne(string text, string token)
    {
        // a number on its own: "4" in "P1, 4 kg" but not in "14", "R4" or "1,4"
        if (Regex.IsMatch(token, @"^-?\d+$"))
            return Regex.IsMatch(text, $@"(?<![\p{{L}}\d])(?<!\d[.,]){Regex.Escape(token)}(?!\d|[.,]\d)");
        // a package code like P1 or R5: a word of its own ("P1" is not "P10")
        if (Regex.IsMatch(token, @"^[A-Za-z]\d+$"))
            return Regex.IsMatch(Simplify(text), $@"(?<![\p{{L}}\d]){Regex.Escape(Simplify(token))}(?!\d)");
        // a name or a word: at the start of a word
        return Regex.IsMatch(Simplify(text), $@"(?<![\p{{L}}\d]){Regex.Escape(Simplify(token))}");
    }

    public static Level Line(string actual, Expect e)
    {
        if (actual.TrimEnd() == e.Text) return Level.Exact;
        if (Canon(actual) == Canon(e.Text) && Canon(actual) != "") return Level.Near;
        if (e.Content.Length > 0 && e.Content.All(t => Has(actual, t)) && !(e.Not ?? []).Any(t => Has(actual, t))) return Level.Content;
        if (e.Partial is { Length: > 0 } && e.Partial.All(t => Has(actual, t))) return Level.Partial;
        return Level.None;
    }

    // The best line of the output for one expected line.
    public static (Level Level, string? Line) Best(string output, Expect e)
    {
        var lines = Lines(output);
        if (lines.Count == 0) return (Level.None, null);
        var best = lines.Select(l => (Level: Line(l, e), Line: (string?)l)).MaxBy(x => x.Level);
        // a one-line answer split over several lines still shows the values
        if (best.Level < Level.Content && lines.Count > 1 && e.Content.Length > 0 && e.Content.All(t => Has(output, t))
            && !(e.Not ?? []).Any(t => Has(output, t)))
            return (Level.Content, string.Join(" / ", lines));
        return best;
    }

    // Several expected lines in this order. Extra lines lower an exact match to Near
    // unless allowExtra (e.g. when another check already looks at them).
    public static BlockMatch Block(string output, IList<Expect> expected, bool allowExtra = false)
    {
        var lines = Lines(output);
        if (expected.Count == 0)
            return lines.Count == 0 ? new(Level.Exact, null) : new(allowExtra ? Level.Exact : Level.Near, $"vypisuje navyše: {Quote(lines[0])}");

        var used = new HashSet<int>();
        var worst = Level.Exact;
        string? problem = null;
        foreach (var e in expected)
        {
            var (level, index) = lines.Select((l, i) => (Level: used.Contains(i) ? Level.None : Line(l, e), i))
                                      .DefaultIfEmpty((Level.None, -1)).MaxBy(x => x.Item1);
            if (level > Level.None) used.Add(index);
            if (level < worst)
            {
                worst = level;
                problem = level == Level.None
                    ? $"chýba riadok {Quote(e.Text)}"
                    : $"riadok sa líši: očakávané {Quote(e.Text)}, vypísané {Quote(lines[index])}";
            }
        }
        var extra = lines.Where((l, i) => !used.Contains(i) && l.Any(char.IsLetterOrDigit)).ToList();
        if (!allowExtra && extra.Count > 0 && worst > Level.Near)
        {
            worst = Level.Near;
            problem = $"vypisuje navyše: {Quote(extra[0])}";
        }
        else if (!allowExtra && extra.Count > 0 && problem != null)
            problem += $"; navyše: {Quote(extra[0])}";

        // the right lines in a different order
        if (worst == Level.Exact && !lines.Where((l, i) => used.Contains(i)).SequenceEqual(expected.Select(e => e.Text)))
            return new(Level.Near, "balíky sú v inom poradí");
        return new(worst, problem);
    }

    public static string Quote(string? s)
    {
        s = (s ?? "").Trim();
        if (s.Length > 90) s = s[..90] + "…";
        return $"„{s}“";
    }

    // ---------- the package lines ----------
    // A: "P1, 4 kg, doručený"   B: "P1, 4 kg, doručený, Ján Kováč, Nitra"
    public static string State(bool delivered) => delivered ? "doručený" : "nedoručený";
    public static string StateTokens(bool delivered) => delivered ? "doruc|true|ano" : "nedoruc|false|nie";

    public static Expect PackageLine(Pkg p) => Settings.IsB
        ? new($"{p.Code}, {p.Kg} kg, {State(p.Delivered)}, {p.Name}, {p.City}",
              [p.Code, p.Kg.ToString(), StateTokens(p.Delivered), p.Surname, p.City],
              [p.Code, p.Kg.ToString()])
        : new($"{p.Code}, {p.Kg} kg, {State(p.Delivered)}",
              [p.Code, p.Kg.ToString(), StateTokens(p.Delivered)],
              [p.Code, p.Kg.ToString()]);

    public static List<Expect> PackageLines(string dataset, Func<Pkg, bool>? pick = null) =>
        Probe.Datasets[dataset].Where(pick ?? (_ => true)).Select(PackageLine).ToList();

    // ---------- sample run diff (longest common subsequence of lines) ----------
    public static (int Same, List<(char Kind, string Line)> Diff) Diff(IList<string> expected, IList<string> actual)
    {
        int n = expected.Count, m = actual.Count;
        var dp = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                dp[i, j] = expected[i] == actual[j] ? dp[i + 1, j + 1] + 1 : Math.Max(dp[i + 1, j], dp[i, j + 1]);

        var diff = new List<(char, string)>();
        int a = 0, b = 0;
        while (a < n || b < m)
        {
            if (a < n && b < m && expected[a] == actual[b]) { diff.Add((' ', expected[a])); a++; b++; }
            else if (b < m && (a == n || dp[a, b + 1] >= dp[a + 1, b])) { diff.Add(('+', actual[b])); b++; }
            else { diff.Add(('-', expected[a])); a++; }
        }
        return (dp[0, 0], diff);
    }
}
