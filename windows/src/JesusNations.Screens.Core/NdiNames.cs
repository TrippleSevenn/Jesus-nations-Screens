namespace JesusNations.Screens.Core;

/// NDI names and pixel handling shared by the Windows NDI input and output, kept here so they can be tested
/// without the NDI runtime. The Mac stores an NDI source as "ndi:<full source name>"; NDI names are the same on
/// every computer on the network, so a library made on either app finds the same source.
public static class NdiNames
{
    public const string Prefix = "ndi:";

    /// Every NDI output's source name starts with the app's name, as on the Mac: "Jesus Nations Screens Front".
    public const string OutputPrefix = "Jesus Nations Screens ";

    /// The per-computer output choices that send a screen over NDI.
    public const string Target = "ndi", TargetAlpha = "ndi-alpha";

    public static bool IsTarget(string target) => target is Target or TargetAlpha;

    public static MediaRef Ref(string source)
    {
        var m = MediaRef.Make(Prefix + source, MediaKind.Ndi);
        m.Json["muted"] = true;
        return m;
    }

    public static string Source(MediaRef m) => m.Path.StartsWith(Prefix, StringComparison.Ordinal) ? m.Path[Prefix.Length..] : m.Path;

    /// "STUDIO-PC (Program Out)" reads as "Program Out · studio-pc": the source first, the machine after.
    public static string Short(string full)
    {
        var open = full.IndexOf('(');
        if (open < 0 || !full.EndsWith(')')) return full;
        var host = full[..open].Trim().ToLowerInvariant().Replace(".localdomain", "").Replace(".local", "");
        return full[(open + 1)..^1] + " · " + host;
    }

    /// The source name a screen sends as.
    public static string OutputName(ScreenConfig s) => OutputPrefix + s.Name;

    /// WPF draws premultiplied BGRA; NDI's BGRA carries straight alpha. Only part-transparent pixels change, so an
    /// opaque screen costs one pass that writes nothing.
    public static void Unpremultiply(Span<byte> bgra)
    {
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            var a = bgra[i + 3];
            if (a is 0 or 255) continue;
            bgra[i] = (byte)Math.Min(255, bgra[i] * 255 / a);
            bgra[i + 1] = (byte)Math.Min(255, bgra[i + 1] * 255 / a);
            bgra[i + 2] = (byte)Math.Min(255, bgra[i + 2] * 255 / a);
        }
    }
}
