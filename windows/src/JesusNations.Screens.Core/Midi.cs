using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// One MIDI channel message, as a keyboard, pad or show controller sends it.
public sealed record MidiMessage(string Kind, int Channel, int Number, int Value)
{
    /// From the three bytes of a short message; null for anything but notes, controllers and program changes.
    public static MidiMessage? From(byte status, byte data1, byte data2)
    {
        var ch = (status & 0x0F) + 1;
        return (status & 0xF0) switch
        {
            0x90 => new MidiMessage("noteOn", ch, data1 & 0x7F, data2 & 0x7F),
            0x80 => new MidiMessage("noteOff", ch, data1 & 0x7F, data2 & 0x7F),
            0xB0 => new MidiMessage("controlChange", ch, data1 & 0x7F, data2 & 0x7F),
            0xC0 => new MidiMessage("programChange", ch, data1 & 0x7F, 0),
            _ => null,
        };
    }

    /// What a mapping matches it against. A note on with velocity zero is a note off, and note offs trigger nothing.
    public ControlTrigger? Trigger => Kind switch
    {
        "noteOn" when Value > 0 => ControlTrigger.MidiNote(Channel, Number),
        "controlChange" => ControlTrigger.MidiCc(Channel, Number, Value),
        "programChange" => ControlTrigger.MidiProgram(Channel, Number),
        _ => null,
    };

    public string Text => Kind switch
    {
        "noteOn" when Value == 0 => $"Note off  ch {Channel}  note {Number}",
        "noteOn" => $"Note on  ch {Channel}  note {Number}  vel {Value}",
        "noteOff" => $"Note off  ch {Channel}  note {Number}",
        "controlChange" => $"CC  ch {Channel}  cc {Number}  value {Value}",
        _ => $"Program  ch {Channel}  program {Number}",
    };
}

/// The MIDI note map's functions, with the note numbers of the layout ProPresenter publishes in its MIDI settings.
public static class MidiMapFunctions
{
    public static readonly IReadOnlyList<(string Name, int Note, string Title)> All = new[]
    {
        ("clearAll", 100, "All"), ("clearSlide", 101, "Slide"), ("clearMedia", 102, "Background (media)"),
        ("clearAnnouncements", 103, "Announcements"), ("clearProps", 104, "Overlays"), ("clearMessages", 105, "Messages"),
        ("clearAudio", 106, "Audio"), ("clearToLogo", 107, "To logo"),
        ("startTimer", 108, "Start timer"), ("stopTimer", 109, "Stop timer"), ("resetTimer", 110, "Reset timer"),
        ("selectPlaylist", 117, "Select playlist"), ("selectPlaylistItem", 118, "Select playlist item"), ("triggerSlide", 119, "Trigger slide"),
        ("triggerMedia", 121, "Trigger media"), ("selectAudioPlaylist", 122, "Select audio playlist"), ("triggerAudio", 123, "Trigger audio"),
        ("selectPropCollection", 124, "Select overlay collection"), ("toggleProp", 125, "Toggle overlay"),
        ("selectMacroCollection", 126, "Select macro collection"), ("triggerMacro", 127, "Trigger macro"),
    };
}

/// The note map's settings (show.json control.midiMap). Off in a new library.
public sealed class MidiMap
{
    public JsonObject Json { get; }
    public MidiMap(JsonObject json) => Json = json;

    public bool Enabled { get => Json.Bool("enabled", false); set => Json["enabled"] = value; }
    public int Channel { get => (int)Json.Num("channel", 2); set => Json["channel"] = value; }
    /// Where the default notes start: 100 is the published layout, 0 fills from note 0.
    public int Base => (int)Json.Num("base", 100);
    /// Only notes from this MIDI source; empty is any.
    public string Source { get => Json.Str("source", ""); set => Json["source"] = value; }

    /// A function's note: its own if set (-1 turns it off), else its default from the base.
    public int? Note(string function)
    {
        var def = MidiMapFunctions.All.FirstOrDefault(f => f.Name == function);
        if (def.Name is null) return null;
        var n = (Json["notes"] as JsonObject)?.Num(function) is { } own ? (int)own : def.Note - 100 + Base;
        return n is >= 0 and <= 127 ? n : null;
    }
}

/// Runs the note map: a note on the map's channel runs its function, with the velocity as the number for the indexed
/// ones. "Select" notes only choose what the next "trigger" note acts on: Select playlist 2, Select playlist item 4,
/// Trigger slide 1.
public sealed class MidiMapRunner
{
    private readonly Library lib;
    private readonly Live live;
    private Guid? playlistId;
    private int? itemIndex;
    private Guid? audioPlaylistId;
    private int propCollection = 1, macroCollection = 1;

    public MidiMapRunner(Library library, Live live) { lib = library; this.live = live; }

    /// Logged when a number picks nothing.
    public Action<string>? Log { get; set; }

    /// True when the note belonged to the map, so nothing else acts on it.
    public bool Handle(MidiMessage m, string source)
    {
        if (m.Kind != "noteOn" || m.Value <= 0) return false;
        var map = lib.Show.Control.MidiMap;
        if (!map.Enabled || m.Channel != map.Channel || (map.Source.Length > 0 && map.Source != source)) return false;
        var f = MidiMapFunctions.All.FirstOrDefault(x => map.Note(x.Name) == m.Number);
        if (f.Name is null) return false;
        Run(f.Name, m.Value);
        return true;
    }

    /// One function with its number (the note's velocity, counted from 1).
    public void Run(string function, int n)
    {
        var show = lib.Show;
        T? Pick<T>(IReadOnlyList<T> list) where T : class => n >= 1 && n <= list.Count ? list[n - 1] : null;
        void Act(string name, params JsonNode?[] values) => live.Perform(LiveAction.Make(name, values));
        void Miss(string what) => Log?.Invoke($"MIDI map: {MidiMapFunctions.All.First(f => f.Name == function).Title} {n}: there is no {what} {n}");

        switch (function)
        {
            case "clearAll": Act("clearAll"); break;
            case "clearSlide": Act("clear", "slide"); break;
            case "clearMedia": Act("clear", "media"); break;
            case "clearAnnouncements": Act("clear", "announcements"); break;
            case "clearProps": Act("clear", "props"); break;
            case "clearMessages": Act("clear", "messages"); break;
            case "clearAudio": Act("stopAudio"); break;
            case "clearToLogo": Act("clearToLogo"); break;
            case "startTimer" or "stopTimer" or "resetTimer":
                if (Pick(Timers.All(show)) is not { } t) { Miss("timer"); break; }
                Act(function, t.Id.ToString().ToUpperInvariant());
                break;
            case "selectPlaylist":
                // Numbered newest first, as the Mac numbers them.
                if (Pick(show.Playlists.Reverse().ToList()) is not { } pl) { Miss("playlist"); break; }
                playlistId = pl.Id;
                itemIndex = null;
                break;
            case "selectPlaylistItem":
                if (CurrentPlaylist is not { } cp || n < 1 || n > cp.Items.Count) { Miss("playlist item"); break; }
                itemIndex = n - 1;
                break;
            case "triggerSlide":
                if (CurrentPlaylist is { } sp && itemIndex is { } i && i < sp.Items.Count && sp.Items[i].PresentationId is not null)
                    live.Perform(new LiveAction("triggerPlaylistItem", new JsonObject
                    {
                        ["playlist"] = sp.Id.ToString().ToUpperInvariant(), ["item"] = i, ["slide"] = n - 1,
                    }));
                else if (live.Presentation is { } p)
                    live.Perform(new LiveAction("triggerSlide", new JsonObject
                    {
                        ["presentation"] = p.Id.ToString().ToUpperInvariant(), ["index"] = n - 1,
                    }));
                else Miss("playlist item chosen for slide");
                break;
            case "triggerMedia":
                if (Pick(show.MediaBin) is not { } media) { Miss("media bin item"); break; }
                Act("playMedia", media.Json.DeepClone());
                break;
            case "selectAudioPlaylist":
                if (Pick(show.AudioPlaylists) is not { } ap) { Miss("audio playlist"); break; }
                audioPlaylistId = ap.Id;
                break;
            case "triggerAudio":
                var list = show.AudioPlaylists.FirstOrDefault(a => a.Id == audioPlaylistId) ?? show.AudioPlaylists.FirstOrDefault();
                if (list is null || Pick(list.Tracks) is not { } track) { Miss("audio track"); break; }
                Act("playMedia", track.Json.DeepClone());
                break;
            case "selectPropCollection": propCollection = n; break;
            case "toggleProp":
                if (Member(n, "propCollections", propCollection, Prop.All(show).Select(p => p.Id).ToList()) is not { } prop) { Miss("overlay"); break; }
                Act("toggleProp", prop.ToString().ToUpperInvariant());
                break;
            case "selectMacroCollection": macroCollection = n; break;
            case "triggerMacro":
                if (Member(n, "macroCollections", macroCollection, Macro.All(show).Select(m => m.Id).ToList()) is not { } macro) { Miss("macro"); break; }
                Act("macro", macro.ToString().ToUpperInvariant());
                break;
        }
    }

    private Playlist? CurrentPlaylist => lib.Playlist(playlistId) ?? live.Playlist ?? lib.Show.Playlists.LastOrDefault();

    /// The nth member of the chosen collection; with no collections at all, the nth of everything, in order.
    private Guid? Member(int n, string key, int chosen, IReadOnlyList<Guid> all)
    {
        var collections = lib.Show.Json.Arr(key)?.OfType<JsonObject>().ToList() ?? new List<JsonObject>();
        IReadOnlyList<Guid> list = collections.Count == 0 ? all
            : chosen >= 1 && chosen <= collections.Count
                ? (collections[chosen - 1].Arr("items")?.Select(x => x is JsonValue v && v.TryGetValue<string>(out var t) && Guid.TryParse(t, out var g) ? g : (Guid?)null).OfType<Guid>().Where(all.Contains).ToList() ?? new List<Guid>())
                : new List<Guid>();
        return n >= 1 && n <= list.Count ? list[n - 1] : null;
    }
}
