using System.Collections.Concurrent;
using AdBlocker.Core;

namespace AdBlocker.Pages;

/// <summary>
/// Decides which sites are never opened: money, sign-in, health, private messages and work accounts.
/// A site that does not work through the cleaner is added by itself, for as long as the program runs.
/// </summary>
public sealed class LeaveAlone
{
    // Parts of a name that speak for a bank, a payment, a sign-in or a doctor. Too many is better than too few.
    private static readonly string[] Words =
    [
        "bank", "banco", "banca", "banque", "pay", "wallet", "checkout", "billing", "card", "visa", "mastercard", "credit", "finan", "invest",
        "broker", "trading", "crypto", "coin", "tax", "insur", "login", "signin", "logon", "auth", "account", "sso", "idp", "oauth", "secure",
        "identity", "password", "vault", "health", "medic", "clinic", "hospital", "gov.", ".gob.", ".gov", ".mil",
    ];

    // Video, music, pictures and downloads: nothing to clean there, and the direct way is the fastest.
    private static readonly string[] Media =
    [
        "googlevideo.com", "c.youtube.com", "ytimg.com", "ggpht.com", "googleusercontent.com", "gstatic.com", "gvt1.com", "nflxvideo.net", "scdn.co",
        "spotifycdn.com", "ttvnw.net", "fbcdn.net", "cdninstagram.com", "abs.twimg.com", "tiktokcdn.com", "steamcontent.com", "vimeocdn.com",
    ];

    /// <summary>Names the browser is told to reach directly, together with everything below them.</summary>
    public IReadOnlyList<string> Direct { get; }

    /// <summary>Sites the user added in the card.</summary>
    public IReadOnlyList<string> Own { get; set; } = [];

    private readonly DomainSet _fixed = new();
    private readonly ConcurrentDictionary<string, long> _learned = new(StringComparer.OrdinalIgnoreCase);

    public LeaveAlone()
    {
        string[] names =
        [
            "paypal.com", "stripe.com", "wise.com", "payoneer.com", "binance.com", "easypaisa.com.pk", "jazzcash.com.pk", "nadra.gov.pk",
            "whatsapp.com", "whatsapp.net", "telegram.org", "signal.org", "messenger.com", "proton.me", "bitwarden.com", "1password.com", "lastpass.com",
            "mail.google.com", "drive.google.com", "docs.google.com", "myaccount.google.com", "passwords.google.com", "studio.youtube.com",
            "microsoftonline.com", "live.com", "office.com", "outlook.com", "icloud.com", "apple.com", "windowsupdate.com",
            "claude.ai", "anthropic.com", "claude.com", "openai.com", "chatgpt.com", "github.com", "githubusercontent.com",
            "adspower.com", "adspower.net", "dolphin-anty.com", "anty-api.com", "ixbrowser.com", "nstbrowser.io",
        ];
        Direct = [.. names, .. Media];
        foreach (var name in Direct) _fixed.Add(name);
    }

    public bool Covers(string host) =>
        (_learned.TryGetValue(host, out var until) && Environment.TickCount64 < until) || (_fixed.Covers(host) && !AdultPosts.IsOnlyMedia(host)) || Own.Any(o => host == o || host.EndsWith("." + o, StringComparison.Ordinal)) || Words.Any(w => host.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>For a minute if only the connection failed, otherwise until this program starts again.</summary>
    public void Learn(string host, bool forAMinute)
    {
        if (_learned.Count < 5000) _learned[host] = forAMinute ? Environment.TickCount64 + 60_000 : long.MaxValue;
    }
}
