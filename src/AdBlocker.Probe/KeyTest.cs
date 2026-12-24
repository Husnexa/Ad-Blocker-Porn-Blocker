using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Principal;
using AdBlocker.Core;

/// <summary>Who gets a certificate from the service, and whose files it believes. Keys of its own, which are destroyed at the end.</summary>
static class KeyTest
{
    public static async Task<int> Run()
    {
        var failures = 0;
        void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failures++; }
        var folder = Directory.CreateTempSubdirectory("adblocker-probe-").FullName;
        var name = "Ad Blocker Ghost probe " + Environment.ProcessId;
        var admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        using var site = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var siteKey = site.ExportSubjectPublicKeyInfo();
        try
        {
            // Somebody has left a key under our name before we came.
            using var foreign = new ECDsaCng(CngKey.Create(CngAlgorithm.ECDsaP256, name));
            var theirs = foreign.ExportSubjectPublicKeyInfo();
            var signer = new RootKey(name, folder, false);
            using var root = new X509Certificate2((await signer.Root())!);
            Check("key: one that was left there is not used", !root.PublicKey.ExportSubjectPublicKeyInfo().AsSpan().SequenceEqual(theirs));
            using var leaf = new X509Certificate2((await signer.Sign("www.example.com", siteKey))!);
            using var chain = new X509Chain { ChainPolicy = { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck } };
            chain.ChainPolicy.CustomTrustStore.Add(root);
            Check("key: a site's certificate is good for that site and a few days", chain.Build(leaf) && leaf.MatchesHostname("www.example.com") && !leaf.MatchesHostname("example.com") && leaf.NotAfter < DateTime.Now.AddDays(4));
            Check("key: nothing for what is no site", await signer.Sign("*.example.com", siteKey) is null && await signer.Sign("localhost", siteKey) is null);
            Check("key: the same after a new start", (await new RootKey(name, folder, false).Root())!.AsSpan().SequenceEqual(root.RawData));

            var pipe = "AdBlocker.Test." + Guid.NewGuid().ToString("N");
            var mayAsk = false;
            string? seen = null;
            await using var ghost = new Blocker(Path.Combine(folder, "choices.json"));
            using var stop = new CancellationTokenSource();
            var listening = Pipe.Listen(ghost, pipe, stop.Token, signer, program => { seen = program; return mayAsk; });
            Check("pipe: another program gets no certificate", await Pipe.AskCertificate("example.com", siteKey, pipe) is null && seen == Environment.ProcessPath);
            mayAsk = true;
            Check("pipe: the page cleaner gets one", await Pipe.AskCertificate("example.com", siteKey, pipe) is { Length: > 100 });
            Check("pipe: and the public root", (await Pipe.AskCertificate(null, null, pipe) ?? []).AsSpan().SequenceEqual(root.RawData));
            Check("pipe: nonsense for a key does no harm", await Pipe.AskCertificate("example.com", [1, 2, 3], pipe) is null && await Pipe.Ask(new("look"), pipe) is not null);

            // Eight that ask and then never read
            var stuck = new List<NamedPipeClientStream>();
            for (var i = 0; i < 8; i++)
            {
                var one = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous);
                await one.ConnectAsync(5000);
                await one.WriteAsync("{\"Do\":\"look\"}\n"u8.ToArray());
                stuck.Add(one);
            }
            var again = false;
            for (var i = 0; i < 4 && !again; i++) again = await Pipe.Ask(new("look"), pipe) is not null;
            Check("pipe: programs that never read do not block it for good", again);
            stuck.ForEach(s => s.Dispose());
            stop.Cancel();
            await listening;
        }
        finally { RootKey.Forget(name, false); }
        Check("key: gone at the end", !CngKey.Exists(name));

        var link = Path.Combine(folder, "link");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{Environment.SystemDirectory}\"") { CreateNoWindow = true })!.WaitForExit();
        Check("folder: a link to another place is not ours", Directory.Exists(link) && !OwnFolder.IsOurs(link));
        Directory.Delete(link);
        if (!admin) { Console.WriteLine("     the rest about the folder needs an administrator"); Directory.Delete(folder, true); return failures; }

        // Put there by an ordinary user before the app came
        var data = Path.Combine(folder, "data");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "dns.json"), "{\"x\":[\"6.6.6.6\"]}");
        var rights = new DirectorySecurity();
        rights.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null));
        Rights.On(() => new DirectoryInfo(data).SetAccessControl(rights));
        Check("folder: one of somebody else is not ours", !OwnFolder.IsOurs(data));
        OwnFolder.Make(data);
        var now = new DirectoryInfo(data).GetAccessControl();
        var write = now.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Any(r => ((SecurityIdentifier)r.IdentityReference).IsWellKnown(WellKnownSidType.BuiltinUsersSid) && (r.FileSystemRights & FileSystemRights.Write) != 0);
        Check("folder: it is replaced, empty, and users can only read", OwnFolder.IsOurs(data) && !File.Exists(Path.Combine(data, "dns.json")) && !write);
        // The key as the service has it
        try
        {
            var signer = new RootKey(name, data, true);
            Check("key: made for the whole PC", (await signer.Root()) is { Length: > 100 } && CngKey.Exists(name, CngProvider.MicrosoftSoftwareKeyStorageProvider, CngKeyOpenOptions.MachineKey));
            using var key = CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider, CngKeyOpenOptions.MachineKey);
            var who = new RawSecurityDescriptor(key.GetProperty("Security Descr", (CngPropertyOptions)4).GetValue()!, 0).DiscretionaryAcl!;
            Check("key: only Windows and administrators may use it", who.Count > 0 && who.Cast<CommonAce>().All(a => a.SecurityIdentifier.IsWellKnown(WellKnownSidType.LocalSystemSid) || a.SecurityIdentifier.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)));
        }
        finally { RootKey.Forget(name, true); }
        Directory.Delete(folder, true);
        return failures;
    }
}

/// <summary>Giving a folder to somebody else needs a right that administrators have but must switch on.</summary>
static class Rights
{
    public static void On(Action what) { System.Diagnostics.Process.EnterDebugMode(); Restore(); what(); }

    private static void Restore()
    {
        OpenProcessToken(System.Diagnostics.Process.GetCurrentProcess().Handle, 0x28, out var token);
        var wish = new Wish { Count = 1, On = 2 };
        LookupPrivilegeValueW(null, "SeRestorePrivilege", out wish.Id);
        AdjustTokenPrivileges(token, false, ref wish, 0, 0, 0);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)]
    private struct Wish { public int Count; public long Id; public int On; }
    [System.Runtime.InteropServices.DllImport("advapi32")] private static extern bool OpenProcessToken(nint process, int rights, out nint token);
    [System.Runtime.InteropServices.DllImport("advapi32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] private static extern bool LookupPrivilegeValueW(string? system, string name, out long id);
    [System.Runtime.InteropServices.DllImport("advapi32")] private static extern bool AdjustTokenPrivileges(nint token, bool none, ref Wish wish, int length, nint before, nint size);
}
