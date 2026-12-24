using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AdBlocker.Core;

namespace AdBlocker;

/// <summary>What the large window shows: home, the blocked names, the sites and the options.</summary>
public partial class MainView : UserControl
{
    private readonly IGhost _ghost;
    private readonly Options _options;
    private readonly UpdateWatch _updates;
    private readonly Action _optionsChanged;
    private bool _showing = true; // the switches move by themselves, not by a person

    public MainView(IGhost ghost, Options options, UpdateWatch updates, Action optionsChanged)
    {
        InitializeComponent();
        Speech.Dress(this);
        (_ghost, _options, _updates, _optionsChanged) = (ghost, options, updates, optionsChanged);
        LookLight.IsChecked = options.Theme == Theme.Light;
        LookDark.IsChecked = options.Theme == Theme.Dark;
        LookWindows.IsChecked = options.Theme == Theme.Windows;
        // Whoever chose a language by mistake finds the way back.
        TongueText.Text = Words.Of("language") + (Words.Code == "en" ? "" : " · Language");
        Tongue.ItemsSource = (string[])[Words.Of("windows"), .. Words.All.Select(l => l.Name)];
        Tongue.SelectedIndex = 1 + Array.FindIndex(Codes, c => c == options.Language);
        System.Windows.Automation.AutomationProperties.SetName(Tongue, Words.Of("language"));
        CleanPages.IsChecked = options.CleanPages;
        YouTube.IsChecked = options.YouTube;
        Popups.IsChecked = options.StopPopups;
        LookForUpdates.IsChecked = options.LookForUpdates;
        VersionText.Text = Words.Of("version", UpdateWatch.Mine.ToString(3));
        updates.Changed += ShowUpdate;
        GoHome.IsChecked = true;
        ShowUpdate();
        ShowNow();
        _showing = false;
    }

    public void Leave() => _updates.Changed -= ShowUpdate;

    public void Go(string page) => (page switch { "blocked" => GoBlocked, "sites" => GoSites, "options" => GoOptions, "guide" => GoGuide, _ => GoHome }).IsChecked = true;

    private void OnGo(object sender, RoutedEventArgs e)
    {
        foreach (var (button, page) in new (RadioButton, UIElement)[] { (GoHome, Home), (GoBlocked, Blocked), (GoSites, Sites), (GoOptions, OptionsPage), (GoGuide, Guide) })
            page.Visibility = button == sender ? Visibility.Visible : Visibility.Collapsed;
        if (_ghost is not null) ShowNow();
    }

    /// <summary>Rows do not move away under the mouse or the keyboard; everything else is always fresh.</summary>
    public void Refresh()
    {
        ShowHome();
        ShowPages();
        if (!BlockedRows.IsMouseOver && !BlockedRows.IsKeyboardFocusWithin) ShowBlocked();
        if (!ChoiceRows.IsMouseOver && !ChoiceRows.IsKeyboardFocusWithin) ShowSites();
    }

    private void ShowNow() { ShowHome(); ShowPages(); ShowBlocked(); ShowSites(); }

    private void ShowHome()
    {
        var on = _ghost.On;
        _showing = true;
        Power.IsChecked = on;
        Power.IsEnabled = Adult.IsEnabled = _ghost.Reachable;
        Adult.IsChecked = _ghost.AdultBlocked;
        _showing = false;
        PowerText.Text = Words.Of(on ? "on" : "off");
        Buddy.Sleep(!on);
        SmallGhost.Sleep(!on);
        Says.Text = !_ghost.Reachable ? Words.Of("not_running") : !on ? Words.Of("sleeping") : _ghost.EatenToday == 0 ? Words.Of("hungry") : Words.Of("yum", $"{_ghost.EatenToday:N0}");
        SaysMore.Text = Words.Of(!_ghost.Reachable ? "gone"
            : !on ? "off_below"
            : _ghost.EatenToday == 0 ? "none_today" : "whole_pc");

        WeekHead.Visibility = Bars.Visibility = _ghost.Reachable ? Visibility.Visible : Visibility.Hidden;
        var week = _ghost.Week;
        WeekTotal.Text = Words.Of("in_all", $"{week.Sum():N0}");
        var days = CultureInfo.GetCultureInfo(Words.Tag).DateTimeFormat;
        var most = Math.Max(1, week.Max());
        Bars.Children.Clear();
        for (var i = 0; i < week.Count; i++)
        {
            var today = i == week.Count - 1;
            var day = DateTime.Today.AddDays(i - week.Count + 1);
            var number = Text($"{week[i]:N0}", "Text2", 12);
            var name = Text(today ? Words.Of("today") : days.GetAbbreviatedDayName(day.DayOfWeek), today ? "Text" : "Text2", 12.5);
            if (today) name.FontWeight = FontWeights.SemiBold;
            var bar = new Border { CornerRadius = new CornerRadius(6), Height = Math.Max(4, 118.0 * week[i] / most), Margin = new Thickness(0, 4, 0, 6), VerticalAlignment = VerticalAlignment.Bottom, Opacity = today ? 1 : 0.45 };
            bar.SetResourceReference(Border.BackgroundProperty, "Accent");
            Bars.Children.Add(new StackPanel { Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Bottom, Children = { number, bar, new Viewbox { Child = name, StretchDirection = StretchDirection.DownOnly } } });
        }
    }

    private static TextBlock Text(string text, string color, double size)
    {
        var block = new TextBlock { Text = text, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center };
        block.SetResourceReference(TextBlock.ForegroundProperty, color);
        return block;
    }

    private void ShowBlocked()
    {
        var wanted = Search.Text.Trim();
        var all = _ghost.Recent;
        var rows = all.Where(r => r.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (BlockedRows.ItemsSource is not Eaten[] old || !old.SequenceEqual(rows)) BlockedRows.ItemsSource = rows;
        BlockedEmpty.Text = !_ghost.Reachable ? Words.Of("list_gone") : rows.Length > 0 ? "" : all.Count > 0 ? Words.Of("no_hit", wanted) : Words.Of("none_yet");
    }

    private void ShowSites()
    {
        LeaveRows.Children.Clear();
        foreach (var site in _options.LeaveAlone)
            LeaveRows.Children.Add(Rows.Make(this, site, Words.Of("left_alone"), Words.Of("undo"), () => { _options.LeaveAlone.Remove(site); _optionsChanged(); ShowSites(); }));
        ChoicesTitle.Visibility = _ghost.Choices.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ChoiceRows.Children.Clear();
        foreach (var choice in _ghost.Choices)
            ChoiceRows.Children.Add(Rows.Make(this, choice.Name, Words.Of(choice.Allowed ? "always_allowed" : "always_blocked"), Words.Of("undo"), () => { _ghost.Undo(choice.Name); ShowSites(); }));
    }

    private void ShowPages()
    {
        YouTube.IsEnabled = Popups.IsEnabled = _options.CleanPages;
        PagesSay.Text = PagesProgram.Says();
        PagesSay.Visibility = PagesSay.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ShowUpdate()
    {
        var found = _updates.Found;
        UpdateBar.Visibility = found is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateText.Text = found is null ? "" : Words.Of("version_here", found.Version);
        UpdateSays.Text = _updates.Status;
        UpdateSays.Visibility = _updates.Status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        CheckNow.Content = Words.Of(found is null ? "check" : "update");
        CheckSays.Text = _updates.Status.Length > 0 ? _updates.Status : UpdateText.Text;
        CheckSays.Visibility = CheckSays.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPower(object sender, RoutedEventArgs e)
    {
        if (_showing) return;
        _ghost.Turn(Power.IsChecked == true);
        if (_ghost.Reachable) _options.Blocking = _ghost.On;
        _optionsChanged();
        ShowNow();
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => ShowBlocked();

    private void OnAllow(object sender, RoutedEventArgs e)
    {
        _ghost.Allow(((Eaten)((FrameworkElement)sender).DataContext).Name);
        ShowNow();
    }

    private void OnLeaveKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) OnLeave(sender, e); }
    private void OnBlockKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) OnBlock(sender, e); }

    private void OnLeave(object sender, RoutedEventArgs e)
    {
        if (Take(LeaveName, LeaveSays) is not { } site) return;
        if (!_options.LeaveAlone.Contains(site)) _options.LeaveAlone.Add(site);
        _optionsChanged();
        ShowSites();
    }

    private void OnBlock(object sender, RoutedEventArgs e)
    {
        if (Take(BlockName, BlockSays) is not { } name) return;
        _ghost.Block(name);
        ShowSites();
    }

    /// <summary>The site in a field. People paste whole addresses.</summary>
    private static string? Take(TextBox field, TextBlock says)
    {
        var text = field.Text.Trim();
        if (Uri.TryCreate(text.Contains("://") ? text : "https://" + text, UriKind.Absolute, out var address)) text = address.IdnHost;
        if (text.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) text = text[4..];
        var site = DomainSet.Clean(text) is { } clean && clean.Contains('.') ? clean : null;
        says.Text = site is null ? Words.Of("write_site") : "";
        if (site is null) { field.SelectAll(); field.Focus(); }
        else field.Clear();
        return site;
    }

    private void OnLook(object sender, RoutedEventArgs e)
    {
        if (_showing) return;
        _options.Theme = sender == LookLight ? Theme.Light : sender == LookDark ? Theme.Dark : Theme.Windows;
        _optionsChanged();
    }

    private static readonly string[] Codes = [.. Words.All.Select(l => l.Code)];

    private void OnTongue(object sender, SelectionChangedEventArgs e)
    {
        if (_showing) return;
        _options.Language = Tongue.SelectedIndex > 0 ? Codes[Tongue.SelectedIndex - 1] : "";
        _optionsChanged();
    }

    private void OnOption(object sender, RoutedEventArgs e)
    {
        if (_showing) return;
        _options.CleanPages = CleanPages.IsChecked == true;
        _options.YouTube = YouTube.IsChecked == true;
        _options.StopPopups = Popups.IsChecked == true;
        _options.LookForUpdates = LookForUpdates.IsChecked == true;
        _optionsChanged();
        ShowPages();
    }

    private void OnAdult(object sender, RoutedEventArgs e)
    {
        if (_showing) return;
        _ghost.BlockAdult(Adult.IsChecked == true);
        if (_ghost.Reachable) _options.AdultBlocked = _ghost.AdultBlocked;
        _optionsChanged();
        ShowNow();
    }

    private async void OnUpdate(object sender, RoutedEventArgs e) => await _updates.Install();

    private async void OnCheck(object sender, RoutedEventArgs e)
    {
        if (_updates.Found is null) await _updates.Look(true); else await _updates.Install();
    }
}
