using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// What is on the screens now. Layers stack bottom to top: media, then the slide. Outputs and the operator window
/// draw from this and redraw on `Changed`; nothing here knows about Windows.
public sealed class Live
{
    private readonly Library lib;
    public Live(Library library)
    {
        lib = library;
        Audio = new AudioDeck(library);
        Audio.Changed += () => Changed?.Invoke();
    }

    /// Seconds left in the video on the media layer (the app reads its player); null when none plays.
    public Func<double?>? VideoRemainingSource { get; set; }
    public double? VideoRemaining => Media is { Kind: MediaKind.Video } ? VideoRemainingSource?.Invoke() : null;

    /// The music player: walk-in playlists, slides' audio and sound cues.
    public AudioDeck Audio { get; }

    public event Action? Changed;

    /// The presentation the slide came from, and where in its play order.
    public Guid? PresentationId { get; private set; }
    public int Index { get; private set; } = -1;
    /// The playlist and item it was fired from, so Next can run on into the next item.
    public Guid? PlaylistId { get; private set; }
    public int ItemIndex { get; private set; } = -1;
    /// The live item's own id, so its place is found again after the playlist is reordered or edited.
    public Guid? ItemId { get; private set; }

    /// The slide layer: null when cleared.
    public Slide? Slide { get; private set; }
    public Theme? Theme { get; private set; }
    /// The media layer: null when cleared.
    public MediaRef? Media { get; private set; }
    /// The library's logo shows when the media layer is clear and this is on.
    public bool Logo { get; private set; }
    /// Changes on every fire, so a slide fired again still redraws (and restarts its build).
    public int Revision { get; private set; }
    /// The live slide's builds: when it went live and each Next press since. Null when no slide is up.
    public BuildClock? Build { get; private set; }
    /// The clock builds read; tests set it.
    public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;

    public Presentation? Presentation => lib.Presentation(PresentationId);
    public Playlist? Playlist => lib.Playlist(PlaylistId);
    public IReadOnlyList<PlaySlide> Order => Presentation is { } p ? p.Ordered(ArrangementFor(p)) : Array.Empty<PlaySlide>();

    /// The media that shows on the media layer.
    public MediaRef? ShownMedia => Media ?? (Logo ? lib.Show.Logo : null);

    /// How the words and the media change on the screens right now, as the Mac picks them: the slide's own, else its
    /// presentation's, else the show's; changes that don't come from a slide use the show's (or the live
    /// presentation's, for the words); clearing media always fades. A screen's own transition wins over these.
    public Transition SlideTransitionNow { get; private set; } = new(TransitionKind.Dissolve, 0.4);
    public Transition MediaTransitionNow { get; private set; } = new(TransitionKind.Dissolve, 0.6);

    private void FromShow()
    {
        MediaTransitionNow = lib.Show.MediaTransition;
        SlideTransitionNow = Presentation?.SlideTransition ?? lib.Show.SlideTransition;
    }

    public PlaySlide? Next
    {
        get
        {
            var order = Order;
            for (var i = Index + 1; i < order.Count; i++) if (order[i].Slide.Enabled) return order[i];
            return null;
        }
    }

    private Guid? ArrangementFor(Presentation p)
    {
        if (Playlist is { } pl && ItemIndex >= 0 && ItemIndex < pl.Items.Count && pl.Items[ItemIndex].PresentationId == p.Id)
            return pl.Items[ItemIndex].ArrangementId ?? p.ArrangementId;
        return p.ArrangementId;
    }

    // MARK: Firing

    /// Puts slide `index` (play order) of a presentation up, fired from a playlist item or the library.
    public void Fire(Presentation p, int index, Guid? playlist = null, int item = -1)
    {
        PresentationId = p.Id;
        PlaylistId = playlist;
        ItemIndex = item;
        ItemId = ItemIdAt(playlist, item);
        var order = p.Ordered(ArrangementFor(p));
        if (index < 0 || index >= order.Count) return;
        Index = index;
        var s = order[index].Slide;
        MediaTransitionNow = s.MediaTransition ?? p.MediaTransition ?? lib.Show.MediaTransition;
        SlideTransitionNow = s.Transition ?? p.SlideTransition ?? lib.Show.SlideTransition;
        Slide = s;
        Theme = lib.ThemeFor(p);
        if (Build is { } old) old.End = Now();
        Build = new BuildClock(Now());
        if (s.Media is { Kind: not MediaKind.Audio } m) { Media = m; MediaPaused = false; }
        Revision++;
        Changed?.Invoke();
        // Sound plays beside the screens; a track already playing (a run of slides sharing one) keeps going.
        if (s.Media is { Kind: MediaKind.Audio } sa && !Audio.IsPlaying(sa)) Audio.Play(sa);
        if (s.Audio is { } a && !Audio.IsPlaying(a)) Audio.Play(a);
        ScheduleAdvance(s);
        if (s.Actions.Count > 0) Run(s.Actions);
    }

    /// How many Next presses a slide's On Each Next builds take: the most any of its text boxes needs.
    public static int ClickSteps(Slide s, Theme theme) => s.Elements
        .Where(e => e.Kind == ElementKind.Text)
        .Select(e => e.StyleWith(theme).Animation is { Start: BuildStart.OnClick } a ? a.Steps(e.Text) : 0)
        .DefaultIfEmpty(0).Max();

    /// The slide leaves: its words build out if they do.
    private void EndBuild()
    {
        if (Build is { } b) b.End = Now();
        Build = null;
    }

    private int advanceGeneration;

    /// A slide with a time on it moves on by itself: Next after that many seconds (at least half a second), unless
    /// another slide went up or the slide was cleared first. An announcement loop goes round this way.
    private async void ScheduleAdvance(Slide s)
    {
        var gen = ++advanceGeneration;
        if (s.AutoAdvance is not { } secs) return;
        try { await Delay(Math.Max(0.5, secs)); }
        catch (OperationCanceledException) { return; }
        if (gen == advanceGeneration && Slide is not null) GoNext();
    }

    private void StopAdvance() => advanceGeneration++;

    /// A playlist item: a presentation's first slide, or media on the media layer.
    public void FireItem(Playlist pl, int item)
    {
        var items = pl.Items;
        if (item < 0 || item >= items.Count) return;
        var it = items[item];
        switch (it.Kind)
        {
            case PlaylistItemKind.Presentation when lib.Presentation(it.PresentationId) is { } p:
                var first = FirstEnabled(p.Ordered(it.ArrangementId ?? p.ArrangementId), 0, +1);
                PlaylistId = pl.Id;
                ItemIndex = item;
                ItemId = it.Id;
                if (first >= 0) Fire(p, first, pl.Id, item);
                else { PresentationId = p.Id; Index = -1; Changed?.Invoke(); }
                break;
            case PlaylistItemKind.Media when it.Media is { } m:
                PlaylistId = pl.Id;
                ItemIndex = item;
                ItemId = it.Id;
                PresentationId = null;
                Index = -1;
                PlayMedia(m);
                break;
        }
    }

    public void PlayMedia(MediaRef m, Transition? transition = null)
    {
        if (m.Kind == MediaKind.Audio) { Audio.Play(m); return; }   // audio has its own deck; not on the screens
        MediaTransitionNow = transition ?? lib.Show.MediaTransition;
        Media = m;
        MediaPaused = false;
        Revision++;
        Changed?.Invoke();
    }

    /// The next slide; past the last, the next item in the playlist; an announcement loop goes round.
    public void GoNext()
    {
        // A slide with On Each Next builds takes a Next for each step before it moves on.
        if (Slide is { } live && Theme is { } th && Build is { } b && b.Clicks.Count < ClickSteps(live, th))
        {
            b.Clicks.Add(Now());
            Changed?.Invoke();
            return;
        }
        if (Presentation is { } p)
        {
            var order = Order;
            var i = FirstEnabled(order, Index + 1, +1);
            if (i >= 0) { Fire(p, i, PlaylistId, ItemIndex); return; }
            if (p.Loops && FirstEnabled(order, 0, +1) is var f && f >= 0) { Fire(p, f, PlaylistId, ItemIndex); return; }
        }
        if (Playlist is { } pl) StepItem(pl, +1);
    }

    /// The previous slide; before the first, the previous item's last slide.
    public void GoPrevious()
    {
        if (Presentation is { } p)
        {
            var i = FirstEnabled(Order, Index - 1, -1);
            if (i >= 0) { Fire(p, i, PlaylistId, ItemIndex); return; }
        }
        if (Playlist is { } pl) StepItem(pl, -1, fromEnd: true);
    }

    public void NextItem() { if (Playlist is { } pl) StepItem(pl, +1); }
    public void PreviousItem() { if (Playlist is { } pl) StepItem(pl, -1); }

    private void StepItem(Playlist pl, int step, bool fromEnd = false)
    {
        var items = pl.Items;
        for (var i = ItemIndex + step; i >= 0 && i < items.Count; i += step)
        {
            var it = items[i];
            if (it.Kind == PlaylistItemKind.Media) { FireItem(pl, i); return; }
            if (it.Kind != PlaylistItemKind.Presentation || lib.Presentation(it.PresentationId) is not { } p) continue;
            var order = p.Ordered(it.ArrangementId ?? p.ArrangementId);
            var at = fromEnd ? FirstEnabled(order, order.Count - 1, -1) : FirstEnabled(order, 0, +1);
            if (at >= 0) { Fire(p, at, pl.Id, i); return; }
        }
    }

    private Guid? ItemIdAt(Guid? playlist, int item) =>
        lib.Playlist(playlist) is { } pl && item >= 0 && item < pl.Items.Count ? pl.Items[item].Id : null;

    /// A playlist was edited (items added, moved or removed): the live item keeps its place by its id, so Next carries
    /// on from where it now stands. When it was taken out, the screens keep what they show and Next steps on from
    /// the item that took its place.
    public void PlaylistEdited()
    {
        if (Playlist is not { } pl) return;
        var items = pl.Items;
        if (ItemId is { } id)
        {
            var at = items.ToList().FindIndex(i => i.Id == id);
            if (at >= 0) { ItemIndex = at; Changed?.Invoke(); return; }
        }
        ItemId = null;
        ItemIndex = Math.Min(ItemIndex, items.Count) - 1;
        Changed?.Invoke();
    }

    private static int FirstEnabled(IReadOnlyList<PlaySlide> order, int from, int step)
    {
        for (var i = from; i >= 0 && i < order.Count; i += step) if (order[i].Slide.Enabled) return i;
        return -1;
    }

    // MARK: Actions and macros

    /// Video on the media layer is held (Pause media) until resumed or replaced.
    public bool MediaPaused { get; private set; }
    /// The macro run last, and the last "moment" macro (Worship, Sermon), for the operator's buttons.
    public Guid? LastMacroId { get; private set; }
    public Guid? MomentId { get; private set; }
    /// Stage layouts put up by an action, per stage screen, until the look changes.
    public IReadOnlyDictionary<Guid, Guid> StageLayoutOverrides => stageLayouts;
    private readonly Dictionary<Guid, Guid> stageLayouts = new();

    /// MIDI and network sends from slides and macros.
    public Outbound Outbound { get; } = new();

    /// How a macro's Wait step waits. Tests swap it for one that doesn't.
    public Func<double, Task> Delay { get; set; } = seconds => Task.Delay(TimeSpan.FromSeconds(Math.Max(0, seconds)));

    private int runGeneration;

    /// Runs actions in order, waiting at each Wait. Clear All or Clear to Logo from elsewhere stops a run part way;
    /// a run that clears goes on with the rest of its own actions.
    public async void Run(IReadOnlyList<LiveAction> actions)
    {
        var gen = runGeneration;
        foreach (var a in actions)
        {
            if (gen != runGeneration) return;
            if (a.Case == "wait") { await Delay(Json.Num(a.Values["_0"]) ?? 0); continue; }
            Perform(a);
            if (a.Case is "clearAll" or "clearToLogo") gen = runGeneration;
        }
    }

    public void RunMacro(Macro m)
    {
        LastMacroId = m.Id;
        if (m.Moment) MomentId = m.Id;
        Changed?.Invoke();
        Run(m.Actions);
    }

    /// One action. False for the kinds the Windows app doesn't run.
    public bool Perform(LiveAction a)
    {
        var v = a.Values;
        FromShow();
        switch (a.Case)
        {
            case "next": GoNext(); return true;
            case "previous": GoPrevious(); return true;
            case "nextItem": NextItem(); return true;
            case "previousItem": PreviousItem(); return true;
            case "triggerSlide":
                if (lib.Presentation(v.Id("presentation")) is not { } tp) return true;
                // From the live service when it holds this presentation, else on its own.
                var at = ItemHolding(tp.Id);
                Fire(tp, (int)v.Num("index", 0), at >= 0 ? PlaylistId : null, at);
                return true;
            case "triggerPlaylistItem":
                if (lib.Playlist(v.Id("playlist")) is not { } pl) return true;
                var item = (int)v.Num("item", 0);
                if (item < 0 || item >= pl.Items.Count) return true;
                var it = pl.Items[item];
                if (it.Kind == PlaylistItemKind.Media && it.Media is { } im) { PlayMedia(im); return true; }
                if (lib.Presentation(it.PresentationId) is { } ip) Fire(ip, (int)v.Num("slide", 0), pl.Id, item);
                return true;
            case "triggerGroup": TriggerGroup(v.Str("name", "")); return true;
            case "clearAll": ClearAll(); return true;
            case "clearToLogo": ClearToLogo(); return true;
            case "clear":
                switch (a.Str0)
                {
                    case "slide": ClearSlide(); break;
                    case "media": ClearMedia(); break;
                    case "props": ClearProps(); break;
                    case "messages": HideMessage(); break;
                    case "announcements": break;
                }
                return true;
            case "setStageLayout":
                if (StageLayouts.All(lib.Show).All(l => l.Id != v.Id("layout"))) return true;
                var only = v.Id("screen");
                foreach (var sc in lib.Show.Screens.Where(sc => sc.Role == ScreenRole.Stage && (only is null || sc.Id == only)))
                    stageLayouts[sc.Id] = v.Id("layout")!.Value;
                Changed?.Invoke();
                return true;
            case "setLook":
                if (a.Id0 is { } look) SetLook(look);
                return true;
            case "macro":
                if (Macro.All(lib.Show).FirstOrDefault(m => m.Id == a.Id0) is { } macro) RunMacro(macro);
                return true;
            case "toggleProp": if (a.Id0 is { } prop) ToggleProp(prop); return true;
            case "showMessage":
                if (a.Id0 is { } msg) ShowMessage(msg, v["_1"] as JsonObject);
                return true;
            case "hideMessage": HideMessage(); return true;
            case "stageMessage": SetStageMessage(a.Str0); return true;
            case "hideStageMessage": SetStageMessage(null); return true;
            case "startTimer": if (a.Id0 is { } t1) StartTimer(t1); return true;
            case "stopTimer": if (a.Id0 is { } t2) StopTimer(t2); return true;
            case "resetTimer": if (a.Id0 is { } t3) ResetTimer(t3); return true;
            case "playMedia": if (MediaRef.From(v["_0"]) is { } pm) PlayMedia(pm); return true;
            case "pauseMedia": MediaPaused = true; Audio.Pause(); Changed?.Invoke(); return true;
            case "resumeMedia": MediaPaused = false; Audio.Resume(); Changed?.Invoke(); return true;
            case "playAudioPlaylist": if (a.Id0 is { } apl) Audio.PlayPlaylist(apl); return true;
            case "nextTrack": Audio.Next(); return true;
            case "stopAudio": Audio.Stop(); return true;
            case "sendMIDI" or "sendTCP" or "sendUDP" or "sendOSC" or "sendRossTalk" or "http": _ = Outbound.Send(a); return true;
            default: return false;
        }
    }

    /// The live playlist's item that holds a presentation: the live item if it does, else its first.
    private int ItemHolding(Guid presentation)
    {
        if (Playlist is not { } pl) return -1;
        var items = pl.Items;
        if (ItemIndex >= 0 && ItemIndex < items.Count && items[ItemIndex].PresentationId == presentation) return ItemIndex;
        return items.ToList().FindIndex(i => i.PresentationId == presentation);
    }

    /// "Chorus" in the live presentation: the exact name after the live slide, then anywhere; then the next group that
    /// starts with it ("verse" finds the next verse). Always the group's first slide.
    public void TriggerGroup(string name)
    {
        if (Presentation is not { } p) return;
        var o = Order;
        var from = Slide is null ? -1 : Index;
        bool First(PlaySlide s) => s.Index == 0 || o[s.Index - 1].Group.Id != s.Group.Id;
        bool Exact(PlaySlide s) => string.Equals(s.Group.Name, name.Trim(), StringComparison.OrdinalIgnoreCase);
        bool Prefix(PlaySlide s) => s.Group.Name.StartsWith(name.Trim(), StringComparison.OrdinalIgnoreCase);
        var hit = o.FirstOrDefault(s => s.Index > from && Exact(s) && First(s))
                  ?? o.FirstOrDefault(s => Exact(s) && First(s))
                  ?? o.FirstOrDefault(s => s.Index > from && Prefix(s) && First(s))
                  ?? o.FirstOrDefault(s => Prefix(s) && First(s));
        if (hit is not null) Fire(p, hit.Index, PlaylistId, ItemIndex);
    }

    private readonly Dictionary<Guid, double> lastTimerValues = new();

    /// Called a few times a second: runs each running timer's cues as it passes their time.
    public void Tick(DateTime now)
    {
        foreach (var def in Timers.All(lib.Show))
        {
            var cues = TimerCue.All(def);
            if (cues.Count == 0) continue;
            if (TimerRunFor(def.Id)?.Running != true) { lastTimerValues.Remove(def.Id); continue; }
            var value = TimerValue(def, now);
            var had = lastTimerValues.TryGetValue(def.Id, out var was);
            lastTimerValues[def.Id] = value;
            if (!had) continue;
            foreach (var cue in cues)
            {
                var passed = def.Kind == TimerKind.Elapsed ? was < cue.At && value >= cue.At : was > cue.At && value <= cue.At;
                if (passed) Run(cue.Actions);
            }
        }
    }

    // MARK: Overlays, messages and looks

    private readonly HashSet<Guid> props = new();
    private readonly Dictionary<Guid, int> propShowings = new();
    /// The overlays up now, in the library's order.
    public IReadOnlyList<Prop> PropsShown => Prop.All(lib.Show).Where(p => props.Contains(p.Id)).ToList();
    public bool PropIsUp(Guid id) => props.Contains(id);

    /// Puts an overlay up, or takes it down. One with an auto clear time takes itself down then, unless it was taken
    /// down and put up again meanwhile.
    public void ToggleProp(Guid id)
    {
        if (!props.Remove(id))
        {
            if (Prop.All(lib.Show).FirstOrDefault(p => p.Id == id) is not { } prop) return;
            props.Add(id);
            var showing = propShowings[id] = propShowings.GetValueOrDefault(id) + 1;
            if (prop.AutoClear is { } secs) TakeDownLater(id, showing, secs);
        }
        Changed?.Invoke();
    }

    private async void TakeDownLater(Guid id, int showing, double seconds)
    {
        await Delay(seconds);
        if (propShowings.GetValueOrDefault(id) == showing && props.Remove(id)) Changed?.Invoke();
    }

    public void ClearProps() { props.Clear(); Changed?.Invoke(); }

    /// The message on the audience screens; null when none.
    public LiveMessage? Message { get; private set; }

    public void ShowMessage(Guid id, JsonObject? values)
    {
        if (MessageDef.All(lib.Show).FirstOrDefault(m => m.Id == id) is not { } def) return;
        var dict = new Dictionary<string, string>();
        if (values is not null) foreach (var (k, v) in values) if (v is JsonValue jv && jv.TryGetValue<string>(out var str)) dict[k] = str;
        Message = new LiveMessage(id, def.Render(dict));
        Changed?.Invoke();
    }

    public void HideMessage() { Message = null; Changed?.Invoke(); }

    /// Changes the current look (saved in the library, as on the Mac). It puts each stage screen back on its look's layout.
    public void SetLook(Guid id)
    {
        if (!Looks.All(lib.Show).Any(l => l.Id == id)) return;
        lib.Show.Json["lookID"] = Json.IdString(id);
        lib.MarkShowChanged();
        stageLayouts.Clear();
        Revision++;
        Changed?.Invoke();
    }

    // MARK: Timers and the stage message

    /// The words sent to the stage screens; null when hidden.
    public string? StageMessage { get; private set; }

    public void SetStageMessage(string? text)
    {
        StageMessage = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        Changed?.Invoke();
    }

    private readonly Dictionary<Guid, TimerRun> timers = new();

    public TimerRun? TimerRunFor(Guid id) => timers.TryGetValue(id, out var r) ? r : null;

    public double TimerValue(TimerDef def, DateTime now) =>
        Timers.Value(def, TimerRunFor(def.Id), now, Timers.ServiceTimes(lib.Show));

    public double TimerValue(Guid? id, DateTime now) =>
        id is { } i && Timers.All(lib.Show).FirstOrDefault(t => t.Id == i) is { } def ? TimerValue(def, now) : 0;

    private TimerRun Run(Guid id) => timers.TryGetValue(id, out var r) ? r : timers[id] = new TimerRun();

    /// For a countdown to the next service, the service it counts to from now; null for any other timer.
    private DateTime? ServiceTarget(Guid id, DateTime now) =>
        Timers.All(lib.Show).FirstOrDefault(t => t.Id == id)?.Kind == TimerKind.ToNextService
            ? ServiceTime.Next(now, Timers.ServiceTimes(lib.Show)) : null;

    public void StartTimer(Guid id) => StartTimer(id, DateTime.Now);
    public void StartTimer(Guid id, DateTime now)
    {
        var r = Run(id);
        if (!r.Running) { r.Running = true; r.StartedAt = now; }
        r.Target ??= ServiceTarget(id, now);
        Changed?.Invoke();
    }

    public void StopTimer(Guid id) => StopTimer(id, DateTime.Now);
    public void StopTimer(Guid id, DateTime now)
    {
        var r = Run(id);
        if (r.Running && r.StartedAt is { } s) r.Banked += (now - s).TotalSeconds;
        r.Running = false;
        r.StartedAt = null;
        Changed?.Invoke();
    }

    /// Back to the start, still running if it was.
    public void ResetTimer(Guid id) => ResetTimer(id, DateTime.Now);
    public void ResetTimer(Guid id, DateTime now)
    {
        var running = TimerRunFor(id)?.Running ?? false;
        timers[id] = new TimerRun { Running = running, StartedAt = running ? now : null, Target = running ? ServiceTarget(id, now) : null };
        Changed?.Invoke();
    }

    /// Adds seconds to what an elapsed timer reads, or to the time a countdown has left (negative takes time off).
    public void AdjustTimer(TimerDef def, double seconds)
    {
        Run(def.Id).Banked += def.Kind == TimerKind.Elapsed ? seconds : -seconds;
        Changed?.Invoke();
    }

    // MARK: Clearing

    public void ClearSlide() { StopAdvance(); SlideTransitionNow = Presentation?.SlideTransition ?? lib.Show.SlideTransition; EndBuild(); Slide = null; Revision++; Changed?.Invoke(); }
    public void ClearMedia() { MediaTransitionNow = lib.Show.ClearFade; Media = null; Logo = false; Revision++; Changed?.Invoke(); }

    public void ClearAll()
    {
        runGeneration++;
        StopAdvance();
        SlideTransitionNow = Presentation?.SlideTransition ?? lib.Show.SlideTransition;
        MediaTransitionNow = lib.Show.ClearFade;
        EndBuild();
        Slide = null;
        Media = null;
        Logo = false;
        props.Clear();
        Message = null;
        Audio.Stop();
        Revision++;
        Changed?.Invoke();
    }

    /// Clears everything and puts the library's logo up, when it has one.
    public void ClearToLogo()
    {
        runGeneration++;
        StopAdvance();
        SlideTransitionNow = Presentation?.SlideTransition ?? lib.Show.SlideTransition;
        MediaTransitionNow = lib.Show.ClearFade;
        EndBuild();
        Slide = null;
        Media = null;
        Logo = lib.Show.Logo is not null;
        props.Clear();
        Message = null;
        Revision++;
        Changed?.Invoke();
    }

    /// A presentation was changed or deleted: what is up keeps showing, with the edit.
    public void Refresh()
    {
        if (Presentation is { } p && Index >= 0)
        {
            var order = Order;
            if (Index < order.Count) { Slide = order[Index].Slide; Theme = lib.ThemeFor(p); }
        }
        else if (PresentationId is not null && Presentation is null)
        {
            PresentationId = null;
            Index = -1;
        }
        Revision++;
        Changed?.Invoke();
    }
}
