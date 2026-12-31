using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace AdBlocker.Core;

/// <summary>
/// Answers the DNS questions of this PC. Blocked names get an empty answer at once,
/// everything else goes to the DNS servers the PC used before and is remembered for its lifetime.
/// Listens on this PC only, never on the network.
/// </summary>
public sealed class DnsServer : IAsyncDisposable
{
    private const int CacheLimit = 5000;
    private const uint LongestCacheSeconds = 3600;
    private static readonly TimeSpan UpstreamWait = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ClientWait = TimeSpan.FromSeconds(10);

    private readonly Rules _rules;
    private volatile IPEndPoint[] _upstreams;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentDictionary<string, Remembered> _cache = new();
    private readonly SemaphoreSlim _room = new(512);
    private readonly List<Socket> _udp = [];
    private readonly List<TcpListener> _tcp = [];
    private readonly ConcurrentDictionary<IPEndPoint, (int Count, long At)> _silent = new();
    private Task _work = Task.CompletedTask;
    private long _asked, _blocked;

    private sealed record Remembered(byte[] Reply, int[] Lifetimes, long SavedAt, long EndsAt);

    public long Asked => Interlocked.Read(ref _asked);
    public long Blocked => Interlocked.Read(ref _blocked);
    public IPEndPoint Address { get; }
    /// <summary>False where Windows has no IPv6 or another program has that address.</summary>
    public bool HearsV6 { get; }

    /// <summary>Raised for each blocked name, on a background thread.</summary>
    public event Action<string>? NameBlocked;

    public DnsServer(Rules rules, IEnumerable<IPEndPoint> upstreams, int port = 53)
    {
        _rules = rules;
        _upstreams = upstreams.ToArray();

        Address = Open(IPAddress.Loopback, port);
        try { Open(IPAddress.IPv6Loopback, Address.Port); HearsV6 = true; }
        catch (SocketException) { }
    }

    private IPEndPoint Open(IPAddress here, int port)
    {
        var udp = new Socket(here.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            // Without this, Windows reports a client that has gone as an error on the next receive.
            const int ignoreGoneClients = -1744830452; // SIO_UDP_CONNRESET
            udp.IOControl(ignoreGoneClients, new byte[4], null);
            udp.Bind(new IPEndPoint(here, port));
            var address = (IPEndPoint)udp.LocalEndPoint!;
            var tcp = new TcpListener(address);
            tcp.Start();
            _udp.Add(udp);
            _tcp.Add(tcp);
            return address;
        }
        catch
        {
            udp.Dispose();
            throw;
        }
    }

    public void Start() => _work = Task.WhenAll([.. _udp.Select(ListenUdp), .. _tcp.Select(ListenTcp)]);

    /// <summary>Another network has other servers, and its answers may differ too.</summary>
    public void UseUpstreams(IEnumerable<IPEndPoint> upstreams)
    {
        var wanted = upstreams.ToArray();
        if (wanted.SequenceEqual(_upstreams)) return;
        _upstreams = wanted;
        _silent.Clear();
        ClearCache();
    }

    /// <summary>Forget remembered answers.</summary>
    public void ClearCache() => _cache.Clear();

    private async Task ListenUdp(Socket udp)
    {
        var buffer = new byte[4096];
        var anyone = new IPEndPoint(udp.AddressFamily == AddressFamily.InterNetwork ? IPAddress.Any : IPAddress.IPv6Any, 0);
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var got = await udp.ReceiveFromAsync(buffer, SocketFlags.None, anyone, _stop.Token);
                var query = buffer.AsSpan(0, got.ReceivedBytes).ToArray();
                await _room.WaitAsync(_stop.Token);
                _ = ReplyUdp(udp, query, got.RemoteEndPoint);
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { }
        }
    }

    private async Task ReplyUdp(Socket udp, byte[] query, EndPoint client)
    {
        try
        {
            if (await Answer(query) is not { } reply) return;
            if (reply.Length > DnsMessage.UdpLimit(query) && DnsMessage.ReadQuestion(query) is { } question)
                reply = DnsMessage.Cut(query, question);
            await udp.SendToAsync(reply, SocketFlags.None, client, _stop.Token);
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or OperationCanceledException) { }
        finally { _room.Release(); }
    }

    private async Task ListenTcp(TcpListener tcp)
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var client = await tcp.AcceptTcpClientAsync(_stop.Token);
                _ = ReplyTcp(client);
            }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { }
        }
    }

    private async Task ReplyTcp(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                while (true)
                {
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                    wait.CancelAfter(ClientWait);
                    var query = await ReadFramed(stream, wait.Token);
                    if (await Answer(query) is not { } reply) return;
                    await WriteFramed(stream, reply, wait.Token);
                }
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or OperationCanceledException) { }
        }
    }

    /// <summary>The reply to a query, or null if it is not one.</summary>
    public async Task<byte[]?> Answer(byte[] query)
    {
        if (query.Length < DnsMessage.HeaderSize || DnsMessage.IsReply(query)) return null;
        if (DnsMessage.ReadQuestion(query) is not { } question) return null;
        Interlocked.Increment(ref _asked);

        if (_rules.IsBlocked(question.Name))
        {
            Interlocked.Increment(ref _blocked);
            NameBlocked?.Invoke(question.Name);
            return DnsMessage.Blocked(query, question);
        }
        return await Look(query, question);
    }

    private async Task<byte[]> Look(byte[] query, DnsMessage.Question question)
    {
        // Everything but the number of the query: the same question in the same form.
        var key = Convert.ToBase64String(query, 2, query.Length - 2);
        if (FromCache(key, DnsMessage.Id(query)) is { } known) return known;

        foreach (var upstream in _upstreams.OrderBy(IsSilent)) // the order stays the same otherwise
        {
            if (await Ask(upstream, query, question) is not { } reply)
            {
                _silent.AddOrUpdate(upstream, (1, Environment.TickCount64), (_, before) => (before.Count + 1, Environment.TickCount64));
                continue;
            }
            _silent.TryRemove(upstream, out _);
            if (DnsMessage.Code(reply) == 3 && question.Type != DnsMessage.TypeA && await HasAddress(query, question) is { } seconds)
            {
                reply = DnsMessage.Nothing(query, question);
                Keep(key, reply, [], seconds);
                return reply;
            }
            Remember(key, reply);
            return reply;
        }
        return DnsMessage.Failed(query, question);
    }

    /// <summary>
    /// The hotspot of Windows says "no such name" when a name only has no address of the wanted kind, such as github.com with IPv6.
    /// Windows then takes the whole name for missing. So the ordinary address is looked up before that is believed.
    /// </summary>
    /// <returns>How many seconds that address lives, or null if there is none.</returns>
    private async Task<uint?> HasAddress(byte[] query, DnsMessage.Question question)
    {
        var reply = await Look(DnsMessage.ForAddress(query, question), question with { Type = DnsMessage.TypeA });
        return DnsMessage.Code(reply) == 0 && DnsMessage.Answers(reply) > 0 ? DnsMessage.Lifetimes(reply)?.Shortest : null;
    }

    /// <summary>A server that did not answer three times in a row comes last for half a minute, so not every site waits for it.</summary>
    private bool IsSilent(IPEndPoint upstream) => _silent.TryGetValue(upstream, out var s) && s.Count >= 3 && Environment.TickCount64 - s.At < 30_000;

    private async Task<byte[]?> Ask(IPEndPoint upstream, byte[] query, DnsMessage.Question question)
    {
        // An own random number and an own port for each question make forged answers hard.
        var outgoing = (byte[])query.Clone();
        var id = (ushort)RandomNumberGenerator.GetInt32(65536);
        DnsMessage.SetId(outgoing, id);
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        wait.CancelAfter(UpstreamWait);
        try
        {
            using var socket = new Socket(upstream.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            await socket.ConnectAsync(upstream, wait.Token);
            await socket.SendAsync(outgoing, SocketFlags.None, wait.Token);
            var buffer = new byte[65535];
            while (true)
            {
                var length = await socket.ReceiveAsync(buffer, SocketFlags.None, wait.Token);
                if (!Fits(buffer.AsSpan(0, length), id, question)) continue;
                var reply = buffer.AsSpan(0, length).ToArray();
                if (DnsMessage.IsCut(reply))
                {
                    using var tcp = new TcpClient(upstream.AddressFamily);
                    await tcp.ConnectAsync(upstream, wait.Token);
                    var stream = tcp.GetStream();
                    await WriteFramed(stream, outgoing, wait.Token);
                    reply = await ReadFramed(stream, wait.Token);
                    if (!Fits(reply, id, question)) return null;
                }
                DnsMessage.SetId(reply, DnsMessage.Id(query));
                return reply;
            }
        }
        catch (Exception e) when (e is SocketException or IOException or OperationCanceledException) { return null; }
    }

    private static bool Fits(ReadOnlySpan<byte> reply, ushort id, DnsMessage.Question question) =>
        reply.Length >= DnsMessage.HeaderSize && DnsMessage.IsReply(reply) && DnsMessage.Id(reply) == id
        && DnsMessage.ReadQuestion(reply) is { } answered && answered.Type == question.Type
        && answered.Name.Equals(question.Name, StringComparison.OrdinalIgnoreCase);

    private byte[]? FromCache(string key, ushort id)
    {
        if (!_cache.TryGetValue(key, out var known)) return null;
        var now = Environment.TickCount64;
        if (now >= known.EndsAt)
        {
            _cache.TryRemove(key, out _);
            return null;
        }
        var reply = (byte[])known.Reply.Clone();
        DnsMessage.SetId(reply, id);
        var age = (uint)((now - known.SavedAt) / 1000);
        foreach (var at in known.Lifetimes)
        {
            var left = BinaryPrimitives.ReadUInt32BigEndian(reply.AsSpan(at));
            BinaryPrimitives.WriteUInt32BigEndian(reply.AsSpan(at), left > age ? left - age : 0);
        }
        return reply;
    }

    private void Remember(string key, byte[] reply)
    {
        // 0 is an answer, 3 is "no such name". Errors are asked again.
        if (DnsMessage.Code(reply) is not (0 or 3) || DnsMessage.Lifetimes(reply) is not { } found) return;
        Keep(key, reply, found.Offsets, found.Shortest);
    }

    private void Keep(string key, byte[] reply, int[] lifetimes, uint seconds)
    {
        if (seconds == 0) return;
        var now = Environment.TickCount64;
        if (_cache.Count >= CacheLimit)
        {
            foreach (var old in _cache) if (now >= old.Value.EndsAt) _cache.TryRemove(old.Key, out _);
            if (_cache.Count >= CacheLimit) _cache.Clear();
        }
        _cache[key] = new Remembered((byte[])reply.Clone(), lifetimes, now,
            now + Math.Min(seconds, LongestCacheSeconds) * 1000L);
    }

    private static async Task<byte[]> ReadFramed(Stream stream, CancellationToken stop)
    {
        var size = new byte[2];
        await stream.ReadExactlyAsync(size, stop);
        var message = new byte[BinaryPrimitives.ReadUInt16BigEndian(size)];
        await stream.ReadExactlyAsync(message, stop);
        return message;
    }

    private static async Task WriteFramed(Stream stream, byte[] message, CancellationToken stop)
    {
        var framed = new byte[message.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(framed, (ushort)message.Length);
        message.CopyTo(framed, 2);
        await stream.WriteAsync(framed, stop);
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _udp.ForEach(u => u.Dispose());
        _tcp.ForEach(t => t.Stop());
        await _work;
    }
}
