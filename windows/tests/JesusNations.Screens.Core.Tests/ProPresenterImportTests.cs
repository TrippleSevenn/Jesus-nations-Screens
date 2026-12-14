using System.Text;
using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Writes protobuf wire format, to build ProPresenter 7 files with the field numbers the importer reads.
internal sealed class Pb
{
    private readonly List<byte> bytes = new();

    private void Varint(ulong v)
    {
        while (v >= 0x80) { bytes.Add((byte)(v | 0x80)); v >>= 7; }
        bytes.Add((byte)v);
    }

    private void Key(int field, int wire) => Varint(((ulong)field << 3) | (uint)wire);

    public Pb Int(int field, long v) { Key(field, 0); Varint(unchecked((ulong)v)); return this; }
    public Pb Bytes(int field, byte[] b) { Key(field, 2); Varint((ulong)b.Length); bytes.AddRange(b); return this; }
    public Pb Str(int field, string s) => Bytes(field, Encoding.UTF8.GetBytes(s));
    public Pb Msg(int field, Pb m) => Bytes(field, m.ToArray());
    public Pb Double(int field, double d) { Key(field, 1); bytes.AddRange(BitConverter.GetBytes(d)); return this; }
    public Pb Float(int field, float f) { Key(field, 5); bytes.AddRange(BitConverter.GetBytes(f)); return this; }
    public byte[] ToArray() => bytes.ToArray();

    /// {1 string}: how ProPresenter wraps a uuid.
    public static Pb Uuid(string s) => new Pb().Str(1, s);
}

public class ProPresenterImportTests
{
    const string CueA = "11111111-1111-4111-8111-111111111111";
    const string CueB = "22222222-2222-4222-8222-222222222222";
    const string GroupVerse = "33333333-3333-4333-8333-333333333333";
    const string GroupChorus = "44444444-4444-4444-8444-444444444444";
    const string ArrMain = "55555555-5555-4555-8555-555555555555";

    // Public-domain words only.
    const string RtfVerse = "{\\rtf1\\ansi\\ansicpg1252\\cocoartf2639\n{\\fonttbl\\f0\\fswiss\\fcharset0 Helvetica;}\n"
        + "{\\colortbl;\\red255\\green255\\blue255;}\n{\\*\\expandedcolortbl;;}\n"
        + "\\pard\\qc\\f0\\fs120 \\cf1 Amazing grace caf\\'e9\\par\nhow sweet it\\u8217 ?s the sound}";

    const string RtfNotes = "{\\rtf1\\ansi{\\fonttbl\\f0 Helvetica;}\\f0 Sing it slowly\\par}";

    static string RtfStyled(string words) => "{\\rtf1\\ansi\\ansicpg1252{\\fonttbl\\f0\\fnil\\fcharset0 Montserrat-SemiBold;}\n"
        + "{\\colortbl;\\red255\\green0\\blue0;}\n\\pard\\qr\\f0\\i\\fs100\\cf1 " + words + "}";

    static Pb TextElement(string rtf, Pb? bounds = null, Pb? attributes = null, int? vAlign = null)
    {
        var text = new Pb();
        if (attributes is not null) text.Msg(3, attributes);
        text.Bytes(5, Encoding.ASCII.GetBytes(rtf));
        if (vAlign is { } v) text.Int(6, v);
        var graphics = new Pb().Msg(1, Pb.Uuid(Guid.NewGuid().ToString()));
        if (bounds is not null) graphics.Msg(3, bounds);
        graphics.Msg(13, text);
        return new Pb().Msg(1, graphics);
    }

    static Pb SlideCue(string uuid, string name, bool enabled, Pb baseSlide, string? label = null, string? notesRtf = null)
    {
        var ps = new Pb().Msg(1, baseSlide);
        if (notesRtf is not null) ps.Msg(2, new Pb().Bytes(1, Encoding.ASCII.GetBytes(notesRtf)));
        var action = new Pb().Msg(1, Pb.Uuid(Guid.NewGuid().ToString()));
        if (label is not null) action.Msg(3, new Pb().Str(2, label));
        action.Int(9, 11).Msg(23, new Pb().Msg(2, ps));
        var cue = new Pb().Msg(1, Pb.Uuid(uuid)).Str(2, name).Msg(10, action);
        if (enabled) cue.Int(12, 1);
        return cue;
    }

    static Pb MediaCue(string uuid, string name, string relativePath) =>
        new Pb().Msg(1, Pb.Uuid(uuid)).Str(2, name).Int(12, 1)
            .Msg(10, new Pb().Int(9, 2).Msg(20, new Pb().Msg(5, new Pb().Msg(2, new Pb()
                .Str(1, "file:///Users/someone/Nowhere/" + relativePath)
                .Msg(4, new Pb().Int(1, 1).Str(2, relativePath))))));

    static Pb Group(string uuid, string name, Pb? color, params string[] cues)
    {
        var info = new Pb().Msg(1, Pb.Uuid(uuid)).Str(2, name);
        if (color is not null) info.Msg(3, color);
        var g = new Pb().Msg(1, info);
        foreach (var c in cues) g.Msg(2, Pb.Uuid(c));
        return g;
    }

    /// A song: a verse (one block of words, notes, a label), a chorus of two placed boxes with chords, the verse cue
    /// used twice, a loose media cue, an arrangement and CCLI details.
    static byte[] SampleSong(string mediaPath = "Media/Backgrounds/sky.jpg")
    {
        var verse = new Pb().Msg(1, TextElement(RtfVerse));
        var chordAttributes = new Pb()
            .Msg(13, new Pb().Msg(1, new Pb().Int(2, 1)).Str(7, "G"))                // start 0 is left out
            .Msg(13, new Pb().Msg(1, new Pb().Int(1, 8).Int(2, 9)).Str(7, "D"))
            .Msg(1, new Pb().Str(1, "Montserrat-SemiBold").Str(9, "Montserrat"));
        var bounds = new Pb().Msg(1, new Pb().Double(1, 100).Double(2, 50)).Msg(2, new Pb().Double(1, 640).Double(2, 360));
        var chorus = new Pb()
            .Msg(1, TextElement(RtfStyled("Amazing grace"), bounds, chordAttributes, vAlign: 2))
            .Msg(1, TextElement(RtfStyled("{\\super 1}How sweet"), bounds))
            .Msg(6, new Pb().Double(1, 1280).Double(2, 720));

        return new Pb()
            .Msg(2, Pb.Uuid(Guid.NewGuid().ToString()))
            .Str(3, "Stored Name")
            .Msg(10, Pb.Uuid(ArrMain))
            .Msg(11, new Pb().Msg(1, Pb.Uuid(ArrMain)).Str(2, "Main")
                .Msg(3, Pb.Uuid(GroupChorus)).Msg(3, Pb.Uuid(GroupVerse)).Msg(3, Pb.Uuid("not-a-group")))
            .Msg(12, Group(GroupVerse, "Verse 1", new Pb().Float(1, 1).Float(2, 0.5f).Float(4, 0), CueA))
            .Msg(12, Group(GroupChorus, "Chorus", null, CueB, CueA))
            .Msg(13, SlideCue(CueA, "verse cue", enabled: true, verse, label: "Opening", notesRtf: RtfNotes))
            .Msg(13, SlideCue(CueB, "chorus cue", enabled: false, chorus))
            .Msg(13, MediaCue("66666666-6666-4666-8666-666666666666", "Sky", mediaPath))
            .Msg(14, new Pb().Str(1, "John Newton").Str(4, "Public Domain").Int(5, 1779).Int(6, 12345))
            .ToArray();
    }

    [Fact]
    public void ReadsAProPresenter7Song()
    {
        var p = ProPresenterImport.FromPro(SampleSong(), "Fallback");

        Assert.Equal("Stored Name", p.Name);
        Assert.Equal(PresentationKind.Song, p.Kind);
        Assert.Equal(new[] { "Verse 1", "Chorus", "Other Slides" }, p.Groups.Select(g => g.Name));
        Assert.Equal(Guid.Parse(GroupVerse), p.Groups[0].Id);
        Assert.Equal(Guid.Parse(GroupChorus), p.Groups[1].Id);
        Assert.Equal("#FF8000", p.Groups[0].Color.Hex);
        Assert.Equal(1, p.Groups[0].Color.A);                                      // alpha 0 is read as opaque
        Assert.Equal(SlideGroup.DefaultColor("Chorus"), p.Groups[1].Color);
        Assert.Equal(SlideGroup.DefaultColor(""), p.Groups[2].Color);

        var ccli = p.Json.Obj("ccli")!;
        Assert.Equal("John Newton", ccli.Str("author"));
        Assert.Equal("Public Domain", ccli.Str("publisher"));
        Assert.Equal("1779", ccli.Str("copyrightYear"));
        Assert.Equal("12345", ccli.Str("songNumber"));
        Assert.Null(p.ThemeId);
    }

    [Fact]
    public void DecodesSlideWordsNotesAndLabels()
    {
        var p = ProPresenterImport.FromPro(SampleSong(), "Fallback");
        var verse = p.Groups[0].Slides.Single();

        Assert.Equal(Guid.Parse(CueA), verse.Id);
        Assert.Equal("Amazing grace caf\u00e9\nhow sweet it\u2019s the sound", verse.PlainText);
        Assert.Equal("Opening", verse.Label);
        Assert.Equal("Sing it slowly", verse.Notes);
        Assert.True(verse.Enabled);
        var only = Assert.Single(verse.Elements);
        Assert.Equal(Box.Safe, only.Box);                                          // one block follows the theme
        Assert.Null(only.OwnStyle);
        Assert.Null(verse.Chords);
    }

    [Fact]
    public void PlacedBoxesKeepTheirPlaceStyleAndChords()
    {
        var p = ProPresenterImport.FromPro(SampleSong(), "Fallback");
        var chorus = p.Groups[1].Slides;
        Assert.Equal(2, chorus.Count);
        var s = chorus[0];
        Assert.Equal(Guid.Parse(CueB), s.Id);
        Assert.False(s.Enabled);                                                   // field 12 left out
        Assert.Equal("", s.Label);

        Assert.Equal(new[] { "Amazing grace", "1 How sweet" }, s.Elements.Select(e => e.Text));
        Assert.Equal(new Box(150, 75, 960, 540), s.Elements[0].Box);               // 1280 by 720 scaled to 1920 by 1080
        var style = s.Elements[0].OwnStyle!;
        Assert.Equal("Montserrat", style.Font);
        Assert.Equal(600, style.Weight);
        Assert.True(style.Italic);
        Assert.Equal(75, style.Size);                                              // 50 points times 1.5
        Assert.Equal("#FF0000", style.Color.Hex);
        Assert.Equal(HAlign.Trailing, style.HAlign);
        Assert.Equal(VAlign.Bottom, style.VAlign);
        Assert.False(style.Shadow);
        Assert.Equal(VAlign.Top, s.Elements[1].OwnStyle!.VAlign);

        Assert.Equal("[G]Amazing [D]grace", s.Chords);

        // The verse cue in the chorus too: the same words, its own slide id.
        Assert.Equal(p.Groups[0].Slides[0].PlainText, chorus[1].PlainText);
        Assert.NotEqual(p.Groups[0].Slides[0].Id, chorus[1].Id);
    }

    [Fact]
    public void ReadsArrangementsAndTheSelectedOne()
    {
        var p = ProPresenterImport.FromPro(SampleSong(), "Fallback");
        var a = Assert.Single(p.Arrangements);
        Assert.Equal(Guid.Parse(ArrMain), a.Id);
        Assert.Equal("Main", a.Name);
        Assert.Equal(new[] { Guid.Parse(GroupChorus), Guid.Parse(GroupVerse) }, a.GroupIds);   // unknown uuids dropped
        Assert.Equal(Guid.Parse(ArrMain), p.ArrangementId);
        Assert.Equal(new[] { "Chorus", "Chorus", "Verse 1" }, p.Ordered().Select(x => x.Group.Name));
    }

    [Fact]
    public void FindsMediaBesideTheLibraryAndUsesTheFileName()
    {
        using var t = new TempLibrary(withFixture: false);
        var media = Path.Combine(t.Root, "Media", "Backgrounds", "sky.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(media)!);
        File.WriteAllBytes(media, [0xFF, 0xD8, 0xFF]);
        var folder = Path.Combine(t.Root, "Libraries", "Songs");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "Grace Song (Live [feat.pro");
        File.WriteAllBytes(file, SampleSong());

        var p = ProPresenterImport.FromFile(file);
        Assert.Equal("Grace Song", p.Name);                                       // the cut-off bracket dropped
        var loose = p.Groups[2].Slides.Single();
        Assert.Equal("Sky", loose.Label);                                         // no words: the cue's name
        Assert.Equal(MediaKind.Image, loose.Media!.Kind);
        Assert.Equal(Path.GetFullPath(media).Replace('\\', '/'), loose.Media.Path);
        Assert.False(loose.Media.Loop);

        var all = ProPresenterImport.FromFolder(t.Root);
        var one = Assert.Single(all);
        Assert.Null(one.Error);
        Assert.Equal("Grace Song", one.Presentation!.Name);
    }

    [Fact]
    public void MissingMediaIsLeftOut()
    {
        var p = ProPresenterImport.FromPro(SampleSong("Nowhere/missing-" + Guid.NewGuid().ToString("N") + ".jpg"), "Fallback");
        Assert.Null(p.Groups[2].Slides.Single().Media);
    }

    [Fact]
    public void FilesThatAreNotPresentationsThrow()
    {
        var empty = Assert.Throws<ImportException>(() => ProPresenterImport.FromPro([], "Empty"));
        Assert.Equal("The file is not a ProPresenter presentation.", empty.Message);
        Assert.Throws<ImportException>(() => ProPresenterImport.FromPro(new Pb().Str(1, "just a string").ToArray(), "X"));
        var six = Assert.Throws<ImportException>(() => ProPresenterImport.FromPro(Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><a/>"), "X"));
        Assert.Contains("ProPresenter 6", six.Message);

        Assert.Throws<ImportException>(() => ProPresenterImport.FromPro6("<html><body>Not a song</body></html>", "Page"));
        Assert.Throws<ImportException>(() => ProPresenterImport.FromPro6("<<< not xml", "Broken"));
    }

    [Fact]
    public void RtfEscapesAndFallbacks()
    {
        static string Plain(string rtf) => Rtf.PlainText(Encoding.ASCII.GetBytes(rtf));

        Assert.Equal("na\u00efve r\u00e9sum\u00e9", Plain("{\\rtf1\\ansi na\\'efve r\\'e9sum\\'e9}"));
        Assert.Equal("\u201cgrace\u201d \u2014 sweet", Plain("{\\rtf1\\ansi \\ldblquote grace\\rdblquote  \\emdash  sweet}"));
        Assert.Equal("\u00e9t\u00e9", Plain("{\\rtf1\\ansi\\uc2 \\u233\\'3f\\'3ft\\u233 ??}"));
        Assert.Equal("a {brace} and \\ slash", Plain("{\\rtf1 a \\{brace\\} and \\\\ slash}"));
        Assert.Equal("line one\nline two", Plain("{\\rtf1 line one\\line line two\\par\\par}"));
        Assert.Equal("1 In the beginning", Plain("{\\rtf1 {\\super 1}In the beginning}"));
        Assert.Equal("Hidden not", Plain("{\\rtf1 {\\*\\comment secret}Hidden {\\info {\\title x}}not}"));
        // Damaged RTF (unbalanced) still gives its words.
        Assert.Equal("Broken\nwords", Plain("{\\rtf1{\\fonttbl\\f0 Helvetica;}\\f0 Broken\\par words"));
        Assert.Equal("plain text", Plain("plain text"));
        // Zero width chord anchors and non-breaking spaces.
        Assert.Equal("sweet sound", Rtf.Clean("  sweet\u00a0\u200bsound \r\n"));
    }

    [Fact]
    public void ProtobufReaderIsForgiving()
    {
        var bytes = new Pb().Int(1, 300).Str(2, "hi").Double(3, 2.5).Float(4, 1.5f).Msg(5, new Pb().Int(1, 7)).ToArray();
        var m = new PBMessage(bytes);
        Assert.True(m.Complete);
        Assert.Equal(300, m.Int(1));
        Assert.Equal("hi", m.String(2));
        Assert.Equal(2.5, m.Double(3));
        Assert.Equal(1.5, m.Double(4));
        Assert.Equal(7, m.At(5)!.Int(1));
        Assert.Null(m.String(9));
        Assert.Null(m.At(5, 1));

        var cut = new PBMessage(bytes[..^1]);
        Assert.False(cut.Complete);
        Assert.Equal("hi", cut.String(2));                                        // what came before is kept
    }

    static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s));

    static string SamplePro6() => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <RVPresentationDocument CCLISongNumber="22025" CCLIAuthor="John Newton" CCLIPublisher="Public Domain" CCLICopyrightYear="1779" selectedArrangementID="arr-2">
          <array rvXMLIvarName="groups">
            <RVSlideGrouping name="Verse 1" uuid="g-1" color="0 0 1 1">
              <array rvXMLIvarName="slides">
                <RVDisplaySlide label="First" notes="Slow start" enabled="true">
                  <array rvXMLIvarName="displayElements">
                    <RVTextElement>
                      <NSString rvXMLIvarName="RTFData">{B64("{\\rtf1\\ansi{\\fonttbl\\f0 Helvetica;}\\f0 Amazing grace\\par how sw\\'e9et the sound}")}</NSString>
                      <NSString rvXMLIvarName="PlainText">{B64("ignored")}</NSString>
                    </RVTextElement>
                    <RVTextElement>
                      <NSString rvXMLIvarName="PlainText">{B64("Double-click to edit")}</NSString>
                    </RVTextElement>
                  </array>
                </RVDisplaySlide>
                <RVDisplaySlide label="" notes="" enabled="false">
                  <array rvXMLIvarName="displayElements">
                    <RVTextElement>
                      <NSString rvXMLIvarName="PlainText">{B64("That saved a soul like me")}</NSString>
                    </RVTextElement>
                  </array>
                </RVDisplaySlide>
              </array>
            </RVSlideGrouping>
            <RVSlideGrouping name="Chorus" uuid="g-2" color="0 0 0 0">
              <array rvXMLIvarName="slides">
                <RVDisplaySlide label="Refrain">
                  <array rvXMLIvarName="displayElements"/>
                </RVDisplaySlide>
              </array>
            </RVSlideGrouping>
          </array>
          <array rvXMLIvarName="arrangements">
            <RVSongArrangement name="Empty" uuid="arr-1"><array rvXMLIvarName="groupIDs"/></RVSongArrangement>
            <RVSongArrangement name="Main" uuid="arr-2">
              <array rvXMLIvarName="groupIDs"><NSString>g-2</NSString><NSString>g-1</NSString><NSString>g-9</NSString></array>
            </RVSongArrangement>
          </array>
        </RVPresentationDocument>
        """;

    [Fact]
    public void ReadsAProPresenter6Song()
    {
        var p = ProPresenterImport.FromPro6(SamplePro6(), "Amazing Grace");

        Assert.Equal("Amazing Grace", p.Name);
        Assert.Equal(PresentationKind.Song, p.Kind);
        Assert.Equal(new[] { "Verse 1", "Chorus" }, p.Groups.Select(g => g.Name));
        Assert.Equal("#0000FF", p.Groups[0].Color.Hex);
        Assert.Equal(SlideGroup.DefaultColor("Chorus"), p.Groups[1].Color);         // alpha 0 is no colour

        var slides = p.Groups[0].Slides;
        Assert.Equal("Amazing grace\nhow sw\u00e9et the sound", slides[0].PlainText);
        Assert.Equal("First", slides[0].Label);
        Assert.Equal("Slow start", slides[0].Notes);
        Assert.True(slides[0].Enabled);
        Assert.Equal("That saved a soul like me", slides[1].PlainText);
        Assert.False(slides[1].Enabled);
        var empty = p.Groups[1].Slides.Single();
        Assert.Equal("Refrain", empty.Label);
        Assert.Equal("", Assert.Single(empty.Elements).Text);

        var a = Assert.Single(p.Arrangements);                                     // the empty one is left out
        Assert.Equal("Main", a.Name);
        Assert.Equal(new[] { p.Groups[1].Id, p.Groups[0].Id }, a.GroupIds);
        Assert.Equal(a.Id, p.ArrangementId);

        var ccli = p.Json.Obj("ccli")!;
        Assert.Equal("22025", ccli.Str("songNumber"));
        Assert.Equal("John Newton", ccli.Str("author"));
        Assert.Equal("1779", ccli.Str("copyrightYear"));
    }

    [Fact]
    public void ImportsSaveAndReadBackThroughTheLibrary()
    {
        using var t = new TempLibrary(withFixture: false);
        var lib = Library.Open(t.Root);
        var seven = ProPresenterImport.FromPro(SampleSong(), "Fallback");
        var six = ProPresenterImport.FromPro6(SamplePro6(), "Amazing Grace");
        lib.Add(seven);
        lib.Add(six);
        lib.Save();

        var again = Library.Open(t.Root);
        Assert.Empty(again.Problems);
        foreach (var original in new[] { seven, six })
        {
            var back = again.Presentation(original.Id)!;
            Assert.Equal(Json.ToSwiftJson(original.Json), Json.ToSwiftJson(back.Json));
            Assert.Equal(original.Ordered().Select(x => x.Slide.PlainText), back.Ordered().Select(x => x.Slide.PlainText));
        }
        var chorus = again.Presentation(seven.Id)!.Groups[1].Slides[0];
        Assert.Equal("[G]Amazing [D]grace", chorus.Chords);
        Assert.Equal("Montserrat", chorus.Elements[0].OwnStyle!.Font);
        Assert.Equal("song", again.Presentation(six.Id)!.Json.Str("kind"));
    }
}
