// Presses every button and switch of the app, once as a person does and once as a screen reader does, against a real blocker
// behind a test pipe. No window is shown and nothing in Windows is changed.
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AdBlocker;
using AdBlocker.Core;

static class Press
{
    static int _bad, _pressed;
    static void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) _bad++; }

    sealed class Web(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop) => Task.FromResult(answer());
    }

    static void Pump(int ms = 60)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    static T Wait<T>(Task<T> task) { while (!task.IsCompleted) Pump(10); return task.Result; }
    static void Finish(Task task) { while (!task.IsCompleted) Pump(10); }

    static IEnumerable<T> All<T>(DependencyObject at) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++)
        {
            var child = VisualTreeHelper.GetChild(at, i);
            if (child is T one) yield return one;
            foreach (var more in All<T>(child)) yield return more;
        }
    }

    /// <summary>Mouse and keyboard end in OnClick; a screen reader comes through the automation peer.</summary>
    static void Click(ButtonBase button, bool reader)
    {
        _pressed++;
        if (!button.IsEnabled) throw new InvalidOperationException("is switched off");
        var peer = UIElementAutomationPeer.CreatePeerForElement(button);
        if (!reader) button.GetType().GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic, [])!.Invoke(button, null);
        else if (peer is ISelectionItemProvider choose) choose.Select();
        else if (peer is IToggleProvider toggle) toggle.Toggle();
        else ((IInvokeProvider)peer).Invoke();
        Pump();
    }

    static bool VisibleIn(DependencyObject at, DependencyObject top)
    {
        for (var one = at; one is not null && one != top; one = VisualTreeHelper.GetParent(one)) if (one is UIElement { Visibility: not Visibility.Visible }) return false;
        return true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetDpiForSystem();

    static HwndSource Show(FrameworkElement view, int width, int height)
    {
        // Windows counts in dots of the screen, the view in its own units: on a screen at 150% the window has to be larger.
        (width, height) = ((int)Math.Ceiling(width * GetDpiForSystem() / 96.0), (int)Math.Ceiling(height * GetDpiForSystem() / 96.0));
        var source = new HwndSource(new HwndSourceParameters("test") { Width = width, Height = height, WindowStyle = unchecked((int)0x80000000), PositionX = -30000, PositionY = -30000 }) { RootVisual = view };
        view.UpdateLayout();
        return source;
    }

    [STAThread]
    static int Main(string[] args)
    {
        var folder = Directory.CreateTempSubdirectory("adblocker-press-").FullName;
        var pipe = "AdBlocker.Press." + Environment.ProcessId;
        var blocker = new Blocker(Path.Combine(folder, "choices.json"));
        blocker.ReadLists([args[0]]);
        blocker.UseAdultFile(args[1]);
        var count = typeof(Blocker).GetMethod("Count", BindingFlags.Instance | BindingFlags.NonPublic)!;
        void Eat(params string[] names) { foreach (var name in names) count.Invoke(blocker, [name]); }
        Eat("doubleclick.net", "ads.example.com", "tracker.example.net");
        var stop = new CancellationTokenSource();
        _ = Task.Run(() => Pipe.Listen(blocker, pipe, stop.Token));

        Words.Use("en");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var file in new[] { "Colors.Light.xaml", "Theme.xaml", "Logo.xaml" })
            if (file != "Logo.xaml") app.Resources.MergedDictionaries.Add(new() { Source = new($"/AdBlocker;component/{file}", UriKind.Relative) });
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());

        foreach (var reader in new[] { false, true })
        {
            var how = reader ? "screen reader" : "mouse";
            var ghost = new PipeGhost(pipe) { WantsAll = true };
            Wait(ghost.Look());
            var options = new Options();
            var saved = 0;
            Func<HttpResponseMessage> web = () => new(HttpStatusCode.NotFound);
            var updates = new UpdateWatch(new Updates(new HttpClient(new Web(() => web()))));
            var view = new MainView(ghost, options, updates, () => saved++);
            using var source = Show(view, 860, 570);
            T Find<T>(string name) where T : class => (T)view.FindName(name);
            Button Named(string name) => All<Button>(view).Single(b => AutomationProperties.GetName(b) == name);
            Button Labelled(string text) => All<Button>(view).Single(b => b.Content as string == text && AutomationProperties.GetName(b) == "");
            void Go(string name) { Click(Find<RadioButton>(name), reader); view.UpdateLayout(); }
            string[] pages = ["Home", "Blocked", "Sites", "OptionsPage", "Guide"];
            Check($"{how}: opening the window changes nothing", saved == 0);

            foreach (var (button, page) in new[] { ("GoBlocked", "Blocked"), ("GoSites", "Sites"), ("GoOptions", "OptionsPage"), ("GoGuide", "Guide"), ("GoHome", "Home") })
            {
                Go(button);
                Check($"{how}: {button} shows only its page", pages.All(p => Find<UIElement>(p).Visibility == (p == page ? Visibility.Visible : Visibility.Collapsed)));
            }

            var power = Find<CheckBox>("Power");
            Click(power, reader);
            Check($"{how}: large switch off", !blocker.On && !options.Blocking && Find<TextBlock>("Says").Text == "Sleeping" && !blocker.IsBlocked("doubleclick.net"));
            Click(power, reader);
            Check($"{how}: large switch on", blocker.On && options.Blocking && blocker.IsBlocked("doubleclick.net"));

            Go("GoBlocked");
            Find<TextBox>("Search").Text = "tracker"; Pump(); view.UpdateLayout();
            Check($"{how}: search", Find<ListBox>("BlockedRows").Items.Count == 1);
            Find<TextBox>("Search").Text = "nothing-like-this"; Pump();
            Check($"{how}: search without a hit says so", Find<TextBlock>("BlockedEmpty").Text.Contains("nothing-like-this"));
            Find<TextBox>("Search").Text = ""; Pump(); view.UpdateLayout();
            Click(Named("Allow doubleclick.net"), reader);
            Check($"{how}: Allow", !blocker.IsBlocked("doubleclick.net") && blocker.Choices.Contains(new("doubleclick.net", true)));

            Go("GoSites");
            Click(Named("Undo doubleclick.net"), reader);
            Check($"{how}: Undo of Allow", blocker.IsBlocked("doubleclick.net") && blocker.Choices.Count == 0);
            Find<TextBox>("BlockName").Text = "https://www.Bad.Example.org/page?x=1"; Click(Labelled("Block"), reader); view.UpdateLayout();
            Check($"{how}: Block takes a whole address", blocker.IsBlocked("bad.example.org") && Find<TextBox>("BlockName").Text == "");
            Click(Named("Undo bad.example.org"), reader);
            Check($"{how}: Undo of Block", !blocker.IsBlocked("bad.example.org"));
            Find<TextBox>("BlockName").Text = "not a site"; Click(Labelled("Block"), reader);
            Check($"{how}: Block refuses nonsense and says why", blocker.Choices.Count == 0 && Find<TextBlock>("BlockSays").Text.Length > 0);
            Find<TextBox>("BlockName").Text = "enter.example.org";
            Find<TextBox>("BlockName").RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent }); Pump();
            Check($"{how}: Enter blocks too", blocker.IsBlocked("enter.example.org")); blocker.Undo("enter.example.org");
            Find<TextBox>("LeaveName").Text = "my-shop.example"; Click(Labelled("Leave alone"), reader); view.UpdateLayout();
            Check($"{how}: Leave alone", options.LeaveAlone.SequenceEqual(["my-shop.example"]));
            Click(Named("Undo my-shop.example"), reader);
            Check($"{how}: Undo of Leave alone", options.LeaveAlone.Count == 0);

            Go("GoOptions");
            foreach (var (name, get) in new (string, Func<Options, object>)[] { ("LookDark", o => o.Theme == Theme.Dark), ("LookLight", o => o.Theme == Theme.Light), ("LookWindows", o => o.Theme == Theme.Windows) })
            {
                var before = saved; Click(Find<RadioButton>(name), reader);
                Check($"{how}: {name}", get(options) is true && saved == before + 1);
            }
            foreach (var (name, get) in new (string, Func<Options, bool>)[] { ("YouTube", o => o.YouTube), ("Popups", o => o.StopPopups), ("LookForUpdates", o => o.LookForUpdates), ("CleanPages", o => o.CleanPages) })
            {
                var before = saved; Click(Find<CheckBox>(name), reader); var off = !get(options);
                if (name == "CleanPages") Check($"{how}: what needs CleanPages is switched off with it", !Find<CheckBox>("YouTube").IsEnabled && !Find<CheckBox>("Popups").IsEnabled);
                Click(Find<CheckBox>(name), reader);
                Check($"{how}: {name} off and on", off && get(options) && saved == before + 2);
            }
            Click(Find<CheckBox>("Adult"), reader);
            Check($"{how}: Adult on", blocker.AdultBlocked && options.AdultBlocked && blocker.IsBlocked("pornhub.com"));
            Click(Find<CheckBox>("Adult"), reader);
            Check($"{how}: Adult off", !blocker.AdultBlocked && !options.AdultBlocked && !blocker.IsBlocked("pornhub.com"));
            Click(Find<Button>("CheckNow"), reader); Pump(150);
            Check($"{how}: Check now, nothing newer", Find<TextBlock>("CheckSays").Text == "No newer version found.");
            web = () => throw new HttpRequestException("no internet"); Click(Find<Button>("CheckNow"), reader); Pump(150);
            Check($"{how}: Check now, no internet", Find<TextBlock>("CheckSays").Text.StartsWith("Could not check"));
            const string at = "https://github.com/Husnexa/Ad-Blocker-Porn-Blocker/releases/download/v9.0.0/";
            web = () => new(HttpStatusCode.OK) { Content = new StringContent($$"""{"tag_name":"v9.0.0","assets":[{"name":"X-Setup.exe","browser_download_url":"{{at}}X-Setup.exe"},{"name":"SHA256SUMS.txt","browser_download_url":"{{at}}SHA256SUMS.txt"}]}""") };
            Click(Find<Button>("CheckNow"), reader); Pump(150);
            Check($"{how}: Check now, newer version shown", Find<UIElement>("UpdateBar").Visibility == Visibility.Visible && Find<Button>("CheckNow").Content as string == "Update");
            foreach (var name in new[] { "GoHome", "GoBlocked", "GoSites", "GoGuide", "GoOptions" })
            {
                Go(name);
                var bar = Find<FrameworkElement>("UpdateBar"); var update = All<Button>(bar).Single();
                Check($"{how}: the newer version is on top at {name}", bar.ActualHeight > 40 && update.Content as string == "Update" && bar.TransformToAncestor(view).Transform(new Point()).Y < 40);
            }
            var fresh = new UpdateWatch(new Updates(new HttpClient(new Web(() => web()))));
            Finish(fresh.LookNow());
            Check($"{how}: opening the window looks for a newer version", fresh.Found is not null);
            var asked = 0;
            var calm = new UpdateWatch(new Updates(new HttpClient(new Web(() => { asked++; return new(HttpStatusCode.NotFound); }))));
            Finish(calm.LookNow()); Finish(calm.LookNow());
            Check($"{how}: opening it again right away does not ask again", asked == 1);
            var told = new Options();
            Check($"{how}: Windows tells about a newer version once", updates.IsNews(told) && !updates.IsNews(told) && !new UpdateWatch().IsNews(new Options()));
            web = () => throw new HttpRequestException("no internet"); Click(Find<Button>("CheckNow"), reader); Pump(150);
            Check($"{how}: Update without internet says so and starts nothing", Find<TextBlock>("CheckSays").Text.StartsWith("The download did not work"));

            foreach (var name in new[] { "GoHome", "GoBlocked", "GoSites", "GoOptions", "GoGuide" })
            {
                Go(name);
                var controls = All<Control>(view).Where(c => c.IsVisible | c.Visibility == Visibility.Visible).Where(c => c is ButtonBase or TextBox or ComboBox && c is not RepeatButton && c.TemplatedParent is not ComboBox).ToArray();
                Check($"{how}: {name}: {controls.Length} controls have a name and take the Tab key", controls.All(c => c.Focusable && c.IsTabStop && UIElementAutomationPeer.CreatePeerForElement(c).GetName().Length > 0));
                foreach (var c in controls.Where(c => !c.Focusable || !c.IsTabStop || UIElementAutomationPeer.CreatePeerForElement(c).GetName().Length == 0)) Console.WriteLine($"     {c.GetType().Name} {c.Name} focus={c.Focusable} tab={c.IsTabStop}");
            }
            view.Leave();

            Eat("card.example.com");
            Wait(ghost.Look());
            var opened = 0;
            var card = new Card(ghost, options, updates, () => saved++, () => opened++);
            using var small = Show(card, 340, 800);
            Click(All<Button>(card).Single(b => b.Content as string == "Open app"), reader);
            Check($"{how}: card: Open app", opened == 1);
            Click((CheckBox)card.FindName("Power"), reader); var slept = !blocker.On; Click((CheckBox)card.FindName("Power"), reader);
            Check($"{how}: card: switch off and on", slept && blocker.On); card.UpdateLayout();
            Click(All<Button>(card).Single(b => AutomationProperties.GetName(b) == "Allow card.example.com"), reader); card.UpdateLayout();
            Check($"{how}: card: Allow", blocker.Choices.Contains(new("card.example.com", true)));
            Click(All<Button>(card).Single(b => AutomationProperties.GetName(b) == "Undo card.example.com"), reader);
            Check($"{how}: card: Undo", blocker.Choices.Count == 0);
            Eat("doubleclick.net");
        }

        if (args.Length > 2)
            foreach (var dot in new[] { false, true })
                using (var icon = Tray.DrawIcon(dot)) using (var picture = icon.ToBitmap()) picture.Save(Path.Combine(args[2], dot ? "tray-update.png" : "tray.png"));

        foreach (var (windows, wanted) in new[] { ("en-US", "en"), ("ur-PK", "ur"), ("de-AT", "de"), ("zh-CN", "zh"), ("zh-TW", "zh-TW"), ("zh-Hant-HK", "zh-TW"), ("pt-BR", "pt"), ("pt-PT", "pt-PT"), ("nn-NO", "nb"), ("sr-Cyrl-RS", "sr"), ("pa-IN", "pa"), ("pa-Arab-PK", "ur"), ("fil-PH", "fil"), ("xx-XX", "en"), ("", "en") })
            Check($"Windows in {windows} gives {wanted}", Words.Match(windows) == wanted);

        // Every language: nothing missing, nothing cut off at the smallest window, and the right direction.
        string[] Marks(string text) => [.. System.Text.RegularExpressions.Regex.Matches(text, @"\{[^}]*\}").Select(m => m.Value).Order()];
        var english = Words.Texts;
        string[] same = ["version"]; // the same in some languages
        blocker.Allow("shop.example.com"); blocker.Block("annoying.example.net");
        foreach (var (code, own) in Words.All)
        {
            Words.Use(code);
            Check($"{code}: every text is there, with the same places to fill", Words.Texts.Keys.Order().SequenceEqual(english.Keys.Order()) && Words.Texts.All(t => t.Value.Trim().Length > 0 && Marks(t.Value).SequenceEqual(Marks(english[t.Key]))));
            if (code != "en") Check($"{code}: nothing left in English", !Words.Texts.Any(t => t.Value == english[t.Key] && t.Value.Contains(' ') && !same.Contains(t.Key)));
            var ghost = new PipeGhost(pipe) { WantsAll = true };
            Wait(ghost.Look());
            var options = new Options { Language = code, LeaveAlone = ["my-shop.example"] };
            var watch = new UpdateWatch(new Updates(new HttpClient(new Web(() => new(HttpStatusCode.NotFound)))));
            var view = new MainView(ghost, options, watch, () => { });
            using var source = Show(view, 640, 460);
            var cut = new List<string>();
            void Look(FrameworkElement of, string where)
            {
                Pump(20); of.UpdateLayout();
                foreach (var text in All<TextBlock>(of).Where(b => b.IsVisible || VisibleIn(b, of)).Where(b => b.Text.Length > 0 && b.TextTrimming == TextTrimming.None))
                {
                    var at = text.TransformToAncestor(of).TransformBounds(new Rect(text.RenderSize));
                    if (at.Left < -1 || at.Right > of.ActualWidth + 1 || LayoutInformation.GetLayoutClip(text) is { } clip && (clip.Bounds.Width < text.ActualWidth - 1 || clip.Bounds.Height < text.ActualHeight - 1)) cut.Add($"{where}: {text.Text}");
                    if (text.Text.Contains('{')) cut.Add($"{where}: {text.Text}");
                }
            }
            foreach (var page in new[] { "home", "blocked", "sites", "options", "guide" }) { view.Go(page); Look(view, page); }
            var newer = new MainView(ghost, options, UpdateWatch.Example(), () => { }); // the same with the bar of a newer version
            using (var third = Show(newer, 640, 460)) foreach (var page in new[] { "home", "blocked", "sites" }) { newer.Go(page); Look(newer, "newer version, " + page); }
            newer.Leave();
            var card = new Card(ghost, options, UpdateWatch.Example(), () => { }, () => { });
            using var small = Show(card, 340, 900);
            Look(card, "card");
            Check($"{code}: nothing cut off", cut.Count == 0);
            foreach (var c in cut) Console.WriteLine("     " + c);
            Check($"{code}: direction and chosen name", (view.FlowDirection == FlowDirection.RightToLeft) == (code is "ar" or "fa" or "he" or "ps" or "sd" or "ur") && ((ComboBox)view.FindName("Tongue")).SelectedItem as string == own);
            view.Leave();
        }
        blocker.Undo("shop.example.com"); blocker.Undo("annoying.example.net");
        Words.Use("en");
        foreach (var reader in new[] { false, true })
        {
            var options = new Options(); var saved = 0;
            var view = new MainView(new PipeGhost(pipe), options, new UpdateWatch(), () => saved++);
            using var source = Show(view, 860, 570);
            view.Go("options"); Pump(); view.UpdateLayout();
            var box = (ComboBox)view.FindName("Tongue");
            void Pick(int which)
            {
                _pressed++;
                var peer = UIElementAutomationPeer.CreatePeerForElement(box);
                if (!reader) { box.SelectedIndex = which; Pump(); return; }
                ((IExpandCollapseProvider)peer).Expand(); Pump();
                var item = peer.GetChildren().Where(c => c.GetPattern(PatternInterface.SelectionItem) is not null).ElementAt(which);
                ((ISelectionItemProvider)item.GetPattern(PatternInterface.SelectionItem)).Select(); Pump();
                ((IExpandCollapseProvider)peer).Collapse(); Pump();
            }
            Pick(1 + Array.FindIndex(Words.All.ToArray(), l => l.Code == "ur"));
            var urdu = options.Language == "ur" && saved == 1;
            Pick(0);
            Check($"{(reader ? "screen reader" : "keyboard")}: language chosen, and back to Windows", urdu && options.Language == "" && saved == 2 && box.Items.Count == Words.All.Count() + 1);
            view.Leave();
        }

        // The large window goes on in the other language, on the same page.
        {
            var ghost = new PipeGhost(pipe);
            MainView New() => new(ghost, new Options { Language = Words.Code }, new UpdateWatch(), () => { });
            var window = new MainWindow(ghost, New());
            Words.Use("ar"); window.Change(New()); Pump();
            Check("window changes its language", window.Content is MainView { FlowDirection: FlowDirection.RightToLeft } now && ((UIElement)now.FindName("OptionsPage")).Visibility == Visibility.Visible
                && ((RadioButton)now.FindName("GoHome")).Content as string == Words.Of("home") && Words.Of("home") != "Home");
            using (var menu = Tray.Menu(() => { }, () => { })) Check("icon menu in that language", menu.Items[0].Text == Words.Of("menu_open") && menu.RightToLeft == System.Windows.Forms.RightToLeft.Yes);
            window.Close();
            Words.Use("en");
        }

        int menuOpened = 0, menuClosed = 0;
        using (var menu = Tray.Menu(() => menuOpened++, () => menuClosed++))
        {
            menu.Items[0].PerformClick(); menu.Items[1].PerformClick(); _pressed += 2;
            Check("icon menu: Open and Close this icon", menu.Items.Count == 2 && menuOpened == 1 && menuClosed == 1);
        }

        // The largest text of Windows and its high contrast colours.
        foreach (var file in new[] { "Colors.Light.xaml", "Colors.Contrast.xaml" })
        {
            app.Resources.MergedDictionaries[0] = new() { Source = new($"/AdBlocker;component/{file}", UriKind.Relative) };
            var big = new MainView(new PipeGhost(pipe), new Options(), new UpdateWatch(), () => { });
            var size = TextSize.Use(big, 2.25, new(640, 460), new(1920, 1040));
            using (Show(big, (int)(860 * size), (int)(570 * size)))
            {
                big.Go("options"); Pump(); big.UpdateLayout();
                var last = (Button)big.FindName("CheckNow");
                last.BringIntoView(); Pump(); big.UpdateLayout();
                var at = last.TransformToAncestor(big).TransformBounds(new Rect(last.RenderSize));
                Check($"{file}: text at 225 percent, the last button can be reached", size == 2.25 && at.Right <= big.ActualWidth && at.Bottom <= big.ActualHeight && at.Top >= 0);
            }
            big.Leave();
        }

        // The background part is gone.
        stop.Cancel(); Pump(300);
        var alone = new PipeGhost(pipe + ".none");
        Wait(alone.Look());
        var kept = new Options();
        var lost = new MainView(alone, kept, new UpdateWatch(), () => { });
        using (Show(lost, 640, 460))
            Check("not running: said plainly, switches locked, no false zero", ((TextBlock)lost.FindName("Says")).Text == "Not running" && !((CheckBox)lost.FindName("Power")).IsEnabled
                && !((CheckBox)lost.FindName("Adult")).IsEnabled && ((UIElement)lost.FindName("Bars")).Visibility == Visibility.Hidden && ((TextBlock)lost.FindName("BlockedEmpty")).Text.Contains("not running") && kept.Blocking);
        Console.WriteLine($"{_pressed} presses. " + (_bad == 0 ? "ALL OK" : $"{_bad} FAILED"));
        Directory.Delete(folder, true);
        return _bad;
    }
}
