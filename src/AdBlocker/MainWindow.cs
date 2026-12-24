using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AdBlocker.Core;

namespace AdBlocker;

/// <summary>The large window. Closing it only closes the window; blocking goes on.</summary>
public sealed class MainWindow : Window
{
    private readonly PipeGhost _ghost;
    private MainView _view;
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(1.5) };

    public MainWindow(PipeGhost ghost, MainView view)
    {
        (_ghost, _view) = (ghost, view);
        Title = Words.App;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/AdBlocker;component/Assets/icon.ico"));
        (Width, Height, MinWidth, MinHeight) = (860, 600, 640, 460);
        var room = SystemParameters.WorkArea.Size;
        var size = TextSize.Use(view, TextSize.Wanted, new(MinWidth, MinHeight), room);
        (MinWidth, MinHeight) = (MinWidth * size, MinHeight * size);
        (Width, Height) = (Math.Min(Width * size, room.Width), Math.Min(Height * size, room.Height));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "Panel");
        Content = view;
        ghost.WantsAll = true;
        _look.Tick += async (_, _) => { if (WindowState != WindowState.Minimized && await _ghost.Look()) _view.Refresh(); };
        _look.Start();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ColorTitle();
    }

    /// <summary>The same window in another language.</summary>
    public void Change(MainView view)
    {
        _view.Leave();
        _view = view;
        TextSize.Use(view, TextSize.Wanted, new(640, 460), SystemParameters.WorkArea.Size);
        view.Go("options");
        Content = view;
        view.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => view.Tongue.Focus());
    }

    public void Go(string page) => _view.Go(page);

    /// <summary>The title bar in the colours of the window. Older Windows keeps its own.</summary>
    public void ColorTitle()
    {
        var window = new WindowInteropHelper(this).Handle;
        if (window == 0 || TryFindResource("Panel") is not SolidColorBrush panel || TryFindResource("Text") is not SolidColorBrush text) return;
        Set(20, panel.Color.R < 128 ? 1 : 0);
        Set(35, Number(panel.Color));
        Set(36, Number(text.Color));

        void Set(int what, int value) => DwmSetWindowAttribute(window, what, ref value, sizeof(int));
        static int Number(Color c) => c.R | c.G << 8 | c.B << 16;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _look.Stop();
        _ghost.WantsAll = false;
        _view.Leave();
        base.OnClosing(e);
    }

    [DllImport("dwmapi")] private static extern int DwmSetWindowAttribute(nint window, int what, ref int value, int size);
}
