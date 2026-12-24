using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AdBlocker.Core;
using Forms = System.Windows.Forms;

namespace AdBlocker;

/// <summary>The icon beside the clock, and the card that opens from it.</summary>
public sealed class Tray : IDisposable
{
    private readonly PipeGhost _ghost;
    private readonly Func<Card> _newCard;
    private readonly Action _useColors;
    private readonly Func<Forms.ContextMenuStrip> _newMenu;
    private readonly Forms.NotifyIcon _icon;
    private readonly DispatcherTimer _look = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private Window? _window;
    private Card? _card;
    private long _closedAt;

    public Tray(PipeGhost ghost, Func<Card> newCard, Action openWindow, Action useColors, Action exit)
    {
        _ghost = ghost;
        _newCard = newCard;
        _useColors = useColors;
        _newMenu = () => Menu(openWindow, exit);
        _icon = new Forms.NotifyIcon { Icon = DrawIcon(), Text = Words.App, ContextMenuStrip = _newMenu(), Visible = true };
        _icon.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Open(); };
        _icon.BalloonTipClicked += (_, _) => openWindow();
        _look.Tick += async (_, _) => await Refresh();
    }

    /// <summary>A dot on the icon until the update is installed, and once a note from Windows. A click on it opens the window with the button.</summary>
    public void ShowUpdate(string text, bool tell)
    {
        var old = _icon.Icon;
        _icon.Icon = DrawIcon(true);
        old?.Dispose();
        _icon.Text = Words.App + "\n" + text;
        if (tell) _icon.ShowBalloonTip(10_000, Words.App, text, Forms.ToolTipIcon.None);
    }

    public static Forms.ContextMenuStrip Menu(Action openWindow, Action exit)
    {
        var menu = new Forms.ContextMenuStrip { RightToLeft = Words.RightToLeft ? Forms.RightToLeft.Yes : Forms.RightToLeft.No };
        menu.Items.Add(Words.Of("menu_open"), null, (_, _) => openWindow());
        menu.Items.Add(Words.Of("menu_close"), null, (_, _) => exit());
        return menu;
    }

    /// <summary>After a change of language.</summary>
    public void NewMenu()
    {
        var old = _icon.ContextMenuStrip;
        _icon.ContextMenuStrip = _newMenu();
        old?.Dispose();
    }

    public async void Open()
    {
        // The click on the icon has just closed the card: leave it closed.
        if (_window is not null || Environment.TickCount64 - _closedAt < 300) return;
        _useColors();
        await _ghost.Look();
        _card = _newCard();
        TextSize.Use(_card, TextSize.Wanted, new(364, 720), SystemParameters.WorkArea.Size);
        _window = new Window
        {
            Title = Words.App, Content = _card, SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None,
            AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
        };
        _window.SizeChanged += (_, _) => Place();
        _window.Deactivated += (_, _) => Close();
        _window.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        _window.Show();
        _window.Activate();
        _look.Start();
    }

    private async Task Refresh()
    {
        // Rows must not move away under the mouse or the keyboard.
        if (await _ghost.Look() && _card is { IsMouseOver: false, IsKeyboardFocusWithin: false }) _card.ShowNow();
    }

    private void Place()
    {
        if (_window is null) return;
        var area = SystemParameters.WorkArea;
        _window.Left = area.Right - _window.ActualWidth - 12;
        _window.Top = Math.Max(area.Top, area.Bottom - _window.ActualHeight - 12);
    }

    public void Close()
    {
        if (_window is not { } window) return;
        _window = null;
        _card = null;
        _look.Stop();
        _closedAt = Environment.TickCount64;
        window.Close();
    }

    public static System.Drawing.Icon DrawIcon(bool dot = false)
    {
        using var file = Application.GetResourceStream(new Uri("/AdBlocker;component/Assets/icon.ico", UriKind.Relative)).Stream;
        var plain = new System.Drawing.Icon(file, Forms.SystemInformation.SmallIconSize);
        if (!dot) return plain;
        using (plain)
        using (var picture = plain.ToBitmap())
        {
            using (var draw = System.Drawing.Graphics.FromImage(picture))
            {
                draw.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float size = picture.Width * 0.5f, at = picture.Width - size;
                draw.FillEllipse(System.Drawing.Brushes.White, at, 0, size - 0.5f, size - 0.5f);
                draw.FillEllipse(System.Drawing.Brushes.OrangeRed, at + size * 0.14f, size * 0.14f, size * 0.72f - 0.5f, size * 0.72f - 0.5f);
            }
            var handle = picture.GetHicon();
            try { using var made = System.Drawing.Icon.FromHandle(handle); return (System.Drawing.Icon)made.Clone(); }
            finally { DestroyIcon(handle); }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    public void Dispose()
    {
        Close();
        _icon.Visible = false;
        _icon.Dispose();
    }
}
