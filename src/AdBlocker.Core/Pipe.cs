using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace AdBlocker.Core;

/// <summary>What the card may ask of the part that runs in the background. Nothing else is possible over the pipe.</summary>
public sealed record Request(string Do, string? Name = null);

public sealed record State(bool On, long EatenToday, Eaten[] Recent, Choice[] Choices, long[] Week, bool Adult = false);

public static class Pipe
{
    public const string Name = "AdBlocker.Ghost";
    private const int FewNames = 8; // enough for the small card
    private const int LongestRequest = 2048;

    /// <summary>Answers cards until stopped. Only people signed in at this PC can connect, not the network.</summary>
    public static async Task Listen(IGhost ghost, string name, CancellationToken stop)
    {
        var first = true;
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                var options = PipeOptions.Asynchronous | (first ? PipeOptions.FirstPipeInstance : 0);
                pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 8, PipeTransmissionMode.Byte, options, 0, 0, Rights());
                first = false;
                await pipe.WaitForConnectionAsync(stop);
                _ = Serve(pipe, ghost, stop);
            }
            catch (OperationCanceledException) { pipe?.Dispose(); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                pipe?.Dispose();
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

    private static async Task Serve(NamedPipeServerStream pipe, IGhost ghost, CancellationToken stop)
    {
        using (pipe)
        using (var wait = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            wait.CancelAfter(5000);
            try
            {
                var request = JsonSerializer.Deserialize<Request>(await ReadLine(pipe, LongestRequest, wait.Token));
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
                await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(state) + "\n"), wait.Token);
                await pipe.FlushAsync(wait.Token);
                pipe.WaitForPipeDrain();
            }
            catch (Exception e) when (e is IOException or JsonException or OperationCanceledException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Sends one request. Null if the background part does not answer.</summary>
    public static async Task<State?> Ask(Request request, string name = Name)
    {
        try
        {
            using var wait = new CancellationTokenSource(3000);
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(wait.Token);
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request) + "\n"), wait.Token);
            return JsonSerializer.Deserialize<State>(await ReadLine(pipe, 1 << 20, wait.Token));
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
