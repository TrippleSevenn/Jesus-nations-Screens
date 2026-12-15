using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// The Bible, as on the Mac: type a reference, see the verses as they'll fall on slides, then make the slides, add
/// them to the service or show them now. No setup: the King James Version is built in.
public sealed class BibleWindow : Window
{
    private readonly Library lib;
    private readonly Live live;
    private readonly Playlist? service;
    private readonly TextBox reference = new() { FontSize = 16, Padding = new Thickness(4) };
    private readonly CheckBox numbers = new() { Content = "Verse numbers", VerticalAlignment = VerticalAlignment.Center };
    private readonly Slider size = new() { Minimum = 100, Maximum = 420, Value = 220, TickFrequency = 20, IsSnapToTickEnabled = true, Width = 140, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock sizeWord = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
    private readonly StackPanel preview = new() { Margin = new Thickness(10) };
    private readonly TextBlock note = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button make = new() { Content = "Make slides", IsDefault = true, MinWidth = 100 };
    private readonly Button add = new() { Content = "Add to service", MinWidth = 110 };
    private readonly Button show = new() { Content = "Show now", MinWidth = 90 };
    private IReadOnlyList<Bible.Passage>? passages;

    /// The presentation made, for the operator window to select.
    public Presentation? Made { get; private set; }

    public BibleWindow(Library library, Live live, Playlist? service)
    {
        lib = library;
        this.live = live;
        this.service = service;
        Title = "Bible";
        Width = 680;
        Height = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Ui.Res("Panel");

        var heading = new StackPanel { Orientation = Orientation.Horizontal };
        heading.Children.Add(new TextBlock { Text = "Bible", FontSize = 20, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = Bible.Kjv.Translation, Foreground = Ui.Res("InkSubtle"), Margin = new Thickness(10, 0, 0, 2), VerticalAlignment = VerticalAlignment.Bottom });

        var options = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 10) };
        options.Children.Add(numbers);
        options.Children.Add(new TextBlock { Text = "Words a slide", Margin = new Thickness(20, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        options.Children.Add(size);
        options.Children.Add(sizeWord);

        add.IsEnabled = show.IsEnabled = make.IsEnabled = false;
        add.ToolTip = service is null ? "Pick a service first" : "Add to " + service.Name;
        reference.TextChanged += (_, _) => Look();
        numbers.Click += (_, _) => Look();
        size.ValueChanged += (_, _) => Look();
        make.Click += (_, _) => Make(addToService: false, showNow: false);
        add.Click += (_, _) => Make(addToService: true, showNow: false);
        show.Click += (_, _) => Make(addToService: false, showNow: true);
        var close = new Button { Content = "Close", IsCancel = true, MinWidth = 80 };

        var buttons = new DockPanel { Margin = new Thickness(0, 12, 0, 0), LastChildFill = false };
        DockPanel.SetDock(close, Dock.Left);
        buttons.Children.Add(close);
        foreach (var b in new[] { make, add, show })
        {
            DockPanel.SetDock(b, Dock.Right);
            b.Margin = new Thickness(8, 0, 0, 0);
            buttons.Children.Add(b);
        }

        var root = new DockPanel { Margin = new Thickness(18) };
        foreach (var top in new UIElement[] { heading, reference, options })
        {
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);
        }
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);
        DockPanel.SetDock(note, Dock.Bottom);
        root.Children.Add(note);
        root.Children.Add(new Border
        {
            Background = Ui.Res("Raised"), CornerRadius = new CornerRadius(4),
            Child = new ScrollViewer { Content = preview, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        });
        Content = root;
        Loaded += (_, _) => reference.Focus();
        Look();
    }

    private int MaxChars => (int)size.Value;

    /// Looks the reference up as it's typed, and shows the slides it would make.
    private void Look()
    {
        sizeWord.Text = MaxChars < 180 ? "Fewer" : MaxChars > 300 ? "More" : "Standard";
        preview.Children.Clear();
        passages = null;
        var text = reference.Text.Trim();
        if (text.Length == 0)
        {
            preview.Children.Add(Muted("Type a reference, like John 3:16, Psalm 23 or 1 Cor 13:4-7. Book names can be short (jn, ps, 1 cor), and several passages go together with a semicolon: Matthew 11:28-30; Romans 8:28."));
        }
        else
        {
            try
            {
                passages = Bible.Kjv.Passages(text);
                foreach (var p in passages)
                {
                    var slides = Bible.Kjv.Slides(p, MaxChars, numbers.IsChecked == true);
                    var head = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
                    var count = Muted($"{p.Verses.Count} verse{(p.Verses.Count == 1 ? "" : "s")}, {slides.Count} slide{(slides.Count == 1 ? "" : "s")}");
                    DockPanel.SetDock(count, Dock.Right);
                    head.Children.Add(count);
                    head.Children.Add(new TextBlock { Text = p.Reference, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Accent") });
                    preview.Children.Add(head);
                    var n = 1;
                    foreach (var (words, _) in slides)
                    {
                        var row = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
                        var num = Muted((n++).ToString());
                        num.Width = 22;
                        DockPanel.SetDock(num, Dock.Left);
                        row.Children.Add(num);
                        row.Children.Add(new TextBlock { Text = words, TextWrapping = TextWrapping.Wrap });
                        preview.Children.Add(row);
                    }
                }
            }
            catch (ImportException e)
            {
                preview.Children.Add(new TextBlock { Text = e.Message, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Orange });
            }
        }
        make.IsEnabled = show.IsEnabled = passages is not null;
        add.IsEnabled = passages is not null && service is not null;
    }

    private static TextBlock Muted(string s) => new() { Text = s, TextWrapping = TextWrapping.Wrap, Foreground = Ui.Res("InkSubtle") };

    private void Make(bool addToService, bool showNow)
    {
        if (passages is null) return;
        var p = Bible.Kjv.Presentation(passages, maxChars: MaxChars, verseNumbers: numbers.IsChecked == true);
        var saved = Bible.Save(lib, p, addToService ? service : null);
        Made = saved;
        if (showNow) live.Fire(saved, 0);
        var count = saved.Groups.Sum(g => g.Slides.Count);
        note.Text = $"{saved.Name}: {count} slide{(count == 1 ? "" : "s")}" + (addToService ? $", added to {service!.Name}" : "") + (showNow ? ", on screen" : "") + ".";
        if (!showNow) DialogResult = true;
    }
}
