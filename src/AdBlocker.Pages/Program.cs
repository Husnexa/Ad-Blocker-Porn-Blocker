using AdBlocker.Core;
using AdBlocker.Pages;

// "--try <folder> <list> <seconds>": runs on a free port for a test browser. Trusts nothing and sets nothing in Windows.
if (args is ["--try", var folder, var list, var seconds, .. var more])
{
    Words.Use(Environment.GetEnvironmentVariable("GHOST_LANGUAGE") ?? "en");
    var name = "Ad Blocker Ghost test " + Environment.ProcessId;
    var authority = new Authority(name, folder);
    var blocker = new Blocker(Path.Combine(folder, "choices.json"));
    blocker.ReadLists([list]);
    await using var server = new PageServer(authority, new LeaveAlone(), _ => true, more.Contains("--ask-service") ? Daily.IsBlocked : (host, _) => ValueTask.FromResult(blocker.IsBlocked(host)), 0,
        Environment.GetEnvironmentVariable("GHOST_SITES") is { } sites ? real => new PretendSites(sites, real) : null);
    server.YouTube = !more.Contains("--no-youtube"); // to find out what causes a delay
    server.On = !more.Contains("--pass-through");
    if (Environment.GetEnvironmentVariable("GHOST_TRACE") is { } trace)
        PageServer.Trace = line => { lock (blocker) File.AppendAllText(trace, $"{DateTime.Now:ss.fff} {line}\n"); };
    if (!more.Contains("--refuse")) server.Reason = new Reasons("").For; // "--refuse": adverts are refused, as before the empty files
    AdBlocker.Pages.Eye.Watcher.AlwaysStrict = Environment.GetEnvironmentVariable("GHOST_STRICT") == "1";
    AdBlocker.Pages.Eye.Watcher.GreenIsAdult = Environment.GetEnvironmentVariable("GHOST_EYE") == "green";
    if (Environment.GetEnvironmentVariable("GHOST_EYE") is { Length: > 5 } seenFile)
        AdBlocker.Pages.Eye.Watcher.Trace = line => { lock (seenFile) File.AppendAllText(seenFile, line + "\n"); };
    if (Environment.GetEnvironmentVariable("GHOST_ADULT") is { } adultList) // a packed list
    {
        blocker.UseAdultFile(adultList);
        blocker.BlockAdult(true);
        server.AdultBlocked = true;
        server.Reason = new Reasons(adultList).For;
    }
    await server.Start();
    var tongue = Path.Combine(folder, "language.txt");
    File.WriteAllText(Path.Combine(folder, "ready.txt"), $"{server.Port}\n{authority.SitePin}");
    for (var end = DateTime.Now.AddSeconds(int.Parse(seconds)); DateTime.Now < end && !File.Exists(Path.Combine(folder, "stop.txt"));)
    {
        if (File.Exists(tongue)) { Words.Use(File.ReadAllText(tongue)); File.Delete(tongue); } // the next language, for try_language.mjs
        await Task.Delay(50);
    }
    using var me = System.Diagnostics.Process.GetCurrentProcess();
    File.WriteAllText(Path.Combine(folder, "cleaned.txt"), $"{server.Cleaned} pages cleaned, {me.PrivateMemorySize64 / 1048576} MB, {me.TotalProcessorTime.TotalSeconds:0.0} s of processor time");
    Authority.Forget(name);
    return 0;
}
// "--rehearse <folder> <yes|no>": the everyday run, but Windows is only pretended.
if (args is ["--rehearse", var stage, var answer])
{
    var keys = "Ad Blocker Ghost rehearsal " + Environment.ProcessId;
    var pretend = new Daily(stage, keys, new PretendWindows(stage, answer == "yes"));
    using var end = new CancellationTokenSource(TimeSpan.FromSeconds(40));
    _ = Task.Run(async () => { while (!File.Exists(Path.Combine(stage, "stop.txt"))) await Task.Delay(100); end.Cancel(); });
    try { await pretend.Run(end.Token); } finally { pretend.Undo(); }
    return 0;
}

// "--judge <out> <raw picture ...>": the same for the judge, with pictures of 384 x 384 as numbers.
if (args is ["--judge", var ruled, .. var raws])
{
    var (judge, whole) = (new AdBlocker.Pages.Eye.Vit(), new float[384 * 384 * 3]);
    File.WriteAllLines(ruled, raws.Select(raw =>
    {
        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(File.ReadAllBytes(raw)).CopyTo(whole);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        return FormattableString.Invariant($"{judge.Look(whole):0.00000} {clock.Elapsed.TotalMilliseconds:0} ms");
    }).ToArray());
    return 0;
}
// "--eye <out> <picture ...>": what is said about these pictures and how long it takes. For tests.
if (args is ["--eye", var said, .. var pictures])
{
    var (watcher, lines, last) = (new AdBlocker.Pages.Eye.Watcher(), new List<string>(), "too small");
    AdBlocker.Pages.Eye.Watcher.Trace = line => last = line;
    foreach (var picture in pictures)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        last = "too small";
        await watcher.IsAdult(File.ReadAllBytes(picture), Path.GetFileName(picture), true, default);
        lines.Add(FormattableString.Invariant($"{last} | {clock.Elapsed.TotalMilliseconds:0} ms"));
    }
    using var now = System.Diagnostics.Process.GetCurrentProcess();
    var busy = now.PrivateMemorySize64 / 1048576;
    await Task.Delay(17_000);
    now.Refresh();
    lines.Add($"{busy} MB while looking, {now.PrivateMemorySize64 / 1048576} MB after a rest");
    File.WriteAllLines(said, lines);
    return 0;
}

var daily = new Daily(Options.Folder, "Ad Blocker Ghost", new WindowsSide());
if (args is ["--undo"]) { daily.Undo(); return 0; }
var optionsFile = Path.Combine(Options.Folder, "options.json");
if (args is ["--setup-yes"]) // as administrator
{
    // An update must not overrule what was chosen in the card later.
    if (!Options.Load(optionsFile).CleanPages || !WindowsSide.IsPersonAtScreen()) return 0;
    var made = new Authority("Ad Blocker Ghost", Options.Folder).PublicRoot;
    if (!new WindowsSide().IsTrusted(made)) WindowsSide.TrustFromSetup(made);
    return 0;
}
if (args is ["--setup-no"])
{
    if (!File.Exists(optionsFile)) new Options { CleanPages = false }.Save(optionsFile);
    return 0;
}
if (args.Length > 0) return 2;
using var one = new Mutex(true, Options.PagesMutex, out var first);
if (!first) return 0;
await daily.Run(CancellationToken.None);
return 0;
