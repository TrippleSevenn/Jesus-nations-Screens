using System.Text.Json;
using System.Text.RegularExpressions;

namespace JesusNations.Screens.Core;

/// Scripture built in: the King James Version, public domain, the same text the Mac app ships. Ported from the Mac's
/// Bible: looks up any reference people actually type ("John 3:16", "jn 3:16-18", "1 Cor 13:4–7", "Psalm 23",
/// "Luke 10:38-42; Matthew 11:28-30") and turns it into slides.
public sealed class Bible
{
    private static readonly Lazy<Bible> kjv = new(() => Load("Bibles.KJV.json"));
    public static Bible Kjv => kjv.Value;

    public sealed record Book(string Name, IReadOnlyList<IReadOnlyList<string>> Chapters);
    public readonly record struct Verse(int Book, int Chapter, int Number, string Text);
    public sealed record Passage(string Reference, IReadOnlyList<Verse> Verses);

    public string Translation { get; }
    public string Abbreviation { get; }
    public IReadOnlyList<Book> Books { get; }

    private Bible(string translation, string abbreviation, IReadOnlyList<Book> books)
    {
        Translation = translation; Abbreviation = abbreviation; Books = books;
    }

    private static Bible Load(string resource)
    {
        try
        {
            using var s = typeof(Bible).Assembly.GetManifestResourceStream(resource);
            if (s is null) return new("King James Version", "KJV", Array.Empty<Book>());
            using var doc = JsonDocument.Parse(s);
            var root = doc.RootElement;
            // The source sets a space before some punctuation ("the LORD , all").
            var space = new Regex(@"\s+([,;:.?!])");
            var books = root.GetProperty("books").EnumerateArray().Select(b => new Book(
                b.GetProperty("name").GetString() ?? "",
                b.GetProperty("chapters").EnumerateArray()
                    .Select(ch => (IReadOnlyList<string>)ch.EnumerateArray().Select(v => space.Replace(v.GetString() ?? "", "$1")).ToList())
                    .ToList())).ToList();
            return new(root.GetProperty("translation").GetString() ?? "King James Version", root.GetProperty("abbreviation").GetString() ?? "KJV", books);
        }
        catch (JsonException) { return new("King James Version", "KJV", Array.Empty<Book>()); }
    }

    // MARK: References

    /// Common short forms, beyond any unique start of a book's name.
    private static readonly Dictionary<string, string> Aliases = new()
    {
        ["gen"] = "Genesis", ["ex"] = "Exodus", ["exo"] = "Exodus", ["lev"] = "Leviticus", ["num"] = "Numbers", ["deut"] = "Deuteronomy", ["dt"] = "Deuteronomy",
        ["josh"] = "Joshua", ["judg"] = "Judges", ["jdg"] = "Judges", ["ps"] = "Psalms", ["psa"] = "Psalms", ["psalm"] = "Psalms", ["pss"] = "Psalms",
        ["prov"] = "Proverbs", ["prv"] = "Proverbs", ["eccl"] = "Ecclesiastes", ["ecc"] = "Ecclesiastes", ["qoh"] = "Ecclesiastes",
        ["song"] = "Song of Solomon", ["sos"] = "Song of Solomon", ["songofsongs"] = "Song of Solomon", ["canticles"] = "Song of Solomon",
        ["isa"] = "Isaiah", ["jer"] = "Jeremiah", ["lam"] = "Lamentations", ["ezek"] = "Ezekiel", ["eze"] = "Ezekiel", ["dan"] = "Daniel",
        ["hos"] = "Hosea", ["obad"] = "Obadiah", ["jon"] = "Jonah", ["mic"] = "Micah", ["nah"] = "Nahum", ["hab"] = "Habakkuk", ["zeph"] = "Zephaniah",
        ["hag"] = "Haggai", ["zech"] = "Zechariah", ["mal"] = "Malachi", ["mt"] = "Matthew", ["matt"] = "Matthew", ["mk"] = "Mark", ["mrk"] = "Mark",
        ["lk"] = "Luke", ["jn"] = "John", ["jhn"] = "John", ["rom"] = "Romans", ["gal"] = "Galatians", ["eph"] = "Ephesians", ["phil"] = "Philippians",
        ["php"] = "Philippians", ["col"] = "Colossians", ["tit"] = "Titus", ["philem"] = "Philemon", ["phm"] = "Philemon", ["heb"] = "Hebrews",
        ["jas"] = "James", ["jude"] = "Jude", ["rev"] = "Revelation", ["revelations"] = "Revelation", ["apoc"] = "Revelation",
        ["1sam"] = "1 Samuel", ["2sam"] = "2 Samuel", ["1kgs"] = "1 Kings", ["2kgs"] = "2 Kings", ["1chr"] = "1 Chronicles", ["2chr"] = "2 Chronicles",
        ["1cor"] = "1 Corinthians", ["2cor"] = "2 Corinthians", ["1thess"] = "1 Thessalonians", ["2thess"] = "2 Thessalonians",
        ["1tim"] = "1 Timothy", ["2tim"] = "2 Timothy", ["1pet"] = "1 Peter", ["2pet"] = "2 Peter", ["1jn"] = "1 John", ["2jn"] = "2 John", ["3jn"] = "3 John",
    };

    private static string Key(string s)
    {
        var t = s.ToLowerInvariant();
        foreach (var (roman, n) in new[] { ("iii ", "3"), ("ii ", "2"), ("i ", "1"), ("first ", "1"), ("second ", "2"), ("third ", "3") })
            if (t.StartsWith(roman)) { t = n + t[roman.Length..]; break; }
        return string.Concat(t.Where(char.IsLetterOrDigit));
    }

    public int? BookIndex(string name)
    {
        var k = Key(name);
        if (k.Length == 0) return null;
        int Find(Func<Book, bool> f) { for (var i = 0; i < Books.Count; i++) if (f(Books[i])) return i; return -1; }
        if (Aliases.TryGetValue(k, out var a) && Find(b => b.Name == a) is var ai and >= 0) return ai;
        if (Find(b => Key(b.Name) == k) is var ki and >= 0) return ki;
        var starts = Enumerable.Range(0, Books.Count).Where(i => Key(Books[i].Name).StartsWith(k)).ToList();
        if (starts.Count == 1) return starts[0];
        return starts.Where(i => Books[i].Name == "Psalms" && k.StartsWith("ps")).Select(i => (int?)i).FirstOrDefault();
    }

    private static readonly Regex Part = new(@"^\s*((?:[1-3]\s*)?[A-Za-z][A-Za-z .]*?)?\s*(\d+)(?::(\d+))?(?:\s*-\s*(\d+)(?::(\d+))?)?\s*(?:[,]\s*(.*))?$");

    /// One or more passages, separated by semicolons. "11:28-30" after a passage keeps its book; "28-30" keeps its
    /// book and chapter.
    public IReadOnlyList<Passage> Passages(string text)
    {
        if (Books.Count == 0) throw new ImportException($"The {Abbreviation} text isn't in this build of the app.");
        var cleaned = text.Replace('–', '-').Replace('—', '-');
        var output = new List<Passage>();
        int? lastBook = null, lastChapter = null;
        foreach (var part in cleaned.Split(';').Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            var m = Part.Match(part);
            if (!m.Success) throw new ImportException($"I couldn't read \"{part}\" as a reference. Try \"John 3:16\" or \"Psalm 23\".");
            string? G(int i) => m.Groups[i].Success && m.Groups[i].Value.Trim() is { Length: > 0 } v ? v : null;
            int? N(int i) => int.TryParse(G(i), out var n) ? n : null;

            var book = lastBook;
            if (G(1) is { } name) book = BookIndex(name) ?? throw new ImportException($"There's no book called {name}.");
            if (book is not { } b) throw new ImportException($"\"{part}\" needs a book name.");
            var n1 = N(2) ?? 1;
            int chapter; int? from = null, toChapter = null, to = null;
            if (N(3) is { } v3)
            {
                chapter = n1; from = v3;
                if (N(4) is { } a) { if (N(5) is { } b2) { toChapter = a; to = b2; } else to = a; }
            }
            else if (G(1) is null && lastChapter is { } c0)
            {
                // "28-30" after "Matthew 11:25": verses in the same chapter.
                chapter = c0; from = n1; to = N(4);
            }
            else if (Books[b].Chapters.Count == 1)
            {
                // A one-chapter book (Jude, Obadiah, Philemon): "Jude 3" is verse 3.
                chapter = 1; from = n1; to = N(4);
            }
            else
            {
                chapter = n1;
                if (N(4) is { } a) toChapter = a;
            }
            var bk = Books[b];
            if (chapter < 1 || chapter > bk.Chapters.Count)
                throw new ImportException($"{bk.Name} has {bk.Chapters.Count} chapter{(bk.Chapters.Count == 1 ? "" : "s")}.");
            var verses = new List<Verse>();
            var lastCh = Math.Min(toChapter ?? chapter, bk.Chapters.Count);
            for (var c = chapter; c <= Math.Max(chapter, lastCh); c++)
            {
                var ch = bk.Chapters[c - 1];
                var start = c == chapter ? from ?? 1 : 1;
                // "John 3:16" is one verse; "John 3" (or 3-4) is whole chapters.
                var end = c == lastCh ? Math.Min(to ?? (from is not null && toChapter is null ? start : ch.Count), ch.Count) : ch.Count;
                if (start < 1 || start > ch.Count) throw new ImportException($"{bk.Name} {c} has {ch.Count} verses.");
                for (var v = start; v <= Math.Max(start, end); v++) verses.Add(new Verse(b, c, v, ch[v - 1]));
            }
            output.Add(new Passage(Reference(bk.Name, verses), verses));
            lastBook = b;
            lastChapter = verses.Count > 0 ? verses[^1].Chapter : null;
        }
        if (output.Count == 0) throw new ImportException("Give a reference, like John 3:16.");
        return output;
    }

    /// "John 3:16", "John 3:16–18", "Psalm 23", "Psalm 23:1–24:2".
    public string Reference(string book, IReadOnlyList<Verse> verses)
    {
        if (verses.Count == 0) return book;
        var a = verses[0]; var z = verses[^1];
        var name = book == "Psalms" && a.Chapter == z.Chapter ? "Psalm" : book;
        if (a.Chapter == z.Chapter)
        {
            if (a.Number == 1 && z.Number == Books[a.Book].Chapters[a.Chapter - 1].Count) return $"{name} {a.Chapter}";
            return a.Number == z.Number ? $"{name} {a.Chapter}:{a.Number}" : $"{name} {a.Chapter}:{a.Number}–{z.Number}";
        }
        return $"{name} {a.Chapter}:{a.Number}–{z.Chapter}:{z.Number}";
    }

    // MARK: Slides

    /// Verses gathered onto slides: whole verses, a slide filling to about `maxChars`; a verse too long for one
    /// slide is split at a sentence or clause. Each slide's label is the reference it covers.
    public IReadOnlyList<(string Text, string Label)> Slides(Passage p, int maxChars = 220, bool verseNumbers = false)
    {
        var output = new List<(string, string)>();
        var cur = new List<string>();
        var curVerses = new List<Verse>();
        void Flush()
        {
            if (cur.Count == 0) return;
            output.Add((string.Join(" ", cur), Reference(Books[curVerses[0].Book].Name, curVerses)));
            cur.Clear(); curVerses.Clear();
        }
        foreach (var v in p.Verses)
        {
            var shown = verseNumbers ? $"{v.Number} {v.Text}" : v.Text;
            if (shown.Length > maxChars)
            {
                Flush();
                foreach (var piece in Split(shown, maxChars)) output.Add((piece, Reference(Books[v.Book].Name, [v])));
                continue;
            }
            if (string.Join(" ", cur).Length + shown.Length + 1 > maxChars) Flush();
            cur.Add(shown); curVerses.Add(v);
        }
        Flush();
        return output;
    }

    private static List<string> Split(string s, int max)
    {
        var parts = new List<string>();
        var rest = s;
        while (rest.Length > max)
        {
            var window = rest[..max];
            var cut = window.LastIndexOfAny(".;:?!".ToCharArray());
            if (cut < 0) cut = window.LastIndexOf(',');
            if (cut < 0) cut = window.LastIndexOf(' ');
            var end = cut < 0 ? max : cut + 1;
            parts.Add(rest[..end].Trim());
            rest = rest[end..];
        }
        if (rest.Trim() is { Length: > 0 } tail) parts.Add(tail);
        return parts;
    }

    /// A scripture presentation: a group per passage, a slide per screenful, the reference on each slide's label and
    /// under its words, and, for the stage, the whole passage in the first slide's notes.
    public Presentation Presentation(IReadOnlyList<Passage> passages, string? name = null, int maxChars = 220, bool verseNumbers = false)
    {
        var p = Core.Presentation.Make(name ?? string.Join("; ", passages.Select(x => x.Reference)) + $" ({Abbreviation})", PresentationKind.Scripture);
        foreach (var passage in passages)
        {
            var g = SlideGroup.Make(passage.Reference);
            g.Json["color"] = SlideGroup.DefaultColor("Scripture").ToJson();
            var i = 0;
            foreach (var (text, label) in Slides(passage, maxChars, verseNumbers))
            {
                var slide = Slide.MakeText(text + "\n" + label + " " + Abbreviation, label);
                if (i++ == 0) slide.Notes = string.Join(" ", passage.Verses.Select(v => $"{v.Number} {v.Text}"));
                g.Add(slide);
            }
            p.Add(g);
        }
        p.Json.Remove("themeID");   // follows the Scripture theme
        return p;
    }

    /// Saves a scripture presentation, reusing one with the same name, and adds it to a service when asked (once).
    public static Presentation Save(Library lib, Presentation p, Playlist? addTo)
    {
        if (lib.Presentations.FirstOrDefault(x => x.Name == p.Name) is { } existing)
        {
            existing.Json["groups"] = p.Json["groups"]!.DeepClone();
            existing.Json.Remove("arrangementID");
            lib.MarkChanged(existing);
            p = existing;
        }
        else lib.Add(p);
        if (addTo is not null && !addTo.Items.Any(i => i.PresentationId == p.Id))
        {
            addTo.Add(PlaylistItem.ForPresentation(p.Id));
            lib.MarkShowChanged();
        }
        return p;
    }
}
