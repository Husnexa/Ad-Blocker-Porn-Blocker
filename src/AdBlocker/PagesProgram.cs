using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using AdBlocker.Core;

namespace AdBlocker;

/// <summary>Starts the page cleaner. It follows the options by itself and ends when it is switched off.</summary>
public static class PagesProgram
{
    public static void Keep(Options options)
    {
        if (!options.CleanPages) return;
        if (Mutex.TryOpenExisting(Options.PagesMutex, out var running)) { running.Dispose(); return; }
        var program = Path.Combine(AppContext.BaseDirectory, "AdBlocker.Pages.exe");
        if (!File.Exists(program)) return;
        try { Process.Start(new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true })?.Dispose(); }
        catch (Win32Exception) { } // tried again in a minute
    }

    /// <summary>Why pages are not cleaned, or nothing if all is well.</summary>
    public static string Says()
    {
        try { return Words.Find(File.ReadAllText(Path.Combine(Options.Folder, "pages.txt"))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }
}
