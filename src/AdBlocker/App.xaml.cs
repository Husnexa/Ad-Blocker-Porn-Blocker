using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AdBlocker.Core;

namespace AdBlocker;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        if (e.Args is ["--logo", var assets])
        {
            Logo.Save(assets);
            Shutdown();
            return;
        }
        // "--picture <folder> [language]" draws the card into files and shows no window.
        if (e.Args is ["--picture", var folder, .. var tongue])
        {
            Words.Use(tongue.FirstOrDefault("en"));
            Directory.CreateDirectory(folder);
            foreach (var color in new[] { "Light", "Dark" })
            {
                Resources.MergedDictionaries[0] = new() { Source = new($"Colors.{color}.xaml", UriKind.Relative) };
                var name = color.ToLowerInvariant();
                foreach (var (on, update, file) in new[] { (true, false, "on"), (false, false, "off"), (true, true, "update") })
                    Picture(new Card(new ExampleGhost(on), new Options(), Watch(update), () => { }, () => { }), Path.Combine(folder, $"{file}-{name}.png"));
                foreach (var page in new[] { "home", "blocked", "sites", "options", "guide", "update" })
                {
                    var view = new MainView(new ExampleGhost(true), new Options { LeaveAlone = ["my-shop.example"] }, Watch(page == "update"), () => { }) { Width = 860, Height = 570 };
                    view.Go(page);
                    Picture(view, Path.Combine(folder, $"window-{page}-{name}.png"));
                }
            }
            Shutdown();
            return;
        }
        // "--quiet": started with Windows, so no card. Without it somebody clicked the icon and wants to see something.
        StartTray(e.Args is ["--pipe", var pipe, ..] ? pipe : Pipe.Name, !e.Args.Contains("--quiet"));
    }

    private Mutex? _one;
    private EventWaitHandle? _opened;
    private Tray? _tray;
    private static readonly string OptionsFile = Path.Combine(Options.Folder, "options.json");
    private MainWindow? _window;
    private readonly Options _options = Options.Load(OptionsFile);
    private readonly UpdateWatch _updates = new();
    private Func<MainView>? _newView;

    private void StartTray(string pipe, bool open)
    {
        _one = new Mutex(true, @"Local\AdBlocker.OnlyOne." + pipe, out var first);
        _opened = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AdBlocker.Open." + pipe);
        if (!first)
        {
            // It runs already: that one opens its card.
            if (open) _opened.Set();
            Shutdown();
            return;
        }
        Words.Use(_options.Language);
        var ghost = new PipeGhost(pipe);
        _newView = () => new(ghost, _options, _updates, OptionsChanged);
        _tray = new Tray(ghost, NewCard, OpenWindow, UseColors, () => { _tray!.Dispose(); Shutdown(); });
        ThreadPool.RegisterWaitForSingleObject(_opened, (_, _) => Dispatcher.BeginInvoke(OpenWindow), null, Timeout.Infinite, false);
        if (open) OpenWindow();
        var daily = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        daily.Tick += async (_, _) => { if (_options.LookForUpdates) await _updates.LookIfDue(); };
        daily.Start();
        _updates.Changed += TellUpdate;
        UpdateWatch.ForgetOld();
        if (_options.LookForUpdates) _ = _updates.LookIfDue();

        Card NewCard() => new(ghost, _options, _updates, OptionsChanged, OpenWindow);

        void TellUpdate()
        {
            if (_updates.Found is not { } found) return;
            var news = _updates.IsNews(_options);
            _tray!.ShowUpdate(Words.Of("version_here", found.Version), news && _window is null); // the window shows it itself
            if (!news) return;
            _options.CleanPages = Options.Load(OptionsFile).CleanPages; // the page cleaner notes a "no" there
            _options.Save(OptionsFile);
        }

        async void OpenWindow()
        {
            _tray!.Close();
            if (_window is null)
            {
                UseColors();
                _options.CleanPages = Options.Load(OptionsFile).CleanPages; // the page cleaner notes a "no" there
                ghost.WantsAll = true;
                await ghost.Look();
                if (_window is null)
                {
                    _window = new MainWindow(ghost, _newView());
                    _window.Closed += (_, _) => _window = null;
                    _window.Show();
                }
            }
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Activate();
            if (_options.LookForUpdates) await _updates.LookNow();
        }
        if (pipe != Pipe.Name) return; // a test
        PagesProgram.Keep(_options);
        var minute = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        minute.Tick += (_, _) => PagesProgram.Keep(Options.Load(OptionsFile));
        minute.Start();
    }

    private void OptionsChanged()
    {
        _options.Save(OptionsFile);
        UseColors();
        PagesProgram.Keep(_options);
        if (!Words.Use(_options.Language)) return;
        // Later, because the list of languages is still open.
        Dispatcher.BeginInvoke(() => { _tray?.NewMenu(); if (_updates.Found is { } found) _tray?.ShowUpdate(Words.Of("version_here", found.Version), false); _window?.Change(_newView!()); });
    }

    /// <summary>The user's choice, or light or dark as set in Windows.</summary>
    private void UseColors()
    {
        var light = _options.Theme == Theme.Light || _options.Theme == Theme.Windows && Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is not 0;
        Resources.MergedDictionaries[0] = new() { Source = new($"Colors.{(SystemParameters.HighContrast ? "Contrast" : light ? "Light" : "Dark")}.xaml", UriKind.Relative) };
        _window?.ColorTitle();
    }

    private static UpdateWatch Watch(bool update) => update ? UpdateWatch.Example() : new UpdateWatch();

    private static void Picture(FrameworkElement card, string file)
    {
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        card.UpdateLayout();
        var image = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth * 2), (int)Math.Ceiling(card.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        image.Render(card);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var stream = File.Create(file);
        png.Save(stream);
    }

    /// <summary>Invented events for pictures.</summary>
    private sealed class ExampleGhost(bool on) : IGhost
    {
        public bool On => on;
        public long EatenToday => Week[^1];
        public IReadOnlyList<long> Week => [2210, 1840, 2675, 1990, 3120, 2480, 1284];
        public IReadOnlyList<Eaten> Recent =>
            [new("ads.example.com", 12), new("tracker.example.net", 7), new("a-very-long-name.banners.example.org", 3), new("pixel.example.com", 1),
                new("banner.example.com", 31), new("counter.example.net", 18), new("video-ads.example.org", 9), new("metrics.example.com", 22), new("popups.example.net", 2)];
        public IReadOnlyList<Choice> Choices => [new("shop.example.com", true), new("annoying.example.net", false)];
        public bool AdultBlocked => false;
        public void BlockAdult(bool on) { }
        public void Turn(bool on) { }
        public void Allow(string name) { }
        public void Block(string name) { }
        public void Undo(string name) { }
    }
}
