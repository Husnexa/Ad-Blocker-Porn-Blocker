using System.Text.Json;
using AdBlocker.Core;
using System.Text;
using System.Text.RegularExpressions;

namespace AdBlocker.Pages;

/// <summary>What is changed in a page: a style that hides adverts and their empty boxes, and YouTube's list of adverts.</summary>
public static partial class Cleaner
{
    // Own rules for the frames and boxes that the large advert networks leave behind. Boxes outside the screen show nothing;
    // sites put them there only to see whether something hides them.
    private const string Hide = """
        .adsbygoogle:not(.adsbox, [style*="left:-"], [style*="left: -"], [style*="top:-"], [style*="top: -"], [style*="width:1px"], [style*="width: 1px"]), [id^="google_ads_iframe"], [id^="google_ads_frame"], [id^="div-gpt-ad"], [data-google-query-id],
        [id^="gpt-ad"], [data-ad-slot], [data-ad-unit], [data-ad-client], amp-ad, amp-embed[type="taboola"], amp-sticky-ad,
        iframe[src*="doubleclick.net"], iframe[src*="googlesyndication.com"], iframe[src*="amazon-adsystem.com"],
        [id^="taboola-"], .trc_related_container, .OUTBRAIN, .ob-widget, [id^="mgid"], [class^="mgid"], [id^="criteo-"],
        :is(.ad-banner, .ad-container, .ad-wrapper, .ad-slot, .ad-unit, .ad-placeholder, .ad-leaderboard, .ads-banner, .ads-container,
        .adunit, .advertisement, .advertising, .banner-ad, .sidebar-ad, .sticky-ad, .top-ad, .publicidad, .contenedor-publicidad):not(.adsbox, [style*="left:-"], [style*="left: -"], [style*="top:-"], [style*="top: -"], [style*="width:1px"], [style*="width: 1px"])
        { display: none !important; }
        """;

    private const string HideOnYouTube = """
        ytd-ad-slot-renderer, ytd-in-feed-ad-layout-renderer, ytd-display-ad-renderer, ytd-promoted-sparkles-web-renderer,
        ytd-banner-promo-renderer, ytd-player-legacy-desktop-watch-ads-renderer, ytd-companion-slot-renderer, #masthead-ad, #player-ads,
        ytd-rich-item-renderer:has(> #content > ytd-ad-slot-renderer), .ytp-ad-overlay-container, ytd-merch-shelf-renderer,
        tp-yt-paper-dialog:has(ytd-enforcement-message-view-model)
        { display: none !important; }
        """;

    // Reddit marks such posts itself: new pages, and the old ones.
    // Reddit serves its own adverts, so only the page can leave them out.
    private const string HideOnReddit = """
        shreddit-ad-post, shreddit-comments-page-ad, shreddit-comment-tree-ad, shreddit-sidebar-ad, shreddit-post[promoted], .thing.promoted, .thing.promotedlink
        { display: none !important; }
        """;

    private const string MarkedOnReddit = """shreddit-post[nsfw], shreddit-post[is-nsfw], shreddit-blurred-container[reason="nsfw"], .thing.over18, .thing[data-nsfw="true"]""";
    private const string BlurOnReddit = MarkedOnReddit + " { filter: blur(30px) !important; }";

    public static bool IsReddit(string host) =>
        host.Equals("reddit.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".reddit.com", StringComparison.OrdinalIgnoreCase);

    // Same length, so nothing else in the answer moves. The player finds no adverts under the names it knows.
    private static readonly (byte[] From, byte[] To)[] YouTubeAdverts =
    [
        ("\"adPlacements\""u8.ToArray(), "\"xdPlacements\""u8.ToArray()),
        ("\"playerAds\""u8.ToArray(), "\"xlayerAds\""u8.ToArray()),
        ("\"adSlots\""u8.ToArray(), "\"xdSlots\""u8.ToArray()),
        ("\"adBreakHeartbeatParams\""u8.ToArray(), "\"xdBreakHeartbeatParams\""u8.ToArray()),
    ];

    /// <summary>A page can offer one picture in several forms. A browser passes over a form it has never heard of and takes the next one.</summary>
    public static void RemoveAvif(Span<byte> text)
    {
        for (int at; (at = text.IndexOf("image/avif"u8)) >= 0; text = text[(at + 10)..]) text[at + 6] = (byte)'x';
    }

    /// <summary>One byte less than the longest name above.</summary>
    public const int LongestName = 24;

    public static bool IsYouTube(string host) =>
        host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>Answers of YouTube in which adverts are listed.</summary>
    public static bool ListsAdverts(string host, string path) =>
        IsYouTube(host) && (path.StartsWith("/youtubei/v1/player", StringComparison.Ordinal)
            || path.StartsWith("/youtubei/v1/get_watch", StringComparison.Ordinal)
            || path.StartsWith("/youtubei/v1/reel/", StringComparison.Ordinal));

    public static void RemoveYouTubeAdverts(Span<byte> text)
    {
        foreach (var (from, to) in YouTubeAdverts)
        {
            var rest = text;
            for (int at; (at = rest.IndexOf(from)) >= 0; rest = rest[(at + from.Length)..]) to.CopyTo(rest[at..]);
        }
    }

    /// <summary>The page with the style in its head. Pages in an unusual form are left as they are.</summary>
    public static byte[] AddStyle(byte[] page, string host, string? nonce, bool blurAdult = false, bool stopPopups = false, bool youTube = false)
    {
        // The start is enough, and Latin1 keeps one character for each byte.
        var start = Encoding.Latin1.GetString(page, 0, Math.Min(page.Length, 64 * 1024));
        var head = Head().Match(start);
        if (!head.Success) return page;
        var style = Encoding.UTF8.GetBytes("<style" + (nonce is null ? "" : $" nonce=\"{nonce}\"") + ">" + Hide + (youTube ? HideOnYouTube : "") + (IsReddit(host) ? HideOnReddit : "") + (blurAdult && IsReddit(host) ? BlurOnReddit : "") + "</style>" + (stopPopups ? Popups() : "")
            + (youTube ? "<script" + (nonce is null ? "" : $" nonce=\"{nonce}\"") + ">" + OnYouTube + "</script>" : "")
            + (blurAdult && !NeverAdult.Any(n => host == n || host.EndsWith("." + n, StringComparison.Ordinal)) ? "<script" + (nonce is null ? "" : $" nonce=\"{nonce}\"") + ">" + (IsReddit(host) ? Quiet : "") + Watch + "</script>" : ""));
        var at = head.Index + head.Length;
        var done = new byte[page.Length + style.Length];
        page.AsSpan(0, at).CopyTo(done);
        style.CopyTo(done, at);
        page.AsSpan(at).CopyTo(done.AsSpan(at + style.Length));
        return done;
    }

    /// <summary>
    /// Pages send a small frame of a video here. The name ends in "invalid", which no network ever knows: if this program
    /// is gone, the frame goes nowhere, and not to the site.
    /// </summary>
    public const string LookHost = "look.ad-blocker-ghost.invalid", OldLook = "/.ghost-look-";
    public static readonly string LookPath = "/" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
    private static readonly string Watch = ReadPart("watch.js").Replace("LOOK", "https://" + LookHost + LookPath);

    /// <summary>The rule of a page about where it may send something, with <see cref="LookHost"/> added.</summary>
    public static string MayAskHere(string rule)
    {
        var parts = rule.Split(';');
        foreach (var wanted in new[] { "connect-src", "default-src" })
        {
            var at = Array.FindIndex(parts, p => p.Trim().Split(' ')[0].Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (at < 0) continue;
            var open = "connect-src" + parts[at].Trim()[wanted.Length..].Replace("'none'", "") + " https://" + LookHost;
            if (wanted == "default-src") return rule.TrimEnd(' ', ';') + "; " + open;
            parts[at] = open;
            return string.Join("; ", parts.Select(p => p.Trim()));
        }
        return rule;
    }

    // Sites with many videos that do not allow such ones, or that do not let them be read.
    private static readonly string[] NeverAdult = ["youtube.com", "youtube-nocookie.com", "netflix.com", "primevideo.com", "disneyplus.com", "spotify.com"];

    private static readonly string OnYouTube = ReadPart("youtube.js");
    private static readonly string Quiet = ReadPart("quiet.js").Replace("MARKED", MarkedOnReddit);

    private static string ReadPart(string name)
    {
        using var reader = new StreamReader(typeof(Cleaner).Assembly.GetManifestResourceStream(name)!);
        // Other letters as \u..., which is right in pages of every encoding.
        return string.Concat(reader.ReadToEnd().ReplaceLineEndings("\n").Select(c => c < 128 ? c.ToString() : $"\\u{(int)c:x4}"));
    }

    private static (string Code, string Script) _popups = ("", "");

    /// <summary>The script with its note in the language in use. JSON writes other letters as \u..., which is right in pages of every encoding.</summary>
    private static string Popups()
    {
        var made = _popups;
        if (made.Code == Words.Code) return made.Script;
        var script = ReadPart("popups.js")
            .Replace("'NOTE'", JsonSerializer.Serialize(Words.Of("popup_note"))).Replace("SIDE", Words.RightToLeft ? "rtl" : "ltr").Replace("'OPEN'", JsonSerializer.Serialize(Words.Of("popup_open")));
        _popups = made = (Words.Code, "<script>" + script + "</script>");
        return made.Script;
    }

    // Large sites that open tabs for good reasons and never for foreign adverts.
    private static readonly string[] Trusted =
    [
        "google.com", "youtube.com", "facebook.com", "instagram.com", "x.com", "twitter.com", "reddit.com", "linkedin.com", "pinterest.com", "tiktok.com",
        "microsoft.com", "bing.com", "yahoo.com", "duckduckgo.com", "wikipedia.org", "amazon.com", "ebay.com", "daraz.pk", "canva.com", "figma.com", "notion.so",
        "slack.com", "discord.com", "trello.com", "zoom.us", "adobe.com", "shopify.com", "netflix.com", "spotify.com", "twitch.tv", "vidiq.com", "vimeo.com",
    ];

    /// <summary>Pages with strict rules for scripts do not open advert tabs, so those rules are never loosened.</summary>
    public static bool MayOpenAdverts(string host, IEnumerable<string?> rules) =>
        !Trusted.Any(t => host == t || host.EndsWith("." + t, StringComparison.Ordinal))
        && rules.SelectMany(r => (r ?? "").Split(',')).All(TakesScripts);

    private static bool TakesScripts(string rule)
    {
        var parts = rule.Split(';').Select(p => p.Trim()).ToArray();
        if (parts.Any(p => p.StartsWith("require-trusted-types-for", StringComparison.OrdinalIgnoreCase))) return false;
        foreach (var wanted in new[] { "script-src-elem", "script-src", "default-src" })
            if (Array.Find(parts, p => p.Split(' ')[0].Equals(wanted, StringComparison.OrdinalIgnoreCase)) is { } words)
                return words.Contains("'unsafe-inline'", StringComparison.Ordinal) && !words.Contains("'nonce-", StringComparison.Ordinal) && !words.Contains("'sha", StringComparison.Ordinal);
        return true;
    }

    /// <summary>
    /// Lets a page with strict rules (CSP) accept the one style, or with "script" the one script. Returns the changed rule and whether the nonce is needed.
    /// "unsafe-inline" stops working as soon as a nonce is there, so where it is in force nothing is touched.
    /// </summary>
    public static (string Rule, bool UsesNonce) OpenFor(string rule, string nonce, string kind = "style")
    {
        var parts = rule.Split(';');
        string[] order = [kind + "-src-elem", kind + "-src", "default-src"];
        foreach (var wanted in order)
        {
            var at = Array.FindIndex(parts, p => p.Trim().Split(' ')[0].Equals(wanted, StringComparison.OrdinalIgnoreCase));
            if (at < 0) continue;
            var words = parts[at].Trim();
            var strict = words.Contains("'nonce-", StringComparison.Ordinal) || words.Contains("'sha", StringComparison.Ordinal);
            if (words.Contains("'unsafe-inline'", StringComparison.Ordinal) && !strict) return (rule, false);
            var open = words.Replace("'none'", "") + $" 'nonce-{nonce}'";
            if (wanted == "default-src") // must not loosen the rule for anything else
                return (rule.TrimEnd(' ', ';') + $"; {kind}-src" + open["default-src".Length..], true);
            parts[at] = open;
            return (string.Join("; ", parts.Select(p => p.Trim())), true);
        }
        return (rule, false);
    }

    [GeneratedRegex("<head(\\s[^>]*)?>", RegexOptions.IgnoreCase)]
    private static partial Regex Head();
}
