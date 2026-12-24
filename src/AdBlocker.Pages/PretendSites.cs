using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;

namespace AdBlocker.Pages;

/// <summary>For try_posts.mjs: sites answered from a folder ("host/path" with "/" as "_"), so nothing is asked of the real ones.</summary>
internal sealed class PretendSites(string folder, HttpMessageHandler real) : DelegatingHandler(real)
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
    {
        var file = Path.Combine(folder, (request.RequestUri!.Host + request.RequestUri.AbsolutePath).Replace('/', '_'));
        if (!File.Exists(file)) return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new ByteArrayContent([]) };
        var packed = new MemoryStream();
        var type = file.EndsWith(".html", StringComparison.Ordinal) ? "text/html" : file.EndsWith(".json", StringComparison.Ordinal) ? "application/json"
            : Path.GetExtension(file) switch { ".jpg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", ".webm" => "video/webm", _ => "image/gif" };
        var pack = type is "text/html" or "application/json";
        if (pack) { await using var to = new GZipStream(packed, CompressionLevel.Fastest, true); to.Write(await File.ReadAllBytesAsync(file, stop)); }
        else packed.Write(await File.ReadAllBytesAsync(file, stop));
        // Like real sites: a part of a film, if the browser asks for one. Without this Chrome now and then gives up on a film that is on a page twice.
        var (whole, first, last) = (packed.ToArray(), 0L, packed.Length - 1);
        var asked = type == "video/webm" ? request.Headers.Range?.Ranges.FirstOrDefault() : null;
        if (asked?.From is { } from && from < whole.Length) (first, last) = (from, Math.Min(asked.To ?? last, last));
        else asked = null;
        var content = new ByteArrayContent(whole, (int)first, (int)(last - first + 1));
        if (asked is not null) content.Headers.ContentRange = new ContentRangeHeaderValue(first, last, whole.Length);
        content.Headers.ContentType = new MediaTypeHeaderValue(type);
        if (pack) content.Headers.ContentEncoding.Add("gzip");
        var answer = new HttpResponseMessage(asked is null ? HttpStatusCode.OK : HttpStatusCode.PartialContent) { Content = content };
        if (type == "video/webm") answer.Headers.AcceptRanges.Add("bytes");
        if (!file.Contains("closed", StringComparison.Ordinal)) answer.Headers.TryAddWithoutValidation("Access-Control-Allow-Origin", "*");
        if (File.Exists(file + ".csp")) answer.Headers.TryAddWithoutValidation("Content-Security-Policy", await File.ReadAllTextAsync(file + ".csp", stop));
        return answer;
    }
}
