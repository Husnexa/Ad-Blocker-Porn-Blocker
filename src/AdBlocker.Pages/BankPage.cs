using System.Text;
using System.Text.RegularExpressions;

namespace AdBlocker.Pages;

/// <summary>
/// Knows a bank or a payment by what stands in its page, for those that no list knows. The page comes in parts.
/// It has been opened by then, but the browser goes there itself from the next connection on.
/// </summary>
/// <param name="isHome">The first page of a site. Its title names the site, not some news about a bank.</param>
public sealed partial class BankPage(bool isHome)
{
    private const int Overlap = 64, Longest = 2 * 1024 * 1024;
    private string _end = "";
    private bool _named, _asks, _article, _card;
    private int _read;

    /// <summary>To be asked at the end of the page.</summary>
    public bool Found => _card || (_named && !_article && (_asks || isHome));

    public void Read(ReadOnlySpan<byte> part)
    {
        if (_card || part.Length == 0 || (_read += part.Length) > Longest) return;
        var text = _end + Encoding.UTF8.GetString(part);
        _named = _named || Name().IsMatch(text);
        _named = _named || (isHome && Service().IsMatch(text));
        _asks = _asks || Password().IsMatch(text);
        _article = _article || Article().IsMatch(text);
        _card = Card().IsMatch(text);
        _end = text.Length > Overlap ? text[^Overlap..] : text;
    }

    // In the title, in the languages of the app
    [GeneratedRegex("""<title[^>]{0,200}>[^<]{0,300}(bank|banco\b|banca\b|banque|banka|banc\b|bankas|bankası|pank\b|pankki|credit union|sparkasse|kreditna|банк|банка|τράπεζα|بنك|بانک|بینک|בנק|बैंक|बँक|ব্যাংক|ਬੈਂਕ|બેંક|வங்கி|బ్యాంక్|ಬ್ಯಾಂಕ್|ബാങ്ക്|බැංකු|ธนาคาร|ធនាគារ|ဘဏ်|ბანკი|բանկ|ባንክ|ngân hàng|银行|銀行|은행)""", RegexOptions.IgnoreCase)]
    private static partial Regex Name();
    // What only a bank offers or has to say on its first page
    [GeneratedRegex("""member fdic|insured by ncua|deposit protection corporation|>\s*(log ?in to |sign in to )?((internet|online|net|mobile|digital|personal|corporate) ?banking|onlinebanking|banca (en línea|electrónica|online|móvil)|banque en ligne|homebanking|internet banking)\s*<""", RegexOptions.IgnoreCase)]
    private static partial Regex Service();
    [GeneratedRegex("""og:type["'][^>]{0,40}["']article|["']@type["']\s*:\s*["'](News|Blog|Report)""", RegexOptions.IgnoreCase)]
    private static partial Regex Article();
    [GeneratedRegex("""type\s*=\s*["']?password""", RegexOptions.IgnoreCase)]
    private static partial Regex Password();
    [GeneratedRegex("""autocomplete\s*=\s*["']?(cc-number|cc-csc)|["']@type["']\s*:\s*["']BankOrCreditUnion""", RegexOptions.IgnoreCase)]
    private static partial Regex Card();
}
