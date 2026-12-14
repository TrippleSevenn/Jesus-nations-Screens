using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using JesusNations.Screens.Core;

namespace JesusNations.Screens.Windows;

/// The shared NDI runtime, loaded when first needed. Only the runtime NDI installs for other apps to load is used
/// (found through NDI_RUNTIME_DIR_V6 or _V5, as docs.ndi.video "Dynamic Loading of NDI Libraries" describes), never a
/// copy inside one of NDI's own apps. Struct layouts follow the NDI SDK headers (Processing.NDI.*.h, versions 5 and 6),
/// as the Mac's bridge does.
public static class NdiLib
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Source { public IntPtr Name, Url; }

    [StructLayout(LayoutKind.Sequential)]
    private struct FindCreate { [MarshalAs(UnmanagedType.U1)] public bool ShowLocal; public IntPtr Groups, ExtraIps; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RecvCreate
    {
        public Source Source; public int ColorFormat, Bandwidth;
        [MarshalAs(UnmanagedType.U1)] public bool AllowFields;
        public IntPtr RecvName;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct VideoFrame
    {
        public int XRes, YRes; public uint FourCC; public int RateN, RateD; public float Aspect;
        public int FormatType; public long Timecode; public IntPtr Data; public int Stride; public IntPtr Metadata; public long Timestamp;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SendCreate
    {
        public IntPtr Name, Groups;
        [MarshalAs(UnmanagedType.U1)] public bool ClockVideo;
        [MarshalAs(UnmanagedType.U1)] public bool ClockAudio;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)] private delegate bool InitializeFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr FindCreateFn(ref FindCreate c);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.U1)] private delegate bool FindWaitFn(IntPtr f, uint ms);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr FindSourcesFn(IntPtr f, out uint n);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr RecvCreateFn(ref RecvCreate c);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int RecvCaptureFn(IntPtr r, ref VideoFrame v, IntPtr audio, IntPtr meta, uint ms);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RecvFreeFn(IntPtr r, ref VideoFrame v);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void DestroyFn(IntPtr h);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate IntPtr SendCreateFn(ref SendCreate c);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SendVideoFn(IntPtr s, ref VideoFrame v);

    private static readonly object gate = new();
    private static bool tried;
    private static string? loaded;
    private static FindCreateFn? findCreate;
    private static FindWaitFn? findWait;
    private static FindSourcesFn? findSources;
    private static RecvCreateFn? recvCreate;
    private static RecvCaptureFn? recvCapture;
    private static RecvFreeFn? recvFree;
    private static DestroyFn? recvDestroy, sendDestroy;
    private static SendCreateFn? sendCreate;
    private static SendVideoFn? sendVideo;
    private static IntPtr finder;

    /// One send at a time across every output, as on the Mac: a send is a few milliseconds.
    public static readonly object SendGate = new();

    public const string Missing = "NDI isn't installed on this PC. Install the free NDI Runtime (or NDI Tools) from ndi.video, then restart the app.";

    /// Where the runtime came from, or null when there is none on this PC.
    public static string? Runtime
    {
        get
        {
            lock (gate)
            {
                if (tried) return loaded;
                tried = true;
                var file = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "Processing.NDI.Lib.arm64.dll" : "Processing.NDI.Lib.x64.dll";
                foreach (var v in new[] { "NDI_RUNTIME_DIR_V6", "NDI_RUNTIME_DIR_V5" })
                {
                    if (Environment.GetEnvironmentVariable(v) is not { Length: > 0 } dir) continue;
                    var path = System.IO.Path.Combine(dir, file);
                    if (!NativeLibrary.TryLoad(path, out var lib)) continue;
                    try
                    {
                        T Fn<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(lib, name));
                        var init = Fn<InitializeFn>("NDIlib_initialize");
                        findCreate = Fn<FindCreateFn>("NDIlib_find_create_v2");
                        findWait = Fn<FindWaitFn>("NDIlib_find_wait_for_sources");
                        findSources = Fn<FindSourcesFn>("NDIlib_find_get_current_sources");
                        recvCreate = Fn<RecvCreateFn>("NDIlib_recv_create_v3");
                        recvCapture = Fn<RecvCaptureFn>("NDIlib_recv_capture_v2");
                        recvFree = Fn<RecvFreeFn>("NDIlib_recv_free_video_v2");
                        recvDestroy = Fn<DestroyFn>("NDIlib_recv_destroy");
                        sendCreate = Fn<SendCreateFn>("NDIlib_send_create");
                        sendVideo = Fn<SendVideoFn>("NDIlib_send_send_video_v2");
                        sendDestroy = Fn<DestroyFn>("NDIlib_send_destroy");
                        if (!init()) { NativeLibrary.Free(lib); continue; }   // an unsupported CPU
                        loaded = path;
                        break;
                    }
                    catch (EntryPointNotFoundException) { NativeLibrary.Free(lib); }
                }
                return loaded;
            }
        }
    }

    /// NDI sources seen on the network, waiting up to `waitMs` for new ones.
    public static List<string> Sources(int waitMs)
    {
        var names = new List<string>();
        if (Runtime is null) return names;
        lock (gate)
        {
            if (finder == IntPtr.Zero)
            {
                var fc = new FindCreate { ShowLocal = true };
                finder = findCreate!(ref fc);
            }
        }
        if (finder == IntPtr.Zero) return names;
        if (waitMs > 0) findWait!(finder, (uint)waitMs);
        var list = findSources!(finder, out var n);
        var size = Marshal.SizeOf<Source>();
        for (var i = 0; i < n; i++)
        {
            var s = Marshal.PtrToStructure<Source>(list + i * size);
            if (Marshal.PtrToStringUTF8(s.Name) is { Length: > 0 } name) names.Add(name);
        }
        return names;
    }

    public static IntPtr RecvOpen(string source)
    {
        if (Runtime is null) return IntPtr.Zero;
        var name = Marshal.StringToCoTaskMemUTF8(source);
        var me = Marshal.StringToCoTaskMemUTF8("Jesus Nations Screens");
        try
        {
            // Colour format 0 is BGRX or BGRA; bandwidth 100 is the highest.
            var rc = new RecvCreate { Source = new Source { Name = name }, ColorFormat = 0, Bandwidth = 100, AllowFields = false, RecvName = me };
            return recvCreate!(ref rc);
        }
        finally { Marshal.FreeCoTaskMem(name); Marshal.FreeCoTaskMem(me); }
    }

    /// Waits for the next video frame; true with the frame to read then free, false when none came.
    public static bool RecvFrame(IntPtr recv, int timeoutMs, out VideoFrame frame)
    {
        frame = default;
        return recv != IntPtr.Zero && recvCapture!(recv, ref frame, IntPtr.Zero, IntPtr.Zero, (uint)timeoutMs) == 1 && frame.Data != IntPtr.Zero;
    }

    public static void RecvFree(IntPtr recv, ref VideoFrame frame) => recvFree!(recv, ref frame);
    public static void RecvClose(IntPtr recv) { if (recv != IntPtr.Zero) recvDestroy?.Invoke(recv); }

    public static IntPtr SendOpen(string name)
    {
        if (Runtime is null) return IntPtr.Zero;
        var n = Marshal.StringToCoTaskMemUTF8(name);
        try
        {
            // Unclocked: each output already sends on its own timer, as on the Mac.
            var sc = new SendCreate { Name = n };
            return sendCreate!(ref sc);
        }
        finally { Marshal.FreeCoTaskMem(n); }
    }

    public static void Send(IntPtr send, IntPtr bgra, int width, int height, int stride)
    {
        if (send == IntPtr.Zero) return;
        var v = new VideoFrame
        {
            XRes = width, YRes = height, FourCC = 'B' | ('G' << 8) | ('R' << 16) | ((uint)'A' << 24),
            RateN = 30000, RateD = 1000, Aspect = (float)width / height,
            FormatType = 1,              // progressive
            Timecode = long.MaxValue,    // let NDI make one
            Data = bgra, Stride = stride,
        };
        lock (SendGate) sendVideo!(send, ref v);
    }

    public static void SendClose(IntPtr send) { if (send != IntPtr.Zero) sendDestroy?.Invoke(send); }
}

/// One NDI source received for the media layer, opened once however many screens show it, like a camera.
public sealed class NdiFeed
{
    private static readonly Dictionary<string, NdiFeed> feeds = new();
    private readonly string source;
    private readonly Dispatcher ui;
    private int users;
    private volatile bool running;
    private byte[]? pending;
    private int pendingWidth, pendingHeight, busy;

    public WriteableBitmap? Bitmap { get; private set; }
    public string? Problem { get; private set; }
    public event Action? Changed;

    private NdiFeed(string source, Dispatcher ui) { this.source = source; this.ui = ui; }

    public static NdiFeed Open(MediaRef m)
    {
        var source = NdiNames.Source(m);
        if (!feeds.TryGetValue(source, out var feed)) feeds[source] = feed = new NdiFeed(source, Application.Current.Dispatcher);
        if (feed.users++ == 0) feed.Start();
        return feed;
    }

    public void Release()
    {
        if (--users > 0) return;
        users = 0;
        feeds.Remove(source);
        running = false;
    }

    private void Start()
    {
        running = true;
        var thread = new Thread(Receive) { IsBackground = true, Name = "NDI in" };
        thread.Start();
    }

    /// Reads frames on its own thread; a frame that arrives while the last is still being drawn is skipped.
    private void Receive()
    {
        if (NdiLib.Runtime is null) { Fail(NdiLib.Missing); return; }
        var recv = NdiLib.RecvOpen(source);
        if (recv == IntPtr.Zero) { Fail("Couldn't connect to the NDI source " + NdiNames.Short(source) + "."); return; }
        try
        {
            while (running)
            {
                if (!NdiLib.RecvFrame(recv, 500, out var f)) continue;
                try
                {
                    if (Interlocked.Exchange(ref busy, 1) == 1) continue;
                    int w = f.XRes, h = f.YRes;
                    if (pending is null || pending.Length != w * h * 4) pending = new byte[w * h * 4];
                    for (var y = 0; y < h; y++) Marshal.Copy(f.Data + y * f.Stride, pending, y * w * 4, w * 4);
                    pendingWidth = w; pendingHeight = h;
                    ui.BeginInvoke(DispatcherPriority.Render, Draw);
                }
                finally { NdiLib.RecvFree(recv, ref f); }
            }
        }
        finally { NdiLib.RecvClose(recv); }
    }

    private void Fail(string why) => ui.BeginInvoke(() => { Problem = why; Changed?.Invoke(); });

    private void Draw()
    {
        try
        {
            if (pending is null || users == 0) return;
            int w = pendingWidth, h = pendingHeight;
            var created = false;
            if (Bitmap is null || Bitmap.PixelWidth != w || Bitmap.PixelHeight != h)
            {
                // BGRX and BGRA both arrive; the media layer is opaque, so the fourth byte isn't used.
                Bitmap = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
                created = true;
            }
            Bitmap.WritePixels(new Int32Rect(0, 0, w, h), pending, w * 4, 0);
            if (created) { Problem = null; Changed?.Invoke(); }
        }
        finally { Volatile.Write(ref busy, 0); }
    }
}

/// An NDI source's picture on a screen: holds the feed open while it's showing.
public sealed class NdiView : System.Windows.Controls.Grid
{
    private readonly MediaRef media;
    private readonly System.Windows.Controls.Image image;
    private readonly System.Windows.Controls.TextBlock note;
    private NdiFeed? feed;

    public NdiView(MediaRef m, Stretch stretch)
    {
        media = m;
        Background = Brushes.Black;
        image = new System.Windows.Controls.Image { Stretch = stretch };
        note = new System.Windows.Controls.TextBlock
        {
            Foreground = Brushes.Gray, FontSize = 40, Margin = new Thickness(40), TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Bottom, Text = "NDI: " + m.Name,
        };
        Children.Add(image);
        Children.Add(note);
        Loaded += (_, _) =>
        {
            if (feed is not null) return;
            feed = NdiFeed.Open(media);
            feed.Changed += Refresh;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            if (feed is null) return;
            feed.Changed -= Refresh;
            feed.Release();
            feed = null;
        };
    }

    private void Refresh()
    {
        if (feed is null) return;
        image.Source = feed.Bitmap;
        note.Text = feed.Problem ?? (feed.Bitmap is null ? "NDI: " + media.Name : "");
        note.Visibility = note.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}

/// Sends a screen over NDI: draws it at the screen's size 30 times a second and hands each frame to NDI on its own
/// thread. A still picture (stage between slides, a lower third) is sent once and then once a second, which keeps
/// receivers connected without compressing the same frame 30 times; video and transitions go at 30.
public sealed class NdiSender : IDisposable
{
    private readonly FrameworkElement view;
    private readonly int width, height;
    private readonly bool alpha;
    private readonly IntPtr handle;
    private readonly DispatcherTimer timer;
    private readonly RenderTargetBitmap target;
    private byte[] frame, last;
    private DateTime lastSent = DateTime.MinValue;
    private int busy;
    private bool closed;

    public bool Running => handle != IntPtr.Zero;

    public NdiSender(FrameworkElement view, string name, int width, int height, bool alpha)
    {
        this.view = view;
        this.width = width;
        this.height = height;
        this.alpha = alpha;
        frame = new byte[width * height * 4];
        last = new byte[width * height * 4];
        target = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        handle = NdiLib.SendOpen(name);
        timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(1.0 / 30) };
        timer.Tick += (_, _) => Tick();
        if (handle != IntPtr.Zero) timer.Start();
    }

    private void Tick()
    {
        if (closed || Volatile.Read(ref busy) == 1) return;
        target.Clear();
        target.Render(view);
        target.CopyPixels(frame, width * 4, 0);
        var now = DateTime.UtcNow;
        if (frame.AsSpan().SequenceEqual(last) && now - lastSent < TimeSpan.FromSeconds(1)) return;
        (frame, last) = (last, frame);
        lastSent = now;
        var send = last;
        Interlocked.Exchange(ref busy, 1);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try
            {
                var copy = send;
                if (alpha)
                {
                    // Unpremultiplied in a copy, so the comparison with the next frame still sees what WPF drew.
                    copy = (byte[])send.Clone();
                    NdiNames.Unpremultiply(copy);
                }
                var pin = GCHandle.Alloc(copy, GCHandleType.Pinned);
                try { if (!closed) NdiLib.Send(handle, pin.AddrOfPinnedObject(), width, height, width * 4); }
                finally { pin.Free(); }
            }
            catch { }
            finally { Volatile.Write(ref busy, 0); }
        });
    }

    public void Dispose()
    {
        if (closed) return;
        closed = true;
        timer.Stop();
        var h = handle;
        // Waits for a send in flight to finish before NDI lets go of the sender.
        ThreadPool.QueueUserWorkItem(_ => { lock (NdiLib.SendGate) NdiLib.SendClose(h); });
    }
}
