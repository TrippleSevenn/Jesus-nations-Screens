using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// What a brand new library starts with. Only the parts the Windows app uses are written; the Mac app fills in the
/// rest with its own defaults when it opens the library.
public static class Defaults
{
    public static JsonObject Show()
    {
        var theme = Theme.Make("Lyrics");
        var show = new ShowConfig(new JsonObject
        {
            ["themes"] = new JsonArray(theme.Json),
            ["playlists"] = new JsonArray(),
            ["screens"] = new JsonArray(
                ScreenConfig.Make("Main", ScreenRole.Audience).Json,
                ScreenConfig.Make("Stage", ScreenRole.Stage).Json),
            ["media"] = new JsonArray(),
            ["slideTransition"] = new JsonObject { ["kind"] = "dissolve", ["duration"] = 0.4 },
            ["mediaTransition"] = new JsonObject { ["kind"] = "dissolve", ["duration"] = 0.6 },
        });
        return show.Json;
    }

    /// Starter content: public-domain words only.
    public static IEnumerable<Presentation> Presentations()
    {
        yield return Lyrics.Parse("Amazing Grace", """
            [Verse 1]
            Amazing grace, how sweet the sound
            That saved a wretch like me

            I once was lost, but now am found
            Was blind, but now I see

            [Verse 2]
            'Twas grace that taught my heart to fear
            And grace my fears relieved

            How precious did that grace appear
            The hour I first believed
            """);
        var welcome = Presentation.Make("Welcome", PresentationKind.Announcement);
        var g = SlideGroup.Make("Welcome");
        g.Add(Slide.MakeText("Welcome"));
        g.Add(Slide.MakeText("We're glad you're here"));
        welcome.Add(g);
        yield return welcome;
    }
}
