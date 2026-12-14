using System.Text;
using System.Text.Json.Nodes;
using System.Xml;

namespace JesusNations.Screens.Core;

/// A file that could not be imported, with a message to show as it is.
public sealed class ImportException : Exception
{
    public ImportException(string message) : base(message) { }

    public static ImportException Unreadable(string what) => new($"Could not read {what}.");
    public static ImportException NotAPresentation(string what) => new($"{what} is not a ProPresenter presentation.");
    public static ImportException Unsupported(string what) => new($"{what} is not a format this app can import.");
}

/// Reads ProPresenter presentations a church made: ProPresenter 7 `.pro` files (protobuf, decoded from the wire
/// format) and ProPresenter 6 `.pro6` files (XML), into presentations as the Mac app builds them.
///
/// Field numbers in ProPresenter 7 presentation files:
///
///     Presentation   2 uuid {1 string}, 3 name, 10 selected arrangement {1},
///                    11 arrangements, 12 cue groups, 13 cues, 14 CCLI
///     Arrangement    1 uuid, 2 name, 3 group uuids (repeated {1})
///     CueGroup       1 group {1 uuid, 2 name, 3 color {1 r, 2 g, 3 b, 4 a floats}},
///                    2 cue uuids (repeated {1})
///     CCLI           1 author, 2 artist, 3 song title, 4 publisher,
///                    5 copyright year, 6 song number, 7 display, 8 album
///     Cue            1 uuid, 2 name, 10 actions, 12 enabled
///     Action         1 uuid, 3 label {2 text}, 6 enabled, 9 type
///                    (11 slide, 2 media, 23 macro), 20 media, 23 slide
///     Slide action   23 {2 presentation slide {1 base slide, 2 notes {1 rtf}}}
///     Base slide     1 elements, 6 size {1 w, 2 h}, 7 uuid
///     Slide element  1 graphics element {1 uuid, 2 name, 3 bounds
///                    {1 origin {1 x, 2 y}, 2 size {1 w, 2 h}}, 13 text}
///     Text           3 attributes {1 font {1 name, 2 size, 9 family},
///                    3 color, 13 chords}, 5 rtf, 6 vertical alignment (0 top, 1 middle, 2 bottom)
///     Media action   20 {5 media {2 url {1 absolute, 4 relative {1 root, 2 path}}}}
///
/// Proto3 leaves zero values out, so a missing number reads as 0 and a missing flag as false.
public static class ProPresenterImport
{
    // MARK: Files

    /// A `.pro` or `.pro6` file, by its extension. The file's name is the presentation's name.
    public static Presentation FromFile(string path)
    {
        var fileName = Path.GetFileName(path);
        byte[] data;
        try { data = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw ImportException.Unreadable(fileName); }
        var title = Path.GetFileNameWithoutExtension(path);
        if (Path.GetExtension(path).Equals(".pro6", StringComparison.OrdinalIgnoreCase))
            return FromPro6(Encoding.UTF8.GetString(StripBom(data)), title, path);
        return FromPro(data, title, path);
    }

    /// Every `.pro` file under a folder, in path order, each with its presentation or the reason it failed.
    public static IReadOnlyList<(string Path, Presentation? Presentation, string? Error)> FromFolder(string folder)
    {
        if (!Directory.Exists(folder)) return [];
        var files = new List<string>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = true };
        foreach (var f in Directory.EnumerateFiles(folder, "*", options))
            if (Path.GetExtension(f).Equals(".pro", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f).StartsWith('.'))
                files.Add(f);
        files.Sort(NaturalCompare);
        var result = new List<(string, Presentation?, string?)>();
        foreach (var f in files)
        {
            try { result.Add((f, FromFile(f), null)); }
            catch (ImportException e) { result.Add((f, null, e.Message)); }
        }
        return result;
    }

    // MARK: ProPresenter 7

    /// A ProPresenter 7 presentation. The name stored in the file is used, else `fallbackTitle`.
    public static Presentation FromPro(byte[] data, string fallbackTitle) => FromPro(data, fallbackTitle, null);

    /// With `path`, the file's own name wins over the stored one (ProPresenter's library shows the file name, and
    /// the stored name is often stale after a rename), media are looked for beside the library the file is in, the
    /// folder helps choose the presentation's kind, and the file's date becomes its modified date.
    public static Presentation FromPro(byte[] data, string fallbackTitle, string? path)
    {
        var what = path is null ? "The file" : Path.GetFileName(path);
        var fileName = CleanTitle(path is null ? (fallbackTitle.Length > 0 ? fallbackTitle : "Untitled") : Path.GetFileNameWithoutExtension(path));
        if (data.AsSpan().StartsWith("<?xml"u8) || data.AsSpan().StartsWith("<RVPresentationDocument"u8))
            throw ImportException.Unsupported($"A ProPresenter 6 file ({(path is null ? "XML" : Path.GetFileName(path))})");
        var m = new PBMessage(data);
        // A real presentation has a uuid (2) and a name (3), or at least cues.
        if (m.Fields.Count == 0 || !(m.Has(13) || m.Has(12) || (m.Has(2) && m.String(3) is not null)))
            throw ImportException.NotAPresentation(what);

        var ids = new IdMap();
        var name = path is not null ? fileName : (NonEmpty(m.String(3)) ?? fileName);
        var p = Presentation.Make(name);
        p.Json.Remove("themeID");   // follows its type's theme

        if (m.Message(14) is { } c)
        {
            var ccli = (JsonObject)p.Json["ccli"]!;
            ccli["author"] = NonEmpty(c.String(1)) ?? NonEmpty(c.String(2)) ?? "";
            ccli["publisher"] = c.String(4) ?? "";
            if (c.Int(5) is long y and > 0) ccli["copyrightYear"] = y.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (c.Int(6) is long n and > 0) ccli["songNumber"] = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // Cues, by uuid
        var media = new MediaResolver(path);
        var cues = new List<(string Key, JsonObject Slide)>();
        var cueMessages = m.Messages(13);
        for (var i = 0; i < cueMessages.Count; i++)
        {
            var cm = cueMessages[i];
            var key = cm.Message(1)?.String(1) ?? $"cue-{i}";
            cues.Add((key, SlideFrom(cm, key, ids, media)));
        }
        var cueByKey = new Dictionary<string, JsonObject>();
        foreach (var (key, slide) in cues) cueByKey.TryAdd(key, slide);

        // Groups, in order, with their cues in order. A slide's JSON is copied into each group that holds it.
        var used = new HashSet<string>();
        var groupMessages = m.Messages(12);
        for (var gi = 0; gi < groupMessages.Count; gi++)
        {
            var g = groupMessages[gi];
            var info = g.Message(1);
            var gkey = info?.Message(1)?.String(1) ?? $"group-{gi}";
            var gname = NonEmpty(info?.String(2)) ?? $"Group {gi + 1}";
            var color = (info?.Message(3) is { } cm ? ColorFrom(cm) : null) ?? SlideGroup.DefaultColor(gname);
            var group = MakeGroup(ids.Id(gkey), gname, color);
            foreach (var r in g.Messages(2))
            {
                if (r.String(1) is not { } k || !cueByKey.TryGetValue(k, out var s)) continue;
                var copy = (JsonObject)s.DeepClone();
                if (used.Contains(k)) copy["id"] = Json.IdString(Guid.NewGuid());   // the same cue twice gets its own slide id
                used.Add(k);
                group.Add(new Slide(copy));
            }
            p.Add(group);
        }
        // Cues no group holds (rare; older files) still come across.
        var loose = cues.Where(x => !used.Contains(x.Key)).ToList();
        if (loose.Count > 0)
        {
            var group = MakeGroup(Guid.NewGuid(), p.Groups.Count == 0 ? "Slides" : "Other Slides", SlideGroup.DefaultColor(""));
            foreach (var (_, s) in loose) group.Add(new Slide((JsonObject)s.DeepClone()));
            p.Add(group);
        }

        // Arrangements, by group uuid
        var groupIds = p.Groups.Select(x => x.Id).ToHashSet();
        var arrangements = p.Json.ArrMake("arrangements");
        var arrangementMessages = m.Messages(11);
        for (var ai = 0; ai < arrangementMessages.Count; ai++)
        {
            var a = arrangementMessages[ai];
            var akey = a.Message(1)?.String(1) ?? $"arrangement-{ai}";
            var refs = a.Messages(3).Select(x => x.String(1)).OfType<string>().Select(ids.Existing)
                .OfType<Guid>().Where(groupIds.Contains).ToList();
            arrangements.Add(MakeArrangement(ids.Id(akey), NonEmpty(a.String(2)) ?? $"Arrangement {ai + 1}", refs));
        }
        var list = p.Arrangements;
        if (m.Message(10)?.String(1) is { } sel && ids.Existing(sel) is { } selId && list.Any(x => x.Id == selId))
            p.Json["arrangementID"] = Json.IdString(selId);
        else if (list.FirstOrDefault(x => x.GroupIds.Count > 0) is { Id: var first } && first != Guid.Empty)
            // Some files carry a full arrangement but select none; sing it, not the file order.
            p.Json["arrangementID"] = Json.IdString(first);

        p.Json["kind"] = KindName(KindOf(p, path));
        if (path is not null && File.Exists(path))
            p.Json["modified"] = Json.DateString(File.GetLastWriteTimeUtc(path));
        return p;
    }

    // MARK: Cues

    private static JsonObject SlideFrom(PBMessage c, string key, IdMap ids, MediaResolver media)
    {
        var s = new JsonObject
        {
            ["id"] = Json.IdString(ids.Id(key)),
            ["label"] = "",
            ["elements"] = new JsonArray(),
            ["notes"] = "",
            ["actions"] = new JsonArray(),
            // Enabled is field 12; proto3 leaves it out when false.
            ["enabled"] = c.Bool(12) ?? false,
        };
        var cueName = c.String(2) ?? "";
        var label = "";
        var hasElements = false;

        foreach (var a in c.Messages(10))
        {
            var type = a.Int(9) ?? 0;
            if (a.Message(23) is { } slide)
            {
                if (label.Length == 0) label = a.Message(3)?.String(2) ?? "";
                if (slide.Message(2) is { } ps)
                {
                    var elements = Elements(ps.Message(1));
                    s["elements"] = elements;
                    hasElements = elements.Count > 0;
                    s.SetOrRemove("chords", Chords(ps.Message(1)));
                    if (ps.Message(2)?.Bytes(1) is { } n) s["notes"] = Rtf.PlainText(n);
                }
            }
            else if (type == 2 || a.Has(20))
            {
                if (s["media"] is null && media.Resolve(a.Message(20)) is { } r) s["media"] = r.Json;
            }
        }
        s["label"] = NonEmpty(label) ?? (hasElements ? "" : cueName);
        return s;
    }

    private static JsonArray Elements(PBMessage? b)
    {
        var output = new JsonArray();
        if (b is null) return output;
        var size = b.Message(6);
        var sw = Positive(size?.Double(1)) ?? Canvas.Width;
        var sh = Positive(size?.Double(2)) ?? Canvas.Height;
        double sx = Canvas.Width / sw, sy = Canvas.Height / sh;
        var scale = Math.Min(sx, sy);

        var found = new List<(string Text, Box Box, Rtf.Style? Style)>();
        foreach (var e in b.Messages(1))
        {
            if (e.Message(1) is not { } g || g.Message(13) is not { } t || t.Bytes(5) is not { } rtf) continue;
            var doc = Rtf.Read(rtf);
            var text = doc is not null ? Rtf.Text(doc) : Rtf.PlainText(rtf);
            if (text.Length == 0) continue;
            var bounds = g.Message(3);
            var box = new Box((bounds?.Message(1)?.Double(1) ?? 0) * sx,
                              (bounds?.Message(1)?.Double(2) ?? 0) * sy,
                              (Positive(bounds?.Message(2)?.Double(1)) ?? sw) * sx,
                              (Positive(bounds?.Message(2)?.Double(2)) ?? sh) * sy);
            var style = doc is not null ? Rtf.StyleOf(doc, scale) : null;
            if (style is not null)
            {
                // ProPresenter's own attributes name the font even when the RTF's names a substitute.
                if (t.Message(3)?.Message(1) is { } font)
                {
                    if (NonEmpty(font.String(9)) is { } fam) style.Font = fam;
                    else if (NonEmpty(font.String(1)) is { } n && style.Font == "Helvetica") style.Font = n;
                    if (font.String(1) is { } fn && style.Weight == 400) style.Weight = Rtf.WeightNamed(fn);
                }
                style.VAlign = (t.Int(6) ?? 0) switch { 0 => VAlign.Top, 2 => VAlign.Bottom, _ => VAlign.Middle };
            }
            found.Add((text, box, style));
        }
        if (found.Count == 1)
        {
            // One block of words follows the theme.
            output.Add(SlideElement.MakeText(found[0].Text).Json);
            return output;
        }
        foreach (var f in found)
        {
            var el = SlideElement.MakeText(f.Text).Json;
            el["box"] = f.Box.ToJson();
            if (f.Style is not null) el["style"] = f.Style.ToJson();
            output.Add(el);
        }
        return output;
    }

    /// The chords ProPresenter keeps on a slide's words (chord charts): text attributes 13 {1 range {1 start,
    /// 2 end}, 7 chord}, start counted in the words' UTF-16 characters (missing when 0). Returned as the words with
    /// [chord] marks, or null when the slide has none.
    public static string? Chords(PBMessage? b)
    {
        if (b is null) return null;
        var parts = new List<string>();
        foreach (var e in b.Messages(1))
        {
            if (e.Message(1) is not { } g || g.Message(13) is not { } t || t.Bytes(5) is not { } rtf
                || Rtf.Read(rtf) is not { } doc) continue;
            var marks = (t.Message(3)?.Messages(13) ?? [])
                .Select(x => (At: (int)Math.Clamp(x.Message(1)?.Int(1) ?? 0, 0, int.MaxValue), Chord: NonEmpty(x.String(7))))
                .Where(x => x.Chord is not null).OrderBy(x => x.At).ToList();
            if (marks.Count == 0) continue;
            var s = doc.Text;
            var sb = new StringBuilder();
            var at = 0;
            foreach (var (pos, chord) in marks)
            {
                var to = Math.Min(Math.Max(pos, at), s.Length);
                sb.Append(s, at, to - at).Append('[').Append(chord).Append(']');
                at = to;
            }
            sb.Append(s, at, s.Length - at);
            parts.Add(Rtf.Clean(sb.ToString()));
        }
        return parts.Count == 0 ? null : string.Join("\n", parts);
    }

    // MARK: ProPresenter 6

    /// A ProPresenter 6 presentation (an RVPresentationDocument): groups with their names and colours, slides with
    /// label, notes and enabled, the words from each text element's RTF (or plain text), arrangements and CCLI.
    public static Presentation FromPro6(string xml, string fallbackTitle) => FromPro6(xml, fallbackTitle, null);

    public static Presentation FromPro6(string xml, string fallbackTitle, string? path)
    {
        var what = path is null ? (fallbackTitle.Length > 0 ? fallbackTitle : "The file") : Path.GetFileName(path);
        var reader = new Pro6Reader();
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true };
            using var x = XmlReader.Create(new StringReader(xml), settings);
            reader.Read(x);
        }
        catch (XmlException)
        {
            if (reader.Groups.Count == 0) throw ImportException.Unreadable(what);
        }

        var name = path is null ? (fallbackTitle.Length > 0 ? fallbackTitle : "Untitled") : Path.GetFileNameWithoutExtension(path);
        var p = Presentation.Make(name);
        for (var i = 0; i < reader.Groups.Count; i++)
        {
            var g = reader.Groups[i];
            var group = MakeGroup(reader.Ids.TryGetValue(g.Uuid, out var id) ? id : Guid.NewGuid(),
                g.Name.Length == 0 ? $"Group {i + 1}" : g.Name, g.Color ?? SlideGroup.DefaultColor(g.Name));
            foreach (var s in g.Slides) group.Add(new Slide(s));
            p.Add(group);
        }
        var arrangements = p.Json.ArrMake("arrangements");
        foreach (var a in reader.Arrangements)
        {
            var refs = a.GroupIds.Select(k => reader.Ids.TryGetValue(k, out var gid) ? gid : (Guid?)null).OfType<Guid>().ToList();
            if (refs.Count == 0) continue;
            var aid = Guid.NewGuid();
            arrangements.Add(MakeArrangement(aid, a.Name.Length == 0 ? "Arrangement" : a.Name, refs));
            if (reader.SelectedArrangement is { } sel && sel == a.Uuid) p.Json["arrangementID"] = Json.IdString(aid);
        }
        var ccli = (JsonObject)p.Json["ccli"]!;
        ccli["songNumber"] = reader.Ccli.SongNumber;
        ccli["author"] = reader.Ccli.Author;
        ccli["publisher"] = reader.Ccli.Publisher;
        ccli["copyrightYear"] = reader.Ccli.CopyrightYear;
        p.Json["kind"] = KindName(KindOf(p, path));
        if (p.Groups.Count == 0) throw ImportException.Unreadable(what);
        return p;
    }

    private sealed class Pro6Reader
    {
        public sealed class Group
        {
            public string Uuid = "", Name = "";
            public Rgba? Color;
            public List<JsonObject> Slides = new();
        }

        public sealed class Arr
        {
            public string Uuid = "", Name = "";
            public List<string> GroupIds = new();
        }

        public readonly List<Group> Groups = new();
        public readonly List<Arr> Arrangements = new();
        public readonly Dictionary<string, Guid> Ids = new();
        public (string SongNumber, string Author, string Publisher, string CopyrightYear) Ccli = ("", "", "", "");
        public string? SelectedArrangement;

        private JsonObject? slide;
        private readonly List<string> texts = new();
        private int inText;
        private string? stringKind;          // "RTFData", "PlainText", "groupID"
        private readonly StringBuilder buffer = new();
        private bool inGroupIds;

        public void Read(XmlReader x)
        {
            while (x.Read())
            {
                switch (x.NodeType)
                {
                    case XmlNodeType.Element:
                        var empty = x.IsEmptyElement;
                        var name = x.LocalName;
                        Start(name, x);
                        if (empty) End(name);
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                        if (stringKind is not null) buffer.Append(x.Value);
                        break;
                    case XmlNodeType.EndElement:
                        End(x.LocalName);
                        break;
                }
            }
        }

        private void Start(string name, XmlReader a)
        {
            switch (name)
            {
                case "RVPresentationDocument":
                    Ccli = (a.GetAttribute("CCLISongNumber") ?? "", a.GetAttribute("CCLIAuthor") ?? "",
                        a.GetAttribute("CCLIPublisher") ?? "", a.GetAttribute("CCLICopyrightYear") ?? "");
                    var sel = a.GetAttribute("selectedArrangementID");
                    SelectedArrangement = string.IsNullOrEmpty(sel) ? null : sel;
                    break;
                case "RVSlideGrouping":
                    var uuid = a.GetAttribute("uuid") ?? Guid.NewGuid().ToString();
                    if (!Ids.ContainsKey(uuid)) Ids[uuid] = Guid.NewGuid();
                    Groups.Add(new Group { Uuid = uuid, Name = a.GetAttribute("name") ?? "", Color = ColorFrom(a.GetAttribute("color")) });
                    break;
                case "RVDisplaySlide":
                    slide = new JsonObject
                    {
                        ["id"] = Json.IdString(Guid.NewGuid()),
                        ["label"] = a.GetAttribute("label") ?? "",
                        ["elements"] = new JsonArray(),
                        ["notes"] = a.GetAttribute("notes") ?? "",
                        ["actions"] = new JsonArray(),
                        ["enabled"] = (a.GetAttribute("enabled") ?? "true") != "false",
                    };
                    texts.Clear();
                    break;
                case "RVTextElement":
                    inText++;
                    break;
                case "RVSongArrangement":
                    Arrangements.Add(new Arr { Uuid = a.GetAttribute("uuid") ?? "", Name = a.GetAttribute("name") ?? "" });
                    break;
                case "array":
                    if (a.GetAttribute("rvXMLIvarName") == "groupIDs") inGroupIds = true;
                    break;
                case "NSString":
                    var ivar = a.GetAttribute("rvXMLIvarName");
                    if (inText > 0 && ivar is "RTFData" or "PlainText") { stringKind = ivar; buffer.Clear(); }
                    else if (inGroupIds) { stringKind = "groupID"; buffer.Clear(); }
                    break;
            }
        }

        private void End(string name)
        {
            switch (name)
            {
                case "NSString":
                    if (stringKind is not { } kind) return;
                    var raw = buffer.ToString().Trim();
                    switch (kind)
                    {
                        case "RTFData":
                            if (Base64(raw) is { } d) texts.Add(Rtf.PlainText(d));
                            break;
                        case "PlainText":
                            // Only used when the element carries no RTF.
                            if (Base64(raw) is { } pd && texts.Count == 0)
                            {
                                try { texts.Add(new UTF8Encoding(false, true).GetString(pd)); } catch (DecoderFallbackException) { }
                            }
                            break;
                        default:
                            if (Arrangements.Count > 0) Arrangements[^1].GroupIds.Add(raw);
                            break;
                    }
                    stringKind = null;
                    break;
                case "RVTextElement":
                    inText = Math.Max(0, inText - 1);
                    break;
                case "RVDisplaySlide":
                    if (slide is null) return;
                    // ProPresenter's empty-box prompt is not slide text.
                    var text = string.Join("\n", texts.Select(t => t.Trim()).Where(t => t.Length > 0 && t != "Double-click to edit"));
                    slide["elements"] = new JsonArray(SlideElement.MakeText(text).Json);
                    if (Groups.Count == 0) Groups.Add(new Group { Uuid = Guid.NewGuid().ToString(), Name = "Slides" });
                    Groups[^1].Slides.Add(slide);
                    slide = null;
                    break;
                case "array":
                    inGroupIds = false;
                    break;
            }
        }

        private static byte[]? Base64(string s)
        {
            try { return Convert.FromBase64String(s); } catch (FormatException) { return null; }
        }

        /// "r g b a" with each from 0 to 1. A colour with no alpha is none.
        private static Rgba? ColorFrom(string? s)
        {
            if (s is null) return null;
            var parts = s.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(x => double.TryParse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : (double?)null)
                .OfType<double>().ToList();
            if (parts.Count < 3) return null;
            if (parts.Count >= 4 && parts[3] == 0) return null;
            return new Rgba(parts[0], parts[1], parts[2]);
        }
    }

    // MARK: Kinds

    /// What an imported presentation is. The ProPresenter library folder it came from says the most (Songs,
    /// Message, Service Elements, Pre-Service, Lobby, Videos), then its name, then its contents: CCLI details or
    /// song section names make a song; anything else with several slides of words is a message.
    public static PresentationKind KindOf(Presentation p, string? path = null)
    {
        var name = p.Name.ToLowerInvariant();
        var folder = path is null ? "" : (Path.GetFileName(Path.GetDirectoryName(path)) ?? "").ToLowerInvariant();
        if (name.Contains("announcement") || folder.Contains("announcement")) return PresentationKind.Announcement;
        var ccli = p.Json.Obj("ccli");
        if ((ccli?.Str("songNumber") ?? "").Length > 0 || (ccli?.Str("author") ?? "").Length > 0) return PresentationKind.Song;
        var songLike = p.Groups.Any(g => IsSectionName(g.Name) || IsSectionLike(g.Name));
        if (folder.Contains("song") || folder.Contains("worship"))
            return songLike || p.Groups.Count > 1 ? PresentationKind.Song : PresentationKind.Other;
        if (folder.Contains("message") || folder.Contains("sermon")) return PresentationKind.Message;
        string[] elements = ["loop", "countdown", "bumper", "video", "walk-in", "walk in", "walk-out", "walk out",
                             "closing", "offering", "welcome", "lobby", "pre-service", "post-service", "intro", "outro"];
        string[] elementFolders = ["service elements", "pre-service", "post-service", "lobby", "videos", "media", "elements"];
        if (elements.Any(name.Contains) || elementFolders.Any(folder.Contains))
            return songLike ? PresentationKind.Song : PresentationKind.Other;
        if (songLike) return PresentationKind.Song;
        if (name.Contains("scripture") || name.Contains("reading")) return PresentationKind.Scripture;
        return PresentationKind.Message;
    }

    private static readonly string[] SectionWords =
    [
        "verse", "chorus", "pre-chorus", "prechorus", "pre chorus", "bridge", "tag", "intro", "outro", "ending",
        "interlude", "instrumental", "vamp", "refrain", "turnaround", "title", "hook",
    ];

    /// A lyric section heading: "[Anything]", or a section word alone or with a number ("Verse 2", "Chorus x2:").
    private static bool IsSectionName(string line)
    {
        var t = line.Trim();
        if (t.StartsWith('[') && t.EndsWith(']')) return true;
        if (t.EndsWith(':')) t = t[..^1];
        var lower = t.ToLowerInvariant();
        foreach (var w in SectionWords)
        {
            if (lower != w && !lower.StartsWith(w + " ", StringComparison.Ordinal)) continue;
            var rest = lower[w.Length..].Trim();
            if (rest.All(c => char.IsDigit(c) || c == 'x' || c == ' ')) return true;
        }
        return false;
    }

    /// Group names ProPresenter uses that the lyric parser does not know.
    public static bool IsSectionLike(string name)
    {
        var n = name.ToLowerInvariant().Replace(" ", "").Replace("-", "");
        return new[] { "verse", "chorus", "prechorus", "bridge", "refrain", "tag", "vamp", "interlude", "turnaround" }
            .Any(n.StartsWith);
    }

    /// ProPresenter cuts long names at a bracket ("Song Name (Live Version) [feat"). A bracket or parenthesis left
    /// open at the end, and anything after it, is dropped.
    public static string CleanTitle(string s)
    {
        var t = s.Trim();
        foreach (var (open, close) in new[] { ('[', ']'), ('(', ')') })
        {
            var o = t.LastIndexOf(open);
            if (o >= 0 && t.IndexOf(close, o + 1) < 0)
            {
                var cut = t[..o].Trim();
                if (cut.Length > 0) t = cut;
            }
        }
        return t;
    }

    // MARK: Helpers

    private static string KindName(PresentationKind k) => k.ToString().ToLowerInvariant();

    private static SlideGroup MakeGroup(Guid id, string name, Rgba color)
    {
        var g = SlideGroup.Make(name);
        g.Json["id"] = Json.IdString(id);
        g.Json["color"] = color.ToJson();
        return g;
    }

    private static JsonObject MakeArrangement(Guid id, string name, IEnumerable<Guid> groupIds) => new()
    {
        ["id"] = Json.IdString(id),
        ["name"] = name,
        ["groupIDs"] = new JsonArray(groupIds.Select(g => (JsonNode?)JsonValue.Create(Json.IdString(g))).ToArray()),
    };

    private static Rgba? ColorFrom(PBMessage c)
    {
        if (c.Fields.Count == 0) return null;
        double r = c.Double(1) ?? 0, g = c.Double(2) ?? 0, b = c.Double(3) ?? 0, a = c.Double(4) ?? 0;
        if (!double.IsFinite(r) || !double.IsFinite(g) || !double.IsFinite(b) || !double.IsFinite(a)) return null;
        return new Rgba(Clamp(r), Clamp(g), Clamp(b), a == 0 ? 1 : Clamp(a));
    }

    private static double Clamp(double v) => Math.Min(1, Math.Max(0, v));
    private static double? Positive(double? v) => v is { } d && d > 0 && double.IsFinite(d) ? d : null;
    private static string? NonEmpty(string? s) => s?.Trim() is { Length: > 0 } t ? t : null;

    private static byte[] StripBom(byte[] d) => d.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? d[3..] : d;

    /// Paths in the order Finder or Explorer would list them: "Song 2" before "Song 10".
    private static int NaturalCompare(string a, string b)
    {
        int i = 0, j = 0;
        while (i < a.Length && j < b.Length)
        {
            if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
            {
                int si = i, sj = j;
                while (i < a.Length && char.IsDigit(a[i])) i++;
                while (j < b.Length && char.IsDigit(b[j])) j++;
                var na = a[si..i].TrimStart('0');
                var nb = b[sj..j].TrimStart('0');
                if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                var c = string.CompareOrdinal(na, nb);
                if (c != 0) return c;
            }
            else
            {
                var c = string.Compare(a[i].ToString(), b[j].ToString(), StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                i++; j++;
            }
        }
        return (a.Length - i).CompareTo(b.Length - j);
    }

    /// ProPresenter uuid strings to this app's ids: kept when they parse, made up once when they do not, and the
    /// same string always gives the same id.
    private sealed class IdMap
    {
        private readonly Dictionary<string, Guid> map = new();

        public Guid Id(string key)
        {
            if (map.TryGetValue(key, out var u)) return u;
            u = Guid.TryParseExact(key, "D", out var g) ? g : Guid.NewGuid();
            map[key] = u;
            return u;
        }

        public Guid? Existing(string key) => map.TryGetValue(key, out var u) ? u : null;
    }

    /// Finds a slide's media file on this computer. A library copied from another computer carries that computer's
    /// absolute paths, so the relative path is tried against every folder ProPresenter measures from.
    private sealed class MediaResolver
    {
        private readonly List<string> roots = new();

        public MediaResolver(string? presentationPath)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            // The folder that holds this library's "Libraries" folder (a synced or copied workspace).
            if (presentationPath is not null)
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(presentationPath));
                while (!string.IsNullOrEmpty(dir))
                {
                    if (Path.GetFileName(dir) == "Libraries")
                    {
                        if (Path.GetDirectoryName(dir) is { } up) roots.Add(up);
                        break;
                    }
                    dir = Path.GetDirectoryName(dir);
                }
            }
            if (home.Length > 0)
            {
                roots.Add(Path.Combine(home, "Documents", "ProPresenter"));
                foreach (var sub in new[] { "", "Documents", "Videos", "Movies", "Pictures", "Music", "Desktop", "Downloads" })
                    roots.Add(sub.Length == 0 ? home : Path.Combine(home, sub));
            }
        }

        public MediaRef? Resolve(PBMessage? action)
        {
            if (action?.Message(5) is not { } media || media.Message(2) is not { } u) return null;
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var candidates = new List<string>();
            if (u.String(1) is { } abs)
            {
                var path = Uri.TryCreate(abs, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : Uri.UnescapeDataString(abs);
                candidates.Add(path);
                // /Users/<someone else>/... (a Mac's home) or C:\Users\<someone else>\... on this computer's home
                var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
                if (parts.Count > 0 && parts[0].EndsWith(':')) parts.RemoveAt(0);
                if (home.Length > 0 && parts.Count > 2 && parts[0].Equals("Users", StringComparison.OrdinalIgnoreCase))
                    candidates.Add(Path.Combine([home, .. parts.Skip(2)]));
            }
            if (u.Message(4)?.String(2) is { Length: > 0 } rel)
            {
                var relParts = rel.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
                foreach (var root in roots) candidates.Add(Path.Combine([root, .. relParts]));
            }
            foreach (var c in candidates)
            {
                if (c.Length == 0 || !File.Exists(c)) continue;
                var kind = MediaRef.KindForFile(c);
                if (kind is MediaKind.Image or MediaKind.Video or MediaKind.Audio)
                    return MediaRef.Make(Path.GetFullPath(c), kind, loop: kind == MediaKind.Video);
            }
            return null;
        }
    }
}
