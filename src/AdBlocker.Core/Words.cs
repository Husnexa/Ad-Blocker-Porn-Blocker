using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace AdBlocker.Core;

/// <summary>Everything a person reads, in their language. Each language is one file in the folder Words; only the one in use is in memory.</summary>
public static partial class Words
{
    public const string App = "Ad Blocker & Porn Blocker";

    /// <summary>In the order of their English names.</summary>
    private static readonly (string Code, string Name, string English)[] Known =
    [
        ("af", "Afrikaans", "Afrikaans"), ("sq", "Shqip", "Albanian"), ("am", "አማርኛ", "Amharic"), ("ar", "العربية", "Arabic"),
        ("hy", "Հայերեն", "Armenian"), ("az", "Azərbaycanca", "Azerbaijani"), ("bn", "বাংলা", "Bengali"), ("bg", "Български", "Bulgarian"),
        ("my", "မြန်မာ", "Burmese"), ("ca", "Català", "Catalan"), ("zh", "简体中文", "Chinese, simplified"), ("zh-TW", "繁體中文", "Chinese, traditional"),
        ("hr", "Hrvatski", "Croatian"), ("cs", "Čeština", "Czech"), ("da", "Dansk", "Danish"), ("nl", "Nederlands", "Dutch"),
        ("en", "English", "English"), ("et", "Eesti", "Estonian"), ("fil", "Filipino", "Filipino"), ("fi", "Suomi", "Finnish"),
        ("fr", "Français", "French"), ("ka", "ქართული", "Georgian"), ("de", "Deutsch", "German"), ("el", "Ελληνικά", "Greek"),
        ("gu", "ગુજરાતી", "Gujarati"), ("he", "עברית", "Hebrew"), ("hi", "हिन्दी", "Hindi"), ("hu", "Magyar", "Hungarian"),
        ("id", "Bahasa Indonesia", "Indonesian"), ("it", "Italiano", "Italian"), ("ja", "日本語", "Japanese"), ("kn", "ಕನ್ನಡ", "Kannada"),
        ("kk", "Қазақша", "Kazakh"), ("km", "ខ្មែរ", "Khmer"), ("ko", "한국어", "Korean"), ("lv", "Latviešu", "Latvian"),
        ("lt", "Lietuvių", "Lithuanian"), ("mk", "Македонски", "Macedonian"), ("ms", "Bahasa Melayu", "Malay"), ("ml", "മലയാളം", "Malayalam"),
        ("mr", "मराठी", "Marathi"), ("ne", "नेपाली", "Nepali"), ("nb", "Norsk", "Norwegian"), ("ps", "پښتو", "Pashto"),
        ("fa", "فارسی", "Persian"), ("pl", "Polski", "Polish"), ("pt", "Português (Brasil)", "Portuguese, Brazil"), ("pt-PT", "Português (Portugal)", "Portuguese, Portugal"),
        ("pa", "ਪੰਜਾਬੀ", "Punjabi"), ("ro", "Română", "Romanian"), ("ru", "Русский", "Russian"), ("sr", "Srpski", "Serbian"),
        ("sd", "سنڌي", "Sindhi"), ("si", "සිංහල", "Sinhala"), ("sk", "Slovenčina", "Slovak"), ("sl", "Slovenščina", "Slovenian"),
        ("es", "Español", "Spanish"), ("sw", "Kiswahili", "Swahili"), ("sv", "Svenska", "Swedish"), ("ta", "தமிழ்", "Tamil"),
        ("te", "తెలుగు", "Telugu"), ("th", "ไทย", "Thai"), ("tr", "Türkçe", "Turkish"), ("uk", "Українська", "Ukrainian"),
        ("ur", "اردو", "Urdu"), ("uz", "Oʻzbekcha", "Uzbek"), ("vi", "Tiếng Việt", "Vietnamese"),
    ];

    private sealed record Table(string Code, Dictionary<string, string> Texts);
    private static volatile Table _now = Read(OfWindows());

    /// <summary>Its own name, and the English one for whoever looks for it in the list.</summary>
    public static IEnumerable<(string Code, string Name)> All => Known.Select(k => (k.Code, k.Code == "en" ? k.Name : $"{k.Name} · {k.English}"));
    public static string Code => _now.Code;
    public static bool RightToLeft => Code is "ar" or "fa" or "he" or "ps" or "sd" or "ur";
    /// <summary>The full name for Windows and browsers, where the short one leaves the script open.</summary>
    public static string Tag => Code switch { "zh" => "zh-CN", "pt" => "pt-BR", "sr" => "sr-Latn-RS", "az" => "az-Latn-AZ", "uz" => "uz-Latn-UZ", "pa" => "pa-Guru-IN", _ => Code };

    /// <summary>Takes a language, or the one of Windows if there is no such language here. True if it is another one than before.</summary>
    public static bool Use(string? code)
    {
        var wanted = Known.Any(k => k.Code == code) ? code! : OfWindows();
        if (wanted == _now.Code) return false;
        _now = Read(wanted);
        return true;
    }

    public static string Of(string key) => _now.Texts[key];
    public static string Of(string key, object value) => Of(key).Replace("{0}", value.ToString());
    /// <summary>Nothing for an unknown key, for keys that come out of a file.</summary>
    public static string Find(string key) => _now.Texts.GetValueOrDefault(key, "");
    public static IReadOnlyDictionary<string, string> Texts => _now.Texts;

    private static unsafe string OfWindows()
    {
        var name = stackalloc char[85];
        var length = LCIDToLocaleName(GetUserDefaultUILanguage(), name, 85, 0);
        return Match(length > 1 ? new string(name, 0, length - 1) : "");
    }

    /// <summary>The language here for a name of Windows such as de-AT, or English.</summary>
    public static string Match(string windows)
    {
        var parts = windows.Split('-');
        var code = parts[0] switch
        {
            "zh" when parts.Any(p => p is "TW" or "HK" or "MO" or "Hant") => "zh-TW",
            "pt" when parts is [_, not "BR"] => "pt-PT",
            "pa" when parts.Contains("Arab") => "ur", // Punjabi of Pakistan
            "no" or "nn" => "nb",
            "bs" => "hr",
            var first => first,
        };
        return Known.Any(k => k.Code == code) ? code : "en";
    }

    private static Table Read(string code)
    {
        using var reader = new StreamReader(typeof(Words).Assembly.GetManifestResourceStream($"words.{code}.txt")!);
        var texts = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r').Split(" = ", 2)).ToDictionary(l => l[0], l => l[1]);
        // Texts name buttons as {key}, so that they always say what the button says.
        foreach (var key in texts.Keys.ToArray())
            texts[key] = Inside().Replace(texts[key], m => m.Groups[1].Value == "app" ? App : texts[m.Groups[1].Value]);
        return new(code, texts);
    }

    [GeneratedRegex(@"\{([a-z_]+)\}")] private static partial Regex Inside();
    [DllImport("kernel32")] private static extern ushort GetUserDefaultUILanguage();
    [DllImport("kernel32", CharSet = CharSet.Unicode)] private static extern unsafe int LCIDToLocaleName(uint language, char* name, int length, uint flags);
}
