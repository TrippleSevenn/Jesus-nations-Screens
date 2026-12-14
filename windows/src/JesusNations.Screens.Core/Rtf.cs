using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// RTF (as ProPresenter keeps a slide's words) to plain text and a text style.
///
/// The Mac app hands the RTF to the system's reader; Windows has none to share, so this is a small reader of its
/// own that knows what slide words need: the font and colour tables, Unicode and code page escapes, paragraph and
/// line breaks, and the first run's font, size, colour, weight, alignment and raised (verse number) state.
public static class Rtf
{
    /// The look of a run of characters, with the paragraph settings it sits in.
    public readonly record struct Format(int Font, double Size, int Color, bool Bold, bool Italic, bool Raised,
        bool Shadow, HAlign Align, double Leading);

    public readonly record struct Run(int Start, int Length, Format Format);

    /// RTF read into its words (paragraphs as "\n", line breaks as U+2028, as the Mac's reader gives them) and the
    /// runs of characters that share one look.
    public sealed class Document
    {
        public string Text { get; }
        public IReadOnlyList<Run> Runs { get; }
        public IReadOnlyDictionary<int, string> Fonts { get; }
        public IReadOnlyList<Rgba?> Colors { get; }

        internal Document(string text, IReadOnlyList<Run> runs, IReadOnlyDictionary<int, string> fonts, IReadOnlyList<Rgba?> colors)
        {
            Text = text; Runs = runs; Fonts = fonts; Colors = colors;
        }
    }

    /// A text style as the Mac's TextStyle encodes it, with the parts an import sets.
    public sealed class Style
    {
        public string Font { get; set; } = "Figtree";
        public int Weight { get; set; } = 700;
        public bool Italic { get; set; }
        public double Size { get; set; } = 88;
        public Rgba Color { get; set; } = Rgba.White;
        public HAlign HAlign { get; set; } = HAlign.Center;
        public VAlign VAlign { get; set; } = VAlign.Middle;
        public double LineSpacing { get; set; } = 8;
        public bool Shadow { get; set; } = true;

        /// Every key the Mac's encoder writes for a TextStyle with no effects (optional ones left out, as it does).
        public JsonObject ToJson() => new()
        {
            ["font"] = Font,
            ["weight"] = Weight,
            ["italic"] = Italic,
            ["size"] = Size,
            ["color"] = Color.ToJson(),
            ["hAlign"] = HAlign switch { HAlign.Leading => "leading", HAlign.Trailing => "trailing", _ => "center" },
            ["vAlign"] = VAlign switch { VAlign.Top => "top", VAlign.Bottom => "bottom", _ => "middle" },
            ["lineSpacing"] = LineSpacing,
            ["uppercase"] = false,
            ["shadow"] = Shadow,
            ["outline"] = 0,
            ["outlineColor"] = Rgba.Black.ToJson(),
            ["shrinkToFit"] = true,
            ["tracking"] = 0,
            ["capitalization"] = "asTyped",
            ["list"] = "none",
        };
    }

    // MARK: Reading

    /// The RTF read, or null when it does not look whole (see Sanitized).
    public static Document? Read(byte[] data)
    {
        var safe = Sanitized(data);
        return safe is null ? null : new Parser(safe).Parse();
    }

    /// Balanced braces, starts with `{\rtf`, ends at the closing brace, and the `{\*\expandedcolortbl ...}` group
    /// removed (it only repeats the colour table with a colour space). Null when the RTF is damaged.
    public static byte[]? Sanitized(byte[] b)
    {
        var head = "{\\rtf"u8;
        if (b.Length < 7 || !b.AsSpan().StartsWith(head)) return null;
        const byte open = (byte)'{', close = (byte)'}', slash = (byte)'\\';
        var depth = 0;
        var i = 0;
        var end = -1;
        while (i < b.Length)
        {
            var c = b[i];
            if (c == slash) { i += 2; continue; }
            if (c == 0) return null;
            if (c == open) depth++;
            if (c == close)
            {
                depth--;
                if (depth == 0) { end = i; break; }
                if (depth < 0) return null;
            }
            i++;
        }
        if (end <= 0) return null;
        var output = b.AsSpan(0, end + 1).ToArray();
        var start = output.AsSpan().IndexOf("{\\*\\expandedcolortbl"u8);
        if (start >= 0)
        {
            int d = 0, j = start;
            while (j < output.Length)
            {
                if (output[j] == slash) { j += 2; continue; }
                if (output[j] == open) d++;
                if (output[j] == close) { d--; if (d == 0) break; }
                j++;
            }
            if (j >= output.Length) return null;
            output = [.. output.AsSpan(0, start), .. output.AsSpan(j + 1)];
        }
        return output;
    }

    /// The words, with line and paragraph separators as newlines and trailing blank space removed.
    public static string PlainText(byte[] data) =>
        Read(data) is { } d ? Text(d) : Clean(Strip(Encoding.UTF8.GetString(data)));

    /// The words of a read document. A raised verse number ("1James") gets a space after it, since the raise is lost.
    public static string Text(Document d)
    {
        var sb = new StringBuilder();
        var s = d.Text;
        foreach (var r in d.Runs)
        {
            var run = s.Substring(r.Start, r.Length);
            sb.Append(run);
            var end = r.Start + r.Length;
            if (r.Format.Raised && run.Length > 0 && run.All(c => char.IsDigit(c) || c == ':' || c == '-') && end < s.Length
                && !char.IsWhiteSpace(s[end]))
                sb.Append(' ');
        }
        return Clean(sb.ToString());
    }

    public static string Clean(string s)
    {
        var t = s.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\u2028", "\n").Replace("\u2029", "\n")
            .Replace("\u00A0", " ").Replace("\uFFFC", "")
            .Replace("\u200B", "")      // zero width marks ProPresenter leaves at chord anchors
            .Replace("\u200C", "").Replace("\u200D", "").Replace("\uFEFF", "");
        t = string.Join("\n", t.Split('\n').Select(l => l.Trim()));
        return t.Trim();
    }

    /// The style of the first run that holds words. Sizes are in the source's points; `scale` converts them to the
    /// 1920 by 1080 canvas.
    public static Style? StyleOf(Document d, double scale = 1)
    {
        if (d.Text.Length == 0 || d.Runs.Count == 0) return null;
        var at = 0;
        while (at < d.Text.Length && char.IsWhiteSpace(d.Text[at])) at++;
        if (at >= d.Text.Length) at = 0;
        var f = d.Runs.FirstOrDefault(r => at >= r.Start && at < r.Start + r.Length).Format;
        if (d.Runs.All(r => !(at >= r.Start && at < r.Start + r.Length))) f = d.Runs[0].Format;

        var st = new Style { Shadow = f.Shadow };
        if (d.Fonts.TryGetValue(f.Font, out var name) && name.Length > 0)
        {
            st.Font = Family(name);
            var w = WeightNamed(name);
            st.Weight = w == 400 && f.Bold ? 700 : w;
            var lower = name.ToLowerInvariant();
            st.Italic = f.Italic || lower.Contains("italic") || lower.Contains("oblique");
        }
        else
        {
            st.Font = "Helvetica";     // what the Mac's reader falls back to when no font is named
            st.Weight = f.Bold ? 700 : 400;
            st.Italic = f.Italic;
        }
        st.Size = Math.Max(8, Math.Round(f.Size * scale, MidpointRounding.AwayFromZero));
        if (f.Color > 0 && f.Color < d.Colors.Count && d.Colors[f.Color] is { } c) st.Color = c;
        st.HAlign = f.Align;
        st.LineSpacing = f.Leading * scale;
        return st;
    }

    /// A font's family from its name: "Montserrat-SemiBold" is Montserrat.
    public static string Family(string fontName)
    {
        var dash = fontName.IndexOf('-');
        return dash > 0 ? fontName[..dash] : fontName;
    }

    /// 100 to 900, from a font's name.
    public static int WeightNamed(string name)
    {
        var n = name.ToLowerInvariant();
        (string, int)[] table =
        [
            ("thin", 100), ("extralight", 200), ("ultralight", 200), ("light", 300), ("medium", 500), ("semibold", 600),
            ("demibold", 600), ("extrabold", 800), ("ultrabold", 800), ("heavy", 900), ("black", 900), ("bold", 700),
        ];
        foreach (var (k, v) in table) if (n.Contains(k)) return v;
        return 400;
    }

    // MARK: Last resort

    /// When the RTF is damaged: drop groups like the font table, control words and braces, and keep the rest.
    public static string Strip(string rtf)
    {
        var output = new StringBuilder();
        var depthSkip = new Stack<bool>();
        var skip = false;
        var i = 0;
        while (i < rtf.Length)
        {
            var c = rtf[i];
            if (c == '{')
            {
                depthSkip.Push(skip);
                var rest = rtf.AsSpan(i + 1);
                if (rest.StartsWith("\\fonttbl") || rest.StartsWith("\\colortbl") || rest.StartsWith("\\*")
                    || rest.StartsWith("\\stylesheet") || rest.StartsWith("\\expandedcolortbl") || rest.StartsWith("\\info"))
                    skip = true;
                i++;
            }
            else if (c == '}')
            {
                skip = depthSkip.Count > 0 ? depthSkip.Pop() : false;
                i++;
            }
            else if (c == '\\')
            {
                var j = i + 1;
                if (j >= rtf.Length) break;
                var n = rtf[j];
                if (n is '\\' or '{' or '}')
                {
                    if (!skip) output.Append(n);
                    i = j + 1; continue;
                }
                if (n is '\n' or '\r')
                {
                    if (!skip) output.Append('\n');
                    i = j + 1; continue;
                }
                if (n == '\'')
                {
                    var hexEnd = Math.Min(j + 3, rtf.Length);
                    if (!skip && byte.TryParse(rtf.AsSpan(j + 1, hexEnd - j - 1), NumberStyles.HexNumber, null, out var v))
                        output.Append(Decode(Cp1252, v));
                    i = hexEnd; continue;
                }
                var word = new StringBuilder();
                while (j < rtf.Length && char.IsLetter(rtf[j])) word.Append(rtf[j++]);
                var num = new StringBuilder();
                if (j < rtf.Length && rtf[j] == '-') num.Append(rtf[j++]);
                while (j < rtf.Length && char.IsDigit(rtf[j])) num.Append(rtf[j++]);
                if (j < rtf.Length && rtf[j] == ' ') j++;
                if (!skip)
                {
                    switch (word.ToString())
                    {
                        case "par" or "line": output.Append('\n'); break;
                        case "tab": output.Append('\t'); break;
                        case "u":
                            if (int.TryParse(num.ToString(), out var u))
                            {
                                var code = u < 0 ? u + 65536 : u;
                                if (code is >= 0 and <= 0xFFFF) output.Append((char)code);
                            }
                            break;
                    }
                }
                i = j;
            }
            else
            {
                if (!skip && c != '\n' && c != '\r') output.Append(c);
                i++;
            }
        }
        return output.ToString();
    }

    // MARK: Code pages

    private static readonly Encoding Cp1252 = CodePage(1252) ?? Encoding.Latin1;

    private static Encoding? CodePage(int cp)
    {
        try { return CodePagesEncodingProvider.Instance.GetEncoding(cp) ?? Encoding.GetEncoding(cp); }
        catch { return null; }
    }

    private static string Decode(Encoding e, byte v)
    {
        try { return e.GetString([v]); } catch { return ((char)v).ToString(); }
    }

    // MARK: The reader

    private sealed class Parser
    {
        private enum Dest { Text, Skip, FontTable, ColorTable }

        private static readonly Format Default = new(0, 12, 0, false, false, false, false, HAlign.Leading, 0);

        private static readonly HashSet<string> Skipped =
        [
            "stylesheet", "info", "pict", "header", "headerl", "headerr", "headerf", "footer", "footerl", "footerr",
            "footerf", "footnote", "object", "listtable", "listoverridetable", "revtbl", "rsidtbl", "generator",
            "themedata", "colorschememapping", "latentstyles", "datastore", "xmlnstbl", "mmathPr", "expandedcolortbl",
            "fldinst", "bkmkstart", "bkmkend", "xe", "tc", "nonshppict",
        ];

        private readonly byte[] b;
        private int i;
        private readonly StringBuilder text = new();
        private readonly List<(int Start, Format Format)> runStarts = new();
        private readonly Stack<(Format, Dest)> stack = new();
        private Format fmt = Default;
        private Dest dest = Dest.Text;
        private readonly Dictionary<int, string> fonts = new();
        private int fontNumber;
        private readonly StringBuilder fontName = new();
        private readonly List<Rgba?> colors = new();
        private int red, green, blue;
        private bool colorSet;
        private Encoding encoding = Cp1252;
        private int uc = 1;
        private int skipChars;

        public Parser(byte[] bytes) => b = bytes;

        public Document Parse()
        {
            while (i < b.Length)
            {
                var c = b[i];
                if (c == '{')
                {
                    stack.Push((fmt, dest));
                    skipChars = 0;
                    i++;
                }
                else if (c == '}')
                {
                    if (dest == Dest.FontTable) EndFont();
                    if (stack.Count == 0) break;
                    (fmt, dest) = stack.Pop();
                    skipChars = 0;
                    i++;
                    if (stack.Count == 0) break;
                }
                else if (c == '\\')
                {
                    Control();
                }
                else if (c is (byte)'\r' or (byte)'\n')
                {
                    i++;
                }
                else
                {
                    // A raw byte: one character of the document's code page.
                    i++;
                    if (c < 0x20) continue;
                    Append(c < 0x80 ? ((char)c).ToString() : Decode(encoding, c));
                }
            }
            if (dest == Dest.FontTable) EndFont();

            var runs = new List<Run>();
            for (var k = 0; k < runStarts.Count; k++)
            {
                var start = runStarts[k].Start;
                var end = k + 1 < runStarts.Count ? runStarts[k + 1].Start : text.Length;
                if (end > start) runs.Add(new Run(start, end - start, runStarts[k].Format));
            }
            return new Document(text.ToString(), runs, fonts, colors);
        }

        private void Control()
        {
            i++;   // the backslash
            if (i >= b.Length) return;
            var n = b[i];
            if (!IsLetter(n))
            {
                i++;
                switch ((char)n)
                {
                    case '\\' or '{' or '}': Append(((char)n).ToString()); break;
                    case '\'':
                        if (i + 2 <= b.Length && byte.TryParse(Encoding.ASCII.GetString(b, i, 2), NumberStyles.HexNumber, null, out var v))
                        {
                            i += 2;
                            if (skipChars > 0) { skipChars--; break; }
                            Append(Decode(encoding, v));
                        }
                        break;
                    case '*': dest = Dest.Skip; break;
                    case '~': Append("\u00A0"); break;
                    case '_': Append("\u2011"); break;
                    case '\n' or '\r': Append("\n"); break;
                }
                return;
            }
            var wordStart = i;
            while (i < b.Length && IsLetter(b[i])) i++;
            var word = Encoding.ASCII.GetString(b, wordStart, i - wordStart);
            int? param = null;
            var negative = false;
            if (i < b.Length && b[i] == '-') { negative = true; i++; }
            var numStart = i;
            while (i < b.Length && b[i] >= '0' && b[i] <= '9') i++;
            if (i > numStart && long.TryParse(Encoding.ASCII.GetString(b, numStart, i - numStart), out var p))
                param = (int)Math.Clamp(negative ? -p : p, int.MinValue, int.MaxValue);
            if (i < b.Length && b[i] == ' ') i++;
            Word(word, param);
        }

        private static bool IsLetter(byte c) => c is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z';

        private void Word(string word, int? param)
        {
            if (word == "bin")
            {
                i = Math.Min(b.Length, i + Math.Max(0, param ?? 0));
                return;
            }
            switch (dest)
            {
                case Dest.Skip:
                    return;
                case Dest.FontTable:
                    if (word == "f") { EndFont(); fontNumber = param ?? 0; }
                    return;
                case Dest.ColorTable:
                    switch (word)
                    {
                        case "red": red = param ?? 0; colorSet = true; break;
                        case "green": green = param ?? 0; colorSet = true; break;
                        case "blue": blue = param ?? 0; colorSet = true; break;
                    }
                    return;
            }

            var on = param is null || param != 0;
            switch (word)
            {
                case "fonttbl": dest = Dest.FontTable; break;
                case "colortbl": dest = Dest.ColorTable; break;
                case var w when Skipped.Contains(w): dest = Dest.Skip; break;
                case "ansicpg": if (param is { } cp && CodePage(cp) is { } e) encoding = e; break;
                case "uc": uc = Math.Max(0, param ?? 1); break;
                case "u":
                    if (param is { } u)
                    {
                        var code = u < 0 ? u + 65536 : u;
                        if (code is >= 0 and <= 0xFFFF) Append(((char)code).ToString(), counts: false);
                        skipChars = uc;
                    }
                    break;
                case "par": Append("\n"); break;
                case "line": Append("\u2028"); break;
                case "tab": Append("\t"); break;
                case "emdash": Append("\u2014"); break;
                case "endash": Append("\u2013"); break;
                case "lquote": Append("\u2018"); break;
                case "rquote": Append("\u2019"); break;
                case "ldblquote": Append("\u201C"); break;
                case "rdblquote": Append("\u201D"); break;
                case "bullet": Append("\u2022"); break;
                case "emspace" or "enspace" or "qmspace": Append(" "); break;
                case "plain":
                    fmt = Default with { Align = fmt.Align, Leading = fmt.Leading };
                    break;
                case "pard": fmt = fmt with { Align = HAlign.Leading, Leading = 0 }; break;
                case "f": fmt = fmt with { Font = param ?? 0 }; break;
                case "fs": fmt = fmt with { Size = (param ?? 24) / 2.0 }; break;
                case "cf": fmt = fmt with { Color = param ?? 0 }; break;
                case "b": fmt = fmt with { Bold = on }; break;
                case "i": fmt = fmt with { Italic = on }; break;
                case "super": fmt = fmt with { Raised = true }; break;
                case "sub" or "nosupersub": fmt = fmt with { Raised = false }; break;
                case "up": fmt = fmt with { Raised = (param ?? 6) > 0 }; break;
                case "shad": fmt = fmt with { Shadow = on }; break;
                case "ql" or "qj": fmt = fmt with { Align = HAlign.Leading }; break;
                case "qr": fmt = fmt with { Align = HAlign.Trailing }; break;
                case "qc": fmt = fmt with { Align = HAlign.Center }; break;
                case "slleading": fmt = fmt with { Leading = (param ?? 0) / 20.0 }; break;
            }
        }

        /// Characters into the current destination. A character after \u that stands in for it (\uc) is dropped.
        private void Append(string s, bool counts = true)
        {
            foreach (var ch in s)
            {
                if (counts && skipChars > 0) { skipChars--; continue; }
                switch (dest)
                {
                    case Dest.Skip:
                        break;
                    case Dest.FontTable:
                        if (ch == ';') EndFont(); else fontName.Append(ch);
                        break;
                    case Dest.ColorTable:
                        if (ch == ';')
                        {
                            colors.Add(colorSet ? new Rgba(red / 255.0, green / 255.0, blue / 255.0) : null);
                            red = green = blue = 0;
                            colorSet = false;
                        }
                        break;
                    default:
                        if (runStarts.Count == 0 || runStarts[^1].Format != fmt) runStarts.Add((text.Length, fmt));
                        text.Append(ch);
                        break;
                }
            }
        }

        private void EndFont()
        {
            var name = fontName.ToString().Trim();
            if (name.Length > 0 && !fonts.ContainsKey(fontNumber)) fonts[fontNumber] = name;
            fontName.Clear();
        }
    }
}
