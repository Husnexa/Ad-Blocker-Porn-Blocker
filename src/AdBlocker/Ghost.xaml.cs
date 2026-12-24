using System.Windows;
using System.Windows.Controls;

namespace AdBlocker;

/// <summary>The little ghost. It eats adverts, or sleeps while blocking is off.</summary>
public partial class Ghost : UserControl
{
    public Ghost() => InitializeComponent();

    public void Sleep(bool asleep)
    {
        Awake.Visibility = asleep ? Visibility.Collapsed : Visibility.Visible;
        Asleep.Visibility = asleep ? Visibility.Visible : Visibility.Collapsed;
    }
}
