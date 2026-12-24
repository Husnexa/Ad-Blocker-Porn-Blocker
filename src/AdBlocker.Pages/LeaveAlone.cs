using System.Collections.Concurrent;
using AdBlocker.Core;

namespace AdBlocker.Pages;

/// <summary>
/// Decides which sites are never opened: money, sign-in, health, private messages and work accounts.
/// A site that does not work through the cleaner is added by itself, for as long as the program runs.
/// </summary>
public sealed partial class LeaveAlone
{
    // Parts of a name that speak for a bank, a payment, a sign-in or a doctor. Too many is better than too few.
    private static readonly string[] Words =
    [
        "bank", "banco", "banca", "banque", "pay", "wallet", "checkout", "billing", "card", "visa", "mastercard", "credit", "finan", "invest",
        "broker", "trading", "crypto", "coin", "tax", "insur", "login", "signin", "logon", "auth", "account", "sso", "idp", "oauth", "secure",
        "identity", "password", "vault", "health", "medic", "clinic", "hospital", "gov.", ".gob.", ".gov", ".mil",
    ];

    // Banks and payments whose name on the internet does not say what they are. IsBank finds most others.
    private const string Banks = """
        chase.com jpmorgan.com citi.com citigroup.com wellsfargo.com capitalone.com usbank.com pnc.com truist.com ally.com discover.com americanexpress.com
        schwab.com fidelity.com vanguard.com etrade.com robinhood.com morganstanley.com goldmansachs.com marcus.com ml.com merrilledge.com sofi.com chime.com
        navyfederal.org usaa.com regions.com key.com huntington.com synchrony.com td.com rbc.com rbcroyalbank.com scotiabank.com bmo.com cibc.com tangerine.ca
        hsbc.com hsbc.co.uk barclays.co.uk barclays.com lloydsbank.com natwest.com rbs.co.uk santander.com santander.co.uk halifax.co.uk nationwide.co.uk tsb.co.uk
        monzo.com starlingbank.com revolut.com n26.com klarna.com bunq.com ing.com ing.nl ing.de abnamro.nl rabobank.nl commerzbank.de sparkasse.de dkb.de comdirect.de
        consorsbank.de bnpparibas.com bnpparibas.net societegenerale.fr credit-agricole.fr lcl.fr boursorama.com boursobank.com intesasanpaolo.com unicredit.it fineco.it
        bbva.com bbva.es bbva.mx caixabank.es unicaja.es openbank.es banorte.com citibanamex.com banamex.com hdfcbank.com icicibank.com onlinesbi.sbi sbi.co.in axisbank.com kotak.com phonepe.com
        hbl.com ubl.com.pk mcb.com.pk abl.com nbp.com.pk meezanbank.com alhabib.com bankalhabib.com bankalfalah.com faysalbank.com js.com.pk askaribank.com soneribank.com sc.com
        sadapay.pk nayapay.com 1link.net.pk itau.com.br bradesco.com.br bb.com.br caixa.gov.br nubank.com.br mercadopago.com akbank.com garantibbva.com.tr isbank.com.tr yapikredi.com.tr
        ziraatbank.com.tr emiratesnbd.com adcb.com bankfab.com mashreq.com alrajhibank.com.sa alahli.com sab.com qnb.com commbank.com.au westpac.com.au anz.com nab.com.au asb.co.nz
        dbs.com dbs.com.sg ocbc.com uob.com.sg maybank2u.com.my cimbclicks.com.my bca.co.id bri.co.id bni.co.id mufg.jp smbc.co.jp kbstar.com fnb.co.za absa.co.za standardbank.co.za nedbank.co.za
        skrill.com neteller.com venmo.com cash.app zellepay.com westernunion.com moneygram.com remitly.com adyen.com squareup.com intuit.com
        """;

    private static readonly string[] InBankNames = ["bank", "banc", "banq", "savings", "credit union", "sparkasse", "insurance", "assurance"];

    /// <summary>True if the owner named in a site's certificate is a bank or an insurer.</summary>
    public static bool IsBank(string? subject)
    {
        var owner = Owner().Match(subject ?? "").Value; // not the town: Burbank is no bank
        return InBankNames.Any(n => owner.Contains(n, StringComparison.OrdinalIgnoreCase));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"(?<=(^|, )O=).*?(?=, [A-Z][A-Za-z0-9.]*=|$)")]
    private static partial System.Text.RegularExpressions.Regex Owner();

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

    // Banks that were known by their pages. Kept as sums, so that the file tells nobody at a glance where this person has an account.
    private readonly ConcurrentDictionary<string, bool> _banks = new();
    private readonly string? _bankFile;

    public LeaveAlone(string? bankFile = null)
    {
        _bankFile = bankFile;
        try { if (File.Exists(bankFile)) foreach (var line in File.ReadLines(bankFile).Take(5000)) _banks[line] = true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // they are found again
        string[] names =
        [
            "paypal.com", "stripe.com", "wise.com", "payoneer.com", "binance.com", "easypaisa.com.pk", "jazzcash.com.pk", "nadra.gov.pk",
            "whatsapp.com", "whatsapp.net", "telegram.org", "signal.org", "messenger.com", "proton.me", "bitwarden.com", "1password.com", "lastpass.com",
            "mail.google.com", "drive.google.com", "docs.google.com", "myaccount.google.com", "passwords.google.com", "studio.youtube.com",
            "microsoftonline.com", "live.com", "office.com", "outlook.com", "icloud.com", "apple.com", "windowsupdate.com",
            "claude.ai", "anthropic.com", "claude.com", "openai.com", "chatgpt.com", "github.com", "githubusercontent.com",
            "adspower.com", "adspower.net", "dolphin-anty.com", "anty-api.com", "ixbrowser.com", "nstbrowser.io",
        ];
        Direct = [.. names, .. Media, .. Banks.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)];
        foreach (var name in Direct) _fixed.Add(name);
    }

    private static string Sum(string host) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(host.ToLowerInvariant())));

    public void LearnBank(string host)
    {
        if (_banks.Count >= 5000 || !_banks.TryAdd(Sum(host), true) || _bankFile is null) return;
        try { lock (_banks) File.AppendAllText(_bankFile, Sum(host) + "\n"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // it counts until the next start
    }

    public bool Covers(string host) => (!_banks.IsEmpty && _banks.ContainsKey(Sum(host))) ||
        (_learned.TryGetValue(host, out var until) && Environment.TickCount64 < until) || (_fixed.Covers(host) && !AdultPosts.IsOnlyMedia(host)) || Own.Any(o => host == o || host.EndsWith("." + o, StringComparison.Ordinal)) || Words.Any(w => host.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>For a minute if only the connection failed, otherwise until this program starts again.</summary>
    public void Learn(string host, bool forAMinute)
    {
        if (_learned.Count < 5000) _learned[host] = forAMinute ? Environment.TickCount64 + 60_000 : long.MaxValue;
    }
}
