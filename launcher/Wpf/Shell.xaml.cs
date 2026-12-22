namespace GRID2VR.Wpf;

using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static GRID2VR.StatusJson;

/// <summary>Everything inside the launcher window: navigation, the current page and the session
/// panel. Rules, settings and the launch itself are the shared ones Classic uses. Kept apart from
/// the window so that tests can draw it without opening one.</summary>
internal sealed partial class Shell : UserControl, ILaunchWindow
{
    private sealed record PageInfo(string Id, string Label, string Icon, string ClassicTab, string About);
    // Pages that still open in Classic say what they are for.
    private static readonly PageInfo[] pages =
    [
        new("Drive", "Drive", "\uE7C1", "Launcher", ""),
        new("Graphics", "Graphics", "\uE7F4", "Graphics", "Quality presets, VR render scale, field of view, anti-aliasing and desktop resolution."),
        new("Cockpit", "Cockpit", "\uE890", "Controls", "Cockpit view, seat position, driver, mirrors and what the headset shows."),
        new("Controls", "Controls", "\uE7FC", "Controls", "Driving bindings, recenter shortcut, force feedback and controller rumble."),
        new("Career", "Career", "\uE77B", "Profile", "The career your launches use, and new or copied careers."),
        new("System", "System", "\uE713", "Settings", "Startup, updates, diagnostics, recovery and launcher appearance."),
    ];

    private readonly SessionClient client;
    private readonly LaunchSequence launch;
    private readonly UpdatesPanel updates;
    private readonly Func<bool> approveAdvanced;
    private readonly DrivePage drive = new();
    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(2) }, clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly CancellationTokenSource cleanup = new();
    private bool loaded, known, busy, polling, pending, active, headset, stopped, queryingHeadset, closed, refreshing;
    private string page = "Drive";
    private int layout = -1;
    private AppRelease? release;

    public LauncherDraft Draft { get; } = new();
    public CustomTrackLibrary Library { get; }
    public CustomTrackActions Installs { get; }
    public string StatusText { get; private set; } = "Reading session state…";
    public string NoticeText { get; private set; } = "";
    public LaunchSteps? Progress { get; private set; }
    public HeadsetResolution? HeadsetResolution { get; private set; }
    public string HeadsetText { get; private set; } = "Not read yet";
    public MeasuredPerformance? Performance { get; private set; }
    public bool Advanced { get; private set; }
    // The view changed and should be remembered.
    public event Action<bool>? AdvancedChanged;

    public Shell(SessionClient value, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null, Func<bool>? approveAdvancedView = null)
    {
        client = value;
        launch = new LaunchSequence(client, this);
        Library = new CustomTrackLibrary(client.Root); Installs = new CustomTrackActions(client.Root, Library, this);
        // Not shown: this is Classic's update service, and Help / About continues with what it found.
        updates = new UpdatesPanel(client.Root, releaseCheck: releaseCheck);
        updates.UpdateAvailable += ShowUpdate;
        approveAdvanced = approveAdvancedView ?? ConfirmAdvanced;
        InitializeComponent();
        Logo.Source = LoadImage("GRID2VR.png");
        VersionText.Text = $"{Updates.CurrentVersion} {BuildInfo.Channel}";
        foreach (var info in pages)
        {
            var item = new RadioButton { Name = "Nav" + info.Id, Content = info.Label, Tag = info.Icon, GroupName = "Pages", IsChecked = info.Id == page };
            AutomationProperties.SetName(item, info.Label);
            item.SetResourceReference(StyleProperty, "Nav");
            item.Checked += (_, _) => Open(info.Id);
            Nav.Children.Add(item);
        }
        drive.Attach(this); Session.Attach(this); Page.Content = drive;
        Tips.Apply(this); Tips.Apply(drive);
        Draft.Changed += Refresh;
        Library.Refreshed += Refresh;
        statusTimer.Tick += async (_, _) => await RefreshStatus();
        clock.Tick += (_, _) => Session.ShowElapsed();
        SizeChanged += (_, e) => Arrange(e.NewSize.Width);
        Refresh();
    }

    internal static BitmapImage LoadImage(string resource)
    {
        using var stream = typeof(Shell).Assembly.GetManifestResourceStream(resource) ?? throw new IOException("Missing " + resource);
        var image = new BitmapImage();
        image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = stream; image.EndInit(); image.Freeze();
        return image;
    }

    // --- Life of the window -------------------------------------------------------------

    // What Classic does when it opens: updates, content, custom tracks, session status, headset.
    public async Task Start()
    {
        var updateCheck = updates.Start();
        _ = DownloadCleanup.WhileOpen(client.Root, updateCheck, cleanup.Token);
        await Run(async () =>
        {
            var saved = client.Load(); // A broken settings file is reported before the content is read.
            var catalog = await client.Catalog();
            if (closed) return;
            SetContent(catalog.Cars, catalog.Tracks, saved);
            if (!loaded) throw new IOException("No compatible installed practice content found.");
        });
        if (closed) return;
        await Library.Refresh();
        await RefreshStatus();
        if (closed) return;
        statusTimer.Start();
        await ReadHeadset();
        await updateCheck;
    }

    internal void SetContent(ContentItem[] cars, ContentItem[] tracks, Choices saved)
    {
        Draft.SetContent(cars, tracks); Draft.Load(saved);
        loaded = Draft.Selected; Refresh();
    }

    // The game and the session worker keep running.
    public void Close()
    {
        if (closed) return;
        closed = true;
        statusTimer.Stop(); clock.Stop(); cleanup.Cancel(); cleanup.Dispose();
        Library.Dispose(); launch.Dispose(); updates.Dispose();
    }

    // True when the window may close: nothing unsaved, or the player decided what to do with it.
    public bool MayLeave(string question)
    {
        if (!loaded || !Draft.Unsaved) return true;
        var save = new System.Windows.Forms.TaskDialogButton("Save"); var drop = new System.Windows.Forms.TaskDialogButton("Don't save"); var cancel = System.Windows.Forms.TaskDialogButton.Cancel;
        var answer = System.Windows.Forms.TaskDialog.ShowDialog(this, new System.Windows.Forms.TaskDialogPage
        {
            Caption = "GRID2VR", Heading = "Save your changes?", Text = question,
            Buttons = { save, drop, cancel }, DefaultButton = save,
        });
        if (answer == drop) return true;
        if (answer != save) return false;
        try { SaveNow(); return !Draft.Unsaved; }
        catch (Exception error) { Notice(error.Message); return false; }
    }

    // --- Drawing the current state ------------------------------------------------------

    public LauncherState Now => new()
    {
        Known = known, Pending = pending, Active = active, Headset = headset, Stopped = stopped, Starting = launch.Starting,
        Loaded = loaded, Selected = Draft.Selected, Busy = busy, QueryingHeadset = queryingHeadset, Advanced = Advanced,
        Mode = Draft.Current.LaunchMode, PointToPoint = SessionClient.IsPointToPoint(Draft.Current.SessionTrack), ConditionCount = Draft.Conditions.Length,
        CustomTracks = Draft.Current.CustomTracks, CustomTrackBlocked = CustomTrackBlock.Length > 0, CustomTrackWorking = Library.IsWorking,
        PerformanceDisplay = Draft.Current.PerformanceDisplay, VrCockpit = Draft.Current.VrCockpit,
    };

    // Every change ends here: the whole window is brought in line with the state.
    public void Refresh()
    {
        if (closed || refreshing) return;
        refreshing = true;
        try
        {
            var now = Now;
            updates.SetInstallBlock(now.UpdateBlock);
            drive.Show(now); Session.Show(now);
            LauncherView.IsChecked = Advanced;
            ShowBar(now);
        }
        finally { refreshing = false; }
    }

    private void ShowBar(LauncherState now)
    {
        var (headline, route) = SessionPanel.Describe(Draft, CustomTrack, now.PointToPoint);
        var recover = now.Pending && !now.Active; var running = Progress is not null || now.Active;
        BarTitle.Text = headline;
        BarText.Text = Progress is not null ? Progress.Current : running || recover || !now.CanLaunch ? StatusText : route.Replace("\n", " · ");
        var message = NoticeText.Length > 0 ? NoticeText : LauncherState.UsesCustomTrack(now.CustomTracks, now.Mode) ? CustomTrackBlock : "";
        BarNotice.Text = message; BarNotice.Visibility = DrivePage.Shown(message.Length > 0);
        BarLaunch.Visibility = DrivePage.Shown(!running && !recover); BarRunning.Visibility = DrivePage.Shown(running && !recover);
        BarRestoreOriginalFiles.Visibility = DrivePage.Shown(recover); BarRestoreOriginalFiles.IsEnabled = now.CanRecover;
        BarLaunchDesktop.IsEnabled = now.CanLaunch; BarLaunchVR.IsEnabled = now.CanLaunchVr;
        BarStopVR.IsEnabled = now.CanStopVr; BarEndSession.IsEnabled = now.CanEndSession;
    }

    // Wide: named pages and the panel. Medium: page icons and the panel. Narrow: icons, and a bar
    // at the bottom whose Session button shows the panel in place of the page.
    private void Arrange(double width)
    {
        var next = width >= 1060 ? 2 : width >= 780 ? 1 : 0;
        if (next == layout) return;
        layout = next;
        var names = next == 2; var narrow = next == 0;
        NavColumn.Width = new GridLength(names ? 204 : 64); NavPane.Padding = names ? new Thickness(14, 18, 0, 14) : new Thickness(6, 14, 0, 10);
        Logo.Width = names ? 112 : 46; Logo.Margin = names ? new Thickness(14, 0, 0, 20) : new Thickness(3, 0, 0, 14);
        foreach (var (item, label) in Nav.Children.Cast<RadioButton>().Zip(pages.Select(p => p.Label))) { item.Content = names ? label : null; item.ToolTip = names ? null : label; }
        HelpAbout.Content = names ? "Help and about" : null; UpdateAvailable.Content = names ? "New version" : null; LauncherView.Content = names ? "Advanced" : null; ViewLabel.Visibility = DrivePage.Shown(!names);
        AutomationProperties.SetName(HelpAbout, "Help and about"); AutomationProperties.SetName(UpdateAvailable, "New version available"); AutomationProperties.SetName(LauncherView, "Advanced view");
        VersionText.Visibility = DrivePage.Shown(names);
        Page.Margin = narrow ? new Thickness(18, 18, 18, 18) : new Thickness(30, 24, 30, 24);
        Bar.Visibility = DrivePage.Shown(narrow);
        ShowPanel();
    }

    private void ShowPanel()
    {
        var narrow = layout == 0; var instead = narrow && SessionToggle.IsChecked == true;
        PanelColumn.Width = new GridLength(narrow ? 0 : 316);
        Grid.SetColumn(PanelPane, narrow ? 1 : 2);
        PanelPane.Visibility = DrivePage.Shown(!narrow || instead);
        PageScroll.Visibility = DrivePage.Shown(!instead);
        Session.ShowActions(!narrow);
    }

    internal void Open(string id)
    {
        page = id;
        var info = pages.Single(p => p.Id == id);
        Page.Content = id == "Drive" ? drive : new LaterPage(info.Label, info.About, () => OpenClassic(info.ClassicTab));
        foreach (RadioButton item in Nav.Children) item.IsChecked = item.Name == "Nav" + id;
        if (SessionToggle.IsChecked == true) { SessionToggle.IsChecked = false; ShowPanel(); }
        PageScroll.ScrollToTop();
    }

    // --- Edits --------------------------------------------------------------------------

    public void Edit(Func<Choices, Choices> change) => Act(() => Draft.Edit(change));
    // An edit answers the last message, so it goes away.
    public void Act(Action edit) { if (NoticeText.Length > 0 && !busy) NoticeText = ""; edit(); Refresh(); }

    // The saved custom track, once this launcher lists it. It is never replaced by another silently.
    public CustomTrackSource? CustomTrack => Library.Listed().FirstOrDefault(s => s.Id == Draft.Current.CustomTrack);
    public CustomCondition[] CustomConditions => CustomTrack is { } source && Library.Status(source) is { } status ? CustomTracks.Available(status) : [CustomTracks.Daylight];
    // The chosen conditions when the installed track has them, as in Classic.
    public string CustomCondition => CustomConditions is { Length: > 1 } offered ? (offered.FirstOrDefault(c => c.Id == Draft.Current.CustomConditions) ?? offered[0]).Id : CustomTracks.Daylight.Id;
    public string CustomTrackBlock => !Draft.Current.CustomTracks ? ""
        : CustomTrack is not { } source ? "Choose a custom track, or turn custom tracks off."
        : Library.Status(source) is null && !Library.IsWorking ? "Checking your custom tracks…" : Library.LaunchBlockReason(source);
    public void SelectCustomTrack(CustomTrackSource source) =>
        Edit(c => c with { CustomTrack = source.Id, CustomConditions = source.Venue is null ? c.CustomConditions : source.Conditions[0].Id });
    public async void CustomTrackWork(Func<CustomTrackSource, Task> work)
    {
        if (CustomTrack is not { } source || busy) return;
        try { await work(source); }
        catch (Exception error) { Notice(error.Message); }
        Refresh();
    }

    public async void ChooseRuntime(string runtime) { Edit(c => c with { Runtime = runtime }); await ReadHeadset(); }
    public async void RefreshHeadset() => await ReadHeadset();

    private void Notice(string text) { NoticeText = text.Trim(); Refresh(); }
    internal void Report(Exception error) { if (!closed) Notice("Something went wrong: " + error.Message); }

    private void ViewClick(object sender, RoutedEventArgs e)
    {
        var advanced = LauncherView.IsChecked == true;
        if (advanced == Advanced) return;
        if (!advanced || approveAdvanced()) { SetAdvanced(advanced); AdvancedChanged?.Invoke(advanced); }
        else LauncherView.IsChecked = false;
    }
    internal void SetAdvanced(bool value) { Advanced = value; Refresh(); }
    private bool ConfirmAdvanced() { using var dialog = new AdvancedViewConfirmationForm(); return dialog.ShowDialog(this) == System.Windows.Forms.DialogResult.OK; }

    // --- Actions ------------------------------------------------------------------------

    public async void Launch(bool vr) => await Run(async () =>
    {
        try { await launch.Launch(vr); }
        // Starting a session saves the choices, also when the worker then fails to start.
        finally { if (!closed) Draft.MarkSaved(client.Load()); }
    });
    public async void Save() => await Run(() =>
    {
        if (LaunchDialogs.EnsureCockpitTextures(this, client)) { SaveNow(); Notice("Settings saved. Changes apply to the next session."); }
        return Task.CompletedTask;
    });
    private void SaveNow() { client.Save(Commit()); Draft.MarkSaved(client.Load()); }
    public async void StopVr() => await Send("StopVR", "VR stop requested. GRID 2 will remain open.");
    public async void EndSession() => await Run(async () =>
    {
        await client.Control("End");
        // A launch still being followed ends with its session; that is not a failed start.
        launch.Dispose(); EndProgress(); Notice("Ending this session and restoring original files…");
    });
    public async void Recover() => await Send("Recover", "Original files restored. User save progress retained.");
    public async void OpenLogs() => await Run(() => { Process.Start(new ProcessStartInfo(client.LogsFolder()) { UseShellExecute = true }); return Task.CompletedTask; });
    private Task Send(string action, string message) => Run(async () => { await client.Control(action); Notice(message); });

    private async Task Run(Func<Task> action)
    {
        if (busy || closed) return;
        busy = true; Refresh();
        try { await action(); }
        catch (Exception error) { if (!closed) Notice(error.Message); }
        finally { busy = false; Refresh(); }
    }

    private async Task RefreshStatus()
    {
        if (polling || busy || closed) return;
        polling = true;
        try
        {
            if (await launch.ReadStatus() is { } data) SetStatus(data);
        }
        catch (Exception error)
        {
            if (closed) return;
            known = false; StatusText = "Session status unavailable: " + error.Message;
            launch.StatusUnavailable();
        }
        finally { polling = false; Refresh(); }
    }

    internal void SetStatus(JsonElement data)
    {
        var session = new SessionStatus(data); var last = session.Last;
        pending = session.Pending; active = session.Active; headset = session.Headset; stopped = session.Stopped;
        // A running VR session knows its headset better than the query before it.
        if (active && TextValue(last, "mode") == "VR" && last.TryGetProperty("headset", out var used) && used.ValueKind == JsonValueKind.Object && TextValue(last, "runtime") == Draft.Current.Runtime)
            HeadsetResolution = HeadsetResolution.Parse(used.GetRawText(), TextValue(last, "runtime"));
        Performance = MeasuredPerformance.Parse(Child(data, "performance"), Child(last, "graphics"));
        StatusText = session.Describe(launch.JustRequested, AppPaths.Packaged(client.Root));
        known = true; Refresh();
    }

    private async Task ReadHeadset()
    {
        if (!loaded || active || pending || busy || queryingHeadset || closed) return;
        var runtime = Draft.Current.Runtime;
        queryingHeadset = true; HeadsetResolution = null; HeadsetText = "Reading the headset…"; Refresh();
        try
        {
            var value = await client.ReadHeadsetResolution(runtime);
            if (!closed && Draft.Current.Runtime == runtime) HeadsetResolution = value;
        }
        catch (Exception error) { HeadsetText = error.Message.Trim(); }
        finally { queryingHeadset = false; Refresh(); }
        if (!closed && Draft.Current.Runtime != runtime) await ReadHeadset();
    }

    // --- This window's part of the launch sequence --------------------------------------

    public IntPtr Handle => Window.GetWindow(this) is { } window ? new WindowInteropHelper(window).Handle : IntPtr.Zero;
    bool ILaunchWindow.Closed => closed;
    string ILaunchWindow.CockpitTextures => Draft.Current.CockpitTextures;
    void ILaunchWindow.UseOriginalCockpitTextures() => Draft.Edit(c => c with { CockpitTextures = "Off" });
    Choices ILaunchWindow.Commit() => Commit();
    private Choices Commit()
    {
        if (CustomTrack is { } source && Library.Status(source) is not null) Draft.Edit(c => c with { CustomConditions = CustomCondition });
        return Draft.Current;
    }
    void ILaunchWindow.OpenProgress(bool vr) { NoticeText = ""; Progress = new LaunchSteps(vr); clock.Start(); Refresh(); }
    void ILaunchWindow.ShowProgress(LaunchProgress update)
    {
        if (update.Finished || update.Failed) EndProgress(); else Progress?.Report(update.Message);
        Refresh();
    }
    void ILaunchWindow.CloseProgress() { EndProgress(); Refresh(); }
    private void EndProgress() { Progress = null; clock.Stop(); }
    void ILaunchWindow.SetState(string text) { StatusText = text; Refresh(); }
    void ILaunchWindow.SetNotice(string text) => Notice(text);
    bool ILaunchWindow.HasProgressWindow => false;
    void ILaunchWindow.LayersRemembered() { }

    // --- Classic, help and updates ------------------------------------------------------

    // Settings whose page is not here yet. Both windows edit the same file, so nothing may be pending.
    internal async void OpenClassic(string tab)
    {
        if (busy || Progress is not null || Library.IsWorking) { Notice(Library.IsWorking ? "Wait for the custom track installation to finish, or stop it." : "Wait for the launcher to finish."); return; }
        if (!MayLeave("Classic settings open with the saved settings.")) return;
        statusTimer.Stop();
        try
        {
            using (var classic = new MainForm(client) { StartTab = tab, StartPosition = System.Windows.Forms.FormStartPosition.CenterParent, ShowInTaskbar = false }) classic.ShowDialog(this);
            if (closed) return;
            LauncherAppearance.Modern = true;
            Draft.Load(client.Load());
            SetAdvanced(client.UseAdvancedView(client.LoadWindow()));
        }
        catch (Exception error) { if (!closed) Notice(error.Message); }
        if (closed) return;
        await Library.Refresh();
        await RefreshStatus();
        if (!closed) statusTimer.Start();
    }

    private void AboutClick(object sender, RoutedEventArgs e) => ShowAbout();
    public async void ShowAbout(string? topic = null)
    {
        using (var dialog = new AboutForm(client.Root, Draft.Current.RecenterKey, Draft.Current.RecenterModifiers, topic, launcherUpdates: updates, knownUpdate: release))
        {
            dialog.UpdateAvailable += ShowUpdate;
            dialog.ShowDialog(this);
            if (closed) return;
            await updates.Start(checkAtStartup: false);
            if (!closed) updates.SetRelease(dialog.AvailableUpdate);
        }
    }
    private void ShowUpdate(AppRelease? value)
    {
        if (closed) return;
        release = value;
        UpdateAvailable.Visibility = DrivePage.Shown(value is not null);
        if (value is not null) Tips.Set(UpdateAvailable, $"Version {value.Tag} is available. Open Help / About to review and install.");
    }

    // --- Input --------------------------------------------------------------------------

    private void SessionToggleClick(object sender, RoutedEventArgs e) => ShowPanel();
    private void BarLaunchClick(object sender, RoutedEventArgs e) => Launch(false);
    private void BarLaunchVrClick(object sender, RoutedEventArgs e) => Launch(true);
    private void BarStopClick(object sender, RoutedEventArgs e) => StopVr();
    private void BarEndClick(object sender, RoutedEventArgs e) => EndSession();
    private void BarRecoverClick(object sender, RoutedEventArgs e) => Recover();

    // The wheel scrolls: it never changes a closed list, and a list at its end passes it to the page.
    private void PageWheel(object sender, MouseWheelEventArgs e)
    {
        var inside = false;
        for (var item = e.OriginalSource as DependencyObject; item is not null && item != this; item = item is Visual ? VisualTreeHelper.GetParent(item) : LogicalTreeHelper.GetParent(item))
        {
            if (item is ComboBox { IsDropDownOpen: true } or Popup) return;
            if (item is ComboBox) inside = true;
            if (item is not ScrollViewer view) continue;
            if (!(e.Delta > 0 ? view.VerticalOffset > 0 : view.VerticalOffset < view.ScrollableHeight)) { inside = true; continue; }
            if (!inside) return; // The innermost scroller has room: WPF does the rest.
            view.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = view });
            break;
        }
        e.Handled = true;
    }
}

/// <summary>A page that has not moved here yet: what it is for, and the way to it in Classic.</summary>
internal sealed class LaterPage : UserControl
{
    public LaterPage(string title, string about, Action open)
    {
        TextBlock Text(string text, string style, double below)
        {
            var block = new TextBlock { Text = text, Margin = new Thickness(0, 0, 0, below), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
            block.SetResourceReference(StyleProperty, style); return block;
        }
        var button = new Button { Name = "OpenClassic", Content = "Open Classic settings…", HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => open();
        Focusable = false;
        Content = new StackPanel { Children = { Text(title, "Title", 16), Text(about, "Text", 8), Text("This page still opens in the Classic window. Both windows share the same settings.", "Hint", 18), button } };
    }
}
