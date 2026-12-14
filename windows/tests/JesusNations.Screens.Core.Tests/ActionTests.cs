using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Slide actions, macros, timer cues, overlays, messages, looks and live words: show.json as the Mac writes it.
public class ActionTests
{
    static readonly Guid Countdown = Guid.Parse("FFFFFFFF-0000-4000-8000-000000000001");
    static readonly Guid ClockBug = Guid.Parse("CDCDCDCD-0000-4000-8000-000000000001");
    static readonly Guid Parent = Guid.Parse("BCBCBCBC-0000-4000-8000-000000000001");
    static readonly Guid Band = Guid.Parse("33333333-3333-4333-8333-333333333333");
    static readonly Guid Hymn = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001");
    static readonly DateTime T0 = new(2026, 3, 1, 10, 0, 0);

    /// The library, with waits that are only recorded (each one's seconds) and finish at once.
    static (Library lib, Live live, List<double> waits) Open(TempLibrary t)
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Stage", "show.json"), Path.Combine(t.Root, "show.json"), overwrite: true);
        var lib = Library.Open(t.Root);
        var waits = new List<double>();
        var live = new Live(lib) { Delay = s => { waits.Add(s); return Task.CompletedTask; } };
        return (lib, live, waits);
    }

    [Fact]
    public void ActionsAreReadAsTheMacWritesThem()
    {
        var a = LiveAction.List(JsonNode.Parse("""
            [{"next":{}},{"clear":{"_0":"media"}},{"triggerSlide":{"index":2,"presentation":"BBBBBBBB-0000-4000-8000-000000000001"}},
             {"wait":{"_0":1.5}},"not an action",{"two":{},"keys":{}}]
            """));
        Assert.Equal(new[] { "next", "clear", "triggerSlide", "wait" }, a.Select(x => x.Case));
        Assert.Equal("media", a[1].Str0);
        Assert.Equal(2, a[2].Values.Num("index", 0));
    }

    [Fact]
    public void AMacroRunsItsStepsWaitsAndSkipsWhatWindowsDoesNotDo()
    {
        using var t = new TempLibrary();
        var (lib, live, waits) = Open(t);
        live.Fire(lib.Presentation(Hymn)!, 0);
        var worship = Macro.Find(lib.Show, "worship")!;
        Assert.True(worship.Moment);
        live.RunMacro(worship);
        Assert.Null(live.Slide);                                   // clear slide
        Assert.True(live.TimerRunFor(Countdown)!.Running);         // start timer
        Assert.Equal(new[] { 5.0 }, waits);                        // wait 5 s
        Assert.Equal("Go", live.StageMessage);                     // then the stage message
        Assert.Equal(worship.Id, live.MomentId);

        // A canvas step is skipped; the rest still runs. (The overlay's auto clear is held off.)
        // (The test waits for every run to finish, so the hold is let go at the end.)
        var hold = new TaskCompletionSource();
        live.Delay = _ => hold.Task;
        live.RunMacro(Macro.Find(lib.Show, "Logo bug")!);
        Assert.True(live.PropIsUp(ClockBug));
        Assert.False(live.Perform(LiveAction.Make("spanCanvas")));
        hold.SetResult();
    }

    [Fact]
    public void ASlidesActionsRunWhenItGoesLive()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        var hymn = lib.Presentation(Hymn)!;
        var slide = hymn.Ordered()[0].Slide;
        slide.Json["actions"] = new JsonArray(Json.SwiftCase("startTimer", JsonValue.Create(Json.IdString(Countdown))),
            Json.SwiftCase("stageMessage", JsonValue.Create("Verse one")));
        live.Fire(hymn, 0);
        Assert.True(live.TimerRunFor(Countdown)!.Running);
        Assert.Equal("Verse one", live.StageMessage);
    }

    [Fact]
    public void GoToGroupFindsTheGroupsFirstSlide()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        var hymn = lib.Presentation(Hymn)!;
        live.Fire(hymn, 0);
        var order = live.Order;
        var chorus = order.First(s => s.Group.Name == "Chorus");
        live.Perform(new LiveAction("triggerGroup", new JsonObject { ["name"] = "chor" }));
        Assert.Equal(chorus.Index, live.Index);
        // The next Verse 1 after the chorus, not the first.
        live.Perform(new LiveAction("triggerGroup", new JsonObject { ["name"] = "Verse 1" }));
        Assert.Equal(order.Last(s => s.Group.Name == "Verse 1" && order[s.Index - 1].Group.Name != "Verse 1").Index, live.Index);
        live.Perform(new LiveAction("triggerSlide", new JsonObject { ["presentation"] = Json.IdString(Hymn), ["index"] = 1 }));
        Assert.Equal(1, live.Index);
    }

    [Fact]
    public void TimerCuesRunAsTheTimerPassesThem()
    {
        using var t = new TempLibrary();
        var (_, live, _) = Open(t);
        live.StartTimer(Countdown, T0);
        live.Tick(T0.AddSeconds(200));
        Assert.Null(live.StageMessage);
        live.Tick(T0.AddSeconds(269));          // 31 s left
        Assert.Null(live.StageMessage);
        live.Tick(T0.AddSeconds(271));          // 29 s left: past the cue at 30
        Assert.Equal("Half a minute", live.StageMessage);
        live.SetStageMessage(null);
        live.Tick(T0.AddSeconds(275));          // once only
        Assert.Null(live.StageMessage);
    }

    [Fact]
    public void OverlaysComeAndGo()
    {
        using var t = new TempLibrary();
        var (lib, live, waits) = Open(t);
        var gate = new TaskCompletionSource();
        live.Delay = s => { waits.Add(s); return gate.Task; };
        live.ToggleProp(ClockBug);
        Assert.True(live.PropIsUp(ClockBug));
        Assert.Equal(new[] { 10.0 }, waits);     // its auto clear
        gate.SetResult();                        // ten seconds on
        Assert.False(live.PropIsUp(ClockBug));

        live.Delay = _ => Task.CompletedTask;
        var lv = Prop.Find(lib.Show, "live")!;
        live.ToggleProp(lv.Id);
        Assert.Equal(new[] { "Live" }, live.PropsShown.Select(p => p.Name));
        live.ToggleProp(lv.Id);
        Assert.Empty(live.PropsShown);
        live.ToggleProp(lv.Id);
        live.ClearAll();
        Assert.Empty(live.PropsShown);
    }

    [Fact]
    public void MessagesFillTheirFields()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        var parent = MessageDef.All(lib.Show).Single(m => m.Id == Parent);
        Assert.Equal(new[] { ("Name", ""), ("Room", "kids") }, parent.Fields);
        live.ShowMessage(Parent, new JsonObject { ["Name"] = "Sam" });
        Assert.Equal("Sam, please come to the kids room", live.Message!.Text);
        live.ShowMessage(Parent, new JsonObject { ["Name"] = "Ana", ["Room"] = "baby" });
        Assert.Equal("Ana, please come to the baby room", live.Message!.Text);
        // Live words aren't fields.
        Assert.Equal(new[] { ("Number", "") }, MessageDef.Find(lib.Show, "parent pickup")!.Fields);
        live.ClearToLogo();
        Assert.Null(live.Message);
    }

    [Fact]
    public void LooksPickLayersAndTheyAreSaved()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        Assert.Equal("Service", Looks.Current(lib.Show)!.Name);
        Assert.True(Looks.For(lib.Show, Band).Shows(Layer.Media));
        var rehearsal = Looks.Find(lib.Show, "rehearsal")!;
        live.Perform(LiveAction.Make("setStageLayout"));   // no layout named: nothing happens
        live.SetLook(rehearsal.Id);
        var band = Looks.For(lib.Show, Band);
        Assert.Equal(new[] { Layer.Slide }, band.Layers);
        Assert.Equal(Guid.Parse("12121212-0000-4000-8000-000000000001"), band.ThemeId);
        // A screen the look doesn't mention shows everything.
        Assert.Equal(5, Looks.For(lib.Show, Guid.NewGuid()).Layers.Count);
        lib.Save();
        Assert.Equal("Rehearsal", Looks.Current(Library.Open(t.Root).Show)!.Name);
    }

    [Fact]
    public void AnActionCanPutUpAStageLayoutUntilTheLookChanges()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        var band = lib.Show.Screens.Single(s => s.Id == Band);
        var words = Guid.Parse("DDDDDDDD-0000-4000-8000-000000000001");
        live.Perform(new LiveAction("setStageLayout", new JsonObject { ["layout"] = Json.IdString(words) }));
        Assert.Equal(words, StageLayouts.For(lib.Show, band, live).Id);
        live.SetLook(Looks.All(lib.Show)[0].Id);
        Assert.NotEqual(words, StageLayouts.For(lib.Show, band, live).Id);
    }

    [Fact]
    public void LiveWordsFillIn()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        try
        {
            var at = new DateTime(2026, 3, 1, 19, 5, 9);
            Assert.Equal("7:05 Sunday, March 1 Sunday 7:05:09", TextTokens.Fill("{time} {date} {day} {time:seconds}", at, lib.Show, live));
            Assert.Equal("Starts in 5:00 --:-- {Name}", TextTokens.Fill("Starts in {timer:countdown} {timer:Nope} {Name}", at, lib.Show, live));
            Assert.True(TextTokens.Ticks("It is {TIME}"));
            Assert.False(TextTokens.Ticks("{Name}"));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void TheConnectorRunsMacrosOverlaysMessagesAndLooks()
    {
        using var t = new TempLibrary();
        var (lib, live, _) = Open(t);
        var tools = new AssistantTools(lib, live, new FakeHost());
        JsonObject Run(string command)
        {
            var r = tools.Run("live", new JsonObject { ["command"] = command });
            Assert.False(r.IsError, r.Text);
            return (JsonObject)JsonNode.Parse(r.Text)!;
        }
        Assert.Equal("Go", Run("macro worship")["stage_message"]!.GetValue<string>());
        Assert.Equal("Live", Run("overlay live")["overlays"]![0]!.GetValue<string>());
        Assert.Null(Run("clear overlays")["overlays"]);
        Assert.Equal("Sam, please come to the kids room", Run("message parent Sam")["message"]!.GetValue<string>());
        Assert.Equal("Jo, please come to the toddler room", Run("message Parent Name=Jo; Room=toddler")["message"]!.GetValue<string>());
        Assert.Contains("Pickup for 42 at ", Run("message parent pickup 42")["message"]!.GetValue<string>());
        Assert.Null(Run("hide message")["message"]);
        Assert.Equal("Rehearsal", Run("look rehearsal")["look"]!.GetValue<string>());
        Assert.Contains("No macro called nope", tools.Run("live", new JsonObject { ["command"] = "macro nope" }).Text);
        var show = (JsonObject)JsonNode.Parse(tools.Run("get_show", new JsonObject()).Text)!;
        Assert.Equal(2, show["macros"]!.AsArray().Count);
        Assert.Equal("Room", show["messages"]![0]!["fields"]![1]!.GetValue<string>());
    }
}
