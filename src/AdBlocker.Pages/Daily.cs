using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdBlocker.Core;

namespace AdBlocker.Pages;

/// <summary>
/// The page cleaner as it runs every day: follows the options of the card, and ends itself when it is switched off,
/// so that it weighs nothing then.
/// </summary>
public sealed class Daily(string folder, string keys, IWindowsSide windows, ISigner signer)
{
    private const int UsualPort = 47913;
    private readonly string _options = Path.Combine(folder, "options.json");
    private readonly LeaveAlone _leave = new(Path.Combine(Options.Folder, "banks.txt"));
    private readonly Reasons _reasons = new(Path.Combine(AppContext.BaseDirectory, "lists", "adult", "sites.bin"));

    public async Task Run(CancellationToken stop)
    {
        var options = Options.Load(_options);
        // The service makes the certificate, and may still be starting.
        byte[]? made = null;
        while (options.CleanPages && (made = await signer.Root()) is null)
        {
            Leave();
            try { await Task.Delay(2000, stop); } catch (OperationCanceledException) { return; }
            options = Options.Load(_options);
        }
        if (made is not null)
        {
            using var root = new X509Certificate2(made);
            if (!windows.IsTrusted(root) && !windows.Trust(root))
            {
                options.CleanPages = false;
                Quietly(() => options.Save(_options));
                Say("pages_no");
            }
        }
        if (!options.CleanPages) { Leave(); return; }

        var authority = new Authority(keys, signer);
        await using var server = await Open(authority);
        // A new address at every start: after an update, browsers would otherwise stay away from this program for minutes.
        server.ProxyPath = "/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant() + PageServer.ProxyFile;
        var address = $"http://127.0.0.1:{server.Port}{server.ProxyPath}";
        var seen = DateTime.MinValue;
        while (!stop.IsCancellationRequested)
        {
            var now = File.GetLastWriteTimeUtc(_options);
            if (now != seen)
            {
                seen = now;
                options = Options.Load(_options);
                Words.Use(options.Language);
                _leave.Own = options.LeaveAlone;
                server.YouTube = options.YouTube;
                server.StopPopups = options.StopPopups;
                server.On = options.Blocking;
                server.AdultBlocked = options.AdultBlocked;
            }
            if (!options.CleanPages) break;
            Set(options.Blocking ? address : null);
            try { await Task.Delay(1500, stop); } catch (OperationCanceledException) { break; }
        }
        Leave();
        // Browsers need a moment to go on without this program.
        await Task.Delay(1500, CancellationToken.None);
    }

    /// <summary>For the uninstaller: takes back everything.</summary>
    public void Undo()
    {
        Leave();
        if (signer.Known() is { } known)
        {
            using var root = new X509Certificate2(known);
            if (windows.IsTrusted(root)) windows.Distrust(root);
        }
        Authority.Forget(keys);
    }

    private void Set(string? address)
    {
        var now = windows.ProxyFile;
        if (now == WindowsSide.Other)
        {
            if (address is not null) Say("pages_proxy");
            return;
        }
        if (now != address) windows.SetProxyFile(address);
        Say("");
    }

    private void Leave() { if (windows.ProxyFile is { } file && file != WindowsSide.Other) windows.SetProxyFile(null); }

    private string? _said;
    /// <summary>Leaves a key of <see cref="Words"/> for the window.</summary>
    private void Say(string text)
    {
        if (text == _said) return;
        _said = text;
        Quietly(() => File.WriteAllText(Path.Combine(folder, "pages.txt"), text));
    }

    /// <summary>A full disk is no reason to stop cleaning pages.</summary>
    private static void Quietly(Action write)
    {
        try { write(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private async Task<PageServer> Open(Authority authority)
    {
        // Another program may have taken the usual port.
        foreach (var port in new[] { UsualPort, 0 })
        {
            var server = new PageServer(authority, _leave, windows.IsBrowser, IsBlocked, port) { Reason = _reasons.For };
            try { await server.Start(); return server; }
            catch (IOException) when (port != 0) { await server.DisposeAsync(); }
        }
        throw new IOException("No free port.");
    }

    /// <summary>The background service answers "nowhere" for blocked names, so there is no second list in memory.</summary>
    public static async ValueTask<bool> IsBlocked(string host, CancellationToken stop)
    {
        try { return (await Dns.GetHostAddressesAsync(host, stop)).All(a => a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any)); }
        // Windows keeps the answer "nowhere" to itself and only says "no data", so the service is asked itself.
        catch (SocketException e) when (e.SocketErrorCode == SocketError.NoData) { return await SaysNowhere(host, stop); }
        catch (SocketException) { return false; } // the browser gets the error when connecting
    }

    private static async Task<bool> SaysNowhere(string host, CancellationToken stop)
    {
        if (host.Length > 253 || host.Split('.').Any(p => p.Length is 0 or > 63)) return false;
        var id = (byte)Random.Shared.Next(256);
        byte[] question = [id, 7, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, .. host.Split('.').SelectMany(p => (byte[])[(byte)p.Length, .. System.Text.Encoding.ASCII.GetBytes(p)]), 0, 0, 1, 0, 1];
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(stop);
        wait.CancelAfter(1000);
        try
        {
            using var socket = new UdpClient(AddressFamily.InterNetwork);
            socket.Connect(IPAddress.Loopback, 53);
            await socket.SendAsync(question, wait.Token);
            var answer = (await socket.ReceiveAsync(wait.Token)).Buffer;
            return answer.Length > question.Length + 4 && answer[0] == id && (answer[6] | answer[7]) != 0 && answer.AsSpan(answer.Length - 4).IndexOfAnyExcept((byte)0) < 0;
        }
        catch (Exception e) when (e is SocketException || (e is OperationCanceledException && !stop.IsCancellationRequested)) { return false; }
    }
}
