using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Transitions as the Mac stores and draws them, which one wins, and slides that move on by themselves.
public class TransitionTests
{
    static readonly Guid Hymn = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001");
    static readonly Guid Notices = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000002");

    [Fact]
    public void ATransitionIsReadAsTheMacWritesIt()
    {
        var t = Transition.From(JsonNode.Parse("""{"direction" : "up", "duration" : 0.8, "kind" : "push"}"""))!;
        Assert.Equal(TransitionKind.Push, t.Kind);
        Assert.Equal(TransitionDirection.Up, t.Direction);
        Assert.Equal(0.8, t.Seconds, 3);
        Assert.Equal("Push up 0.8 s", t.Summary);
        // Missing fields take the Mac's defaults; a cut takes no time.
        var d = Transition.From(JsonNode.Parse("{}"))!;
        Assert.Equal((TransitionKind.Dissolve, 0.5, TransitionDirection.Left), (d.Kind, d.Duration, d.Direction));
        Assert.Equal(0, Transition.From(JsonNode.Parse("""{"kind" : "cut", "duration" : 2}"""))!.Seconds);
        Assert.Null(Transition.From(null));
    }

    [Fact]
    public void TheLookPartWayThroughMatchesTheMac()
    {
        var push = new Transition(TransitionKind.Push, 1, TransitionDirection.Left);
        // Half way in, eased: a push from the right is half a screen to the right.
        var l = Transition.LookAt(push, 0.5, null, null, false, false);
        Assert.Equal(0.5, l.OffsetX, 3);
        Assert.Equal(1, l.Opacity);
        // The old picture is pushed out to the left by the next one.
        var o = Transition.LookAt(push, 1, push, 0.5, false, false);
        Assert.Equal(-0.5, o.OffsetX, 3);

        var dip = new Transition(TransitionKind.Dip, 1);
        Assert.Equal(0, Transition.LookAt(dip, 0.5, null, null, false, false).Opacity, 3);   // black in the middle

        var zoom = Transition.LookAt(new Transition(TransitionKind.Zoom, 1), 0, null, null, false, false);
        Assert.Equal(1.12, zoom.Scale, 3);

        // A wipe to the left uncovers from the right edge.
        var w = Transition.LookAt(new Transition(TransitionKind.Wipe, 1, TransitionDirection.Left), 0.5, null, null, false, false);
        Assert.Equal(new Rect01(0.5, 0, 0.5, 1), w.Reveal);

        // Media stays whole under a dissolve until the new picture is in; words fade out.
        var dissolve = new Transition(TransitionKind.Dissolve, 1);
        Assert.Equal(1, Transition.LookAt(dissolve, 1, dissolve, 0.5, false, opaque: true).Opacity, 3);
        Assert.Equal(0.5, Transition.LookAt(dissolve, 1, dissolve, 0.5, false, opaque: false).Opacity, 3);
        // Cleared media fades even so.
        Assert.Equal(0.5, Transition.LookAt(dissolve, 1, dissolve, 0.5, nextIsEmpty: true, opaque: true).Opacity, 3);
        Assert.False(Transition.LookAt(dissolve, 1, dissolve, 1, false, true).Visible);
    }

    [Fact]
    public void TheSlideThenThePresentationThenTheShowPicksTheTransition()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var live = new Live(lib) { Delay = _ => Task.CompletedTask };
        Assert.Equal(new Transition(TransitionKind.Dissolve, 0.4), lib.Show.SlideTransition with { Duration = Math.Round(lib.Show.SlideTransition.Duration, 3) });

        var hold = new TaskCompletionSource();
        live.Delay = _ => hold.Task;
        var notices = lib.Presentation(Notices)!;
        live.Fire(notices, 0);
        Assert.Equal(TransitionKind.Push, live.SlideTransitionNow.Kind);          // the slide's own
        live.Fire(notices, 1);
        Assert.Equal(TransitionKind.Wipe, live.SlideTransitionNow.Kind);          // the presentation's
        Assert.Equal(TransitionDirection.Right, live.SlideTransitionNow.Direction);
        live.Fire(lib.Presentation(Hymn)!, 0);
        Assert.Equal(TransitionKind.Dissolve, live.SlideTransitionNow.Kind);      // the show's
        Assert.Equal(0.6, live.MediaTransitionNow.Seconds, 3);

        // Clearing media always fades, at least half a second.
        live.ClearMedia();
        Assert.Equal(new Transition(TransitionKind.Dissolve, 0.6), live.MediaTransitionNow with { Duration = Math.Round(live.MediaTransitionNow.Duration, 3) });
        hold.SetResult();
    }

    [Fact]
    public void ASlideWithATimeMovesOnByItselfAndAClearStopsIt()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var waits = new List<(double Seconds, TaskCompletionSource Done)>();
        var live = new Live(lib)
        {
            Delay = s => { var d = new TaskCompletionSource(); waits.Add((s, d)); return d.Task; },
        };
        var notices = lib.Presentation(Notices)!;
        live.Fire(notices, 0);
        Assert.Equal(8, Assert.Single(waits).Seconds);
        waits[0].Done.SetResult();
        Assert.Equal(1, live.Index);                 // moved on
        Assert.Single(waits);                        // the second slide has no time

        // Cleared before its time is up: it stays cleared.
        live.Fire(notices, 0);
        live.ClearSlide();
        waits[1].Done.SetResult();
        Assert.Null(live.Slide);

        // Another slide fired by hand first: the old timer does nothing.
        live.Fire(notices, 0);
        live.Fire(lib.Presentation(Hymn)!, 0);
        waits[2].Done.SetResult();
        Assert.Equal(Hymn, live.PresentationId);
        Assert.Equal(0, live.Index);
    }
}
