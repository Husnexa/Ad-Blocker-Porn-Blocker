// Tests of the engine. Uses a free port and changes no setting of Windows.
// Usage: AdBlocker.Probe <address of a real DNS server>
using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using AdBlocker.Core;

if (args is ["--pack", var names, var packed])
{
    Console.WriteLine($"{PackedSet.Write(File.ReadLines(names).Where(l => l.Length > 0 && l[0] != '#'), packed)} names packed");
    return 0;
}
if (args is ["--updates"]) return await UpdateTest.Run();
if (args is ["--fetch", var mine, var into])
{
    // The real way to a new version: asks GitHub like the app does and leaves the checked setup in the folder.
    var updates = new Updates(Updates.NewClient());
    var newer = await updates.Look(Version.Parse(mine));
    if (newer is null) { Console.WriteLine(updates.Reached ? "no newer version" : "GitHub did not answer"); return 1; }
    Console.WriteLine(await updates.Fetch(newer, into));
    return 0;
}
if (args is ["--serve", var serveList, var serveDns, var servePipe, var seconds])
{
    // The background part without Windows: free port, pretend setting, a pipe for a card to talk to.
    var data = Directory.CreateTempSubdirectory("adblocker-probe-").FullName;
    var fake = new PretendDns();
    fake.Adapters["lan"] = new("lan", [], [serveDns]);
    await using var keeper = new Keeper(data, fake, 0);
    await keeper.Start([serveList]);
    GC.Collect(2, GCCollectionMode.Aggressive, true, true);
    using var end = new CancellationTokenSource(TimeSpan.FromSeconds(int.Parse(seconds)));
    await Pipe.Listen(keeper.Blocker, servePipe, end.Token);
    return 0;
}
if (args is ["--keeper", var keeperList, var keeperDns]) return await KeeperTest.Run(keeperList, keeperDns);
if (args is ["--list", var listFile, var dnsServer]) return await RealList.Run(listFile, dnsServer);

var failures = 0;
void Check(string what, bool ok)
{
    Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
    if (!ok) failures++;
}

// Lists
var block = new DomainSet();
var allow = new DomainSet();
var read = ListReader.Read(new StringReader("""
    # comment
    ! comment
    0.0.0.0 ads.example.com
    127.0.0.1 localhost
    tracker.test
    ||banner.test^
    @@||good.banner.test^
    ||page.test/ads/*
    ||third.test^$third-party
    example.org##.ad
    """), block, allow);
Check("list: 4 rules read, 4 skipped", read == (4, 4));
Check("list: a rule for a page part does not block the site", !block.Covers("example.org"));
Check("list: name itself",block.Covers("ads.example.com"));
Check("list: name below it, any case", block.Covers("X.Ads.Example.COM."));
Check("list: parent stays free", !block.Covers("example.com"));
Check("list: similar ending stays free", !block.Covers("notbanner.test"));

var rules = new Rules();
rules.UseLists(block, allow);
Check("rules: exception of the list", !rules.IsBlocked("a.good.banner.test") && rules.IsBlocked("banner.test"));
rules.Allow("tracker.test");
Check("rules: user allows", !rules.IsBlocked("tracker.test"));
rules.Forget("tracker.test");
Check("rules: undo", rules.IsBlocked("tracker.test"));
rules.Block("example.com");
Check("rules: user blocks", rules.IsBlocked("www.example.com"));
rules.Forget("example.com");

// Server
var upstream = new IPEndPoint(IPAddress.Parse(args.Length > 0 ? args[0] : "1.1.1.1"), 53);
await using var server = new DnsServer(rules, [upstream], 0);
server.Start();

var blockedA = await AskUdp(Query("ads.example.com", 1));
Check("server: blocked A is 0.0.0.0", blockedA.Length > 4 && blockedA[^4..].All(b => b == 0) && Answers(blockedA) == 1);
Check("server: blocked AAAA is ::", (await AskUdp(Query("ads.example.com", 28)))[^16..].All(b => b == 0));
Check("server: blocked HTTPS record is empty", Answers(await AskUdp(Query("ads.example.com", 65))) == 0);

var clock = Stopwatch.StartNew();
var real = await AskUdp(Query("example.com", 1));
var first = clock.Elapsed.TotalMilliseconds;
Check("server: real name gets an answer", Answers(real) > 0 && DnsMessage.Code(real) == 0);
clock.Restart();
var again = await AskUdp(Query("example.com", 1, 77));
var second = clock.Elapsed.TotalMilliseconds;
Check("server: remembered answer has the new number", DnsMessage.Id(again) == 77 && Answers(again) > 0);
Check("server: TCP works", Answers(await AskTcp(Query("example.com", 1))) > 0);

rules.On = false;
Check("server: off means nothing is blocked", !rules.IsBlocked("banner.test"));
rules.On = true;

await using (var lost = new DnsServer(rules, [new IPEndPoint(IPAddress.Loopback, 9), upstream], 0))
    Check("server: second DNS server steps in", Answers((await lost.Answer(Query("example.com", 1)))!) > 0);

var random = new Random(1);
var crashed = false;
for (var i = 0; i < 20000; i++)
{
    var junk = new byte[random.Next(0, 80)];
    random.NextBytes(junk);
    if (junk.Length > 5) { junk[4] = 0; junk[5] = 1; }
    try
    {
        if (DnsMessage.ReadQuestion(junk) is { } q) DnsMessage.Blocked(junk, q);
        DnsMessage.UdpLimit(junk);
        DnsMessage.Lifetimes(junk);
    }
    catch (Exception e) { crashed = true; Console.WriteLine(e); break; }
}
Check("messages: 20,000 damaged ones do no harm", !crashed);

// The DNS setting of Windows, on a pretend one
var folder = Directory.CreateTempSubdirectory("adblocker-probe-").FullName;
var file = Path.Combine(folder, "dns.json");
var pretend = new PretendDns();
pretend.Adapters["auto"] = new("auto", [], ["192.168.1.1"]);
pretend.Adapters["hand"] = new("hand", ["9.9.9.9", "1.1.1.1"], ["192.168.1.1"]);
var turn = new DnsSwitch(pretend, file);
turn.TurnOn();
Check("setting: blocker first, old server second",
    pretend.Adapters["auto"].ByHand.SequenceEqual(["127.0.0.1", "192.168.1.1"])
    && pretend.Adapters["hand"].ByHand.SequenceEqual(["127.0.0.1", "9.9.9.9"]));
turn = new DnsSwitch(pretend, file); // as after a crash: only the file is left
turn.TurnOn();
Check("setting: real servers known after a crash",
    turn.Upstreams().Select(u => u.Address.ToString()).SequenceEqual(["192.168.1.1", "9.9.9.9", "1.1.1.1"]));
pretend.FailOn = "hand";
try { turn.TurnOff(); } catch (InvalidOperationException) { }
Check("setting: a failed way back keeps the saved file", turn.IsSaved);
pretend.FailOn = null;
turn.TurnOff();
Check("setting: all as before, file gone", pretend.Adapters["auto"].ByHand.Length == 0
    && pretend.Adapters["hand"].ByHand.SequenceEqual(["9.9.9.9", "1.1.1.1"]) && !turn.IsSaved);
turn.TurnOn();
pretend.Adapters["hand"] = pretend.Adapters["hand"] with { ByHand = ["8.8.8.8"] };
turn.TurnOff();
Check("setting: a change by the user is left alone", pretend.Adapters["hand"].ByHand.SequenceEqual(["8.8.8.8"]));
Directory.Delete(folder, true);
Console.WriteLine("read only, this PC: " + string.Join("; ", new WindowsDnsStore().Read()
    .Select(a => $"by hand [{string.Join(", ", a.ByHand)}], router [{string.Join(", ", a.FromRouter)}]")));

// Speed and memory with a list of realistic size
var before = GC.GetTotalMemory(true);
var large = new DomainSet();
for (var i = 0; i < 200_000; i++) large.Add($"ad{i}.server{i % 977}.test");
large.TrimExcess();
var memory = (GC.GetTotalMemory(true) - before) / 1048576.0;
rules.UseLists(large, new DomainSet());
clock.Restart();
for (var i = 0; i < 1_000_000; i++) rules.IsBlocked("static.images.some-website.com");
var perName = clock.Elapsed.TotalMilliseconds * 1000 / 1_000_000;
clock.Restart();
await Parallel.ForEachAsync(Enumerable.Range(0, 5000), new ParallelOptions { MaxDegreeOfParallelism = 200 },
    async (i, _) => await AskUdp(Query($"ad{i}.server{i % 977}.test", 1)));
var storm = clock.Elapsed.TotalMilliseconds;

Console.WriteLine($"\nfirst answer {first:N1} ms, remembered answer {second:N2} ms");
Console.WriteLine($"200,000 names: {memory:N1} MB, one check {perName:N2} microseconds");
Console.WriteLine($"5,000 blocked questions, 200 at a time: {storm:N0} ms");
Console.WriteLine($"working set of this test: {Environment.WorkingSet / 1048576.0:N0} MB");
Console.WriteLine(failures == 0 ? "\nALL OK" : $"\n{failures} FAILED");
return failures == 0 ? 0 : 1;

static int Answers(byte[] reply) => BinaryPrimitives.ReadUInt16BigEndian(reply.AsSpan(6));

static byte[] Query(string name, ushort type, ushort id = 1234)
{
    var bytes = new List<byte> { (byte)(id >> 8), (byte)id, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
    foreach (var part in name.Split('.'))
    {
        bytes.Add((byte)part.Length);
        bytes.AddRange(Encoding.ASCII.GetBytes(part));
    }
    bytes.AddRange([0, (byte)(type >> 8), (byte)type, 0, 1]);
    return bytes.ToArray();
}

async Task<byte[]> AskUdp(byte[] query)
{
    using var client = new UdpClient();
    client.Connect(server.Address);
    await client.SendAsync(query);
    using var wait = new CancellationTokenSource(6000);
    return (await client.ReceiveAsync(wait.Token)).Buffer;
}

async Task<byte[]> AskTcp(byte[] query)
{
    using var client = new TcpClient();
    await client.ConnectAsync(server.Address);
    var stream = client.GetStream();
    await stream.WriteAsync(new byte[] { (byte)(query.Length >> 8), (byte)query.Length }.Concat(query).ToArray());
    var size = new byte[2];
    await stream.ReadExactlyAsync(size);
    var reply = new byte[BinaryPrimitives.ReadUInt16BigEndian(size)];
    await stream.ReadExactlyAsync(reply);
    return reply;
}

sealed class PretendDns : IDnsStore
{
    public Dictionary<string, AdapterDns> Adapters { get; } = [];
    public string? FailOn { get; set; }
    public IReadOnlyList<AdapterDns> Read() => Adapters.Values.ToArray();
    public void Set(string adapterId, IReadOnlyList<string> servers)
    {
        if (adapterId == FailOn) throw new InvalidOperationException("pretend failure");
        Adapters[adapterId] = Adapters[adapterId] with { ByHand = servers.ToArray() };
    }
}
