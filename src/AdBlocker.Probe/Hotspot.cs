using System.Net;
using System.Net.Sockets;
using AdBlocker.Core;

/// <summary>A pretend DNS server with the fault of the Windows hotspot. only4.test has no IPv6 address, both.test has one.</summary>
sealed class Hotspot : IAsyncDisposable
{
    private readonly UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly Task _work;
    private int _asked;

    public IPEndPoint Address => (IPEndPoint)_udp.Client.LocalEndPoint!;
    public int Asked => Volatile.Read(ref _asked);

    public Hotspot() => _work = Work();

    private async Task Work()
    {
        try
        {
            while (true)
            {
                var got = await _udp.ReceiveAsync();
                Interlocked.Increment(ref _asked);
                var question = DnsMessage.ReadQuestion(got.Buffer)!.Value;
                var there = question.Name == "both.test" ? question.Type is 1 or 28 : question.Name == "only4.test" && question.Type == 1;
                // The answer with an address is the one for a blocked name: one record that lives 60 seconds.
                var reply = there ? DnsMessage.Blocked(got.Buffer, question) : DnsMessage.Nothing(got.Buffer, question);
                if (!there) reply[3] |= (byte)(question is { Name: "broken.test", Type: 1 } ? 2 : 3);
                await _udp.SendAsync(reply, got.RemoteEndPoint);
            }
        }
        catch (Exception e) when (e is ObjectDisposedException or SocketException) { }
    }

    public async ValueTask DisposeAsync()
    {
        _udp.Dispose();
        await _work;
    }
}
