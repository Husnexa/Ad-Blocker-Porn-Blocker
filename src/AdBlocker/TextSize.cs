using System.Windows;
using System.Windows.Media;

namespace AdBlocker;

/// <summary>The text size set in Windows under Accessibility. WPF does not follow it by itself.</summary>
public static class TextSize
{
    public static double Wanted => Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", 100) is int percent ? Math.Clamp(percent / 100.0, 1, 2.25) : 1;

    /// <summary>Makes everything larger together, but never larger than the screen has room for.</summary>
    public static double Use(FrameworkElement view, double wanted, Size smallest, Size screen)
    {
        var size = Math.Max(1, Math.Min(wanted, Math.Min(screen.Width / smallest.Width, screen.Height / smallest.Height)));
        view.LayoutTransform = size == 1 ? Transform.Identity : new ScaleTransform(size, size);
        return size;
    }
}
