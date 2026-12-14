using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Chord charts on the stage, as the Mac shows them, and words wrapped for letter spacing.
public class ChordTests
{
    static readonly Guid Hymn = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001");

    [Fact]
    public void AMarkedLineSplitsIntoChordsAndWords()
    {
        var s = Chords.Segments("Walk [G]on the [D/F#]road[Em]");
        Assert.Equal(new[] { (null, "Walk "), ("G", "on the "), ("D/F#", "road"), ("Em", "") },
            s.Select(x => (x.Chord, x.Text)));
        Assert.Empty(Chords.Segments(""));
        Assert.Equal("an [open bracket", Assert.Single(Chords.Segments("an [open bracket")).Text);
    }

    [Fact]
    public void ChordsMoveToAnotherKeyAndBecomeNumbers()
    {
        Assert.Equal("A", Chords.Move("G", "G", "A"));
        Assert.Equal("E/G#", Chords.Move("D/F#", "G", "A"));
        Assert.Equal("Bbmaj7", Chords.Move("Amaj7", "E", "F"));     // flat keys spell with flats
        Assert.Equal("N.C.", Chords.Move("N.C.", "G", "A"));         // not a chord: as written
        Assert.Equal("6m7", Chords.Number("Gm7", "Bb"));
        Assert.Equal("5/7", Chords.Number("D/F#", "G"));
        Assert.Equal("[A]Line [E/G#]two", Chords.Line("[G]Line [D/F#]two", "G", "A", numbers: false));
        Assert.Equal("[1]Line [5/7]two", Chords.Line("[G]Line [D/F#]two", "G", "G", numbers: true));
        Assert.Equal("[G]as is", Chords.Line("[G]as is", null, null, numbers: false));
    }

    [Fact]
    public void AChartWithNoKeyIsWorkedOut()
    {
        Assert.Equal("G", Chords.GuessKey(new[] { "[C]Opens on [G]four, [D]home on [G]one", "[Em]and [C]round" }));
        Assert.Equal("Am", Chords.GuessKey(new[] { "[Am]Minor [Am]song [G]here [Am]again [F]and [Am]out" }));
        Assert.Null(Chords.GuessKey(new[] { "no chords here" }));
    }

    [Fact]
    public void AChordPrintsAsAChartDoes()
    {
        Assert.Equal(("Am", "7", ""), Chords.Display("Am7"));
        Assert.Equal(("B♭", "", "/D"), Chords.Display("Bb/D"));
        Assert.Equal(("F♯", "sus4", ""), Chords.Display("F#sus4"));
        Assert.Equal(("C", "maj7", ""), Chords.Display("Cmaj7"));
        Assert.Equal(("♭7", "", ""), Chords.Display("b7"));
        Assert.Equal(("G", "7♭9", ""), Chords.Display("G7b9"));
    }

    [Fact]
    public void TheStageShowsTheChartInThePlayKey()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var live = new Live(lib);
        var hymn = lib.Presentation(Hymn)!;
        Assert.Equal("G", Chords.ChartKey(hymn));
        Assert.Equal("A", Chords.PlayKey(hymn));
        live.Fire(hymn, 0);

        var current = new StageItem(JsonNode.Parse("""{"id":"11111111-1111-4111-8111-111111111111","kind":"currentText"}""")!.AsObject());
        Assert.Equal("[A]First line of [E/G#]verse\n[F#m7]Second line of [Dadd9]verse", current.ChordChart(live));
        var numbers = new StageItem(JsonNode.Parse("""{"id":"11111111-1111-4111-8111-111111111112","kind":"currentText","numbers":true}""")!.AsObject());
        Assert.StartsWith("[1]First line of [5/7]verse", numbers.ChordChart(live));
        var off = new StageItem(JsonNode.Parse("""{"id":"11111111-1111-4111-8111-111111111113","kind":"currentText","showChords":false}""")!.AsObject());
        Assert.Null(off.ChordChart(live));
        // The next slide has no chart: the words alone.
        var next = new StageItem(JsonNode.Parse("""{"id":"11111111-1111-4111-8111-111111111114","kind":"nextText"}""")!.AsObject());
        Assert.Null(next.ChordChart(live));
        // The section name carries the key the band plays in.
        var group = new StageItem(JsonNode.Parse("""{"id":"11111111-1111-4111-8111-111111111115","kind":"groupName"}""")!.AsObject());
        Assert.Equal("Verse 1  ·  Key A", group.Text(live, DateTime.Now));
    }

    [Fact]
    public void LetterSpacedWordsWrapAtSpaces()
    {
        // Every letter 10 wide: a box 100 wide holds ten.
        static double W(string s) => s.Length * 10;
        Assert.Equal(new[] { "one two", "three four" }, TextLayout.Wrap("one two three four", 100, W));
        Assert.Equal(new[] { "kept", "", "lines" }, TextLayout.Wrap("kept\n\nlines", 100, W));
        // One word wider than the box breaks inside it.
        Assert.Equal(new[] { "abcdefghij", "klm" }, TextLayout.Wrap("abcdefghijklm", 100, W));
    }
}
