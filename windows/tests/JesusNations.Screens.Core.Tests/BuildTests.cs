using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Text builds: read as the Mac stores them, timed and posed as the Mac plays them, and stepped by Next.
public class BuildTests
{
    static readonly Guid Hymn = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001");
    static readonly Guid Notices = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000002");

    // A line each Next, as the Mac writes an element's own build.
    const string LineEachNext = """
        {
          "own" : {
            "_0" : {
              "buildOut" : false,
              "delay" : 0,
              "duration" : 0.59999999999999998,
              "effect" : "rise",
              "motion" : "none",
              "motionSpeed" : 1,
              "motionStrength" : 1,
              "order" : "forward",
              "stagger" : 0,
              "start" : "onClick",
              "unit" : "line"
            }
          }
        }
        """;

    [Fact]
    public void TheThemesBuildIsReadAndAPresentationCanTurnItOff()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var hymn = lib.Presentation(Hymn)!;
        var a = lib.ThemeFor(hymn).Text.Animation!;
        Assert.Equal(BuildUnit.Word, a.Unit);
        Assert.Equal(BuildEffect.Rise, a.Effect);
        Assert.Equal(BuildOrder.Center, a.Order);
        Assert.Equal(0.1, a.Stagger, 6);
        Assert.Equal(BuildStart.WithSlide, a.Start);
        // The notices say {"off":{}}: their words show at once, whatever the theme does.
        Assert.Null(lib.ThemeFor(lib.Presentation(Notices)!).Text.Animation);
        // The theme itself is unchanged.
        Assert.NotNull(lib.DefaultTheme.Text.Animation);
    }

    [Fact]
    public void AnElementsOwnBuildWinsAndMissingFieldsTakeTheMacsDefaults()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var theme = lib.DefaultTheme;
        var e = SlideElement.MakeText("Words");
        Assert.NotNull(e.StyleWith(theme).Animation);                       // no build of its own: the theme's
        e.Json["build"] = JsonNode.Parse("""{"off":{}}""");
        Assert.Null(e.StyleWith(theme).Animation);
        e.Json["build"] = JsonNode.Parse("""{"own":{"_0":{"effect":"pop"}}}""");
        var own = e.StyleWith(theme).Animation!;
        Assert.Equal(BuildEffect.Pop, own.Effect);
        Assert.Equal(BuildUnit.Word, own.Unit);
        Assert.Equal(0.6, own.Duration);
        Assert.Equal(0.06, own.Stagger);
        e.Json["build"] = JsonNode.Parse("""{"theme":{}}""");
        e.Json["style"] = new JsonObject { ["size"] = 40 };                  // its own look, the theme's build
        Assert.Equal(BuildOrder.Center, e.StyleWith(theme).Animation!.Order);
        Assert.Equal(40, e.StyleWith(theme).Size);
    }

    [Fact]
    public void UnitsArriveInTheMacsOrderAndTime()
    {
        var a = new TextAnimation { Order = BuildOrder.Center };
        Assert.Equal(new[] { 2, 1, 0, 1, 2 }, Enumerable.Range(0, 5).Select(i => a.Rank(i, 5)));
        Assert.Equal(new[] { 3, 2, 1, 1, 2, 3 }, Enumerable.Range(0, 6).Select(i => a.Rank(i, 6)));
        Assert.Equal(new[] { 4, 3, 2, 1, 0 }, Enumerable.Range(0, 5).Select(i => new TextAnimation { Order = BuildOrder.Reverse }.Rank(i, 5)));

        // Random is a fixed shuffle: every rank once, the same each time.
        var shuffled = TextAnimation.Shuffled(7);
        Assert.Equal(Enumerable.Range(0, 7), shuffled.OrderBy(x => x));
        Assert.Equal(shuffled, TextAnimation.Shuffled(7));

        var w = new TextAnimation { Duration = 0.5, Stagger = 0.1, Delay = 0.2 };
        Assert.Equal(0, w.Progress(0, 0.2));
        Assert.Equal(0.5, w.Progress(0, 0.45), 6);
        Assert.Equal(0.5, w.Progress(2, 0.65), 6);
        Assert.Equal(1, w.Progress(0, 5));
        Assert.Equal(0.2 + 0.4 + 0.5, w.BuildLength(5), 6);
        var typed = w with { Effect = BuildEffect.Typewriter };
        Assert.Equal(0, typed.Progress(1, 0.29));
        Assert.Equal(1, typed.Progress(1, 0.31));
        Assert.Equal(0.6, typed.BuildLength(5), 6);
        // Each Next starts the next unit.
        Assert.Equal(0, w.Progress(1, 3, new[] { 1.0 }));
        Assert.Equal(0.5, w.Progress(1, 3.25, new[] { 1.0, 3.0 }), 6);
        Assert.Equal(new[] { 14, 3, 2, 1 }, new[] { BuildUnit.Character, BuildUnit.Word, BuildUnit.Line, BuildUnit.All }
            .Select(u => new TextAnimation { Unit = u }.Steps("One two\n\nthree")));
    }

    [Fact]
    public void PosesMatchTheMac()
    {
        var rise = new TextAnimation { Effect = BuildEffect.Rise };
        Assert.Equal(new BuildPose(0, 0.55, 1, 0, 0, 1), rise.Pose(0, 0, 0));
        Assert.Equal(BuildPose.Rest, rise.Pose(1, 0, 0));
        var half = rise.Pose(0.5, 0, 0);
        Assert.Equal(0.875, half.Opacity, 6);                              // ease out: 1 - (1 - p)^3
        Assert.Equal(0.125 * 0.55, half.Dy, 6);
        Assert.Equal(0.35, new TextAnimation { Effect = BuildEffect.Zoom }.Pose(0, 0, 0).Scale, 6);
        Assert.Equal(1, new TextAnimation { Effect = BuildEffect.Pop }.Pose(1, 0, 0).Scale, 6);
        Assert.True(new TextAnimation { Effect = BuildEffect.Pop }.Pose(0.6, 0, 0).Scale > 1);   // overshoots, then settles
        Assert.Equal(0, new TextAnimation { Effect = BuildEffect.MaskReveal }.Pose(0, 0, 0).Reveal);
        Assert.Equal(0.25, new TextAnimation { Effect = BuildEffect.Blur }.Pose(0, 0, 0).Blur, 6);
        Assert.Equal(-1.2, new TextAnimation { Effect = BuildEffect.SlideRight }.Pose(0, 0, 0).Dx, 6);
        // Grow pushes for twenty seconds at speed 1, then holds.
        var grow = new TextAnimation { Effect = BuildEffect.Fade, Motion = BuildMotion.Drift };
        Assert.Equal(1.03, grow.Pose(1, 0, 10).Scale, 6);
        Assert.Equal(1.06, grow.Pose(1, 0, 60).Scale, 6);
        Assert.Equal(1 + Math.Sin(1 * 2 * Math.PI * 0.25) * 0.06, 1 + new TextAnimation { Motion = BuildMotion.Float }.Pose(1, 0, 1).Dy, 6);
    }

    [Fact]
    public void LettersAreNumberedByWordLineOrTypedLine()
    {
        var lines = new List<(string, int)> { ("One two", 0), ("three", 0), ("", 1), ("four", 2) };
        var (words, n) = BuildUnits.Assign(lines, new TextAnimation { Unit = BuildUnit.Word });
        Assert.Equal(4, n);
        Assert.Equal(new[] { 0, 0, 0, 0, 1, 1, 1 }, words[0].Select(l => l.Unit));
        Assert.Equal(2, words[1][0].Unit);
        Assert.Equal(3, words[3][0].Unit);
        // Lines as drawn: four, the empty one included.
        Assert.Equal(4, BuildUnits.Assign(lines, new TextAnimation { Unit = BuildUnit.Line }).Count);
        // Each Next brings a typed line, however it wraps: two steps here, as the Mac counts them.
        var (paras, m) = BuildUnits.Assign(lines, new TextAnimation { Unit = BuildUnit.Line, Start = BuildStart.OnClick });
        Assert.Equal(2, m);
        Assert.Equal(new[] { 0, 0, 1 }, new[] { paras[0][0].Unit, paras[1][0].Unit, paras[3][0].Unit });
        Assert.Equal(1, BuildUnits.Assign(lines, null).Count);
    }

    [Fact]
    public void NextStepsThroughALineEachNextBuildBeforeMovingOn()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var clock = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var live = new Live(lib) { Delay = _ => Task.FromCanceled(new CancellationToken(true)), Now = () => clock };
        var hymn = lib.Presentation(Hymn)!;
        var first = hymn.Ordered(hymn.ArrangementId)[0].Slide;
        first.Elements[0].Json["build"] = JsonNode.Parse(LineEachNext);
        Assert.Equal(2, Live.ClickSteps(first, lib.ThemeFor(hymn)));    // two typed lines

        live.Fire(hymn, 0);
        var build = live.Build!;
        Assert.Equal(clock, build.Start);
        var a = first.Elements[0].StyleWith(live.Theme!).Animation!;
        Assert.Equal(0, build.Progress(a, 0, clock.AddSeconds(5)));         // nothing until Next

        clock = clock.AddSeconds(1);
        live.GoNext();
        Assert.Equal(0, live.Index);
        Assert.Single(build.Clicks);
        Assert.Equal(0.5, build.Progress(a, 0, clock.AddSeconds(0.3)), 6);
        Assert.Equal(0, build.Progress(a, 1, clock.AddSeconds(0.3)));
        live.GoNext();
        Assert.Equal(0, live.Index);
        Assert.Equal(2, build.Clicks.Count);
        live.GoNext();                                                       // every line is up: on to the next slide
        Assert.NotEqual(0, live.Index);
        Assert.Equal(clock, build.End);                                      // the old slide's clock knows it left
        Assert.NotSame(build, live.Build);
        live.ClearSlide();
        Assert.Null(live.Build);
    }
}
