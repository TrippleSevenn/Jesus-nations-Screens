using System.Text;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// A church's own song files and pictures, read as the Mac reads them. Public-domain or made-up words only.
public class ImportTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "jns-import-" + Guid.NewGuid().ToString("N"));
    public ImportTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    private string Write(string name, string text, Encoding? enc = null)
    {
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, text, enc ?? new UTF8Encoding(false));
        return path;
    }

    static IReadOnlyList<(string Group, IReadOnlyList<string> Slides)> Shape(Presentation p) =>
        p.Groups.Select(g => (g.Name, (IReadOnlyList<string>)g.Slides.Select(s => s.PlainText).ToList())).ToList();

    [Fact]
    public void PlainLyricsWithASongSelectFooter()
    {
        var p = TextImport.Any(Write("download.txt", """
            Amazing Grace

            Verse 1
            Amazing grace how sweet the sound
            That saved a wretch like me

            Chorus:
            I once was lost but now am found

            Verse 2
            Was blind but now I see

            Chorus
            I once was lost but now am found

            CCLI Song # 0000001
            John Newton
            © 1779 Public Domain
            For use solely with the SongSelect Terms of Use.
            CCLI License # 12345
            """));
        Assert.Equal("Amazing Grace", p.Name);
        Assert.Equal(new[] { "Verse 1", "Chorus", "Verse 2" }, Shape(p).Select(g => g.Group));   // the repeated chorus is one group
        Assert.Equal("Amazing grace how sweet the sound\nThat saved a wretch like me", Shape(p)[0].Slides[0]);
        var ccli = p.Json["ccli"]!;
        Assert.Equal("0000001", ccli["songNumber"]!.GetValue<string>());
        Assert.Equal("John Newton", ccli["author"]!.GetValue<string>());
        Assert.Equal("1779", ccli["copyrightYear"]!.GetValue<string>());
        Assert.Equal("Public Domain", ccli["publisher"]!.GetValue<string>());
    }

    [Fact]
    public void ChordProKeepsItsChordsForTheStage()
    {
        var p = TextImport.Any(Write("song.cho", """
            {title: Morning Song}
            {artist: A. Writer}
            {key: G}
            {start_of_verse}
            [G]Light comes over the [C]hill
            [D]Birds are singing [G]still
            {end_of_verse}
            {soc}
            [C]Wake up and [G]sing
            {eoc}
            {c: Bridge}
            Every [Em]morning new
            {sot}
            e|---0---|
            {eot}
            """));
        Assert.Equal("Morning Song", p.Name);
        Assert.Equal(new[] { "Verse 1", "Chorus", "Bridge" }, Shape(p).Select(g => g.Group));
        Assert.Equal("Light comes over the hill\nBirds are singing still", Shape(p)[0].Slides[0]);
        Assert.Equal("[G]Light comes over the [C]hill\n[D]Birds are singing [G]still", p.Groups[0].Slides[0].Chords);
        Assert.Equal("G", p.Json["key"]!.GetValue<string>());
        Assert.Equal("A. Writer", p.Json["ccli"]!["author"]!.GetValue<string>());
        Assert.Equal("Every morning new", Shape(p)[2].Slides[0]);
    }

    [Fact]
    public void OpenLyricsWithItsVerseOrder()
    {
        var p = TextImport.Any(Write("song.xml", """
            <?xml version="1.0" encoding="UTF-8"?>
            <song xmlns="http://openlyrics.info/namespace/2009/song" version="0.9">
              <properties>
                <titles><title>Evening Hymn</title></titles>
                <authors><author>A. Writer</author><author>B. Writer</author></authors>
                <copyright>1900 Public Domain</copyright>
                <ccliNo>42</ccliNo>
                <verseOrder>v1 c v2 c</verseOrder>
              </properties>
              <lyrics>
                <verse name="v1"><lines>The day is done<br/>The stars come out</lines></verse>
                <verse name="c"><lines>Rest now <comment>softly</comment>and sleep</lines></verse>
                <verse name="v2"><lines>The night is long</lines><lines>The dawn will come</lines></verse>
                <verse name="v1" lang="de"><lines>Anderes</lines></verse>
              </lyrics>
            </song>
            """));
        Assert.Equal("Evening Hymn", p.Name);
        Assert.Equal(new[] { "Verse 1", "Chorus", "Verse 2" }, Shape(p).Select(g => g.Group));
        Assert.Equal("The day is done\nThe stars come out", Shape(p)[0].Slides[0]);
        Assert.Equal("Rest now and sleep", Shape(p)[1].Slides[0]);
        Assert.Equal(2, Shape(p)[2].Slides.Count);
        var order = p.Arrangements.Single();
        Assert.Equal(p.ArrangementId, order.Id);
        Assert.Equal(new[] { 0, 1, 2, 1 }, order.GroupIds.Select(id => p.Groups.ToList().FindIndex(g => g.Id == id)));
        Assert.Equal("A. Writer, B. Writer", p.Json["ccli"]!["author"]!.GetValue<string>());
        Assert.Equal("42", p.Json["ccli"]!["songNumber"]!.GetValue<string>());
    }

    [Fact]
    public void OddFilesSayWhatsWrong()
    {
        Assert.Throws<ImportException>(() => TextImport.Any(Write("notes.md", "Just some notes")));
        var binary = Path.Combine(dir, "x.txt");
        File.WriteAllBytes(binary, new byte[] { 1, 0, 2, 0, 3 });
        Assert.Throws<ImportException>(() => TextImport.Any(binary));
        Assert.Throws<ImportException>(() => TextImport.Any(Write("old.pro5", "x")));
        // Windows-1252 text from an older PC.
        var p = TextImport.Any(Write("cafe.txt", "Café song", Encoding.Latin1));
        Assert.Equal("Café song", p.Groups[0].Slides[0].PlainText);
        // UTF-16 with its byte order mark.
        var q = TextImport.Any(Write("wide.txt", "[Chorus]\nSing", new UnicodeEncoding(false, true)));
        Assert.Equal("Chorus", q.Groups[0].Name);
    }

    [Fact]
    public void PicturesBecomeADeckInNameOrder()
    {
        var src = Path.Combine(dir, "Easter export");
        Directory.CreateDirectory(Path.Combine(src, "__MACOSX"));
        foreach (var n in new[] { "Easter 10.png", "Easter 9.png", "Easter 1.png", "__MACOSX/Easter 1.png", "notes.txt" })
            File.WriteAllText(Path.Combine(src, n), "x");
        var images = ImageImport.Images(src);
        Assert.Equal(new[] { "Easter 1.png", "Easter 9.png", "Easter 10.png" }, images.Select(Path.GetFileName));
        Assert.Equal("Easter", ImageImport.Name(images));

        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var p = ImageImport.Deck("Easter", images, lib.MediaDir, path => path.EndsWith("9.png") ? (1080, 1080) : null);
        lib.Add(p);
        lib.Save();
        var back = Library.Open(t.Root).Presentation(p.Id)!;
        var slides = back.Groups.Single().Slides;
        Assert.Equal(new[] { "Easter 1", "Easter 9", "Easter 10" }, slides.Select(s => s.Json.Str("label", "")));
        var square = slides[1].Elements.Single();
        Assert.Equal(ElementKind.Media, square.Kind);
        Assert.Equal(new Box(420, 0, 1080, 1080), square.Box);                     // fitted and centred
        Assert.Equal(new Box(0, 0, 1920, 1080), slides[0].Elements.Single().Box);
        var copied = square.Json["media"]!["path"]!.GetValue<string>();
        Assert.StartsWith(Path.Combine(lib.MediaDir, "Easter"), copied);
        Assert.True(File.Exists(copied));
        Assert.Equal(PresentationKind.Other, back.Kind);
        // A second import of the same name gets a folder of its own.
        var again = ImageImport.Deck("Easter", images, lib.MediaDir, _ => null);
        Assert.StartsWith(Path.Combine(lib.MediaDir, "Easter 2"), again.Groups[0].Slides[0].Elements[0].Json["media"]!["path"]!.GetValue<string>());
    }
}
