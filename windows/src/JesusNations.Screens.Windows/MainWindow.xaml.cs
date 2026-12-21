using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// The operator's window. Picking a playlist item or a library presentation shows its slides; clicking a slide puts
/// it on the screens. Arrows, Space and Page Up/Down step through the service.
public partial class MainWindow : Window, IToolHost
{
    private Library Lib => App.Library;
    private Live Live => App.Live;

    /// The presentation whose slides are shown, and the playlist item it came from (-1 for the library).
    private Presentation? shown;
    private int shownItem = -1;
    private AudienceView? preview;

    public MainWindow()
    {
        InitializeComponent();
        SetUpStageTools();
        BuildControls();
        preview = new AudienceView(Lib, Live, App.Renderer, playsVideo: false);
        PreviewHost.Children.Add(preview);
        Live.Changed += OnLiveChanged;
        Lib.Changed += () => { RefreshLibraryList(); UpdateStatus(); };
        PreviewKeyDown += OnKey;

        RefreshPlaylists();
        RefreshLibraryList();
        UpdateStatus();
        OnLiveChanged();
    }

    private Playlist? CurrentPlaylist => PlaylistPicker.SelectedItem is ComboBoxItem { Tag: Guid id } ? Lib.Playlist(id) : null;

    // MARK: Keys

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;   // typing, not running the service
        switch (e.Key)
        {
            case Key.Right or Key.Space or Key.PageDown: Live.GoNext(); break;
            case Key.Left or Key.PageUp: Live.GoPrevious(); break;
            case Key.F1: Live.ClearAll(); break;
            case Key.F2: Live.ClearSlide(); break;
            case Key.F3: Live.ClearMedia(); break;
            case Key.B when Keyboard.Modifiers == ModifierKeys.Control: OpenBible(); e.Handled = true; break;
            case Key.F4: Live.ClearToLogo(); break;
            case Key.F12: OutputsToggle.IsChecked = !OutputsToggle.IsChecked; OutputsToggle_Click(this, new RoutedEventArgs()); break;
            default: return;
        }
        e.Handled = true;
    }

    // MARK: Live

    private void OnLiveChanged()
    {
        preview?.Update();
        UpdateMonitors();
        NextText.Text = Live.Next?.Slide.PlainText ?? "";
        NotesText.Text = Live.Slide?.Notes ?? "";
        RefreshTimers();
        RefreshControls();
        // Follow the service: when Next runs into another item, show that item's slides.
        if (Live.PlaylistId is { } pid && pid == CurrentPlaylist?.Id && Live.ItemIndex >= 0 && Live.ItemIndex != PlaylistItems.SelectedIndex)
            PlaylistItems.SelectedIndex = Live.ItemIndex;
        HighlightLive();
    }

    private void HighlightLive()
    {
        foreach (var child in SlideGrid.Children.OfType<Border>())
        {
            var isLive = child.Tag is int i && shown is not null && Live.PresentationId == shown.Id && Live.Index == i && Live.Slide is not null
                && (shownItem < 0 || Live.ItemIndex == shownItem);
            child.BorderBrush = isLive ? (Brush)FindResource("LiveRed") : (Brush)FindResource("Line");
            child.BorderThickness = new Thickness(isLive ? 2 : 1);
            if (child.Child is StackPanel { Children.Count: > 1 } st && st.Children[1] is DockPanel row && row.Children.Count > 0 && row.Children[0] is TextBlock air)
                air.Visibility = isLive ? Visibility.Visible : Visibility.Collapsed;
            if (isLive) child.BringIntoView();
        }
    }

    // MARK: Monitors

    /// Program and Next over the slides, as on the Mac: what the main screen shows, and the slide Next puts up
    /// (the open presentation's first slide when nothing is live).
    private void UpdateMonitors()
    {
        var onAir = Live.Slide is not null;
        ProgramTally.Background = onAir ? (Brush)FindResource("LiveRed") : (Brush)FindResource("Raised");
        ProgramTallyText.Foreground = onAir ? (Brush)FindResource("OnAction") : (Brush)FindResource("InkMuted");
        ProgramFrame.BorderBrush = onAir ? (Brush)FindResource("LiveRed") : (Brush)FindResource("Line");
        var live = Live.Presentation;
        ProgramDetail.Text = live is not null && Live.Slide is not null
            ? $"{live.Name} · {Live.Order.ElementAtOrDefault(Live.Index)?.Group.Name} · {Live.Index + 1}/{Live.Order.Count}"
            : "Clear";

        var next = onAir ? Live.Next : shown?.Ordered(shown.ArrangementId).FirstOrDefault(x => x.Slide.Enabled);
        var from = onAir ? live : shown;
        NextHost.Children.Clear();
        if (next is null || from is null) { NextDetail.Text = "Nothing next"; return; }
        NextDetail.Text = $"{next.Group.Name} · {next.Index + 1}";
        var canvas = App.Renderer.SlideCanvas(next.Slide, Lib.ThemeFor(from), drawThemeBackground: true, live: false, showsSlideMedia: true);
        NextHost.Children.Add(SlideRenderer.Fit(canvas));
    }

    // MARK: Slides

    private void ShowPresentation(Presentation? p, int item)
    {
        shown = p;
        shownItem = item;
        SlideGrid.Children.Clear();
        ShownTitle.Text = p?.Name ?? "";
        UpdateMonitors();
        if (p is null) return;

        var arrangement = item >= 0 && CurrentPlaylist is { } pl && item < pl.Items.Count ? pl.Items[item].ArrangementId : null;
        var order = p.Ordered(arrangement ?? p.ArrangementId);
        var theme = Lib.ThemeFor(p);
        var width = ThumbSize.Value;
        foreach (var ps in order)
        {
            var canvas = App.Renderer.SlideCanvas(ps.Slide, theme, drawThemeBackground: true, live: false, showsSlideMedia: true);
            // As the Mac's slide grid draws a slide: the picture with its group's colour along the bottom edge,
            // then the number, a dot in the group's colour and the group's name; red edged and "ON AIR" when live.
            var groupColour = SlideRenderer.Brush(ps.Group.Color);
            var pictureArea = new Grid { Width = width, Height = width * 9 / 16, ClipToBounds = true, Opacity = ps.Slide.Enabled ? 1 : 0.35 };
            pictureArea.Children.Add(SlideRenderer.Fit(canvas));
            pictureArea.Children.Add(new Border { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, Background = groupColour });
            var picture = new Border { CornerRadius = new CornerRadius(3), ClipToBounds = true, Child = pictureArea, Background = (Brush)FindResource("Sunken") };
            var label = new DockPanel { Margin = new Thickness(2, 6, 2, 1), Width = width, LastChildFill = true };
            var onAir = new TextBlock { Text = "ON AIR", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = (Brush)FindResource("LiveRed"), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(onAir, Dock.Right);
            label.Children.Add(onAir);
            label.Children.Add(new TextBlock
            {
                Text = $"{ps.Index + 1}", FontFamily = (FontFamily)FindResource("Mono"), FontSize = 11, Foreground = (Brush)FindResource("InkSubtle"),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0),
            });
            label.Children.Add(new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = groupColour, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            label.Children.Add(new TextBlock
            {
                Text = ps.Group.Name, Foreground = (Brush)FindResource("InkMuted"), FontSize = 12, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            });
            var stack = new StackPanel();
            stack.Children.Add(picture);
            stack.Children.Add(label);
            var tile = new Border
            {
                Tag = ps.Index, Child = stack, Margin = new Thickness(6), BorderThickness = new Thickness(1), Padding = new Thickness(3),
                BorderBrush = (Brush)FindResource("Line"), CornerRadius = new CornerRadius(5), Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
                ToolTip = ps.Slide.Enabled ? ps.Slide.PlainText : "Skipped (turned off on this slide)",
            };
            tile.MouseEnter += (_, _) => { if (tile.BorderThickness.Left < 2) tile.BorderBrush = (Brush)FindResource("LineStrong"); };
            tile.MouseLeave += (_, _) => { if (tile.BorderThickness.Left < 2) tile.BorderBrush = (Brush)FindResource("Line"); };
            var index = ps.Index;
            tile.MouseLeftButtonUp += (_, _) => Fire(p, index);
            SlideGrid.Children.Add(tile);
        }
        HighlightLive();
    }

    private void Fire(Presentation p, int index)
    {
        if (shownItem >= 0 && CurrentPlaylist is { } pl) Live.Fire(p, index, pl.Id, shownItem);
        else Live.Fire(p, index);
        Keyboard.Focus(this);   // so the arrows carry on from here
    }

    private void ThumbSize_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (IsLoaded) ShowPresentation(shown, shownItem);
    }

    // MARK: Service (playlists)

    private void RefreshPlaylists(Guid? select = null)
    {
        var keep = select ?? CurrentPlaylist?.Id;
        PlaylistPicker.Items.Clear();
        foreach (var p in Lib.Show.Playlists)
            PlaylistPicker.Items.Add(new ComboBoxItem { Content = p.Name, Tag = p.Id });
        var i = Lib.Show.Playlists.ToList().FindIndex(p => p.Id == keep);
        PlaylistPicker.SelectedIndex = i >= 0 ? i : PlaylistPicker.Items.Count > 0 ? 0 : -1;
        RefreshItems();
    }

    private void RefreshItems(int select = -1)
    {
        PlaylistItems.Items.Clear();
        if (CurrentPlaylist is not { } pl) return;
        foreach (var it in pl.Items)
        {
            var row = new DockPanel();
            switch (it.Kind)
            {
                case PlaylistItemKind.Header:
                    row.Children.Add(new TextBlock
                    {
                        Text = (it.Text ?? "").ToUpperInvariant(), FontWeight = FontWeights.Bold, FontSize = 11,
                        Foreground = it.Color is { } c ? SlideRenderer.Brush(c) : (Brush)FindResource("Accent"),
                        Margin = new Thickness(0, 6, 0, 0),
                    });
                    break;
                case PlaylistItemKind.Presentation:
                    var p = Lib.Presentation(it.PresentationId);
                    row.Children.Add(new TextBlock
                    {
                        Text = it.Label ?? p?.Name ?? "Missing presentation",
                        Foreground = p is null ? Brushes.Gray : (Brush)FindResource("Ink"),
                    });
                    break;
                case PlaylistItemKind.Media:
                    row.Children.Add(new TextBlock { Text = "▣  " + (it.Media?.Name ?? ""), Foreground = (Brush)FindResource("InkSubtle") });
                    break;
                case PlaylistItemKind.Placeholder:
                    row.Children.Add(new TextBlock { Text = "(" + (it.Text ?? "To fill") + ")", FontStyle = FontStyles.Italic, Foreground = Brushes.Gray });
                    break;
                default:
                    row.Children.Add(new TextBlock { Text = "(made on a Mac)", Foreground = Brushes.Gray });
                    break;
            }
            PlaylistItems.Items.Add(new ListBoxItem { Content = row });
        }
        if (select >= 0 && select < PlaylistItems.Items.Count) PlaylistItems.SelectedIndex = select;
    }

    private void PlaylistPicker_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshItems();

    private void PlaylistItems_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CurrentPlaylist is not { } pl || PlaylistItems.SelectedIndex is var i && (i < 0 || i >= pl.Items.Count)) return;
        var it = pl.Items[i];
        if (it.Kind == PlaylistItemKind.Presentation) ShowPresentation(Lib.Presentation(it.PresentationId), i);
    }

    /// Double-click: the item goes live (a presentation's first slide, or its media).
    private void PlaylistItems_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (CurrentPlaylist is { } pl && PlaylistItems.SelectedIndex >= 0) Live.FireItem(pl, PlaylistItems.SelectedIndex);
    }

    private void NewPlaylist_Click(object sender, RoutedEventArgs e)
    {
        var name = Prompt.Ask(this, "New service", "Name", DateTime.Today.ToString("dddd d MMMM"));
        if (string.IsNullOrWhiteSpace(name)) return;
        var pl = Playlist.Make(name.Trim());
        pl.Json["date"] = Json.DateString(DateTimeOffset.UtcNow);
        Lib.Show.AddPlaylist(pl);
        Lib.MarkShowChanged();
        RefreshPlaylists(pl.Id);
    }

    private void AddMedia_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentPlaylist is not { } pl) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add pictures or videos",
            Multiselect = true,
            Filter = "Pictures and videos|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff;*.webp;*.mp4;*.m4v;*.mov;*.wmv;*.avi;*.mkv;*.webm|All files|*.*",
        };
        if (dlg.ShowDialog(this) != true) return;
        foreach (var f in dlg.FileNames)
        {
            var kind = MediaRef.KindForFile(f);
            if (kind is not (MediaKind.Image or MediaKind.Video)) continue;
            // Copied into the library's Media folder, so the library carries it to the next computer.
            var path = Lib.CopyIntoMedia(f);
            var m = MediaRef.Make(path, kind, loop: kind == MediaKind.Video);
            pl.Add(PlaylistItem.ForMedia(m));
            if (!Lib.Show.MediaBin.Any(x => x.Path.Equals(m.Path, StringComparison.OrdinalIgnoreCase))) Lib.Show.AddMedia(MediaRef.Make(path, kind));
        }
        Lib.MarkShowChanged();
        RefreshItems(pl.Items.Count - 1);
    }

    /// Lists this computer's cameras; the one picked goes into the service as a live picture, stored the way the
    /// Mac stores a camera ("camera:<device id>"), with its name so another Windows computer can find it by name.
    private async void AddCamera_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentPlaylist is not { } pl || sender is not FrameworkElement button) return;
        var cameras = await CameraFeed.List();
        var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        if (cameras.Count == 0) menu.Items.Add(new MenuItem { Header = "No camera is connected", IsEnabled = false });
        foreach (var (id, name) in cameras)
        {
            var item = new MenuItem { Header = name };
            item.Click += (_, _) =>
            {
                var m = MediaRef.Make(CameraFeed.Prefix + id, MediaKind.Camera);
                m.Json["muted"] = true;
                m.Json["name"] = name;
                pl.Add(PlaylistItem.ForMedia(m));
                if (!Lib.Show.MediaBin.Any(x => x.Path == m.Path)) Lib.Show.AddMedia(MediaRef.From(m.Json.DeepClone())!);
                Lib.MarkShowChanged();
                RefreshItems(pl.Items.Count - 1);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Bible_Click(object sender, RoutedEventArgs e) => OpenBible();

    private void OpenBible()
    {
        var service = CurrentPlaylist;
        var w = new BibleWindow(Lib, Live, service) { Owner = this };
        w.ShowDialog();
        if (w.Made is not { } p) return;
        SearchBox.Text = "";
        RefreshLibraryList();
        LibraryList.SelectedItem = LibraryList.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag is Guid g && g == p.Id);
        if (service is not null) RefreshItems();
    }

    private void PlanningCenter_Click(object sender, RoutedEventArgs e)
    {
        var w = new PlanningCenterWindow(Lib) { Owner = this };
        w.ShowDialog();
        if (w.Made is { } pl) RefreshPlaylists(pl.Id);
    }

    /// Lists the NDI sources on the network (waiting a moment for them to answer); the one picked goes into the
    /// service, stored as the Mac stores it ("ndi:<source name>").
    private async void AddNdi_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentPlaylist is not { } pl || sender is not FrameworkElement button) return;
        if (NdiLib.Runtime is null) { MessageBox.Show(this, NdiLib.Missing, "Add NDI", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        var sources = await Task.Run(() => NdiLib.Sources(1500));
        var menu = new ContextMenu { PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        if (sources.Count == 0) menu.Items.Add(new MenuItem { Header = "No NDI sources found on the network", IsEnabled = false });
        foreach (var source in sources)
        {
            var item = new MenuItem { Header = NdiNames.Short(source) };
            item.Click += (_, _) =>
            {
                var m = NdiNames.Ref(source);
                pl.Add(PlaylistItem.ForMedia(m));
                if (!Lib.Show.MediaBin.Any(x => x.Path == m.Path)) Lib.Show.AddMedia(MediaRef.From(m.Json.DeepClone())!);
                Lib.MarkShowChanged();
                RefreshItems(pl.Items.Count - 1);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e) => MoveItem(-1);
    private void MoveDown_Click(object sender, RoutedEventArgs e) => MoveItem(+1);

    private void MoveItem(int step)
    {
        if (CurrentPlaylist is not { } pl || PlaylistItems.SelectedIndex < 0) return;
        var from = PlaylistItems.SelectedIndex;
        pl.Move(from, from + step);
        Lib.MarkShowChanged();
        Live.PlaylistEdited();
        RefreshItems(Math.Clamp(from + step, 0, pl.Items.Count - 1));
    }

    private void RemoveItem_Click(object sender, RoutedEventArgs e)
    {
        if (CurrentPlaylist is not { } pl || PlaylistItems.SelectedIndex < 0) return;
        var i = PlaylistItems.SelectedIndex;
        pl.RemoveAt(i);
        Lib.MarkShowChanged();
        Live.PlaylistEdited();
        RefreshItems(Math.Min(i, pl.Items.Count - 1));
    }

    // MARK: Library

    private Presentation? SelectedLibraryItem => LibraryList.SelectedItem is ListBoxItem { Tag: Guid id } ? Lib.Presentation(id) : null;

    private void RefreshLibraryList()
    {
        var keep = SelectedLibraryItem?.Id;
        LibraryList.Items.Clear();
        foreach (var p in Lib.Search(SearchBox.Text))
        {
            var item = new ListBoxItem { Tag = p.Id };
            var row = new DockPanel();
            var kind = new TextBlock { Text = p.Kind.ToString().ToLowerInvariant(), Foreground = (Brush)FindResource("InkSubtle"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(kind, Dock.Right);
            row.Children.Add(kind);
            row.Children.Add(new TextBlock { Text = p.Name, TextTrimming = TextTrimming.CharacterEllipsis });
            item.Content = row;
            LibraryList.Items.Add(item);
            if (p.Id == keep) LibraryList.SelectedItem = item;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => RefreshLibraryList();

    private void LibraryList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SelectedLibraryItem is { } p) ShowPresentation(p, -1);
    }

    private void LibraryList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SelectedLibraryItem is { } p && p.Ordered().Count > 0) Live.Fire(p, 0);
    }

    private void NewSong_Click(object sender, RoutedEventArgs e)
    {
        var editor = new SongEditor(null) { Owner = this };
        if (editor.ShowDialog() != true || editor.Result is not { } p) return;
        Lib.Add(p);
        SearchBox.Text = "";
        RefreshLibraryList();
        LibraryList.SelectedItem = LibraryList.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag is Guid g && g == p.Id);
    }

    private async void Import_Click(object sender, RoutedEventArgs e)
    {
        var songs = string.Join(";", TextImport.Extensions.Select(x => "*" + x));
        var pictures = string.Join(";", ImageImport.Extensions.Select(x => "*" + x));
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import songs, pictures or PDFs",
            Multiselect = true,
            Filter = $"Songs, pictures and PDFs|{songs};{pictures};*.pdf|Songs|{songs}|Pictures (one slide each)|{pictures}|PDF (one slide a page)|*.pdf|All files|*.*",
        };
        if (dialog.ShowDialog(this) != true) return;
        var files = dialog.FileNames;
        var images = files.Where(ImageImport.IsImage).ToList();
        var made = new List<Presentation>();
        var problems = new List<string>();
        foreach (var f in files.Where(f => !ImageImport.IsImage(f)))
        {
            try
            {
                if (System.IO.Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                    made.Add(await PdfImport.Deck(f, Lib.MediaDir, PixelSize));
                else made.Add(TextImport.Any(f));
            }
            catch (ImportException ex) { problems.Add(ex.Message); }
            catch (Exception ex) { problems.Add($"{System.IO.Path.GetFileName(f)}: {ex.Message}"); }
        }
        if (images.Count > 0)
        {
            var ordered = ImageImport.Ordered(images);
            try { made.Add(ImageImport.Deck(ImageImport.Name(ordered), ordered, Lib.MediaDir, PixelSize)); }
            catch (Exception ex) { problems.Add(ex.Message); }
        }
        FinishImport(made, problems);
    }

    private void ImportFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "A folder of pictures to make into slides" };
        if (dialog.ShowDialog(this) != true) return;
        var folder = dialog.FolderName;
        var made = new List<Presentation>();
        var problems = new List<string>();
        try
        {
            var images = ImageImport.Images(folder);
            if (images.Count == 0) problems.Add($"There are no pictures in {System.IO.Path.GetFileName(folder)}.");
            else made.Add(ImageImport.Deck(System.IO.Path.GetFileName(folder.TrimEnd('\\', '/')), images, Lib.MediaDir, PixelSize));
        }
        catch (Exception ex) { problems.Add(ex.Message); }
        FinishImport(made, problems);
    }

    /// A picture's size in pixels, read from its header without decoding it all.
    private static (double W, double H)? PixelSize(string path)
    {
        try
        {
            using var s = System.IO.File.OpenRead(path);
            var frame = System.Windows.Media.Imaging.BitmapFrame.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,
                System.Windows.Media.Imaging.BitmapCacheOption.None);
            return (frame.PixelWidth, frame.PixelHeight);
        }
        catch (Exception) { return null; }
    }

    private void FinishImport(List<Presentation> made, List<string> problems)
    {
        foreach (var p in made) Lib.Add(p);
        if (made.Count > 0)
        {
            SearchBox.Text = "";
            RefreshLibraryList();
            var last = made[^1].Id;
            LibraryList.SelectedItem = LibraryList.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag is Guid g && g == last);
            StatusText.Text = made.Count == 1 ? $"Imported {made[0].Name}." : $"Imported {made.Count} presentations.";
        }
        if (problems.Count > 0)
            MessageBox.Show(this, string.Join("\n", problems), made.Count > 0 ? "Some files weren't imported" : "Nothing imported",
                MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void EditSong_Click(object sender, RoutedEventArgs e)
    {
        var p = SelectedLibraryItem ?? shown;
        if (p is null) return;
        var editor = new SongEditor(p) { Owner = this };
        if (editor.ShowDialog() != true) return;
        Lib.MarkChanged(p);
        Live.Refresh();
        ShowPresentation(p, shown?.Id == p.Id ? shownItem : -1);
        RefreshItems(PlaylistItems.SelectedIndex);
    }

    private void AddToService_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLibraryItem is not { } p || CurrentPlaylist is not { } pl) return;
        pl.Add(PlaylistItem.ForPresentation(p.Id));
        Lib.MarkShowChanged();
        RefreshItems();
        StatusText.Text = $"Added {p.Name} to {pl.Name}.";
    }

    private void DeleteSong_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLibraryItem is not { } p) return;
        if (MessageBox.Show(this, $"Move \"{p.Name}\" to the library's Trash folder? It is also taken out of every service.",
                "Delete", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Lib.Delete(p);
        Live.Refresh();
        Live.PlaylistEdited();
        if (shown?.Id == p.Id) ShowPresentation(null, -1);
        RefreshItems();
    }

    // MARK: Toolbar

    private void Next_Click(object sender, RoutedEventArgs e) => Live.GoNext();
    private void Previous_Click(object sender, RoutedEventArgs e) => Live.GoPrevious();
    private void ClearAll_Click(object sender, RoutedEventArgs e) => Live.ClearAll();
    private void ClearSlide_Click(object sender, RoutedEventArgs e) => Live.ClearSlide();
    private void ClearMedia_Click(object sender, RoutedEventArgs e) => Live.ClearMedia();
    private void Logo_Click(object sender, RoutedEventArgs e) => Live.ClearToLogo();

    private void OutputsToggle_Click(object sender, RoutedEventArgs e)
    {
        var on = OutputsToggle.IsChecked == true;
        OutputsToggle.Content = on ? "Screens on" : "Screens off";
        App.Outputs.SetEnabled(on);
    }

    private void SetupScreens_Click(object sender, RoutedEventArgs e)
    {
        new ScreensWindow(this) { Owner = this }.ShowDialog();
        App.Outputs.Apply();
        UpdateStatus();
    }

    private void ShowSetup_Click(object sender, RoutedEventArgs e)
    {
        new ShowSetupWindow { Owner = this }.ShowDialog();
        BuildControls();
        BuildTimerRows();
        UpdateStatus();
    }

    private void Network_Click(object sender, RoutedEventArgs e)
    {
        new NetworkWindow(App.Control) { Owner = this }.ShowDialog();
        UpdateStatus();
    }

    private void SetUpClaude_Click(object sender, RoutedEventArgs e)
    {
        var connector = System.IO.Path.Combine(AppContext.BaseDirectory, "JesusNationsScreensConnector.exe");
        if (!System.IO.File.Exists(connector))
        {
            MessageBox.Show(this, "The Claude connector (JesusNationsScreensConnector.exe) should be in the same folder as this app, " +
                "but it isn't. Copy it from the download into " + AppContext.BaseDirectory, "Set up Claude",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (MessageBox.Show(this, "This lets the Claude desktop app work in Jesus Nations Screens: make songs and services, " +
                "and run the screens when you ask it to. It adds Jesus Nations Screens to Claude's list of connectors " +
                "and keeps everything else there.\n\nSet it up?", "Set up Claude", MessageBoxButton.OKCancel,
                MessageBoxImage.Question) != MessageBoxResult.OK) return;

        var done = new List<string>();
        var failed = new List<string>();
        foreach (var file in ClaudeDesktopConfig.Files())
        {
            // The Microsoft Store install's file is only written where that install exists.
            var isStore = !file.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), StringComparison.OrdinalIgnoreCase);
            if (isStore && !System.IO.Directory.Exists(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(file)))) continue;
            try { (ClaudeDesktopConfig.AddServer(file, connector) ? done : failed).Add(file); }
            catch (Exception ex) { App.Log(ex.ToString()); failed.Add(file); }
        }
        if (failed.Count > 0)
            MessageBox.Show(this, "Claude's settings file couldn't be changed safely:\n" + string.Join("\n", failed) +
                "\n\nIn Claude, open Settings, Developer, Edit Config, and add this under \"mcpServers\":\n\n" +
                $"\"jesus-nations-screens\": {{ \"command\": \"{connector.Replace("\\", "\\\\")}\" }}",
                "Set up Claude", MessageBoxButton.OK, MessageBoxImage.Warning);
        else
            MessageBox.Show(this, "Done. Quit the Claude app completely (right-click its icon by the clock, Quit) and open it again. " +
                "Then ask Claude something like \"Make a service for Sunday in Jesus Nations Screens\".",
                "Set up Claude", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // MARK: Claude (IToolHost)

    public bool Confirm(string question)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        return MessageBox.Show(this, question, "Claude asks", MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    public void Show(Presentation? presentation, Playlist? playlist)
    {
        if (playlist is not null)
        {
            LeftTabs.SelectedIndex = 0;
            RefreshPlaylists(playlist.Id);
        }
        if (presentation is not null)
        {
            if (playlist is null) LeftTabs.SelectedIndex = 1;
            SearchBox.Text = "";
            RefreshLibraryList();
            LibraryList.SelectedItem = LibraryList.Items.OfType<ListBoxItem>().FirstOrDefault(i => i.Tag is Guid g && g == presentation.Id);
            ShowPresentation(presentation, -1);
        }
    }

    public Guid? OpenPresentationId => shown?.Id;
    public Guid? OpenPlaylistId => CurrentPlaylist?.Id;

    public bool OutputsOn
    {
        get => App.Outputs.Enabled;
        set
        {
            OutputsToggle.IsChecked = value;
            OutputsToggle_Click(this, new RoutedEventArgs());
        }
    }

    /// Claude changed the library or a playlist: everything shown is drawn again from it.
    public void LibraryChanged()
    {
        BuildTimerRows();
        BuildControls();
        var p = shown is null ? null : Lib.Presentation(shown.Id);
        var fromItem = shownItem;
        RefreshPlaylists();
        if (Live.PlaylistId is { } pid && pid == CurrentPlaylist?.Id && Live.ItemIndex >= 0) RefreshItems(Live.ItemIndex);
        // The slides on show: the item it came from, if it is still that presentation; else as from the library.
        var pl = CurrentPlaylist;
        var stillThere = p is not null && fromItem >= 0 && pl is not null && fromItem < pl.Items.Count && pl.Items[fromItem].PresentationId == p.Id;
        ShowPresentation(p, stillThere ? fromItem : -1);
        RefreshLibraryList();
    }

    private void UpdateStatus()
    {
        var parts = new List<string> { "Library: " + Lib.Root };
        if (Lib.ReadOnly) parts.Add("Opened without saving (open on another computer)");
        if (Lib.Problems.Count > 0) parts.Add(Lib.Problems[^1]);
        StatusText.Text = string.Join("   ·   ", parts);
    }
}
