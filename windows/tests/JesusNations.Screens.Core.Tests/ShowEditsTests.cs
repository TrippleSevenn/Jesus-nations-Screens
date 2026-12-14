using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// Timers, macros, messages, overlays and looks made on the PC: written with every field the Mac needs to read them.
public class ShowEditsTests
{
    static readonly Guid Main = Guid.Parse("11111111-1111-4111-8111-111111111111");
    static readonly Guid Stage = Guid.Parse("22222222-2222-4222-8222-222222222222");
    static readonly Guid RoomAndStream = Guid.Parse("0F1E2D3C-4B5A-4978-8695-A4B3C2D1E0F9");

    static void HasKeys(JsonObject o, params string[] keys) => Assert.All(keys, k => Assert.True(o.ContainsKey(k), $"missing {k}"));

    [Fact]
    public void NewOnesCarryEveryFieldTheMacRequires()
    {
        // The Mac's synthesized decoders need each of these, and drop an item that lacks one.
        HasKeys(ShowEdits.NewTimer("T"), "id", "name", "kind", "duration", "target", "allowsOverrun", "cues");
        HasKeys(ShowEdits.NewMacro("M"), "id", "name", "color", "actions", "moment");
        HasKeys((JsonObject)ShowEdits.NewMacro("M")["color"]!, "r", "g", "b", "a");
        HasKeys(ShowEdits.NewMessage("N", "{Name}"), "id", "name", "template", "style", "box", "fill");
        HasKeys(ShowEdits.NewLook("L"), "id", "name", "screens");
        HasKeys(ShowEdits.NewProp("P", "Hi"), "id", "name", "elements");
        Assert.Matches(@"^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ$", ShowEdits.NewTimer("T").Str("target"));
    }

    [Fact]
    public void MadeChangedAndSavedTheyReadBackAsMade()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var show = lib.Show;
        Assert.Equal("Countdown", ShowEdits.FreeName(show, ShowEdits.Timers, "Countdown"));
        var timer = ShowEdits.Add(show, ShowEdits.Timers, ShowEdits.NewTimer("Countdown"));
        Assert.Equal("Countdown 2", ShowEdits.FreeName(show, ShowEdits.Timers, "Countdown"));
        timer["kind"] = "countdownToTime";
        timer["target"] = ShowEdits.Iso8601(DateTime.Today.AddHours(18).AddMinutes(15));
        var macro = ShowEdits.Add(show, ShowEdits.Macros, ShowEdits.NewMacro("Walk in"));
        var live = new Live(lib);
        foreach (var text in new[] { "clear", "wait 2.5", "look room", "music walk", "stage Five minutes" })
            foreach (var a in ShowEdits.ParseSteps(text, lib, live)!) macro.Arr("actions")!.Add(ShowEdits.Store(a));
        Assert.Null(ShowEdits.ParseSteps("fly away", lib, live));
        var second = ShowEdits.Add(show, ShowEdits.Macros, ShowEdits.NewMacro("Sermon"));
        Assert.True(ShowEdits.Move(show, ShowEdits.Macros, second.Id("id")!.Value, -1));
        Assert.False(ShowEdits.Move(show, ShowEdits.Macros, second.Id("id")!.Value, -1));
        ShowEdits.Add(show, ShowEdits.Props, ShowEdits.NewProp("Lower third", "Pastor Sam"));
        var doomed = ShowEdits.Add(show, ShowEdits.Messages, ShowEdits.NewMessage("Nursery", "Parents of {Number}"));
        Assert.True(ShowEdits.Remove(show, ShowEdits.Messages, doomed.Id("id")!.Value));
        lib.MarkShowChanged();
        lib.Save();

        var back = Library.Open(t.Root).Show;
        var def = Assert.Single(Timers.All(back));
        Assert.Equal(TimerKind.CountdownToTime, def.Kind);
        Assert.Equal(new TimeSpan(18, 15, 0), def.TargetTimeOfDay);
        Assert.Equal(new[] { "Sermon", "Walk in" }, Macro.All(back).Select(m => m.Name));
        var steps = Macro.All(back)[1].Actions;
        Assert.Equal(new[] { "clearAll", "wait", "setLook", "playAudioPlaylist", "stageMessage" }, steps.Select(a => a.Case));
        var lib2 = Library.Open(t.Root);
        Assert.Equal(new[] { "Clear all", "Wait 2.5 s", "Look: Room and stream", "Music: Walk-in", "Stage message: Five minutes" },
            steps.Select(a => ShowEdits.Title(a, lib2)));
        Assert.Equal("Pastor Sam", Assert.Single(Prop.All(back)).Elements.Single().Text);
        Assert.Empty(MessageDef.All(back));
        // Written as Swift writes it: a step is {"case": {values}}, Clear all with an empty object.
        Assert.Matches("\"clearAll\" : \\{\\n\\n *\\}", File.ReadAllText(Path.Combine(t.Root, "show.json")));
    }

    [Fact]
    public void ALooksLayersAreSetPerScreenAndTheRestKept()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var look = Looks.All(lib.Show).Single(l => l.Id == RoomAndStream);
        ShowEdits.SetLayers(look.Json, Stage, new[] { Layer.Slide });
        ShowEdits.SetLayers(look.Json, Main, new[] { Layer.Slide, Layer.Media, Layer.Props });
        var flat = look.Json["screens"]!.AsArray();
        Assert.Equal(4, flat.Count);                                               // [id, look, id, look]
        Assert.Equal(new[] { Layer.Media, Layer.Slide, Layer.Props }.ToHashSet(), look.For(Main).Layers.ToHashSet());
        Assert.False(look.For(Main).SongsWordsOnly);
        Assert.Equal(new[] { Layer.Slide }, look.For(Stage).Layers);
        Assert.Equal("media", flat[1]!["layers"]![0]!.GetValue<string>());

        var keyed = new JsonObject { ["screens"] = new JsonObject { [Main.ToString()] = new JsonObject { ["layers"] = new JsonArray("slide"), ["themeID"] = "X" } } };
        ShowEdits.SetLayers(keyed, Stage, new[] { Layer.Media });
        Assert.Equal(4, keyed["screens"]!.AsArray().Count);                       // turned into Swift's form, nothing lost
        Assert.Equal("X", new Look(keyed).For(Main).Json.Str("themeID"));
    }
}
