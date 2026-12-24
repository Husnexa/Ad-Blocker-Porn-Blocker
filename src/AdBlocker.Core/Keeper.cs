using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace AdBlocker.Core;

/// <summary>
/// Runs the blocker and keeps Windows pointed at it: starts the server first and changes the setting only when it answers,
/// follows a change of network, and puts the setting back at the end.
/// </summary>
public sealed class Keeper : IAsyncDisposable
{
    private readonly DnsSwitch _switch;
    private readonly int _port;
    private readonly SemaphoreSlim _one = new(1);
    private readonly Timer _later;
    private bool _running;
    private long _asked = long.MinValue / 2; // when the router was asked for its servers again

    public Blocker Blocker { get; }

    public Keeper(string dataFolder, IDnsStore store, int port = 53)
    {
        _switch = new DnsSwitch(store, Path.Combine(dataFolder, "dns.json"));
        Blocker = new Blocker(Path.Combine(dataFolder, "choices.json"));
        _port = port;
        _later = new Timer(_ => _ = Follow());
    }

    public async Task Start(IEnumerable<string> lists, string? adultList = null)
    {
        Blocker.ReadLists(lists);
        if (Blocker.ListSize == 0) throw new InvalidOperationException("The block list is empty.");
        Blocker.UseAdultFile(adultList);
        Blocker.Start(_switch.Upstreams(), _port);
        _running = true;
        NetworkChange.NetworkAddressChanged += OnNetwork;
        await Follow();
    }

    // Windows reports several changes in a row when a network comes up.
    private void OnNetwork(object? sender, EventArgs e) => _later.Change(1500, Timeout.Infinite);

    private async Task Follow()
    {
        await _one.WaitAsync();
        try
        {
            if (!_running) return;
            // Not twice within half a minute, in case Windows takes the asking itself for a change.
            if (Environment.TickCount64 - _asked > 30_000 && _switch.AskRouterAgain()) _asked = Environment.TickCount64;
            var upstreams = _switch.Upstreams();
            if (upstreams.Count == 0)
            {
                // Offline: wait for the next change. Or the router's answer is still on its way.
                if (Environment.TickCount64 - _asked < 20_000) _later.Change(1000, Timeout.Infinite);
                return;
            }
            Blocker.UseUpstreams(upstreams);
            _switch.TurnOn(Blocker.HearsV6);
            Flush();
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or NetworkInformationException)
        {
            _later.Change(10_000, Timeout.Infinite);
        }
        finally { _one.Release(); }
    }

    /// <summary>For the setup and after a crash: only put the old setting back.</summary>
    public static void PutBack(string dataFolder, IDnsStore store)
    {
        new DnsSwitch(store, Path.Combine(dataFolder, "dns.json")).TurnOff();
        Flush();
    }

    /// <summary>Windows remembers answers itself; without this an advert or an allowed site would lag behind.</summary>
    public static void Flush() => DnsFlushResolverCache();

    public async ValueTask DisposeAsync()
    {
        NetworkChange.NetworkAddressChanged -= OnNetwork;
        await _one.WaitAsync();
        try
        {
            _later.Dispose();
            if (_running)
            {
                _running = false;
                _switch.TurnOff(); // before the server goes, so no question is lost
                Flush();
            }
        }
        finally
        {
            _one.Release();
            await Blocker.DisposeAsync();
        }
    }

    [DllImport("dnsapi")] private static extern bool DnsFlushResolverCache();
}
