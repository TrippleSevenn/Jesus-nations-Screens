using System.Diagnostics;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

/// Who has a library open, in &lt;root&gt;/.cuescreens-open: {"host", "pid", "at" (seconds since 1970)}, refreshed every
/// minute. The Mac app writes and honours the same file, so a Mac and a PC sharing a library warn each other.
public static class LibraryLock
{
    public const string FileName = ".cuescreens-open";

    public sealed record Holder(string Host, int Pid, DateTimeOffset At);

    public static string ThisHost => Environment.MachineName;

    public static Holder? Read(string root)
    {
        try
        {
            var o = Json.ParseObject(File.ReadAllText(Path.Combine(root, FileName)));
            if (o.Str("host") is not { } h || o.Num("pid") is not { } pid || o.Num("at") is not { } at) return null;
            return new Holder(h, (int)pid, DateTimeOffset.FromUnixTimeMilliseconds((long)(at * 1000)));
        }
        catch { return null; }
    }

    /// Someone else has it open now: another computer that refreshed the file in the last three minutes, or another
    /// running copy on this one.
    public static Holder? OtherHolder(string root)
    {
        var h = Read(root);
        if (h is null) return null;
        if (h.Host.Equals(ThisHost, StringComparison.OrdinalIgnoreCase))
            return h.Pid != Environment.ProcessId && IsRunning(h.Pid) ? h : null;
        return DateTimeOffset.UtcNow - h.At < TimeSpan.FromMinutes(3) ? h : null;
    }

    public static void Touch(string root)
    {
        try
        {
            var o = new JsonObject
            {
                ["host"] = ThisHost,
                ["pid"] = Environment.ProcessId,
                ["at"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0,
            };
            File.WriteAllText(Path.Combine(root, FileName), o.ToJsonString());
        }
        catch { }
    }

    /// Lets go when this copy holds it, so the next computer isn't warned for three minutes.
    public static void Release(string root)
    {
        var h = Read(root);
        if (h is not null && h.Host.Equals(ThisHost, StringComparison.OrdinalIgnoreCase) && h.Pid == Environment.ProcessId)
            try { File.Delete(Path.Combine(root, FileName)); } catch { }
    }

    private static bool IsRunning(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }
}
