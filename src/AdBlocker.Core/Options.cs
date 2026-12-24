using System.Text.Json;

namespace AdBlocker.Core;

public enum Theme { Windows, Light, Dark }

/// <summary>What this user chose for the card and the page cleaner.</summary>
public sealed class Options
{
    public Theme Theme { get; set; } = Theme.Windows;
    /// <summary>One of <see cref="Words"/>, or nothing for the language of Windows.</summary>
    public string Language { get; set; } = "";
    public bool CleanPages { get; set; } = true;
    public bool YouTube { get; set; } = true;
    public bool StopPopups { get; set; } = true;
    /// <summary>The large switch of the card.</summary>
    public bool Blocking { get; set; } = true;
    /// <summary>Sites whose pages are never opened, together with everything below them.</summary>
    public List<string> LeaveAlone { get; set; } = [];
    /// <summary>For the page cleaner; the service keeps its own note.</summary>
    public bool AdultBlocked { get; set; }
    public bool LookForUpdates { get; set; } = true;
    /// <summary>The newer version Windows has already told about, so that it is said only once.</summary>
    public string ToldVersion { get; set; } = "";

    /// <summary>Exists while the page cleaner runs.</summary>
    public const string PagesMutex = @"Local\AdBlocker.Pages";

    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AdBlockerGhost");

    public static Options Load(string file)
    {
        try { return JsonSerializer.Deserialize<Options>(File.ReadAllText(file)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllText(file + ".new", JsonSerializer.Serialize(this));
        File.Move(file + ".new", file, true);
    }
}
