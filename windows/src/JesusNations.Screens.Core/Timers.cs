using System.Globalization;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

// Timers as the Mac app stores them in show.json ("timers", "serviceTimes"), and how a running one reads, worked out
// the same way the Mac does. Read only: timers are made on the Mac. Their cues (actions at a time) don't run here.

public enum TimerKind { Countdown, CountdownToTime, Elapsed, ToNextService }

public sealed class TimerDef
{
    public JsonObject Json { get; }
    public TimerDef(JsonObject json) => Json = json;

    public Guid Id => Json.Id("id") ?? Guid.Empty;
    public string Name => Json.Str("name", "Timer");
    public TimerKind Kind => Enum.TryParse<TimerKind>(Json.Str("kind"), ignoreCase: true, out var k) ? k : TimerKind.Countdown;
    /// Seconds, for a countdown.
    public double Duration => Json.Num("duration", 300);
    /// The time of day a countdown-to-time counts to, in this PC's time zone. The Mac writes the date ISO 8601.
    public TimeSpan TargetTimeOfDay =>
        DateTimeOffset.TryParse(Json.Str("target"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)
            ? d.ToLocalTime().TimeOfDay : TimeSpan.Zero;
    public bool AllowsOverrun => Json.Bool("allowsOverrun", true);
}

/// When the church meets: a weekday (1 Sunday ... 7 Saturday) and a time.
public sealed record ServiceTime(int Weekday, int Hour, int Minute)
{
    /// A service counted to stays the one counted to for this long after it starts, so a countdown cued a few minutes
    /// late still counts to it (and runs past zero) rather than jumping to the next.
    public static readonly TimeSpan Grace = TimeSpan.FromMinutes(20);

    public static ServiceTime From(JsonObject o) => new(
        (int)Math.Clamp(o.Num("weekday", 1), 1, 7), (int)Math.Clamp(o.Num("hour", 10), 0, 23), (int)Math.Clamp(o.Num("minute", 30), 0, 59));

    /// The start of the next service after `now` less the grace, or null with no service times.
    public static DateTime? Next(DateTime now, IEnumerable<ServiceTime> times)
    {
        var from = now - Grace;
        DateTime? best = null;
        foreach (var t in times)
        {
            for (var day = 0; day <= 7; day++)
            {
                var d = from.Date.AddDays(day);
                if ((int)d.DayOfWeek + 1 != t.Weekday) continue;
                var at = d.AddHours(t.Hour).AddMinutes(t.Minute);
                if (at <= from) continue;
                if (best is null || at < best) best = at;
                break;
            }
        }
        return best;
    }
}

/// A timer's run: whether it is going, when it last started, the seconds counted before that, and (for a countdown to
/// the next service) the service it picked when it started.
public sealed class TimerRun
{
    public bool Running { get; set; }
    public DateTime? StartedAt { get; set; }
    public double Banked { get; set; }
    public DateTime? Target { get; set; }
}

public static class Timers
{
    public static IReadOnlyList<TimerDef> All(ShowConfig show) =>
        show.Json.Arr("timers").Objects().Select(o => new TimerDef(o)).ToList();

    public static IReadOnlyList<ServiceTime> ServiceTimes(ShowConfig show) =>
        show.Json.Arr("serviceTimes").Objects().Select(ServiceTime.From).ToList();

    /// A timer by name (exact, then the start of a name) or id; with no name, the only timer there is.
    public static TimerDef? Find(ShowConfig show, string name)
    {
        var all = All(show);
        name = name.Trim();
        if (name.Length == 0) return all.Count == 1 ? all[0] : null;
        if (Guid.TryParse(name, out var id)) return all.FirstOrDefault(t => t.Id == id);
        return all.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(t => t.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase));
    }

    /// The readout, as the Mac shows it: m:ss, or h:mm:ss from an hour, with a minus past zero.
    public static string Format(double seconds)
    {
        var neg = seconds < 0;
        var t = (long)Math.Floor(Math.Abs(seconds));
        long h = t / 3600, m = t % 3600 / 60, s = t % 60;
        var body = h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
        return neg ? "-" + body : body;
    }

    /// A timer's value at a moment: seconds left for countdowns (below zero once past, if it may overrun), seconds
    /// counted for an elapsed timer.
    public static double Value(TimerDef def, TimerRun? run, DateTime now, IEnumerable<ServiceTime> serviceTimes)
    {
        run ??= new TimerRun();
        var counted = run.Banked;
        if (run.Running && run.StartedAt is { } s) counted += (now - s).TotalSeconds;
        double left;
        switch (def.Kind)
        {
            case TimerKind.Elapsed:
                return counted;
            case TimerKind.Countdown:
                left = def.Duration - counted;
                break;
            case TimerKind.CountdownToTime:
                // The next time it reads that time of day after twelve hours ago: up to twelve hours past still counts.
                var from = now.AddHours(-12);
                var target = from.Date + def.TargetTimeOfDay;
                if (target <= from) target = target.AddDays(1);
                left = (target - now).TotalSeconds;
                break;
            default:
                if ((run.Target ?? ServiceTime.Next(now, serviceTimes)) is not { } service) return 0;
                left = (service - now).TotalSeconds;
                break;
        }
        return def.AllowsOverrun ? left : Math.Max(0, left);
    }
}
