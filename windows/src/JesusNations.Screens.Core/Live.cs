namespace JesusNations.Screens.Core;

/// What is on the screens now. Layers stack bottom to top: media, then the slide. Outputs and the operator window
/// draw from this and redraw on `Changed`; nothing here knows about Windows.
public sealed class Live
{
    private readonly Library lib;
    public Live(Library library) => lib = library;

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

    public Presentation? Presentation => lib.Presentation(PresentationId);
    public Playlist? Playlist => lib.Playlist(PlaylistId);
    public IReadOnlyList<PlaySlide> Order => Presentation is { } p ? p.Ordered(ArrangementFor(p)) : Array.Empty<PlaySlide>();

    /// The media that shows on the media layer.
    public MediaRef? ShownMedia => Media ?? (Logo ? lib.Show.Logo : null);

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
        Slide = s;
        Theme = lib.ThemeFor(p);
        if (s.Media is { Kind: not MediaKind.Audio } m) Media = m;
        Revision++;
        Changed?.Invoke();
    }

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

    public void PlayMedia(MediaRef m)
    {
        if (m.Kind == MediaKind.Audio) return;   // audio has its own deck; not on the screens
        Media = m;
        Revision++;
        Changed?.Invoke();
    }

    /// The next slide; past the last, the next item in the playlist; an announcement loop goes round.
    public void GoNext()
    {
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

    public void ClearSlide() { Slide = null; Revision++; Changed?.Invoke(); }
    public void ClearMedia() { Media = null; Logo = false; Revision++; Changed?.Invoke(); }

    public void ClearAll()
    {
        Slide = null;
        Media = null;
        Logo = false;
        Revision++;
        Changed?.Invoke();
    }

    /// Clears everything and puts the library's logo up, when it has one.
    public void ClearToLogo()
    {
        Slide = null;
        Media = null;
        Logo = true;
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
