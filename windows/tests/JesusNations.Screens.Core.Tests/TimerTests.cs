using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

public class TimerTests
{
    static readonly Guid Countdown = Guid.Parse("FFFFFFFF-0000-4000-8000-000000000001");
    static readonly Guid WalkIn = Guid.Parse("FFFFFFFF-0000-4000-8000-000000000002");
    static readonly Guid Doors = Guid.Parse("FFFFFFFF-0000-4000-8000-000000000003");
    static readonly Guid Sermon = Guid.Parse("FFFFFFFF-0000-4000-8000-000000000004");
    static readonly Guid Service = Guid.Parse("FFFFFFFF-0000-4000-8000-000000000005");
    static readonly Guid BandLayout = Guid.Parse("DDDDDDDD-0000-4000-8000-000000000002");
    // Sunday 1 March 2026, 10:00.
    static readonly DateTime T0 = new(2026, 3, 1, 10, 0, 0);

    static (Library lib, Live live) Open(TempLibrary t)
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Stage", "show.json"), Path.Combine(t.Root, "show.json"), overwrite: true);
        var lib = Library.Open(t.Root);
        return (lib, new Live(lib));
    }

    static TimerDef Def(Library lib, Guid id) => Timers.All(lib.Show).Single(x => x.Id == id);

    [Fact]
    public void TimersAreReadAsTheMacWritesThem()
    {
        using var t = new TempLibrary();
        var (lib, _) = Open(t);
        var all = Timers.All(lib.Show);
        Assert.Equal(5, all.Count);
        Assert.Equal(TimerKind.Countdown, all[0].Kind);
        Assert.Equal(300, all[0].Duration);
        Assert.False(all[1].AllowsOverrun);
        Assert.Equal(TimerKind.CountdownToTime, all[2].Kind);
        Assert.Equal(DateTimeOffset.Parse("2026-01-01T18:30:00Z").ToLocalTime().TimeOfDay, all[2].TargetTimeOfDay);
        Assert.Equal(TimerKind.Elapsed, all[3].Kind);
        Assert.Equal(TimerKind.ToNextService, all[4].Kind);
        Assert.Equal(new[] { new ServiceTime(1, 10, 30), new ServiceTime(4, 18, 0) }, Timers.ServiceTimes(lib.Show));
        Assert.Equal("Walk in", Timers.Find(lib.Show, "walk")!.Name);
        Assert.Null(Timers.Find(lib.Show, ""));   // several timers: say which
    }

    [Fact]
    public void ACountdownStartsStopsResetsAndRunsPastZero()
    {
        using var t = new TempLibrary();
        var (lib, live) = Open(t);
        var d = Def(lib, Countdown);
        Assert.Equal(300, live.TimerValue(d, T0));          // not started: its whole length
        live.StartTimer(Countdown, T0);
        Assert.Equal(290, live.TimerValue(d, T0.AddSeconds(10)));
        live.StopTimer(Countdown, T0.AddSeconds(20));
        Assert.Equal(280, live.TimerValue(d, T0.AddSeconds(100)));   // stopped: it holds
        live.StartTimer(Countdown, T0.AddSeconds(100));
        Assert.Equal(-20, live.TimerValue(d, T0.AddSeconds(400)));   // past zero
        live.AdjustTimer(d, 60);                                       // a minute more
        Assert.Equal(40, live.TimerValue(d, T0.AddSeconds(400)));
        live.ResetTimer(Countdown, T0.AddSeconds(400));
        Assert.True(live.TimerRunFor(Countdown)!.Running);             // reset keeps it running
        Assert.Equal(295, live.TimerValue(d, T0.AddSeconds(405)));

        // One that may not run past zero stops there.
        var walkIn = Def(lib, WalkIn);
        live.StartTimer(WalkIn, T0);
        Assert.Equal(0, live.TimerValue(walkIn, T0.AddSeconds(90)));
    }

    [Fact]
    public void ElapsedCountdownToTimeAndNextServiceTimersReadAsOnTheMac()
    {
        using var t = new TempLibrary();
        var (lib, live) = Open(t);
        var sermon = Def(lib, Sermon);
        live.StartTimer(Sermon, T0);
        Assert.Equal(125, live.TimerValue(sermon, T0.AddSeconds(125)));
        live.AdjustTimer(sermon, -60);
        Assert.Equal(65, live.TimerValue(sermon, T0.AddSeconds(125)));

        // To a time of day: the next time the clock reads it after twelve hours ago, running whether started or not.
        var doors = Def(lib, Doors);
        var at = T0.Date + doors.TargetTimeOfDay;
        Assert.Equal(60, live.TimerValue(doors, at.AddSeconds(-60)), 3);
        Assert.Equal(-3600, live.TimerValue(doors, at.AddHours(1)), 3);

        // To the next service: 10:30 on Sunday, still that one 15 minutes late, then Wednesday 18:00.
        var service = Def(lib, Service);
        Assert.Equal(1800, live.TimerValue(service, T0));
        Assert.Equal(-900, live.TimerValue(service, T0.AddMinutes(45)));
        Assert.Equal(new DateTime(2026, 3, 4, 18, 0, 0), ServiceTime.Next(T0.AddHours(1), Timers.ServiceTimes(lib.Show)));
        // Started, it keeps counting to the service it picked.
        live.StartTimer(Service, T0);
        Assert.Equal(-3600, live.TimerValue(service, T0.AddMinutes(90)));
        Assert.Null(ServiceTime.Next(T0, Array.Empty<ServiceTime>()));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(59.9, "0:59")]
    [InlineData(300, "5:00")]
    [InlineData(3725, "1:02:05")]
    [InlineData(-20.5, "-0:20")]
    public void TheReadoutMatchesTheMac(double seconds, string shown) => Assert.Equal(shown, Timers.Format(seconds));

    [Fact]
    public void StageItemsShowTheTimerAndTheMessage()
    {
        using var t = new TempLibrary();
        var (lib, live) = Open(t);
        var items = StageLayouts.All(lib.Show).Single(l => l.Id == BandLayout).Items;
        var timer = items[5];
        Assert.Equal(StageItemKind.Timer, timer.Kind);
        Assert.False(timer.ShowLabel);
        Assert.Equal(HAlign.Center, timer.ShownHAlign);
        live.StartTimer(Countdown, T0);
        Assert.Equal("4:00", timer.Text(live, T0.AddSeconds(60)));

        var message = new StageItem(new JsonObject { ["kind"] = "stageMessage", ["uppercase"] = true });
        Assert.Equal("", message.Text(live, T0));
        var changes = 0;
        live.Changed += () => changes++;
        live.SetStageMessage("  Wrap it up ");
        Assert.Equal("WRAP IT UP", message.Text(live, T0));
        live.SetStageMessage("");
        Assert.Null(live.StageMessage);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void TheConnectorRunsTimersAndTheStageMessage()
    {
        using var t = new TempLibrary();
        var (lib, live) = Open(t);
        var tools = new AssistantTools(lib, live, new FakeHost());
        JsonObject Run(string command)
        {
            var r = tools.Run("live", new JsonObject { ["command"] = command });
            Assert.False(r.IsError, r.Text);
            return (JsonObject)JsonNode.Parse(r.Text)!;
        }

        var now = Run("stage Two minutes");
        Assert.Equal("Two minutes", now["stage_message"]!.GetValue<string>());
        Assert.Null(Run("hide stage")["stage_message"]);

        now = Run("timer start countdown");
        var row = now["timers"]!.AsArray().Single()!;
        Assert.Equal("Countdown", row["name"]!.GetValue<string>());
        Assert.True(row["running"]!.GetValue<bool>());
        Run("timer add 2 Countdown");
        Assert.InRange(live.TimerValue(Countdown, DateTime.Now), 415, 420);
        Run("timer stop countdown");
        Assert.False(live.TimerRunFor(Countdown)!.Running);
        Run("timer restart sermon");
        Assert.True(live.TimerRunFor(Sermon)!.Running);

        Assert.Contains("Say which timer", tools.Run("live", new JsonObject { ["command"] = "timer start" }).Text);
        Assert.Contains("counts to a time of day", tools.Run("live", new JsonObject { ["command"] = "timer add 5 doors" }).Text);
        var show = (JsonObject)JsonNode.Parse(tools.Run("get_show", new JsonObject()).Text)!;
        Assert.Equal(5, show["timers"]!.AsArray().Count);
    }
}
