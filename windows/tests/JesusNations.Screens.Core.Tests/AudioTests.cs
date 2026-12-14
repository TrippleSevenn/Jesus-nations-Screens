using System.Text.Json.Nodes;
using JesusNations.Screens.Core;
using Xunit;

namespace JesusNations.Screens.Core.Tests;

/// The music player: playlists as the Mac plays them, slides' audio, and the music steps in macros.
public class AudioTests
{
    static readonly Guid Hymn = Guid.Parse("BBBBBBBB-0000-4000-8000-000000000001");
    static readonly Guid WalkIn = Guid.Parse("AAAAAAAA-0000-4000-8000-000000000001");

    /// Writes down what would have played, and lets a test end a track.
    sealed class Ears : IAudioOutput
    {
        public readonly List<string> Log = new();
        public Action? Ended;
        public void Start(string file, double fade, bool loop, Action ended) { Log.Add($"start {Path.GetFileName(file)} fade {fade} loop {loop}"); Ended = ended; }
        public void Stop(double fade) => Log.Add($"stop {fade}");
        public void Pause() => Log.Add("pause");
        public void Resume() => Log.Add("resume");
        public double Position => 0;
        public double Duration => 0;
    }

    static (Library, Live, Ears, List<string>) Open(TempLibrary t)
    {
        var lib = Library.Open(t.Root);
        var live = new Live(lib) { Delay = _ => Task.FromCanceled(new CancellationToken(true)) };
        var ears = new Ears();
        var notes = new List<string>();
        live.Audio.Output = ears;
        live.Audio.Log = notes.Add;
        return (lib, live, ears, notes);
    }

    [Fact]
    public void APlaylistIsReadAsTheMacWritesIt()
    {
        using var t = new TempLibrary();
        var lib = Library.Open(t.Root);
        var pl = Assert.Single(lib.Show.AudioPlaylists);
        Assert.Equal("Walk-in", pl.Name);
        Assert.Equal(3, pl.Tracks.Count);
        Assert.Equal(4, pl.Crossfade);
        Assert.True(pl.Loop);
        Assert.False(pl.Shuffle);
        Assert.All(pl.Tracks, tr => Assert.Equal(MediaKind.Audio, tr.Kind));
    }

    [Fact]
    public void APlaylistCrossfadesSkipsWhatIsMissingAndGoesRound()
    {
        using var t = new TempLibrary();
        var (_, live, ears, notes) = Open(t);
        live.Perform(LiveAction.Make("playAudioPlaylist", Json.IdString(WalkIn)));
        Assert.Equal("walk-in-1.mp3", live.Audio.Playing!.Name);
        Assert.Equal(WalkIn, live.Audio.PlaylistId);
        ears.Ended!();                                                      // the first track ends
        Assert.Equal("walk-in-2.mp3", live.Audio.Playing!.Name);           // the missing one is skipped, and said
        Assert.Contains("Couldn't play not-on-this-pc.mp3.", notes);
        live.Perform(LiveAction.Make("nextTrack"));                         // past the last: it loops
        Assert.Equal("walk-in-1.mp3", live.Audio.Playing!.Name);
        Assert.Equal(new[] { "start walk-in-1.mp3 fade 4 loop False", "start walk-in-2.mp3 fade 4 loop False", "start walk-in-1.mp3 fade 4 loop False" }, ears.Log);

        live.Perform(LiveAction.Make("pauseMedia"));
        Assert.True(live.Audio.Paused);
        live.Perform(LiveAction.Make("resumeMedia"));
        Assert.False(live.Audio.Paused);
        live.Perform(LiveAction.Make("stopAudio"));
        Assert.Null(live.Audio.Playing);
        Assert.Null(live.Audio.PlaylistId);
        Assert.Equal("stop 1.5", ears.Log[^1]);
    }

    [Fact]
    public void ASlidesAudioPlaysAndKeepsGoingAcrossSlidesThatShareIt()
    {
        using var t = new TempLibrary();
        var (lib, live, ears, _) = Open(t);
        var hymn = lib.Presentation(Hymn)!;
        var order = hymn.Ordered(hymn.ArrangementId);
        var sound = """
            {
              "id" : "AAAA0000-0000-4000-8000-000000000009",
              "kind" : "audio",
              "loop" : true,
              "muted" : false,
              "path" : "\/Users\/someone\/Documents\/Jesus Nations Screens\/Media\/walk-in-2.mp3"
            }
            """;
        order[0].Slide.Json["audio"] = JsonNode.Parse(sound);
        order[^1].Slide.Json["audio"] = JsonNode.Parse(sound);
        live.Fire(hymn, 0);
        Assert.Equal("walk-in-2.mp3", live.Audio.Playing!.Name);
        live.Fire(hymn, order.Count - 1);
        Assert.Single(ears.Log);                                            // the same track: it carries on
        Assert.Equal("start walk-in-2.mp3 fade 0.5 loop True", ears.Log[0]);
        live.ClearAll();                                                    // clear all fades the music too
        Assert.Null(live.Audio.Playing);
    }

    [Fact]
    public void AnAudioFileFromTheBinGoesToTheMusicNotTheScreens()
    {
        using var t = new TempLibrary();
        var (lib, live, _, _) = Open(t);
        var track = lib.Show.AudioPlaylists[0].Tracks[0];
        live.PlayMedia(track);
        Assert.Null(live.Media);
        Assert.Equal(track.Path, live.Audio.Playing!.Path);
        Assert.Null(live.Audio.PlaylistId);
    }
}
