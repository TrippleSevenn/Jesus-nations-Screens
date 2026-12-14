using System.Text;
using System.Text.Json.Nodes;

namespace JesusNations.Screens.Core;

public sealed record HttpRequest(string Method, string Path, IReadOnlyDictionary<string, string> Query,
    IReadOnlyDictionary<string, string> Headers, byte[] Body)
{
    /// The sender's address, filled in by the server.
    public string Peer { get; init; } = "";
    public string BodyText => Encoding.UTF8.GetString(Body);

    public enum Parse { Incomplete, Bad, Complete }

    public const int MaxRequest = 1_048_576;

    /// One request from the bytes read so far: incomplete until the head and the whole body are in.
    public static (Parse, HttpRequest?) Read(byte[] buf, int count)
    {
        var sep = IndexOf(buf, count, "\r\n\r\n"u8);
        if (sep < 0) return (Parse.Incomplete, null);
        var head = Encoding.UTF8.GetString(buf, 0, sep);
        var lines = head.Split("\r\n");
        var requestLine = lines[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (requestLine.Length < 2) return (Parse.Bad, null);
        var headers = new Dictionary<string, string>();
        foreach (var l in lines.Skip(1))
        {
            var colon = l.IndexOf(':');
            if (colon < 0) continue;
            headers[l[..colon].Trim().ToLowerInvariant()] = l[(colon + 1)..].Trim();
        }
        var length = headers.TryGetValue("content-length", out var cl) && int.TryParse(cl, out var n) ? n : 0;
        if (length < 0 || length > MaxRequest) return (Parse.Bad, null);
        var bodyStart = sep + 4;
        if (count - bodyStart < length) return (Parse.Incomplete, null);
        var body = buf[bodyStart..(bodyStart + length)];

        var target = requestLine[1];
        var path = target;
        var query = new Dictionary<string, string>();
        var q = target.IndexOf('?');
        if (q >= 0)
        {
            path = target[..q];
            foreach (var pair in target[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = pair.Split('=', 2);
                var k = Decode(kv[0]);
                if (string.IsNullOrEmpty(k)) continue;
                query[k] = kv.Length > 1 ? Decode(kv[1]) ?? kv[1] : "";
            }
        }
        try { path = Uri.UnescapeDataString(path); } catch (UriFormatException) { }
        return (Parse.Complete, new HttpRequest(requestLine[0].ToUpperInvariant(), path, query, headers, body));
    }

    private static string? Decode(string s)
    {
        try { return Uri.UnescapeDataString(s.Replace('+', ' ')); } catch (UriFormatException) { return null; }
    }

    private static int IndexOf(byte[] buf, int count, ReadOnlySpan<byte> pattern) => buf.AsSpan(0, count).IndexOf(pattern);
}

public sealed record HttpResponse(int Status, string ContentType, byte[] Body)
{
    public static HttpResponse Json(JsonNode node, int status = 200) =>
        new(status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(node.ToJsonString()));

    public static HttpResponse Error(int status, string message) =>
        Json(new JsonObject { ["ok"] = false, ["error"] = message }, status);

    public static string Reason(int status) => status switch
    {
        200 => "OK", 204 => "No Content", 400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not Found",
        405 => "Method Not Allowed", 413 => "Payload Too Large", 429 => "Too Many Requests", _ => "Error",
    };

    public byte[] Encoded()
    {
        var head = $"HTTP/1.1 {Status} {Reason(Status)}\r\nContent-Type: {ContentType}\r\nContent-Length: {Body.Length}\r\n" +
                   "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
        return Encoding.ASCII.GetBytes(head).Concat(Body).ToArray();
    }
}

/// Slows down guessing the remote password: five wrong ones from an address within a minute lock that address out
/// for a minute. Other addresses are unaffected.
public sealed class PasswordGuard
{
    public const int Limit = 5;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1), Lockout = TimeSpan.FromMinutes(1);
    private readonly Dictionary<string, List<DateTime>> misses = new();
    private readonly Dictionary<string, DateTime> lockedUntil = new();

    public bool IsLockedOut(string peer, DateTime now)
    {
        var key = NetAccess.Normal(peer);
        if (!lockedUntil.TryGetValue(key, out var until)) return false;
        if (until > now) return true;
        lockedUntil.Remove(key);
        return false;
    }

    public void Failed(string peer, DateTime now)
    {
        var key = NetAccess.Normal(peer);
        var recent = (misses.TryGetValue(key, out var m) ? m : new()).Where(t => now - t < Window).ToList();
        recent.Add(now);
        if (recent.Count >= Limit) { lockedUntil[key] = now + Lockout; misses.Remove(key); }
        else misses[key] = recent;
        if (misses.Count > 256)
            foreach (var k in misses.Where(kv => kv.Value.All(t => now - t >= Window)).Select(kv => kv.Key).ToList()) misses.Remove(k);
    }

    public void Succeeded(string peer) => misses.Remove(NetAccess.Normal(peer));
}

/// The web remote's API, answering the same requests as the Mac's: what is live, the presentations, services, looks
/// and macros, a catalog for controllers, text commands and slide triggers. A web page from another site can never
/// drive it, and another computer needs the remote password.
public sealed class RemoteApi
{
    private readonly Library lib;
    private readonly Live live;
    private readonly ControlHub hub;
    public PasswordGuard Guard { get; } = new();
    public Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;
    /// This PC's name, as a browser may type it (a Host header of "<name>" or "<name>.local" is allowed).
    public string MachineName { get; set; } = Environment.MachineName;

    public RemoteApi(Library library, Live live, ControlHub hub)
    {
        lib = library;
        this.live = live;
        this.hub = hub;
    }

    public HttpResponse Respond(HttpRequest req)
    {
        var path = req.Path;
        while (path.Length > 1 && path.EndsWith('/')) path = path[..^1];

        if (path is "/" or "/index.html" or "/remote")
        {
            if (req.Method is not ("GET" or "HEAD")) return HttpResponse.Error(405, "method not allowed");
            return new HttpResponse(200, "text/html; charset=utf-8", Encoding.UTF8.GetBytes(RemotePage.Html));
        }
        if (!path.StartsWith("/api/", StringComparison.Ordinal)) return HttpResponse.Error(404, "not found");

        if (BrowserRefusal(req) is { } refusal) return refusal;
        // From another computer the password is required (in a header, never the address); from this PC only when set.
        var password = lib.Show.Control.RemotePassword;
        var fromHere = NetAccess.IsLoopback(req.Peer);
        if (!fromHere && password.Length == 0)
            return HttpResponse.Error(401, "set a remote password in Network control to use the remote from another computer");
        if (password.Length > 0)
        {
            if (Guard.IsLockedOut(req.Peer, Now())) return HttpResponse.Error(429, "too many wrong passwords; try again in a minute");
            var given = req.Headers.TryGetValue("x-password", out var g) ? g : "";
            if (!ConstantTimeEqual(given, password))
            {
                // Only a wrong password counts; asking without one is how the remote learns it needs one.
                if (given.Length > 0) Guard.Failed(req.Peer, Now());
                return HttpResponse.Error(401, "password required");
            }
            Guard.Succeeded(req.Peer);
        }

        switch (req.Method, path)
        {
            case ("GET", "/api/status"): return HttpResponse.Json(Status());
            case ("GET", "/api/presentations"):
                return HttpResponse.Json(new JsonArray(lib.Presentations.Select(p => (JsonNode?)new JsonObject
                {
                    ["id"] = Json.IdString(p.Id), ["name"] = p.Name, ["kind"] = KindName(p), ["slideCount"] = p.Ordered(p.ArrangementId).Count,
                }).ToArray()));
            case ("GET", "/api/presentation"):
                var id = req.Query.TryGetValue("id", out var qs) && Guid.TryParse(qs, out var qg) ? qg : live.PresentationId;
                return lib.Presentation(id) is { } shown ? HttpResponse.Json(PresentationJson(shown)) : HttpResponse.Error(404, "no such presentation");
            case ("GET", "/api/playlists"):
                return HttpResponse.Json(new JsonArray(Numbered().Select((pl, i) =>
                {
                    var o = PlaylistJson(pl);
                    o["number"] = i + 1;
                    return (JsonNode?)o;
                }).ToArray()));
            case ("GET", "/api/looks"):
                var current = Looks.Current(lib.Show)?.Id;
                return HttpResponse.Json(new JsonArray(Looks.All(lib.Show).Select(l => (JsonNode?)new JsonObject
                {
                    ["id"] = Json.IdString(l.Id), ["name"] = l.Name, ["active"] = l.Id == current,
                }).ToArray()));
            case ("GET", "/api/macros"):
                return HttpResponse.Json(new JsonArray(Macro.All(lib.Show).Select(m => (JsonNode?)new JsonObject
                {
                    ["id"] = Json.IdString(m.Id), ["name"] = m.Name, ["color"] = m.Color.Hex,
                }).ToArray()));
            case ("GET", "/api/catalog"): return HttpResponse.Json(Catalog());
            case ("GET" or "POST", "/api/command"):
                var text = req.Query.TryGetValue("c", out var c) ? c : req.Query.TryGetValue("command", out var c2) ? c2 : "";
                if (text.Length == 0 && req.Method == "POST") text = req.BodyText;
                var lines = ControlHub.Lines(text);
                if (lines.Count == 0) return HttpResponse.Error(400, "no command");
                var ok = true;
                foreach (var l in lines) ok = hub.RunText(l, "HTTP") && ok;
                return ok ? HttpResponse.Json(new JsonObject { ["ok"] = true }) : HttpResponse.Error(400, "unknown command");
            case ("GET" or "POST", "/api/trigger"):
                if (!req.Query.TryGetValue("presentation", out var ps) || !Guid.TryParse(ps, out var pid) || lib.Presentation(pid) is not { } p)
                    return HttpResponse.Error(404, "no such presentation");
                var n = req.Query.TryGetValue("slide", out var sn) && int.TryParse(sn, out var sv) ? sv : 1;
                if (n < 1 || n > p.Ordered(p.ArrangementId).Count) return HttpResponse.Error(400, "no such slide");
                hub.Perform(new LiveAction("triggerSlide", new JsonObject { ["presentation"] = Json.IdString(pid), ["index"] = n - 1 }), "HTTP");
                return HttpResponse.Json(new JsonObject { ["ok"] = true });
            default:
                return HttpResponse.Error(404, "not found");
        }
    }

    /// Refuses what only a web browser on another site would send, without getting in the way of controllers
    /// (Companion, Stream Deck, scripts), which send none of these: a Host that isn't an address, localhost or this
    /// PC's name (DNS rebinding); an Origin from another site; Sec-Fetch-Site cross-site or same-site.
    public HttpResponse? BrowserRefusal(HttpRequest req)
    {
        var hostHeader = (req.Headers.TryGetValue("host", out var hh) ? hh : "").ToLowerInvariant();
        var host = HostName(hostHeader);
        if (host.Length > 0 && !IsAddressOrLocalName(host)) return HttpResponse.Error(403, "unexpected host");
        if (req.Headers.TryGetValue("origin", out var origin))
        {
            var o = origin.ToLowerInvariant();
            if (o == "null") return HttpResponse.Error(403, "cross-site request refused");
            var at = o.IndexOf("://", StringComparison.Ordinal);
            if ((at >= 0 ? o[(at + 3)..] : o) != hostHeader) return HttpResponse.Error(403, "cross-site request refused");
        }
        if (req.Headers.TryGetValue("sec-fetch-site", out var site) && site.ToLowerInvariant() is "cross-site" or "same-site")
            return HttpResponse.Error(403, "cross-site request refused");
        return null;
    }

    public static string HostName(string hostHeader)
    {
        if (hostHeader.StartsWith('['))
        {
            var end = hostHeader.IndexOf(']');
            return end > 0 ? hostHeader[1..end] : hostHeader[1..];
        }
        var colon = hostHeader.LastIndexOf(':');
        return colon >= 0 && hostHeader.Count(ch => ch == ':') == 1 ? hostHeader[..colon] : hostHeader;
    }

    public bool IsAddressOrLocalName(string h)
    {
        if (h == "localhost" || h.EndsWith(".local", StringComparison.Ordinal)) return true;
        if (h.Contains(':')) return true;
        var parts = h.Split('.');
        if (parts.Length == 4 && parts.All(x => byte.TryParse(x, out _))) return true;
        var mine = MachineName.ToLowerInvariant().Replace(' ', '-');
        return mine.Length > 0 && (h == mine || h == mine + ".local" || h == mine + ".lan" || h == mine + ".home");
    }

    public static bool ConstantTimeEqual(string a, string b)
    {
        var x = Encoding.UTF8.GetBytes(a);
        var y = Encoding.UTF8.GetBytes(b);
        var diff = x.Length == y.Length ? 0 : 1;
        for (var i = 0; i < Math.Max(x.Length, y.Length); i++) diff |= (i < x.Length ? x[i] : 0) ^ (i < y.Length ? y[i] : 0);
        return diff == 0;
    }

    // MARK: What it reports

    /// Services numbered as the Mac numbers them: the newest is 1.
    private IReadOnlyList<Playlist> Numbered() => lib.Show.Playlists.Reverse().ToList();

    private static string KindName(Presentation p) => p.Json.Str("kind", "song");

    private static double Modified(Presentation p) =>
        DateTimeOffset.TryParse(p.Json.Str("modified", ""), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal, out var d) ? d.ToUnixTimeMilliseconds() / 1000.0 : 0;

    public JsonObject Status()
    {
        var p = live.Slide is not null ? live.Presentation : null;
        var order = live.Order;
        var cur = live.Slide is not null && live.Index >= 0 && live.Index < order.Count ? order[live.Index] : null;
        var next = live.Next;
        var shown = p ?? live.Presentation;
        var look = Looks.Current(lib.Show);
        var now = DateTime.Now;
        var d = new JsonObject
        {
            ["presentation"] = p?.Name ?? "",
            ["presentationID"] = p is null ? "" : Json.IdString(p.Id),
            ["focusPresentationID"] = live.PresentationId is { } f ? Json.IdString(f) : "",
            ["shownPresentationID"] = shown is null ? "" : Json.IdString(shown.Id),
            ["shownModified"] = shown is null ? 0 : Modified(shown),
            ["slideIndex"] = live.Slide is null ? -1 : live.Index,
            ["slideNumber"] = live.Slide is null ? 0 : live.Index + 1,
            ["slideCount"] = p is null ? 0 : order.Count,
            ["current"] = cur?.Slide.PlainText ?? live.Slide?.PlainText ?? "",
            ["next"] = next?.Slide.PlainText ?? "",
            ["group"] = cur?.Group.Name ?? "",
            ["groupColor"] = cur?.Group.Color.Hex ?? "",
            ["nextGroup"] = next?.Group.Name ?? "",
            ["notes"] = cur?.Slide.Notes ?? "",
            ["look"] = look?.Name ?? "",
            ["lookID"] = look is null ? "" : Json.IdString(look.Id),
            ["stageMessage"] = live.StageMessage ?? "",
            ["message"] = live.Message?.Text ?? "",
            ["logo"] = live.Logo,
            ["announcement"] = "",
            ["media"] = live.Media?.Name ?? "",
            ["props"] = new JsonArray(live.PropsShown.Select(x => (JsonNode?)x.Name).ToArray()),
            ["playback"] = new JsonObject { ["connected"] = false, ["playing"] = false, ["position"] = 0 },
            ["timers"] = new JsonArray(Timers.All(lib.Show).Select(t =>
            {
                var v = live.TimerValue(t.Id, now);
                return (JsonNode?)new JsonObject
                {
                    ["id"] = Json.IdString(t.Id), ["name"] = t.Name, ["value"] = Timers.Format(v), ["seconds"] = v,
                    ["running"] = live.TimerRunFor(t.Id)?.Running ?? false,
                };
            }).ToArray()),
        };
        if (live.Audio.Playing is { } music) d["music"] = music.Name;
        if (live.Playlist is { } pl)
        {
            d["playlist"] = pl.Name;
            d["playlistID"] = Json.IdString(pl.Id);
            d["itemIndex"] = live.ItemIndex;
        }
        return d;
    }

    private static JsonObject PresentationJson(Presentation p)
    {
        var ordered = p.Ordered(p.ArrangementId);
        var slides = new JsonArray(ordered.Select(s => (JsonNode?)new JsonObject
        {
            ["index"] = s.Index, ["number"] = s.Index + 1, ["group"] = s.Group.Name, ["color"] = s.Group.Color.Hex,
            ["label"] = s.Slide.Label, ["text"] = s.Slide.PlainText, ["enabled"] = s.Slide.Enabled,
        }).ToArray());
        var seen = new HashSet<Guid>();
        var groups = new JsonArray();
        foreach (var s in ordered)
            if (seen.Add(s.Group.Id))
                groups.Add(new JsonObject { ["id"] = Json.IdString(s.Group.Id), ["name"] = s.Group.Name, ["color"] = s.Group.Color.Hex });
        var o = new JsonObject
        {
            ["id"] = Json.IdString(p.Id), ["name"] = p.Name, ["kind"] = KindName(p), ["modified"] = Modified(p),
            ["groups"] = groups, ["slides"] = slides,
        };
        if (Chords.PlayKey(p) is { } key) o["key"] = key;
        return o;
    }

    private JsonObject PlaylistJson(Playlist pl)
    {
        var items = new JsonArray();
        var list = pl.Items;
        for (var i = 0; i < list.Count; i++)
        {
            var item = list[i];
            var d = new JsonObject { ["index"] = i, ["number"] = i + 1, ["id"] = Json.IdString(item.Id) };
            switch (item.Kind)
            {
                case PlaylistItemKind.Presentation:
                    d["kind"] = "presentation";
                    d["presentationID"] = item.PresentationId is { } ip ? Json.IdString(ip) : "";
                    d["name"] = lib.Presentation(item.PresentationId)?.Name ?? "Missing presentation";
                    break;
                case PlaylistItemKind.Header: d["kind"] = "header"; d["name"] = (item.Text ?? ""); break;
                case PlaylistItemKind.Placeholder: d["kind"] = "placeholder"; d["name"] = (item.Text ?? ""); break;
                case PlaylistItemKind.Media: d["kind"] = "media"; d["name"] = item.Media?.Name ?? ""; break;
                default: continue;
            }
            items.Add(d);
        }
        return new JsonObject { ["id"] = Json.IdString(pl.Id), ["name"] = pl.Name, ["items"] = items };
    }

    /// Everything a controller lists to pick from, in one call: names first (commands find things by name), ids
    /// alongside.
    public JsonObject Catalog()
    {
        var show = lib.Show;
        JsonArray Named<T>(IEnumerable<T> list, Func<T, string> name, Func<T, Guid> id) =>
            new(list.Select(x => (JsonNode?)new JsonObject { ["id"] = Json.IdString(id(x)), ["name"] = name(x) }).ToArray());
        JsonArray Slides(Presentation p) => new(p.Ordered(p.ArrangementId).Select(ps => (JsonNode?)new JsonObject
        {
            ["number"] = ps.Index + 1, ["group"] = ps.Group.Name, ["label"] = ps.Slide.Label,
            ["text"] = ps.Slide.PlainText.Split('\n').FirstOrDefault() ?? "",
        }).ToArray());
        return new JsonObject
        {
            ["app"] = "Jesus Nations Screens",
            ["looks"] = Named(Looks.All(show), l => l.Name, l => l.Id),
            ["macros"] = Named(Macro.All(show), m => m.Name, m => m.Id),
            ["overlays"] = Named(Prop.All(show), p => p.Name, p => p.Id),
            ["messages"] = new JsonArray(MessageDef.All(show).Select(m => (JsonNode?)new JsonObject
            {
                ["id"] = Json.IdString(m.Id), ["name"] = m.Name,
                ["tokens"] = new JsonArray(m.Fields.Select(f => (JsonNode?)f.Name).ToArray()),
            }).ToArray()),
            ["timers"] = Named(Timers.All(show), t => t.Name, t => t.Id),
            ["media"] = Named(show.MediaBin, m => m.Name, m => m.Id),
            ["audioPlaylists"] = new JsonArray(show.AudioPlaylists.Select(a => (JsonNode?)new JsonObject
            {
                ["id"] = Json.IdString(a.Id), ["name"] = a.Name, ["tracks"] = new JsonArray(a.Tracks.Select(t => (JsonNode?)t.Name).ToArray()),
            }).ToArray()),
            ["playlists"] = new JsonArray(Numbered().Select((pl, n) =>
            {
                var items = pl.Items.Select((item, i) =>
                {
                    var d = new JsonObject { ["number"] = i + 1 };
                    switch (item.Kind)
                    {
                        case PlaylistItemKind.Presentation:
                            d["kind"] = "presentation";
                            if (lib.Presentation(item.PresentationId) is { } ip) { d["name"] = ip.Name; d["slides"] = Slides(ip); }
                            break;
                        case PlaylistItemKind.Header: d["kind"] = "header"; d["name"] = (item.Text ?? ""); break;
                        case PlaylistItemKind.Placeholder: d["kind"] = "placeholder"; d["name"] = (item.Text ?? ""); break;
                        case PlaylistItemKind.Media: d["kind"] = "media"; d["name"] = item.Media?.Name ?? ""; break;
                    }
                    return (JsonNode?)d;
                }).ToArray();
                return (JsonNode?)new JsonObject { ["id"] = Json.IdString(pl.Id), ["name"] = pl.Name, ["number"] = n + 1, ["items"] = new JsonArray(items) };
            }).ToArray()),
            ["presentations"] = new JsonArray(lib.Presentations.Select(p => (JsonNode?)new JsonObject
            {
                ["id"] = Json.IdString(p.Id), ["name"] = p.Name, ["kind"] = KindName(p), ["slides"] = Slides(p),
            }).ToArray()),
        };
    }
}
