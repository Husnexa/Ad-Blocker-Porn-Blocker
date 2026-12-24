using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdBlocker.Core;

namespace AdBlocker.Pages;

/// <summary>
/// Keeps the certificates that let this PC, and only this PC, clean encrypted pages. The service signs them; here is only
/// the key for the sites, which is new at every start and of no use without a signature that lasts a few days.
/// </summary>
public sealed class Authority
{
    private const int Most = 2000;
    private readonly ConcurrentDictionary<string, X509Certificate2> _sites = new();
    private readonly ECDsaCng _siteKey;
    private readonly byte[] _public;
    private readonly ISigner _signer;

    /// <summary>The form in which Chrome takes a trusted key for one test run.</summary>
    public string SitePin => Convert.ToBase64String(SHA256.HashData(_public));

    public Authority(string name, ISigner signer)
    {
        _signer = signer;
        Forget(name);
        _siteKey = new ECDsaCng(CngKey.Create(CngAlgorithm.ECDsaP256, name + " sites", new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.None }));
        _public = _siteKey.ExportSubjectPublicKeyInfo();
    }

    /// <summary>Has to be asked before a site is opened. False if there is no certificate; the site is then passed through unopened.</summary>
    public async Task<bool> Prepare(string host)
    {
        if (_sites.TryGetValue(host, out var known) && known.NotAfter > DateTime.Now.AddDays(1)) return true;
        if (await _signer.Sign(host, _public) is not { } signed) return false;
        using var made = new X509Certificate2(signed);
        if (_sites.Count >= Most) _sites.Clear();
        _sites[host] = made.CopyWithPrivateKey(_siteKey);
        return true;
    }

    public X509Certificate2? For(string host) => _sites.GetValueOrDefault(host);

    /// <summary>For the end and for the uninstaller: nothing of the keys stays behind.</summary>
    public static void Forget(string name)
    {
        // Before 0.1.0 was published, the root key was also kept here.
        foreach (var key in new[] { name + " root", name + " sites" })
            if (CngKey.Exists(key)) CngKey.Open(key).Delete();
    }
}
