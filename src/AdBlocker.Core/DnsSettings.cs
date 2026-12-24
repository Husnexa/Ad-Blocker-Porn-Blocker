using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Win32;

namespace AdBlocker.Core;

/// <summary>
/// One network adapter: the servers set by hand (empty = automatic) and those the router gave. IPv4 and IPv6 are set apart
/// in Windows, so an adapter can appear twice. One that is not <paramref name="Up"/> is only there to be put back.
/// </summary>
public sealed record AdapterDns(string Id, string[] ByHand, string[] FromRouter, bool Up = true, bool V6 = false)
{
    public bool PointsHere => ByHand.Contains(Here);
    public string Here => V6 ? DnsSwitch.Here6 : DnsSwitch.Here;
}

/// <summary>Reads and changes the DNS servers of Windows. Separate, so tests can use a pretend one.</summary>
public interface IDnsStore
{
    /// <summary>The adapters in use, the one that leads to the internet first, and all others that still point at the blocker.</summary>
    IReadOnlyList<AdapterDns> Read();
    /// <summary>Sets the servers in this order; an empty list means automatic.</summary>
    void Set(string adapterId, IReadOnlyList<string> servers);
}

/// <summary>
/// Points Windows at the blocker and back. The old setting is written to a file before anything changes,
/// so it can be put back even after a crash or a power cut.
/// The old server stays in second place: if the blocker is gone, the internet goes on without it.
/// </summary>
public sealed class DnsSwitch(IDnsStore store, string saveFile)
{
    public const string Here = "127.0.0.1", Here6 = "::1";

    public bool IsSaved => File.Exists(saveFile);

    /// <summary>The servers this PC would use without the blocker.</summary>
    public IReadOnlyList<IPEndPoint> Upstreams()
    {
        var saved = Load();
        var all = store.Read().Where(a => a.Up).SelectMany(a => Original(a, saved).Select(s => (a.V6, Server: s))).Distinct().ToArray();
        // The IPv6 ones only count where there are no others.
        var anyV4 = all.Any(a => !a.V6);
        return [.. all.Where(a => a.V6 != anyV4).Select(a => new IPEndPoint(IPAddress.Parse(a.Server), 53))];
    }

    /// <summary>
    /// On a network with IPv6 servers only, Windows does not say any more which ones the router gives once the blocker stands there.
    /// So after a change of network it is asked anew, with the old setting in place for a moment.
    /// </summary>
    /// <returns>True if it was. The answer can take a moment.</returns>
    public bool AskRouterAgain()
    {
        var saved = Load();
        var all = store.Read().Where(a => a.Up).ToArray();
        if (all.Any(a => !a.V6 && Original(a, saved).Length > 0)) return false;
        var ours = all.Where(a => a.V6 && a.PointsHere).ToArray();
        foreach (var adapter in ours) store.Set(adapter.Id, saved.GetValueOrDefault(adapter.Id) ?? []);
        return ours.Length > 0;
    }

    /// <summary>Safe to call again at any time, for example after a new adapter appeared.</summary>
    /// <param name="hearsV6">The blocker answers under its IPv6 address too. Many routers give out such a server, and Windows would ask it.</param>
    public void TurnOn(bool hearsV6 = false)
    {
        var saved = Load();
        var adapters = store.Read().Where(a => a.Up).ToArray();
        foreach (var adapter in adapters)
            if (!adapter.PointsHere) saved[adapter.Id] = adapter.ByHand;
        Save(saved);

        var onlyV6 = !adapters.Any(a => !a.V6 && Original(a, saved).Length > 0);
        foreach (var adapter in adapters)
        {
            var original = Original(adapter, saved);
            if (adapter.V6)
            {
                // Usually the old IPv4 server stays as the second one. Without it, the old IPv6 server does.
                if (hearsV6 && !adapter.PointsHere && original.Length > 0) store.Set(adapter.Id, onlyV6 ? [Here6, original[0]] : [Here6]);
                else if (!hearsV6 && adapter.PointsHere) store.Set(adapter.Id, saved.GetValueOrDefault(adapter.Id) ?? []);
                continue;
            }
            if (original.Length == 0) continue; // not connected, nothing to forward to
            string[] wanted = [Here, original[0]];
            if (!adapter.ByHand.SequenceEqual(wanted)) store.Set(adapter.Id, wanted);
        }
    }

    /// <summary>Puts back what was there, also on adapters that are off or unplugged. Leaves one alone if somebody changed it in the meantime.</summary>
    public void TurnOff()
    {
        var saved = Load();
        foreach (var adapter in store.Read())
            if (adapter.PointsHere)
                store.Set(adapter.Id, saved.GetValueOrDefault(adapter.Id) ?? []);
        // Only when every adapter is back. If one fails, the exception keeps the file for the next try.
        if (IsSaved) File.Delete(saveFile);
    }

    private static string[] Original(AdapterDns adapter, Dictionary<string, string[]> saved)
    {
        var byHand = adapter.PointsHere ? saved.GetValueOrDefault(adapter.Id) ?? [] : adapter.ByHand;
        if (byHand.Length == 0) byHand = adapter.FromRouter;
        return byHand.Where(s => s != adapter.Here).ToArray();
    }

    private Dictionary<string, string[]> Load()
    {
        try
        {
            return new(JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(saveFile)) ?? [], StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or JsonException) { return new(StringComparer.OrdinalIgnoreCase); }
    }

    private void Save(Dictionary<string, string[]> saved)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(saveFile))!);
        var fresh = saveFile + ".new";
        using (var file = new FileStream(fresh, FileMode.Create))
        {
            JsonSerializer.Serialize(file, saved);
            file.Flush(true); // on the disk before Windows is touched
        }
        File.Move(fresh, saveFile, true);
    }
}

/// <summary>The real setting of Windows. Changing it needs administrator rights.</summary>
public sealed partial class WindowsDnsStore : IDnsStore
{
    private const string V6Mark = "|6";

    private static string Place(bool v6) => $@"SYSTEM\CurrentControlSet\Services\Tcpip{(v6 ? "6" : "")}\Parameters\Interfaces";

    public IReadOnlyList<AdapterDns> Read()
    {
        var found = new List<(AdapterDns Dns, bool First)>();
        var live = NetworkInterface.GetAllNetworkInterfaces();
        // With a VPN or a second network, the names are asked where the traffic goes.
        var best = GetBestInterface(0x08080808, out var index) == 0 ? (int)index : -1;
        foreach (var v6 in new[] { false, true })
        {
            using var all = Registry.LocalMachine.OpenSubKey(Place(v6));
            if (all is null) continue;
            foreach (var name in all.GetSubKeyNames())
            {
                using var key = all.OpenSubKey(name);
                if (key is null) continue;
                var adapter = live.FirstOrDefault(a => a.Id.Equals(name, StringComparison.OrdinalIgnoreCase));
                var up = adapter is not null && IsInUse(adapter, v6);
                var byHand = Servers(key.GetValue("NameServer"), v6);
                var given = !up ? [] : v6 ? RouterV6(adapter!) : Servers(key.GetValue("DhcpNameServer"), false);
                var one = new AdapterDns((adapter?.Id ?? name) + (v6 ? V6Mark : ""), byHand, given, up, v6);
                if (up || one.PointsHere) found.Add((one, up && !v6 && Index(adapter!, false) == best));
            }
        }
        return found.OrderByDescending(f => f.First).Select(f => f.Dns).ToArray();
    }

    private static bool IsInUse(NetworkInterface adapter, bool v6) => adapter.OperationalStatus == OperationalStatus.Up
        && adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.GigabitEthernet
        && adapter.Supports(v6 ? NetworkInterfaceComponent.IPv6 : NetworkInterfaceComponent.IPv4);

    private static int Index(NetworkInterface adapter, bool v6)
    {
        var all = adapter.GetIPProperties();
        return v6 ? all.GetIPv6Properties().Index : all.GetIPv4Properties().Index;
    }

    // These come by more ways than the registry shows. The three fec0 addresses are what Windows puts where there is none.
    private static string[] RouterV6(NetworkInterface adapter) => adapter.GetIPProperties().DnsAddresses
        .Where(a => a.AddressFamily == AddressFamily.InterNetworkV6 && !a.IsIPv6SiteLocal).Select(a => a.ToString()).ToArray();

    public void Set(string adapterId, IReadOnlyList<string> servers)
    {
        var v6 = adapterId.EndsWith(V6Mark, StringComparison.Ordinal);
        var id = v6 ? adapterId[..^V6Mark.Length] : adapterId;
        var adapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(a => a.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (adapter is not null)
        {
            try { SetLive(Index(adapter, v6).ToString(), v6 ? "ipv6" : "ipv4", servers); return; }
            catch (Exception e) when (e is InvalidOperationException or NetworkInformationException && !IsInUse(adapter, v6)) { }
        }
        // Switched off or unplugged: Windows reads this when the adapter comes back.
        using var key = Registry.LocalMachine.OpenSubKey(Place(v6) + "\\" + id, true);
        key?.SetValue("NameServer", string.Join(",", servers));
    }

    private static void SetLive(string index, string family, IReadOnlyList<string> servers)
    {
        if (servers.Count == 0)
        {
            Netsh("interface", family, "set", "dnsservers", index, "source=dhcp");
            return;
        }
        Netsh("interface", family, "set", "dnsservers", index, "source=static", "address=" + servers[0], "validate=no");
        for (var i = 1; i < servers.Count; i++)
            Netsh("interface", family, "add", "dnsservers", index, "address=" + servers[i], "index=" + (i + 1), "validate=no");
    }

    private static string[] Servers(object? value, bool v6) =>
        (value as string ?? "")
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            .Where(s => IPAddress.TryParse(s, out var ip) && ip.AddressFamily == (v6 ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork))
            .ToArray();

    [System.Runtime.InteropServices.LibraryImport("iphlpapi")] private static partial uint GetBestInterface(uint to, out uint index);

    private static void Netsh(params string[] words)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"))
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
        };
        foreach (var word in words) start.ArgumentList.Add(word);
        using var process = Process.Start(start)!;
        var said = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("netsh: " + said.Trim());
    }
}
