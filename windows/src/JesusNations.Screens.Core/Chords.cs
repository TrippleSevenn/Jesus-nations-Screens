namespace JesusNations.Screens.Core;

/// One piece of a chord-marked line: the chord that lands on it (if any) and the words up to the next chord.
public sealed record ChordSegment(string? Chord, string Text);

/// Chord charts as the Mac keeps them on a slide ("chords"): the words with [chord] marks. Moving chords to another
/// key, and Nashville numbers, as the Mac does.
///
/// A chord is a root (A to G, with # or b), what follows it (m7, sus, maj7, add9...), and an optional bass note after a
/// slash. Anything that is not a chord (N.C., x2) is left as written.
public static class Chords
{
    private static readonly Dictionary<string, int> Pc = new()
    {
        ["C"] = 0, ["B#"] = 0, ["C#"] = 1, ["Db"] = 1, ["D"] = 2, ["D#"] = 3, ["Eb"] = 3, ["E"] = 4, ["Fb"] = 4, ["E#"] = 5, ["F"] = 5,
        ["F#"] = 6, ["Gb"] = 6, ["G"] = 7, ["G#"] = 8, ["Ab"] = 8, ["A"] = 9, ["A#"] = 10, ["Bb"] = 10, ["B"] = 11, ["Cb"] = 11,
    };
    private static readonly string[] SharpNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    private static readonly string[] FlatNames = { "C", "Db", "D", "Eb", "E", "F", "Gb", "G", "Ab", "A", "Bb", "B" };
    /// Keys whose chords are spelled with sharps; the rest use flats (C included, since its borrowed chords are Bb, Eb
    /// and Ab).
    private static readonly HashSet<int> SharpKeys = new() { 7, 2, 9, 4, 11, 6 };
    private static readonly string[] Degrees = { "1", "b2", "2", "b3", "3", "4", "#4", "5", "b6", "6", "b7", "7" };

    public static IReadOnlyList<ChordSegment> Segments(string line)
    {
        var output = new List<ChordSegment>();
        string? chord = null;
        var text = new System.Text.StringBuilder();
        var i = 0;
        while (i < line.Length)
        {
            var close = line[i] == '[' ? line.IndexOf(']', i) : -1;
            if (close >= 0)
            {
                if (chord is not null || text.Length > 0) output.Add(new ChordSegment(chord, text.ToString()));
                chord = line[(i + 1)..close];
                text.Clear();
                i = close + 1;
            }
            else
            {
                text.Append(line[i]);
                i++;
            }
        }
        if (chord is not null || text.Length > 0) output.Add(new ChordSegment(chord, text.ToString()));
        return output;
    }

    private sealed record Parsed(string Root, string Quality, string? Bass);

    private static Parsed? Parse(string s)
    {
        var t = s.Trim();
        if (t.Length == 0 || !"ABCDEFG".Contains(t[0])) return null;
        var root = t[0].ToString();
        var rest = t[1..];
        if (rest.Length > 0 && (rest[0] == '#' || rest[0] == 'b')) { root += rest[0]; rest = rest[1..]; }
        var quality = rest;
        string? bass = null;
        var slash = quality.LastIndexOf('/');
        if (slash >= 0)
        {
            var b = quality[(slash + 1)..];
            if (b.Length > 0 && "ABCDEFG".Contains(b[0]) && b.Length <= 2 && (b.Length == 1 || b[^1] == '#' || b[^1] == 'b'))
            {
                bass = b;
                quality = quality[..slash];
            }
        }
        return Pc.ContainsKey(root) ? new Parsed(root, quality, bass) : null;
    }

    private static bool IsMinor(Parsed c) => c.Quality.StartsWith('m') && !c.Quality.StartsWith("maj");

    /// The key a chart is in when it doesn't say: the major key its chords fit best (roots in the scale, minor chords
    /// where the scale has them, the tonic chord counting extra). A chart that opens on a minor vi chord and leans on
    /// it more than on the tonic is minor.
    public static string? GuessKey(IEnumerable<string> chordedLines)
    {
        var chords = chordedLines.SelectMany(Segments).Select(s => s.Chord is null ? null : Parse(s.Chord)).OfType<Parsed>().ToList();
        if (chords.Count == 0) return null;
        var first = chords[0];
        var scale = new Dictionary<int, bool> { [0] = false, [2] = true, [4] = true, [5] = false, [7] = false, [9] = true, [11] = true };
        int? bestKey = null;
        var bestScore = 0.0;
        for (var k = 0; k < 12; k++)
        {
            var score = 0.0;
            foreach (var c in chords)
            {
                var d = (Pc[c.Root] - k + 12) % 12;
                if (!scale.TryGetValue(d, out var minor)) continue;
                score += 1;
                if (minor == IsMinor(c)) score += 1;
                if (d == 0 && !IsMinor(c)) score += 0.5;
            }
            if (bestKey is null || score > bestScore) { bestKey = k; bestScore = score; }
        }
        var key = bestKey!.Value;
        var names = SharpKeys.Contains(key) ? SharpNames : FlatNames;
        if (IsMinor(first) && (Pc[first.Root] - key + 12) % 12 == 9)
        {
            var r = Pc[first.Root];
            var tonicCount = chords.Count(c => Pc[c.Root] == key && !IsMinor(c));
            var minorCount = chords.Count(c => Pc[c.Root] == r && IsMinor(c));
            if (minorCount > tonicCount) return first.Root + "m";
        }
        return names[key];
    }

    private static (int Pc, bool Minor)? Tonic(string key)
    {
        var k = key.Trim();
        var minor = k.EndsWith('m');
        if (minor) k = k[..^1];
        return Pc.TryGetValue(k, out var p) ? (p, minor) : null;
    }

    /// One chord moved from one key to another.
    public static string Move(string s, string from, string to)
    {
        if (Parse(s) is not { } c || Tonic(from) is not { } a || Tonic(to) is not { } b) return s;
        var shift = (b.Pc - a.Pc + 12) % 12;
        // A minor key spells like its relative major.
        var spell = b.Minor ? (b.Pc + 3) % 12 : b.Pc;
        var names = SharpKeys.Contains(spell) ? SharpNames : FlatNames;
        string Shift(string n) => names[(Pc[n] + shift) % 12];
        return Shift(c.Root) + c.Quality + (c.Bass is { } bass ? "/" + Shift(bass) : "");
    }

    /// Nashville number: the root's scale degree in the key, then the chord's own quality, then the bass as a degree.
    /// Gm7 in Bb is 6m7.
    public static string Number(string s, string key)
    {
        if (Parse(s) is not { } c || Tonic(key) is not { } k) return s;
        var home = k.Minor ? (k.Pc + 3) % 12 : k.Pc;
        string Degree(string n) => Degrees[(Pc[n] - home + 12) % 12];
        return Degree(c.Root) + c.Quality + (c.Bass is { } bass ? "/" + Degree(bass) : "");
    }

    /// A chord-marked line rewritten for the stage.
    public static string Line(string marked, string? from, string? to, bool numbers)
    {
        if (from is null && !numbers) return marked;
        var output = new System.Text.StringBuilder();
        foreach (var seg in Segments(marked))
        {
            if (seg.Chord is { } c)
            {
                if (from is not null && to is not null && from != to) c = Move(c, from, to);
                if (numbers && (to ?? from) is { } k) c = Number(c, k);
                output.Append('[').Append(c).Append(']');
            }
            output.Append(seg.Text);
        }
        return output.ToString();
    }

    /// The key a presentation's chart is written in: as recorded ("key"), or worked out from its chords.
    public static string? ChartKey(Presentation p) =>
        p.Key ?? GuessKey(p.Groups.SelectMany(g => g.Slides).Select(s => s.Chords).OfType<string>().SelectMany(c => c.Split('\n')));

    /// The key the band plays it in ("playKey"); none set is the chart's key.
    public static string? PlayKey(Presentation p) => p.Json.Str("playKey") ?? ChartKey(p);

    /// What a stage item shows for a slide's chords: the lines moved to the play key, or as numbers.
    public static string ForStage(Presentation? p, string chords, bool numbers)
    {
        var from = p is null ? null : ChartKey(p);
        var to = p is null ? null : p.Json.Str("playKey") ?? from;
        return string.Join("\n", chords.Split('\n').Select(l => Line(l, from, to, numbers)));
    }

    /// A chord the way a chart prints it: the root (and minor) full size, the extension raised and smaller (Am⁷, Gadd⁴,
    /// C²), sharps and flats as ♯ and ♭, and the bass after a slash full size. Nashville numbers alike.
    public static (string Root, string Extension, string Bass) Display(string chord)
    {
        static string Glyphs(string x) => x.Replace("#", "\u266F").Replace("b", "\u266D");
        var main = chord;
        var bass = "";
        var slash = chord.LastIndexOf('/');
        if (slash >= 0) { main = chord[..slash]; bass = chord[slash..]; }
        var i = 0;
        if (i < main.Length && "b#".Contains(main[i])) i++;                       // ♭7, ♯4
        if (i < main.Length && char.IsLetterOrDigit(main[i])) i++;
        if (i < main.Length && "b#".Contains(main[i])) i++;                       // B♭, F♯
        var root = main[..i];
        var ext = main[i..];
        if (ext.StartsWith('m') && !ext.StartsWith("maj")) { root += "m"; ext = ext[1..]; }
        var rootShown = root.StartsWith('b') ? "\u266D" + root[1..] : root.Length == 0 ? "" : root[0] + Glyphs(root[1..]);
        var extShown = System.Text.RegularExpressions.Regex.Replace(ext.Replace("#", "\u266F"), @"b(?=\d)", "\u266D");
        return (rootShown, extShown, bass.Length == 0 ? "" : "/" + Glyphs(bass[1..]));
    }
}
