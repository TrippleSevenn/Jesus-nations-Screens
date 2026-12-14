using System.Windows.Media;
using System.Windows.Threading;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// The music player's sound, through Windows' media player: two players, so one track fades out while the next fades
/// in (a crossfade), with volume ramps run on the window's clock.
public sealed class AudioOutput : IAudioOutput
{
    private sealed class Deck
    {
        public readonly MediaPlayer Player = new();
        public double From, To, Start, Length;
        public bool StopAtEnd;
        public bool Loop;
        public Action? Ended;
    }

    private readonly Deck[] decks = { new(), new() };
    private int active;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();

    public AudioOutput()
    {
        foreach (var d in decks)
        {
            var deck = d;
            d.Player.MediaEnded += (_, _) =>
            {
                if (deck.Loop) { deck.Player.Position = TimeSpan.Zero; deck.Player.Play(); return; }
                deck.Ended?.Invoke();
            };
            d.Player.MediaFailed += (_, _) => deck.Ended?.Invoke();
        }
        timer.Tick += (_, _) => Ramp();
    }

    private double Now => clock.Elapsed.TotalSeconds;

    private void RampTo(Deck d, double to, double seconds, bool stop)
    {
        d.From = d.Player.Volume;
        d.To = to;
        d.Start = Now;
        d.Length = Math.Max(0.01, seconds);
        d.StopAtEnd = stop;
        timer.Start();
    }

    private void Ramp()
    {
        var moving = false;
        foreach (var d in decks)
        {
            if (d.Length <= 0) continue;
            var p = Math.Clamp((Now - d.Start) / d.Length, 0, 1);
            d.Player.Volume = d.From + (d.To - d.From) * p;
            if (p >= 1)
            {
                d.Length = 0;
                if (d.StopAtEnd) { d.Player.Stop(); d.Player.Close(); }
            }
            else moving = true;
        }
        if (!moving) timer.Stop();
    }

    public void Start(string file, double fade, bool loop, Action ended)
    {
        var old = decks[active];
        old.Ended = null;
        if (old.Player.Source is not null) RampTo(old, 0, fade, stop: true);
        active = 1 - active;
        var d = decks[active];
        d.Ended = ended;
        d.Loop = loop;
        d.Player.Open(new Uri(file));
        d.Player.Volume = 0;
        d.Player.Play();
        RampTo(d, 1, fade, stop: false);
    }

    public void Stop(double fade)
    {
        foreach (var d in decks)
        {
            d.Ended = null;
            if (d.Player.Source is not null) RampTo(d, 0, fade, stop: true);
        }
    }

    public void Pause() => decks[active].Player.Pause();
    public void Resume() => decks[active].Player.Play();

    public double Position => decks[active].Player.Source is null ? 0 : decks[active].Player.Position.TotalSeconds;
    public double Duration => decks[active].Player.NaturalDuration.HasTimeSpan ? decks[active].Player.NaturalDuration.TimeSpan.TotalSeconds : 0;
}
