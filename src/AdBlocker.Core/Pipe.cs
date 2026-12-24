using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace AdBlocker.Core;

/// <summary>What the card may ask of the part that runs in the background. Nothing else is possible over the pipe.</summary>
public sealed record Request(string Do, string? Name = null, byte[]? Key = null);

public sealed record State(bool On, long EatenToday, Eaten[] Recent, Choice[] Choices, long[] Week, bool Adult = false);

public static partial class Pipe
{
    public const string Name = "AdBlocker.Ghost";
    private const int FewNames = 8; // enough for the small card
    private const int LongestRequest = 2048;
    private const int AtOnce = 32; // a browser that opens many tabs needs many certificates

    /// <summary>Answers cards until stopped. Only people signed in at this PC can connect, not the network.</summary>
    /// <param name="signer">Makes certificates, but only for programs that <paramref name="maySign"/> knows by their path.</param>
    public static async Task Listen(IGhost ghost, string name, CancellationToken stop, ISigner? signer = null, Func<string, bool>? maySign = null)
    {
        var first = true;
        var room = new SemaphoreSlim(AtOnce);
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try { await room.WaitAsync(stop); } catch (OperationCanceledException) { return; }
            try
            {
                var options = PipeOptions.Asynchronous | (first ? PipeOptions.FirstPipeInstance : 0);
                pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, AtOnce, PipeTransmissionMode.Byte, options, 0, 0, Rights());
                first = false;
                await pipe.WaitForConnectionAsync(stop);
                _ = Serve(pipe, ghost, stop, signer, maySign).ContinueWith(_ => room.Release(), TaskScheduler.Default);
            }
            catch (OperationCanceledException) { pipe?.Dispose(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                pipe?.Dispose();
                room.Release();
                try { await Task.Delay(1000, stop); } catch (OperationCanceledException) { return; }
            }
        }
    }

    private static PipeSecurity Rights()
    {
        var rights = new PipeSecurity();
        void Rule(WellKnownSidType who, PipeAccessRights what, AccessControlType type) =>
            rights.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(who, null), what, type));
        Rule(WellKnownSidType.NetworkSid, PipeAccessRights.FullControl, AccessControlType.Deny);
        Rule(WellKnownSidType.LocalSystemSid, PipeAccessRights.FullControl, AccessControlType.Allow);
        Rule(WellKnownSidType.InteractiveSid, PipeAccessRights.ReadWrite, AccessControlType.Allow);
        rights.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        return rights;
    }

    private static async Task Serve(NamedPipeServerStream pipe, IGhost ghost, CancellationToken stop, ISigner? signer, Func<string, bool>? maySign)
    {
        using (pipe)
        using (var wait = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            wait.CancelAfter(5000);
            try
            {
                var request = JsonSerializer.Deserialize<Request>(await ReadLine(pipe, LongestRequest, wait.Token));
                if (request is { Do: "certificate" })
                {
                    if (signer is null || PathOfClient(pipe) is not { } program || maySign?.Invoke(program) != true) return;
                    var made = request is { Name: { } site, Key: { } key } ? await signer.Sign(site, key) : await signer.Root();
                    await Say(pipe, JsonSerializer.Serialize(made), wait.Token);
                    return;
                }
                switch (request)
                {
                    case { Do: "on" }: ghost.Turn(true); break;
                    case { Do: "off" }: ghost.Turn(false); break;
                    case { Do: "adult-on" }: ghost.BlockAdult(true); break;
                    case { Do: "adult-off" }: ghost.BlockAdult(false); break;
                    case { Do: "allow", Name: { } name }: ghost.Allow(name); break;
                    case { Do: "block", Name: { } name }: ghost.Block(name); break;
                    case { Do: "undo", Name: { } name }: ghost.Undo(name); break;
                }
                if (request?.Do is not ("look" or "all")) Keeper.Flush();
                var state = new State(ghost.On, ghost.EatenToday, (request?.Do is "all" ? ghost.Recent : ghost.Recent.Take(FewNames)).ToArray(), ghost.Choices.ToArray(), ghost.Week.ToArray(), ghost.AdultBlocked);
                await Say(pipe, JsonSerializer.Serialize(state), wait.Token);
            }
            catch (Exception e) when (e is IOException or JsonException or OperationCanceledException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException) { }
        }
    }

    /// <summary>Sends a line and waits until the other side has read it and gone, but never longer than the time it has.</summary>
    private static async Task Say(NamedPipeServerStream pipe, string line, CancellationToken wait)
    {
        await pipe.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), wait);
        await pipe.ReadAsync(new byte[1], wait);
    }

    private static unsafe string? PathOfClient(NamedPipeServerStream pipe)
    {
        if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var id)) return null;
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

    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool GetNamedPipeClientProcessId(nint pipe, out uint id);
    [LibraryImport("kernel32")] private static partial nint OpenProcess(uint rights, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint id);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] private static unsafe partial bool QueryFullProcessImageNameW(nint process, int kind, char* name, ref int length);
    [LibraryImport("kernel32")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool CloseHandle(nint handle);

    /// <summary>A certificate for this site, or the public root if no site is given. Null if the service does not answer or refuses.</summary>
    public static Task<byte[]?> AskCertificate(string? host, byte[]? siteKey, string name = Name) => Ask<byte[]>(new("certificate", host, siteKey), name);

    /// <summary>Sends one request. Null if the background part does not answer.</summary>
    public static Task<State?> Ask(Request request, string name = Name) => Ask<State>(request, name);

    private static async Task<T?> Ask<T>(Request request, string name) where T : class
    {
        try
        {
            using var wait = new CancellationTokenSource(3000);
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(wait.Token);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request) + "\n"), wait.Token);
            return JsonSerializer.Deserialize<T>(await ReadLine(pipe, 1 << 20, wait.Token));
        }
        catch (Exception e) when (e is IOException or JsonException or OperationCanceledException or UnauthorizedAccessException) { return null; }
    }

    private static async Task<string> ReadLine(Stream stream, int longest, CancellationToken stop)
    {
        var all = new MemoryStream();
        var part = new byte[1024];
        while (true)
        {
            var got = await stream.ReadAsync(part, stop);
            if (got == 0) throw new IOException("The other side has gone.");
            var end = Array.IndexOf(part, (byte)'\n', 0, got);
            all.Write(part, 0, end >= 0 ? end : got);
            if (all.Length > longest) throw new IOException("Too long.");
            if (end >= 0) return Encoding.UTF8.GetString(all.ToArray());
        }
    }
}
