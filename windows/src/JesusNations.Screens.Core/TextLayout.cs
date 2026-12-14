namespace JesusNations.Screens.Core;

/// Breaking words into lines for text drawn letter by letter (letter spacing): each typed line is kept, and a line too
/// wide for the box breaks at the last space that fits, or mid-word when one word is wider than the box.
public static class TextLayout
{
    /// `width(s)` is how wide a run of letters draws, spacing included.
    public static IReadOnlyList<string> Wrap(string text, double boxWidth, Func<string, double> width) =>
        WrapTyped(text, boxWidth, width).Select(l => l.Text).ToList();

    /// The same lines, each with the typed line (paragraph) it came from.
    public static IReadOnlyList<(string Text, int Paragraph)> WrapTyped(string text, double boxWidth, Func<string, double> width)
    {
        var lines = new List<(string, int)>();
        var para = -1;
        foreach (var typed in text.Replace("\r\n", "\n").Split('\n'))
        {
            para++;
            var rest = typed;
            while (rest.Length > 0 && width(rest) > boxWidth)
            {
                var cut = Fit(rest, boxWidth, width);
                var space = rest.LastIndexOf(' ', Math.Max(0, cut - 1), cut);
                if (cut < rest.Length && rest[cut] == ' ') space = cut;
                var at = space > 0 ? space : Math.Max(1, cut);
                lines.Add((rest[..at].TrimEnd(), para));
                rest = rest[at..].TrimStart(' ');
            }
            lines.Add((rest, para));
        }
        return lines;
    }

    /// How many letters from the start fit in the box.
    private static int Fit(string s, double boxWidth, Func<string, double> width)
    {
        int lo = 0, hi = s.Length;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (width(s[..mid]) <= boxWidth) lo = mid; else hi = mid - 1;
        }
        return lo;
    }
}
