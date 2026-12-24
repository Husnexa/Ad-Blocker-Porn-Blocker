using System.Runtime.InteropServices;
using AdBlocker.Core;

namespace AdBlocker.Service;

/// <summary>
/// The part that starts with Windows and has the right to change the DNS setting.
/// "--forget" destroys the key of the certificates, and "--put-back" only restores the old setting; the uninstaller calls it in case the service could not.
/// </summary>
static class Program
{
    private const string Name = "AdBlockerGhost";
    private const int OwnProcess = 0x10, Stopped = 1, Starting = 2, Stopping = 3, Running = 4;
    private const int AcceptStop = 1, AcceptShutdown = 4;
    private const int ControlStop = 1, ControlInterrogate = 4, ControlShutdown = 5;

    private static readonly string Data = ServiceSigner.Folder;
    private static readonly ManualResetEventSlim End = new();
    private static nint _handle;

    static unsafe int Main(string[] args)
    {
        if (args is ["--put-back"])
        {
            PutBack();
            return 0;
        }
        if (args is ["--forget"])
        {
            RootKey.Forget(ServiceSigner.KeyName, true);
            return 0;
        }
        fixed (char* name = Name)
        {
            var table = stackalloc Entry[2];
            table[0] = new Entry { Name = name, Main = &ServiceMain };
            table[1] = default;
            return StartServiceCtrlDispatcherW(table) ? 0 : Marshal.GetLastWin32Error();
        }
    }

    [UnmanagedCallersOnly]
    private static unsafe void ServiceMain(int count, char** words)
    {
        fixed (char* name = Name) _handle = RegisterServiceCtrlHandlerExW(name, &OnControl, 0);
        if (_handle == 0) return;
        Tell(Starting);
        var code = 0;
        try { Run().GetAwaiter().GetResult(); }
        catch (Exception e)
        {
            code = 1;
            Log(e);
            try { PutBack(); } catch (Exception again) { Log(again); }
        }
        Tell(Stopped, code);
    }

    // Without a folder that can be trusted, every adapter goes back to automatic.
    private static void PutBack() => Keeper.PutBack(OwnFolder.IsOurs(Data) ? Data : Path.Combine(AppContext.BaseDirectory, "nothing"), new WindowsDnsStore());

    private static async Task Run()
    {
        OwnFolder.Make(Data);
        await using var keeper = new Keeper(Data, new WindowsDnsStore());
        var lists = Path.Combine(AppContext.BaseDirectory, "lists");
        var adult = Path.Combine(lists, "adult", "sites.bin");
        await keeper.Start(Directory.GetFiles(lists), File.Exists(adult) ? adult : null);
        using var stop = new CancellationTokenSource();
        var listening = Pipe.Listen(keeper.Blocker, Pipe.Name, stop.Token, new RootKey(ServiceSigner.KeyName, Data, true),
            program => program.Equals(Path.Combine(AppContext.BaseDirectory, "AdBlocker.Pages.exe"), StringComparison.OrdinalIgnoreCase));
        // Reading the list needs memory only once.
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        Tell(Running);
        End.Wait();
        stop.Cancel();
        await listening;
    }

    [UnmanagedCallersOnly]
    private static int OnControl(int control, int type, nint data, nint context)
    {
        if (control is ControlStop or ControlShutdown)
        {
            Tell(Stopping);
            End.Set();
        }
        return control is ControlStop or ControlShutdown or ControlInterrogate ? 0 : 120;
    }

    private static unsafe void Tell(int state, int code = 0)
    {
        var status = new Status
        {
            Type = OwnProcess, State = state, Accepts = state == Running ? AcceptStop | AcceptShutdown : 0,
            ExitCode = code == 0 ? 0 : 1066, OwnCode = code, Wait = state is Starting or Stopping ? 15000 : 0,
        };
        SetServiceStatus(_handle, &status);
    }

    /// <summary>Only errors, never names of sites.</summary>
    private static void Log(Exception e)
    {
        try
        {
            OwnFolder.Make(Data);
            File.WriteAllText(Path.Combine(Data, "last-error.txt"), $"{DateTime.Now:u} {e}");
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException) { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Entry { public char* Name; public delegate* unmanaged<int, char**, void> Main; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Status { public int Type, State, Accepts, ExitCode, OwnCode, CheckPoint, Wait; }

    [DllImport("advapi32", SetLastError = true)] private static extern unsafe bool StartServiceCtrlDispatcherW(Entry* table);
    [DllImport("advapi32", SetLastError = true)] private static extern unsafe nint RegisterServiceCtrlHandlerExW(char* name, delegate* unmanaged<int, int, nint, nint, int> handler, nint context);
    [DllImport("advapi32", SetLastError = true)] private static extern unsafe bool SetServiceStatus(nint handle, Status* status);
}
