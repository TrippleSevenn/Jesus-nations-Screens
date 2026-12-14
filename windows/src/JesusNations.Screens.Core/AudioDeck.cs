namespace JesusNations.Screens.Core;

/// Where the music player's sound comes out: the Windows app plays files through its media player; tests listen.
public interface IAudioOutput
{
    /// Plays `file`, fading it in over `fade` seconds while whatever was playing fades out (a crossfade); `ended`
    /// runs when it reaches its end (never while it loops).
    void Start(string file, double fade, bool loop, Action ended);
    /// Fades the music out over `fade` seconds, then stops.
    void Stop(double fade);
    void Pause();
    void Resume();
    /// Seconds into the track, and its length (0 while unknown).
    double Position { get; }
    double Duration { get; }
}

/// The music player, kept apart from the screens: walk-in playlists (shuffled, looped, crossfaded as the Mac does),
/// a slide's own audio, and audio fired from the media bin or a macro. Plays the same way as the Mac's audio deck.
public sealed class AudioDeck
{
    private readonly Library lib;
    private readonly Queue<MediaRef> queue = new();
    private int generation;

    public AudioDeck(Library library) => lib = library;

    /// Where it plays; null plays nothing (tests that don't listen, a PC with no sound).
    public IAudioOutput? Output { get; set; }
    /// A file that won't play is noted here (the operator window shows it).
    public Action<string>? Log { get; set; }
    /// Changes whenever the track, playlist or pause changes.
    public event Action? Changed;
    /// The shuffle the deck uses; tests fix it.
    public Random Random { get; set; } = new();

    public MediaRef? Playing { get; private set; }
    public Guid? PlaylistId { get; private set; }
    public bool Paused { get; private set; }
    public double Position => Output?.Position ?? 0;
    public double Duration => Output?.Duration ?? 0;

    /// One track on its own, looping if it says so; a playlist that was playing stops.
    public void Play(MediaRef m, double fade = 0.5)
    {
        queue.Clear();
        PlaylistId = null;
        Start(m, fade, m.Loop);
    }

    /// A playlist from its first track (shuffled when it says so).
    public void PlayPlaylist(Guid id)
    {
        if (lib.Show.AudioPlaylist(id) is not { } pl || pl.Tracks.Count == 0) return;
        Fill(pl);
        PlaylistId = id;
        Start(queue.Dequeue(), pl.Crossfade, loop: false);
    }

    /// The playlist's next track; past the last it starts again when it loops, else fades out.
    public void Next()
    {
        if (lib.Show.AudioPlaylist(PlaylistId) is not { } pl) { Stop(); return; }
        if (queue.Count == 0)
        {
            if (!pl.Loop) { Stop(pl.Crossfade); return; }
            Fill(pl);
        }
        if (queue.Count == 0) { Stop(); return; }
        Start(queue.Dequeue(), pl.Crossfade, loop: false);
    }

    public void Pause()
    {
        if (Playing is null || Paused) return;
        Paused = true;
        Output?.Pause();
        Changed?.Invoke();
    }

    public void Resume()
    {
        if (Playing is null || !Paused) return;
        Paused = false;
        Output?.Resume();
        Changed?.Invoke();
    }

    /// Fades the music out; video sound is left alone.
    public void Stop(double fade = 1.5)
    {
        generation++;
        var was = Playing;
        Playing = null;
        PlaylistId = null;
        Paused = false;
        queue.Clear();
        if (was is not null) Output?.Stop(fade);
        Changed?.Invoke();
    }

    /// Whether `m` is the file already playing, so a run of slides sharing a track keeps it going.
    public bool IsPlaying(MediaRef m) => Playing is { } p && SamePath(p.Path, m.Path);

    private static bool SamePath(string a, string b) =>
        string.Equals(a.Replace('\\', '/'), b.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private void Fill(AudioPlaylist pl)
    {
        queue.Clear();
        var tracks = pl.Tracks.ToList();
        if (pl.Shuffle)
            for (var i = tracks.Count - 1; i > 0; i--)
            {
                var j = Random.Next(i + 1);
                (tracks[i], tracks[j]) = (tracks[j], tracks[i]);
            }
        foreach (var t in tracks) queue.Enqueue(t);
    }

    private void Start(MediaRef m, double fade, bool loop)
    {
        if (lib.Resolve(m.Path) is not { } file)
        {
            Log?.Invoke($"Couldn't play {m.Name}.");
            if (PlaylistId is not null && queue.Count > 0) Next();
            return;
        }
        var gen = ++generation;
        Playing = m;
        Paused = false;
        Output?.Start(file, fade, loop, () =>
        {
            // A track that finished on its own: the playlist moves on, a single track stops.
            if (gen != generation) return;
            if (PlaylistId is not null) Next(); else Stop(0);
        });
        Changed?.Invoke();
    }
}
