using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using AdBlocker.Core;

namespace AdBlocker;

/// <summary>Looks for a new version once a day and when the window is opened, and installs it when the user asks for it. Never by itself.</summary>
public sealed class UpdateWatch(Updates? updates = null)
{
    private readonly Updates _updates = updates ?? new(Updates.NewClient());
    private bool _busy;
    private string _said = "";
    private DateTime _reached;

    public static Version Mine { get; } = Assembly.GetExecutingAssembly().GetName().Version!;
    public NewVersion? Found { get; private set; }
    public string Status => _said.Length > 0 ? Words.Of(_said) : "";
    public event Action? Changed;

    /// <summary>For pictures.</summary>
    public static UpdateWatch Example() => new() { Found = new(new Version(1, 2, 0), "", new Uri("https://github.com"), new Uri("https://github.com")) };

    /// <summary>Once a day. Without internet, for example right after the start of Windows, again an hour later.</summary>
    public Task LookIfDue() => DateTime.UtcNow - _reached < TimeSpan.FromHours(23.5) ? Task.CompletedTask : Look(false);

    /// <summary>When the window is opened, so that a new version shows there at once and not up to a day later.</summary>
    public Task LookNow() => DateTime.UtcNow - _reached < TimeSpan.FromMinutes(10) ? Task.CompletedTask : Look(false);

    /// <summary>True once for each newer version.</summary>
    public bool IsNews(Options options)
    {
        if (Found is not { } found || options.ToldVersion == found.Version.ToString()) return false;
        options.ToldVersion = found.Version.ToString();
        return true;
    }

    public async Task Look(bool asked)
    {
        if (_busy) return;
        _busy = true;
        if (asked) Say("upd_looking");
        Found = await _updates.Look(Mine) ?? Found;
        if (_updates.Reached) _reached = DateTime.UtcNow;
        _busy = false;
        Say(Found is not null ? "" : asked ? _updates.Reached ? "upd_none" : "upd_offline" : _said);
    }

    /// <summary>At the start: a setup that has done its work is not needed any more. One that still runs goes the next time.</summary>
    public static void ForgetOld()
    {
        try { Directory.Delete(Path.Combine(Options.Folder, "update"), true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public async Task Install()
    {
        if (_busy || Found is not { } found) return;
        _busy = true;
        Say("upd_loading");
        try
        {
            var setup = await _updates.Fetch(found, Path.Combine(Options.Folder, "update"));
            Say("upd_permission");
            Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true });
        }
        catch (InvalidDataException) { Say("upd_damaged"); }
        catch (System.ComponentModel.Win32Exception) { Say("upd_cancelled"); }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException) { Say("upd_failed"); }
        finally { _busy = false; }
    }

    private void Say(string key)
    {
        _said = key;
        Changed?.Invoke();
    }
}
