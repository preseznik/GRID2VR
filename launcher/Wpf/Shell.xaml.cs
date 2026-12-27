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
/// panel. Rules, settings and the launch itself are in the classes without a window. Kept apart from
/// the window so that tests can draw it without opening one.</summary>
internal sealed partial class Shell : UserControl, ILaunchWindow
{
    // About: what an Advanced page is for, which Simple view shows in its place.
    private sealed record PageInfo(string Id, string Label, string Icon, Func<Shell, FrameworkElement> Make, string About = "");
    private static readonly PageInfo[] pages =
    [
        new("Drive", "Drive", "\uE7C1", s => new DrivePage(s)),
        new("Graphics", "Graphics", "\uE7F4", s => new GraphicsPage(s)),
        new("Cockpit", "Cockpit", "\uE890", s => new CockpitPage(s), "Cockpit view, driver, seat position and the HUD in VR."),
        new("Controls", "Controls", "\uE7FC", s => new ControlsPage(s)),
        new("Career", "Career", "\uE77B", s => new CareerPage(s), "The career your launches use, and new or copied careers."),
        new("System", "System", "\uE713", s => new SystemPage(s), "Headset connection, VR rendering, startup, updates, diagnostics and recovery."),
        new("Help", "Help and about", "\uE897", s => new HelpPage(s)),
    ];

    private readonly SessionClient client;
    private readonly LaunchSequence launch;
    private readonly ProfileStore? profiles;
    private readonly List<(PageInfo Page, RadioButton Item)> navigation = [];
    private readonly Dictionary<string, FrameworkElement> made = [];
    private readonly DispatcherTimer statusTimer = new() { Interval = TimeSpan.FromSeconds(2) }, clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly CancellationTokenSource cleanup = new();
    private bool loaded, known, busy, polling, pending, active, headset, stopped, queryingHeadset, closed, refreshing;
    private string page = "Drive";
    private int layout = -1;

    public LauncherDraft Draft { get; } = new();
    public CustomTrackLibrary Library { get; }
    public CustomTrackActions Installs { get; }
    public string StatusText { get; private set; } = "Reading session state…";
    public string NoticeText { get; private set; } = "";
    public LaunchSteps? Progress { get; private set; }
    public HeadsetResolution? HeadsetResolution { get; private set; }
    public string HeadsetText { get; private set; } = "Not read yet";
    public MeasuredPerformance? Performance { get; private set; }
    public string MeasuredScene { get; private set; } = "";
    // The last session status as it was read.
    public string SessionJson { get; private set; } = "";
    public UpdateFlow Updating { get; }
    // Why the driving bindings cannot be read; empty when they can.
    public string DrivingProblem { get; private set; } = "";
    public string DrivingProfiles => DrivingControls.ProfilesPath(client.Root);
    // The next key pressed in this window becomes the recenter shortcut.
    public bool CapturingRecenter { get; private set; }
    public string GameFolder => AppPaths.Game(client.Root);
    public bool Packaged => AppPaths.Packaged(client.Root);
    public bool Advanced { get; private set; }
    // The view changed and should be remembered.
    public event Action<bool>? AdvancedChanged;
    // The titles of folded groups. They are remembered too; up to 0.2.38 one was spelled "In-app Download".
    public HashSet<string> Folded { get; } = new(StringComparer.OrdinalIgnoreCase);
    public event Action? FoldedChanged;

    // Opens a dialog and returns when it closes. Tests answer it themselves.
    internal Action<DialogView> Present { get; set; }
    internal Func<bool> GameRuns { get; set; } = DrivingControls.GameRuns;
    internal Func<ModifierKeys> HeldModifiers { get; set; } = () => Keyboard.Modifiers;

    public Shell(SessionClient value, Func<bool, CancellationToken, Task<AppRelease?>>? releaseCheck = null, ProfileStore? profileStore = null)
    {
        client = value; profiles = profileStore; Present = view => view.Show(this);
        launch = new LaunchSequence(client, this);
        Library = new CustomTrackLibrary(client.Root); Installs = new CustomTrackActions(client.Root, Library, this, AskAboutTrack, ((ILaunchWindow)this).ShowProblem);
        Updating = new UpdateFlow(client.Root, releaseCheck);
        Updating.UpdateAvailable += ShowUpdate;
        InitializeComponent();
        Logo.Source = LoadImage("GRID2VR.png");
        VersionText.Text = $"{Updates.CurrentVersion} {BuildInfo.Channel}";
        foreach (var info in pages)
        {
            var help = info.Id == "Help"; // At the bottom, under the name instructions and tooltips use.
            var item = new RadioButton { Name = help ? "HelpAbout" : "Nav" + info.Id, Content = info.Label, Tag = info.Icon, GroupName = "Pages", IsChecked = info.Id == page };
            AutomationProperties.SetName(item, info.Label);
            item.SetResourceReference(StyleProperty, "Nav");
            item.Checked += (_, _) => Open(info.Id);
            if (help) HelpSlot.Child = item; else Nav.Children.Add(item);
            navigation.Add((info, item));
        }
        ChoiceKeys.Attach(Nav);
        Session.Attach(this);
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, e) => { if (e.OriginalSource is HelpLink link) ShowHelp(link.Topic, link.Section); }));
        Tips.Apply(this);
        ShowPage();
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

    // In this order: updates, content, custom tracks, session status, headset.
    public async Task Start()
    {
        var updateCheck = Updating.Start();
        _ = DownloadCleanup.WhileOpen(client.Root, updateCheck, cleanup.Token);
        await Run(async () =>
        {
            var saved = client.Load(); // A broken settings file is reported before the content is read.
            var catalog = await client.Catalog();
            if (closed) return;
            Draft.LoadSeats(SeatAlignment.Load(client.Root)); ReadDriving();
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
        Library.Dispose(); launch.Dispose(); Updating.Dispose();
    }

    // True when the window may close: nothing unsaved, or the player decided what to do with it.
    public bool MayLeave(string question)
    {
        if (!loaded || !Draft.Unsaved) return true;
        var ask = new QuestionView("GRID2VR", "Save your changes?", question, ["Save", "Don't save"], first: 0);
        Present(ask);
        if (ask.Answer == 1) return true;
        if (ask.Answer != 0) return false;
        try { SaveNow(); return !Draft.Unsaved; }
        catch (Exception error) { Notice(error.Message); return false; }
    }

    // --- Drawing the current state ------------------------------------------------------

    public LauncherState Now => new()
    {
        Known = known, Pending = pending, Active = active, Headset = headset, Stopped = stopped, Starting = launch.Starting,
        Loaded = loaded, Selected = Draft.Selected, Busy = busy, CapturingRecenter = CapturingRecenter, QueryingHeadset = queryingHeadset, Advanced = Advanced,
        Mode = Draft.Current.LaunchMode, PointToPoint = SessionClient.IsPointToPoint(Draft.Current.SessionTrack), ConditionCount = Draft.Conditions.Length,
        CustomTracks = Draft.Current.CustomTracks, CustomTrackBlocked = CustomTrackBlock.Length > 0, CustomTrackWorking = Library.IsWorking,
        PerformanceDisplay = Draft.Current.PerformanceDisplay, VrCockpit = Draft.Current.VrCockpit, GraphicsUndo = Draft.GraphicsUndo is not null,
    };

    // Every change ends here: the whole window is brought in line with the state.
    public void Refresh()
    {
        if (closed || refreshing) return;
        refreshing = true;
        try
        {
            var now = Now;
            Updating.SetInstallBlock(now.UpdateBlock);
            (Page.Content as IPage)?.Show(now); Session.Show(now);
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
        foreach (var (info, item) in navigation) { item.Content = names ? info.Label : null; if (info.Id != "Help") item.ToolTip = names ? null : info.Label; }
        UpdateAvailable.Content = names ? "New version" : null; LauncherView.Content = names ? "Advanced" : null; ViewLabel.Visibility = DrivePage.Shown(!names);
        AutomationProperties.SetName(UpdateAvailable, "New version available"); AutomationProperties.SetName(LauncherView, "Advanced view");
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
        if (id == "Help" && page != "Help") { HelpFrom = page; helpFromOffset = PageScroll.VerticalOffset; }
        page = id; ShowPage();
        foreach (var (info, item) in navigation) item.IsChecked = info.Id == id;
        SessionToggle.IsChecked = false;
        PageScroll.ScrollToTop();
    }

    private void ShowPage()
    {
        CapturingRecenter = false;
        var info = pages.Single(p => p.Id == page); FrameworkElement view;
        if (!Advanced && info.About.Length > 0)
            view = new NotePage(info.Label, info.About, "These settings are in Advanced view. Your choices stay unchanged.", "UseAdvanced", "Switch to Advanced…", AskAdvanced);
        else if (!made.TryGetValue(page, out view!)) { view = made[page] = info.Make(this); Tips.Apply(view); }
        if (Page.Content == view) return;
        Page.Content = view; (view as IPage)?.Opened(); Refresh();
    }

    // --- Edits --------------------------------------------------------------------------

    public void Edit(Func<Choices, Choices> change) => Act(() => Draft.Edit(change));
    // An edit answers the last message, so it goes away.
    public void Act(Action edit) { if (NoticeText.Length > 0 && !busy) NoticeText = ""; edit(); Refresh(); }

    // The saved custom track, once this launcher lists it. It is never replaced by another silently.
    public CustomTrackSource? CustomTrack => Library.Listed().FirstOrDefault(s => s.Id == Draft.Current.CustomTrack);
    public CustomCondition[] CustomConditions => CustomTrack is { } source && Library.Status(source) is { } status ? CustomTracks.Available(status) : [CustomTracks.Daylight];
    // The chosen conditions when the installed track has them.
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

    public void EditSeats(Action<SeatAlignment> change) => Act(() => Draft.EditSeats(change));
    // Cockpit and Controls both offer this. Whoever binds a key or button for the panel wants to use it.
    public void BindPanel(Func<nint, IDrivingInput> open)
    {
        var view = new BindingView(PanelOpener.Action, open, refuse: PanelOpener.Problem); Present(view);
        if (view.Kept && view.Bindings.FirstOrDefault() is { } binding) EditSeats(s => { s.PanelInputs = PanelOpener.With(s.PanelInputs, binding); s.InGameSeat = true; });
    }
    public string PanelLabel => string.Join(" or ", PanelOpener.All(Draft.Seats.PanelInputs).Select(BindingRow.Name));
    public string PanelShared => PanelOpener.Shared(Draft.Seats.PanelInputs, Draft.Driving, Draft.Current) switch
    {
        [] => "", [var other] => $"Also used for {other}, which then happens as well.",
        [.. var first, var last] => $"Also used for {string.Join(", ", first)} and {last}, which then happen as well."
    };
    public void EditDriving(Action<DrivingControls> change) => Act(() => Draft.EditDriving(change));
    // The bindings as they are saved now, unless there are edits to keep.
    public void ReadDriving()
    {
        if (Draft.DrivingUnsaved) return;
        try { Draft.LoadDriving(DrivingControls.Load(client.Root)); DrivingProblem = ""; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { DrivingProblem = "The driving bindings could not be read. " + error.Message; }
    }
    // A launch may move the panel's button to the same wheel under a new id. An unreadable file has already stopped the launch.
    private void ReadSeats()
    {
        if (Draft.SeatsUnsaved) return;
        try { Draft.LoadSeats(SeatAlignment.Load(client.Root)); } catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { }
    }
    private void SaveDriving()
    {
        if (!Draft.DrivingUnsaved) return;
        if (GameRuns()) throw new IOException(DrivingControls.CloseGame);
        Draft.Driving.Save(client.Root); Draft.MarkDrivingSaved();
    }
    // New textures are downloaded when they are chosen, so that a launch does not wait for them.
    public void ChooseCockpitTextures(string id)
    {
        Edit(c => c with { CockpitTextures = id });
        if (LaunchDialogs.EnsureCockpitTextures(this)) Notice(id == "Replace"
            ? "New cockpit textures are ready. Save settings or launch to use them." : "Original cockpit textures selected. Save settings or launch to use them.");
    }

    public void Say(string text) => Notice(text);
    public bool Ask(string title, string heading, string text, string answer) { var ask = new QuestionView(title, heading, text, [answer]); Present(ask); return ask.Answer == 0; }
    // The question itself is the heading, and what it means follows.
    private bool AskAboutTrack(string title, string text, string answer, bool careful)
    {
        var end = text.IndexOf('?') + 1;
        var ask = new QuestionView(title, text[..end], text[end..].Trim(), [answer], first: careful ? -1 : 0); Present(ask); return ask.Answer == 0;
    }
    private void Notice(string text) { NoticeText = text.Trim(); Refresh(); }
    internal void Report(Exception error) { if (!closed) Notice("Something went wrong: " + error.Message); }

    private void ViewChanged(object sender, RoutedEventArgs e)
    {
        if (LauncherView.IsChecked == Advanced) return; // Drawn, or put back after Cancel.
        if (LauncherView.IsChecked == true) AskAdvanced(); else ChangeView(false);
        LauncherView.IsChecked = Advanced;
    }
    private void AskAdvanced() { if (Ask("Switch to Advanced mode", "This switches to Advanced mode.", "Your settings will stay unchanged.", "Approve")) ChangeView(true); }
    private void ChangeView(bool advanced) { if (advanced == Advanced) return; SetAdvanced(advanced); AdvancedChanged?.Invoke(advanced); }
    internal void SetAdvanced(bool value) { Advanced = value; ShowPage(); Refresh(); }
    public void Fold(string title, bool folded) { if (folded ? Folded.Add(title) : Folded.Remove(title)) { FoldedChanged?.Invoke(); Refresh(); } }

    // --- Actions ------------------------------------------------------------------------

    public async void Launch(bool vr) => await Run(async () =>
    {
        // Before the launch looks for the bound controllers: it reads the saved bindings and may correct them.
        SaveDriving();
        try { await launch.Launch(vr); }
        // Starting a session saves the choices, also when the worker then fails to start.
        finally { if (!closed) { Draft.MarkSaved(client.Load()); ReadDriving(); ReadSeats(); } }
    });
    public async void Save() => await Run(() =>
    {
        if (LaunchDialogs.EnsureCockpitTextures(this)) { SaveNow(); Notice("Settings saved. Changes apply to the next session."); }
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
    public async void OpenLogHistory() => await Run(() => { Process.Start(new ProcessStartInfo(client.LogHistoryFolder()) { UseShellExecute = true }); return Task.CompletedTask; });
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

    private static readonly JsonSerializerOptions indented = new() { WriteIndented = true };
    internal void SetStatus(JsonElement data)
    {
        var session = new SessionStatus(data); var last = session.Last;
        var wasActive = active;
        pending = session.Pending; active = session.Active; headset = session.Headset; stopped = session.Stopped;
        // The panel in the game may have moved the seat and the HUD.
        if (loaded && wasActive && !active) { Draft.LoadSeats(SeatAlignment.Load(client.Root)); Draft.LoadHud(client.Load().Graphics); }
        // A running VR session knows its headset better than the query before it.
        if (active && TextValue(last, "mode") == "VR" && last.TryGetProperty("headset", out var used) && used.ValueKind == JsonValueKind.Object && TextValue(last, "runtime") == Draft.Current.Runtime)
            HeadsetResolution = HeadsetResolution.Parse(used.GetRawText(), TextValue(last, "runtime"));
        Performance = MeasuredPerformance.Parse(Child(data, "performance"), Child(last, "graphics"));
        MeasuredScene = LauncherPresentation.MeasuredScene(Child(data, "resolution"), pending || active);
        SessionJson = JsonSerializer.Serialize(data, indented);
        StatusText = session.Describe(launch.JustRequested, Packaged);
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
        catch (Exception error) { HeadsetText = error.Message.Trim() is { Length: > 0 } text ? text : "The headset could not be read."; }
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
        SaveDriving(); Draft.Seats.Save(client.Root); Draft.MarkSeatsSaved();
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
    void ILaunchWindow.LayersRemembered() { if (made.TryGetValue("System", out var system)) ((SystemPage)system).ShowLayers(); }
    string? ILaunchWindow.PrepareCockpitTextures() { var view = new CockpitTextureView(client); Present(view); return view.Problem; }
    VrLayerRecoveryChoice ILaunchWindow.AskLayerRecovery(VrLayerRecovery request) { var view = new LayerRecoveryView(request); Present(view); return view.Choice; }
    (bool Launch, bool DontAskAgain) ILaunchWindow.AskMissingDevices(IReadOnlyList<string> names) { var view = new MissingDevicesView(names); Present(view); return view.Choice; }
    void ILaunchWindow.ShowProblem(string title, string text) => Present(new QuestionView(title, title, text, []));

    // --- Careers, layers and updates ----------------------------------------------------

    public ProfileStore OpenProfiles() => profiles ?? ProfileService.Open(client.Root);
    public IReadOnlyList<VrLayerBypass> LayerBypasses() => VrApiLayers.Remembered(client.Artifacts);
    public void ReenableLayer(string name)
    {
        try { VrApiLayers.Reenable(client.Artifacts, name); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { Notice(error.Message); }
    }
    // The installer closes this launcher, so nothing may be left unsaved.
    public async Task InstallUpdate() { if (MayLeave("The launcher closes to install the update.")) await Updating.Download(); }

    // --- Help ---------------------------------------------------------------------------

    // Simple view has no System page; Help and about offers the same update.
    private void UpdateClick(object sender, RoutedEventArgs e)
    {
        if (!Advanced) { ShowHelp(HelpPage.About); return; }
        Open("System"); ((SystemPage)made["System"]).Select("Updates");
    }
    // The page Help was opened from, and where it was scrolled to.
    public string HelpFrom { get; private set; } = "Drive";
    private double helpFromOffset;
    // Without a topic: the one about the page in front.
    public void ShowHelp(string topic = "", string section = "")
    {
        if (topic.Length == 0 && page == "Help") return;
        if (topic.Length == 0) topic = page;
        Open("Help"); ((HelpPage)made["Help"]).Select(topic, section);
    }
    public void CloseHelp()
    {
        var offset = helpFromOffset; Open(HelpFrom);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => PageScroll.ScrollToVerticalOffset(offset));
    }
    // Brings a height inside a part of the page to the top.
    internal void ScrollTo(UIElement part, double height) => PageScroll.ScrollToVerticalOffset(PageScroll.VerticalOffset + part.TranslatePoint(new(0, height), PageScroll).Y - 20);
    public void Browse(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { Notice(error.Message); }
    }
    public void OpenReadme()
    {
        try { Process.Start(new ProcessStartInfo("notepad.exe", [Path.Combine(client.Root, "README.md")])); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { Notice(error.Message); }
    }
    private void ShowUpdate(AppRelease? value)
    {
        if (closed) return;
        UpdateAvailable.Visibility = DrivePage.Shown(value is not null);
        if (value is not null) Tips.Set(UpdateAvailable, $"Version {value.Tag} is available. Open this to review and install it.");
    }

    // --- Input --------------------------------------------------------------------------

    public void CaptureRecenter(bool on) { if (CapturingRecenter == on) return; CapturingRecenter = on; Refresh(); }
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (!CapturingRecenter) return;
        e.Handled = true;
        if (!e.IsRepeat) RecenterKeyDown(KeyCodes.Of(e), KeyCodes.Modifiers(HeldModifiers()));
    }
    internal void RecenterKeyDown(int key, int modifiers)
    {
        switch (RecenterShortcut.Read(KeyCodes.WithoutSide(key), modifiers))
        {
            case ShortcutPress.Cancel: CaptureRecenter(false); break;
            case ShortcutPress.Reserved: Notice("Choose another key; system shortcuts are reserved."); break;
            case ShortcutPress.Accept:
                CapturingRecenter = false; Edit(c => c with { RecenterKey = key, RecenterModifiers = modifiers });
                Notice("Recenter shortcut changed. Save settings or launch to keep it."); break;
        }
    }

    private void SessionToggled(object sender, RoutedEventArgs e) => ShowPanel();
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

/// <summary>In place of a page: what the page is for, and the one step that leads to it.</summary>
internal sealed class NotePage : UserControl
{
    public NotePage(string title, string about, string note, string name, string label, Action open)
    {
        TextBlock Text(string text, string style, double below)
        {
            var block = new TextBlock { Text = text, Margin = new Thickness(0, 0, 0, below), MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
            block.SetResourceReference(StyleProperty, style); return block;
        }
        var button = new Button { Name = name, Content = label, HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => open();
        Focusable = false;
        Content = new StackPanel { Children = { Text(title, "Title", 16), Text(about, "Text", 8), Text(note, "Hint", 18), button } };
    }
}
