using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml;

namespace JesusNations.Screens.Core;

/// Songs from a church's own files: plain text lyrics (with a SongSelect footer), ChordPro and OpenLyrics, read as
/// the Mac reads them. ProPresenter files go to ProPresenterImport.
public static class TextImport
{
    public static readonly string[] Extensions =
        { ".txt", ".text", ".lyrics", ".cho", ".chordpro", ".chopro", ".crd", ".pro7chordpro", ".xml", ".openlyrics", ".pro", ".pro6" };

    /// Picks the importer by extension, then by a look at the contents.
    public static Presentation Any(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var title = Path.GetFileNameWithoutExtension(path);
        var file = Path.GetFileName(path);
        if (ext == ".pro") return ProPresenterImport.FromPro(Read(path), title, path);
        if (ext == ".pro6") return ProPresenterImport.FromPro6(ReadText(path), title, path);
        if (ext is ".pro5" or ".pro4") throw new ImportException($"{file} is a ProPresenter 5 or older file, which this app can't read.");
        if (ext == ".key") throw new ImportException($"{file} is a Keynote file: import it on a Mac.");
        var text = ReadText(path);
        switch (ext)
        {
            case ".cho" or ".chordpro" or ".chopro" or ".crd" or ".pro7chordpro":
                return WithChords(ChordPro(text, title), text);
            case ".xml" or ".openlyrics":
                return OpenLyrics(text, title);
            case ".txt" or ".text" or ".lyrics" or "":
                return LooksLikeChordPro(text) ? WithChords(ChordPro(text, title), text) : Plain(text, title);
            default:
                var t = text.Trim();
                if (t.StartsWith('<') && t.Contains("<song")) return OpenLyrics(text, title);
                if (LooksLikeChordPro(text)) return ChordPro(text, title);
                throw new ImportException($"{file} isn't a kind of file this app can import.");
        }
    }

    private static byte[] Read(string path)
    {
        try { return File.ReadAllBytes(path); }
        catch (Exception) { throw new ImportException($"{Path.GetFileName(path)} couldn't be read."); }
    }

    /// Text in UTF-8 or UTF-16 (with a byte order mark), else Windows-1252. A file with zero bytes in it that isn't
    /// UTF-16 isn't text.
    public static string ReadText(string path)
    {
        var data = Read(path);
        var utf16 = data.Length >= 2 && ((data[0] == 0xFF && data[1] == 0xFE) || (data[0] == 0xFE && data[1] == 0xFF));
        if (!utf16 && Array.IndexOf(data, (byte)0) >= 0) throw new ImportException($"{Path.GetFileName(path)} isn't a kind of file this app can import.");
        string s;
        if (utf16) s = (data[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode).GetString(data, 2, data.Length - 2);
        else
        {
            try { s = new UTF8Encoding(false, true).GetString(data); }
            catch (DecoderFallbackException) { s = Latin1252(data); }
        }
        return s.StartsWith('﻿') ? s[1..] : s;
    }

    private static string Latin1252(byte[] data)
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1252).GetString(data);
        }
        catch (Exception) { return Encoding.Latin1.GetString(data); }
    }

    // Lyrics, as the Mac's LyricParser reads them

    private static readonly string[] SectionWords =
    {
        "verse", "chorus", "pre-chorus", "prechorus", "pre chorus", "bridge", "tag", "intro", "outro", "ending",
        "interlude", "instrumental", "vamp", "refrain", "turnaround", "title", "hook",
    };

    /// A heading line's group name: "[Anything]", or a known section word with an optional number ("Verse 2:").
    public static string? SectionName(string line)
    {
        var t = line.Trim();
        if (t.StartsWith('[') && t.EndsWith(']') && t.Length >= 2) return t[1..^1].Trim();
        if (t.EndsWith(':')) t = t[..^1];
        var lower = t.ToLowerInvariant();
        foreach (var w in SectionWords)
        {
            if (lower != w && !lower.StartsWith(w + " ")) continue;
            var rest = lower[w.Length..].Trim();
            if (rest.All(c => char.IsDigit(c) || c is 'x' or ' ')) return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(lower);
        }
        return null;
    }

    /// Groups of slides: a heading starts a group, a blank line a new slide, words before any heading go in
    /// "Verse 1". A section sung again with the same words ("Chorus" repeated) stays one group.
    public static Presentation Lyrics(string name, string text)
    {
        var p = Presentation.Make(name);
        var groups = new List<(string Name, List<string> Slides)>();
        (string Name, List<string> Slides)? current = null;
        var stanza = new List<string>();
        void FlushStanza()
        {
            if (stanza.Count == 0) return;
            current ??= ("Verse 1", new List<string>());
            current.Value.Slides.Add(string.Join("\n", stanza));
            stanza.Clear();
        }
        void FlushGroup()
        {
            FlushStanza();
            if (current is { } g && g.Slides.Count > 0) groups.Add(g);
            current = null;
        }
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (SectionName(line) is { } section) { FlushGroup(); current = (section, new List<string>()); }
            else if (line.Length == 0) FlushStanza();
            else stanza.Add(line);
        }
        FlushGroup();
        var kept = new List<(string Name, List<string> Slides)>();
        foreach (var g in groups)
            if (!kept.Any(k => k.Name == g.Name && k.Slides.SequenceEqual(g.Slides))) kept.Add(g);
        foreach (var (gname, slides) in kept)
        {
            var group = SlideGroup.Make(gname);
            foreach (var s in slides) group.Add(Slide.MakeText(s));
            p.Add(group);
        }
        return p;
    }

    private static void SetCcli(Presentation p, string? songNumber = null, string? author = null, string? publisher = null, string? year = null)
    {
        var c = p.Json["ccli"] as JsonObject ?? (JsonObject)(p.Json["ccli"] = new JsonObject());
        if (songNumber is not null) c["songNumber"] = songNumber;
        if (author is not null) c["author"] = author;
        if (publisher is not null) c["publisher"] = publisher;
        if (year is not null) c["copyrightYear"] = year;
    }

    private static string Digits(string s) => new(s.Where(char.IsDigit).ToArray());

    /// "2019 Some Music" to ("2019", "Some Music"); without a year first, all of it is the publisher.
    private static (string? Year, string Publisher) YearAndPublisher(string c)
    {
        c = c.Trim();
        var first = c.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        return first.Length == 4 && first.All(char.IsDigit) ? (first, c[4..].Trim()) : (null, c);
    }

    // Plain text

    /// Lyrics. A SongSelect lyrics file (title on the first line, "CCLI Song #" and the copyright at the end) gives
    /// its title and CCLI details too.
    public static Presentation Plain(string text, string title)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        var name = title;
        string? number = null, author = null, publisher = null, year = null;
        var ci = lines.FindIndex(l => l.Trim().ToLowerInvariant().StartsWith("ccli song"));
        if (ci >= 0)
        {
            var footer = lines.Skip(ci).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            number = Digits(footer[0]);
            foreach (var l in footer.Skip(1))
            {
                var low = l.ToLowerInvariant();
                if (low.StartsWith("ccli licen") || low.StartsWith("for use solely")) continue;
                if (l.StartsWith('©') || low.StartsWith("(c)") || low.StartsWith("copyright"))
                {
                    var rest = l;
                    foreach (var pre in new[] { "©", "(c)", "(C)", "Copyright", "copyright" })
                        if (rest.StartsWith(pre, StringComparison.Ordinal)) rest = rest[pre.Length..];
                    (year, publisher) = YearAndPublisher(rest);
                }
                else author ??= l;
            }
            lines = lines.Take(ci).ToList();
            // SongSelect puts the title first, alone above a blank line.
            var first = lines.FindIndex(l => l.Trim().Length > 0);
            if (first >= 0 && SectionName(lines[first]) is null && first + 1 < lines.Count && lines[first + 1].Trim().Length == 0)
            {
                name = lines[first].Trim();
                lines.RemoveRange(0, first + 1);
            }
        }
        var p = Lyrics(name, string.Join("\n", lines));
        if (ci >= 0) SetCcli(p, number, author ?? "", publisher ?? "", year ?? "");
        return p;
    }

    // ChordPro

    public static bool LooksLikeChordPro(string text)
    {
        var t = text.ToLowerInvariant();
        return t.Contains("{title:") || t.Contains("{t:") || t.Contains("{soc") || t.Contains("{start_of_");
    }

    /// ChordPro: {title:} and friends, chorus and verse blocks, {c:} comments as section names, chords dropped (see
    /// WithChords for keeping them for the stage).
    public static Presentation ChordPro(string text, string fallbackTitle)
    {
        var title = "";
        string? author = null, publisher = null, year = null, number = null;
        var output = new List<string>();
        var inTab = false;
        var counts = new Dictionary<string, int>();
        void StartSection(string n) { output.Add(""); output.Add($"[{n}]"); }
        string Numbered(string b, string label)
        {
            var l = label.Trim();
            if (l.Length > 0) return l;
            counts[b] = counts.GetValueOrDefault(b) + 1;
            return b is "Chorus" or "Bridge" ? b : $"{b} {counts[b]}";
        }

        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('#')) continue;
            if (line.StartsWith('{') && line.EndsWith('}'))
            {
                var inner = line[1..^1];
                var colon = inner.IndexOf(':');
                var key = (colon >= 0 ? inner[..colon] : inner).Trim().ToLowerInvariant();
                var value = colon >= 0 ? inner[(colon + 1)..].Trim() : "";
                // {start_of_verse label="Verse 2"} (ChordPro 6)
                var label = value;
                var space = key.IndexOf(' ');
                if (space >= 0)
                {
                    var attrs = key[(space + 1)..];
                    key = key[..space];
                    var orig = inner.Trim()[key.Length..].Trim();
                    var q = orig.IndexOf("label=", StringComparison.Ordinal);
                    if (q >= 0) label = orig[(q + 6)..].Trim('"', '\'', ' ');
                    else if (attrs.Length > 0) label = orig;
                }
                switch (key)
                {
                    case "title" or "t": title = value; break;
                    case "artist" or "composer" or "lyricist" or "subtitle" or "st" or "author": author ??= value; break;
                    case "copyright": publisher = value; break;
                    case "year": year = value; break;
                    case "ccli" or "ccli_song_number" or "ccli song #": number = Digits(value); break;
                    case "soc" or "start_of_chorus": StartSection(Numbered("Chorus", label)); break;
                    case "sov" or "start_of_verse": StartSection(Numbered("Verse", label)); break;
                    case "sob" or "start_of_bridge": StartSection(Numbered("Bridge", label)); break;
                    case "eoc" or "end_of_chorus" or "eov" or "end_of_verse" or "eob" or "end_of_bridge": output.Add(""); break;
                    case "sot" or "start_of_tab" or "sog" or "start_of_grid": inTab = true; break;
                    case "eot" or "end_of_tab" or "eog" or "end_of_grid": inTab = false; break;
                    case "c" or "comment" or "ci" or "comment_italic" or "cb" or "comment_box":
                        var v = value.Trim('[', ']', '(', ')', ' ');
                        if (v.Length > 0) StartSection(SectionName(v) ?? v);
                        break;
                }
                continue;
            }
            if (inTab) continue;
            var words = StripChords(raw).Trim();
            if (words.Length == 0 && line.Length > 0) continue;   // a line of chords only
            output.Add(words);
        }
        var p = Lyrics(title.Length > 0 ? title : fallbackTitle, string.Join("\n", output));
        SetCcli(p, number, author, publisher, year);
        return p;
    }

    /// "Amazing [G]grace how [C]sweet" to "Amazing grace how sweet".
    public static string StripChords(string s)
    {
        var sb = new StringBuilder();
        var depth = 0;
        foreach (var ch in s)
        {
            if (ch == '[') { depth++; continue; }
            if (ch == ']') { depth = Math.Max(0, depth - 1); continue; }
            if (depth == 0) sb.Append(ch);
        }
        return Regex.Replace(sb.ToString(), " {2,}", " ");
    }

    // Chord charts, lined up with the song so each slide keeps a chord-marked copy of its words for the stage

    public static Presentation WithChords(Presentation p, string chart)
    {
        var (key, lines) = ParseChart(chart);
        Attach(p, key, lines);
        return p;
    }

    /// A chart's key ({key: D}) and its lyric lines with [chord] marks; directives, bar lines and headings dropped.
    public static (string? Key, IReadOnlyList<string> Lines) ParseChart(string text)
    {
        string? key = null;
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith('{'))
            {
                var inner = line.Trim('{', '}');
                var parts = inner.Split(':', 2).Select(x => x.Trim()).ToArray();
                if (parts.Length == 2 && parts[0].ToLowerInvariant() is "k" or "key") key = parts[1];
                continue;
            }
            if (line.StartsWith("[|") || line.StartsWith('|') || line.StartsWith('#')) continue;
            var plain = Regex.Replace(line, @"\[[^\]]*\]", "");
            if (plain.Trim().Length == 0) continue;
            if (!line.Contains('[') && IsHeading(plain)) continue;
            lines.Add(line);
        }
        return (key, lines);
    }

    private static bool IsHeading(string s)
    {
        var t = s.ToLowerInvariant().Trim().Trim(".,:;!?-()[]".ToCharArray());
        if (t.StartsWith("repeat ")) return true;
        return SectionName(s) is not null || new[] { "interlude", "instrumental", "turnaround", "refrain" }.Any(t.StartsWith);
    }

    /// Gives every slide line that appears in the chart its chords. Matching ignores case, punctuation and spacing,
    /// and a slide line may cover part of a chart line or run across two. Lines not in the chart keep none.
    public static (int Matched, int Total) Attach(Presentation p, string? key, IReadOnlyList<string> chartLines)
    {
        var stream = new List<char>();
        var before = new Dictionary<int, List<string>>();
        var after = new Dictionary<int, List<string>>();
        foreach (var line in chartLines)
        {
            var pending = new List<string>();
            foreach (var (chord, text) in Segments(line))
            {
                if (chord is not null) pending.Add(chord);
                foreach (var ch in text)
                {
                    if (Norm(ch) is not { } n) continue;
                    if (pending.Count > 0) { Add(before, stream.Count, pending); pending = new List<string>(); }
                    stream.Add(n);
                }
            }
            if (pending.Count > 0 && stream.Count > 0) Add(after, stream.Count - 1, pending);
        }

        int cursor = 0, matched = 0, total = 0;
        foreach (var g in p.Groups)
            foreach (var slide in g.Slides)
            {
                if (slide.Elements.FirstOrDefault(e => e.Kind == ElementKind.Text) is not { } el) continue;
                var marked = new List<string>();
                var any = false;
                foreach (var line in el.Text.Split('\n'))
                {
                    var keyed = line.Select((c, i) => (N: Norm(c), I: i)).Where(x => x.N is not null).Select(x => (N: x.N!.Value, x.I)).ToList();
                    if (keyed.Count < 3) { marked.Add(line); continue; }
                    total++;
                    var needle = keyed.Select(k => k.N).ToList();
                    var start = Find(needle, stream, cursor) ?? Find(needle, stream, 0);
                    if (start is not { } s) { marked.Add(line); continue; }
                    cursor = s + needle.Count;
                    matched++;
                    var sb = new StringBuilder();
                    var k = 0;
                    for (var i = 0; i < line.Length; i++)
                    {
                        if (k < keyed.Count && keyed[k].I == i)
                        {
                            foreach (var c in before.GetValueOrDefault(s + k) ?? new()) { sb.Append('[').Append(c).Append(']'); any = true; }
                            sb.Append(line[i]);
                            foreach (var c in after.GetValueOrDefault(s + k) ?? new()) { sb.Append(" [").Append(c).Append(']'); any = true; }
                            k++;
                        }
                        else sb.Append(line[i]);
                    }
                    marked.Add(sb.ToString());
                }
                if (any) slide.Json["chords"] = string.Join("\n", marked);
                else slide.Json.Remove("chords");
            }
        if ((key ?? Chords.GuessKey(chartLines)) is { } found) p.Json["key"] = found;
        return (matched, total);

        static void Add(Dictionary<int, List<string>> d, int at, List<string> chords)
        {
            if (!d.TryGetValue(at, out var list)) d[at] = list = new List<string>();
            list.AddRange(chords);
        }
    }

    private static char? Norm(char c) => char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : null;

    private static int? Find(List<char> needle, List<char> hay, int from)
    {
        if (needle.Count == 0 || needle.Count > hay.Count || from > hay.Count - needle.Count) return null;
        for (var i = from; i <= hay.Count - needle.Count; i++)
        {
            var j = 0;
            while (j < needle.Count && hay[i + j] == needle[j]) j++;
            if (j == needle.Count) return i;
        }
        return null;
    }

    /// "[G]Amazing [D]grace" to (G, "Amazing "), (D, "grace").
    public static IReadOnlyList<(string? Chord, string Text)> Segments(string line)
    {
        var output = new List<(string?, string)>();
        string? chord = null;
        var text = new StringBuilder();
        for (var i = 0; i < line.Length;)
        {
            var close = line[i] == '[' ? line.IndexOf(']', i) : -1;
            if (close > i)
            {
                if (chord is not null || text.Length > 0) output.Add((chord, text.ToString()));
                chord = line[(i + 1)..close];
                text.Clear();
                i = close + 1;
            }
            else text.Append(line[i++]);
        }
        if (chord is not null || text.Length > 0) output.Add((chord, text.ToString()));
        return output;
    }

    // OpenLyrics

    /// An OpenLyrics song: titles, authors, CCLI, verse order, each verse's <lines> a slide, <br/> a new line,
    /// chords and comments dropped. Verses in other languages than the first are left out.
    public static Presentation OpenLyrics(string text, string fallbackTitle)
    {
        var doc = new XmlDocument { XmlResolver = null };
        try
        {
            using var r = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            doc.Load(r);
        }
        catch (XmlException) { throw new ImportException($"{fallbackTitle} isn't an OpenLyrics song."); }
        var song = doc.DocumentElement;
        if (song?.LocalName != "song") throw new ImportException($"{fallbackTitle} isn't an OpenLyrics song.");

        IEnumerable<XmlElement> All(XmlNode n, string name) => n.SelectNodes($".//*[local-name()='{name}']")!.OfType<XmlElement>();
        var title = All(song, "titles").SelectMany(t => All(t, "title")).Select(t => t.InnerText.Trim()).FirstOrDefault(t => t.Length > 0) ?? "";
        var authors = All(song, "authors").SelectMany(a => All(a, "author")).Select(a => a.InnerText.Trim()).Where(a => a.Length > 0).ToList();
        var copyright = All(song, "copyright").FirstOrDefault()?.InnerText.Trim() ?? "";
        var ccli = All(song, "ccliNo").FirstOrDefault()?.InnerText ?? "";
        var verseOrder = All(song, "verseOrder").FirstOrDefault()?.InnerText ?? "";

        var p = Presentation.Make(title.Length > 0 ? title : fallbackTitle);
        var (year, publisher) = YearAndPublisher(copyright);
        SetCcli(p, Digits(ccli), string.Join(", ", authors), publisher, year ?? "");

        var byCode = new Dictionary<string, Guid>();
        string? firstLang = null;
        var n = 0;
        foreach (var verse in All(song, "lyrics").SelectMany(l => All(l, "verse")))
        {
            n++;
            var lang = verse.HasAttribute("lang") ? verse.GetAttribute("lang") : null;
            firstLang ??= lang;
            if (lang is not null && firstLang is not null && lang != firstLang) continue;
            var code = verse.HasAttribute("name") ? verse.GetAttribute("name") : $"v{n}";
            if (byCode.ContainsKey(code.ToLowerInvariant())) continue;
            var slides = All(verse, "lines").Select(LinesText).Where(s => s.Length > 0).ToList();
            if (slides.Count == 0) continue;
            var g = SlideGroup.Make(VerseName(code));
            foreach (var s in slides) g.Add(Slide.MakeText(s));
            p.Add(g);
            byCode[code.ToLowerInvariant()] = g.Id;
        }
        var ids = verseOrder.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.ToLowerInvariant())
            .Select(c => byCode.TryGetValue(c, out var id) ? id : byCode.TryGetValue(c + "1", out var id1) ? id1 : (Guid?)null)
            .OfType<Guid>().ToList();
        if (ids.Count > 0)
        {
            var aid = Guid.NewGuid();
            p.Json["arrangements"] = new JsonArray(new JsonObject
            {
                ["id"] = Json.IdString(aid), ["name"] = "Default",
                ["groupIDs"] = new JsonArray(ids.Select(i => (JsonNode?)Json.IdString(i)).ToArray()),
            });
            p.Json["arrangementID"] = Json.IdString(aid);
        }
        return p;
    }

    /// A verse's words: source line breaks are layout; only <br/> (or <line>, in older files) breaks a line.
    private static string LinesText(XmlElement lines)
    {
        var sb = new StringBuilder();
        void Walk(XmlNode node)
        {
            foreach (XmlNode c in node.ChildNodes)
            {
                switch (c)
                {
                    case XmlText or XmlCDataSection or XmlWhitespace or XmlSignificantWhitespace:
                        sb.Append(c.Value!.Replace('\n', ' ').Replace('\t', ' ').Replace('\r', ' '));
                        break;
                    case XmlElement e when e.LocalName == "br": sb.Append('\n'); break;
                    case XmlElement e when e.LocalName == "comment": break;
                    case XmlElement e when e.LocalName == "line": Walk(e); sb.Append('\n'); break;
                    case XmlElement e: Walk(e); break;
                }
            }
        }
        Walk(lines);
        return string.Join("\n", sb.ToString().Split('\n').Select(l => Regex.Replace(l.Trim(), " {2,}", " "))).Trim();
    }

    /// "v1" to "Verse 1", "c" to "Chorus", "p2" to "Pre-Chorus 2".
    public static string VerseName(string code)
    {
        var c = code.ToLowerInvariant();
        var letters = new string(c.TakeWhile(char.IsLetter).ToArray());
        var num = new string(c[letters.Length..].Where(char.IsDigit).ToArray());
        var b = letters switch
        {
            "v" => "Verse", "c" => "Chorus", "p" => "Pre-Chorus", "b" => "Bridge", "e" => "Ending",
            "i" => "Intro", "o" => "Outro", "t" => "Tag", _ => null,
        };
        if (b is null) return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(c);
        if (letters == "v" && num.Length == 0) return "Verse 1";
        return num.Length == 0 ? b : $"{b} {num}";
    }
}
