using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace AdBlocker;

/// <summary>A name, a word about it, and a button.</summary>
public static class Rows
{
    public static DockPanel Make(FrameworkElement home, string name, string detail, string action, Action act)
    {
        var button = new Button { Content = action, Style = (Style)home.FindResource("Pill"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(button, $"{action} {name}");
        button.Click += (_, _) => act();
        DockPanel.SetDock(button, Dock.Right);

        var title = new TextBlock { Text = name, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = name };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        var small = new TextBlock { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        small.SetResourceReference(TextBlock.ForegroundProperty, "Text2");

        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        row.Children.Add(button);
        row.Children.Add(new StackPanel { Children = { title, small } });
        return row;
    }
}
