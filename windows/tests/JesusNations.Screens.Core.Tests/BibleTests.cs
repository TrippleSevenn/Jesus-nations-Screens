using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// The built-in King James Version (public domain), read as people type references.
public class BibleTests
{
    private static Bible B => Bible.Kjv;

    [Fact]
    public void TheWholeBibleIsBuiltIn()
    {
        Assert.Equal(66, B.Books.Count);
        Assert.Equal("Revelation", B.Books[^1].Name);
        Assert.Equal("Jesus wept.", B.Passages("John 11:35")[0].Verses.Single().Text);
    }

    [Theory]
    [InlineData("John 3:16", "John 3:16", 1)]
    [InlineData("jn 3:16-18", "John 3:16–18", 3)]
    [InlineData("1 Cor 13:4–7", "1 Corinthians 13:4–7", 4)]
    [InlineData("Psalm 23", "Psalm 23", 6)]
    [InlineData("ps 23", "Psalm 23", 6)]
    [InlineData("II Kings 2:11", "2 Kings 2:11", 1)]
    [InlineData("Jude 3", "Jude 1:3", 1)]
    [InlineData("Psalm 23:6-24:1", "Psalms 23:6–24:1", 2)]
    public void ReferencesAsPeopleTypeThem(string typed, string reference, int verses)
    {
        var p = B.Passages(typed).Single();
        Assert.Equal(reference, p.Reference);
        Assert.Equal(verses, p.Verses.Count);
    }

    [Fact]
    public void SeveralPassagesKeepTheirBookAndChapter()
    {
        var ps = B.Passages("Matthew 11:25; 28-30; Luke 10:38-42");
        Assert.Equal(new[] { "Matthew 11:25", "Matthew 11:28–30", "Luke 10:38–42" }, ps.Select(p => p.Reference));
    }

    [Fact]
    public void MistakesSaySo()
    {
        Assert.Equal("There's no book called Hezekiah.", Assert.Throws<ImportException>(() => B.Passages("Hezekiah 3:1")).Message);
        Assert.Equal("John has 21 chapters.", Assert.Throws<ImportException>(() => B.Passages("John 40")).Message);
        Assert.Equal("John 3 has 36 verses.", Assert.Throws<ImportException>(() => B.Passages("John 3:99")).Message);
    }

    [Fact]
    public void SlidesFitAScreenfulWithTheReference()
    {
        var p = B.Presentation(B.Passages("Psalm 23"));
        Assert.Equal("Psalm 23 (KJV)", p.Name);
        Assert.Equal(PresentationKind.Scripture, p.Kind);
        var slides = p.Groups.Single().Slides;
        Assert.True(slides.Count > 1);
        Assert.All(slides, s => Assert.EndsWith(s.Label + " KJV", s.PlainText));
        Assert.StartsWith("1 The LORD is my shepherd", slides[0].Notes);
        Assert.Equal("Psalm 23:1–3", slides[0].Label);

        // A verse longer than a slide is split at a clause, and verse numbers can be shown.
        var esther = B.Slides(B.Passages("Esther 8:9")[0], maxChars: 120, verseNumbers: true);
        Assert.True(esther.Count > 2);
        Assert.StartsWith("9 ", esther[0].Text);
        Assert.All(esther, s => Assert.True(s.Text.Length <= 120));
    }

    [Fact]
    public void MakingItAgainReplacesItAndAddsToTheServiceOnce()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var service = lib.Show.Playlists[0];
        var before = service.Items.Count;
        var a = Bible.Save(lib, B.Presentation(B.Passages("John 3:16")), service);
        var b = Bible.Save(lib, B.Presentation(B.Passages("John 3:16"), verseNumbers: true), service);
        Assert.Equal(a.Id, b.Id);
        Assert.Single(lib.Presentations, p => p.Name == "John 3:16 (KJV)");
        Assert.Equal(before + 1, lib.Show.Playlists[0].Items.Count);
        Assert.StartsWith("16 For God", lib.Presentation(a.Id)!.Groups[0].Slides[0].PlainText);
    }
}
