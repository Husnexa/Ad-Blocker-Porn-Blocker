using System.Net.Sockets;
using AdBlocker.Core;

/// <summary>The background part as a whole, with a pretend Windows setting, a free port and a pipe of its own.</summary>
static class KeeperTest
{
    public static async Task<int> Run(string list, string dns)
    {
        var failures = 0;
        void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failures++; }
        var folder = Directory.CreateTempSubdirectory("adblocker-probe-").FullName;
        var pretend = new PretendDns();
        pretend.Adapters["lan"] = new("lan", [], [dns]);
        var pipe = "AdBlocker.Test." + Guid.NewGuid().ToString("N");

        var keeper = new Keeper(folder, pretend, 0);
        await keeper.Start([list]);
        Check("keeper: Windows points at the blocker", pretend.Adapters["lan"].ByHand.SequenceEqual(["127.0.0.1", dns]));

        using var stop = new CancellationTokenSource();
        var listening = Pipe.Listen(keeper.Blocker, pipe, stop.Token);
        var state = await Pipe.Ask(new("look"), pipe);
        Check("pipe: card sees the state", state is { On: true, EatenToday: 0 });
        state = await Pipe.Ask(new("all"), pipe);
        Check("pipe: window sees the week", state is { Week.Length: 7 });
        state = await Pipe.Ask(new("adult-on"), pipe);
        var adultOn = state is { Adult: true };
        state = await Pipe.Ask(new("adult-off"), pipe);
        Check("pipe: 18+ on and off", adultOn && state is { Adult: false });
        state = await Pipe.Ask(new("off"), pipe);
        Check("pipe: off", state is { On: false } && !keeper.Blocker.IsBlocked("securepubads.g.doubleclick.net"));
        state = await Pipe.Ask(new("on"), pipe);
        Check("pipe: on", state is { On: true } && keeper.Blocker.IsBlocked("securepubads.g.doubleclick.net"));
        state = await Pipe.Ask(new("allow", "securepubads.g.doubleclick.net"), pipe);
        Check("pipe: allow", state is { Choices: [{ Allowed: true }] } && !keeper.Blocker.IsBlocked("securepubads.g.doubleclick.net"));
        state = await Pipe.Ask(new("undo", "securepubads.g.doubleclick.net"), pipe);
        Check("pipe: undo", state is { Choices: [] } && keeper.Blocker.IsBlocked("securepubads.g.doubleclick.net"));
        state = await Pipe.Ask(new("format-disk", "c:"), pipe);
        Check("pipe: an unknown wish changes nothing", state is { On: true, Choices: [] });
        var many = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => Pipe.Ask(new("look"), pipe)));
        Check("pipe: 60 at once, more than it takes at a time", many.All(s => s is not null));

        stop.Cancel();
        await listening;
        await keeper.DisposeAsync();
        Check("keeper: setting is back at the end", pretend.Adapters["lan"].ByHand.Length == 0 && !File.Exists(Path.Combine(folder, "dns.json")));

        // Killed without a goodbye: only the file is left.
        var killed = new DnsSwitch(pretend, Path.Combine(folder, "dns.json"));
        killed.TurnOn();
        Keeper.PutBack(folder, pretend);
        Check("keeper: setting is back after a crash", pretend.Adapters["lan"].ByHand.Length == 0);

        // Port already taken: the setting must stay untouched.
        using var taken = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ExclusiveAddressUse = true };
        taken.Bind(new System.Net.IPEndPoint(System.Net.IPAddress.Loopback, 0));
        var blocked = new Keeper(folder, pretend, ((System.Net.IPEndPoint)taken.LocalEndPoint!).Port);
        var refused = false;
        try { await blocked.Start([list]); } catch (SocketException) { refused = true; }
        await blocked.DisposeAsync();
        Check("keeper: if it cannot start, Windows is not touched", refused && pretend.Adapters["lan"].ByHand.Length == 0);

        Directory.Delete(folder, true);
        Console.WriteLine(failures == 0 ? "ALL OK" : $"{failures} FAILED");
        return failures;
    }
}
