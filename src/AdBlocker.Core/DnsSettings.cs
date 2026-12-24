using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Win32;

namespace AdBlocker.Core;

/// <summary>One network adapter: the servers set by hand (empty = automatic) and those the router gave.</summary>
public sealed record AdapterDns(string Id, string[] ByHand, string[] FromRouter);

/// <summary>Reads and changes the DNS servers of Windows. Separate, so tests can use a pretend one.</summary>
public interface IDnsStore
{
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
    public const string Here = "127.0.0.1";

    public bool IsSaved => File.Exists(saveFile);

    /// <summary>The servers this PC would use without the blocker.</summary>
    public IReadOnlyList<IPEndPoint> Upstreams() => store.Read()
        .SelectMany(a => Original(a, Load()))
        .Distinct()
        .Select(s => new IPEndPoint(IPAddress.Parse(s), 53))
        .ToArray();

    /// <summary>Safe to call again at any time, for example after a new adapter appeared.</summary>
    public void TurnOn()
    {
        var saved = Load();
        var adapters = store.Read();
        foreach (var adapter in adapters)
            if (!adapter.ByHand.Contains(Here)) saved[adapter.Id] = adapter.ByHand;
        Save(saved);

        foreach (var adapter in adapters)
        {
            var original = Original(adapter, saved);
            if (original.Length == 0) continue; // not connected, nothing to forward to
            string[] wanted = [Here, original[0]];
            if (!adapter.ByHand.SequenceEqual(wanted)) store.Set(adapter.Id, wanted);
        }
    }

    /// <summary>Puts back what was there. Leaves an adapter alone if somebody changed it in the meantime.</summary>
    public void TurnOff()
    {
        var saved = Load();
        foreach (var adapter in store.Read())
            if (adapter.ByHand.Contains(Here))
                store.Set(adapter.Id, saved.GetValueOrDefault(adapter.Id) ?? []);
        // Only when every adapter is back. If one fails, the exception keeps the file for the next try.
        File.Delete(saveFile);
    }

    private static string[] Original(AdapterDns adapter, Dictionary<string, string[]> saved)
    {
        var byHand = adapter.ByHand.Contains(Here) ? saved.GetValueOrDefault(adapter.Id) ?? [] : adapter.ByHand;
        return (byHand.Length > 0 ? byHand : adapter.FromRouter).Where(s => s != Here).ToArray();
    }

    private Dictionary<string, string[]> Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string[]>>(File.ReadAllText(saveFile)) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException) { return []; }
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
public sealed class WindowsDnsStore : IDnsStore
{
    private const string Interfaces = @"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";

    public IReadOnlyList<AdapterDns> Read()
    {
        var found = new List<AdapterDns>();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up
                || adapter.NetworkInterfaceType is not (NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211
                    or NetworkInterfaceType.GigabitEthernet)
                || !adapter.Supports(NetworkInterfaceComponent.IPv4)) continue;
            using var key = Registry.LocalMachine.OpenSubKey(Interfaces + adapter.Id);
            if (key is null) continue;
            found.Add(new AdapterDns(adapter.Id, Servers(key, "NameServer"), Servers(key, "DhcpNameServer")));
        }
        return found;
    }

    public void Set(string adapterId, IReadOnlyList<string> servers)
    {
        var adapter = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(a => a.Id == adapterId);
        if (adapter is null) return;
        var index = adapter.GetIPProperties().GetIPv4Properties().Index.ToString();
        if (servers.Count == 0)
        {
            Netsh("interface", "ipv4", "set", "dnsservers", index, "source=dhcp");
            return;
        }
        Netsh("interface", "ipv4", "set", "dnsservers", index, "source=static", "address=" + servers[0], "validate=no");
        for (var i = 1; i < servers.Count; i++)
            Netsh("interface", "ipv4", "add", "dnsservers", index, "address=" + servers[i], "index=" + (i + 1), "validate=no");
    }

    private static string[] Servers(RegistryKey key, string value) =>
        ((key.GetValue(value) as string) ?? "")
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)
            .Where(s => IPAddress.TryParse(s, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork)
            .ToArray();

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
