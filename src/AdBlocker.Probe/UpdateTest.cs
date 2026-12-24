using System.Net;
using System.Security.Cryptography;
using System.Text;
using AdBlocker.Core;

/// <summary>Updates against a pretend GitHub: nothing leaves this PC.</summary>
static class UpdateTest
{
    private sealed class PretendGitHub(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop) =>
            Task.FromResult(files.TryGetValue(request.RequestUri!.ToString(), out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    public static async Task<int> Run()
    {
        var failures = 0;
        void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failures++; }
        var folder = Directory.CreateTempSubdirectory("adblocker-probe-").FullName;
        var api = $"https://api.github.com/repos/{Updates.Repository}/releases/latest";
        var place = $"https://github.com/{Updates.Repository}/releases/download/v1.2.0/";
        var setup = Encoding.ASCII.GetBytes("pretend setup");
        var sum = Convert.ToHexString(SHA256.HashData(setup)).ToLowerInvariant();
        byte[] Release(string from) => Encoding.UTF8.GetBytes("{\"tag_name\":\"v1.2.0\",\"assets\":["
            + $"{{\"name\":\"Ad-Blocker-Porn-Blocker-Setup-1.2.0.exe\",\"browser_download_url\":\"{from}Ad-Blocker-Porn-Blocker-Setup-1.2.0.exe\"}},"
            + $"{{\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"{from}SHA256SUMS.txt\"}}]}}");

        var files = new Dictionary<string, byte[]>
        {
            [api] = Release(place),
            [place + "Ad-Blocker-Porn-Blocker-Setup-1.2.0.exe"] = setup,
            [place + "SHA256SUMS.txt"] = Encoding.ASCII.GetBytes($"{sum}  Ad-Blocker-Porn-Blocker-Setup-1.2.0.exe\n"),
        };
        var updates = new Updates(new HttpClient(new PretendGitHub(files)));
        var found = await updates.Look(new Version(1, 1, 0));
        Check("update: newer version is found", found?.Version == new Version(1, 2, 0));
        Check("update: same version is not offered", await updates.Look(new Version(1, 2, 0, 0)) is null);
        Check("update: older one is not offered", await updates.Look(new Version(2, 0)) is null);
        Check("update: right checksum is accepted", File.ReadAllBytes(await updates.Fetch(found!, folder)).SequenceEqual(setup));

        files[place + "Ad-Blocker-Porn-Blocker-Setup-1.2.0.exe"] = Encoding.ASCII.GetBytes("something else");
        var refused = false;
        try { await updates.Fetch(found!, folder); } catch (InvalidDataException) { refused = true; }
        Check("update: a changed file is refused and deleted", refused && Directory.GetFiles(folder).Length == 0);

        files[api] = Release("https://example.com/");
        Check("update: files from elsewhere are ignored", await updates.Look(new Version(1, 0)) is null);
        files.Remove(api);
        Check("update: no release yet is no error", await updates.Look(new Version(1, 0)) is null);

        var file = Path.Combine(folder, "options.json");
        new Options { Theme = Theme.Dark, YouTube = false }.Save(file);
        Check("options: kept", Options.Load(file) is { Theme: Theme.Dark, YouTube: false, CleanPages: true });
        File.WriteAllText(file, "{ broken");
        Check("options: a damaged file gives the usual ones", Options.Load(file).Theme == Theme.Windows);
        Directory.Delete(folder, true);
        Console.WriteLine(failures == 0 ? "ALL OK" : $"{failures} FAILED");
        return failures;
    }
}
