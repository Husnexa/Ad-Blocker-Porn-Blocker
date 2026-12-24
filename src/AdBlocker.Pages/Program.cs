using AdBlocker.Core;
using AdBlocker.Pages;

// "--try <folder> <list> <seconds>": runs on a free port for a test browser. Trusts nothing and sets nothing in Windows.
if (args is ["--try", var folder, var list, var seconds, .. var more])
{
    Words.Use(Environment.GetEnvironmentVariable("GHOST_LANGUAGE") ?? "en");
    var name = "Ad Blocker Ghost test " + Environment.ProcessId;
    var authority = new Authority(name, new RootKey(name, folder, false));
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
    AdBlocker.Pages.Eye.Watcher.ReadsWebp &= Environment.GetEnvironmentVariable("GHOST_NO_WEBP") != "1";
    AdBlocker.Pages.Eye.Watcher.ReadsAvif &= Environment.GetEnvironmentVariable("GHOST_NO_WEBP") != "1";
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
    RootKey.Forget(name, false);
    return 0;
}
// "--rehearse <folder> <yes|no>": the everyday run, but Windows is only pretended.
if (args is ["--rehearse", var stage, var answer])
{
    var keys = "Ad Blocker Ghost rehearsal " + Environment.ProcessId;
    var pretend = new Daily(stage, keys, new PretendWindows(stage, answer == "yes"), new RootKey(keys, stage, false));
    using var end = new CancellationTokenSource(TimeSpan.FromSeconds(40));
    _ = Task.Run(async () => { while (!File.Exists(Path.Combine(stage, "stop.txt"))) await Task.Delay(100); end.Cancel(); });
    try { await pretend.Run(end.Token); } finally { pretend.Undo(); RootKey.Forget(keys, false); }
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

// "--webp <out> <picture ...>": how far the own way of opening WebP is from that of Windows, on average for each colour of each dot (0 to 255).
if (args is ["--webp", var compared, .. var webps])
{
    File.WriteAllLines(compared, webps.Select(file =>
    {
        try
        {
            var bytes = File.ReadAllBytes(file);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var (dots, wide, high) = AdBlocker.Pages.Eye.WebP.Open(bytes);
            var time = clock.ElapsedMilliseconds;
            var real = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(bytes)), System.Windows.Media.PixelFormats.Bgr32, null, 0);
            if (real.PixelWidth != wide || real.PixelHeight != high) return "another size";
            var theirs = new uint[wide * high];
            real.CopyPixels(theirs, wide * 4, 0);
            long far = 0;
            for (var i = 0; i < dots.Length; i++) for (var c = 0; c < 24; c += 8) far += Math.Abs((int)(dots[i] >> c & 255) - (int)(theirs[i] >> c & 255));
            return FormattableString.Invariant($"{far / 3.0 / dots.Length:0.00} {wide}x{high} {time} ms");
        }
        catch (InvalidDataException e) { return "damaged: " + e.Message; }
        catch (System.Runtime.InteropServices.COMException) { return "Windows cannot open it"; }
    }).ToArray());
    return 0;
}
// "--self <out> <picture>": small questions to the parts that need no browser.
if (args is ["--self", var told, var shot])
{
    var lines = new List<string>();
    void Check(string what, bool ok) => lines.Add($"{(ok ? "ok  " : "FAIL")} {what}");
    Check("banks: known by the owner of the certificate", LeaveAlone.IsBank("CN=www.x.test, O=\"Example Bank, N.A.\", L=Town, C=US") && LeaveAlone.IsBank("O=Banco Ejemplo, CN=x"));
    Check("banks: a town or a name is none", !LeaveAlone.IsBank("CN=bank.test, O=Example Films, L=Burbank, C=US") && !LeaveAlone.IsBank("CN=foodbank.test") && !LeaveAlone.IsBank(null));
    var leave = new LeaveAlone();
    Check("banks: large ones are left alone", new[] { "secure.chase.com", "www.hbl.com", "www.ubl.com.pk", "www.hsbc.co.uk", "app.revolut.com" }.All(leave.Covers) && !leave.Covers("example.com"));
    bool Bank(params string[] parts) => Bank2(false, parts);
    bool Bank2(bool home, string[] parts) { var page = new BankPage(home); foreach (var p in parts) page.Read(System.Text.Encoding.UTF8.GetBytes(p)); return page.Found; }
    Check("banks: a small one is known by its page, also in parts", Bank("<title>Example Bank | Sign in</title>", "<input class=x type=\"pass", "word\">") && Bank("<TITLE>सहकारी बैंक</TITLE><input type=password>"));
    Check("banks: and a page that asks for a card", Bank("<title>Shop</title><input autocomplete=\"cc-number\">"));
    Check("banks: news about one, or any other sign-in, is none", !Bank("<title>Bank robbed in Lahore</title><p>text") && !Bank("<title>Forum</title><p>my bank</p><input type=password>")
        && !Bank("<title>Bank robbed</title><meta property=\"og:type\" content=\"article\"><input type=password>"));
    Check("banks: the first page of one is enough, for those that build their sign-in later", Bank2(true, ["<title>Example Bank</title>"]) && !Bank2(true, ["<title>Example News</title><p>bank"]));
    Check("banks: and so is what only a bank offers", Bank2(true, ["<title>Example Trust</title><a href=/x>Internet Banking</a>"]) && !Bank2(false, ["<title>Example Trust</title><a>Internet Banking</a>"]));
    static byte[] Avif(byte wide, byte high) => [0, 0, 0, 20, .. "ftypavif"u8, 0, 0, 0, 0, 0, 0, 0, 20, .. "ispe"u8, 0, 0, 0, 0, 0, 0, wide, 0, 0, 0, high, 0];
    Check("pictures: AVIF that cannot be opened is covered, but not a sign", AdBlocker.Pages.Eye.Watcher.IsAvif(Avif(2, 2)) && !AdBlocker.Pages.Eye.Watcher.IsSmallAvif(Avif(2, 2)) && AdBlocker.Pages.Eye.Watcher.IsSmallAvif(Avif(0, 0)));
    var bankFile = Path.Combine(Path.GetTempPath(), "ghost-banks-" + Environment.ProcessId);
    new LeaveAlone(bankFile).LearnBank("www.example.org");
    Check("banks: and is remembered after a new start, without its name", new LeaveAlone(bankFile).Covers("www.example.org") && !new LeaveAlone(bankFile).Covers("example.org") && !File.ReadAllText(bankFile).Contains("example"));
    File.Delete(bankFile);
    var offer = "<source type=\"image/avif\"><source type=\"image/webp\">"u8.ToArray();
    Cleaner.RemoveAvif(offer);
    Check("pictures: a page does not offer what cannot be opened", System.Text.Encoding.UTF8.GetString(offer) == "<source type=\"image/xvif\"><source type=\"image/webp\">");
    const string here = " https://" + Cleaner.LookHost;
    Check("rule: own place is added to connect-src", Cleaner.MayAskHere("default-src 'none'; connect-src 'self'") == "default-src 'none'; connect-src 'self'" + here);
    Check("rule: or to a copy of default-src", Cleaner.MayAskHere("default-src 'none'") == "default-src 'none'; connect-src " + here);
    Check("rule: no rule stays none", Cleaner.MayAskHere("img-src 'self'") == "img-src 'self'");
    AdBlocker.Pages.Eye.Watcher.ReadsWebp = false;
    var plainGreen = Convert.FromBase64String("UklGRk4AAABXRUJQVlA4IEIAAADQAwCdASpAAEAAPu12t1WppyUjIggBMB2JaQB2AAAgbqagDi2IUwAA/q4X/+tr23hlB//8K1zD72dNgQCGBnwgAAA=");
    var (own, ownWide, ownHigh) = AdBlocker.Pages.Eye.WebP.Open(plainGreen);
    Check("pictures: and WebP is opened without Windows", ownWide == 64 && ownHigh == 64 && own.All(d => (d >> 16 & 255) < 12 && Math.Abs((int)(d >> 8 & 255) - 200) < 12 && (d & 255) < 12));
    var refused = false;
    try { AdBlocker.Pages.Eye.WebP.Open(plainGreen[..24]); } catch (InvalidDataException) { refused = true; }
    Check("pictures: a damaged one is refused", refused);
    Check("pictures: without it, sites are asked for others", AdBlocker.Pages.Eye.Watcher.Readable("image/avif,image/webp,image/*,*/*;q=0.8") == "image/*,*/*;q=0.8");
    // 300 large pictures of which nobody waits for the answer, then one that somebody waits for
    var eye = new AdBlocker.Pages.Eye.Watcher();
    var large = File.ReadAllBytes(shot);
    await eye.IsAdult(large, null, true, default);
    using (var gone = new CancellationTokenSource(100))
        await Task.WhenAll(Enumerable.Range(0, 300).Select(async _ => { try { await eye.IsAdult([.. large], null, true, gone.Token); } catch (OperationCanceledException) { } }));
    var clock = System.Diagnostics.Stopwatch.StartNew();
    await eye.IsAdult(large, null, true, default);
    Check($"pictures: nobody waits behind 300 that are not wanted any more ({clock.ElapsedMilliseconds} ms)", clock.ElapsedMilliseconds < 3000);
    var most = 0; var inside = 0;
    await Task.WhenAll(Enumerable.Range(0, 60).Select(async _ =>
    {
        using var room = await eye.Room(8 * 1024 * 1024, default);
        lock (eye) most = Math.Max(most, ++inside);
        await Task.Delay(20);
        lock (eye) inside--;
    }));
    Check($"pictures: only as many in memory as there is room for ({most})", most is > 1 and <= 12);
    File.WriteAllLines(told, lines);
    return lines.Any(l => l.StartsWith("FAIL")) ? 1 : 0;
}

var signer = new ServiceSigner();
var daily = new Daily(Options.Folder, "Ad Blocker Ghost", new WindowsSide(), signer);
if (args is ["--undo"]) { daily.Undo(); return 0; }
var optionsFile = Path.Combine(Options.Folder, "options.json");
if (args is ["--setup-yes"]) // as administrator
{
    // An update must not overrule what was chosen in the card later.
    if (!Options.Load(optionsFile).CleanPages) return 0;
    for (var tries = 0; tries < 10; tries++)
    {
        if (await signer.Root() is { } made) { WindowsSide.TrustFromSetup(new(made)); return 0; }
        await Task.Delay(1000); // the service has only just been started
    }
    return 1;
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
