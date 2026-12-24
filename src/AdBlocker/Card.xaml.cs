using System.Windows;
using System.Windows.Controls;
using AdBlocker.Core;

namespace AdBlocker;

/// <summary>The small card beside the clock: the ghost, the switch, what it just ate and how to take that back.</summary>
public partial class Card : UserControl
{
    private const int RowsShown = 4;
    private readonly IGhost _ghost;
    private readonly Options _options;
    private readonly UpdateWatch _updates;
    private readonly Action _optionsChanged, _openWindow;
    private bool _showing; // the switch moves by itself, not by a person

    public Card(IGhost ghost, Options options, UpdateWatch updates, Action optionsChanged, Action openWindow)
    {
        InitializeComponent();
        Speech.Dress(this);
        (_ghost, _options, _updates, _optionsChanged, _openWindow) = (ghost, options, updates, optionsChanged, openWindow);
        updates.Changed += ShowUpdate;
        Unloaded += (_, _) => updates.Changed -= ShowUpdate;
        ShowUpdate();
        ShowNow();
    }

    public void ShowNow()
    {
        var on = _ghost.On;
        _showing = true;
        Power.IsChecked = on;
        _showing = false;
        PowerText.Text = Words.Of(on ? "on" : "off");
        Buddy.Sleep(!on);
        Power.IsEnabled = _ghost.Reachable;
        Says.Text = !_ghost.Reachable ? Words.Of("not_running") : !on ? Words.Of("sleeping") : _ghost.EatenToday == 0 ? Words.Of("hungry") : Words.Of("yum", $"{_ghost.EatenToday:N0}");
        SaysMore.Text = Words.Of(!_ghost.Reachable ? "gone"
            : !on ? "off_above"
            : _ghost.EatenToday == 0 ? "none_today" : "whole_pc");

        var recent = on ? _ghost.Recent.Take(RowsShown).ToArray() : [];
        RecentTitle.Visibility = recent.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        RecentRows.Children.Clear();
        foreach (var eaten in recent)
            RecentRows.Children.Add(Rows.Make(this, eaten.Name, $"{eaten.Times:N0}×", Words.Of("allow"), () => { _ghost.Allow(eaten.Name); ShowNow(); }));

        // Older choices are in the window.
        var choices = _ghost.Choices.Take(RowsShown).ToArray();
        ChoicesTitle.Visibility = choices.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ChoiceRows.Children.Clear();
        foreach (var choice in choices)
            ChoiceRows.Children.Add(Rows.Make(this, choice.Name, Words.Of(choice.Allowed ? "always_allowed" : "always_blocked"), Words.Of("undo"), () => { _ghost.Undo(choice.Name); ShowNow(); }));
    }

    private void ShowUpdate()
    {
        var found = _updates.Found;
        UpdateBar.Visibility = found is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateText.Text = found is null ? "" : Words.Of("version_here", found.Version);
        UpdateSays.Text = _updates.Status;
        UpdateSays.Visibility = _updates.Status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnOpen(object sender, RoutedEventArgs e) => _openWindow();

    private void OnPower(object sender, RoutedEventArgs e)
    {
        if (_showing) return;
        _ghost.Turn(Power.IsChecked == true);
        if (_ghost.Reachable) _options.Blocking = _ghost.On;
        _optionsChanged();
        ShowNow();
    }

    private async void OnUpdate(object sender, RoutedEventArgs e) => await _updates.Install();
}
