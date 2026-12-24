using System.Diagnostics;
using System.Net;
using AdBlocker.Core;

/// <summary>Tests with the real block list, on a free port. Usage: AdBlocker.Probe --list file dns-server</summary>
static class RealList
{
    // Must stay open: a mistake here would stop daily work.
    private static readonly string[] Open =
    [
        "www.google.com", "accounts.google.com", "mail.google.com", "drive.google.com", "fonts.googleapis.com", "fonts.gstatic.com",
        "www.youtube.com", "studio.youtube.com", "i.ytimg.com", "rr1---sn-abc.googlevideo.com", "youtubei.googleapis.com",
        "web.whatsapp.com", "www.facebook.com", "static.xx.fbcdn.net", "www.instagram.com", "x.com", "www.tiktok.com", "www.reddit.com",
        "github.com", "raw.githubusercontent.com", "api.github.com", "claude.ai", "api.anthropic.com", "chatgpt.com", "api.openai.com",
        "www.microsoft.com", "login.microsoftonline.com", "download.windowsupdate.com", "update.googleapis.com", "clients2.google.com",
        "www.paypal.com", "js.stripe.com", "cdnjs.cloudflare.com", "cdn.jsdelivr.net", "s3.amazonaws.com", "d111111abcdef8.cloudfront.net",
        "www.adspower.com", "api.adspower.net", "dolphin-anty.com", "anty-api.com", "ixbrowser.com", "www.nstbrowser.io",
        "www.netflix.com", "open.spotify.com", "www.wikipedia.org", "vidiq.com", "www.eluniversal.com.mx", "www.milenio.com", "www.infobae.com",
    ];

    // Ordinary and shared sites that lists for adults sometimes hold by mistake.
    private static readonly string[] Shared =
    [
        "google.com", "youtube.com", "facebook.com", "instagram.com", "whatsapp.com", "whatsapp.net", "twitter.com",
        "x.com", "t.co", "reddit.com", "redd.it", "redditstatic.com", "redditmedia.com", "tumblr.com",
        "pinterest.com", "pinimg.com", "imgur.com", "discord.com", "telegram.org", "t.me", "tiktok.com",
        "wikipedia.org", "wikimedia.org", "amazon.com", "amazonaws.com", "cloudfront.net", "cloudflare.com", "akamaihd.net",
        "fastly.net", "github.com", "github.io", "githubusercontent.com", "blogspot.com", "wordpress.com", "wp.com",
        "medium.com", "vimeo.com", "dailymotion.com", "twitch.tv", "archive.org", "mega.nz", "dropbox.com",
        "drive.google.com", "yahoo.com", "bing.com", "yandex.ru", "yandex.com", "vk.com", "baidu.com",
        "qq.com", "microsoft.com", "live.com", "office.com", "apple.com", "icloud.com", "netflix.com",
        "spotify.com", "ebay.com", "paypal.com", "stripe.com", "patreon.com", "linktr.ee", "bit.ly",
        "tinyurl.com", "infobae.com", "eluniversal.com.mx", "milenio.com", "reforma.com", "jornada.com.mx", "elpais.com",
        "bbc.com", "bbc.co.uk", "cnn.com", "dawn.com", "geo.tv", "daraz.pk", "olx.com.pk",
        "canva.com", "capcut.com", "adspower.com", "adspower.net", "dolphin-anty.com", "ixbrowser.com", "nstbrowser.io",
        "openai.com", "chatgpt.com", "claude.ai", "anthropic.com", "huggingface.co", "deviantart.com", "flickr.com",
        "500px.com", "imdb.com", "quora.com", "stackoverflow.com", "fandom.com", "blogger.com", "weebly.com",
        "wixsite.com", "godaddy.com", "namecheap.com", "sedo.com", "rumble.com", "bitchute.com", "ok.ru",
        "steamcommunity.com", "steampowered.com", "itch.io", "giphy.com", "tenor.com", "gofundme.com", "vidiq.com",
        "elevenlabs.io", "pexels.com", "pixabay.com", "unsplash.com", "shutterstock.com", "gettyimages.com", "cuartoscuro.com",
        "ko-fi.com", "substack.com", "urbandictionary.com", "plannedparenthood.org", "webmd.com", "healthline.com", "mayoclinic.org",
        "b-cdn.net", "fc2.com", "online.fr", "9gag.com", "mmm.page",
    ];

    // Well-known advert and tracking servers.
    private static readonly string[] Adverts =
    [
        "securepubads.g.doubleclick.net", "googleads.g.doubleclick.net", "pagead2.googlesyndication.com", "tpc.googlesyndication.com",
        "www.googleadservices.com", "adservice.google.com", "www.google-analytics.com", "ib.adnxs.com", "static.criteo.net",
        "cdn.taboola.com", "widgets.outbrain.com", "c.amazon-adsystem.com", "ads.pubmatic.com", "fastlane.rubiconproject.com",
        "sb.scorecardresearch.com", "static.hotjar.com", "bat.bing.com", "ads.yahoo.com", "an.facebook.com", "app-measurement.com",
    ];

    public static async Task<int> Run(string list, string dns)
    {
        var folder = Directory.CreateTempSubdirectory("adblocker-probe-").FullName;
        var file = Path.Combine(folder, "choices.json");
        var failures = 0;
        void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failures++; }

        await using (var blocker = new Blocker(file))
        {
            var clock = Stopwatch.StartNew();
            blocker.ReadLists([list]);
            Console.WriteLine($"{blocker.ListSize:N0} names read in {clock.ElapsedMilliseconds} ms");

            var closed = Open.Where(blocker.IsBlocked).ToArray();
            Check($"{Open.Length} daily sites stay open" + (closed.Length > 0 ? ", but not: " + string.Join(", ", closed) : ""), closed.Length == 0);
            var missed = Adverts.Where(a => !blocker.IsBlocked(a)).ToArray();
            Console.WriteLine($"info known advert servers blocked: {Adverts.Length - missed.Length} of {Adverts.Length}"
                + (missed.Length > 0 ? ", missed: " + string.Join(", ", missed) : ""));

            blocker.Start([new IPEndPoint(IPAddress.Parse(dns), 53)], 0);
            var advert = Adverts.First(blocker.IsBlocked);
            for (var i = 0; i < 3; i++) await Ask(blocker.Address!, advert);
            Check("three questions for one advert count once", blocker.EatenToday == 1 && blocker.Recent is [{ Times: 1 }]);
            blocker.Allow(advert);
            Check("Allow opens it and takes it off the list", !blocker.IsBlocked(advert) && blocker.Recent.Count == 0);
            blocker.Block("blocked-by-me.example.com");
            blocker.Turn(false);
        }
        await using (var again = new Blocker(file))
        {
            again.ReadLists([list]);
            Check("switch and choices survive a restart", !again.On && again.Choices.Count == 2);
            Check("today's number survives a restart, names do not", again.EatenToday == 1 && again.Week.Count == 7 && again.Recent.Count == 0);
            again.Turn(true);
            var allowed = again.Choices.First(c => c.Allowed).Name;
            again.Undo(allowed);
            Check("Undo blocks it again", again.IsBlocked(allowed) && again.IsBlocked("blocked-by-me.example.com"));
            GC.Collect();
            using var me = Process.GetCurrentProcess();
            Console.WriteLine($"info memory of this test process: {me.PrivateMemorySize64 / 1048576.0:N0} MB private, {GC.GetTotalMemory(true) / 1048576.0:N1} MB used by the app's own data");
        }
        var pretend = Path.Combine(folder, "adult.bin");
        PackedSet.Write(["adult.example", "other.example"], pretend);
        await using (var adult = new Blocker(Path.Combine(folder, "adult.json")))
        {
            adult.ReadLists([list]);
            adult.UseAdultFile(pretend);
            Check("18+: open while the switch is off", !adult.AdultBlocked && !adult.IsBlocked("www.adult.example"));
            adult.BlockAdult(true);
            Check("18+: blocked when switched on, daily sites stay open", adult.IsBlocked("www.adult.example") && !Open.Any(adult.IsBlocked));
            adult.Start([new IPEndPoint(IPAddress.Parse(dns), 53)], 0);
            await Ask(adult.Address!, "www.adult.example");
            Check("18+: not counted as an advert, but can be allowed", adult.EatenToday == 0 && adult.Recent is [{ Name: "www.adult.example" }]);
            adult.Allow("www.adult.example");
            Check("18+: Allow opens one site", !adult.IsBlocked("www.adult.example") && adult.IsBlocked("adult.example"));
        }
        // The real packed list, and next to it the names it was made of.
        var real = Path.Combine(Path.GetDirectoryName(list)!, "..", "adult", "sites.bin");
        if (File.Exists(real) && Environment.GetEnvironmentVariable("ADULT_NAMES") is { } source)
        {
            await using var full = new Blocker(Path.Combine(folder, "adult-real.json"));
            full.ReadLists([list]);
            static long Private() { GC.Collect(); using var me = System.Diagnostics.Process.GetCurrentProcess(); return me.PrivateMemorySize64 / 1024; }
            var memory = Private();
            full.UseAdultFile(real);
            full.BlockAdult(true);
            foreach (var name in Open) full.IsBlocked(name);
            Console.WriteLine($"info the switch takes {Private() - memory} KB of private memory");
            var names = File.ReadLines(source).Where(l => l.Length > 0 && l[0] != '#').ToArray();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var missed = names.Count(n => !full.IsBlocked(n));
            Check($"18+: all {names.Length} names of the real list are blocked", missed == 0);
            Console.WriteLine($"info {clock.Elapsed.TotalMicroseconds / names.Length:0.0} microseconds for one name");
            var wrong = Open.Concat(Shared).Where(full.IsBlocked).ToArray();
            Check($"18+: {Open.Length + Shared.Length} ordinary sites stay open {string.Join(' ', wrong)}", wrong.Length == 0);
        }
        await using (var later = new Blocker(Path.Combine(folder, "adult.json")))
        {
            later.UseAdultFile(pretend);
            Check("18+: switch survives a restart", later.AdultBlocked && later.IsBlocked("adult.example"));
            later.BlockAdult(false);
            Check("18+: off opens it again", !later.IsBlocked("adult.example"));
        }
        var days = Path.Combine(folder, "choices-days.json");
        DateOnly Ago(int n) => DateOnly.FromDateTime(DateTime.Now).AddDays(-n);
        File.WriteAllText(days, System.Text.Json.JsonSerializer.Serialize(new Dictionary<DateOnly, long> { [Ago(1)] = 5, [Ago(6)] = 7, [Ago(9)] = 99 }));
        await using (var week = new Blocker(file)) Check("week: right days, older ones are left out", week.Week.SequenceEqual([7, 0, 0, 0, 0, 5, 0]));
        Check("week: older days are deleted", !File.ReadAllText(days).Contains("99"));
        File.WriteAllText(days, "broken");
        await using (var broken = new Blocker(file)) Check("week: a damaged file does not stop the blocker", broken.EatenToday == 0);
        Directory.Delete(folder, true);
        Console.WriteLine(failures == 0 ? "ALL OK" : $"{failures} FAILED");
        return failures;
    }

    private static async Task Ask(IPEndPoint server, string name)
    {
        var bytes = new List<byte> { 0, 1, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
        foreach (var part in name.Split('.')) { bytes.Add((byte)part.Length); bytes.AddRange(System.Text.Encoding.ASCII.GetBytes(part)); }
        bytes.AddRange([0, 0, 1, 0, 1]);
        using var client = new System.Net.Sockets.UdpClient();
        client.Connect(server);
        await client.SendAsync(bytes.ToArray());
        using var wait = new CancellationTokenSource(6000);
        await client.ReceiveAsync(wait.Token);
    }
}
