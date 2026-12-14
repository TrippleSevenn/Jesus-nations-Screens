using System.Globalization;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

public class StageTests
{
    static readonly Guid Band = Guid.Parse("33333333-3333-4333-8333-333333333333");
    static readonly Guid Pastor = Guid.Parse("44444444-4444-4444-8444-444444444444");
    static readonly Guid Words = Guid.Parse("DDDDDDDD-0000-4000-8000-000000000001");
    static readonly Guid BandLayout = Guid.Parse("DDDDDDDD-0000-4000-8000-000000000002");

    /// The test library with show.json replaced by one holding stage screens and layouts, as the Mac writes them.
    static Library Open(TempLibrary t)
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Stage", "show.json"), Path.Combine(t.Root, "show.json"), overwrite: true);
        return Library.Open(t.Root);
    }

    [Fact]
    public void TheLayoutIsChosenAsTheMacChoosesIt()
    {
        using var t = new TempLibrary();
        var lib = Open(t);
        var band = lib.Show.Screens.Single(s => s.Id == Band);
        var pastor = lib.Show.Screens.Single(s => s.Id == Pastor);
        Assert.Equal(Words, band.StageLayoutId);
        // The current look's pick wins over the screen's own.
        Assert.Equal(BandLayout, StageLayouts.For(lib.Show, band).Id);
        // No pick anywhere: the first layout.
        Assert.Equal(Words, StageLayouts.For(lib.Show, pastor).Id);

        // In a look that picks nothing, the screen's own layout.
        lib.Show.Json["lookID"] = "1F1E2D3C-4B5A-4978-8695-A4B3C2D1E0F9";
        Assert.Equal(Words, StageLayouts.For(lib.Show, band).Id);

        // A library with no layouts: the built-in one, the same each time.
        lib.Show.Json.Remove("stageLayouts");
        Assert.Equal("Band", StageLayouts.For(lib.Show, pastor).Name);
        Assert.Same(StageLayouts.For(lib.Show, pastor), StageLayouts.For(lib.Show, band));
        Assert.Equal(7, StageLayouts.BuiltIn.Items.Count);
    }

    [Fact]
    public void ItemsAreReadWithTheMacsDefaults()
    {
        using var t = new TempLibrary();
        var lib = Open(t);
        var items = StageLayouts.All(lib.Show).Single(l => l.Id == BandLayout).Items;
        Assert.Equal(new Rgba(0.1, 0.1, 0.2), StageLayouts.All(lib.Show).Single(l => l.Id == BandLayout).Background);

        var group = items[0];
        Assert.Equal(StageItemKind.GroupName, group.Kind);
        Assert.Equal(new Box(1260, 40, 620, 100), group.Box);
        Assert.Equal(54, group.Size);
        Assert.True(group.Uppercase);
        Assert.Equal(HAlign.Leading, group.ShownHAlign);
        Assert.Equal(VAlign.Top, group.ShownVAlign);
        Assert.Equal(8, group.Padding);
        Assert.Equal("Figtree", group.FontFamily);
        Assert.Equal(700, group.ShownWeight);

        var clock = items[2];
        Assert.Equal(StageItemKind.Clock, clock.Kind);
        Assert.Equal(HAlign.Trailing, clock.ShownHAlign);   // set on the Mac
        Assert.Equal(VAlign.Middle, clock.ShownVAlign);     // a clock sits in the middle by default
        Assert.Equal(12, clock.Padding);
        Assert.Equal(0.5, clock.Fill!.Value.A);
        Assert.Null(clock.BorderColor);

        // A kind this app doesn't know reads as a clock, as on the Mac.
        Assert.Equal(StageItemKind.Clock, items[4].Kind);
    }

    [Fact]
    public void TextItemsFollowTheLiveSlide()
    {
        using var t = new TempLibrary();
        var lib = Open(t);
        var live = new Live(lib);
        var items = StageLayouts.All(lib.Show).Single(l => l.Id == BandLayout).Items;
        var current = StageLayouts.All(lib.Show).Single(l => l.Id == Words).Items[0];
        var (group, nextGroup, clock, notes) = (items[0], items[1], items[2], items[3]);
        var at = new DateTime(2026, 3, 1, 19, 5, 9);

        // Nothing live: empty words, the clock still runs.
        Assert.Equal("", current.Text(live, at));
        Assert.Equal("NOW: ", group.Text(live, at));
        Assert.Equal("19:05", clock.Text(live, at));

        var hymn = lib.Presentation(Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001"))!;
        live.Fire(hymn, 0);
        var order = live.Order;
        Assert.Equal(order[0].Slide.PlainText, current.Text(live, at));
        Assert.Equal("NOW: " + order[0].Group.Name.ToUpper(CultureInfo.CurrentCulture) + "  ·  KEY A", group.Text(live, at));   // the slide has a chord chart: the key the band plays in follows

        // The last slide of a group: the next group is named; on the last slide of all, nothing.
        var last = order.Count - 1;
        var lastOfFirst = order.ToList().FindLastIndex(p => p.Group.Id == order[0].Group.Id);
        if (lastOfFirst < last)
        {
            live.Fire(hymn, lastOfFirst);
            Assert.Equal("Next: " + order[lastOfFirst + 1].Group.Name, nextGroup.Text(live, at));
        }
        live.Fire(hymn, last);
        Assert.Equal("", nextGroup.Text(live, at));
        Assert.Equal(order[last].Slide.Notes, notes.Text(live, at));

        // Cleared: the words go.
        live.ClearSlide();
        Assert.Equal("", current.Text(live, at));
        Assert.Equal("", notes.Text(live, at));
    }

    [Theory]
    [InlineData("h:mm:ss", "7:05:09")]
    [InlineData("HH:mm", "19:05")]
    [InlineData("h:mm a", "7:05 PM")]
    [InlineData("EEEE h:mm", "Sunday 7:05")]
    [InlineData("'Time' H", "Time 19")]
    [InlineData("H", "19")]
    public void ClockPatternsMatchTheMac(string pattern, string shown)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try { Assert.Equal(shown, StageItem.Clock(pattern, new DateTime(2026, 3, 1, 19, 5, 9))); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void TheVideoCountdownShowsTimeLeftInThePlayingVideo()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var live = new Live(lib) { Delay = _ => Task.FromCanceled(new CancellationToken(true)), VideoRemainingSource = () => 75.4 };
        var item = new StageItem((System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse("""
            {
              "box" : { "h" : 140, "w" : 600, "x" : 100, "y" : 100 },
              "id" : "DDDDDDDD-0000-4000-8000-0000000000AA",
              "kind" : "videoCountdown",
              "size" : 70
            }
            """)!);
        Assert.Equal(StageItemKind.VideoCountdown, item.Kind);
        Assert.Null(item.Text(live, DateTime.Now));                       // no video up: nothing
        live.PlayMedia(MediaRef.Make("/Media/countdown.mp4", MediaKind.Video));
        Assert.Equal("1:15", item.Text(live, DateTime.Now));
        live.PlayMedia(MediaRef.Make("/Media/sky.jpg", MediaKind.Image));
        Assert.Null(item.Text(live, DateTime.Now));                       // a picture has no time left
    }
}
