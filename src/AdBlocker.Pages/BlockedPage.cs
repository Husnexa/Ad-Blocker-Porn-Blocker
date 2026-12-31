using System.Net;
using AdBlocker.Core;

namespace AdBlocker.Pages;

public enum Why { Advert, Adult, Own }

/// <summary>What a person sees in place of a blocked site, so that nobody takes it for a broken internet.</summary>
public static class BlockedPage
{
    private static readonly string Picture = ReadPicture();

    // A window that a page opened by itself and that only leads here is of no use to anyone. It closes, and the page it came from says so (popups.js).
    private const string CloseItself = "if(opener&&history.length===1){opener.postMessage({ghostStopped:location.origin},'*');close()}";

    /// <summary>The rule for this page: its own script and nothing else.</summary>
    public static readonly string Rule = "default-src 'none'; img-src data:; style-src 'unsafe-inline'; script-src 'sha256-"
        + Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(CloseItself))) + "'";

    private static string ReadPicture()
    {
        using var file = typeof(BlockedPage).Assembly.GetManifestResourceStream("ghost.png")!;
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return Convert.ToBase64String(bytes);
    }

    public static string For(string host, Why why)
    {
        string Say(string key) => WebUtility.HtmlEncode(Words.Of(key));
        var title = Say("bp_title");
        var (reason, back) = why == Why.Advert ? ("bp_advert", "bp_back") : why == Why.Adult ? ("bp_adult", "bp_back_adult") : ("bp_own", "bp_back_own");
        // The name of the site is put in last, so that nothing in it is taken for a place to fill.
        var line = Say("bp_line").Replace("{1}", Say(reason)).Replace("{0}", $"<b dir=\"ltr\">{WebUtility.HtmlEncode(host)}</b>");
        return $$"""
            <!DOCTYPE html>
            <html lang="{{Words.Tag}}" dir="{{(Words.RightToLeft ? "rtl" : "ltr")}}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
            <title>{{title}}</title>
            <script>{{CloseItself}}</script>
            <style>
            :root { color-scheme: light dark; --back: #fff; --text: #14181f; --quiet: #4f5968; --line: #dfe4eb; }
            @media (prefers-color-scheme: dark) { :root { --back: #090c12; --text: #f2f5f9; --quiet: #a3adbb; --line: #232b37; } }
            body { margin: 0; background: var(--back); color: var(--text); font: 16px/1.55 "Segoe UI", system-ui, sans-serif; }
            main { max-width: 600px; margin: 0 auto; padding: 14vh 24px 40px; }
            img { width: 88px; height: auto; display: block; }
            h1 { font-size: 28px; line-height: 1.25; font-weight: 600; margin: 20px 0 10px; }
            p { margin: 0; color: var(--quiet); } b { color: var(--text); font-weight: 600; overflow-wrap: anywhere; }
            .back { margin-top: 24px; padding-top: 20px; border-top: 1px solid var(--line); }
            </style></head>
            <body><main>
            <img src="data:image/png;base64,{{Picture}}" alt="">
            <h1>{{title}}</h1>
            <p>{{line}}</p>
            <p class="back">{{Say("bp_mistake")}} {{Say(back)}}</p>
            </main></body></html>
            """;
    }
}

/// <summary>Finds out why a name is blocked. Only asked about names that are blocked already.</summary>
public sealed class Reasons(string adultFile)
{
    private readonly PackedSet? _adult = File.Exists(adultFile) ? new PackedSet(adultFile) : null;
    private string[] _own = [];
    private long _asked = long.MinValue;

    public async ValueTask<Why> For(string host, bool adultBlocked)
    {
        if (adultBlocked && _adult?.Covers(host) == true) return Why.Adult;
        // Pages ask for many advert servers at once, so the service is asked once in a few seconds.
        if (Environment.TickCount64 - Interlocked.Read(ref _asked) is < 0 or > 3000)
        {
            Interlocked.Exchange(ref _asked, Environment.TickCount64);
            if (await Pipe.Ask(new("look"), Pipe.Name) is { } state) _own = [.. state.Choices.Where(c => !c.Allowed).Select(c => c.Name)];
        }
        return _own.Any(o => host == o || host.EndsWith("." + o, StringComparison.Ordinal)) ? Why.Own : Why.Advert;
    }
}
