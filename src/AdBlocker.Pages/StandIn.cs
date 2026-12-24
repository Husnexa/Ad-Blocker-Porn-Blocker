using System.Text;
using Microsoft.AspNetCore.Http;

namespace AdBlocker.Pages;

/// <summary>
/// Answers in place of a blocked advert server, on this PC only. Some sites do not start their video when an advert file
/// is refused, so they get an empty one: it loads without an error and shows nothing.
/// </summary>
public static class StandIn
{
    private static readonly byte[] Dot = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    // The few scripts whose functions sites call afterwards.
    private const string AdSense = """
        (() => {
          const done = () => document.querySelectorAll('ins.adsbygoogle:not([data-adsbygoogle-status])').forEach(e => {
            e.setAttribute('data-adsbygoogle-status', 'done'); e.setAttribute('data-ad-status', 'unfilled');
          });
          window.adsbygoogle = { loaded: true, push() { done(); return 1; } };
          done();
        })();
        """;

    private const string PublisherTag = """
        (() => {
          const none = () => null, list = () => [], self = {};
          const slot = () => new Proxy({}, { get: (at, key) => key === 'then' ? undefined : /^get(SlotElementId|AdUnitPath)$/.test(key) ? () => '' : /^get.*(Keys|Sizes|Targeting|Categories)$/.test(key) ? list : /^get/.test(key) ? none : function () { return this; } });
          const service = new Proxy(self, { get: (at, key) => key === 'then' ? undefined : key === 'getSlots' || /Keys$|^getTargeting$/.test(key) ? list : /^get|^is/.test(key) ? none : () => service });
          const old = window.googletag?.cmd ?? [], run = f => { try { f(); } catch (e) { console.error(e); } };
          const sizes = { addSize() { return this; }, build: list };
          window.googletag = Object.assign(window.googletag ?? {}, {
            apiReady: true, pubadsReady: true, cmd: { push: (...all) => { all.forEach(run); return 1; } },
            pubads: () => service, companionAds: () => service, content: () => service, defineSlot: slot, defineOutOfPageSlot: slot,
            sizeMapping: () => sizes, display() {}, enableServices() {}, destroySlots: () => true, disablePublisherConsole() {}, setAdIframeTitle() {}, getVersion: () => '',
          });
          old.forEach(run);
        })();
        """;

    // Some sites go on only when their visit has been counted.
    private const string Counter = """
        (() => {
          const name = window.GoogleAnalyticsObject || 'ga', old = window[name]?.q ?? [];
          const tracker = { get() {}, set() {}, send() {} };
          const ga = (...all) => {
            const last = all.at(-1);
            if (typeof all[0] === 'function') setTimeout(all[0], 0, tracker);
            else if (typeof last?.hitCallback === 'function') setTimeout(last.hitCallback, 0);
          };
          Object.assign(ga, { create: () => tracker, getByName: () => tracker, getAll: () => [tracker], remove() {}, loaded: true });
          window[name] = ga;
          old.forEach(all => ga(...all));
        })();
        """;

    private static string ScriptFor(string path) =>
        path.EndsWith("/adsbygoogle.js", StringComparison.Ordinal) ? AdSense
        : path.EndsWith("/gpt.js", StringComparison.Ordinal) ? PublisherTag
        : path.EndsWith("/analytics.js", StringComparison.Ordinal) ? Counter
        : "";

    /// <summary>Type and content for what the page asked for. No type: it is refused as before.</summary>
    public static (string? Type, byte[] Content) For(string asksFor, string path) => asksFor switch
    {
        "script" => ("text/javascript; charset=utf-8", Encoding.UTF8.GetBytes(ScriptFor(path))),
        "image" => ("image/gif", Dot),
        "style" => ("text/css", []),
        "iframe" or "frame" => ("text/html; charset=utf-8", "<!DOCTYPE html><title></title>"u8.ToArray()),
        "empty" when path.Contains("vast", StringComparison.OrdinalIgnoreCase) || path.Contains("/gampad/", StringComparison.Ordinal) => ("text/xml; charset=utf-8", "<?xml version=\"1.0\"?><VAST version=\"3.0\"></VAST>"u8.ToArray()),
        "empty" when path.EndsWith(".js", StringComparison.Ordinal) => ("text/javascript; charset=utf-8", Encoding.UTF8.GetBytes(ScriptFor(path))),
        "empty" => ("text/plain", []),
        _ => (null, []),
    };

    /// <summary>Nothing of this request ever leaves the PC.</summary>
    public static async Task Answer(HttpContext context)
    {
        var (request, response) = (context.Request, context.Response);
        response.Headers.CacheControl = "no-store"; // so that "Allow" works at once
        if (request.Headers.Origin.ToString() is { Length: > 0 } origin)
        {
            response.Headers.AccessControlAllowOrigin = origin;
            if (origin != "null") response.Headers.AccessControlAllowCredentials = "true";
            response.Headers.Vary = "Origin";
        }
        response.Headers["Cross-Origin-Resource-Policy"] = "cross-origin";
        if (request.Method == "OPTIONS")
        {
            response.StatusCode = 204;
            response.Headers.AccessControlAllowMethods = request.Headers.AccessControlRequestMethod;
            response.Headers.AccessControlAllowHeaders = request.Headers.AccessControlRequestHeaders;
            return;
        }
        var (type, content) = For(request.Headers["Sec-Fetch-Dest"].ToString(), request.Path.Value ?? "");
        if (type is null) { response.StatusCode = 403; return; }
        response.ContentType = type;
        response.ContentLength = content.Length;
        if (request.Method != "HEAD") await response.Body.WriteAsync(content, context.RequestAborted);
    }
}
