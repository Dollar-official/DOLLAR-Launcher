// BIG DOLLAR - the launcher window.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class Do : ICommand
{
    readonly Action f; public Do(Action f) { this.f = f; }
    public bool CanExecute(object p) { return true; }
    public void Execute(object p) { f(); }
    public event EventHandler CanExecuteChanged { add { } remove { } }
}

/// A line in a settings list.
class Row : INotifyPropertyChanged
{
    string Unset { get { return s.A.d == null ? "Game default" : "Game default (" + Nice(s.A.d) + ")"; } }
    readonly Setting s; readonly Launcher ui; readonly Dictionary<string, string> shown = new Dictionary<string, string>();
    public List<string> Choices { get; private set; }
    public Row(Setting s, Launcher ui)
    {
        this.s = s; this.ui = ui; Choices = new List<string> { Unset }; shown[Unset] = null;
        // The value this mode has for this card carries its name, so it is found again after trying others.
        foreach (var c in s.Choices) Add(c, string.Equals(c, Def, StringComparison.OrdinalIgnoreCase) ? Nice(c) + " (default)" : Nice(c));
        if (Maker && (Launcher.AnrFits || Parts.AnrOn)) Add("anr", "ANR");
        string now = GameSettings.Get(s); if (now != null && !shown.Values.Contains(now, StringComparer.OrdinalIgnoreCase)) Add(now, Nice(now));
    }
    static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "dlss", "DLSS" }, { "fsr", "FSR" }, { "xess", "XeSS" }, { "mvfg", "MVFG" }, { "dittosr", "DittoSR" }, { "ditto", "DittoSR" }, { "taa", "TAA" } };
    string Nice(string v)
    {
        string t; if (s.Texts != null && s.Texts.TryGetValue(v, out t) || names.TryGetValue(v, out t)) return t;
        if (s.Store == "env" && (v == "1" || v == "0")) return v == "1" ? "On" : "Off";
        return v.Length > 1 && v[0] >= 'a' && v[0] <= 'z' ? char.ToUpperInvariant(v[0]) + v.Substring(1) : v;
    }
    void Add(string value, string text) { if (!shown.ContainsKey(text)) { shown[text] = value; Choices.Add(text); } }
    string Text(string value) { return value == null ? Unset : shown.First(x => string.Equals(x.Value, value, StringComparison.OrdinalIgnoreCase)).Key; }
    /// The frame generator: ANR stands in its list too, though it is a start option of its own.
    bool Maker { get { return s.Id == "frame_generator"; } }
    string Now { get { return Maker && Parts.AnrOn ? "anr" : GameSettings.Get(s); } }
    public string Label { get { return s.Label; } }
    /// The name of its section, on the first setting of each.
    public string Head { get; set; } public Visibility HeadShown { get { return Head == null ? Visibility.Collapsed : Visibility.Visible; } }
    public string Help { get { return s.Help + (s.A.w == 1 ? " In the F10 menu a change counts at once." : s.A.w == 2 || s.Store == "env" || s.Store == "game" ? " A change counts after a restart." : ""); } }
    public string Value
    {
        get { return Text(Now); }
        set
        {
            if (value == null || !shown.ContainsKey(value) || value == Value) return;
            if (s.Id == "upscaler" && Parts.AnrOn && shown[value] != "dlss") { ui.Toast("ANR works only with DLSS. Pick another frame generator first."); ui.Win.Dispatcher.BeginInvoke(new Action(Again)); return; }
            if (Maker) ui.Maker(s, shown[value]); else GameSettings.Set(s, shown[value], ui.Running);
            ui.RowsAgain(); ui.SettingChanged();
        }
    }
    public string Tags { get { return GameSettings.Overruled(s) ? "Set in Advanced, so this choice is not used." : ""; } }
    public Visibility TagsShown { get { return Tags == "" ? Visibility.Collapsed : Visibility.Visible; } }
    string Def { get { return GameSettings.Default(s); } }
    public string ResetText { get { return Def == null ? "Use the game default" : "Use the setting for your card: " + Nice(Def); } }
    public Visibility ResetShown { get { return string.Equals(Def, Now, StringComparison.OrdinalIgnoreCase) ? Visibility.Collapsed : Visibility.Visible; } }
    public ICommand ResetCommand { get { return new Do(() => { if (Def != null && !shown.Values.Contains(Def, StringComparer.OrdinalIgnoreCase)) Add(Def, Nice(Def)); Value = Text(Def); }); } }
    public event PropertyChangedEventHandler PropertyChanged;
    internal void Again() { foreach (var p in new[] { "Value", "ResetText", "ResetShown", "Tags", "TagsShown" }) Tell(p); }
    void Tell(string n) { var h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(n)); }
}

/// A name and a free text value, for keys and start options.
class Pair { public string Label { get; set; } string v; public Action<string> Changed; public string Value { get { return v; } set { if (v == value) return; bool first = v == null; v = value; if (!first && Changed != null) Changed(value.Trim()); } } public ICommand ResetCommand { get; set; } }

/// Frame rate over a session, with the 15 fps line.
class Chart : FrameworkElement
{
    public List<double> Fps = new List<double>(); public Brush Ink, Line, Muted;
    protected override void OnRender(DrawingContext d)
    {
        if (Fps.Count < 2 || ActualWidth < 60) return;
        double w = ActualWidth - 34, h = ActualHeight - 6, top = Math.Max(30, Math.Min(60, Math.Ceiling(Fps.Max() / 10) * 10));
        Func<double, double> y = f => 3 + h * (1 - Math.Min(f, top) / top);
        foreach (double f in new[] { 15.0, 30, 60 }.Where(f => f <= top))
        {
            var pen = new Pen(f == 15 ? Muted : Line, 1); if (f == 15) pen.DashStyle = new DashStyle(new double[] { 4, 4 }, 0);
            d.DrawLine(pen, new Point(34, y(f)), new Point(34 + w, y(f)));
            var t = new FormattedText(f.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Muted, 1.0); d.DrawText(t, new Point(0, y(f) - t.Height / 2));
        }
        int n = Math.Min(Fps.Count, (int)(w / 2)); var g = new StreamGeometry();
        using (var c = g.Open()) for (int i = 0; i < n; i++)
            {
                int a = i * Fps.Count / n, b = Math.Max(a + 1, (i + 1) * Fps.Count / n); var p = new Point(34 + w * i / (n - 1), y(Fps.Skip(a).Take(b - a).Average()));
                if (i == 0) c.BeginFigure(p, false, false); else c.LineTo(p, true, true);
            }
        d.DrawGeometry(null, new Pen(Ink, 2) { LineJoin = PenLineJoin.Round }, g);
    }
}

class Launcher
{
    public readonly Window Win; public Runner Game; readonly Chart chart; readonly string[] pages = { "Play", "Settings", "Keys", "Mods", "Saves", "Shaders", "System", "Logs", "Setup", "Advanced" };
    readonly bool direct; bool again, ready; string group = Catalog.Often; Shaders prepare; Parts parts; bool playAfter; readonly DispatcherTimer toast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }, tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; int ticks;
    public bool Running { get { return Game != null; } }
    T F<T>(string n) where T : class { return Win.FindName(n) as T; }
    Brush B(string k) { return (Brush)Application.Current.Resources[k]; }
    /// The luxury black & gold hero art, drawn for BIG DOLLAR. The start screen in the game shows the same one.
    public static ImageBrush Art() { return new ImageBrush(Image("dusk.jpg")) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Center }; }
    public static ImageSource Image(string res) { var b = new BitmapImage(); b.BeginInit(); b.StreamSource = App.Resource(res); b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze(); return b; }

    public Launcher(bool direct)
    {
        this.direct = direct; Win = (Window)XamlReader.Load(App.Resource("main.xaml")); Win.Icon = Image("bigdollar.png"); F<Image>("Logo").Source = Image("bigdollar.png"); F<Image>("OptLogo").Source = Image("bigdollar.png"); F<Image>("UniLogo").Source = Image("bigdollar.png"); F<TextBlock>("RailVersion").Text = App.VersionLabel; F<Border>("Hero").Background = Art();
        chart = new Chart { Ink = B("Skin"), Line = B("Line"), Muted = B("Muted") }; F<Border>("ChartHost").Child = chart;
        F<Button>("Min").Click += delegate { Win.WindowState = WindowState.Minimized; };
        F<Button>("Max").Click += delegate { Win.WindowState = Win.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
        F<Button>("Close").Click += delegate { Win.Close(); };
        Win.SourceInitialized += delegate { System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(Win).Handle).AddHook(Native.KeepOffTaskbar); };
        Win.Closing += (o, e) =>
        {
            if (Running) { e.Cancel = true; Win.WindowState = WindowState.Minimized; Toast("BIG DOLLAR stays open while the game runs."); return; }
            if (parts != null) parts.Stop(); if (prepare != null) { if (!Ask("Shaders are still being prepared. Stop and close BIG DOLLAR?")) { e.Cancel = true; return; } prepare.Stop(); }
        };
        foreach (var n in pages) { string p = n; F<RadioButton>("Nav" + n).Checked += delegate { Show(p); }; }
        toast.Tick += delegate { toast.Stop(); F<Border>("Toast").Visibility = Visibility.Collapsed; }; tick.Tick += delegate { ++ticks; if (ticks % 2 == 0 && !Running && Win.WindowState != WindowState.Minimized) UpdateTelemetry(); if (ticks % 5 == 0 || Running && !Game.Live.Loaded) Status(); if (ticks > 0 && ticks % 21600 == 0 && !updating && Release.Wanted) LookForUpdate(false); }; tick.Start();
        Wire(); ready = true; Cards(); LoadProfiles(); UpdateOptBadge(); UpdateTelemetry(); F<ComboBox>("CardPick").SelectionChanged += delegate { Try(PickCard); }; Status(); Refresh(); Release.Tidy(); if (App.AutoCheckUpdatesOnStart && (Release.From != null || !App.Quiet && Release.Wanted)) Win.Loaded += delegate { LookForUpdate(false); ModsAtStart(); };
        if (!App.Quiet && !direct && !Environment.GetCommandLineArgs().Any(a => a.StartsWith("--shots=") || a == "--opt-popup" || a == "--latency-popup" || a == "--perf-popup" || a == "--universal-popup"))
            Win.ContentRendered += delegate
            {
                if (optStartChecked) return;
                optStartChecked = true;
                Try(() =>
                {
                    var pcNow = Optimizer.Detect(true);
                    string reason = Optimizer.PopupReason(pcNow);
                    App.Log("smart opt startup: reason=" + (reason ?? "none") + " tier=" + pcNow.Tier + " form=" + pcNow.FormFactor + " sig=" + pcNow.Signature);
                    if (reason != null)
                    {
                        OpenOptimizer(true, reason);
                        Win.Activate();
                    }
                    else
                    {
                        if (Hardware.Moved()) { FitCard(Hardware.Best(), App.Get("potato", "fitted_card", "") == ""); App.Put("potato", "fitted_card", Hardware.Best().Id); }
                        if (Parts.Missing() != null) GetParts(false);
                    }
                });
            };
    }
    public void Toast(string t) { F<TextBlock>("ToastText").Text = t; F<Border>("Toast").Visibility = Visibility.Visible; toast.Stop(); toast.Start(); }
    public void Warn(string t) { F<TextBlock>("WarnText").Text = t; F<Border>("Warn").Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; if (t != null) { App.Log("notice: " + t); F<RadioButton>("NavPlay").IsChecked = true; } }
    public static Func<string, bool> Answer; // tests answer the questions themselves
    bool Ask(string t) { if (Answer != null) return Answer(t); return MessageBox.Show(Win, t, "BIG DOLLAR", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes; }
    void Try(Action f) { try { f(); } catch (Exception e) { App.Log("ERROR " + e); Toast(e.Message); } }
    static void Open(string p) { Directory.CreateDirectory(p); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + p + "\"") { UseShellExecute = false }); }
    static void OpenUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;
        url = url.Trim();
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only http:// and https:// links can be opened.");
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); return; }
        catch (Win32Exception) { }
        try { Process.Start(new ProcessStartInfo("explorer.exe", url) { UseShellExecute = false }); return; }
        catch (Win32Exception) { }
        Process.Start(new ProcessStartInfo("cmd.exe", "/c start \"\" \"" + url.Replace("\"", "") + "\"") { UseShellExecute = false, CreateNoWindow = true });
    }

    public void Show(string page)
    {
        foreach (var n in pages) ((FrameworkElement)Win.FindName("Page" + n)).Visibility = n == page ? Visibility.Visible : Visibility.Collapsed;
        if (page == "Play") Refresh(); if (page == "Settings") Settings(); if (page == "Keys") Keys(); if (page == "Mods") Mods(); if (page == "Saves") SavesPage(); if (page == "Shaders") ShadersPage(); if (page == "System") SystemPage(); if (page == "Logs") Logs(); if (page == "Setup") Setup(); if (page == "Advanced") Advanced();
    }

    // ---- GitHub Releases automatic updater & Discord community
    Release update, latestSeen; bool updating, installing, completed, later, list, upToDateShown, notesShown; double dlPart; string dlStatus = "", updateStatus = "Not checked";
    void Banner()
    {
        bool offer = update != null && !later && !updating && !installing && !completed && !list;
        list = list && !updating && !installing && !completed;
        bool showUpToDate = upToDateShown && !offer && !updating && !installing && !completed && !list;
        F<Border>("Update").Visibility = updating || installing || completed || offer || list || showUpToDate ? Visibility.Visible : Visibility.Collapsed;
        F<Border>("Update").Background = B(list ? "Panel" : "Tint");

        if (completed)
        {
            F<TextBlock>("UpdateText").Text = "UPDATE COMPLETED";
            F<TextBlock>("UpdateNote").Text = "Updated to BIG DOLLAR " + (update != null ? update.Version : latestSeen != null ? latestSeen.Version : App.Version) + ". Restarting launcher...";
        }
        else if (installing)
        {
            F<TextBlock>("UpdateText").Text = "INSTALLING UPDATE";
            F<TextBlock>("UpdateNote").Text = "Preserving your settings, saves, caches and mods. BIG DOLLAR will restart automatically.";
        }
        else if (updating)
        {
            F<TextBlock>("UpdateText").Text = "DOWNLOADING UPDATE";
            F<TextBlock>("UpdateNote").Text = dlStatus;
        }
        else if (list)
        {
            F<TextBlock>("UpdateText").Text = "ROLLBACK TO AN EARLIER VERSION";
            F<TextBlock>("UpdateNote").Text = "Your saves and configs are backed up before switching versions.";
        }
        else if (offer)
        {
            F<TextBlock>("UpdateText").Text = "NEW UPDATE AVAILABLE";
            F<TextBlock>("UpdateNote").Text = "Installed Version: " + App.Version + "   ·   Latest Version: " + update.Version + "   ·   Channel: " + update.Channel;
        }
        else if (showUpToDate)
        {
            F<TextBlock>("UpdateText").Text = "YOU ARE UP TO DATE";
            F<TextBlock>("UpdateNote").Text = "Version " + App.Version + "   ·   Status: " + updateStatus;
        }

        F<Grid>("UpdateBar").Visibility = updating || installing ? Visibility.Visible : Visibility.Collapsed;
        Part("UpdateDone", "UpdateLeft", installing ? 1.0 : dlPart);
        F<Button>("UpdateNews").Visibility = offer && !string.IsNullOrWhiteSpace(update.Notes) ? Visibility.Visible : Visibility.Collapsed;
        F<Button>("UpdateNews").Content = notesShown ? "HIDE CHANGELOG" : "VIEW CHANGELOG";
        F<Border>("UpdateNotesBox").Visibility = offer && notesShown && !string.IsNullOrWhiteSpace(update.Notes) ? Visibility.Visible : Visibility.Collapsed;
        if (offer && notesShown) F<TextBlock>("UpdateNotesText").Text = update.Notes.Trim();
        F<Button>("UpdateNow").Visibility = offer || showUpToDate ? Visibility.Visible : Visibility.Collapsed;
        F<Button>("UpdateNow").Content = offer ? "UPDATE NOW" : "CHECK AGAIN";
        F<Button>("UpdateLater").Visibility = offer ? Visibility.Visible : Visibility.Collapsed;
        F<Button>("ListClose").Visibility = list || showUpToDate ? Visibility.Visible : Visibility.Collapsed;
        F<StackPanel>("UpdateList").Visibility = list ? Visibility.Visible : Visibility.Collapsed;
        F<Button>("UpdateBack").Visibility = Release.HasServer ? Visibility.Visible : Visibility.Collapsed;
        F<Button>("GetUpdates").Content = "v" + App.Version;
        F<Button>("UpdateCheck").Content = update != null ? "Update " + update.Version : "Check for updates";
        F<DockPanel>("RailUpdate").IsEnabled = !updating && !installing;
        F<Button>("Play").IsEnabled = !updating && !installing;
    }
    void OpenDiscord(bool announce = false)
    {
        string url = App.DiscordUrl;
        App.Log("discord link click: " + url);
        Try(() =>
        {
            OpenUrl(url);
            if (announce) Toast("Opening BIG DOLLAR Discord: " + url);
        });
    }
    /// Checks GitHub Releases (or custom --updates / update_url endpoint) completely in-app.
    void LookForUpdate(bool asked)
    {
        if (updating || installing) return;
        updateStatus = "Checking...";
        if (asked) Toast("Checking for updates...");
        Task.Run(() => Release.FetchLatest()).ContinueWith(t =>
        {
            if (updating || installing) return;
            if (t.IsFaulted)
            {
                updateStatus = "Offline / unreachable";
                App.Log("updates: " + t.Exception.GetBaseException().Message);
                Banner();
                if (asked) Toast("Could not check for updates right now. Check your internet connection or try again later.");
                if (F<ScrollViewer>("PageSetup").IsVisible) Setup();
                return;
            }
            latestSeen = t.Result;
            if (latestSeen != null && latestSeen.IsNewer)
            {
                update = latestSeen; later = false; upToDateShown = false; notesShown = false; updateStatus = "Update available (" + update.Version + ")";
                if (asked) list = false;
                Banner();
                App.Log("updates: " + update.Version + " available (installed " + App.Version + ")");
                if (asked) F<RadioButton>("NavPlay").IsChecked = true;
                else Toast("NEW UPDATE AVAILABLE: BIG DOLLAR " + update.Version + " (installed " + App.Version + ").");
            }
            else
            {
                update = null; updateStatus = "Up to date";
                if (asked) { list = false; upToDateShown = true; F<RadioButton>("NavPlay").IsChecked = true; }
                Banner();
            }
            if (F<ScrollViewer>("PageSetup").IsVisible) Setup();
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
    void UpdateNow()
    {
        if (upToDateShown && update == null) { LookForUpdate(true); return; }
        var u = update; if (u == null || updating || installing || !Closed()) return;
        if (prepare != null || parts != null) { Toast("Wait until BIG DOLLAR is done preparing."); return; }
        if (string.IsNullOrEmpty(u.DownloadUrl)) { Toast("No update package was found on release " + u.Version + "."); return; }
        if (!App.Quiet && !Ask("Update BIG DOLLAR from " + App.Version + " to " + u.Version + " now?\n\nYour settings (potato.ini, controls.ini), saves, caches and mods will be preserved. A config restore point is created before applying the update.")) return;
        Fetch(u);
    }
    /// Downloads the update package with live progress, verifies SHA-256, runs the helper, and restarts automatically.
    void Fetch(Release u)
    {
        updating = true; installing = false; completed = false; dlPart = 0; dlStatus = "Connecting — 0%"; updateStatus = "Downloading " + u.Version; Banner();
        var told = DateTime.MinValue;
        Task.Run(() => u.Get((pct, done, total) =>
        {
            if ((DateTime.Now - told).TotalMilliseconds < 150 && pct < 1.0) return;
            told = DateTime.Now;
            string sz = total > 0 ? Files.Nice(done) + " / " + Files.Nice(total) : Files.Nice(done);
            Win.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!updating) return;
                dlPart = pct;
                dlStatus = "Downloading " + u.Version + " — " + (int)(pct * 100) + "% (" + sz + ")";
                Banner();
            }));
        })).ContinueWith(t =>
        {
            updating = false;
            if (t.IsFaulted)
            {
                updateStatus = "Download failed"; Banner();
                App.Log("ERROR update: " + t.Exception.GetBaseException());
                Warn("BIG DOLLAR " + u.Version + " could not be downloaded, and nothing was changed: " + t.Exception.GetBaseException().Message);
                return;
            }
            installing = true; updateStatus = "Installing " + u.Version; Banner();
            Win.Dispatcher.BeginInvoke(new Action(() =>
            {
                Try(() =>
                {
                    App.Log((u == update ? "updating to " : "rolling back to ") + u.Version);
                    Release.Install(t.Result);
                    installing = false; completed = true; updateStatus = "Completed"; Banner();
                    Win.Close();
                });
            }), DispatcherPriority.Background);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    /// Lists the versions that can be put back in the banner on the Play page.
    void Versions()
    {
        if (updating) return;
        if (!Release.HasServer) { OpenDiscord(true); return; }
        F<RadioButton>("NavPlay").IsChecked = true; F<ScrollViewer>("PagePlay").ScrollToTop(); list = true; Banner(); var to = F<StackPanel>("UpdateList");
        to.Children.Clear(); to.Children.Add(T("Looking for earlier versions.", "Note"));
        Task.Run(() => Release.Earlier()).ContinueWith(t =>
        {
            to.Children.Clear();
            if (t.IsFaulted) { App.Log("earlier versions: " + t.Exception.GetBaseException().Message); to.Children.Add(T("BIG DOLLAR could not reach its update server. Check the internet connection and try again.", "Note")); return; }
            if (t.Result.Count == 0) { to.Children.Add(T("There is no earlier version to roll back to.", "Note")); return; }
            foreach (var x in t.Result) { var r = x; var l = Line("BIG DOLLAR " + r.Version, (r.Day == null ? "" : "Published " + r.Day.Value.ToLocalTime().ToString("d MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + ". ") + (r.Size >> 20) + " MB.", null, "Use this version", () => GoBack(r)); l.Background = B("Soil"); to.Children.Add(l); }
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
    void GoBack(Release r)
    {
        if (updating || !Closed()) return; if (prepare != null || parts != null) { Toast("Wait until BIG DOLLAR is done preparing."); return; }
        if (!App.Quiet && !Ask("Roll back to BIG DOLLAR " + r.Version + "?\n\nYour saves are backed up first. Then BIG DOLLAR gets " + (r.Size >> 20) + " MB from your update server, checks the file, closes, and opens again as " + r.Version + ". Your saves, settings, keys and mods stay. Prepared shaders stay too, unless " + r.Version + " makes them in another way.\n\nBIG DOLLAR will offer the newer version again. Choose Later to stay on " + r.Version + ".")) return;
        if (Saves.Any(App.SavesDir)) Saves.Backup(Math.Max(1, Saves.Keep), null, true); F<RadioButton>("NavPlay").IsChecked = true; Fetch(r);
    }

    void Wire()
    {
        F<Button>("Discord").Click += delegate { OpenDiscord(); }; F<Button>("GetUpdates").Click += delegate { LookForUpdate(true); };
        F<Button>("UpdateNow").Click += delegate { UpdateNow(); }; F<Button>("UpdateNews").Click += delegate { notesShown = !notesShown; Banner(); }; F<Button>("UpdateLater").Click += delegate { later = true; notesShown = false; Banner(); }; F<Button>("UpdateCheck").Click += delegate { LookForUpdate(true); }; F<Button>("UpdateBack").Click += delegate { Versions(); }; F<Button>("ListClose").Click += delegate { list = false; upToDateShown = false; Banner(); }; Banner();
        F<Button>("WarnClose").Click += delegate { Warn(null); };
        F<RadioButton>("Use" + App.Mode).IsChecked = true; foreach (var x in App.Modes) { string m = x; F<RadioButton>("Use" + m).Checked += delegate { PickMode(m); }; }
        F<Button>("Play").Click += delegate { if (Running) BackToGame(); else Play(); };
        F<Button>("Restart").Click += delegate { if (Ask("Restart the game? " + LastSaveText())) End(true); };
        F<Button>("Quit").Click += delegate { if (Ask("Quit the game? " + LastSaveText())) End(false); };
        foreach (var box in new[] { "OptUltimate", "AddUltimate" }) Bind(box, () => App.Get("potato", "ultimate_edition", "1") == "1", on => App.Put("potato", "ultimate_edition", on ? "1" : "0"));
        foreach (var box in new[] { "OptVice", "AddVice" }) Bind(box, () => App.Get("potato", "vice_city_pack", "1") == "1", on => App.Put("potato", "vice_city_pack", on ? "1" : "0"));
        var rain = GameSettings.Find("rain_fix"); Bind("OptRain", () => GameSettings.Get(rain) != "off", on => { GameSettings.Set(rain, on ? "on" : "off", Running); if (Running) Toast("Used after a restart. In the game, F10 changes it at once."); });
        Bind("OptMods", () => App.Get("potato", "mods_folder", "") != "", on => ModsSwitch(on)); Bind("ModsOn", () => App.Get("potato", "mods_folder", "") != "", on => ModsSwitch(on));
        Bind("OptIntro", () => App.Get("game", "skip_intro", "1") == "1", on => App.Put("game", "skip_intro", on ? "1" : "0"));
        var hud = GameSettings.Find("perf_overlay"); Bind("OptHud", () => (GameSettings.Get(hud) ?? "0") != "0", on => GameSettings.Set(hud, on ? "mini" : "0", Running));
        Bind("OptBoost", () => SmartBoost.Mode != "off", on => { App.Put("game", "smart_boost", on ? "close" : "off"); if (!on) SmartBoost.End(); Toast(on ? "Smart boost is on. At the next start, open browsers are asked to close and other known apps rest until you stop playing." : "Smart boost is off."); });

        foreach (var g in Catalog.Groups) { var c = new RadioButton { Content = g, GroupName = "grp", Style = (Style)Application.Current.Resources["Side"], IsChecked = g == group }; string n = g; c.Click += delegate { group = n; F<TextBox>("Search").Text = ""; Settings(); }; F<StackPanel>("Chips").Children.Add(c); }
        F<TextBox>("Search").TextChanged += delegate { F<TextBlock>("SearchHint").Visibility = F<TextBox>("Search").Text == "" ? Visibility.Visible : Visibility.Collapsed; Settings(); };
        F<Button>("AutoSet").Click += delegate { Try(Automatic); }; F<Button>("AutoUndo").Click += delegate { Try(BackAgain); };
        F<Button>("BtnFixLatency").Click += delegate { OpenLatencyDoctor(); };
        F<Button>("BtnPerfMonitor").Click += delegate { OpenPerfMonitor(); };
        F<Button>("OptChangePlay").Click += delegate { OpenOptimizer(false); };
        F<Button>("OptBadge").Click += delegate { OpenOptimizer(false); };
        F<Button>("OptClose").Click += delegate { CloseOptimizer(optFirstRun); };
        F<Button>("OptSkip").Click += delegate { CloseOptimizer(optFirstRun); };
        F<Button>("OptAutoMode").Click += delegate { SelectAutoMode(); };
        F<Button>("OptOpenLatency").Click += delegate { F<Grid>("OptModal").Visibility = Visibility.Collapsed; OpenLatencyDoctor(); };
        F<Button>("OptApply").Click += delegate { ShowOptConfirm(); };
        F<Button>("OptConfirmNo").Click += delegate { SetOptConfirmVisible(false); };
        F<Button>("OptConfirmYes").Click += delegate { Try(ApplySelectedOptProfile); };
        F<Button>("OptRestorePrev").Click += delegate { Try(RestorePreviousOptConfig); };
        foreach (var pid in new[] { SmartProfileId.SuperSmooth, SmartProfileId.Balanced, SmartProfileId.HighQuality, SmartProfileId.LowEnd })
        {
            var captured = pid;
            F<Border>("OptCard_" + SmartProfiles.KeyOf(pid)).MouseLeftButtonUp += delegate { SelectOptProfile(captured, false); };
        }
        F<Button>("LatClose").Click += delegate { F<Grid>("LatencyModal").Visibility = Visibility.Collapsed; };
        F<Button>("LatCancel").Click += delegate { F<Grid>("LatencyModal").Visibility = Visibility.Collapsed; };
        F<Button>("LatRescan").Click += delegate { HideLatResult(); RefreshLatencyDoctor(); };
        F<Button>("LatOpenPerf").Click += delegate { F<Grid>("LatencyModal").Visibility = Visibility.Collapsed; OpenPerfMonitor(); };
        F<Button>("LatResultClose").Click += delegate { HideLatResult(); };
        F<Button>("LatApply").Click += delegate { ApplyLatencyFixes(); };
        F<Button>("LatRestore").Click += delegate { Try(RestorePreviousOptConfig); };
        F<Button>("BtnOptimizePc").Click += delegate { StartOptimizePcScan(); };
        F<Button>("PcOptApproveCancel").Click += delegate { F<Border>("PcOptApprovalBox").Visibility = Visibility.Collapsed; };
        F<Button>("PcOptApproveUserOnly").Click += delegate { ApplyOptimizePc(false); };
        F<Button>("PcOptApproveAll").Click += delegate { ApplyOptimizePc(true); };
        F<Button>("PcOptReportClose").Click += delegate { F<Border>("PcOptReportBox").Visibility = Visibility.Collapsed; };
        F<Button>("PcOptRestore").Click += delegate { Try(RestorePcOptSettings); };
        F<Button>("PerfClose").Click += delegate { ClosePerfMonitor(); };
        F<Button>("PerfCloseBtn").Click += delegate { ClosePerfMonitor(); };
        F<Button>("PerfRefresh").Click += delegate { RefreshPerfMonitor(); };
        F<Button>("PerfOpenLatency").Click += delegate { ClosePerfMonitor(); OpenLatencyDoctor(); };
        F<Button>("UniClose").Click += delegate { F<Grid>("UniversalModal").Visibility = Visibility.Collapsed; };
        F<Button>("UniScan").Click += delegate { RunUniversalScan(); };
        F<Button>("UniApply").Click += delegate { ApplyUniversalRecommended(); };
        F<Button>("UniAutoBoost").Click += delegate { ToggleUniversalBoost(); };
        F<Button>("UniBoostClose").Click += delegate { F<Border>("UniBoostBox").Visibility = Visibility.Collapsed; F<Border>("UniExtremeWarnBox").Visibility = Visibility.Collapsed; };
        F<Button>("UniRunSmart").Click += delegate { F<Border>("UniExtremeWarnBox").Visibility = Visibility.Collapsed; ApplyUniversalBoost(false); };
        F<Button>("UniRunExtreme").Click += delegate { ShowExtremeWarning(); };
        F<Button>("UniExtremeCancel").Click += delegate { F<Border>("UniExtremeWarnBox").Visibility = Visibility.Collapsed; };
        F<Button>("UniExtremeConfirm").Click += delegate { F<Border>("UniExtremeWarnBox").Visibility = Visibility.Collapsed; ApplyUniversalBoost(true); };
        F<Button>("UniReportClose").Click += delegate { F<Border>("UniReportBox").Visibility = Visibility.Collapsed; };
        F<Button>("UniRestore").Click += delegate { Try(RestoreUniversalOriginal); };
        F<Button>("Reset").Click += delegate { if (Closed() && Ask("Go back to the settings BIG DOLLAR has for your graphics card? Your current settings are kept in a backup file.")) Try(() => { GameSettings.Restore(); Settings(); Toast("The settings for your card are back."); }); };
        F<Button>("Import").Click += delegate { if (!Closed()) return; var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose a settings file", Filter = "Settings (*.ini)|*.ini", InitialDirectory = SetsFolder() }; if (d.ShowDialog(Win) == true) Try(() => Bring(d.FileName)); };
        F<Button>("Export").Click += delegate { var d = new Microsoft.Win32.SaveFileDialog { Title = "Save your settings as a file", Filter = "Settings (*.ini)|*.ini", FileName = "BIG DOLLAR settings " + App.Name(App.Mode) + ".ini", InitialDirectory = SetsFolder() }; if (d.ShowDialog(Win) == true) Try(() => { GameSettings.Export(d.FileName); Toast("Settings saved. You can share the file: it has no folders or names of this PC in it."); }); };

        F<Button>("KeysLayout").Click += delegate { string path = App.KeysFile(App.Mode); string now = File.Exists(path) ? KeyMap.Layout(IniFile.Load(path, false)) : "standard"; if (now != "own" || Ask("Use the second layout? The keys you changed are lost.")) Try(() => { KeyMap.Use(path, now != "second"); Keys(); Toast((now != "second" ? "The second layout is on" : "The standard layout is on") + (Running ? " after a restart." : ".")); }); };
        F<Button>("KeysReset").Click += delegate { if (Ask("Set all keys back to the standard ones? The keys you changed are lost.")) Try(() => { KeyMap.Reset(App.KeysFile(App.Mode)); Keys(); Toast(Running ? "The standard keys are back after a restart." : "The standard keys are back."); }); };
        Win.PreviewKeyDown += (o, e) => { var f = NextKey; if (f == null) return; e.Handled = true; f(KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key)); };
        Win.PreviewMouseDown += (o, e) => { var f = NextKey; if (f == null) return; e.Handled = true; f(e.ChangedButton == MouseButton.Left ? 1 : e.ChangedButton == MouseButton.Right ? 2 : e.ChangedButton == MouseButton.Middle ? 4 : e.ChangedButton == MouseButton.XButton1 ? 5 : 6); };
        F<Button>("ModsCheck").Click += delegate { var due = plugins == null ? new List<Plugin>() : plugins.Where(p => p.Newer && p.CanGet && p.Version != null).ToList(); if (due.Count > 1) GetMods(due); else LookForMods(true); };
        F<Button>("ModsPick").Click += delegate { var p = Folder("Choose the folder that holds your mods", ModsDir); if (p != null) { App.Config.Set("potato", "mods_last", p); App.Put("potato", "mods_folder", p); Mods(); } };
        F<Button>("ModsOpen").Click += delegate { Try(() => Open(ModsDir)); };
        F<Button>("SaveNow").Click += delegate { Try(() => { if (!Saves.Any(App.SavesDir)) { Toast("There are no saves yet."); return; } Saves.Backup(Math.Max(1, Saves.Keep), null, true); SavesPage(); Toast("Saves backed up."); }); };
        F<Button>("SaveOpen").Click += delegate { Try(() => Open(App.SavesDir)); };
        F<Button>("SaveImport").Click += delegate { var p = Folder("Choose a saves folder", App.Root); if (p != null) Try(() => BringSaves(Saves.Root(p), p)); };
        F<Button>("SaveExport").Click += delegate { if (!Saves.Any(App.SavesDir)) { Toast("There are no saves yet."); return; } var d = new Microsoft.Win32.SaveFileDialog { Title = "Save your progress as a file", Filter = "BIG DOLLAR save (*.zip)|*.zip", FileName = "BIG DOLLAR save " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".zip" }; if (d.ShowDialog(Win) == true) Try(() => { Saves.Export(d.FileName); Toast(Running ? "Save exported, as of the game's last autosave." : "Save exported. Keep the file safe, or bring it in on another PC."); }); };
        F<Button>("SaveFile").Click += delegate { if (!Closed()) return; var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose an exported save", Filter = "BIG DOLLAR save (*.zip)|*.zip" }; if (d.ShowDialog(Win) == true) Try(() => { try { BringSaves(Saves.Open(d.FileName), Path.GetFileName(d.FileName)); } finally { Saves.Tidy(); } }); };
        F<Button>("LogsOpen").Click += delegate { Try(() => Open(App.LogsDir)); };
        F<Button>("LogsZip").Click += delegate { var d = new Microsoft.Win32.SaveFileDialog { Filter = "Zip (*.zip)|*.zip", FileName = "BIG DOLLAR logs " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".zip" }; if (d.ShowDialog(Win) == true) Try(() => { Tools.Bundle(d.FileName); Toast("Logs saved. They contain folder names from this PC, so look before you share them."); }); };
        F<Button>("LogsReport").Click += delegate { Try(() => { string rp = Tools.DiagnosticReport(); Process.Start(new ProcessStartInfo("notepad.exe", "\"" + rp + "\"") { UseShellExecute = false }); Toast("Diagnostic report saved to logs\\diagnostic-report.txt."); }); };
        F<Button>("PresetFast").Click += delegate { ApplyPreset("faster", "Max FPS"); };
        F<Button>("PresetBalanced").Click += delegate { ApplyPreset(null, "Card Default"); };
        F<Button>("PresetSharp").Click += delegate { ApplyPreset("sharper", "Sharp Visuals"); };
        F<Button>("ProfileSave").Click += delegate { SaveProfilePrompt(); };
        F<Button>("ProfileLoad").Click += delegate { LoadSelectedProfile(); };
        F<Button>("ProfileDel").Click += delegate { DeleteSelectedProfile(); };
        F<TextBox>("KeySearch").TextChanged += delegate { F<TextBlock>("KeySearchHint").Visibility = F<TextBox>("KeySearch").Text == "" ? Visibility.Visible : Visibility.Collapsed; Keys(); };
        F<Button>("PadRefresh").Click += delegate { F<TextBlock>("PadState").Text = Native.PadSummary(); };
        F<Button>("PadSettings").Click += delegate { group = "Controller"; F<RadioButton>("NavSettings").IsChecked = true; };
        F<ComboBox>("CompareA").SelectionChanged += delegate { UpdateCompare(); };
        F<ComboBox>("CompareB").SelectionChanged += delegate { UpdateCompare(); };
        F<RadioButton>("AdvFast").IsChecked = true; foreach (var x in new[] { "AdvFast", "AdvMode" }) F<RadioButton>(x).Checked += delegate { Advanced(); };
        F<Button>("AdvAdd").Click += delegate
        {
            string k = (F<ComboBox>("AdvName").Text ?? "").Trim().ToUpperInvariant(), v = F<TextBox>("AdvValue").Text.Trim();
            if (!Catalog.Options.Values.Any(o => o.Contains(k))) { Toast("Pick an option from the list."); return; }
            App.Put(AdvSection, k, v); F<ComboBox>("AdvName").Text = ""; F<TextBox>("AdvValue").Text = ""; Advanced(); Toast(k + " added.");
        };
    }
    static string SetsFolder() { Directory.CreateDirectory(GameSettings.SetsDir); return GameSettings.SetsDir; }
    readonly List<Action> binds = new List<Action>();
    void Bind(string box, Func<bool> get, Action<bool> set) { var c = F<CheckBox>(box); bool busy = false; Action read = () => { busy = true; c.IsChecked = get(); busy = false; }; binds.Add(read); read(); RoutedEventHandler h = delegate { if (!busy) Try(() => { set(c.IsChecked == true); foreach (var b in binds) b(); }); }; c.Checked += h; c.Unchecked += h; }
    bool Closed() { if (Running) Toast("Close the game first."); return !Running; }
    string Folder(string title, string at) { using (var d = new System.Windows.Forms.FolderBrowserDialog { Description = title, SelectedPath = Directory.Exists(at) ? at : App.Root }) return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null; }

    // ---- playing ---------------------------------------------------------------
    /// Loads a settings file, in the mode it was made for if the player wants that.
    void Bring(string path)
    {
        string m = GameSettings.ModeOf(path), at = App.Mode;
        if (m != null && m != at)
        {
            var c = Hardware.Best(); string no = c == null ? null : Hardware.Against(c, m);
            var a = MessageBox.Show(Win, "These settings were made for the mode " + App.Name(m) + ". You use " + App.Name(at) + " now." + (no == null ? "" : "\n\n" + no) + "\n\nChange to " + App.Name(m) + " as well?\n\nYes: change the mode and load the settings\nNo: load them in " + App.Name(at), "BIG DOLLAR", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, no == null ? MessageBoxResult.Yes : MessageBoxResult.No);
            if (a == MessageBoxResult.Cancel) return; if (a == MessageBoxResult.Yes) F<RadioButton>("Use" + m).IsChecked = true;
        }
        bool more = GameSettings.HasMore(path) && Ask("This file also has settings for the window, the controller and the panels.\n\nTake those too?\n\nYes: everything, best for your own file\nNo: only the picture and game settings, best for a file from someone else");
        var left = new List<string>(); int n = GameSettings.Import(path, left, more); foreach (var b in binds) b(); Settings(); Refresh();
        Toast(n == 0 ? "That file has no settings BIG DOLLAR knows, so nothing was changed." : n + " settings loaded for " + App.Name(App.Mode) + ". Your old ones are kept as a backup.");
        if (left.Count > 0) Warn("Left out, because the game does not take the value in the file: " + string.Join(", ", left) + ".");
    }
    // ---- automatic settings: the mode and everything in it for this card ----------
    Dictionary<string, string> before; byte[] beforeFile;
    static readonly string[] AutoKeys = { "potato/mode", "fast/stream_budget", "fast/LARP_DSTORAGE_WORKERS", "fast/LARP_PRESENT_QUEUE", "potato/fitted_card", "game/console", "game/keep_fps", "game/card_limit" };
    void Automatic()
    {
        var c = Hardware.Best(); if (c == null) { Toast("No graphics card was found."); return; } if (!Closed() || prepare != null) return;
        var was = AutoKeys.ToDictionary(k => k, k => App.Config.Get(k.Split('/')[0], k.Split('/')[1])); var bytes = File.Exists(GameSettings.FilePath) ? File.ReadAllBytes(GameSettings.FilePath) : null;
        GameSettings.PutAway(App.Mode); Hardware.Automatic(c); before = was; beforeFile = bytes; Shown();
        Toast(App.Name(App.Mode) + " is set, with everything for " + c.Name.Replace("NVIDIA ", "") + ".");
    }
    void BackAgain()
    {
        if (before == null || !Closed() || prepare != null) return;
        foreach (var kv in before) App.Config.Set(kv.Key.Split('/')[0], kv.Key.Split('/')[1], kv.Value); App.Config.Save();
        if (beforeFile != null) File.WriteAllBytes(GameSettings.FilePath, beforeFile); before = null; GameSettings.Load(); Shown(); Toast("Your settings from before are back.");
    }
    void Shown() { ready = false; F<RadioButton>("Use" + App.Mode).IsChecked = true; ready = true; foreach (var b in binds) b(); Status(); Refresh(); }
    void PickMode(string m)
    {
        if (!ready || Running || App.Mode == m) return;
        Try(() => GameSettings.SwitchMode(App.Mode, m)); foreach (var b in binds) b(); Status(); Refresh();
        var c = Hardware.Best(); string no = c == null ? null : Hardware.Against(c, m); if (no != null) Toast(no);
    }
    public string LastSaveText() { var t = Saves.LastSave(App.SavesDir); return t == null ? "No autosave was found, so unsaved progress is lost." : "The last autosave was " + Files.Ago(t.Value) + ". Anything after that is lost."; }

    static Process ShaderMemory() { return Process.Start(new ProcessStartInfo("cmd.exe", "/c \"\"" + App.EngineExe(App.Mode) + "\" nv-profile --mb 1024 --exe " + App.Program + "\"") { UseShellExecute = true, Verb = "runas" }); }
    public void Play(bool backup = true)
    {
        string mode = App.Mode, wrong = Runner.Problem(mode); if (wrong != null) { Warn(wrong); return; }
        if (prepare != null) { Warn("Shaders are still being prepared. Wait for that, or stop it on the Shaders page."); return; }
        if (!App.Quiet && !again && Shaders.Fresh(mode)) Toast("The first start prepares the shaders itself, with a count at the top of the picture. That takes a while, and only once.");
        else if (!App.Quiet && !again && !playAfter && !Shaders.Ready(mode))
        {
            var a = MessageBox.Show(Win, "The shaders for " + App.Name(mode) + " are not prepared yet, so the game would freeze often while it makes them.\n\nPrepare them first? The game starts by itself when that is done.\n\nYes: prepare, then play\nNo: play now", "BIG DOLLAR", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Yes);
            if (a == MessageBoxResult.Cancel) return; if (a == MessageBoxResult.Yes) { playAfter = true; Prepare(new[] { mode }, false); return; }
        }
        if (parts != null) { Warn("The upscaling files are still being fetched."); return; }
        if (!App.Quiet && !again && !partsAsked && Parts.Missing() != null) { GetParts(true); return; }
        if (!App.Quiet && !again && Parts.AnrMissing && !GetAnr()) return; if (!App.Quiet && !again && Parts.OptiMissing && !GetOpti()) return;
        var nv = Hardware.Best(); var live = nv != null && nv.Nvidia ? Native.ReadCard() : null; string drv = live == null ? null : live.Driver;
        if (!App.Quiet && !again && drv != null && drv.StartsWith("621.") && App.Get("potato", "driver_told", "") != drv)
        {
            App.Put("potato", "driver_told", drv); // once for each driver version
            if (Ask("Your NVIDIA driver " + drv + " often crashes in this game. Of the PCs that sent reports, about one in three crashed inside a 621 driver, and far fewer with 617.\n\nOpen NVIDIA's download page now? Choose version 617.42 for your card there.\n\nNo: play now.")) { OpenUrl(DriverPage); return; }
        }
        if (!App.Quiet && !again && App.Get("potato", "shader_memory", "") != "no")
        {
            // NVIDIA's driver ends the game with "device lost" (0x887A0005) once its memory for shaders, 512 MB as delivered, is full.
            int mb = Tools.ShaderMemory();
            if (mb > 0 && mb < 1024)
            {
                if (Ask("NVIDIA's driver keeps only " + mb + " MB for shaders, and the game can crash when that is full.\n\nSet it to 1024 MB for this game? Windows asks for administrator approval once.")) Try(() => { var p = ShaderMemory(); if (p != null) p.WaitForExit(30000); });
                else App.Put("potato", "shader_memory", "no");
            }
        }
        playAfter = false; long free = Runner.FreeGb(mode); double ram = Native.FreeRam();
        if (!App.Quiet && !again && free < 8 && !Ask("Only " + free + " GB is free on the drive. Below 8 GB the game can stutter or fail to save. Start anyway?")) return;
        if (!App.Quiet && !again && ram < 7 && !Ask("Only " + ram.ToString("0.0", CultureInfo.InvariantCulture) + " GB of memory is free, and the game uses about 10. Closing other programs first avoids stutter.\n\nUsing the most now: " + Tools.Heavy() + ".\n\nStart anyway?")) return;
        Warn(null); var g = new Runner(); g.Ended += (r, problem) => Win.Dispatcher.BeginInvoke(new Action(() => Over(problem)));
        try { g.Start(mode, backup); } catch (Exception e) { Warn("BIG DOLLAR could not start the game: " + e.Message); return; }
        bool back = again; again = false; Game = g; Status(); StepAside(g, back);
    }
    bool partsAsked;
    /// Upscaling files belong to their makers, so the player decides whether to fetch them.
    void GetParts(bool play)
    {
        string what = Parts.Missing(); if (what == null || parts != null || Running) return; partsAsked = true;
        if (!Ask("Get the upscaling files now?\n\nBIG DOLLAR needs " + what + " for a sharp picture and frame generation. They come straight from the makers' pages on GitHub, and every file is checked. Getting them means you accept the makers' licences, which are saved next to the files.\n\nWithout them the game runs, but slower and less sharp.")) { if (play) Play(); return; }
        var x = parts = new Parts(); Warn(null); F<RadioButton>("NavPlay").IsChecked = true;
        x.Changed += () => Win.Dispatcher.BeginInvoke(new Action(() => { if (parts == x) Status(); }));
        x.Ended += wrong => Win.Dispatcher.BeginInvoke(new Action(() => { parts = null; Status(); if (F<DockPanel>("PageSystem").IsVisible) SystemPage(); if (wrong != null) { partsAsked = false; if (wrong != "") Warn(wrong); return; } if (play) Play(); else Toast("The upscaling files are ready."); }));
        x.Start(); Status();
    }
    /// OptiScaler is a program of others, switched on in the settings: fetched only after a yes. True: play on without it.
    bool GetOpti()
    {
        if (!Ask("Get OptiScaler " + Parts.OptiVersion + " now?\n\nYou switched it on in the settings. It is a free program by other people (GPL-3.0) that swaps the upscaler while you play: XeSS, FSR or DLSS. BIG DOLLAR gets it from its own page on GitHub, about 70 MB, and checks the file.\n\nIn the game, Insert opens its menu. Do not use it in online games.\n\nNo: play without it, and the setting goes off.")) { App.Config.Set("fast", "LARP_OPTISCALER", "0"); Refresh(); return true; }
        var x = parts = new Parts { Opti = true }; Warn(null); F<RadioButton>("NavPlay").IsChecked = true;
        x.Changed += () => Win.Dispatcher.BeginInvoke(new Action(() => { if (parts == x) Status(); }));
        x.Ended += wrong => Win.Dispatcher.BeginInvoke(new Action(() => { parts = null; Status(); if (!string.IsNullOrEmpty(wrong)) Warn(wrong); else if (wrong == null) Play(); }));
        x.Start(); Status(); return false;
    }
    /// ANR is made by others and runs through OptiScaler: fetched only after a yes. True: play on without it.
    bool GetAnr(bool play = true)
    {
        if (!Ask("Get ANR frame generation " + Parts.AnrVersion + " now?\n\nYou picked it for frame generation. It is made by other people (apex-compute) and makes the extra pictures with a small neural network. It brings its own OptiScaler (GPL-3.0). BIG DOLLAR gets it from its page on GitHub, about 12 MB, and checks the file.\n\nIt is young: if the picture flickers or the game stops, pick another one on the Play page.\n\nNo: " + (play ? "play without it." : "keep the one you had."))) { App.Config.Set("fast", "LARP_ANR", "0"); Refresh(); return true; }
        var x = parts = new Parts { Anr = true }; Warn(null); F<RadioButton>("NavPlay").IsChecked = true;
        x.Changed += () => Win.Dispatcher.BeginInvoke(new Action(() => { if (parts == x) Status(); }));
        x.Ended += wrong => Win.Dispatcher.BeginInvoke(new Action(() => { parts = null; Status(); if (!string.IsNullOrEmpty(wrong)) Warn(wrong); else if (wrong == null) { if (play) Play(); else Toast("ANR is ready. It is used at the next start of the game."); } }));
        x.Start(); Status(); return false;
    }
    /// Potato stays on the screen until the game shows its own window, so it is clear that something happens.
    /// After a restart the new window is put in front, or the keys and the controller would not reach the game.
    async void StepAside(Runner g, bool front)
    {
        for (int i = 0; i < 240 && Game == g; i++) { if (g.Window != IntPtr.Zero)
            {
                await Task.Delay(400); if (Game != g) return; Win.WindowState = WindowState.Minimized; if (!front) return;
                bool ok = false; for (int t = 0; t < 12 && Game == g && !ok; t++) { ok = Native.ToFront(g.Window); await Task.Delay(300); }
                if (Game == g && ok) Native.ToFront(g.Window); App.Log("restarted game in front: " + ok); return;
            } await Task.Delay(250); }
    }
    const string DriverPage = "https://www.nvidia.com/en-us/drivers/";
    void Over(string problem)
    {
        bool reset = Game != null && Game.DriverReset, mods = Game != null && Game.ModsSuspected; again |= Game != null && Game.Again; Game = null; Try(GameSettings.ApplyPending);
        if (again) { Play(false); again = false; if (Game != null) return; }
        if (direct && problem == null) { Win.Close(); return; }
        Status(); Refresh(); Win.Show(); Win.WindowState = WindowState.Normal; Win.Activate(); if (problem == null) return;
        Warn(problem + " Details are on the Sessions page."); if (App.Quiet) return;
        if (reset) { if (Ask(problem + "\n\nStart the game again without extra frames, this one time? That leaves the card more memory and time. Your settings stay as they are.")) { Runner.Calm = true; Play(false); if (Game == null) Runner.Calm = false; } return; }
        if (!mods) { if (Ask(problem + "\n\nStart the game again?")) Play(false); return; }
        if (Ask(problem + "\n\nStart the game again without mods, this one time? If it does not crash then, a mod is the cause. Your mods stay installed.")) { Runner.NoMods = true; Play(false); if (Game == null) Runner.NoMods = false; }
    }
    /// The game's window in front, also when it was minimized.
    async void BackToGame()
    {
        var g = Game; var w = g.Window; if (w == IntPtr.Zero) { Toast("The game is still opening its window."); return; }
        if (Native.IsIconic(w)) { Native.ShowWindow(w, 9); await Task.Delay(200); }
        bool ok = false; for (int i = 0; i < 6 && Game == g && !ok; i++) { ok = Native.ToFront(w); if (!ok) await Task.Delay(150); }
        App.Log("back to the game: " + ok); if (!ok && Game == g) Toast("Windows did not let BIG DOLLAR bring the game to the front. Click it in the taskbar.");
    }
    /// Closes the game the normal way and starts it again when asked.
    public void End(bool restart) { if (!Running) return; again = restart; App.Log(restart ? "restart asked" : "quit asked"); var g = Game; if (!g.Close()) { g.Kill(); return; }
        // Should the game not go by itself, it is closed for it: Quit has to quit.
        var late = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; late.Tick += delegate { late.Stop(); if (Game == g && Running) { App.Log("still open after 20 s: closed for it"); g.Kill(); } }; late.Start(); }
    public void Force() { if (Running) { App.Log("forced to close"); Game.Kill(); } }

    void Status()
    {
        F<ComboBox>("CardPick").IsEnabled = !Running;
        var t = Saves.LastSave(App.SavesDir); var card = Hardware.Best(); string m = Running ? Game.Mode : App.Mode; if (Running && !Game.Live.Loaded) Game.Live.Update(); bool loading = Running && !Game.Live.Loaded; // the log says when the game is there
        F<TextBlock>("PlayTitle").Text = loading ? "Starting the game" : Running ? "Playing in " + App.Name(Game.Mode) : prepare != null ? "Preparing shaders" : parts != null ? "Getting files" : !File.Exists(App.GameExe) ? "Almost ready" : "Ready to play";
        string s = !File.Exists(App.GameExe) ? "Choose your game folder in Setup." : Running ? "Everything runs. Changes you make here are used after a restart." : Shaders.Ready(m) ? "Everything is prepared for " + App.Name(m) + "." : "The first start in " + App.Name(m) + " prepares shaders. Later starts are quick."; double part = 0;
        if (loading) { int most = Game.Live.ShadersMost, left = Game.Live.ShadersLeft; s = most > 0 && left > 0 ? "Loading shaders, " + left.ToString("N0", CultureInfo.InvariantCulture) + " left." : "The game window opens in a moment."; part = LoadPart(most > 0 ? 1 - (double)left / most : 0); }
        else if (Running && loadGame == Game && !loadKept) { loadKept = true; loadFull = DateTime.UtcNow; int took = (int)(DateTime.UtcNow - loadFrom).TotalSeconds; if (took >= 3 && took <= 900) App.Put("potato", "start_seconds", took.ToString(CultureInfo.InvariantCulture)); }
        else if (parts != null) { s = parts.Text + ". Straight from the maker, checked before it is used."; part = parts.Part; }
        else if (prepare != null) { s = App.Name(prepare.Mode ?? App.Mode) + ": " + prepare.Text + (prepare.Left == "" ? "" : ", " + prepare.Left) + (playAfter ? ". The game starts when this is done." : "."); part = prepare.Part; }
        bool full = !loading && parts == null && prepare == null && Loaded; if (full) { s = "The game is ready."; part = 1; }
        F<TextBlock>("PlayState").Text = s; F<TextBlock>("PlayText").Text = Running ? "Back to the game" : "Play"; F<Grid>("LoadBar").Visibility = full || loading || prepare != null || parts != null ? Visibility.Visible : Visibility.Collapsed; Part("LoadDone", "LoadLeft", part);
        F<TextBlock>("PillCard").Text = card == null ? "No graphics card found" : card.Name.Replace("NVIDIA ", "").Replace("GeForce ", "").Replace(" Laptop GPU", " Laptop") + ", " + Hardware.Size(card) + " settings"; F<TextBlock>("PillShaders").Text = Shaders.Ready(m) ? "Shaders ready" : "Shaders not prepared"; F<TextBlock>("PillSave").Text = t == null ? "No autosave yet" : "Autosave " + Files.Ago(t.Value);
        F<StackPanel>("RunningRow").Visibility = Running ? Visibility.Visible : Visibility.Collapsed; foreach (var x in App.Modes) F<RadioButton>("Use" + x).IsEnabled = !Running && !playAfter;
        F<TextBlock>("RailCard").Text = card == null ? "BIG DOLLAR" : card.Name.Replace("NVIDIA ", "").Replace("GeForce ", "").Replace(" Laptop GPU", " Laptop"); F<TextBlock>("RailState").Text = Running ? "Game is running" : prepare != null ? "Preparing shaders" : "Made by Ubaid Bilal";
    }
    object loadGame; DateTime loadFrom, loadFull; double loadPart; bool loadKept;
    /// The game is there: the bar stands full for a moment before it goes.
    bool Loaded { get { return Running && loadKept && loadGame == Game && (DateTime.UtcNow - loadFull).TotalSeconds < 2.5; } }
    /// How far a start is: the shaders where the engine counts them, else the time against the last start's. It never goes back, and is full only once the game is there.
    double LoadPart(double shaders)
    {
        if (loadGame != Game) { loadGame = Game; loadFrom = DateTime.UtcNow; loadPart = 0; loadKept = false; }
        double last; if (!double.TryParse(App.Get("potato", "start_seconds", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out last) || last < 3) last = 40;
        double t = (DateTime.UtcNow - loadFrom).TotalSeconds / last, time = t < 1 ? 0.9 * t : 0.9 + 0.08 * (1 - 1 / t);
        return loadPart = Math.Max(loadPart, Math.Max(0.03, Math.Min(0.98, Math.Max(time, 0.95 * shaders))));
    }
    void Part(string done, string left, double part) { part = Math.Max(0, Math.Min(1, part)); ((ColumnDefinition)Win.FindName(done)).Width = new GridLength(part, GridUnitType.Star); ((ColumnDefinition)Win.FindName(left)).Width = new GridLength(1 - part, GridUnitType.Star); }

    /// Choices side by side, for the picture settings on the Play page.
    void Seg(string host, string now, string[] values, string[] texts, Action<string> set)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < values.Length; i++) { string v = values[i]; var b = new Button { Content = texts[i], Style = (Style)Application.Current.Resources["Seg"], Tag = (v == now).ToString() }; b.Click += delegate { Try(() => { set(v); Picture(); }); }; p.Children.Add(b); }
        F<Border>(host).Background = B("Raised"); F<Border>(host).CornerRadius = new CornerRadius(10); F<Border>(host).Padding = new Thickness(3); F<Border>(host).Child = p;
    }
    /// Who makes the extra pictures. ANR is a start option of its own that works through DLSS.
    internal void Maker(Setting maker, string v)
    {
        bool anr = v == "anr";
        if (anr != Parts.AnrOn) App.Put("fast", "LARP_ANR", anr ? "1" : "0");
        if (anr)
        {
            // One click does all it takes: extra pictures on, DLSS below it, and the files.
            var times = GameSettings.Find("frame_generation"); if ((GameSettings.Get(times) ?? "off") == "off") GameSettings.Set(times, "2x", Running);
            var up = GameSettings.Find("upscaler"); bool changed = GameSettings.Get(up) != "dlss"; if (changed) GameSettings.Set(up, "dlss", Running);
            if (Parts.AnrMissing && !App.Quiet && !Running && parts == null) { GetAnr(false); return; }
            if (changed) { Toast("ANR needs DLSS, so the upscaler is DLSS now."); return; }
        }
        else GameSettings.Set(maker, v, Running);
        if (Running) Toast("Used after a restart.");
    }
    /// The sizes worth a click: the usual ones of the screen's own shape, the screen's own, and the one in use.
    static string[] Sizes(string now)
    {
        int w = 0, h = 0; Native.ScreenSize(out w, out h);
        return PickSizes(w, h, now);
    }
    internal static string[] PickSizes(int w, int h, string now)
    {
        if (w < 1280 || h < 720) { w = 1920; h = 1080; }
        double shape = (double)w / h; Func<string, int[]> of = x => { var t = x.Split('x'); int a, b; return t.Length == 2 && int.TryParse(t[0], out a) && int.TryParse(t[1], out b) && b > 0 ? new[] { a, b } : null; };
        var all = GameSettings.Find("resolution").Choices.Where(x => { var t = of(x); return t != null && Math.Abs((double)t[0] / t[1] - shape) < 0.04 && t[0] <= w; }).OrderBy(x => of(x)[0]).ToList();
        var usual = all.Where(x => new[] { 720, 800, 1080, 1200, 1440, 1600, 2160, 2400 }.Contains(of(x)[1])).ToList();
        if (usual.Count < 2) usual = new[] { "1280x720", "1920x1080" }.Concat(usual).ToList(); // a shape of its own: ultrawide
        string own = w + "x" + h; if (!usual.Contains(own) && of(own) != null) usual.Add(own);
        if (of(now) != null && !usual.Contains(now)) usual.Add(now);
        return usual.Distinct().OrderBy(x => of(x)[0] * of(x)[1]).ToArray();
    }
    // The game keeps these four values and never looks at them, so they are not offered. A shared settings file may still name them.
    static readonly string[] Idle = { "desired_fps", "graphics_quality_preset", "texture_quality", "sharpen_intensity", "larp_anr" }; // ANR is picked with the other frame generators
    void Picture()
    {
        var times = GameSettings.Find("frame_generation"); var maker = GameSettings.Find("frame_generator"); var c = Hardware.Best(); string t = GameSettings.Get(times) ?? "off", m = Parts.AnrOn ? "anr" : GameSettings.Get(maker) ?? "", look = GameSettings.Look();
        bool anr = AnrFits || m == "anr";
        Seg("SegTimes", t, new[] { "off", "2x", "3x", "4x" }, new[] { "Off", "2x", "3x", "4x" }, v => { GameSettings.Set(times, v, Running); if ((v == "3x" || v == "4x") && m == "xess") Toast("XeSS is made for 2x on this kind of card. 3x and 4x can show black lines and ghosting" + (anr ? "; ANR suits them better." : ".") + (Running ? " Used after a restart." : "")); else if (Running) Toast("Used after a restart."); });
        Seg("SegMaker", m, new[] { "xess", "fsr", "dlss", "mvfg", "anr" }.Take(anr ? 5 : 4).ToArray(), new[] { "XeSS", "FSR", "DLSS", "MVFG", "ANR" }.Take(anr ? 5 : 4).ToArray(), v => Maker(maker, v));
        var window = GameSettings.Find("display_mode"); var size = GameSettings.Find("resolution"); var up = GameSettings.Find("upscaler"); var mode = GameSettings.Find("upscaler_mode");
        Action<Setting, string> put = (s, v) => { GameSettings.Set(s, v, Running); if (Running) Toast("Used after a restart."); };
        Seg("SegWindow", GameSettings.Get(window) ?? "borderless", new[] { "borderless", "windowed" }, new[] { "Full screen", "Window" }, v => put(window, v));
        string big = GameSettings.Get(size) ?? ""; var sizes = Sizes(big);
        Seg("SegSize", big, sizes, sizes.Select(x => x.Replace("x", " x ")).ToArray(), v => put(size, v));
        string upscaler = GameSettings.Get(up) ?? ""; bool rtx = c == null || c.Rtx; int skip = rtx || upscaler == "dlss" ? 0 : 1;
        Seg("SegUp", upscaler, new[] { "dlss", "fsr", "xess", "off" }.Skip(skip).ToArray(), new[] { "DLSS", "FSR", "XeSS", "Off" }.Skip(skip).ToArray(), v => { if (m == "anr" && v != "dlss") { Toast("ANR works only with DLSS. Pick another one at \"Made by\" first."); return; } put(up, v); });
        Seg("SegUpMode", GameSettings.Get(mode) ?? "", new[] { "performance", "balanced", "quality", "ultra quality", "native" }, new[] { "Performance", "Balanced", "Quality", "Ultra Quality", "Native" }, v => put(mode, v));
        var cap = GameSettings.Find("frame_rate"); string most = GameSettings.Get(cap) ?? "default"; if (most == "default") most = "30"; var caps = new List<string> { "30", "40", "60" }; if (Native.ScreenRate() > 100) caps.Add("120"); if (!caps.Contains(most)) caps.Add(most);
        Seg("SegCap", most, caps.ToArray(), caps.Select(x => x == "uncapped" ? "None" : x + " fps").ToArray(), v => put(cap, v));
        Seg("SegConsole", App.Console, new[] { "series-s", "series-x" }, new[] { "Series S", "Series X" }, v => { if (v == App.Console || !Closed()) return; if (v == "series-x" && c != null && c.Gb < 7.2 && !Ask("Series X uses far more video memory than Series S. With " + Math.Round(c.Gb) + " GB expect slow or missing textures and low frame rates.\n\nUse it anyway?")) return; App.Put("game", "console", v); Status(); Toast("The next start prepares the shaders for this console mode."); });
        bool best = c != null && Hardware.Mode(c) == App.Mode && look == "card" && App.Console == Hardware.Console(c); F<TextBlock>("AutoState").Text = c == null ? "No graphics card found." : best ? "In use: everything is set for your card." : "Picks the mode for your card and sets everything in it, the frame cap too.";
        F<Button>("AutoSet").IsEnabled = c != null && !best && !Running; F<Button>("AutoUndo").Visibility = before != null && !Running ? Visibility.Visible : Visibility.Collapsed;
        F<TextBlock>("PictureNote").Text = (look == null ? "These are your own settings. " : "") + (t == "off" ? "Only the pictures the game draws are shown." : m == "anr" ? "ANR makes the extra pictures with a small neural network, up to 6x. It is made by other people: if the picture flickers or the game stops, pick another one." : m == "mvfg" ? "MVFG runs on every card and makes 2x to 6x." : t != "2x" && (m == "fsr" || m == "xess" && !(c != null && c.Intel) || m == "dlss" && !(c != null && Regex.IsMatch(c.Name, @"RTX [45]\d\d\d"))) ? (m == "xess" ? "XeSS" : m == "fsr" ? "FSR" : "DLSS") + " makes no more than 2x on your card, so MVFG makes the " + t + "." : m == "xess" ? "XeSS moves smoothest. It costs a few frames more than FSR." : m == "fsr" ? "FSR is the lightest and runs on every card." : m == "dlss" ? (c != null && Regex.IsMatch(c.Name, @"RTX [45]\d\d\d") ? "DLSS runs on your card." : "DLSS frame generation needs an RTX 40 or newer card. On yours, FSR takes its place.") : "");
    }
    async void Refresh()
    {
        var all = await Task.Run(() => Session.List()); var last = all.FirstOrDefault(x => x.Fps.Count > 1);
        foreach (var e in App.Modes)
        {
            var x = all.FirstOrDefault(i => i.Mode == e && i.Fps.Count > 5);
            F<TextBlock>(e + "Info").Text = x == null ? "Not played yet" : string.Format(CultureInfo.InvariantCulture, "Last time {0:0.0} fps, more with frame generation", x.Average);
            F<Border>(e + "Best").Visibility = Hardware.Best() != null && Hardware.Mode(Hardware.Best()) == e ? Visibility.Visible : Visibility.Collapsed;
        }
        F<TextBlock>("ChartTitle").Text = last == null ? "Last session" : "Last session, " + last.Average.ToString("0.0", CultureInfo.InvariantCulture) + " fps average";
        F<TextBlock>("ChartNote").Text = last == null ? "Your frame rate shows up here after you play." : last.Title + ". Counted before frame generation; the dashed line is 15 fps.";
        foreach (var b in binds) b(); Picture(); chart.Fps = last == null ? new List<double>() : last.Fps; chart.InvalidateVisual();
    }

    // ---- pages -------------------------------------------------------------------
    void Settings()
    {
        if (!ready) return; string q = F<TextBox>("Search").Text.Trim();
        var list = (q == "" ? Catalog.Page(group) : Catalog.All.OrderBy(s => s.Place).Where(s => (s.Label + " " + s.Help + " " + s.Id + " " + s.Group + " " + s.Section).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0)).Where(s => !Idle.Contains(s.Id));
        foreach (RadioButton x in F<StackPanel>("Chips").Children) x.IsChecked = q == "" && (string)x.Content == group; // a search looks through all pages
        string head = null; var rows = new List<Row>();
        foreach (var s in list) { string h = q != "" ? s.Group + ", " + s.Section.ToLowerInvariant() : group == Catalog.Often ? s.Group : s.Section; rows.Add(new Row(s, this) { Head = h == head ? null : h }); head = h; }
        F<ListBox>("Rows").ItemsSource = rows; if (rows.Count > 0) F<ListBox>("Rows").ScrollIntoView(rows[0]); F<TextBlock>("NoRows").Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed; SettingChanged();
    }
    /// ANR takes the place of DLSS frame generation, so it needs an RTX card.
    internal static bool AnrFits { get { var c = Hardware.Best(); return c != null && c.Rtx; } }
    /// One choice can change others (ANR brings DLSS and 2x), so every line shown looks again.
    internal void RowsAgain() { var rows = F<ListBox>("Rows").ItemsSource as IEnumerable<Row>; if (rows != null) foreach (var r in rows) r.Again(); }
    public void SettingChanged() { foreach (var b in binds) b(); F<TextBlock>("SettingsNote").Text = Running ? (GameSettings.Pending == 0 ? "The game is running. Changes here are used after a restart." : GameSettings.Pending + " changes are waiting. Press F10 in the game and choose Restart to use them.") : "Used the next time the game starts. The defaults suit your graphics card."; }

    /// What takes the next key or mouse button pressed in the window, after Set on the keyboard page.
    public Action<int> NextKey;
    public void Safely(Action f) { Try(f); }
    void UpdateTelemetry()
    {
        try
        {
            var inv = CultureInfo.InvariantCulture;
            int cpu = Native.CpuPercent();
            double rUsed, rTot; int rPct; Native.RamStatus(out rUsed, out rTot, out rPct);
            var nv = Native.ReadCard();
            var parts_ = new List<string>();
            if (cpu >= 0) parts_.Add("CPU " + cpu + "%");
            parts_.Add("RAM " + rUsed.ToString("0.0", inv) + "/" + rTot.ToString("0.0", inv) + " GB (" + rPct + "%)");
            if (nv != null)
            {
                if (nv.HasUtil) parts_.Add("GPU " + nv.GpuPct + "%");
                if (nv.Heat > 0) parts_.Add(nv.Heat + "°C");
                if (nv.TotalGb > 0) parts_.Add("VRAM " + nv.UsedGb.ToString("0.0", inv) + "/" + nv.TotalGb.ToString("0.0", inv) + " GB");
            }
            F<TextBlock>("LiveStats").Text = string.Join("  ·  ", parts_);
        }
        catch { }
    }
    void ApplyPreset(string kind, string label)
    {
        if (!Closed() || prepare != null) return;
        Try(() => { ConfigSafety.CreateRestorePoint("preset-" + label.Replace(" ", "")); GameSettings.Restore(kind); Settings(); Refresh(); Toast(label + " preset applied. Previous settings backed up."); });
    }
    void LoadProfiles()
    {
        var box = F<ComboBox>("ProfilePick"); var list = ConfigSafety.ListProfiles();
        box.ItemsSource = list; if (list.Count > 0 && box.SelectedIndex < 0) box.SelectedIndex = 0;
        bool has = list.Count > 0; F<Button>("ProfileLoad").IsEnabled = F<Button>("ProfileDel").IsEnabled = has;
    }
    void SaveProfilePrompt()
    {
        var d = new Microsoft.Win32.SaveFileDialog { Title = "Save custom launch profile", Filter = "Profile (*.ini)|*.ini", InitialDirectory = Directory.Exists(ConfigSafety.ProfilesDir) ? ConfigSafety.ProfilesDir : App.Root, FileName = App.Name(App.Mode) + " Custom.ini" };
        if (d.ShowDialog(Win) != true) return;
        Try(() => { Directory.CreateDirectory(ConfigSafety.ProfilesDir); string target = Path.Combine(ConfigSafety.ProfilesDir, Path.GetFileName(d.FileName)); GameSettings.Export(target); LoadProfiles(); F<ComboBox>("ProfilePick").SelectedItem = Path.GetFileNameWithoutExtension(target); Toast("Saved custom profile: " + Path.GetFileNameWithoutExtension(target)); });
    }
    void LoadSelectedProfile()
    {
        string name = F<ComboBox>("ProfilePick").SelectedItem as string; if (string.IsNullOrEmpty(name) || !Closed()) return;
        Try(() => { ConfigSafety.CreateRestorePoint("before-profile"); Bring(ConfigSafety.ProfilePath(name)); });
    }
    void DeleteSelectedProfile()
    {
        string name = F<ComboBox>("ProfilePick").SelectedItem as string; if (string.IsNullOrEmpty(name)) return;
        if (Ask("Delete the custom profile \"" + name + "\"?")) Try(() => { ConfigSafety.DeleteProfile(name); LoadProfiles(); Toast("Deleted profile: " + name); });
    }
    List<Session> lastSessions = new List<Session>();
    void UpdateCompare()
    {
        int a = F<ComboBox>("CompareA").SelectedIndex, b = F<ComboBox>("CompareB").SelectedIndex;
        if (a < 0 || b < 0 || a >= lastSessions.Count || b >= lastSessions.Count) return;
        F<TextBlock>("CompareText").Text = Session.Compare(lastSessions[a], lastSessions[b]);
    }
    void Keys()
    {
        string path = App.KeysFile(App.Mode); bool there = File.Exists(path); NextKey = null;
        F<TextBlock>("KeysNote").Text = !there ? "The key file is missing. Standard keys makes a new one." : "The mouse turns the camera as soon as you move it. The left button shoots, the right one aims. Use Set and press a key, or type several keys with a comma between them. F9 and F10 belong to BIG DOLLAR.";
        F<Button>("KeysLayout").Content = there && KeyMap.Layout(IniFile.Load(path, false)) == "second" ? "Standard layout" : "Second layout";
        string q = (F<TextBox>("KeySearch").Text ?? "").Trim();
        var allRows = there ? KeyMap.Rows(IniFile.Load(path, false), this) : null;
        if (allRows != null && q != "") allRows = allRows.Where(r => r.Label.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || r.Key.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || r.Section.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        F<ListBox>("KeyRows").ItemsSource = allRows;
        F<TextBlock>("PadState").Text = Native.PadSummary();
    }

    string ModsDir { get { string p = App.Get("potato", "mods_folder", ""); if (p == "") p = App.Get("potato", "mods_last", ""); if (p == "") p = "mods"; return App.Full(p); } }
    void ModsSwitch(bool on) { string p = ModsDir; Directory.CreateDirectory(p); App.Config.Set("potato", "mods_last", p); App.Put("potato", "mods_folder", on ? p : ""); if (F<DockPanel>("PageMods").IsVisible) Mods(); }
    List<Plugin> plugins; string pluginsOf; bool modsBusy;
    /// Asks the pages of the mods, each once; `again` asks all of them anew.
    /// Asks the pages of the mods once when Potato opens, so a new version is seen without opening the tab. Nothing is changed by itself.
    void ModsAtStart() { Try(() => { if (Plugin.From == null && !Release.Wanted || plugins != null) return; string dir = ModsDir; plugins = Plugin.List(dir); pluginsOf = dir; if (plugins.Any(p => p.Page != null)) LookForMods(false); }); }
    void ModsBadge() { int n = plugins == null ? 0 : plugins.Count(p => p.Newer && p.Version != null); F<RadioButton>("NavMods").Content = n == 0 ? "MODS" : "MODS (" + n + ")"; }
    void LookForMods(bool again)
    {
        if (modsBusy || plugins == null) return; var ask = plugins.Where(p => again || !p.Looked).ToList(); modsBusy = true; if (again) Mods();
        Task.Run(() => { foreach (var p in ask) p.Look(); }).ContinueWith(r => { modsBusy = false; ModsBadge(); if (F<DockPanel>("PageMods").IsVisible) Mods(); if (again) Toast(plugins.Any(p => p.Newer && p.Version != null) ? "Newer versions are out." : ask.Any(p => p.Wrong != null) ? "Some pages could not be read." : "Your mods are up to date."); }, TaskScheduler.FromCurrentSynchronizationContext());
    }
    /// Kerosene and the ViceHook that comes in its archive, for a mods folder without them.
    void GetKerosene()
    {
        if (!Closed() || modsBusy) return; string dir = ModsDir; Directory.CreateDirectory(dir); var p = new Plugin { Dir = dir, Name = "Kerosene.asi", On = true }; modsBusy = true; Mods();
        Task.Run(() => p.Look()).ContinueWith(r =>
        {
            modsBusy = false; Mods(); if (!p.CanGet) { Toast(p.Wrong ?? "Its page has no file that BIG DOLLAR can use."); return; }
            if (!Ask("Get Kerosene " + p.Newest + " with ViceHook (" + Files.Nice(p.Size) + ", github.com/" + p.Page + ")?\n\nIt is made by other people, not by BIG DOLLAR. Mods run code on your PC and can cause crashes. This also turns on Use mods.")) return;
            modsBusy = true; Mods(); string bad = null;
            Task.Run(() => { try { p.Get(x => { }); } catch (Exception e) { App.Log("ERROR plugin " + p.Name + ": " + e); bad = e.Message; } }).ContinueWith(q => { modsBusy = false; plugins = null; if (bad == null) ModsSwitch(true); Mods(); ModsBadge(); Toast(bad != null ? "Not installed. " + bad : "Kerosene is ready. F4 opens its menu in the game."); }, TaskScheduler.FromCurrentSynchronizationContext());
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }
    void GetMods(List<Plugin> which)
    {
        if (!Closed() || modsBusy || which.Count == 0) return;
        if (!Ask("Update " + string.Join(", ", which.Select(p => p.Name + " to " + p.Newest + " (" + Files.Nice(p.Size) + ", github.com/" + p.Page + ")")) + "?\n\nMods are made by other people, not by BIG DOLLAR. The versions you have now are kept, and Undo update brings them back.")) return;
        modsBusy = true; Mods(); var bad = new List<string>();
        Task.Run(() => { foreach (var p in which) try { p.Get(x => { }); } catch (Exception e) { App.Log("ERROR plugin " + p.Name + ": " + e); bad.Add(p.Name + ": " + e.Message); } }).ContinueWith(r => { modsBusy = false; ModsBadge(); Mods(); Toast(bad.Count > 0 ? "Not updated, nothing was changed. " + bad[0] : which.Count == 1 ? which[0].Name + " is updated." : which.Count + " mods are updated."); }, TaskScheduler.FromCurrentSynchronizationContext());
    }
    void Mods()
    {
        foreach (var b in binds) b(); string dir = ModsDir; F<TextBox>("ModsPath").Text = App.Shown(dir); var list = F<StackPanel>("ModList"); list.Children.Clear();
        if (plugins == null || pluginsOf != dir || !plugins.Select(p => p.At).OrderBy(x => x).SequenceEqual(Plugin.List(dir).Select(p => p.At).OrderBy(x => x))) { plugins = Plugin.List(dir); pluginsOf = dir; }
        F<TextBlock>("ModsNote").Text = plugins.Count == 0 ? "No mods in this folder. Put .asi or .dll files there." : "Updates come from each mod's own page on GitHub. What an update replaces is kept in the folder mods-backup.";
        var modIssues = Plugin.Diagnose(plugins);
        if (modIssues.Count > 0)
        {
            var warnPanel = new StackPanel();
            warnPanel.Children.Add(T("Mod conflict / dependency warnings (" + modIssues.Count + ")", "H2"));
            warnPanel.Children.Add(T(string.Join("\n", modIssues.Select(i => "•  " + i)), "Note"));
            var warnCard = Card(warnPanel); warnCard.Background = B("BeetDark"); warnCard.BorderBrush = B("Beet"); list.Children.Add(warnCard);
        }
        var check = F<Button>("ModsCheck"); check.Visibility = plugins.Count == 0 ? Visibility.Collapsed : Visibility.Visible; check.IsEnabled = !modsBusy; var due = plugins.Where(p => p.Newer && p.CanGet && p.Version != null).ToList(); check.Content = modsBusy ? "Working" : due.Count > 1 ? "Update all " + due.Count : "Check for updates";
        if (!plugins.Any(p => p.Name.Equals("Kerosene.asi", StringComparison.OrdinalIgnoreCase)))
        {
            var row = new DockPanel(); var get = Btn(modsBusy ? "Working" : "Get it", GetKerosene, !modsBusy); System.Windows.Automation.AutomationProperties.SetAutomationId(get, "GetKerosene"); get.VerticalAlignment = VerticalAlignment.Center; get.Margin = new Thickness(16, 0, 0, 0); DockPanel.SetDock(get, Dock.Right); row.Children.Add(get);
            var words = new StackPanel(); words.Children.Add(T("Kerosene with ViceHook", "H2")); words.Children.Add(T("A trainer and the script hook that other mods run on. Made by ACDevkit and 0x000NULL (MIT licence). Comes straight from its page on GitHub, always the newest version.", "Note")); row.Children.Add(words); list.Children.Add(Card(row));
        }
        foreach (var x in plugins)
        {
            var p = x; var c = new CheckBox { Content = p.Name, IsChecked = p.On };
            RoutedEventHandler h = delegate { if (!Closed() || modsBusy) { Mods(); return; } Try(() => { string from = p.At; bool on = c.IsChecked == true; File.Move(from, Path.Combine(dir, on ? p.Name : p.Name + ".off")); p.On = on; }); }; c.Checked += h; c.Unchecked += h;
            var box = new StackPanel(); box.Children.Add(c); var foot = new DockPanel(); var links = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(links, Dock.Right); foot.Children.Add(links); foot.Children.Add(T(p.About, "Note")); box.Children.Add(foot);
            Action<string, Action> link = (t, f) => { var b = Btn(t, f, !modsBusy); b.Style = (Style)Application.Current.Resources["Link"]; b.Margin = new Thickness(16, 0, 0, 0); links.Children.Add(b); };
            if (p.Newer) { if (p.CanGet) link("Update to " + p.Newest, () => GetMods(new List<Plugin> { p })); else link("Open its page", () => Try(() => OpenUrl("https://github.com/" + p.Page + "/releases"))); }
            if (p.CanUndo) link("Undo update", () => { if (Closed() && Ask("Put back the version of " + p.Name + " from before the last update?")) Try(() => { p.Undo(); plugins = null; Mods(); Toast("The earlier version is back."); }); });
            if (!p.WithKerosene) link(p.Page == null ? "Set its page" : "Change page", () =>
            {
                links.Visibility = Visibility.Collapsed; var row = new DockPanel { Margin = new Thickness(0, 8, 0, 4) }; var t = new TextBox { Text = p.Page == null ? "" : "https://github.com/" + p.Page }; System.Windows.Automation.AutomationProperties.SetName(t, "GitHub page of " + p.Name);
                var save = Btn("Save", () => { if (!p.SetPage(t.Text)) { Toast("That is not a page on GitHub. It looks like github.com/owner/name."); return; } Mods(); LookForMods(false); }); save.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(save, Dock.Right); row.Children.Add(save); row.Children.Add(t); box.Children.Add(row); t.Focus();
            });
            list.Children.Add(Card(box));
        }
        if (Release.Wanted && !App.Quiet && !modsBusy && plugins.Any(p => !p.Looked && p.Page != null)) LookForMods(false);
        var tr = new CheckBox { Content = "Built-in trainer in the F10 menu", IsChecked = App.Get("fast", "LARP_TRAINER", "0") == "1" }; RoutedEventHandler th = delegate { App.Put("fast", "LARP_TRAINER", tr.IsChecked == true ? "1" : null); }; tr.Checked += th; tr.Unchecked += th; list.Children.Add(Card(tr));
    }

    void BringSaves(string from, string name)
    {
        if (!Closed()) return; if (from == null || !Saves.Any(from)) { Toast("There are no saves of this game in that folder."); return; }
        var theirs = Saves.LastSave(from); var ours = Saves.LastSave(App.SavesDir);
        if (Ask("Replace BIG DOLLAR's saves with the ones from " + name + "?\n\nThose were last saved " + (theirs == null ? "at an unknown time" : Files.Ago(theirs.Value)) + ". BIG DOLLAR's were last saved " + (ours == null ? "never" : Files.Ago(ours.Value)) + ".\n\nBIG DOLLAR's current saves are backed up first.")) Try(() => { Saves.Replace(from); SavesPage(); Toast("Saves replaced."); });
    }
    void SavesPage()
    {
        var t = Saves.LastSave(App.SavesDir); F<TextBlock>("SavesNote").Text = (t == null ? "No story save found yet." : "Last autosave " + Files.Ago(t.Value) + ".") + " BIG DOLLAR copies your saves at every start and keeps the newest " + Saves.Keep + ". Copies you make yourself are never removed.";
        var list = F<StackPanel>("SaveList"); list.Children.Clear();
        foreach (var s in Saves.List()) { var c = s; list.Children.Add(Line(c.Title, (c.Own ? "Your own copy, " : "") + c.Detail, null, "Restore", () => { if (Closed() && Ask("Go back to the saves from " + c.Title + "? Your current saves are backed up first.")) Try(() => { Saves.Replace(c.Path); SavesPage(); Toast("Saves restored."); }); })); }
    }

    void ShadersPage()
    {
        var host = F<StackPanel>("ShaderCards"); host.Children.Clear(); bool free = prepare == null && !Running; var p = new StackPanel(); var card = new Border { Style = (Style)Application.Current.Resources["Card"], Margin = new Thickness(0, 0, 10, 12), Child = p };
        if (prepare != null)
        {
            p.Children.Add(T((prepare.All ? "Compiling everything for " : "Preparing ") + (prepare.Mode == "fastest" ? "Ultra Performance" : "the modes with ray tracing"), "H2")); int at = Array.IndexOf(prepare.Queue, prepare.Mode) + 1;
            var n = T(prepare.Text + (prepare.Left == "" ? "" : ", " + prepare.Left) + (prepare.Queue.Length > 1 ? ". Part " + Math.Max(1, at) + " of " + prepare.Queue.Length + "." : "."), "Note"); n.Margin = new Thickness(0, 3, 0, 12); p.Children.Add(n);
            var bar = new Grid { Height = 8, Margin = new Thickness(0, 0, 0, 14) }; bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.002, prepare.Part), GridUnitType.Star) }); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 1 - prepare.Part), GridUnitType.Star) });
            var back = new Border { Background = B("Line"), CornerRadius = new CornerRadius(4) }; Grid.SetColumnSpan(back, 2); bar.Children.Add(back); bar.Children.Add(new Border { Background = B("Glow"), CornerRadius = new CornerRadius(4) }); p.Children.Add(bar);
            var st = Btn("Stop", () => prepare.Stop()); st.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(st);
        }
        else
        {
            p.Children.Add(T("For " + App.Name(App.Mode), "H2")); var n = T("Prepare shaders does what the game really uses. Compile everything does every shader in the game, also for places you have not visited. That takes much longer, and the PC gets hot. You can stop at any time and continue later.", "Note"); n.Margin = new Thickness(0, 3, 0, 14); p.Children.Add(n);
            var order = new[] { App.Store(App.Mode) }; var w = new WrapPanel(); var one = Btn("Prepare shaders", () => Prepare(order, false), free); one.Style = (Style)Application.Current.Resources["Primary"]; w.Children.Add(one);
            var all = Btn("Compile everything", () => { if (Ask("Compile every shader in the game? This can take hours. Keep the laptop plugged in with room for air around it.")) Prepare(order, true); }, free); all.Margin = new Thickness(8, 0, 0, 0); w.Children.Add(all); p.Children.Add(w);
        }
        host.Children.Add(card);
        var c = Btn("Clear", () => { if (Closed() && Ask("Delete all prepared shaders? Saves and settings stay. Preparing them again takes a long time.")) Try(() => { Shaders.Clear(App.Mode); ShadersPage(); }); }, free);
        foreach (var m in App.Stores)
        {
            bool done = Shaders.Ready(m), full = Shaders.Ready(m, true), mine = m == App.Store(App.Mode);
            host.Children.Add(Line(m == "fastest" ? "Without ray tracing (Ultra Performance)" : "With ray tracing (all other modes)", (full ? "Everything is compiled." : done ? "Prepared." : "Not prepared yet.") + (mine ? "" : " Choose that mode first to prepare it."), full || done ? "Sprout" : "Skin", null, null));
        }
        var all_ = Line("Space on the drive", "Counting", null, c); host.Children.Add(all_);
        Task.Run(() => Shaders.Size(App.Mode)).ContinueWith(r => { var t = ((DockPanel)all_.Child).Children.OfType<StackPanel>().Last().Children.OfType<TextBlock>().Last(); t.Text = Files.Nice(r.Result) + " for all modes together. The list of what the game used has " + Shaders.Known(App.Mode).ToString("N0", CultureInfo.InvariantCulture) + " entries."; }, TaskScheduler.FromCurrentSynchronizationContext());
    }
    void Prepare(string[] modes, bool all)
    {
        if (prepare != null || Running) return; if (Shaders.Fresh(App.Mode)) { playAfter = false; Warn("Play once first. The game's first start prepares the shaders itself, and from then on it can be done from here."); return; }
        var x = new Shaders(); prepare = x; Warn(null);
        x.Changed += () => Win.Dispatcher.BeginInvoke(new Action(() => { if (prepare != x) return; Status(); if (F<ScrollViewer>("PageShaders").IsVisible) ShadersPage(); }));
        x.Ended += wrong => Win.Dispatcher.BeginInvoke(new Action(() =>
        {
            prepare = null; bool go = playAfter; if (wrong != null) playAfter = false; Status(); if (F<ScrollViewer>("PageShaders").IsVisible) ShadersPage();
            if (wrong == "") return; if (wrong != null) { Warn(wrong); return; } if (go) Play(); else Toast("Shaders are ready.");
        }));
        x.Start(modes, all); Status(); if (F<ScrollViewer>("PageShaders").IsVisible) ShadersPage();
    }

    // ---- one button for all that Potato can put right ------------------------------
    class Fix { public string Name; public Action Do; public string Admin; }
    /// What is not as it should be on this PC and can be put right from here, in the order it is done.
    List<Fix> Fixes()
    {
        var l = new List<Fix>(); var c = Hardware.Best(); if (c == null) return l;
        if (Hardware.Mode(c) != App.Mode || GameSettings.Look() != "card" || App.Console != Hardware.Console(c)) l.Add(new Fix { Name = "Set the mode and all settings for " + Plain(c) + " (your own settings are kept, Undo on the Play page brings them back)", Do = Automatic });
        string exe = App.EngineExe(App.Mode); bool fast; using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) fast = k != null && (k.GetValue(exe) as string ?? "").Contains("GpuPreference=2");
        if (!fast && Hardware.Found.Count > 1) l.Add(new Fix { Name = "Let Windows always run the game on the fast graphics card", Do = () => { using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) k.SetValue(exe, "GpuPreference=2;"); } });
        const string key = @"HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers"; bool plan; using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers")) plan = k == null || k.GetValue("HwSchMode") == null || Convert.ToInt32(k.GetValue("HwSchMode")) == 2;
        if (!plan) l.Add(new Fix { Name = "Turn on hardware-accelerated GPU scheduling", Admin = "reg add " + key + " /v HwSchMode /t REG_DWORD /d 2 /f" });
        if (c.Gb < 7.2 && Hardware.DriverTime() < 8) l.Add(new Fix { Name = "Give the graphics driver 10 seconds before Windows resets it, against crashes in heavy scenes", Admin = "reg add " + key + " /v TdrDelay /t REG_DWORD /d 10 /f" });
        if (Parts.Missing() != null && parts == null) l.Add(new Fix { Name = "Get the missing upscaling files", Do = () => GetParts(false) });
        else if (File.Exists(App.GameExe) && !Shaders.Ready(App.Mode) && !Shaders.Fresh(App.Mode)) l.Add(new Fix { Name = "Prepare the shaders", Do = () => Prepare(App.Stores, false) });
        return l;
    }
    void FixCard(StackPanel host)
    {
        var l = Fixes(); var s = new StackPanel(); s.Children.Add(T(l.Count == 0 ? "Everything is set" : l.Count == 1 ? "1 thing can be better" : l.Count + " things can be better", "H2"));
        var n = T(l.Count == 0 ? "BIG DOLLAR found nothing it could put right. A yellow dot below is something only you or Windows can change." : string.Join("\n", l.Select(f => "\u2022  " + f.Name)), "Note"); n.Margin = new Thickness(0, 5, 0, l.Count == 0 ? 0 : 13); s.Children.Add(n);
        if (l.Count > 0) { var b = new Button { Name = "FixAll", Content = "Fix everything", Style = (Style)Application.Current.Resources["Primary"], HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = !Running && prepare == null && parts == null }; System.Windows.Automation.AutomationProperties.SetAutomationId(b, "FixAll"); b.Click += delegate { Try(FixAll); }; s.Children.Add(b); }
        var card = Card(s); card.Padding = new Thickness(20, 16, 20, 17); host.Children.Add(card);
    }
    void FixAll()
    {
        if (!Closed() || prepare != null || parts != null) return; var l = Fixes(); if (l.Count == 0) return; var admin = l.Where(f => f.Admin != null).ToList();
        if (!Ask("BIG DOLLAR does this now:\n\n" + string.Join("\n", l.Select(f => "- " + f.Name)) + (admin.Count == 0 ? "" : "\n\nWindows asks for administrator approval once. " + (admin.Count == 1 ? "That change counts" : "Those " + admin.Count + " changes count") + " after Windows has been restarted.") + "\n\nGo on?")) return;
        bool restart = false; string wrong = null; var last = l.Where(f => f.Do != null).Reverse().FirstOrDefault(f => f.Name.StartsWith("Get ") || f.Name.StartsWith("Prepare "));
        foreach (var f in l.Where(f => f.Do != null && f != last)) try { f.Do(); } catch (Exception e) { App.Log("ERROR fix: " + e); wrong = e.Message; }
        if (admin.Count > 0) try
        {
            using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + string.Join(" && ", admin.Select(f => f.Admin))) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) if (p != null) p.WaitForExit(20000);
            bool time = admin.Any(f => f.Admin.Contains("TdrDelay")); restart = !time || Hardware.DriverTime() == 10; if (time && restart) App.Put("potato", "driver_time", "1"); if (!restart) wrong = "Windows did not take the change.";
        }
        catch (System.ComponentModel.Win32Exception) { wrong = "Without the approval the Windows settings stay as they are."; }
        SystemPage(); Toast(wrong ?? (restart ? "Done. Restart Windows once, so everything counts." : "Done.")); if (last != null) last.Do();
    }

    void SystemPage()
    {
        var host = F<StackPanel>("Checks"); host.Children.Clear(); double ram, page; Native.Memory(out ram, out page); var c = Native.ReadCard(); var inv = CultureInfo.InvariantCulture;
        Action<string, string, bool, string, Action> add = (t, d, ok, b, f) => host.Children.Add(Line(t, d, ok ? "Sprout" : "Skin", b, f));
        var gpu = Hardware.Best(); FixCard(host);
        {
            var inv2 = CultureInfo.InvariantCulture; int cpuNow = Native.CpuPercent(); double rU, rT; int rP; Native.RamStatus(out rU, out rT, out rP);
            var parts2 = new List<string> { "RAM " + rU.ToString("0.0", inv2) + " / " + rT.ToString("0.0", inv2) + " GB (" + rP + "%)" };
            if (cpuNow >= 0) parts2.Insert(0, "CPU " + cpuNow + "%");
            if (c != null) parts2.Add("GPU " + (c.HasUtil ? c.GpuPct + "% · " : "") + c.Heat + "°C · " + c.Clock + " MHz · VRAM " + c.UsedGb.ToString("0.0", inv2) + " / " + c.TotalGb.ToString("0.0", inv2) + " GB" + (c.Slowed ? " (thermal/power limit)" : ""));
            else if (gpu != null && !gpu.Nvidia) parts2.Add("GPU live sensors require NVIDIA NVML (AMD/Intel metrics unavailable via NVML).");
            Head(host, "Live Telemetry & Smart Optimization");
            var smartBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var bPerf = Btn("Perf Monitor", () => OpenPerfMonitor(), true); bPerf.Margin = new Thickness(0, 0, 8, 0);
            var bLat = Btn("FIX LATENCY", () => OpenLatencyDoctor(), true); bLat.Margin = new Thickness(0, 0, 8, 0);
            var bRef = Btn("Refresh", () => SystemPage(), true);
            smartBtns.Children.Add(bPerf); smartBtns.Children.Add(bLat); smartBtns.Children.Add(bRef);
            host.Children.Add(Line("Real-time PC snapshot", string.Join("   ·   ", parts2), c == null || !c.Slowed && c.Heat < 88 ? "Sprout" : "Skin", smartBtns));
            var gdSys = StorageProbe.Probe(App.GameDir, "Game");
            var cdSys = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache");
            add("Storage drives", "Game: " + gdSys.Summary + "   ·   Cache: " + cdSys.Summary, gdSys.IsSsd && cdSys.DriveOk, null, null);
        }
        Head(host, "Graphics card");
        if (gpu == null) add("Graphics card", "Windows did not show a graphics card. Update its driver.", false, null, null);
        else { add(gpu.Name, Hardware.About(gpu), gpu.Gb >= 5.2 && gpu.RayTracing && gpu.MeshShaders, null, null); }
        if (c != null) { bool risky = c.Driver != null && c.Driver.StartsWith("621."); add("NVIDIA driver " + c.Driver, risky ? "Players report 616.92 and 617.42 as the most stable. Versions that start with 621 often crash or have frame generation problems." : "No known problem.", !risky, risky ? "NVIDIA's driver page" : null, () => OpenUrl(DriverPage)); }
        if (gpu != null && gpu.Amd)
        {
            string v = Hardware.AmdDriver(); if (v != null) add("AMD driver " + v, "If crashes began with a new driver, go back to the one before. BIG DOLLAR has no list of good and bad AMD versions yet.", true, "AMD's driver page", () => OpenUrl("https://www.amd.com/en/support/download/drivers.html"));
            bool safe = Radeon.Safe; add("Safer shaders for Radeon", (safe ? "On. " : "Off. ") + "They leave out a step that can make AMD's driver reset when the city loads (0x887A0005). It turns on by itself after such a crash. After a change the shaders are prepared again, once.", true, safe ? "Turn off" : "Turn on", () => { if (!Closed() || prepare != null) return; Radeon.Set(!safe); SystemPage(); Status(); });
        }
        Head(host, "Memory and drive"); add("Memory", ram.ToString("0", inv) + " GB of RAM.", ram > 15, null, null); add("Page file", page.ToString("0", inv) + " GB. The game wants 16 GB or more.", page >= 15, "Open Windows settings", () => Process.Start("SystemPropertiesPerformance.exe"));
        long free = Runner.FreeGb(App.Mode); add("Drive space", free + " GB free.", free >= 20, free >= 20 ? null : "Free up space", () => Process.Start("ms-settings:storagesense")); add("Free memory now", Native.FreeRam().ToString("0.0", inv) + " GB free. Using the most: " + Tools.Heavy() + ".", Native.FreeRam() >= 7, null, null); Head(host, "Files"); { bool there = File.Exists(App.GameExe); var gone = there ? GameFiles.Missing(false) : new List<string>(); var cut = there ? GameFiles.Short() : new List<string>(); add("Game files", !there ? "Not found. Choose the folder in Setup." : gone.Count > 0 ? "Missing: " + GameFiles.List(gone) + ". Copy the game again in full." : cut.Count > 0 ? "Smaller than they should be: " + GameFiles.List(cut) + ". The copy may not have finished." : "All game files are there.", there && gone.Count + cut.Count == 0, null, null); }
        { string e = App.Mode, home = App.EngineDir(e), run = App.RunDir(e); var miss = new[] { App.EngineExe(e), Path.Combine(run, @"D3D12\D3D12Core.dll"), App.ShaderDir(e) }.Where(f => !File.Exists(f) && !Directory.Exists(f)).Select(Path.GetFileName).ToList(); string ev = File.Exists(App.EngineExe(e)) ? (FileVersionInfo.GetVersionInfo(App.EngineExe(e)).FileVersion ?? "unknown") : "missing"; add("Engine files (larp.exe " + ev + ")", miss.Count == 0 ? "All files are there. BIG DOLLAR " + App.Version + " using Potato " + ev + " engine runtime." : "Missing: " + string.Join(", ", miss), miss.Count == 0, null, null); }
        { string miss = Parts.Missing(); add("Upscaling files", miss == null ? "All files for this card are there." : "Missing: " + miss + ".", miss == null, miss == null || parts != null ? null : "Get them", () => GetParts(false)); }
        var makers = FileMaker.All.Where(m => m.Here).ToList(); if (makers.Count > 0)
        {
            Head(host, "Graphics files of NVIDIA, AMD, Intel and others"); var due = makers.Where(m => m.Newer).ToList();
            host.Children.Add(Line(makersBusy != null ? makersBusy : "Updates", "From the makers' own pages on GitHub, checked before they are used. The version you have now is kept, so you can go back. Newer is not always better: if something looks wrong, go back.", null, makersBusy != null ? null : due.Count > 1 ? "Update all " + due.Count : "Check for updates", () => { if (due.Count > 1) GetMakers(due); else LookForMakers(true); }));
            foreach (var x in makers) { var m = x; add(m.Name, m.About, !m.Newer, makersBusy != null ? null : m.Newer ? "Update to " + m.Newest : m.Backup != null ? "Go back" : null, () => { if (m.Newer) GetMakers(new List<FileMaker> { m }); else if (Closed() && Ask("Go back to the version of " + m.Name + " from before the last update?")) Try(() => { m.Undo(); SystemPage(); Toast("The earlier version is back."); }); }); }
            if (Release.Wanted && !App.Quiet && makersBusy == null && makers.Any(m => !m.Looked)) LookForMakers(false);
        }
        Head(host, "Windows"); using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers")) { bool on = k != null && Convert.ToInt32(k.GetValue("HwSchMode", 0)) == 2; add("Hardware-accelerated GPU scheduling", on ? "On." : "Off. Frame generation works better with it on. Windows has to restart after a change.", on, on ? null : "Open Windows settings", () => Process.Start("ms-settings:display-advancedgraphics")); }
        bool pref; using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) pref = k != null && (k.GetValue(App.EngineExe(App.Mode)) as string ?? "").Contains("GpuPreference=2");
        add("Graphics card choice", pref ? "Windows always runs the game on the fast card." : "Windows decides which graphics card to use.", pref, pref ? null : "Always use the fast card", () => { using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) k.SetValue(App.EngineExe(App.Mode), "GpuPreference=2;"); SystemPage(); });
        int wait = Hardware.DriverTime(); bool ours = App.Get("potato", "driver_time", "") == "1" && wait == 10;
        bool boost = SmartBoost.Mode != "off"; add("Smart boost", (boost ? "On. " : "Off. ") + "While you play, the game goes before other programs, Windows runs at Best performance when plugged in, and known apps such as Discord, Spotify and game stores rest. Open browsers are asked to close, never forced, and stay closed. The rest is set back afterwards. The same switch is on the Play page.", true, boost ? "Turn off" : "Turn on", () => { F<CheckBox>("OptBoost").IsChecked = !boost; SystemPage(); });
        add("Time for the graphics driver", wait >= 8 ? "Windows gives the driver " + wait + " seconds before it resets it." : "Windows resets the driver when one piece of work takes over " + wait + " seconds. A small card can need longer in heavy scenes, and the reset closes the game (0x887A0005). 10 seconds can prevent that. Needs administrator approval and a restart of Windows.", true, ours ? "Back to 2 seconds" : wait >= 8 ? null : "Give it 10 seconds", () => Try(() =>
        {
            using (var p = Process.Start(new ProcessStartInfo("reg.exe", (ours ? "delete" : "add") + @" HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers /v TdrDelay " + (ours ? "" : "/t REG_DWORD /d 10 ") + "/f") { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden })) if (p != null) p.WaitForExit(15000);
            bool done = Hardware.DriverTime() == (ours ? 2 : 10); if (done) App.Put("potato", "driver_time", ours ? "" : "1"); SystemPage(); Toast(done ? "Changed. It counts after Windows has been restarted." : "Windows did not take the change.");
        }));
        if (c != null) add("NVIDIA shader memory", "Raising this can help when the game stops with a \"device lost\" error. Needs administrator approval.", true, "Set to 1 GB", () => Try(() => ShaderMemory()));
        // Single unified entry at bottom of SYSTEM section (no clutter on Play page!)
        Head(host, "UNIVERSAL GAME OPTIMIZER");
        var uniBtn = Btn("OPEN OPTIMIZER", () => OpenUniversalOptimizer(), true);
        uniBtn.Style = (Style)Application.Current.Resources["Primary"];
        uniBtn.Padding = new Thickness(20, 8, 20, 8);
        var uniCard = Line("UNIVERSAL GAME OPTIMIZER", "Complete GPU, graphics, shader and game performance optimization.", "Skin", uniBtn);
        uniCard.BorderBrush = B("Skin");
        host.Children.Add(uniCard);
    }
    string makersBusy;
    void MakersDone(string said) { makersBusy = null; if (F<DockPanel>("PageSystem").IsVisible) SystemPage(); if (said != null) Toast(said); }
    void LookForMakers(bool again)
    {
        if (makersBusy != null) return; makersBusy = "Looking for updates"; if (again) SystemPage(); var ask = FileMaker.All.Where(m => m.Here && (again || !m.Looked)).ToList();
        Task.Run(() => { foreach (var m in ask) m.Look(); }).ContinueWith(r => MakersDone(!again ? null : ask.Any(m => m.Newer) ? "Newer versions are out." : ask.Any(m => m.Wrong != null) ? "Some pages could not be read." : "Your graphics files are up to date."), TaskScheduler.FromCurrentSynchronizationContext());
    }
    void GetMakers(List<FileMaker> which)
    {
        if (!Closed() || makersBusy != null || which.Count == 0) return;
        if (!Ask("Update " + string.Join(", ", which.Select(m => m.Name + " to " + m.Newest + " (" + Files.Nice(m.Size) + ")")) + "?\n\nThe files come from their makers' pages on GitHub and every one is checked. Getting them means you accept the makers' licences. The versions you have now are kept, and Go back brings them back.")) return;
        makersBusy = "Updating"; SystemPage(); var bad = new List<string>(); int last = -1;
        Task.Run(() => { foreach (var m in which) try { var y = m; m.Get(x => { int p = (int)(x * 100); if (p == last) return; last = p; Win.Dispatcher.BeginInvoke(new Action(() => { if (makersBusy != null) { makersBusy = "Updating " + y.Name + ", " + p + "%"; if (p % 5 == 0 && F<DockPanel>("PageSystem").IsVisible) SystemPage(); } })); }); } catch (Exception e) { App.Log("ERROR graphics files " + m.Name + ": " + e); bad.Add(m.Name + ": " + e.Message); } })
            .ContinueWith(r => MakersDone(bad.Count > 0 ? "Not updated, the earlier files are still used. " + bad[0] : which.Count == 1 ? which[0].Name + " is updated." : which.Count + " are updated."), TaskScheduler.FromCurrentSynchronizationContext());
    }
    /// All graphics cards of this PC, to choose the one the game runs on.
    bool cardsShown;
    static string Plain(Card c) { return c.Name.Replace("(R)", "").Replace("(TM)", "").Replace("NVIDIA ", "").Replace("GeForce ", "").Replace("AMD ", "").Replace(" Laptop GPU", " Laptop"); }
    void Cards()
    {
        var box = F<ComboBox>("CardPick"); var all = Hardware.Found; string mine = App.Get("potato", "card", "");
        cardsShown = false; box.ItemsSource = new[] { "Automatic" + (Hardware.Auto == null ? "" : " (" + Plain(Hardware.Auto) + ")") }.Concat(all.Select(c => Plain(c) + (c.BuiltIn ? ", built-in" : ", " + Math.Round(c.Gb) + " GB") + (c.Key.EndsWith(")") && c.Key != c.Id ? c.Key.Substring(c.Id.Length) : "") + (c.Asked && !c.MeshShaders ? ", cannot run the game" : ""))).ToList();
        box.SelectedIndex = mine == "" ? 0 : all.FindIndex(c => c.Key == mine) + 1; box.IsEnabled = !Running;
        F<TextBlock>("CardNote").Text = all.Count == 0 ? "Windows did not show a graphics card" : (all.Count == 1 ? "1 card" : all.Count + " cards") + " found in this PC" + (mine != "" && all.All(c => c.Key != mine) ? ". The one you chose is gone, so BIG DOLLAR chooses" : ""); cardsShown = true;
    }
    void PickCard()
    {
        if (!cardsShown) return; int i = F<ComboBox>("CardPick").SelectedIndex; if (i < 0) return; if (!Closed() || prepare != null) { Cards(); return; }
        var was = Hardware.Best(); Hardware.Choose(i == 0 ? null : Hardware.Found[i - 1]); var now = Hardware.Best(); App.Log("graphics card: " + (i == 0 ? "automatic" : now.Key));
        if (now != null && (was == null || was.Key != now.Key)) { FitCard(now); App.Put("potato", "fitted_card", now.Id); if (Parts.Missing() != null) GetParts(false); }
        Cards(); Status(); if (now != null && now.Asked && !now.MeshShaders) Toast(Plain(now) + " cannot run the game. Pick another card or Automatic.");
    }

    /// The first start on a PC fits the card without a question; later, when the player may have settings of their own, it asks.
    void FitCard(Card c, bool first = false)
    {
        if (!Closed() || prepare != null || !first && !Ask("Set BIG DOLLAR to fit this PC?\n\nCard: " + c.Name + ", " + Hardware.Size(c) + " settings\nMode: " + App.Name(Hardware.Mode(c)) + "\n\nYour current settings are kept in a backup file.")) return;
        Hardware.Fit(c); ready = false; F<RadioButton>("Use" + App.Mode).IsChecked = true; ready = true; Status(); SystemPage(); Toast("BIG DOLLAR now fits " + c.Name + ".");
    }
    void Logs()
    {
        var host = F<StackPanel>("LogList"); host.Children.Clear();
        Task.Run(() => Session.List()).ContinueWith(r =>
        {
            host.Children.Clear();
            lastSessions = r.Result.Where(x => x.Fps.Count > 0).ToList();
            bool canCmp = lastSessions.Count >= 2;
            F<Border>("CompareBar").Visibility = canCmp ? Visibility.Visible : Visibility.Collapsed;
            if (canCmp)
            {
                var names = lastSessions.Select(x => x.Title).ToList();
                F<ComboBox>("CompareA").ItemsSource = names; F<ComboBox>("CompareB").ItemsSource = names;
                F<ComboBox>("CompareA").SelectedIndex = 0; F<ComboBox>("CompareB").SelectedIndex = 1;
                UpdateCompare();
            }
            if (r.Result.Count == 0) host.Children.Add(T("Nothing here yet. Play once and come back.", "Note"));
            foreach (var s in r.Result) { var x = s; host.Children.Add(Line(x.Title, x.Detail, null, "Open log", () => Process.Start(new ProcessStartInfo("notepad.exe", "\"" + x.Path + "\"") { UseShellExecute = false }))); }
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    void Setup()
    {
        var p = F<StackPanel>("SetupList"); p.Children.Clear(); Head(p, "Game");
        p.Children.Add(Line("Game folder", App.Shown(App.GameDir), File.Exists(App.GameExe) ? "Sprout" : "Beet", "Change", () => { var d = Folder("Choose the folder with game_scarlett_master.exe", App.GameDir); if (d == null) return; if (!File.Exists(Path.Combine(d, "game_scarlett_master.exe"))) { Toast("game_scarlett_master.exe is not in that folder."); return; } App.Put("potato", "game_folder", d); Setup(); Status(); }));
        Head(p, "Smart Game Optimization");
        {
            var pc = Optimizer.Detect();
            var gd = StorageProbe.Probe(App.GameDir, "Game");
            string curLabel = SmartProfiles.ActiveLabel();
            bool hasCur = !string.IsNullOrEmpty(SmartProfiles.CurrentProfileKey);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            btns.Children.Add(Btn("Smart Optimize", () => OpenOptimizer(false), true));
            var btnLat = Btn("FIX LATENCY", () => OpenLatencyDoctor(), true); btnLat.Margin = new Thickness(8, 0, 0, 0); btns.Children.Add(btnLat);
            if ((SmartProfiles.PreviousBackupDir ?? Optimizer.PreviousBackupDir) != null)
            {
                var btnRest = Btn("Restore previous", () => Try(RestorePreviousOptConfig), true);
                btnRest.Margin = new Thickness(8, 0, 0, 0);
                btns.Children.Add(btnRest);
            }
            p.Children.Add(Line("Optimization profile: " + curLabel, pc.GpuSummary + "  ·  " + pc.RamSummary + "  ·  " + pc.DisplaySummary + "  ·  " + gd.Summary, hasCur ? "Sprout" : "Skin", btns));
        }
        Head(p, "Memory"); Pick(p, "Memory for streaming", "3072 is the lowest that kept autosave, the phone and the map working on a 4 GB card. When the game runs out it gets more for a while by itself.", "fast", "stream_budget", new[] { "3072", "3584", "4096", "auto" }, new[] { "3072 MB", "3584 MB", "4096 MB", "Automatic" });
        Pick(p, "Video memory limit", "The most video memory the game may use. Automatic takes what Windows allows, which is best for most cards. Lower it when you record or stream at the same time.", "game", "card_limit", new[] { "auto", "2816", "3072", "4096", "5120", "6144", "7168", "8192", "10240", "12288" }, new[] { "Automatic", "2816 MB", "3072 MB", "4096 MB", "5120 MB", "6144 MB", "7168 MB", "8192 MB", "10240 MB", "12288 MB" });
        Head(p, "While playing"); Pick(p, "Save backups to keep", "One is made every time the game starts.", "potato", "save_backups", new[] { "3", "5", "10", "20" }, new[] { "3", "5", "10", "20" }, "5");
        Pick(p, "Keep the frame rate up", "When the game itself falls below this, far and small things, grass and passers-by are thinned until the scene is light again. What is near stays as it is, and so does every setting you changed yourself. Automatic uses the number that suits the mode.", "game", "keep_fps", new[] { "auto", "0", "15", "18", "22", "25", "30" }, new[] { "Automatic", "Off", "15 fps", "18 fps", "22 fps", "25 fps", "30 fps" });
        Pick(p, "60 Hz while playing", "Sets the main screen to 60 Hz during the game, which evens out low frame rates on a fast screen. BIG DOLLAR puts it back afterwards.", "game", "screen_60hz", new[] { "0", "1" }, new[] { "Off", "On" }, "0");
        Head(p, "Version, Updates & Discord");
        {
            string latestText = latestSeen != null ? latestSeen.Version : "—";
            string verInfo = "Installed Version: " + App.Version + "   ·   Latest Available: " + latestText + "   ·   Status: " + updateStatus;
            p.Children.Add(Line("BIG DOLLAR Automatic Updates", verInfo, update != null ? "Warn" : "Sprout", "Check for updates", () => LookForUpdate(true)));
        }
        p.Children.Add(Line("BIG DOLLAR Discord", "Join the official community for support, announcements, and guides.", "Skin", "JOIN BIG DOLLAR DISCORD", () => OpenDiscord(true)));
        {
            var inviteRow = new DockPanel(); var saveInvite = Btn("Save", delegate { }, true); saveInvite.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(saveInvite, Dock.Right);
            var box = new TextBox { Text = App.DiscordUrl, MinWidth = 340, VerticalAlignment = VerticalAlignment.Center };
            saveInvite.Click += delegate { string u = (box.Text ?? "").Trim(); if (!u.StartsWith("https://", StringComparison.OrdinalIgnoreCase) && !u.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) { Toast("Please enter a valid Discord invite URL starting with https://"); return; } App.Put("potato", "discord_invite", u); Toast("Discord invite URL saved to potato.ini."); Setup(); };
            inviteRow.Children.Add(saveInvite); inviteRow.Children.Add(box);
            p.Children.Add(Line("Discord invite URL", "Easily update the invite link opened by the Discord and Check Updates buttons.", null, inviteRow));
        }
        Pick(p, "Check for updates automatically", "Checks GitHub Releases (Dollar-official/DOLLAR-Launcher) and mod GitHub pages automatically when BIG DOLLAR opens and periodically every 6 hours.", "potato", "check_updates", new[] { "1", "0" }, new[] { "On", "Off" }, "1");
        p.Children.Add(Line("Desktop shortcuts", "Makes two: the launcher, and one that goes straight into the game.", null, "Create", () => Try(() => { Shortcut("BIG DOLLAR", "", "BIG DOLLAR launcher"); Shortcut("Play (BIG DOLLAR)", "--play", "Straight into the game"); Toast("Two shortcuts are on your desktop."); })));
        Head(p, "Configuration Safety & Restore Points");
        {
            var cfgIssues = ConfigSafety.Validate();
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var btnVal = Btn("Validate", () => { var iss = ConfigSafety.Validate(); Toast(iss.Count == 0 ? "Configuration validated — all values are safe." : iss.Count + " warning(s): " + iss[0]); }, true);
            var btnBak = Btn("Create restore point", () => Try(() => { ConfigSafety.CreateRestorePoint("manual"); Setup(); Toast("Configuration restore point created."); }), true); btnBak.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(btnVal); actions.Children.Add(btnBak);
            p.Children.Add(Line("Config validation & backup", cfgIssues.Count == 0 ? "potato.ini passed all safety checks. Restore points save potato.ini, controls.ini, settings.ini, and menu_style.ini." : string.Join(" ", cfgIssues), cfgIssues.Count == 0 ? "Sprout" : "Warn", actions));
            foreach (var dir in ConfigSafety.ListRestorePoints().Take(5))
            {
                string d = dir;
                p.Children.Add(Line("Restore point: " + Path.GetFileName(d), "Includes backed-up config files from this snapshot.", null, "Restore", () => { if (Closed() && Ask("Restore configuration from " + Path.GetFileName(d) + "? Your current files will be backed up first.")) Try(() => { ConfigSafety.Restore(d); Setup(); Status(); Toast("Configuration restored."); }); }));
            }
        }
        string engVer = File.Exists(App.EngineExe(App.Mode)) ? (FileVersionInfo.GetVersionInfo(App.EngineExe(App.Mode)).FileVersion ?? "unknown") : "missing";
        p.Children.Add(Line("About", "BIG DOLLAR " + App.Version + " — Made by Dollar • Made by Ubaid Bilal. Engine runtime: larp.exe " + engVer + " (Potato 5.0.9/5.0.10 engine core). Tuned for cards with 4 GB and tested on an RTX 3050 laptop. The engine is open source under the GPL-3.0 licence. Its authors and terms are in the licences folder, which has to stay with BIG DOLLAR if you share it. The width of the first-person view is from Native First Person by 0xAuro. The Mods tab can get Kerosene by ACDevkit and ViceHook by 0x000NULL, both under the MIT licence.", null, "Open licences", () => Open(Path.Combine(App.Root, "licences"))));
    }
    void Head(StackPanel p, string text) { var t = T(text, "H2"); t.FontSize = 17; t.Margin = new Thickness(4, p.Children.Count == 0 ? 0 : 14, 0, 8); p.Children.Add(t); }
    static void Shortcut(string name, string args, string about) { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic l = sh.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), name + ".lnk")); l.TargetPath = Path.Combine(App.Root, "BIG DOLLAR.exe"); l.Arguments = args; l.WorkingDirectory = App.Root; l.Description = about; l.Save(); }
    void Pick(StackPanel p, string title, string about, string sec, string key, string[] values, string[] texts, string other = "auto")
    {
        var c = new ComboBox { Width = 180, VerticalAlignment = VerticalAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(c, title); string now = App.Get(sec, key, other); var v = values.ToList(); var t = texts.ToList(); if (!v.Contains(now)) { v.Add(now); t.Add(now); }
        c.ItemsSource = t; c.SelectedIndex = v.IndexOf(now); c.SelectionChanged += delegate { if (c.SelectedIndex >= 0) Try(() => App.Put(sec, key, v[c.SelectedIndex])); }; p.Children.Add(Line(title, about, null, c));
    }
    string AdvSection { get { return F<RadioButton>("AdvMode").IsChecked == true ? App.Mode : "fast"; } }
    void Advanced()
    {
        string e = AdvSection; F<ComboBox>("AdvName").ItemsSource = Catalog.Options["fast"];
        F<ListBox>("AdvRows").ItemsSource = App.Config.Items(e).Where(kv => kv.Key.Contains("_") && kv.Key == kv.Key.ToUpperInvariant()).Select(kv => new Pair { Label = kv.Key, Value = kv.Value, Changed = x => Try(() => App.Put(e, kv.Key, x)), ResetCommand = new Do(() => { App.Put(e, kv.Key, null); Advanced(); }) }).ToList();
    }

    // ---- Smart Game Optimization v5.9.3 (Modules 1–6) -----------------------
    SmartProfileId smartSelected = SmartProfileId.Balanced;
    SmartProfileId smartRecommended = SmartProfileId.Balanced;
    bool smartAutoChosen, optFirstRun, optStartChecked;
    string smartRecReason = "";
    PcProfile optPc;
    StorageInfo optGameDisk, optCacheDisk;
    List<SmartPlan> smartPlans;
    LatencyReport lastLatency;
    DispatcherTimer perfTimer;

    void UpdateOptBadge()
    {
        F<Button>("OptBadge").Content = "Profile: " + SmartProfiles.ActiveLabel();
    }

    public void OpenOptimizer(bool firstRun, string reason = null)
    {
        if (!Closed() && !firstRun) return;
        optFirstRun = firstRun;
        optPc = Optimizer.Detect(true);
        optGameDisk = StorageProbe.Probe(App.GameDir, "Game", true);
        optCacheDisk = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache", true);
        smartPlans = SmartProfiles.BuildAllPlans(optPc, optGameDisk, optCacheDisk);
        smartRecommended = SmartProfiles.RecommendProfile(optPc, optGameDisk, out smartRecReason);
        if (reason == null) reason = firstRun ? Optimizer.PopupReason(optPc) : "manual";

        bool hwChanged = reason == "hardware_changed";
        bool corrupted = reason == "corrupted_profile" || reason == "missing_signature";

        F<TextBlock>("OptModalTitle").Text = hwChanged ? "Hardware Change Detected — v5.9.3"
            : corrupted ? "Review Optimization Settings — v5.9.3"
            : "Smart Game Optimization — v5.9.3";

        F<TextBlock>("OptModalSubtitle").Text = hwChanged
            ? "Your PC hardware changed — review AUTO MODE or pick a safe hardware-aware profile."
            : "Hardware-aware streaming, pop-in, road loading & frame-time profiles.";

        F<TextBlock>("OptTierPill").Text = optPc.Tier.ToUpperInvariant() + " TIER  ·  " + optPc.FormFactor.ToUpperInvariant();
        F<TextBlock>("OptCpu").Text = optPc.CpuSummary;
        F<TextBlock>("OptGpu").Text = optPc.GpuSummary;
        F<TextBlock>("OptRam").Text = optPc.RamSummary;
        F<TextBlock>("OptDisplay").Text = optPc.DisplaySummary;
        F<TextBlock>("OptStorage").Text = optGameDisk.Summary;

        var inv = CultureInfo.InvariantCulture;
        int cpuLive = Native.CpuPercent();
        var nv = Native.ReadCard();
        var sens = new List<string> { "CPU: " + (cpuLive >= 0 ? "[LIVE] " + cpuLive + "%" : "[UNAVAILABLE]") };
        sens.Add("RAM: [LIVE] " + optPc.RamLoadPct + "% used");
        if (nv != null)
            sens.Add("GPU: [LIVE] " + (nv.HasUtil ? nv.GpuPct + "% · " : "") + nv.Heat + "°C · " + nv.UsedGb.ToString("0.0", inv) + "/" + nv.TotalGb.ToString("0.0", inv) + " GB" + (nv.Slowed ? " (throttled)" : ""));
        else
            sens.Add("GPU/Temp/VRAM: [UNAVAILABLE — NVML not present]");
        F<TextBlock>("OptLiveSensors").Text = string.Join("   |   ", sens);

        F<TextBlock>("OptBottleneck").Text = "AUTO MODE recommends: " + SmartProfiles.TitleOf(smartRecommended) + "  —  " + smartRecReason;
        F<TextBlock>("OptHwNotes").Text = optPc.Notes.Count > 0 ? string.Join("  ·  ", optPc.Notes) : "";
        F<TextBlock>("OptHwNotes").Visibility = optPc.Notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        string curKey = SmartProfiles.CurrentProfileKey;
        bool hasCur = !string.IsNullOrEmpty(curKey);
        F<TextBlock>("OptActiveLabel").Text = hasCur ? "Active: " + SmartProfiles.ActiveLabel() : "Active: " + Optimizer.ShortTitleOf(Optimizer.CurrentProfileKey);
        F<Button>("OptSkip").Content = firstRun ? "Keep current settings" : "Cancel";
        bool hasBackup = (SmartProfiles.PreviousBackupDir ?? Optimizer.PreviousBackupDir) != null;
        F<Button>("OptRestorePrev").Visibility = hasBackup ? Visibility.Visible : Visibility.Collapsed;

        foreach (var pl in smartPlans)
        {
            F<TextBlock>("OptPrev_" + pl.Key).Text = pl.PreviewLine;
            var curBadge = F<Border>("OptCur_" + pl.Key);
            if (curBadge != null) curBadge.Visibility = hasCur && string.Equals(curKey, pl.Key, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
            var recBadge = F<Border>("OptRec_" + pl.Key);
            if (recBadge != null) recBadge.Visibility = pl.Id == smartRecommended ? Visibility.Visible : Visibility.Collapsed;
        }

        smartAutoChosen = !hasCur || SmartProfiles.IsAutoMode;
        smartSelected = hasCur ? SmartProfiles.ParseId(curKey) : smartRecommended;
        SetOptConfirmVisible(false);
        SelectOptProfile(smartSelected, smartAutoChosen);
        F<Grid>("OptModal").Visibility = Visibility.Visible;
        Win.Dispatcher.BeginInvoke(new Action(() => { F<Button>("OptApply").Focus(); }), DispatcherPriority.Input);
    }

    void SelectAutoMode()
    {
        SelectOptProfile(smartRecommended, true);
        Toast("AUTO MODE selected " + SmartProfiles.TitleOf(smartRecommended) + " for your detected hardware.");
    }

    void SelectOptProfile(SmartProfileId id, bool fromAuto)
    {
        smartSelected = id;
        smartAutoChosen = fromAuto;
        if (smartPlans == null) return;
        foreach (var pl in smartPlans)
        {
            var card = F<Border>("OptCard_" + pl.Key);
            bool on = pl.Id == id;
            card.BorderBrush = B(on ? "Skin" : "Line");
            card.BorderThickness = new Thickness(on ? 2 : 1);
            card.Background = B(on ? "Tint" : "PanelDown");
        }
        var sel = smartPlans.First(x => x.Id == id);
        F<TextBlock>("OptDetailTitle").Text = sel.Title + (fromAuto ? "  (AUTO MODE)" : "") + "  —  " + sel.Tagline;
        F<TextBlock>("OptDetailDesc").Text = sel.Description;
        F<TextBlock>("OptDetailBullets").Text = string.Join("\n", sel.Highlights.Select(h => "•  " + h));
        F<Button>("OptApply").Content = fromAuto ? "APPLY AUTO (" + sel.Title + ")" : "APPLY " + sel.Title;
        SetOptConfirmVisible(false);
    }

    void SetOptConfirmVisible(bool show)
    {
        F<DockPanel>("OptFooterNormal").Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        F<DockPanel>("OptFooterConfirm").Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    void ShowOptConfirm()
    {
        if (!Closed() || prepare != null) return;
        F<TextBlock>("OptConfirmText").Text = "Apply " + SmartProfiles.TitleOf(smartSelected) + (smartAutoChosen ? " (AUTO MODE)" : "") + "? Your current configuration will be backed up first.";
        SetOptConfirmVisible(true);
    }

    void ApplySelectedOptProfile()
    {
        if (!Closed() || prepare != null) return;
        var res = SmartProfiles.Apply(smartSelected, smartAutoChosen, optPc, optGameDisk, optCacheDisk);
        ready = false;
        var rb = F<RadioButton>("Use" + App.Mode);
        if (rb != null) rb.IsChecked = true;
        ready = true;
        F<Grid>("OptModal").Visibility = Visibility.Collapsed;
        SetOptConfirmVisible(false);
        UpdateOptBadge();
        Status();
        Refresh();
        if (F<ScrollViewer>("PageSetup").IsVisible) Setup();
        if (F<DockPanel>("PageSettings").IsVisible) Settings();
        string skipNote = res.SkippedKeys.Count > 0 ? " (" + res.SkippedKeys.Count + " unsupported skipped)" : "";
        Toast(res.ProfileTitle + " applied — " + res.AppliedGameKeys + " game + " + res.AppliedIniKeys + " launcher keys updated" + skipNote + ". Backup saved.");
    }

    void CloseOptimizer(bool dismissFirstRun)
    {
        if (dismissFirstRun) Optimizer.DismissFirstRun(optPc);
        F<Grid>("OptModal").Visibility = Visibility.Collapsed;
        SetOptConfirmVisible(false);
        UpdateOptBadge();
    }

    void RestorePreviousOptConfig()
    {
        if (!Closed() || prepare != null) return;
        if ((SmartProfiles.PreviousBackupDir ?? Optimizer.PreviousBackupDir) == null)
        {
            if (F<Grid>("LatencyModal").IsVisible) ShowLatResult("NO_CHANGE", "No previous backup found", "Apply a profile or safe fix first before restoring.");
            Toast("No previous optimization backup found.");
            return;
        }
        if (!Ask("Restore the configuration saved before the last Smart Optimization or Fix Latency change?\n\nYour current files will be backed up first.")) return;
        if (!SmartProfiles.RestorePrevious())
        {
            if (F<Grid>("LatencyModal").IsVisible) ShowLatResult("FAILED", "Restore failed", "Could not restore files from the previous backup folder.");
            Toast("Could not restore previous configuration.");
            return;
        }
        ready = false;
        var rb = F<RadioButton>("Use" + App.Mode);
        if (rb != null) rb.IsChecked = true;
        ready = true;
        F<Grid>("OptModal").Visibility = Visibility.Collapsed;
        SetOptConfirmVisible(false);
        UpdateOptBadge();
        Status();
        Refresh();
        if (F<ScrollViewer>("PageSetup").IsVisible) Setup();
        if (F<DockPanel>("PageSettings").IsVisible) Settings();
        if (F<Grid>("LatencyModal").IsVisible)
        {
            RefreshLatencyDoctor();
            ShowLatResult("SUCCESS", "Previous configuration restored", "Your settings were restored from the previous backup and diagnostics were refreshed.");
        }
        Toast("Previous configuration restored.");
    }

    // ---- Module 3: Dedicated FIX LATENCY modal -------------------------------
    bool latBusy;

    void HideLatResult() { F<Border>("LatResultBanner").Visibility = Visibility.Collapsed; }

    void ShowLatResult(string outcome, string title, string body)
    {
        string color = outcome == "SUCCESS" ? "Sprout" : outcome == "FAILED" ? "Beet" : "Warn";
        F<Border>("LatResultBanner").BorderBrush = B(color);
        F<Border>("LatResultBanner").Background = B(outcome == "FAILED" ? "BeetDark" : "Tint");
        F<TextBlock>("LatResultTitle").Foreground = B(color);
        F<TextBlock>("LatResultTitle").Text = title;
        F<TextBlock>("LatResultBody").Text = body;
        F<Border>("LatResultBanner").Visibility = Visibility.Visible;
    }

    public void OpenLatencyDoctor()
    {
        // Strictly separate from Performance Monitor & Smart Optimize modals
        ClosePerfMonitor();
        F<Grid>("OptModal").Visibility = Visibility.Collapsed;
        F<Border>("LatProgressBox").Visibility = Visibility.Collapsed;
        F<Border>("PcOptProgressBox").Visibility = Visibility.Collapsed;
        F<Border>("PcOptApprovalBox").Visibility = Visibility.Collapsed;
        F<Border>("PcOptReportBox").Visibility = Visibility.Collapsed;
        F<Button>("PcOptRestore").Visibility = PcOptimizer.HasBackup ? Visibility.Visible : Visibility.Collapsed;
        HideLatResult();
        F<Grid>("LatencyModal").Visibility = Visibility.Visible;
        RefreshLatencyDoctor();
    }

    // ---- One-Click OPTIMIZE MY PC (8-stage scan, approval, UAC, verify, report) ----
    PcOptPlan lastPcOptPlan;
    bool pcOptBusy;

    void SetPcOptStage(int stage, string label)
    {
        F<Border>("PcOptProgressBox").Visibility = Visibility.Visible;
        F<ProgressBar>("PcOptProgressBar").Value = stage;
        F<TextBlock>("PcOptStageText").Text = "Stage " + stage + "/8 — " + label;
        F<ScrollViewer>("LatScroll").ScrollToEnd();
    }

    async void StartOptimizePcScan()
    {
        if (pcOptBusy || latBusy) return;
        pcOptBusy = true;
        F<Button>("BtnOptimizePc").IsEnabled = false;
        F<Border>("PcOptApprovalBox").Visibility = Visibility.Collapsed;
        F<Border>("PcOptReportBox").Visibility = Visibility.Collapsed;
        SetPcOptStage(1, "Scanning PC hardware, memory & storage...");

        try
        {
            lastPcOptPlan = await Task.Run(() => PcOptimizer.Scan((st, msg) =>
            {
                Win.Dispatcher.BeginInvoke(new Action(() => SetPcOptStage(st, msg)));
            }));
        }
        catch (Exception ex)
        {
            pcOptBusy = false;
            F<Button>("BtnOptimizePc").IsEnabled = true;
            F<Border>("PcOptProgressBox").Visibility = Visibility.Collapsed;
            F<Border>("PcOptReportBox").BorderBrush = B("Beet");
            F<TextBlock>("PcOptReportTitle").Foreground = B("Beet");
            F<TextBlock>("PcOptReportTitle").Text = "✗ PC scan failed";
            F<TextBlock>("PcOptReportBody").Text = ex.Message;
            F<Border>("PcOptReportBox").Visibility = Visibility.Visible;
            return;
        }

        await Task.Delay(120);
        pcOptBusy = false;
        F<Button>("BtnOptimizePc").IsEnabled = true;
        F<Border>("PcOptProgressBox").Visibility = Visibility.Collapsed;

        var p = lastPcOptPlan;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Requirements detected: " + string.Join(" · ", p.RequirementsDetected.Take(4)));
        if (p.Bottlenecks.Count > 0) sb.AppendLine("Bottlenecks: " + string.Join(" · ", p.Bottlenecks));
        if (p.NonAdminActions.Count > 0)
            sb.AppendLine("\nSafe non-admin optimizations (" + p.NonAdminActions.Count + "):\n" + string.Join("\n", p.NonAdminActions.Select(a => "  • [USER] " + a.Title + " (" + a.CurrentValue + " → " + a.TargetValue + ")")));
        if (p.AdminActions.Count > 0)
            sb.AppendLine("\nRequires administrator permission via Windows UAC (" + p.AdminActions.Count + "):\n" + string.Join("\n", p.AdminActions.Select(a => "  • [ADMIN] " + a.Title + " (" + a.CurrentValue + " → " + a.TargetValue + ")")));
        if (p.AlreadyOptimal.Count > 0)
            sb.AppendLine("\nAlready optimal (" + p.AlreadyOptimal.Count + "): " + string.Join(" · ", p.AlreadyOptimal));
        if (p.ManualActions.Count > 0)
            sb.AppendLine("\nManual actions (not auto-changed, " + p.ManualActions.Count + "):\n" + string.Join("\n", p.ManualActions.Select(m => "  → " + m.Title + ": " + m.ManualHint)));
        if (p.TotalAutoCount == 0)
            sb.AppendLine("\nAll supported automatic PC optimizations are already applied. Review any manual actions above.");

        F<TextBlock>("PcOptApprovalTitle").Text = p.TotalAutoCount == 0 ? "Scan Complete — No Automatic Changes Needed" : "Review Planned PC Optimizations (" + p.NonAdminActions.Count + " non-admin, " + p.AdminActions.Count + " admin)";
        F<TextBlock>("PcOptApprovalBody").Text = sb.ToString().TrimEnd();
        F<Button>("PcOptApproveUserOnly").Visibility = p.NonAdminActions.Count > 0 && p.AdminActions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        F<Button>("PcOptApproveAll").IsEnabled = p.TotalAutoCount > 0;
        F<Button>("PcOptApproveAll").Content = p.AdminActions.Count > 0 ? "Apply All (Requests UAC)" : "Apply Safe Optimizations";
        F<Border>("PcOptApprovalBox").Visibility = Visibility.Visible;
        F<Button>("PcOptRestore").Visibility = PcOptimizer.HasBackup ? Visibility.Visible : Visibility.Collapsed;
    }

    async void ApplyOptimizePc(bool allowAdmin)
    {
        if (pcOptBusy || lastPcOptPlan == null) return;
        pcOptBusy = true;
        F<Border>("PcOptApprovalBox").Visibility = Visibility.Collapsed;
        F<Button>("BtnOptimizePc").IsEnabled = false;
        SetPcOptStage(5, allowAdmin && lastPcOptPlan.AdminActions.Count > 0 ? "Preparing & requesting UAC permission..." : "Applying non-admin optimizations...");
        await Task.Delay(100);

        PcOptResult res = null;
        try
        {
            res = await Task.Run(() => PcOptimizer.Apply(lastPcOptPlan, allowAdmin, (st, msg) =>
            {
                Win.Dispatcher.BeginInvoke(new Action(() => SetPcOptStage(st, msg)));
            }));
        }
        catch (Exception ex)
        {
            res = new PcOptResult { Outcome = "FAILED", Plan = lastPcOptPlan };
            res.Failed.Add("Unexpected error: " + ex.Message);
        }

        SetPcOptStage(8, "Generating final verification report...");
        await Task.Delay(150);
        pcOptBusy = false;
        F<Button>("BtnOptimizePc").IsEnabled = true;
        F<Border>("PcOptProgressBox").Visibility = Visibility.Collapsed;
        F<Button>("PcOptRestore").Visibility = PcOptimizer.HasBackup ? Visibility.Visible : Visibility.Collapsed;

        string color = res.Outcome == "SUCCESS" ? "Sprout" : res.Outcome == "FAILED" ? "Beet" : "Warn";
        F<Border>("PcOptReportBox").BorderBrush = B(color);
        F<TextBlock>("PcOptReportTitle").Foreground = B(color);
        F<TextBlock>("PcOptReportTitle").Text = res.Outcome == "SUCCESS" ? "✓ PC Optimization Complete — " + res.Applied.Count + " applied & verified"
                                                : res.Outcome == "PARTIAL" ? "⚠ Partial Optimization — " + res.Applied.Count + " applied, " + res.NeedsPermissionSkipped.Count + " need permission, " + res.Failed.Count + " failed"
                                                : res.Outcome == "FAILED" ? "✗ Optimization Failed"
                                                : "ℹ No Automatic Changes Made";

        var lines = new List<string>();
        if (res.Applied.Count > 0) lines.Add("Applied & verified (" + res.Applied.Count + "):\n" + string.Join("\n", res.Applied.Select(x => "  ✓ " + x)));
        if (res.NeedsPermissionSkipped.Count > 0) lines.Add("Requires permission / skipped (" + res.NeedsPermissionSkipped.Count + "):\n" + string.Join("\n", res.NeedsPermissionSkipped.Select(x => "  • " + x)));
        if (res.Failed.Count > 0) lines.Add("Failed (" + res.Failed.Count + "):\n" + string.Join("\n", res.Failed.Select(x => "  ✗ " + x)));
        if (res.Plan != null && res.Plan.AlreadyOptimal.Count > 0) lines.Add("Already optimal (" + res.Plan.AlreadyOptimal.Count + "): " + string.Join(" · ", res.Plan.AlreadyOptimal));
        if (res.Manual.Count > 0) lines.Add("Recommended manual actions (" + res.Manual.Count + "):\n" + string.Join("\n", res.Manual.Select(x => "  → " + x)));
        if (res.RebootNeeded) lines.Add("Note: Restart Windows once for TdrDelay change to take effect.");
        if (!string.IsNullOrEmpty(res.BackupFile)) lines.Add("Original settings saved in logs\\pc-opt-backup.json — use 'Restore Previous PC Settings' anytime.");
        F<TextBlock>("PcOptReportBody").Text = string.Join("\n\n", lines);
        F<Border>("PcOptReportBox").Visibility = Visibility.Visible;
        RefreshLatencyDoctor();
        Toast(F<TextBlock>("PcOptReportTitle").Text);
    }

    void RestorePcOptSettings()
    {
        if (!PcOptimizer.HasBackup) { Toast("No previous PC optimization backup found."); return; }
        if (!Ask("Restore the Windows/PC settings recorded before OPTIMIZE MY PC?\n\nIf power plan or TDR delay were changed, Windows may request UAC approval.")) return;
        string msg;
        bool ok = PcOptimizer.Restore(out msg);
        F<Button>("PcOptRestore").Visibility = PcOptimizer.HasBackup ? Visibility.Visible : Visibility.Collapsed;
        F<Border>("PcOptReportBox").BorderBrush = B(ok ? "Sprout" : "Beet");
        F<TextBlock>("PcOptReportTitle").Foreground = B(ok ? "Sprout" : "Beet");
        F<TextBlock>("PcOptReportTitle").Text = ok ? "✓ Previous PC settings restored" : "✗ Restore failed";
        F<TextBlock>("PcOptReportBody").Text = msg;
        F<Border>("PcOptReportBox").Visibility = Visibility.Visible;
        RefreshLatencyDoctor();
        Toast(msg);
    }

    void RefreshLatencyDoctor()
    {
        var pc = Optimizer.Detect(true);
        var gd = StorageProbe.Probe(App.GameDir, "Game", true);
        var cd = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache", true);
        lastLatency = LatencyDoctor.Diagnose(pc, gd, cd, Shaders.Ready(App.Mode), Shaders.Fresh(App.Mode));

        F<TextBlock>("LatSubtitle").Text = "Diagnosis: " + lastLatency.IssueCount + " issue(s) · " + lastLatency.SafeFixCount + " auto-fix(es) pending · " + lastLatency.ManualOnlyNotes.Count + " manual action(s).";
        var host = F<System.Windows.Controls.Primitives.UniformGrid>("LatItems"); host.Children.Clear();
        foreach (var it in lastLatency.Items)
        {
            string dot = it.Status == "CRITICAL" ? "Beet" : it.Status == "WARN" ? "Warn" : it.Status == "OK" ? "Sprout" : "Muted";
            string kindColor = it.FixKind == "AUTO-FIX" ? "Sprout" : it.FixKind == "MANUAL" ? "Warn" : "Muted";
            var badge = new Border { Background = B(it.Status == "CRITICAL" ? "BeetDark" : "Tint"), BorderBrush = B(kindColor == "Muted" ? (dot == "Muted" ? "Line" : dot) : kindColor), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), Padding = new Thickness(7, 2, 7, 2), VerticalAlignment = VerticalAlignment.Top };
            string pillText = it.FixKind == "AUTO-FIX" || it.FixKind == "MANUAL" || it.FixKind == "ALREADY SET" ? it.Status + " · " + it.FixKind : it.Status;
            badge.Child = new TextBlock { Text = pillText, FontFamily = (FontFamily)Application.Current.Resources["Head"], FontSize = 9, Foreground = B(dot == "Muted" && kindColor == "Muted" ? "Muted" : "Text") };
            var headRow = new DockPanel();
            DockPanel.SetDock(badge, Dock.Right);
            headRow.Children.Add(badge);
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = B(dot), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            titleRow.Children.Add(new TextBlock { Text = it.Category, FontSize = 13.5, FontFamily = (FontFamily)Application.Current.Resources["Head"], Foreground = B("Text"), VerticalAlignment = VerticalAlignment.Center });
            headRow.Children.Add(titleRow);
            var body = new StackPanel();
            body.Children.Add(headRow);
            body.Children.Add(new TextBlock { Text = it.Headline, FontSize = 11.2, Foreground = B("SkinBright"), Margin = new Thickness(0, 3, 0, 2), TextWrapping = TextWrapping.Wrap });
            var det = T(it.Detail, "Note"); det.FontSize = 10.7; body.Children.Add(det);
            if (!string.IsNullOrEmpty(it.Action)) { var act = new TextBlock { Text = "→ " + it.Action, FontSize = 10.7, Foreground = B(it.FixKind == "MANUAL" ? "Warn" : "Text"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap }; body.Children.Add(act); }
            var card = Card(body);
            card.Padding = new Thickness(12, 6, 12, 6);
            card.Margin = new Thickness(4, 0, 4, 5);
            host.Children.Add(card);
        }

        if (lastLatency.SafeFixCount == 0)
        {
            string msg = lastLatency.AlreadySetNotes.Count > 0
                ? "All safe automatic fixes are already applied (" + lastLatency.AlreadySetNotes.Count + " checked). "
                : "No automatic configuration changes are pending. ";
            if (lastLatency.ManualOnlyNotes.Count > 0)
                msg += "Manual action(s) remaining: " + string.Join("  ·  ", lastLatency.ManualOnlyNotes);
            F<TextBlock>("LatFixPreview").Text = msg;
            F<Button>("LatApply").Content = lastLatency.AlreadySetNotes.Count > 0 ? "ALL SAFE FIXES APPLIED" : "NO AUTO FIXES NEEDED";
            F<Button>("LatApply").IsEnabled = false;
        }
        else
        {
            var fixes = lastLatency.PendingFixes.Select(f => f.Key + ": " + f.OldValue + " → " + f.NewValue).ToList();
            string msg = "Will back up your config first, then apply " + fixes.Count + " fix(es): " + string.Join("  ·  ", fixes);
            if (lastLatency.ManualOnlyNotes.Count > 0)
                msg += "\nManual-only (not auto-changed): " + string.Join("  ·  ", lastLatency.ManualOnlyNotes);
            F<TextBlock>("LatFixPreview").Text = msg;
            F<Button>("LatApply").Content = "APPLY SAFE FIX (" + fixes.Count + ")";
            F<Button>("LatApply").IsEnabled = !Running && !latBusy;
        }
        F<Button>("LatRestore").Visibility = (SmartProfiles.PreviousBackupDir ?? Optimizer.PreviousBackupDir) != null ? Visibility.Visible : Visibility.Collapsed;
    }

    async void ApplyLatencyFixes()
    {
        if (latBusy) return;
        if (!Closed()) { ShowLatResult("FAILED", "Cannot apply while game is running", "Close the game before applying latency fixes."); return; }
        if (prepare != null) { ShowLatResult("FAILED", "Shaders are preparing", "Wait until shader preparation finishes before applying fixes."); return; }
        if (lastLatency == null || lastLatency.SafeFixCount == 0)
        {
            ShowLatResult("NO_CHANGE", "No automatic fixes to apply", "All supported safe fixes are already applied. Review any yellow MANUAL items above for steps you can take yourself.");
            return;
        }

        latBusy = true;
        F<Button>("LatApply").IsEnabled = false;
        F<Button>("LatRescan").IsEnabled = false;
        F<Button>("LatRestore").IsEnabled = false;
        HideLatResult();
        F<Border>("LatProgressBox").Visibility = Visibility.Visible;
        F<ProgressBar>("LatProgressBar").Value = 5;
        F<TextBlock>("LatProgressText").Text = "Preparing safe fixes...";
        await Task.Delay(120);

        LatencyApplyResult res = null;
        try
        {
            res = await Task.Run(() => LatencyDoctor.ApplySafeFixes(lastLatency, (step, total, label) =>
            {
                Win.Dispatcher.BeginInvoke(new Action(() =>
                {
                    F<ProgressBar>("LatProgressBar").Value = Math.Min(100, (double)step / Math.Max(1, total) * 100.0);
                    F<TextBlock>("LatProgressText").Text = "[" + step + "/" + total + "] " + label;
                }));
            }));
        }
        catch (Exception ex)
        {
            res = new LatencyApplyResult { Outcome = "FAILED" };
            res.Failed.Add("Unexpected error: " + ex.Message);
            App.Log("ERROR apply latency: " + ex);
        }

        F<ProgressBar>("LatProgressBar").Value = 100;
        F<TextBlock>("LatProgressText").Text = "Re-scanning diagnostics...";
        await Task.Delay(180);

        latBusy = false;
        F<Border>("LatProgressBox").Visibility = Visibility.Collapsed;
        F<Button>("LatRescan").IsEnabled = true;
        F<Button>("LatRestore").IsEnabled = true;

        UpdateOptBadge();
        Status();
        Refresh();
        if (F<DockPanel>("PageSettings").IsVisible) Settings();
        RefreshLatencyDoctor();

        var lines = new List<string>();
        if (res.Applied.Count > 0) lines.Add("Applied (" + res.Applied.Count + "): " + string.Join(" · ", res.Applied));
        if (res.Failed.Count > 0) lines.Add("Failed (" + res.Failed.Count + "): " + string.Join(" · ", res.Failed));
        if (res.ManualOnly.Count > 0) lines.Add("Cannot auto-fix (" + res.ManualOnly.Count + " manual): " + string.Join(" · ", res.ManualOnly));
        if (!string.IsNullOrEmpty(res.BackupDir)) lines.Add("Backup saved: " + Path.GetFileName(res.BackupDir) + " (use Restore Previous Settings anytime).");

        string title = res.Outcome == "SUCCESS" ? "✓ Applied " + res.Applied.Count + " safe fix(es) successfully"
                     : res.Outcome == "PARTIAL" ? "⚠ Partial success — " + res.Applied.Count + " applied, " + res.Failed.Count + " failed"
                     : res.Outcome == "FAILED" ? "✗ Fix failed — review details below"
                     : "ℹ No changes made — all safe fixes were already applied";
        ShowLatResult(res.Outcome, title, string.Join("\n", lines));
        Toast(title);
    }

    // ---- Module 5: Performance Monitor modal (strictly separate!) ------------
    public void OpenPerfMonitor()
    {
        // Strictly separate from FIX LATENCY & Smart Optimize modals
        F<Grid>("LatencyModal").Visibility = Visibility.Collapsed;
        F<Grid>("OptModal").Visibility = Visibility.Collapsed;
        F<Grid>("PerfModal").Visibility = Visibility.Visible;
        RefreshPerfMonitor();
        if (perfTimer == null)
        {
            perfTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            perfTimer.Tick += delegate { if (F<Grid>("PerfModal").IsVisible) RefreshPerfMonitor(); };
        }
        perfTimer.Start();
    }

    void ClosePerfMonitor()
    {
        if (perfTimer != null) perfTimer.Stop();
        F<Grid>("PerfModal").Visibility = Visibility.Collapsed;
    }

    void RefreshPerfMonitor()
    {
        var inv = CultureInfo.InvariantCulture;
        var gd = StorageProbe.Probe(App.GameDir, "Game");
        var cd = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache");
        var snap = PerfMonitor.Capture(Game, gd, cd);

        F<TextBlock>("PerfFpsTag").Text = "LIVE / AVG FPS [" + snap.FpsSource + "]";
        F<TextBlock>("PerfFrameTag").Text = "FRAME TIME & 1% LOW [" + snap.FpsSource + "]";
        if (snap.FpsSource == "UNAVAILABLE")
        {
            F<TextBlock>("PerfFpsVal").Text = "N/A";
            F<TextBlock>("PerfFpsSub").Text = "No game session log yet. Launch the game to measure real FPS.";
            F<TextBlock>("PerfFrameVal").Text = "N/A";
            F<TextBlock>("PerfFrameSub").Text = "1% low & frame time appear once gameplay samples are recorded.";
        }
        else
        {
            F<TextBlock>("PerfFpsVal").Text = snap.AvgFps.ToString("0.0", inv) + " FPS";
            F<TextBlock>("PerfFpsSub").Text = (snap.FpsSource == "LIVE" ? "Live session average" : "Last recorded session average") + " (excludes FG)";
            F<TextBlock>("PerfFrameVal").Text = snap.AvgMs.ToString("0.0", inv) + " ms";
            F<TextBlock>("PerfFrameSub").Text = "1% low: " + snap.Low1Fps.ToString("0.0", inv) + " FPS · Longest spike: " + snap.LongestSpikeMs.ToString("0", inv) + " ms";
        }

        F<TextBlock>("PerfCpuTag").Text = snap.CpuPct >= 0 ? "CPU USAGE [LIVE] · TEMP [UNAVAILABLE]" : "CPU USAGE & TEMP [UNAVAILABLE]";
        F<TextBlock>("PerfCpuVal").Text = snap.CpuPct >= 0 ? snap.CpuPct + "%" : "N/A";
        F<TextBlock>("PerfCpuSub").Text = Environment.ProcessorCount + " threads · CPU Temp: Unavailable (no WMI/MSR sensor)";

        if (snap.HasGpuSensors)
        {
            F<TextBlock>("PerfGpuTag").Text = "GPU USAGE & TEMP [LIVE]";
            F<TextBlock>("PerfGpuVal").Text = (snap.HasGpuUtil ? snap.GpuPct + "%" : "—") + (snap.GpuTemp > 0 ? " · " + snap.GpuTemp + "°C" : "");
            F<TextBlock>("PerfGpuSub").Text = snap.GpuClock + " MHz" + (snap.GpuSlowed ? " · Thermal/power limit ACTIVE" : " · NVIDIA NVML");
            F<TextBlock>("PerfVramTag").Text = "VRAM USAGE [LIVE]";
            F<TextBlock>("PerfVramVal").Text = snap.VramUsedGb.ToString("0.0", inv) + " / " + snap.VramTotalGb.ToString("0.0", inv) + " GB";
            double vp = snap.VramTotalGb > 0 ? (snap.VramUsedGb / snap.VramTotalGb * 100.0) : 0;
            F<TextBlock>("PerfVramSub").Text = vp.ToString("0", inv) + "% allocated · Stream budget: " + App.Get("fast", "stream_budget", "auto");
        }
        else
        {
            F<TextBlock>("PerfGpuTag").Text = "GPU USAGE & TEMP [UNAVAILABLE]";
            F<TextBlock>("PerfGpuVal").Text = "N/A";
            F<TextBlock>("PerfGpuSub").Text = "NVIDIA NVML sensor unavailable on this GPU/driver.";
            F<TextBlock>("PerfVramTag").Text = "VRAM USAGE [UNAVAILABLE]";
            F<TextBlock>("PerfVramVal").Text = "N/A";
            F<TextBlock>("PerfVramSub").Text = "Live VRAM reading requires NVIDIA NVML.";
        }

        F<TextBlock>("PerfRamVal").Text = snap.RamUsedGb.ToString("0.0", inv) + " / " + snap.RamTotalGb.ToString("0.0", inv) + " GB";
        F<TextBlock>("PerfRamSub").Text = snap.RamPct + "% used · " + snap.RamFreeGb.ToString("0.0", inv) + " GB free";

        F<TextBlock>("PerfStutterTag").Text = "STUTTERS, SPIKES & STREAMING [" + snap.FpsSource + "]";
        F<TextBlock>("PerfStutterVal").Text = snap.FpsSource == "UNAVAILABLE" ? "No frame-spike data yet · " + snap.RefusalCount + " streaming refusal(s)" : snap.Stutters50ms + " spike(s) ≥50ms · " + snap.Stutters100ms + " severe ≥100ms";
        F<TextBlock>("PerfStutterSub").Text = "Streaming memory refusals: " + snap.RefusalCount + " · Shaders remaining: " + snap.ShadersLeft + " · Drive: " + gd.Summary;

        F<TextBlock>("PerfTopApps").Text = MemoryAdvisor.TopAppsSummary(5);
        F<TextBlock>("PerfWarnings").Text = snap.Warnings.Count == 0
            ? "✓ No active memory, VRAM, thermal, or streaming warnings detected."
            : string.Join("\n", snap.Warnings.Select(w => "⚠  " + w));
    }

    // ---- UNIVERSAL GAME OPTIMIZER (One unified modal launched from SYSTEM) ----
    UniReport lastUniReport;
    bool uniBusy;

    public void OpenUniversalOptimizer()
    {
        ClosePerfMonitor();
        F<Grid>("LatencyModal").Visibility = Visibility.Collapsed;
        F<Grid>("OptModal").Visibility = Visibility.Collapsed;
        F<Border>("UniBoostBox").Visibility = Visibility.Collapsed;
        F<Border>("UniExtremeWarnBox").Visibility = Visibility.Collapsed;
        F<Border>("UniReportBox").Visibility = Visibility.Collapsed;
        F<Button>("UniRestore").IsEnabled = UniversalOptimizer.HasBackup;
        F<Grid>("UniversalModal").Visibility = Visibility.Visible;
        RunUniversalScan();
    }

    void SetUniProgress(int pct, string msg)
    {
        F<Border>("UniProgressBox").Visibility = Visibility.Visible;
        F<ProgressBar>("UniProgressBar").Value = Math.Max(0, Math.Min(100, pct));
        F<TextBlock>("UniProgressText").Text = msg;
    }

    async void RunUniversalScan(HashSet<string> fixedIds = null)
    {
        if (uniBusy) return;
        uniBusy = true;
        F<Button>("UniScan").IsEnabled = false;
        F<Button>("UniApply").IsEnabled = false;
        F<Button>("UniAutoBoost").IsEnabled = false;
        SetUniProgress(10, "Scanning PC hardware, GPU, VRAM & CPU...");
        await Task.Delay(80);

        try
        {
            lastUniReport = await Task.Run(() => UniversalOptimizer.Scan((pct, msg) =>
            {
                Win.Dispatcher.BeginInvoke(new Action(() => SetUniProgress(pct, msg)));
            }));
        }
        catch (Exception ex)
        {
            uniBusy = false;
            F<Border>("UniProgressBox").Visibility = Visibility.Collapsed;
            F<Button>("UniScan").IsEnabled = true;
            ShowUniReport("FAILED", "✗ Scan failed", ex.Message);
            return;
        }

        await Task.Delay(100);
        uniBusy = false;
        F<Border>("UniProgressBox").Visibility = Visibility.Collapsed;
        F<Button>("UniScan").IsEnabled = true;
        F<Button>("UniAutoBoost").IsEnabled = true;
        F<Button>("UniRestore").IsEnabled = UniversalOptimizer.HasBackup;

        RenderUniversalSections(fixedIds);
        int recCount = lastUniReport.Recommended.Count;
        F<Button>("UniApply").IsEnabled = recCount > 0 && !Running;
        F<Button>("UniApply").Content = recCount > 0 ? "APPLY RECOMMENDED OPTIMIZATION (" + recCount + ")" : "RECOMMENDED ALREADY APPLIED";
        F<TextBlock>("UniPlanLine").Text = "Scan complete — " + recCount + " recommended change(s) · Smart Boost: " + lastUniReport.SmartBoostActions.Count + " · Extreme Boost: " + lastUniReport.ExtremeBoostActions.Count + " supported action(s) · " + lastUniReport.ManualNotes.Count + " manual note(s).";
        int extExtra = lastUniReport.ExtremeBoostActions.Count(a => a.ExtremeOnly);
        F<TextBlock>("UniSmartDesc").Text = lastUniReport.SmartBoostActions.Count > 0
            ? "Safe hardware-aware tuning (" + lastUniReport.SmartBoostActions.Count + " action(s)): GPU preference, Game Mode, async residency, present queue, Reflex & bottleneck relief."
            : (lastUniReport.HasPerformanceProblem
                ? "All safe toggles already set — YET bottlenecks remain (" + string.Join(", ", lastUniReport.SmartBottlenecks.Take(2)) + "). Consider EXTREME BOOST."
                : "All safe hardware-aware settings are already enabled.");
        F<TextBlock>("UniExtremeDesc").Text = !string.IsNullOrEmpty(lastUniReport.ExtremeUnavailableReason)
            ? lastUniReport.ExtremeUnavailableReason
            : "Deeper supported tuning (" + lastUniReport.ExtremeBoostActions.Count + " action(s), +" + extExtra + " beyond SMART BOOST): extreme VRAM/UI/AF/crowd/shadow/LOD tuning & optional UAC power/TDR. No overclocking.";
    }

    void RenderUniversalSections(HashSet<string> fixedIds)
    {
        var host = F<System.Windows.Controls.Primitives.UniformGrid>("UniSections");
        host.Children.Clear();
        if (lastUniReport == null) return;
        foreach (var sec in lastUniReport.Sections)
        {
            string st = (fixedIds != null && fixedIds.Contains(sec.Id)) ? "FIXED" : sec.Status;
            string color = st == "HEALTHY" || st == "FIXED" ? "Sprout" : st == "WARNING" ? "Beet" : st == "NEEDS OPTIMIZATION" ? "Warn" : "Muted";
            var badge = new Border { Background = B(st == "WARNING" ? "BeetDark" : "Tint"), BorderBrush = B(color), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), Padding = new Thickness(7, 2, 7, 2), VerticalAlignment = VerticalAlignment.Top };
            badge.Child = new TextBlock { Text = st, FontFamily = (FontFamily)Application.Current.Resources["Head"], FontSize = 9, Foreground = B(color == "Muted" ? "Muted" : "Text") };
            var head = new DockPanel();
            DockPanel.SetDock(badge, Dock.Right);
            head.Children.Add(badge);
            var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = B(color), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            title.Children.Add(new TextBlock { Text = sec.Title, FontSize = 13.5, FontFamily = (FontFamily)Application.Current.Resources["Head"], Foreground = B("Text"), VerticalAlignment = VerticalAlignment.Center });
            head.Children.Add(title);
            var body = new StackPanel();
            body.Children.Add(head);
            body.Children.Add(new TextBlock { Text = sec.Headline, FontSize = 11.2, Foreground = B("SkinBright"), Margin = new Thickness(0, 4, 0, 2), TextWrapping = TextWrapping.Wrap });
            var det = T(sec.Detail, "Note"); det.FontSize = 10.6; body.Children.Add(det);
            if (!string.IsNullOrEmpty(sec.ActionNote)) { var act = new TextBlock { Text = "→ " + sec.ActionNote, FontSize = 10.6, Foreground = B(st == "WARNING" || st == "NEEDS OPTIMIZATION" ? "Warn" : "Text"), Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap }; body.Children.Add(act); }
            var card = Card(body);
            card.Padding = new Thickness(13, 8, 13, 8);
            card.Margin = new Thickness(4, 0, 4, 7);
            host.Children.Add(card);
        }
    }

    void ShowUniReport(string outcome, string title, string body)
    {
        string color = outcome == "SUCCESS" ? "Sprout" : outcome == "FAILED" ? "Beet" : "Warn";
        F<Border>("UniReportBox").BorderBrush = B(color);
        F<Border>("UniReportBox").Background = B(outcome == "FAILED" ? "BeetDark" : "Tint");
        F<TextBlock>("UniReportTitle").Foreground = B(color);
        F<TextBlock>("UniReportTitle").Text = title;
        F<TextBlock>("UniReportBody").Text = body;
        F<Border>("UniReportBox").Visibility = Visibility.Visible;
        F<ScrollViewer>("UniScroll").ScrollToTop();
    }

    void ToggleUniversalBoost()
    {
        var box = F<Border>("UniBoostBox");
        bool show = box.Visibility != Visibility.Visible;
        box.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        F<Border>("UniExtremeWarnBox").Visibility = Visibility.Collapsed;
        if (show) F<ScrollViewer>("UniScroll").ScrollToEnd();
    }

    void ShowExtremeWarning()
    {
        F<TextBlock>("UniExtremeWarnText").Text = UniversalOptimizer.ExtremeWarning;
        F<Border>("UniExtremeWarnBox").Visibility = Visibility.Visible;
        F<ScrollViewer>("UniScroll").ScrollToEnd();
    }

    void ApplyUniversalRecommended()
    {
        if (lastUniReport == null) return;
        ExecuteUniversalApply(lastUniReport.Recommended, "Recommended Optimization", false);
    }

    void ApplyUniversalBoost(bool extreme)
    {
        if (lastUniReport == null) return;
        var list = extreme ? lastUniReport.ExtremeBoostActions : lastUniReport.SmartBoostActions;
        bool hasAdmin = list.Any(a => a.NeedsAdmin);
        bool allowAdmin = false;
        if (hasAdmin)
            allowAdmin = Ask("EXTREME BOOST includes administrator-only Windows changes:\n\n" + string.Join("\n", list.Where(a => a.NeedsAdmin).Select(a => "• " + a.Key + ": " + a.OldValue + " → " + a.NewValue)) + "\n\nRequest standard Windows UAC approval? (Choosing No applies only safe non-admin optimizations.)");
        F<Border>("UniBoostBox").Visibility = Visibility.Collapsed;
        ExecuteUniversalApply(list, extreme ? "EXTREME BOOST" : "SMART BOOST", allowAdmin);
    }

    async void ExecuteUniversalApply(List<UniAction> actions, string label, bool allowAdmin)
    {
        if (uniBusy) return;
        if (!Closed()) { ShowUniReport("FAILED", "✗ Close the game first", "Changes cannot be applied while the game is running."); return; }
        if (prepare != null) { ShowUniReport("FAILED", "✗ Shaders are preparing", "Wait until shader preparation completes."); return; }
        if (actions == null || actions.Count == 0)
        {
            ShowUniReport("NO_CHANGE", "ℹ No changes needed — " + label, "All supported settings for this mode are already optimized on this PC.");
            return;
        }

        uniBusy = true;
        F<Button>("UniApply").IsEnabled = false;
        F<Button>("UniScan").IsEnabled = false;
        F<Button>("UniAutoBoost").IsEnabled = false;
        SetUniProgress(10, "Applying " + label + "...");
        await Task.Delay(90);

        UniApplyResult res = null;
        try
        {
            res = await Task.Run(() => UniversalOptimizer.Apply(lastUniReport, actions, label, allowAdmin, (pct, msg) =>
            {
                Win.Dispatcher.BeginInvoke(new Action(() => SetUniProgress(pct, msg)));
            }));
        }
        catch (Exception ex)
        {
            res = new UniApplyResult { Outcome = "FAILED", ModeLabel = label };
            res.Failed.Add("Unexpected error: " + ex.Message);
        }

        uniBusy = false;
        F<Border>("UniProgressBox").Visibility = Visibility.Collapsed;
        F<Button>("UniScan").IsEnabled = true;
        F<Button>("UniAutoBoost").IsEnabled = true;
        F<Button>("UniRestore").IsEnabled = UniversalOptimizer.HasBackup;

        UpdateOptBadge();
        Status();
        Refresh();
        if (F<DockPanel>("PageSettings").IsVisible) Settings();

        var lines = new List<string>();
        if (res.Applied.Count > 0) lines.Add("Applied & verified (" + res.Applied.Count + "): " + string.Join(" · ", res.Applied));
        if (res.NeedsPermission.Count > 0) lines.Add("Needs admin permission / declined (" + res.NeedsPermission.Count + "): " + string.Join(" · ", res.NeedsPermission));
        if (res.Skipped.Count > 0) lines.Add("Skipped (" + res.Skipped.Count + "): " + string.Join(" · ", res.Skipped));
        if (res.Failed.Count > 0) lines.Add("Failed (" + res.Failed.Count + "): " + string.Join(" · ", res.Failed));
        if (res.Manual.Count > 0) lines.Add("Manual recommendations: " + string.Join(" · ", res.Manual));
        if (res.RemainingWarnings.Count > 0) lines.Add("Remaining warnings: " + string.Join(" · ", res.RemainingWarnings));
        if (res.RebootNeeded) lines.Add("Restart Windows once for TdrDelay change to take effect.");
        if (!string.IsNullOrEmpty(res.BackupDir)) lines.Add("Backup saved: " + Path.GetFileName(res.BackupDir) + " (use RESTORE ORIGINAL SETTINGS anytime).");

        string title = res.Outcome == "SUCCESS" ? "✓ " + label + " applied (" + res.Applied.Count + " change(s))"
                     : res.Outcome == "PARTIAL" ? "⚠ " + label + " partially applied (" + res.Applied.Count + " applied, " + res.Failed.Count + " failed, " + res.NeedsPermission.Count + " need permission)"
                     : res.Outcome == "FAILED" ? "✗ " + label + " failed"
                     : "ℹ No changes made — " + label;
        await Task.Delay(50);
        RunUniversalScan(res.FixedSections);
        ShowUniReport(res.Outcome, title, string.Join("\n", lines));
        Toast(title);
    }

    void RestoreUniversalOriginal()
    {
        if (!UniversalOptimizer.HasBackup) { ShowUniReport("NO_CHANGE", "ℹ No backup found", "Apply an optimization first before restoring."); return; }
        if (!Ask("Restore original settings saved before Universal Game Optimizer changed them?\n\nIf power plan or TDR delay were changed, Windows may request UAC approval.")) return;
        string msg;
        bool ok = UniversalOptimizer.Restore(out msg);
        ready = false;
        var rb = F<RadioButton>("Use" + App.Mode);
        if (rb != null) rb.IsChecked = true;
        ready = true;
        UpdateOptBadge();
        Status();
        Refresh();
        if (F<DockPanel>("PageSettings").IsVisible) Settings();
        F<Button>("UniRestore").IsEnabled = UniversalOptimizer.HasBackup;
        RunUniversalScan();
        ShowUniReport(ok ? "SUCCESS" : "FAILED", ok ? "✓ Original settings restored" : "✗ Restore failed", msg);
        Toast(msg);
    }

    public async void Shots(string dir)
    {
        Directory.CreateDirectory(dir); var root = F<Border>("Frame");
        foreach (var n in pages) { F<RadioButton>("Nav" + n).IsChecked = true; await Task.Delay(n == "Play" || n == "Logs" || n == "Shaders" ? 2500 : 700); Save(root, B("Soil"), Path.Combine(dir, n + ".png")); }
        F<RadioButton>("NavPlay").IsChecked = true; F<ScrollViewer>("PagePlay").ScrollToVerticalOffset(480); await Task.Delay(400); Save(root, B("Soil"), Path.Combine(dir, "Play middle.png")); F<ScrollViewer>("PagePlay").ScrollToEnd(); await Task.Delay(700); Save(root, B("Soil"), Path.Combine(dir, "Play end.png"));
        F<ScrollViewer>("PagePlay").ScrollToTop(); await Task.Delay(300);
        OpenOptimizer(false); await Task.Delay(500); Save(root, B("Soil"), Path.Combine(dir, "SmartOpt.png")); CloseOptimizer(false);
        OpenLatencyDoctor(); await Task.Delay(500); Save(root, B("Soil"), Path.Combine(dir, "FixLatency.png")); F<Grid>("LatencyModal").Visibility = Visibility.Collapsed;
        OpenPerfMonitor(); await Task.Delay(500); Save(root, B("Soil"), Path.Combine(dir, "PerfMonitor.png")); ClosePerfMonitor();
        F<RadioButton>("NavSystem").IsChecked = true; F<ScrollViewer>("PagePlay").ScrollToTop(); await Task.Delay(400);
        OpenUniversalOptimizer(); await Task.Delay(900); Save(root, B("Soil"), Path.Combine(dir, "UniversalOpt.png")); F<Grid>("UniversalModal").Visibility = Visibility.Collapsed;
        F<RadioButton>("NavSettings").IsChecked = true; foreach (var g in Catalog.Groups) { group = g; Settings(); await Task.Delay(300); Save(root, B("Soil"), Path.Combine(dir, "Settings " + g + ".png")); }
        F<TextBox>("Search").Text = "texture"; await Task.Delay(600); Save(root, B("Soil"), Path.Combine(dir, "Search.png"));
        Win.Close();
    }
    public static void Save(FrameworkElement e, Brush back, string file)
    {
        e.UpdateLayout(); var v = new DrawingVisual(); var r = new Rect(0, 0, e.ActualWidth, e.ActualHeight); using (var d = v.RenderOpen()) { d.DrawRectangle(back, null, r); d.DrawRectangle(new VisualBrush(e), null, r); }
        var b = new RenderTargetBitmap((int)r.Width, (int)r.Height, 96, 96, PixelFormats.Pbgra32); b.Render(v); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(file)) p.Save(f);
    }

    // ---- small parts ---------------------------------------------------------------
    TextBlock T(string text, string style) { return new TextBlock { Text = text, Style = (Style)Application.Current.Resources[style] }; }
    Button Btn(string text, Action f, bool on = true) { var b = new Button { Content = text, IsEnabled = on }; b.Click += delegate { f(); }; return b; }
    Border Card(UIElement c) { return new Border { Style = (Style)Application.Current.Resources["Card"], Padding = new Thickness(18, 9, 18, 9), Margin = new Thickness(0, 0, 10, 7), Child = c }; }
    Border Line(string title, string detail, string dot, string button, Action f) { return Line(title, detail, dot, button == null ? null : new Button { Content = button, VerticalAlignment = VerticalAlignment.Center, Command = new Do(() => Try(f)) }); }
    Border Line(string title, string detail, string dot, FrameworkElement right)
    {
        var d = new DockPanel(); if (right != null) { DockPanel.SetDock(right, Dock.Right); right.Margin = new Thickness(16, 0, 0, 0); d.Children.Add(right); }
        if (dot != null) { var e = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Fill = B(dot), Margin = new Thickness(0, 6, 13, 0), VerticalAlignment = VerticalAlignment.Top }; DockPanel.SetDock(e, Dock.Left); d.Children.Add(e); }
        var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(new TextBlock { Text = title, FontSize = 15, TextWrapping = TextWrapping.Wrap }); var n = T(detail, "Note"); n.Margin = new Thickness(0, 2, 0, 0); s.Children.Add(n); d.Children.Add(s); var b = Card(d); b.Padding = new Thickness(18, 13, 18, 13); return b;
    }
}
