using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace AdBlocker.Core;

public sealed record NewVersion(Version Version, string SetupName, Uri Setup, Uri Sums);

/// <summary>
/// Looks at the releases on GitHub. The question carries nothing about this PC or its user.
/// A setup is only used if it comes from the own releases and fits the checksum published beside it.
/// </summary>
public sealed class Updates(HttpClient web)
{
    public const string Repository = "Husnexa/Ad-Blocker-Porn-Blocker";
    private const string SumsName = "SHA256SUMS.txt";
    private const long LargestSetup = 200 * 1024 * 1024;

    public static HttpClient NewClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AdBlockerPornBlocker", null)); // GitHub refuses requests without a name
        return client;
    }

    /// <summary>False if the last look got no answer from GitHub.</summary>
    public bool Reached { get; private set; }

    /// <summary>The newer version, or null if there is none or GitHub cannot be reached.</summary>
    public async Task<NewVersion?> Look(Version mine)
    {
        Reached = false;
        try
        {
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var answer = await web.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", stop.Token);
            Reached = answer.IsSuccessStatusCode || answer.StatusCode == System.Net.HttpStatusCode.NotFound; // no release yet
            if (!answer.IsSuccessStatusCode) return null;
            using var release = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(stop.Token));
            var tag = release.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version) || Full(version) <= Full(mine)) return null;

            (string Name, Uri Address)? setup = null, sums = null;
            foreach (var asset in release.RootElement.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                if (!Uri.TryCreate(asset.GetProperty("browser_download_url").GetString(), UriKind.Absolute, out var address) || !IsOurs(address)) continue;
                if (name == SumsName) sums = (name, address);
                else if (name.Contains("Setup", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                    && name == Path.GetFileName(name)) setup = (name, address);
            }
            return setup is { } s && sums is { } c ? new NewVersion(version, s.Name, s.Address, c.Address) : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Downloads the setup into <paramref name="folder"/> and returns its path. Throws if it does not fit its checksum.</summary>
    public async Task<string> Fetch(NewVersion update, string folder)
    {
        var sums = await web.GetStringAsync(update.Sums);
        var wanted = sums.Split('\n')
            .Select(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .FirstOrDefault(words => words.Length == 2 && words[1].TrimStart('*') == update.SetupName)?[0]
            ?? throw new InvalidDataException("The release has no checksum for its setup.");

        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, update.SetupName);
        try
        {
            using var answer = await web.GetAsync(update.Setup, HttpCompletionOption.ResponseHeadersRead);
            answer.EnsureSuccessStatusCode();
            await using (var from = await answer.Content.ReadAsStreamAsync())
            await using (var to = File.Create(file))
            {
                var part = new byte[81920];
                int got;
                while ((got = await from.ReadAsync(part)) > 0)
                {
                    if (to.Length + got > LargestSetup) throw new InvalidDataException("The setup is too large.");
                    await to.WriteAsync(part.AsMemory(0, got));
                }
            }
            await using var done = File.OpenRead(file);
            var real = Convert.ToHexString(await SHA256.HashDataAsync(done));
            if (!real.Equals(wanted, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("The download does not fit its checksum.");
            return file;
        }
        catch
        {
            File.Delete(file);
            throw;
        }
    }

    private static bool IsOurs(Uri address) => address.Scheme == Uri.UriSchemeHttps && address.Host == "github.com"
        && address.AbsolutePath.StartsWith($"/{Repository}/releases/download/", StringComparison.OrdinalIgnoreCase);

    // "1.2" and "1.2.0" are the same version.
    private static Version Full(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0), Math.Max(v.Revision, 0));
}
