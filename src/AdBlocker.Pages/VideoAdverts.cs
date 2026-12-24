using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace AdBlocker.Pages;

/// <summary>
/// Video players on all kinds of sites ask an advert server for a list in one common form (VAST or VMAP). It is known by its
/// content, not by its address, so new servers and new sites need no rule. The player gets the list for "no advert today".
/// </summary>
public static partial class VideoAdverts
{
    private const int Largest = 512 * 1024;

    /// <summary>Only answers that a script asked for and that can be such a list are looked into.</summary>
    public static bool MayBe(string asksFor, string? type, string target, long? length) =>
        asksFor == "empty" && (length ?? 0) <= Largest && type switch
        {
            "text/xml" or "application/xml" => true,
            null or "text/plain" or "text/html" or "application/octet-stream" => Hint().IsMatch(target),
            _ => type.Contains("vast", StringComparison.OrdinalIgnoreCase),
        };

    /// <summary>The first part of an answer, still packed, and whether that is all of it.</summary>
    public static async Task<(byte[] Start, bool All)> Read(Stream body, CancellationToken stop)
    {
        var start = new MemoryStream();
        var part = new byte[16 * 1024];
        while (start.Length < Largest)
        {
            var got = await body.ReadAsync(part, stop);
            if (got == 0) return (start.ToArray(), true);
            start.Write(part, 0, got);
        }
        return (start.ToArray(), false);
    }

    /// <summary>The empty list to give instead, or null if this is something else.</summary>
    public static byte[]? EmptyFor(byte[] answer, string encoding)
    {
        string start;
        try
        {
            using Stream plain = encoding switch
            {
                "gzip" => new GZipStream(new MemoryStream(answer), CompressionMode.Decompress),
                "br" => new BrotliStream(new MemoryStream(answer), CompressionMode.Decompress),
                "" => new MemoryStream(answer),
                _ => Stream.Null,
            };
            var part = new byte[4096];
            start = Encoding.UTF8.GetString(part, 0, plain.ReadAtLeast(part, part.Length, false));
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException) { return null; }
        return Root().Match(start.TrimStart('\uFEFF')) switch
        {
            { Success: false } => null,
            { } root when root.Groups[1].Value == "VMAP" => "<?xml version=\"1.0\"?><vmap:VMAP xmlns:vmap=\"http://www.iab.net/videosuite/vmap\" version=\"1.0\"/>"u8.ToArray(),
            _ => "<?xml version=\"1.0\"?><VAST version=\"3.0\"></VAST>"u8.ToArray(),
        };
    }

    [GeneratedRegex("vast|vmap|\\.xml", RegexOptions.IgnoreCase)]
    private static partial Regex Hint();

    [GeneratedRegex(@"\A(?>\s+|<\?.*?\?>|<!--.*?-->|<!DOCTYPE[^>]*>)*<(?:\w+:)?(VAST|VMAP|VideoAdServingTemplate)[\s/>]", RegexOptions.Singleline, 200)]
    private static partial Regex Root();
}
