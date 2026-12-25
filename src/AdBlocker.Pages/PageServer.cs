using System.Buffers;
using System.IO.Compression;
using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using AdBlocker.Pages.Eye;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Https;
using Microsoft.Extensions.Logging;

namespace AdBlocker.Pages;

/// <summary>
/// Stands between the browser and encrypted sites, on this PC only. Sites that are left alone, and programs other than
/// the browser, are passed through unopened. Everything that is not a page or a list of adverts passes unchanged.
/// </summary>
public sealed class PageServer : IAsyncDisposable
{
    public const string ProxyFile = "/ad-blocker-ghost.pac";
    /// <summary>The whole path of the proxy file. A path that cannot be guessed keeps the sites in it from others.</summary>
    public string ProxyPath { get; set; } = ProxyFile;
    // Kestrel cannot send a header longer than one HTTP/2 frame (16,384 bytes); Gemini's security policy is. Such sites get HTTP/1.1.
    private const int LongestHeader = 16_000;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _longHeaders = new(StringComparer.OrdinalIgnoreCase);
    private const string HostKey = "ghost.host", WhyKey = "ghost.why";
    private static readonly HashSet<string> OnlyForOneHop = new(StringComparer.OrdinalIgnoreCase)
        { "Connection", "Keep-Alive", "Proxy-Connection", "Proxy-Authorization", "Proxy-Authenticate", "Transfer-Encoding", "TE", "Trailer", "Upgrade", "Host" };

    private readonly Authority _authority;
    private readonly LeaveAlone _leave;
    private readonly Func<IPEndPoint, bool> _isBrowser;
    private readonly Func<string, CancellationToken, ValueTask<bool>> _isBlocked;
    private readonly HttpMessageInvoker _web;
    private readonly WebApplication _app;

    /// <summary>For tests: how long each site took to connect.</summary>
    public static Action<string>? Trace { get; set; }
    public int Port { get; private set; }
    public bool On { get; set; } = true;
    public bool YouTube { get; set; } = true;
    public bool StopPopups { get; set; } = true;
    public bool AdultBlocked
    {
        get => _adultBlocked;
        set
        {
            if (_adultBlocked == value) return;
            _adultBlocked = value;
            // Connections that pass unopened would keep showing what is to be covered now.
            Interlocked.Exchange(ref _untilSwitched, new CancellationTokenSource()).Cancel();
        }
    }
    private volatile bool _adultBlocked;
    private CancellationTokenSource _untilSwitched = new();
    /// <summary>Adult posts on sites that are not adult as a whole.</summary>
    public AdultPosts Posts { get; } = new();
    public Watcher Watcher { get; } = new();
    private const int LargestPicture = 16 * 1024 * 1024;
    /// <summary>Why a blocked name is blocked. Without it, blocked sites just do not open.</summary>
    public Func<string, bool, ValueTask<Why>>? Reason { get; set; }
    private long _cleaned;
    public long Cleaned => Interlocked.Read(ref _cleaned);

    public PageServer(Authority authority, LeaveAlone leave, Func<IPEndPoint, bool> isBrowser, Func<string, CancellationToken, ValueTask<bool>> isBlocked, int port, Func<HttpMessageHandler, HttpMessageHandler>? pretend = null)
    {
        (_authority, _leave, _isBrowser, _isBlocked) = (authority, leave, isBrowser, isBlocked);
        _web = new HttpMessageInvoker((pretend ?? (real => real))(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false, AutomaticDecompression = DecompressionMethods.None,
            SslOptions = { RemoteCertificateValidationCallback = MayBeOpened },
            EnableMultipleHttp2Connections = true, InitialHttp2StreamWindowSize = 4 * 1024 * 1024, PooledConnectionIdleTimeout = TimeSpan.FromSeconds(60), ConnectTimeout = TimeSpan.FromSeconds(15),
            ConnectCallback = async (context, stop) => new NetworkStream(await Connect(context.DnsEndPoint.Host, context.DnsEndPoint.Port, stop), true),
        }));

        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrelCore().ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = null; // uploads of any size
            options.Limits.MinRequestBodyDataRate = null;
            options.Limits.MinResponseDataRate = null;
            options.Limits.MaxRequestHeadersTotalSize = 256 * 1024;
            options.Limits.Http2.MaxStreamsPerConnection = 250;
            options.Limits.Http2.InitialConnectionWindowSize = 4 * 1024 * 1024;
            options.Limits.Http2.InitialStreamWindowSize = 2 * 1024 * 1024;
            options.Listen(IPAddress.Loopback, port, listen =>
            {
                listen.Protocols = HttpProtocols.Http1AndHttp2;
                listen.Use(next => connection => Greet(connection, next));
                listen.UseHttps(new HttpsConnectionAdapterOptions
                {
                    ServerCertificateSelector = (connection, _) =>
                        _authority.For((string)connection!.Items[HostKey]!),
                    OnAuthenticate = (connection, tls) =>
                    {
                        if (_longHeaders.ContainsKey((string)connection.Items[HostKey]!)) tls.ApplicationProtocols = [System.Net.Security.SslApplicationProtocol.Http11];
                    },
                });
            });
        });
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.Logging.ClearProviders();
        _app = builder.Build();
        _app.Run(Forward);
    }

    public async Task Start()
    {
        await _app.StartAsync();
        Port = new Uri(_app.Urls.First()).Port;
    }

    /// <summary>Only what Windows trusts itself. A site whose certificate names a bank is not opened either; the browser then goes there itself.</summary>
    private static bool MayBeOpened(object sender, System.Security.Cryptography.X509Certificates.X509Certificate? site, System.Security.Cryptography.X509Certificates.X509Chain? chain, System.Net.Security.SslPolicyErrors errors) =>
        errors == System.Net.Security.SslPolicyErrors.None && !LeaveAlone.IsBank(site?.Subject);

    /// <summary>
    /// Tells browsers what goes through here. "DIRECT" at the end means: if this program is gone, go on without it.
    /// </summary>
    private string Pac() => $$"""
        var direct = { {{string.Join(", ", _leave.Direct.Concat(_leave.Own).Select(d => $"\"{d}\":1"))}} };
        function FindProxyForURL(url, host) {
          if (url.substring(0, 6) != "https:" || isPlainHostName(host) || /^[0-9.:\[\]]+$/.test(host)) return "DIRECT";
          if ({{AdultPosts.OnlyMediaRule}}.test(host.toLowerCase())) return "PROXY 127.0.0.1:{{Port}}; DIRECT";
          for (var h = host.toLowerCase(), at; ; h = h.substring(at + 1)) {
            if (direct.hasOwnProperty(h)) return "DIRECT";
            if ((at = h.indexOf(".")) < 0) break;
          }
          return "PROXY 127.0.0.1:{{Port}}; DIRECT";
        }
        """;

    private async Task Greet(ConnectionContext connection, ConnectionDelegate next)
    {
        try
        {
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            if (await ReadHead(connection.Transport.Input, wait.Token) is not { } head) return;
            var words = head.Split("\r\n")[0].Split(' ');
            if (words is ["GET", var file, _] && file == ProxyPath)
            {
                var pac = Pac();
                await Say(connection, $"HTTP/1.1 200 OK\r\nContent-Type: application/x-ns-proxy-autoconfig\r\nContent-Length: {pac.Length}\r\nConnection: close\r\n\r\n{pac}");
                return;
            }
            if (words is not ["CONNECT", var target, _] || target.LastIndexOf(':') is not (> 0 and var colon)
                || !int.TryParse(target.AsSpan(colon + 1), out var port) || port is < 1 or > 65535)
            {
                await Say(connection, "HTTP/1.1 400 Bad Request\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                return;
            }
            var host = target[..colon].Trim('[', ']').ToLowerInvariant();
            var isLook = host == Cleaner.LookHost;
            if (!isLook && await _isBlocked(host, wait.Token))
            {
                // The browser gets an answer from here: a page that says who blocked it, or an empty advert file.
                if (On && port == 443 && Reason is not null && connection.RemoteEndPoint is IPEndPoint asker && _isBrowser(asker) && await _authority.Prepare(host))
                {
                    var why = await Reason(host, AdultBlocked);
                    await Say(connection, "HTTP/1.1 200 OK\r\n\r\n");
                    (connection.Items[HostKey], connection.Items[WhyKey]) = (host, why);
                    await next(connection);
                    return;
                }
                await Say(connection, "HTTP/1.1 403 Blocked\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                return;
            }
            if (!On || port != 443 || _leave.Covers(host) || (!AdultBlocked && AdultPosts.IsOnlyMedia(host)) || connection.RemoteEndPoint is not IPEndPoint from || !_isBrowser(from) || !await _authority.Prepare(host))
            {
                await Tunnel(connection, host, port, wait.Token);
                return;
            }
            await Say(connection, "HTTP/1.1 200 OK\r\n\r\n");
            connection.Items[HostKey] = host;
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or ConnectionAbortedException) { return; }
        await next(connection);
    }

    /// <summary>Nothing of this request ever leaves the PC.</summary>
    private static async Task SayBlocked(HttpContext context, string host, Why why)
    {
        context.Connection.RequestClose(); // so that "Allow" works at the next try
        var response = context.Response;
        response.StatusCode = 403;
        response.Headers.CacheControl = "no-store";
        if (context.Request.Headers["Sec-Fetch-Dest"] != "document") return;
        response.Headers.ContentSecurityPolicy = "default-src 'none'; img-src data:; style-src 'unsafe-inline'";
        response.ContentType = "text/html; charset=utf-8";
        await response.WriteAsync(BlockedPage.For(host, why), context.RequestAborted);
    }

    private static async Task<string?> ReadHead(PipeReader input, CancellationToken stop)
    {
        while (true)
        {
            var got = await input.ReadAsync(stop);
            if (HeadIn(got.Buffer) is var (text, next) && text is not null)
            {
                input.AdvanceTo(next);
                return text;
            }
            var end = got.IsCompleted || got.Buffer.Length > 16 * 1024;
            input.AdvanceTo(got.Buffer.Start, got.Buffer.End);
            if (end) return null;
        }
    }

    private static (string? Text, SequencePosition Next) HeadIn(ReadOnlySequence<byte> buffer)
    {
        var reader = new SequenceReader<byte>(buffer);
        return reader.TryReadTo(out ReadOnlySequence<byte> head, "\r\n\r\n"u8) ? (Encoding.Latin1.GetString(head), reader.Position) : (null, default);
    }

    private static async Task Say(ConnectionContext connection, string text) =>
        await connection.Transport.Output.WriteAsync(Encoding.Latin1.GetBytes(text));

    /// <summary>IPv4 first: on some lines IPv6 connects and then hangs, and a browser would have gone around that by itself.</summary>
    private static async Task<Socket> Connect(string host, int port, CancellationToken stop)
    {
        var addresses = await Dns.GetHostAddressesAsync(host, stop);
        Exception problem = new SocketException((int)SocketError.HostNotFound);
        foreach (var address in addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).Take(4))
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
            wait.CancelAfter(5000);
            try { await socket.ConnectAsync(address, port, wait.Token); return socket; }
            catch (Exception e) when (e is SocketException or OperationCanceledException)
            {
                socket.Dispose();
                stop.ThrowIfCancellationRequested();
                problem = e;
            }
        }
        throw problem;
    }

    /// <summary>Passes the bytes on, still encrypted.</summary>
    private async Task Tunnel(ConnectionContext connection, string host, int port, CancellationToken connecting)
    {
        Socket site;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try { site = await Connect(host, port, connecting); Trace?.Invoke($"{host} {clock.ElapsedMilliseconds} ms"); }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            await Say(connection, "HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            return;
        }
        await Say(connection, "HTTP/1.1 200 OK\r\n\r\n");
        await using var stream = new NetworkStream(site, true);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(connection.ConnectionClosed, AdultPosts.IsOnlyMedia(host) ? _untilSwitched.Token : default);
        var up = connection.Transport.Input.CopyToAsync(stream, stop.Token);
        var down = stream.CopyToAsync(connection.Transport.Output, stop.Token);
        await Task.WhenAny(up, down);
        // One side may still be sending its last bytes.
        await Task.WhenAny(Task.WhenAll(up, down), Task.Delay(2000));
        stop.Cancel();
        try { await Task.WhenAll(up, down); }
        catch (Exception e) when (e is IOException or OperationCanceledException or SocketException or ConnectionAbortedException or ObjectDisposedException) { }
    }

    private async Task Forward(HttpContext context)
    {
        var request = context.Request;
        var host = request.Host.Host.ToLowerInvariant();
        if (context.Features.Get<IConnectionItemsFeature>()?.Items.TryGetValue(WhyKey, out var why) == true)
        {
            var items = context.Features.Get<IConnectionItemsFeature>()!.Items;
            if (!host.Equals(items[HostKey] as string, StringComparison.OrdinalIgnoreCase)) context.Response.StatusCode = 421;
            else if ((Why)why! == Why.Advert && request.Headers["Sec-Fetch-Dest"] != "document") await StandIn.Answer(context);
            else await SayBlocked(context, host, (Why)why!);
            return;
        }
        if (host == Cleaner.LookHost)
        {
            await LookAtFrame(context);
            return;
        }
        // Pages opened before an update still send frames to the site itself. They must not get there.
        if (request.Path.Value?.StartsWith(Cleaner.OldLook, StringComparison.Ordinal) == true)
        {
            context.Response.StatusCode = 410;
            return;
        }
        // A browser may use one connection for several names of a site, but never for one that is left alone.
        if (host.Length == 0 || _leave.Covers(host))
        {
            context.Connection.RequestClose();
            context.Response.StatusCode = 421; // ask again on a connection of its own
            return;
        }
        var kind = request.Headers["Sec-Fetch-Dest"].ToString();
        var isPage = request.Method == "GET" && kind is "document" or "iframe" or "frame";
        // Pictures are looked at while the 18+ switch is on, once for each address.
        var mayShow = AdultBlocked && request.Method == "GET" && kind is "image" or "empty" or "document" && !IsLeftAlone(request.Headers.Referer.ToString());
        var address = host + RawTarget(context);
        var seen = mayShow ? Watcher.Before(address) : null;
        if (seen == true || (AdultBlocked && Posts.Covers(host, request.Path.Value ?? "")))
        {
            await AdultPosts.Answer(context);
            return;
        }
        var listsPosts = AdultBlocked && AdultPosts.Lists(host, request.Path.Value ?? "", isPage);
        var listsAdverts = YouTube && Cleaner.ListsAdverts(host, request.Path.Value ?? "");
        var upgrade = context.Features.Get<IHttpUpgradeFeature>() is { IsUpgradableRequest: true } feature ? feature : null;

        using var message = new HttpRequestMessage(new HttpMethod(request.Method), $"https://{request.Host}{RawTarget(context)}")
        {
            Version = upgrade is null ? HttpVersion.Version20 : HttpVersion.Version11, VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
        };
        if (request.ContentLength > 0 || (request.ContentLength is null && context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true && upgrade is null))
            message.Content = new StreamContent(request.Body);
        else if (request.ContentLength == 0) message.Content = new ByteArrayContent([]);
        foreach (var (name, values) in request.Headers)
        {
            if (OnlyForOneHop.Contains(name) || name.StartsWith(':')) continue;
            if (name.Equals("Accept-Encoding", StringComparison.OrdinalIgnoreCase) && (isPage || listsAdverts || listsPosts)) continue;
            // HTTP/2 splits cookies into several lines, but older servers expect one.
            // A picture from before the switch was on has to come once more, and in a form that can be read here.
            if (mayShow && kind == "image" && seen is null && name is "If-None-Match" or "If-Modified-Since") continue;
            if (mayShow && kind == "image" && name.Equals("Accept", StringComparison.OrdinalIgnoreCase))
            {
                message.Headers.TryAddWithoutValidation(name, Watcher.Readable(values.ToString()));
                continue;
            }
            var one = name.Equals("Cookie", StringComparison.OrdinalIgnoreCase) ? [string.Join("; ", values.ToArray())] : values.ToArray();
            if (!message.Headers.TryAddWithoutValidation(name, one)) message.Content?.Headers.TryAddWithoutValidation(name, one);
        }
        // Some answers are looked into, and this packing cannot be opened here.
        if (kind == "empty" && message.Headers.TryGetValues("Accept-Encoding", out var packings) && packings.Any(p => p.Contains("zstd", StringComparison.OrdinalIgnoreCase)))
        {
            message.Headers.Remove("Accept-Encoding");
            message.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, br");
        }
        if (isPage || listsAdverts || listsPosts) message.Headers.TryAddWithoutValidation("Accept-Encoding", "gzip, br");
        if (upgrade is not null)
        {
            message.Headers.TryAddWithoutValidation("Connection", "Upgrade");
            message.Headers.TryAddWithoutValidation("Upgrade", request.Headers.Upgrade.ToString());
        }

        HttpResponseMessage answer;
        try { answer = await _web.SendAsync(message, context.RequestAborted); }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
        {
            if (context.RequestAborted.IsCancellationRequested) return;
            // Also a wrong certificate ends here. The browser then goes there itself and shows its own warning.
            _leave.Learn(host, e.InnerException is not System.Security.Authentication.AuthenticationException);
            // A form can be sent once more only if nothing of it has left yet.
            var nothingSent = e is HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError or HttpRequestError.NameResolutionError };
            AskAgain(context, isPage || (nothingSent && kind is "document" or "iframe" or "frame"));
            return;
        }
        using (answer)
        {
            // "Are you a robot?" is a sign that the site wants the browser itself.
            if (isPage && answer.Headers.Contains("cf-mitigated"))
            {
                _leave.Learn(host, false);
                AskAgain(context, true);
                return;
            }
            var tooLong = HttpProtocol.IsHttp2(request.Protocol) && answer.Headers.NonValidated.Concat(answer.Content.Headers.NonValidated).Any(h => IsTooLong(h.Key, h.Value));
            if (tooLong)
            {
                if (_longHeaders.Count < 5000) _longHeaders[host] = true;
                if (isPage)
                {
                    AskAgain(context, true); // on a new connection, which takes headers of any length
                    return;
                }
            }
            var response = context.Response;
            response.StatusCode = (int)answer.StatusCode;
            CopyHeaders(answer, response, tooLong);
            if (upgrade is not null && answer.StatusCode == HttpStatusCode.SwitchingProtocols)
            {
                await Join(upgrade, answer, response, context.RequestAborted);
                return;
            }

            var type = answer.Content.Headers.ContentType;
            var encoding = string.Join(",", answer.Content.Headers.ContentEncoding);
            var change = answer.StatusCode == HttpStatusCode.OK && encoding is "" or "gzip" or "br"
                && (listsAdverts || (isPage && type?.MediaType == "text/html" && type.CharSet?.StartsWith("utf-16", StringComparison.OrdinalIgnoreCase) != true));
            await using var body = await answer.Content.ReadAsStreamAsync(context.RequestAborted);
            if (!change && answer.StatusCode == HttpStatusCode.OK && VideoAdverts.MayBe(kind, type?.MediaType, RawTarget(context), answer.Content.Headers.ContentLength) && !IsLeftAlone(request.Headers.Origin.ToString()))
            {
                var (start, all) = await VideoAdverts.Read(body, context.RequestAborted);
                if (VideoAdverts.EmptyFor(start, encoding) is { } empty)
                {
                    response.Headers.Remove("Content-Encoding");
                    response.ContentLength = empty.Length;
                    await response.Body.WriteAsync(empty, context.RequestAborted);
                    Interlocked.Increment(ref _cleaned);
                    return;
                }
                await response.Body.WriteAsync(start, context.RequestAborted);
                if (all) return;
            }
            if (listsPosts && answer.StatusCode == HttpStatusCode.OK && encoding is "" or "gzip" or "br" && (change || type?.MediaType?.EndsWith("json", StringComparison.Ordinal) == true))
            {
                // Read as a whole before it goes on, so that the pictures are known before the browser asks for them.
                var (packed, all) = await ReadAll(body, AdultPosts.LargestList, context.RequestAborted);
                if (all && await Unpack(packed, encoding, context.RequestAborted) is { } text) Posts.Learn(text, isPage);
                await using Stream again = all ? new MemoryStream(packed) : new Joined(packed, body);
                if (change) await SendChanged(context, again, encoding, host, listsAdverts);
                else await again.CopyToAsync(response.Body, context.RequestAborted);
                return;
            }
            if (mayShow && seen is null && answer.StatusCode == HttpStatusCode.OK && encoding.Length == 0 && type?.MediaType is "image/jpeg" or "image/jpg" or "image/pjpeg" or "image/png" or "image/webp" or "image/gif" or "image/bmp" or "image/avif"
                && answer.Content.Headers.ContentLength is null or (> 1500 and < LargestPicture))
            {
                // Many large pictures at once wait at the site, not in the memory of this PC.
                using var room = await Watcher.Room(answer.Content.Headers.ContentLength, context.RequestAborted);
                var (file, all) = await ReadAll(body, LargestPicture, context.RequestAborted);
                if (all && await Watcher.IsAdult(file, address, AdultPosts.IsPostedByAnyone(host), context.RequestAborted))
                {
                    Posts.Mark(host, request.Path.Value ?? "");
                    response.Headers.Clear();
                    await AdultPosts.Answer(context);
                    return;
                }
                await response.Body.WriteAsync(file, context.RequestAborted);
                if (!all) await body.CopyToAsync(response.Body, context.RequestAborted);
                return;
            }
            if (change) await SendChanged(context, body, encoding, host, listsAdverts);
            else await body.CopyToAsync(response.Body, context.RequestAborted);
        }
    }

    /// <summary>"1" for a frame that shows a naked person or sex. The name it is sent to exists only here, so without this program it goes nowhere.</summary>
    private async Task LookAtFrame(HttpContext context)
    {
        var (request, response) = (context.Request, context.Response);
        response.Headers.CacheControl = "no-store";
        if (request.Headers.Origin.ToString() is { Length: > 0 } origin) response.Headers.AccessControlAllowOrigin = origin;
        if (request.Method != "POST" || request.Path.Value != Cleaner.LookPath) { response.StatusCode = 410; return; }
        var (frame, all) = await ReadAll(request.Body, 400 * 1024, context.RequestAborted);
        var adult = all && AdultBlocked && await Watcher.IsAdult(frame, null, AdultPosts.IsPostedByAnyone(request.QueryString.Value?.TrimStart('?') ?? ""), context.RequestAborted);
        response.ContentType = "text/plain";
        await response.WriteAsync(adult ? "1" : "0", context.RequestAborted);
    }

    private static async Task<(byte[] Start, bool All)> ReadAll(Stream body, int largest, CancellationToken stop)
    {
        var start = new MemoryStream();
        var part = new byte[64 * 1024];
        while (start.Length < largest)
        {
            var got = await body.ReadAsync(part, stop);
            if (got == 0) return (start.ToArray(), true);
            start.Write(part, 0, got);
        }
        return (start.ToArray(), false);
    }

    private static async Task<byte[]?> Unpack(byte[] packed, string encoding, CancellationToken stop)
    {
        if (encoding.Length == 0) return packed;
        try
        {
            await using Stream plain = encoding == "br" ? new BrotliStream(new MemoryStream(packed), CompressionMode.Decompress) : new GZipStream(new MemoryStream(packed), CompressionMode.Decompress);
            var (text, all) = await ReadAll(plain, AdultPosts.LargestList, stop);
            return all ? text : null;
        }
        catch (Exception e) when (e is InvalidDataException or InvalidOperationException) { return null; }
    }

    /// <summary>What was read already, then the rest.</summary>
    private sealed class Joined(byte[] start, Stream rest) : Stream
    {
        private int _at;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken stop = default)
        {
            if (_at == start.Length) return await rest.ReadAsync(buffer, stop);
            var count = Math.Min(buffer.Length, start.Length - _at);
            start.AsMemory(_at, count).CopyTo(buffer);
            _at += count;
            return count;
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>True if the page that asks is a site the user wants to be left as it is.</summary>
    private bool IsLeftAlone(string origin) =>
        Uri.TryCreate(origin, UriKind.Absolute, out var from) && _leave.Own.Any(o => from.Host == o || from.Host.EndsWith("." + o, StringComparison.Ordinal));

    /// <summary>Changes the answer while it passes, so the browser can start with the first part at once.</summary>
    private async Task SendChanged(HttpContext context, Stream body, string encoding, string host, bool listsAdverts)
    {
        await using Stream plain = encoding switch { "gzip" => new GZipStream(body, CompressionMode.Decompress), "br" => new BrotliStream(body, CompressionMode.Decompress), _ => body };
        var response = context.Response;
        response.Headers.Remove("Content-Encoding");
        response.Headers.Remove("Content-Length");
        response.Headers.Remove("Content-Security-Policy-Report-Only"); // it would tell the site about the style
        string? nonce = null;
        if (!listsAdverts && response.Headers.ContentSecurityPolicy is { Count: > 0 } rules)
        {
            var made = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
            var changed = rules.Select(r => Cleaner.OpenFor(r ?? "", made)).ToArray();
            if (AdultBlocked || (YouTube && Cleaner.IsYouTube(host)))
                changed = changed.Select(c => (Cleaner.OpenFor(c.Rule, made, "script"), c.UsesNonce) is var (more, used) ? (more.Rule, more.UsesNonce || used) : c).ToArray();
            if (changed.Any(c => c.UsesNonce)) nonce = made;
            response.Headers.ContentSecurityPolicy = changed.Select(c => AdultBlocked ? Cleaner.MayAskHere(c.Rule) : c.Rule).ToArray();
        }

        var popups = StopPopups && !listsAdverts && Cleaner.MayOpenAdverts(host, response.Headers.ContentSecurityPolicy);
        var clean = YouTube && Cleaner.IsYouTube(host);
        var styled = listsAdverts;
        var bank = listsAdverts || AdultPosts.IsPostedByAnyone(host) ? null : new BankPage(context.Request.Path.Value is null or "" or "/");
        var noAvif = AdultBlocked && !listsAdverts && !Watcher.ReadsAvif;
        var buffer = new byte[64 * 1024];
        var held = 0; // bytes at the start of the buffer that wait for what comes next
        while (true)
        {
            var got = await plain.ReadAsync(buffer.AsMemory(held), context.RequestAborted);
            var length = held + got;
            if (clean) Cleaner.RemoveYouTubeAdverts(buffer.AsSpan(0, length));
            if (noAvif) Cleaner.RemoveAvif(buffer.AsSpan(0, length));
            bank?.Read(buffer.AsSpan(held, got));
            ReadOnlyMemory<byte> ready = buffer.AsMemory(0, length);
            if (!styled)
            {
                var page = Cleaner.AddStyle(buffer.AsSpan(0, length).ToArray(), host, nonce, AdultBlocked, popups, clean);
                styled = page.Length > length || length == buffer.Length;
                if (!styled && got > 0) { held = length; continue; } // the head has not come yet
                ready = page;
            }
            // A name can lie across two parts, so the last few bytes wait.
            held = got > 0 && (clean || noAvif) ? Math.Min(Cleaner.LongestName, length) : 0;
            await response.Body.WriteAsync(ready[..^held], context.RequestAborted);
            if (got == 0) break;
            buffer.AsSpan(length - held, held).CopyTo(buffer);
        }
        Interlocked.Increment(ref _cleaned);
        if (bank?.Found != true) return;
        // From here on the browser goes there itself.
        _leave.LearnBank(host);
        context.Connection.RequestClose();
    }

    /// <summary>The next connection to this site is passed through, so the browser only has to try once more.</summary>
    private static void AskAgain(HttpContext context, bool isPage)
    {
        context.Connection.RequestClose();
        context.Response.StatusCode = isPage ? 307 : 502;
        if (isPage) context.Response.Headers.Location = $"https://{context.Request.Host}{RawTarget(context)}";
        context.Response.Headers.CacheControl = "no-store";
    }

    private static string RawTarget(HttpContext context)
    {
        var raw = context.Features.Get<IHttpRequestFeature>()!.RawTarget;
        return raw.StartsWith('/') ? raw : "/";
    }

    private static bool IsTooLong(string name, HeaderStringValues values) => values.Any(v => name.Length + v.Length > LongestHeader);

    private static void CopyHeaders(HttpResponseMessage answer, HttpResponse response, bool withoutLong)
    {
        foreach (var (name, values) in answer.Headers.NonValidated.Concat(answer.Content.Headers.NonValidated))
        {
            // Alt-Svc would send the browser around this program.
            if (OnlyForOneHop.Contains(name) || name.Equals("Alt-Svc", StringComparison.OrdinalIgnoreCase)) continue;
            if (withoutLong && IsTooLong(name, values)) continue; // not a page, and the browser would get nothing at all
            response.Headers[name] = values.ToArray();
        }
    }

    /// <summary>A WebSocket: after the handshake both sides talk freely.</summary>
    private static async Task Join(IHttpUpgradeFeature upgrade, HttpResponseMessage answer, HttpResponse response, CancellationToken stop)
    {
        response.Headers.Connection = "Upgrade";
        response.Headers.Upgrade = answer.Headers.Upgrade.ToString();
        await using var browser = await upgrade.UpgradeAsync();
        await using var site = await answer.Content.ReadAsStreamAsync(stop);
        using var end = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var up = Relay(browser, site, end.Token);
        var down = Relay(site, browser, end.Token);
        await Task.WhenAny(up, down);
        end.Cancel();
        try { await Task.WhenAll(up, down); } catch (Exception e) when (e is IOException or OperationCanceledException) { }
    }

    private static async Task Relay(Stream from, Stream to, CancellationToken stop)
    {
        var part = new byte[16 * 1024];
        int got;
        while ((got = await from.ReadAsync(part, stop)) > 0)
        {
            await to.WriteAsync(part.AsMemory(0, got), stop);
            await to.FlushAsync(stop);
        }
    }

    public async ValueTask DisposeAsync()
    {
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { await _app.StopAsync(wait.Token); } catch (OperationCanceledException) { }
        await _app.DisposeAsync();
        _web.Dispose();
    }
}
