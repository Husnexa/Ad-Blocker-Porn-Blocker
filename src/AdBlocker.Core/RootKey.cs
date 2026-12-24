using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdBlocker.Core;

/// <summary>Makes the certificates with which pages are opened on this PC.</summary>
public interface ISigner
{
    /// <summary>The public part that Windows has to trust, or null if it does not exist yet.</summary>
    byte[]? Known();
    /// <summary>The same, but made if there is none. Null if the service does not answer.</summary>
    Task<byte[]?> Root();
    /// <summary>A certificate for one site, for the key of the page cleaner. Null if there is none to be had.</summary>
    Task<byte[]?> Sign(string host, byte[] siteKey);
}

/// <summary>
/// The key that all certificates of the app hang on. In everyday use it belongs to the service, out of reach of the programs
/// of the user: whoever has it could pretend to be any site on this PC. It cannot be exported.
/// </summary>
public sealed class RootKey(string name, string folder, bool forMachine) : ISigner
{
    public const string Subject = $"CN={Words.App} (made on this PC), O=M. Husnan";
    public const string FileName = "root.cer";
    private const int DaysForSite = 3;
    private readonly object _lock = new();
    private X509Certificate2? _root;

    public byte[]? Known() => File.Exists(Path.Combine(folder, FileName)) ? File.ReadAllBytes(Path.Combine(folder, FileName)) : null;
    public Task<byte[]?> Root() => Task.FromResult<byte[]?>(Open().RawData);

    public Task<byte[]?> Sign(string host, byte[] siteKey)
    {
        if (DomainSet.Clean(host) is not { } site) return Task.FromResult<byte[]?>(null);
        var request = new CertificateRequest(new X500DistinguishedName("CN=" + (site.Length <= 64 ? site : "site")), PublicKey.CreateFromSubjectPublicKeyInfo(siteKey, out _), HashAlgorithmName.SHA256);
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(site);
        request.CertificateExtensions.Add(names.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        lock (_lock)
        {
            var root = Open();
            request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(root, true, false));
            using var made = request.Create(root, DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(DaysForSite), RandomNumberGenerator.GetBytes(16));
            return Task.FromResult<byte[]?>(made.RawData);
        }
    }

    private X509Certificate2 Open()
    {
        lock (_lock)
        {
            if (_root is not null) return _root;
            var file = Path.Combine(folder, FileName);
            if (File.Exists(file) && CngKey.Exists(name, CngProvider.MicrosoftSoftwareKeyStorageProvider, Where))
            {
                var key = new ECDsaCng(CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider, Where));
                var saved = new X509Certificate2(file);
                if (saved.NotAfter > DateTime.Now.AddDays(30) && saved.PublicKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(key.ExportSubjectPublicKeyInfo()))
                    return _root = saved.CopyWithPrivateKey(key);
            }
            // A key without a file is not ours: everybody can leave one under this name and keep the rights to it.
            Forget(name, forMachine);
            var how = new CngKeyCreationParameters { ExportPolicy = CngExportPolicies.None, Provider = CngProvider.MicrosoftSoftwareKeyStorageProvider };
            if (forMachine)
            {
                how.KeyCreationOptions = CngKeyCreationOptions.MachineKey;
                const int onlyWhoMayUseIt = 4; // DACL_SECURITY_INFORMATION
                var rights = new System.Security.AccessControl.RawSecurityDescriptor("D:P(A;;GA;;;SY)(A;;GA;;;BA)");
                var bytes = new byte[rights.BinaryLength];
                rights.GetBinaryForm(bytes, 0);
                how.Parameters.Add(new CngProperty("Security Descr", bytes, (CngPropertyOptions)onlyWhoMayUseIt));
            }
            var fresh = new ECDsaCng(CngKey.Create(CngAlgorithm.ECDsaP256, name, how));
            var request = new CertificateRequest(Subject, fresh, HashAlgorithmName.SHA256);
            request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 0, true));
            request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
            _root = request.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(5));
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(file, _root.Export(X509ContentType.Cert));
            return _root;
        }
    }

    private CngKeyOpenOptions Where => Place(forMachine);
    private static CngKeyOpenOptions Place(bool forMachine) => forMachine ? CngKeyOpenOptions.MachineKey : CngKeyOpenOptions.UserKey;

    /// <summary>For the uninstaller. A certificate that somebody still trusts is worth nothing without its key.</summary>
    public static void Forget(string name, bool forMachine)
    {
        if (CngKey.Exists(name, CngProvider.MicrosoftSoftwareKeyStorageProvider, Place(forMachine)))
            CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider, Place(forMachine)).Delete();
    }
}

/// <summary>For the page cleaner: the service signs. The public part is read from the service's folder, where only Windows can write.</summary>
public sealed class ServiceSigner : ISigner
{
    public const string KeyName = "Ad Blocker Ghost root";
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AdBlockerGhost");

    public byte[]? Known()
    {
        var file = Path.Combine(Folder, RootKey.FileName);
        try { return OwnFolder.IsOurs(Folder) && OwnFolder.IsOurs(file) ? File.ReadAllBytes(file) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public async Task<byte[]?> Root() => await Pipe.AskCertificate(null, null) is null ? null : Known();
    public Task<byte[]?> Sign(string host, byte[] siteKey) => Pipe.AskCertificate(host, siteKey);
}
