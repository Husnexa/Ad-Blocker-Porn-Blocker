using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AdBlocker.Core;
using Microsoft.AspNetCore.Http;

namespace AdBlocker.Pages;

/// <summary>
/// X and Tumblr send their posts as lists in which they mark adult ones themselves. The pictures and videos of marked posts are
/// remembered while such a list passes, and a cover is given in their place. A post without a mark is also covered if its account
/// is marked, or if its tags, its links or the words about its account say it. The lists themselves pass unchanged, and nothing is kept on disk.
/// </summary>
public sealed partial class AdultPosts
{
    public const int LargestList = 24 * 1024 * 1024;
    private const int Most = 20_000;
    private readonly HashSet<string> _marked = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = new();

    private static bool Is(string host, string site) => host == site || host.EndsWith("." + site, StringComparison.Ordinal);

    /// <summary>Pictures and videos of X, and pictures of Facebook, Instagram and the picture search of Google. They are opened only while adult posts are covered; otherwise the direct way is the fastest.</summary>
    public static bool IsOnlyMedia(string host) => host is "pbs.twimg.com" or "video.twimg.com"
        || (host.StartsWith("scontent", StringComparison.Ordinal) && (Is(host, "fbcdn.net") || Is(host, "cdninstagram.com")))
        || (host.StartsWith("encrypted-tbn", StringComparison.Ordinal) && Is(host, "gstatic.com"));
    /// <summary>Where everybody can post pictures, and picture search.</summary>
    public static bool IsPostedByAnyone(string host) => Open.Any(o => Is(host, o)) || IsOnlyMedia(host);
    private static readonly string[] Open = ["x.com", "twitter.com", "twimg.com", "reddit.com", "redd.it", "redditmedia.com", "redditstatic.com", "tumblr.com", "facebook.com",
        "instagram.com", "pinterest.com", "pinimg.com", "imgur.com", "tiktok.com", "threads.net", "threads.com", "bsky.app", "flickr.com", "staticflickr.com", "vk.com", "bing.com", "bing.net", "duckduckgo.com"];

    /// <summary>The same in the language of the proxy file.</summary>
    public const string OnlyMediaRule = """/^(scontent[^.]*\..*(fbcdn\.net|cdninstagram\.com)|encrypted-tbn[0-9]*\.gstatic\.com)$/""";

    /// <summary>A picture that was found to be adult by looking at it. If it belongs to a video of X, the video is covered too.</summary>
    public void Mark(string host, string path)
    {
        if (host != "pbs.twimg.com") return;
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2 && parts[0] is "ext_tw_video_thumb" or "amplify_video_thumb" or "tweet_video_thumb") Remember($"{parts[0][..^6]}/{NoEnding(parts[1])}");
    }

    /// <summary>Answers with posts in them. The page of Tumblr brings its first posts along.</summary>
    public static bool Lists(string host, string path, bool isPage) => isPage
        ? Is(host, "tumblr.com")
        : host is "api.x.com" or "api.twitter.com" or "api.tumblr.com" or "cdn.syndication.twimg.com"
            || (host is "x.com" or "twitter.com" or "mobile.x.com" or "mobile.twitter.com" && path.StartsWith("/i/api/", StringComparison.Ordinal))
            || (host is "www.tumblr.com" or "tumblr.com" && path.StartsWith("/api/", StringComparison.Ordinal));

    public void Learn(ReadOnlyMemory<byte> text, bool isPage)
    {
        // Most lists have no mark at all, and then there is nothing to read.
        if (!HasMark(text.Span)) return;
        if (!isPage) { Read(text); return; }
        foreach (Match script in Json().Matches(Encoding.UTF8.GetString(text.Span))) Read(Encoding.UTF8.GetBytes(script.Groups[1].Value));
    }

    private static bool HasMark(ReadOnlySpan<byte> text) =>
        text.IndexOf("possibly_sensitive\""u8) >= 0 || text.IndexOf("sensitive_media_warning"u8) >= 0 || text.IndexOf("ommunityLabel"u8) >= 0
        || text.IndexOf("ommunity_label"u8) >= 0 || text.IndexOf("is_nsfw"u8) >= 0 || text.IndexOf("isNsfw"u8) >= 0
        || text.IndexOf("\"tags\""u8) >= 0;

    private void Read(ReadOnlyMemory<byte> json)
    {
        try
        {
            using var list = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 256 });
            Walk(list.RootElement);
        }
        catch (JsonException) { } // something else, or a form not known here
    }

    private void Walk(JsonElement at)
    {
        if (at.ValueKind == JsonValueKind.Array) foreach (var one in at.EnumerateArray()) Walk(one);
        if (at.ValueKind != JsonValueKind.Object) return;

        if (at.TryGetProperty("possibly_sensitive", out var sensitive) && sensitive.ValueKind == JsonValueKind.True) TakeMedia(at);
        if (Warns(at) == true) Take(at);
        if (at.TryGetProperty("legacy", out var post) && post.ValueKind == JsonValueKind.Object && post.TryGetProperty("full_text", out _) && (SaysAdult(post) || IsAdultAccount(at)))
        {
            TakeMedia(post);
            if (at.TryGetProperty("card", out var shown)) Take(shown);
        }
        // The picture of a link lies beside the words of a post.
        if (at.TryGetProperty("card", out var card) && at.TryGetProperty("legacy", out var words) && words.ValueKind == JsonValueKind.Object
            && words.TryGetProperty("possibly_sensitive", out var marked) && marked.ValueKind == JsonValueKind.True) Take(card);
        if (IsMature(at)) Take(at);
        foreach (var part in at.EnumerateObject()) Walk(part.Value);
    }

    private void TakeMedia(JsonElement post)
    {
        foreach (var place in new[] { "extended_entities", "entities" })
            if (post.TryGetProperty(place, out var all) && all.ValueKind == JsonValueKind.Object && all.TryGetProperty("media", out var media)) TakeEach(media);
        foreach (var place in new[] { "mediaDetails", "photos", "video" }) // posts shown on other sites
            if (post.TryGetProperty(place, out var media)) TakeEach(media);

        void TakeEach(JsonElement media)
        {
            if (media.ValueKind == JsonValueKind.Array) { foreach (var one in media.EnumerateArray()) if (Warns(one) != false) Take(one); }
            else if (Warns(media) != false) Take(media);
        }
    }

    /// <summary>True for adult or unnamed reasons, false if the only reason is violence, null if no reason is given.</summary>
    private static bool? Warns(JsonElement media)
    {
        if (media.ValueKind != JsonValueKind.Object) return null;
        if (!media.TryGetProperty("sensitive_media_warning", out var why) && !media.TryGetProperty("ext_sensitive_media_warning", out why)) return null;
        if (why.ValueKind != JsonValueKind.Object) return null;
        var reasons = why.EnumerateObject().Where(r => r.Value.ValueKind == JsonValueKind.True).Select(r => r.Name).ToArray();
        return reasons.Length == 0 ? null : reasons.Any(r => r != "graphic_violence");
    }

    private static bool IsMature(JsonElement post)
    {
        if (IsTrue(post, "is_nsfw", "isNsfw")) return true;
        if (post.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array && post.TryGetProperty("blog", out _)
            && tags.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && Tag().IsMatch("#" + t.GetString()!.Replace(" ", "")))) return true;
        if (!Find(post, out var label, "communityLabels", "community_labels") || label.ValueKind != JsonValueKind.Object) label = post;
        if (!IsTrue(label, "hasCommunityLabel", "has_community_label")) return false;
        // Labels for drugs or violence alone are not meant here.
        if (!Find(label, out var kinds, "categories", "communityLabelCategories", "community_label_categories") || kinds.ValueKind != JsonValueKind.Array) return true;
        var names = kinds.EnumerateArray().Select(k => k.ValueKind == JsonValueKind.String ? k.GetString() : "").ToArray();
        return names.Length == 0 || names.Any(n => n is not ("drug_use" or "violence"));
    }

    /// <summary>The words of a post on X alone are not enough, since news and jokes use them too. Tags, the 18 sign and links to such sites are.</summary>
    private static bool SaysAdult(JsonElement post)
    {
        var text = post.GetProperty("full_text").GetString() ?? "";
        if (text.Contains("\U0001F51E", StringComparison.Ordinal) || Tag().IsMatch(text)) return true;
        return post.TryGetProperty("entities", out var parts) && parts.ValueKind == JsonValueKind.Object && parts.TryGetProperty("urls", out var urls) && urls.ValueKind == JsonValueKind.Array
            && urls.EnumerateArray().Any(u => Link().IsMatch(Text(u, "expanded_url")));
    }

    private static bool IsAdultAccount(JsonElement at)
    {
        var user = at;
        foreach (var step in new[] { "core", "user_results", "result" })
            if (user.ValueKind != JsonValueKind.Object || !user.TryGetProperty(step, out user)) return false;
        if (user.ValueKind != JsonValueKind.Object) return false;
        var about = new StringBuilder();
        foreach (var part in new[] { "legacy", "core", "profile_bio" }) // X has moved these from one to the other
        {
            if (!user.TryGetProperty(part, out var card) || card.ValueKind != JsonValueKind.Object) continue;
            if (IsTrue(card, "possibly_sensitive")) return true;
            foreach (var name in new[] { "name", "screen_name", "description" }) about.Append(Text(card, name)).Append('\n');
        }
        var words = about.ToString();
        return words.Contains("\U0001F51E", StringComparison.Ordinal) || Account().IsMatch(words);
    }

    private static string Text(JsonElement at, string name) =>
        at.ValueKind == JsonValueKind.Object && at.TryGetProperty(name, out var found) && found.ValueKind == JsonValueKind.String ? found.GetString()! : "";

    private static bool Find(JsonElement at, out JsonElement found, params string[] names)
    {
        foreach (var name in names) if (at.TryGetProperty(name, out found)) return true;
        found = default;
        return false;
    }

    private static bool IsTrue(JsonElement at, params string[] names) => Find(at, out var found, names) && found.ValueKind == JsonValueKind.True;

    /// <summary>Every picture and video in this part, but not the small portraits of the people in it.</summary>
    private void Take(JsonElement at)
    {
        switch (at.ValueKind)
        {
            case JsonValueKind.Array: foreach (var one in at.EnumerateArray()) Take(one); break;
            case JsonValueKind.Object:
                foreach (var part in at.EnumerateObject())
                    if (part.Name is not ("avatar" or "blog" or "theme" or "user" or "core") && !part.Name.Contains("reblogged", StringComparison.OrdinalIgnoreCase)) Take(part.Value);
                break;
            case JsonValueKind.String:
                foreach (Match address in Address().Matches(at.GetString()!)) // also inside a piece of HTML
                    if (KeyFor(address.Groups[1].Value, address.Groups[2].Value) is { } key) Remember(key);
                break;
        }
    }

    /// <summary>One picture has many addresses, for its sizes. This part is the same in all of them.</summary>
    private static string? KeyFor(string host, string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (host is "pbs.twimg.com" or "video.twimg.com")
            return parts.Length >= 2 && parts[0] is not ("profile_images" or "profile_banners" or "sticky" or "semantic_core_img") ? $"{parts[0]}/{NoEnding(parts[1])}" : null;
        if (!Is(host, "tumblr.com") || host is "www.tumblr.com" or "assets.tumblr.com" or "api.tumblr.com" || parts.Length == 0 || parts[^1].StartsWith("avatar_", StringComparison.Ordinal)) return null;
        return Hash().IsMatch(parts[0]) ? parts[0] : TumblrName().Match(parts[^1]) is { Success: true } name ? name.Value : null;
    }

    private static string NoEnding(string name) => name.Split('.', ':', '?')[0];

    private void Remember(string key)
    {
        lock (_marked)
        {
            if (!_marked.Add(key)) return;
            _order.Enqueue(key);
            if (_order.Count > Most) _marked.Remove(_order.Dequeue());
        }
    }

    public bool Covers(string host, string path)
    {
        if (!Is(host, "twimg.com") && !Is(host, "tumblr.com")) return false;
        if (KeyFor(host, path) is not { } key) return false;
        lock (_marked) return _marked.Contains(key);
    }

    public static async Task Answer(HttpContext context)
    {
        var (request, response) = (context.Request, context.Response);
        response.Headers.CacheControl = "no-store"; // so that the switch works at once
        if (request.Headers.Origin.ToString() is { Length: > 0 } origin)
        {
            response.Headers.AccessControlAllowOrigin = origin;
            if (origin != "null") response.Headers.AccessControlAllowCredentials = "true";
            response.Headers.Vary = "Origin";
        }
        response.Headers["Cross-Origin-Resource-Policy"] = "cross-origin";
        if (request.Headers["Sec-Fetch-Dest"].ToString() is "video" or "audio" || request.Host.Host == "video.twimg.com" || Film().IsMatch(request.Path.Value ?? ""))
        {
            response.StatusCode = 403; // its picture has the cover
            return;
        }
        var cover = Encoding.UTF8.GetBytes(Cover());
        response.ContentType = "image/svg+xml; charset=utf-8";
        response.ContentLength = cover.Length;
        if (request.Method != "HEAD") await response.Body.WriteAsync(cover, context.RequestAborted);
    }

    private static readonly string Ghost = ReadGhost();

    private static string ReadGhost()
    {
        using var file = typeof(AdultPosts).Assembly.GetManifestResourceStream("ghost.png")!;
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return Convert.ToBase64String(bytes);
    }

    private static string Cover() => $"""
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1200 900" width="1200" height="901" preserveAspectRatio="xMidYMid slice"><defs><filter id="f" x="-20%" y="-20%" width="140%" height="140%"><feGaussianBlur stdDeviation="90"/></filter></defs>
        <rect width="1200" height="900" fill="#39465e"/><g filter="url(#f)"><circle cx="260" cy="230" r="260" fill="#6a7fa8"/><circle cx="930" cy="640" r="320" fill="#1d2740"/><circle cx="640" cy="330" r="200" fill="#6f7690"/><circle cx="230" cy="780" r="220" fill="#27324b"/></g>
        <g text-anchor="middle" font-family="Segoe UI, sans-serif" fill="#fff"><image x="500" y="200" width="200" height="200" href="data:image/png;base64,{Ghost}"/><circle cx="600" cy="505" r="70" fill="none" stroke="#fff" stroke-width="7"/><text x="600" y="524" font-size="54" font-weight="700">18+</text>
        <text x="600" y="645" font-size="38" font-weight="600" direction="{(Words.RightToLeft ? "rtl" : "ltr")}">{WebUtility.HtmlEncode(Words.Of("bp_title"))}</text></g></svg>
        """;

    [GeneratedRegex(@"https?:\\?/\\?/((?:[\w-]+\.)+(?:twimg|tumblr)\.com)(/[^\s""'<>\\?,)]*)")]
    private static partial Regex Address();

    [GeneratedRegex(@"\.(mp4|m4s|m3u8|mov|ts)\z", RegexOptions.IgnoreCase)]
    private static partial Regex Film();

    [GeneratedRegex(@"#(nsfw\w*|porn|porno|pornstar|pornhub|hentai|onlyfans\w*|fansly|nudes?|xxx|sexvideo|sextape|camgirl|milf|bigtits|bigass|boobs|18plus|rule34)(?![\w])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    [GeneratedRegex(@"(?<!\b(?:no|not|non|anti)[ -])(?:\bnsfw\b|nsfw(?=\s|\z|_)|\bonly ?fans\b|\bfansly\b|\bhentai\b|\bpornstar\b|\bcam ?girl\b|\b18\+|\+18\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Account();

    [GeneratedRegex(@"\Ahttps?://(?:[\w-]+\.)*(?:onlyfans|fansly|fanvue|pornhub|xvideos|xhamster|xnxx|redgifs|manyvids|chaturbate|stripchat|loyalfans|fancentro|erome|spankbang|youporn|redtube)\.com\b", RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    [GeneratedRegex(@"\A[0-9a-f]{32}\z")]
    private static partial Regex Hash();

    [GeneratedRegex(@"\Atumblr_(?:inline_)?[A-Za-z0-9]+")]
    private static partial Regex TumblrName();

    [GeneratedRegex(@"<script[^>]*type=""application/json""[^>]*>(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex Json();
}
