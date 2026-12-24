using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdBlocker.Core;

namespace AdBlocker.Pages;

/// <summary>
/// Makes the certificates that let this PC, and only this PC, clean encrypted pages.
/// The keys are made here, kept by Windows for this user, and marked so that they cannot be exported.
/// </summary>
public sealed class Authority
{
    private readonly ConcurrentDictionary<string, Lazy<X509Certificate2>> _sites = new();
    private readonly X509Certificate2 _root;
    private readonly ECDsaCng _siteKey;

    /// <summary>The public part, the only thing that has to be trusted by Windows.</summary>
    public X509Certificate2 PublicRoot { get; }

    /// <summary>The form in which Chrome takes a trusted key for one test run.</summary>
    public string SitePin => Convert.ToBase64String(SHA256.HashData(_siteKey.ExportSubjectPublicKeyInfo()));

    public Authority(string name, string folder)
    {
        var rootKey = new ECDsaCng(Key(name + " root"));
        _siteKey = new ECDsaCng(Key(name + " sites"));
        var file = Path.Combine(folder, "root.cer");
        X509Certificate2? known = null;
        if (File.Exists(file))
        {
            var saved = new X509Certificate2(file);
            var same = saved.PublicKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(rootKey.ExportSubjectPublicKeyInfo());
            if (same && saved.NotAfter > DateTime.Now.AddDays(30)) known = saved;
        }
        if (known is null)
        {
            var request = new CertificateRequest($"CN={Words.App} (made on this PC), O=M. Husnan", rootKey, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            using var made = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(5));
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(file, made.Export(X509ContentType.Cert));
            known = new X509Certificate2(file);
        }
        PublicRoot = known;
        _root = known.CopyWithPrivateKey(rootKey);
    }

    public X509Certificate2 For(string host) =>
        _sites.GetOrAdd(host.ToLowerInvariant(), h => new Lazy<X509Certificate2>(() => Make(h))).Value;

    private X509Certificate2 Make(string host)
    {
        var request = new CertificateRequest("CN=" + (host.Length <= 64 ? host : "site"), _siteKey, HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(host);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(_root, true, false));
        using var made = request.Create(_root, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(180), RandomNumberGenerator.GetBytes(16));
        return made.CopyWithPrivateKey(_siteKey);
    }

    private static CngKey Key(string name) => CngKey.Exists(name)
        ? CngKey.Open(name)
        : CngKey.Create(CngAlgorithm.ECDsaP256, name, new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.None });

    /// <summary>For the uninstaller: nothing of the keys stays behind.</summary>
    public static void Forget(string name)
    {
        foreach (var key in new[] { name + " root", name + " sites" })
            if (CngKey.Exists(key)) CngKey.Open(key).Delete();
    }
}
