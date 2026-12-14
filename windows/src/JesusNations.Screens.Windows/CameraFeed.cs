using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JesusNations.Screens.Core;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;

namespace JesusNations.Screens.Windows;

/// One camera, opened once however many screens show it, through Windows' own camera API (MediaCapture), so no
/// extra runtime is needed. Each frame is copied into one WriteableBitmap that every picture of this camera shows.
/// The camera closes when the last picture showing it goes away.
public sealed class CameraFeed
{
    /// The Mac stores a camera as "camera:<device id>". Device ids differ between computers, so a library made on
    /// the Mac finds a camera here by id, then by name, then falls back to the first camera on this computer.
    public const string Prefix = "camera:";

    private static readonly Dictionary<string, CameraFeed> feeds = new(StringComparer.OrdinalIgnoreCase);

    private readonly string key, name;
    private readonly Dispatcher ui;
    private int users;
    private MediaCapture? capture;
    private MediaFrameReader? reader;
    private byte[]? pending;
    private int pendingWidth, pendingHeight;
    private int busy;

    /// What the camera shows now; null until the first frame arrives.
    public WriteableBitmap? Bitmap { get; private set; }
    /// Says what went wrong when the camera could not be opened.
    public string? Problem { get; private set; }
    public event Action? Changed;

    private CameraFeed(string key, string name, Dispatcher ui) { this.key = key; this.name = name; this.ui = ui; }

    /// The shared feed for a camera, started when the first picture asks for it.
    public static CameraFeed Open(MediaRef m)
    {
        var key = m.Path.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ? m.Path[Prefix.Length..] : m.Path;
        if (!feeds.TryGetValue(key, out var feed))
        {
            feed = new CameraFeed(key, m.Json.Str("name") ?? "", Application.Current.Dispatcher);
            feeds[key] = feed;
        }
        if (feed.users++ == 0) _ = feed.Start();
        return feed;
    }

    public void Release()
    {
        if (--users > 0) return;
        users = 0;
        feeds.Remove(key);
        _ = Stop();
    }

    /// The names of the cameras on this computer, with the ids to store for them.
    public static async Task<List<(string Id, string Name)>> List()
    {
        var found = new List<(string, string)>();
        try
        {
            foreach (var g in await MediaFrameSourceGroup.FindAllAsync())
                if (ColourSource(g) is not null) found.Add((g.Id, g.DisplayName));
        }
        catch { /* no camera service: no cameras */ }
        return found;
    }

    private static MediaFrameSourceInfo? ColourSource(MediaFrameSourceGroup g) =>
        g.SourceInfos.FirstOrDefault(s => s.SourceKind == MediaFrameSourceKind.Color && s.MediaStreamType == global::Windows.Media.Capture.MediaStreamType.VideoPreview)
        ?? g.SourceInfos.FirstOrDefault(s => s.SourceKind == MediaFrameSourceKind.Color);

    private async Task Start()
    {
        try
        {
            var groups = (await MediaFrameSourceGroup.FindAllAsync()).Where(g => ColourSource(g) is not null).ToList();
            var group = groups.FirstOrDefault(g => g.Id.Equals(key, StringComparison.OrdinalIgnoreCase))
                ?? groups.FirstOrDefault(g => g.Id.Contains(key, StringComparison.OrdinalIgnoreCase) && key.Length > 0)
                ?? groups.FirstOrDefault(g => name.Length > 0 && g.DisplayName.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? groups.FirstOrDefault();
            if (group is null) { Fail("No camera is connected."); return; }

            capture = new MediaCapture();
            try { await capture.InitializeAsync(Settings(group, MediaCaptureSharingMode.ExclusiveControl)); }
            catch
            {
                // Another app has the camera: share what it's sending rather than show nothing.
                capture.Dispose();
                capture = new MediaCapture();
                await capture.InitializeAsync(Settings(group, MediaCaptureSharingMode.SharedReadOnly));
            }
            if (users == 0) { await Stop(); return; }

            var source = capture.FrameSources.Values.FirstOrDefault(s => s.Info.SourceKind == MediaFrameSourceKind.Color);
            if (source is null) { Fail("The camera sends no picture."); return; }
            reader = await capture.CreateFrameReaderAsync(source, global::Windows.Media.MediaProperties.MediaEncodingSubtypes.Bgra8);
            reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime;
            reader.FrameArrived += FrameArrived;
            var status = await reader.StartAsync();
            if (status != MediaFrameReaderStartStatus.Success) Fail("The camera wouldn't start (" + status + ").");
        }
        catch (UnauthorizedAccessException)
        {
            Fail("Windows isn't letting apps use the camera. Turn it on in Settings, Privacy, Camera.");
        }
        catch (Exception ex) { Fail("The camera wouldn't open: " + ex.Message); }
    }

    private static MediaCaptureInitializationSettings Settings(MediaFrameSourceGroup g, MediaCaptureSharingMode mode) => new()
    {
        SourceGroup = g,
        SharingMode = mode,
        StreamingCaptureMode = StreamingCaptureMode.Video,
        MemoryPreference = MediaCaptureMemoryPreference.Cpu,
    };

    private void Fail(string why) => ui.BeginInvoke(() => { Problem = why; Changed?.Invoke(); });

    private async Task Stop()
    {
        var r = reader; var c = capture;
        reader = null; capture = null;
        try
        {
            if (r is not null) { r.FrameArrived -= FrameArrived; await r.StopAsync(); r.Dispose(); }
        }
        catch { }
        try { c?.Dispose(); } catch { }
    }

    /// Runs on a camera thread: copies the frame's pixels, then hands them to the window thread. A frame that
    /// arrives while the last one is still being drawn is skipped, so a slow computer drops frames, not falls behind.
    private void FrameArrived(MediaFrameReader sender, MediaFrameArrivedEventArgs args)
    {
        using var frame = sender.TryAcquireLatestFrame();
        var bmp = frame?.VideoMediaFrame?.SoftwareBitmap;
        if (bmp is null || Interlocked.Exchange(ref busy, 1) == 1) return;
        try
        {
            using var bgra = bmp.BitmapPixelFormat == BitmapPixelFormat.Bgra8 && bmp.BitmapAlphaMode != BitmapAlphaMode.Straight
                ? SoftwareBitmap.Copy(bmp)
                : SoftwareBitmap.Convert(bmp, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
            int w = bgra.PixelWidth, h = bgra.PixelHeight;
            if (pending is null || pending.Length != w * h * 4) pending = new byte[w * h * 4];
            bgra.CopyToBuffer(pending.AsBuffer());
            pendingWidth = w; pendingHeight = h;
        }
        catch { Volatile.Write(ref busy, 0); return; }
        ui.BeginInvoke(DispatcherPriority.Render, Draw);
    }

    private void Draw()
    {
        try
        {
            if (pending is null || users == 0) return;
            int w = pendingWidth, h = pendingHeight;
            var created = false;
            if (Bitmap is null || Bitmap.PixelWidth != w || Bitmap.PixelHeight != h)
            {
                Bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null);
                created = true;
            }
            Bitmap.WritePixels(new Int32Rect(0, 0, w, h), pending, w * 4, 0);
            if (created || Problem is not null) { Problem = null; Changed?.Invoke(); }
        }
        finally { Volatile.Write(ref busy, 0); }
    }
}

/// A camera's picture on a slide or screen: holds the feed open while it's on screen.
public sealed class CameraView : System.Windows.Controls.Grid
{
    private readonly MediaRef media;
    private readonly System.Windows.Controls.Image image;
    private readonly System.Windows.Controls.TextBlock note;
    private CameraFeed? feed;

    public CameraView(MediaRef m, Stretch stretch)
    {
        media = m;
        Background = Brushes.Black;
        image = new System.Windows.Controls.Image { Stretch = stretch };
        note = new System.Windows.Controls.TextBlock
        {
            Foreground = Brushes.Gray, FontSize = 40, Margin = new Thickness(40), TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Bottom, Text = "Camera: " + m.Name,
        };
        Children.Add(image);
        Children.Add(note);
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    private void Attach()
    {
        if (feed is not null) return;
        feed = CameraFeed.Open(media);
        feed.Changed += Refresh;
        Refresh();
    }

    private void Detach()
    {
        if (feed is null) return;
        feed.Changed -= Refresh;
        feed.Release();
        feed = null;
    }

    private void Refresh()
    {
        if (feed is null) return;
        image.Source = feed.Bitmap;
        note.Text = feed.Problem ?? (feed.Bitmap is null ? "Camera: starting…" : "");
        note.Visibility = note.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
