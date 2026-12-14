using System.Globalization;
using System.Text.RegularExpressions;

namespace JesusNations.Screens.Core;

/// Live words inside any text, as the Mac app writes them: {time}, {time:seconds}, {date}, {day}, {timer:Name}.
/// Message templates use braces for the operator's own fields too; those are any name that isn't one of these.
public static class TextTokens
{
    public static readonly string[] Names = ["time", "time:seconds", "date", "day"];
    private static readonly Regex Token = new(@"\{([^}]+)\}", RegexOptions.Compiled);

    public static bool IsLive(string token)
    {
        var t = token.ToLowerInvariant();
        return Names.Contains(t) || t.StartsWith("timer:", StringComparison.Ordinal);
    }

    /// Whether the words change on their own, once a second.
    public static bool Ticks(string s) => s.Contains('{') && Token.Matches(s).Any(m => IsLive(m.Groups[1].Value));

    public static string Fill(string s, DateTime now, ShowConfig show, Live live)
    {
        if (!s.Contains('{')) return s;
        return Token.Replace(s, m =>
        {
            var tok = m.Groups[1].Value;
            switch (tok.ToLowerInvariant())
            {
                case "time": return now.ToString("h:mm", CultureInfo.CurrentCulture);
                case "time:seconds": return now.ToString("h:mm:ss", CultureInfo.CurrentCulture);
                case "date": return now.ToString("dddd, MMMM d", CultureInfo.CurrentCulture);
                case "day": return now.ToString("dddd", CultureInfo.CurrentCulture);
            }
            if (!tok.StartsWith("timer:", StringComparison.OrdinalIgnoreCase)) return m.Value;
            var name = tok["timer:".Length..].Trim();
            var def = Timers.All(show).FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
            return def is null ? "--:--" : Timers.Format(live.TimerValue(def, now));
        });
    }
}
