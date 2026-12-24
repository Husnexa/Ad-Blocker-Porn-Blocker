using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace AdBlocker.Pages;

/// <summary>Everything the page cleaner changes in Windows, all of it for this user only.</summary>
public interface IWindowsSide
{
    bool IsTrusted(X509Certificate2 root);
    /// <summary>Windows asks the user. False if they say no.</summary>
    bool Trust(X509Certificate2 root);
    void Distrust(X509Certificate2 root);
    /// <summary>The address of the proxy file that is set now, or null. "other" if another proxy is in use.</summary>
    string? ProxyFile { get; }
    void SetProxyFile(string? address);
    bool IsBrowser(IPEndPoint from);
}

public sealed partial class WindowsSide : IWindowsSide
{
    public const string Other = "other";
    private const string Name = "/ad-blocker-ghost.pac";

    public bool IsTrusted(X509Certificate2 root)
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser, OpenFlags.ReadOnly);
        return store.Certificates.Find(X509FindType.FindByThumbprint, root.Thumbprint, false).Count > 0;
    }

    public bool Trust(X509Certificate2 root)
    {
        try
        {
            using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser, OpenFlags.ReadWrite);
            store.Add(root);
            return true;
        }
        catch (CryptographicException) { return false; }
    }

    /// <summary>
    /// For the setup, which has explained the certificate and got a yes: trusts it without the second question of Windows.
    /// Does nothing if the administrator is somebody else than the person at the screen, because the keys belong to one user.
    /// </summary>
    public static void TrustFromSetup(X509Certificate2 root)
    {
        using var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine, OpenFlags.ReadWrite);
        store.Add(root);
    }

    public static bool IsPersonAtScreen()
    {
        if (!WTSQuerySessionInformationW(0, -1, 5, out var name, out _)) return false;
        try { return Environment.UserName.Equals(Marshal.PtrToStringUni(name), StringComparison.OrdinalIgnoreCase); }
        finally { WTSFreeMemory(name); }
    }

    public void Distrust(X509Certificate2 root)
    {
        try
        {
            using var all = new X509Store(StoreName.Root, StoreLocation.LocalMachine, OpenFlags.ReadWrite);
            all.Remove(root);
        }
        catch (CryptographicException) { } // not an administrator
        if (!IsTrusted(root)) return;
        try
        {
            using var store = new X509Store(StoreName.Root, StoreLocation.CurrentUser, OpenFlags.ReadWrite);
            store.Remove(root);
        }
        catch (CryptographicException) { } // the user said no
    }

    public string? ProxyFile
    {
        get
        {
            var (flags, file) = Read();
            if ((flags & 2) != 0) return Other;
            if ((flags & 4) == 0 || string.IsNullOrEmpty(file)) return null;
            return file.StartsWith("http://127.0.0.1:", StringComparison.Ordinal) && file.EndsWith(Name, StringComparison.Ordinal) ? file : Other;
        }
    }

    public void SetProxyFile(string? address)
    {
        var flags = Read().Flags;
        Write(address is null ? flags & ~4 | 1 : flags | 4 | 1, address ?? "");
    }

    public bool IsBrowser(IPEndPoint from)
    {
        var id = OwnerOf(from.Port);
        return id != 0 && PathOf(id) is { } path && Browsers.Contains(path);
    }

    // Only in the folders where Chrome and Edge install themselves. Browsers built on them are left as they are.
    private static readonly HashSet<string> Browsers = new(
        from folder in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.LocalApplicationData }
        from program in new[] { @"Google\Chrome\Application\chrome.exe", @"Microsoft\Edge\Application\msedge.exe" }
        select Path.Combine(Environment.GetFolderPath(folder), program), StringComparer.OrdinalIgnoreCase);

    private static unsafe uint OwnerOf(int port)
    {
        var size = 64 * 1024;
        for (var tries = 0; tries < 4; tries++)
        {
            var table = new byte[size];
            fixed (byte* start = table)
            {
                var result = GetExtendedTcpTable(start, ref size, false, 2, 5, 0); // IPv4, all, with process
                if (result == 122) { size += 4096; continue; }
                if (result != 0) return 0;
                var rows = *(int*)start;
                for (var row = (uint*)(start + 4); rows-- > 0; row += 6) // state, own address, own port, other address, other port, process
                    if (row[1] == 0x0100007F && (ushort)IPAddress.NetworkToHostOrder((short)row[2]) == port) return row[5];
            }
        }
        return 0;
    }

    private static unsafe string? PathOf(uint id)
    {
        var process = OpenProcess(0x1000, false, id); // only its name
        if (process == 0) return null;
        try
        {
            var text = stackalloc char[1024];
            var length = 1024;
            return QueryFullProcessImageNameW(process, 0, text, ref length) ? new string(text, 0, length) : null;
        }
        finally { CloseHandle(process); }
    }

    private static unsafe (int Flags, string? File) Read()
    {
        var options = stackalloc Option[2];
        options[0].Kind = 1;
        options[1].Kind = 4;
        var list = new OptionList { Size = sizeof(OptionList), Count = 2, Options = options };
        var size = sizeof(OptionList);
        if (!InternetQueryOptionW(0, 75, &list, ref size)) throw new Win32Exception();
        var file = Marshal.PtrToStringUni((nint)options[1].Value);
        if (options[1].Value != 0) GlobalFree((nint)options[1].Value);
        return ((int)options[0].Value, file);
    }

    private static unsafe void Write(int flags, string file)
    {
        fixed (char* text = file)
        {
            var options = stackalloc Option[2];
            options[0] = new() { Kind = 1, Value = flags };
            options[1] = new() { Kind = 4, Value = (long)text };
            var list = new OptionList { Size = sizeof(OptionList), Count = 2, Options = options };
            if (!InternetSetOptionW(0, 75, &list, sizeof(OptionList))) throw new Win32Exception();
        }
        InternetSetOptionW(0, 39, null, 0); // tells running browsers
        InternetSetOptionW(0, 37, null, 0);
    }

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct Option { [FieldOffset(0)] public int Kind; [FieldOffset(8)] public long Value; }

    private unsafe struct OptionList { public int Size; public nint Connection; public int Count; public int Error; public Option* Options; }

    [LibraryImport("wininet", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool InternetQueryOptionW(nint internet, int option, void* buffer, ref int size);
    [LibraryImport("wininet", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool InternetSetOptionW(nint internet, int option, void* buffer, int size);
    [LibraryImport("kernel32")] private static partial nint GlobalFree(nint memory);
    [LibraryImport("wtsapi32")] [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQuerySessionInformationW(nint server, int session, int what, out nint text, out int size);
    [LibraryImport("wtsapi32")] private static partial void WTSFreeMemory(nint memory);
    [LibraryImport("iphlpapi")]
    private static unsafe partial uint GetExtendedTcpTable(byte* table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool sorted, int family, int kind, int reserved);
    [LibraryImport("kernel32")] private static partial nint OpenProcess(uint rights, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool QueryFullProcessImageNameW(nint process, int kind, char* name, ref int length);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint handle);
}

/// <summary>For tests: remembers what would have been changed.</summary>
public sealed class PretendWindows(string folder, bool saysYes) : IWindowsSide
{
    private readonly ConcurrentDictionary<string, byte> _trusted = new();
    private string? _file = File.Exists(Path.Combine(folder, "other-proxy")) ? WindowsSide.Other : null;
    public bool IsTrusted(X509Certificate2 root) => _trusted.ContainsKey(root.Thumbprint);
    public bool Trust(X509Certificate2 root) { Note("trust"); return saysYes && _trusted.TryAdd(root.Thumbprint, 0); }
    public void Distrust(X509Certificate2 root) { Note("distrust"); _trusted.Clear(); }
    public string? ProxyFile => _file;
    public void SetProxyFile(string? address) { _file = address; Note("proxy " + (address ?? "none")); }
    public bool IsBrowser(IPEndPoint from) => true;
    private void Note(string what) => File.AppendAllText(Path.Combine(folder, "windows.txt"), what + "\n");
}
