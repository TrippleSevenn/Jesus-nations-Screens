using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

public class LiveTests
{
    static (Library, Live, Playlist) Open(TempLibrary t)
    {
        var lib = Library.Open(t.Root);
        // Slides with a time on them (the notices) wait for the test, not the clock: they never move on by themselves.
        var live = new Live(lib) { Delay = _ => Task.FromCanceled(new CancellationToken(true)) };
        return (lib, live, lib.Show.Playlists[0]);
    }

    [Fact]
    public void APlaylistItemUsesItsOwnArrangement()
    {
        using var t = new TempLibrary();
        var (_, live, pl) = Open(t);
        live.FireItem(pl, 1);
        Assert.Equal("Chorus words", live.Slide!.PlainText);
        Assert.Null(live.Next);   // the arrangement is the chorus alone
        Assert.Equal(MediaKind.Image, live.Media!.Kind);   // the slide fires its picture
    }

    [Fact]
    public void NextSkipsDisabledSlidesAndRunsIntoTheNextItem()
    {
        using var t = new TempLibrary();
        var (lib, live, pl) = Open(t);
        var hymn = lib.Presentation(Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001"))!;
        live.Fire(hymn, 0, pl.Id, 1);
        live.GoNext();   // item 1's arrangement is the chorus alone
        Assert.Equal(2, live.ItemIndex);   // the countdown video item
        Assert.Equal(MediaKind.Video, live.Media!.Kind);
        live.GoNext();
        Assert.Equal("Notice one", live.Slide!.PlainText);
        Assert.Equal(3, live.ItemIndex);
    }

    [Fact]
    public void AnAnnouncementLoopGoesRound()
    {
        using var t = new TempLibrary();
        var (_, live, pl) = Open(t);
        live.FireItem(pl, 3);
        live.GoNext();
        Assert.Equal("Notice two", live.Slide!.PlainText);
        live.GoNext();
        Assert.Equal("Notice one", live.Slide!.PlainText);
    }

    [Fact]
    public void PreviousGoesBackIntoTheLastItem()
    {
        using var t = new TempLibrary();
        var (_, live, pl) = Open(t);
        live.FireItem(pl, 3);
        live.GoPrevious();
        Assert.Equal(2, live.ItemIndex);
        live.GoPrevious();
        Assert.Equal("Chorus words", live.Slide!.PlainText);
    }

    [Fact]
    public void LibraryOrderSkipsDisabledSlides()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        var hymn = lib.Presentation(Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001"))!;
        live.Fire(hymn, 0);
        Assert.Equal("Chorus words", live.Next!.Slide.PlainText);
        live.GoNext();
        Assert.Equal("Chorus words", live.Slide!.PlainText);
    }

    [Fact]
    public void ClearsAndLogo()
    {
        using var t = new TempLibrary();
        var (_, live, pl) = Open(t);
        live.FireItem(pl, 1);
        live.ClearSlide();
        Assert.Null(live.Slide);
        Assert.NotNull(live.Media);
        live.ClearToLogo();
        Assert.Null(live.Media);
        Assert.Equal("logo.png", live.ShownMedia!.Name);
        live.ClearAll();
        Assert.Null(live.ShownMedia);
    }
}

public class LyricsTests
{
    [Fact]
    public void HeadingsStartGroupsAndBlankLinesStartSlides()
    {
        var p = Lyrics.Parse("Song", """
            First words before a heading

            [Chorus]
            Line one
            Line two

            Line three

            Bridge:
            Last
            """);
        Assert.Equal(new[] { "Verse 1", "Chorus", "Bridge" }, p.Groups.Select(g => g.Name));
        Assert.Equal(new[] { "Line one\nLine two", "Line three" }, p.Groups[1].Slides.Select(s => s.PlainText));
        Assert.Equal(SlideGroup.DefaultColor("Chorus"), p.Groups[1].Color);
        Assert.Equal(4, p.Ordered().Count);
    }

    [Fact]
    public void WindowsLineEndings()
    {
        var p = Lyrics.Parse("Song", "Verse 2\r\nA\r\n\r\nB\r\n");
        Assert.Equal("Verse 2", Assert.Single(p.Groups).Name);
        Assert.Equal(2, p.Groups[0].Slides.Count);
    }
}

public class LyricsEditTests
{
    [Fact]
    public void EditingWordsKeepsWhatTheSlidesCarry()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var hymn = lib.Presentation(Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001"))!;
        var text = Lyrics.ToText(hymn);
        Assert.StartsWith("[Verse 1]\nFirst line of verse\nSecond line of verse\n\nA disabled slide\n\n[Chorus]\nChorus words", text);

        Lyrics.Apply(hymn, text.Replace("Chorus words", "New chorus words"));
        var chorus = hymn.Groups[1].Slides[0];
        Assert.Equal("New chorus words", chorus.PlainText);
        Assert.Equal(Guid.Parse("88888888-0000-4000-8000-000000000003"), chorus.Id);
        Assert.Equal("Hold here", chorus.Notes);
        Assert.NotNull(chorus.Media);
        Assert.Equal(120, chorus.Elements[0].OwnStyle!.Size);
        Assert.False(hymn.Groups[0].Slides[1].Enabled);
        // The arrangement still plays verse, chorus, verse.
        Assert.Equal(5, hymn.Ordered().Count);
    }

    [Fact]
    public void RemovingAGroupTakesItOutOfArrangements()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var hymn = lib.Presentation(Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001"))!;
        Lyrics.Apply(hymn, "[Verse 1]\nOnly this\n\n[Bridge]\nA new bridge");
        Assert.Equal(new[] { "Verse 1", "Bridge" }, hymn.Groups.Select(g => g.Name));
        Assert.Equal(Guid.Parse("99999999-0000-4000-8000-000000000001"), hymn.Groups[0].Id);
        Assert.Single(hymn.Groups[0].Slides);
        Assert.Equal(new[] { "Verse 1", "Verse 1" }, hymn.Ordered().Select(s => s.Group.Name));
    }
}
