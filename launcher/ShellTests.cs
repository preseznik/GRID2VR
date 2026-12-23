using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Media.Imaging;
using GRID2VR.Wpf;
using W = System.Windows;
using C = System.Windows.Controls;
using M = System.Windows.Media;

namespace GRID2VR;

// The launcher window: unsaved changes, that every control follows LauncherState, and how it looks.
// Nothing is shown: pages are drawn into images in build/launcher-*.png.
internal static class ShellTests
{
    private static void Check(bool value, [CallerArgumentExpression(nameof(value))] string? expression = null)
    { if (!value) throw new Exception("Launcher window regression failed: " + expression); }

    internal static readonly ContentItem[] Cars =
    [
        new("bac", "BAC Mono", "tier4", "Tier 4", false, true), new("s1m", "BMW 1 Series M Coupé", "tier1", "Tier 1"), new("z28", "Chevrolet Camaro Z28", "muscle", "Muscle"),
        new("gtr", "Nissan GT-R SpecV (R35)", "tier3", "Tier 3"), new("s15", "Nissan Silvia Spec-R Aero (S15)", "drift", "Drift"), new("z34", "Nissan 370Z Roadster", "tier1", "Tier 1"),
        new("pag", "Pagani Huayra", "tier4", "Tier 4"), new("s20", "Honda S2000", "tier1", "Tier 1"), new("zon", "Zenvo ST1", "tier4", "Tier 4"),
    ];
    internal static readonly ContentItem[] Tracks = [.. new[] { "circuits/brands_hatch/route_0", "circuits/brands_hatch/route_2", "circuits/indianapolis/route_0", "cities/chicago/route_0", "p2p/okutama/route_1", "p2p/cote_d_azur/route_5" }
        .Select(id => new ContentItem(id, SessionClient.TrackLabel(id)))];

    internal static void Run(string root, SessionClient client)
    {
        Draft();
        Start(Path.Combine(client.Root, "start"));
        // Without this WPF draws nothing while Windows is locked. It must be set before WPF loads.
        AppContext.SetSwitch("Switch.System.Windows.Media.ShouldRenderEvenWhenNoDisplayDevicesAreAvailable", true);
        Window(root, client);
    }

    // What a start does after one whose window never appeared, and what is said when it cannot open.
    private static void Start(string root)
    {
        var client = new SessionClient(root); var marker = LauncherStart.OpeningPath(client); Check(!LauncherStart.OpeningFailed(client));
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        foreach (var (left, failed) in new[] { ("1999999999", true), (Environment.ProcessId.ToString(), true), ("4", true), (Updates.CurrentVersion, true), ("0.0.1", false), ("", false) }) // 4: Windows itself.
        {
            File.WriteAllText(marker, left); if (LauncherStart.OpeningFailed(client) != failed) throw new Exception("Launcher window: a start after \"" + left + "\" is " + failed);
        }
        // Drawing without the graphics card stays until the next version; otherwise nothing is left behind.
        LauncherStart.Opened(client, software: true); Check(File.ReadAllText(marker) == Updates.CurrentVersion && LauncherStart.OpeningFailed(client));
        LauncherStart.Opened(client, software: false); Check(!File.Exists(marker)); LauncherStart.Opened(client, software: false);
        LauncherStart.Log(client, new IOException("First")); LauncherStart.Log(client, new IOException("Second"));
        var log = File.ReadAllText(Path.Combine(client.Artifacts, "launcher-window-error.txt")); Check(log.Contains("Second", StringComparison.Ordinal) && log.Contains(Updates.CurrentVersion, StringComparison.Ordinal) && !log.Contains("First", StringComparison.Ordinal));
    }

    private static void Draft()
    {
        var draft = new LauncherDraft(); draft.SetContent(Cars, Tracks);
        var saved = new Choices("s15", "circuits/brands_hatch/route_2", Laps: 3); draft.Load(saved);
        Check(!draft.Unsaved && draft.Selected && draft.Current == saved && draft.Event!.Id == "circuits/brands_hatch" && draft.Tracks.Length == 2);
        // Every single setting, also those without a control in this window, counts as a change and is kept.
        var changes = 0;
        foreach (var property in typeof(Choices).GetProperties().Where(p => p is { CanWrite: true }))
        {
            object? other = property.Name switch
            {
                nameof(Choices.Car) => "zon", nameof(Choices.Track) => "circuits/brands_hatch/route_0", nameof(Choices.Conditions) => null,
                nameof(Choices.Graphics) => saved.Graphics with { VrRenderScale = 85 }, nameof(Choices.RecenterDevice) => new DrivingBinding { Input = "button_1" },
                _ => property.GetValue(saved) switch { bool value => !value, int value => value + 1, string value => value + "x", var value => throw new Exception("Untested setting type: " + property.Name + " " + value) },
            };
            if (other is null) continue;
            var changed = (Choices)typeof(Choices).GetMethod("<Clone>$")!.Invoke(saved, null)!; property.SetValue(changed, other);
            draft.Load(saved); draft.Edit(_ => changed);
            Check(draft.Unsaved && Equals(property.GetValue(draft.Current), other)); changes++;
            draft.MarkSaved(draft.Current); Check(!draft.Unsaved);
            draft.Edit(_ => saved); Check(draft.Unsaved); draft.Load(saved); Check(!draft.Unsaved);
        }
        Check(changes > 40);
        // Content decides what can be chosen: a missing car or track is replaced, and shows as a change.
        draft.Load(saved with { Car = "removed_car" }); Check(draft.Car == Cars[0] && draft.Unsaved);
        draft.Load(saved with { Conditions = TrackNames.Night }); Check(draft.Conditions.Any(c => c.Id == draft.Current.Conditions));
        draft.Load(saved); draft.SelectEvent("p2p/okutama"); Check(draft.Current.Track == "p2p/okutama/route_1" && draft.Event!.Id == "p2p/okutama");
        draft.SelectEvent("p2p/okutama"); var raised = 0; draft.Changed += () => raised++; draft.Edit(c => c with { Laps = c.Laps }); Check(raised == 0);
    }

    internal static JsonElement Json(object value) => JsonSerializer.SerializeToElement(value);
    internal static object Measured => new
    {
        schema = 1, targetFps = 90, limit = "gpu", fps = new { p50 = 81.0, p5 = 68.0, windows = 240 }, gpuPercent = new { p50 = 97.0 },
        headset = new { width = 2880, height = 2984, scale = 100 }, adapter = new { name = "Test" }, dips = new { share = .2, limit = "gpu" },
    };
    internal static readonly (string Name, object Status)[] Statuses =
    [
        ("idle", new { performance = Measured }),
        ("failed", new { last = new { state = "failed", message = "Launch failed." } }),
        ("starting", new { last = new { state = "starting", workerAlive = true, mode = "VR", runtime = "VDXR" } }),
        ("vr", new { pending = true, session = new { workerAlive = true, mode = "Headset", runtime = "VDXR" }, status = new { state = 0 }, performance = Measured }),
        ("vr-stopped", new { pending = true, stopped = true, session = new { workerAlive = true, mode = "Headset", runtime = "VDXR" }, status = new { state = 1 } }),
        ("desktop", new { pending = true, session = new { workerAlive = true, mode = "Desktop" }, status = new { state = 1 } }),
        ("recovery", new { pending = true, session = new { workerAlive = false, mode = "Desktop" } }),
    ];

    private static void Window(string root, SessionClient client)
    {
        var app = W.Application.Current ?? new W.Application { ShutdownMode = W.ShutdownMode.OnExplicitShutdown };
        Theme.Apply(app.Resources, dark: true, contrast: false);
        Contrast();
        var saved = new Choices("s15", "circuits/brands_hatch/route_2", Laps: 3) { LaunchMode = "Race", Opponents = 5, OpponentCars = "class" };
        var approvals = 0;
        var shell = new Shell(client, (_, _) => Task.FromResult<AppRelease?>(null)) { Present = view => { Check(view.Title == "Switch to Advanced mode"); approvals++; } }; // Answers Cancel.
        var host = new W.Window { Content = shell }; // Never shown. Theme changes reach the content through it.
        M.VisualTreeHelper.SetRootDpi(shell, new(Scale, Scale));
        try
        {
            var logo = (BitmapSource)Part<C.Image>(shell, "Logo").Source; Check(logo.PixelWidth >= 128); // A missing WPF image fails silently.
            shell.SetContent(Cars, Tracks, saved);
            Rules(shell, saved);
            Names(shell);
            Messages(shell);
            Editing(shell, client, saved);
            Check(!shell.Advanced && approvals == 0);
            var view = Part<C.CheckBox>(shell, "LauncherView"); Toggle(view);
            Check(approvals == 1 && !shell.Advanced && view.IsChecked == false); // Cancelled approval keeps Simple.
            Pictures(root, shell, saved, app);
            CustomTrackStates(root, client, shell, saved);
            FoldedGroups(client, saved);
        }
        finally { host.Content = null; host.Close(); shell.Close(); }
        PageTests.Run(root, client, app);
    }

    private static M.Color Rgb(int value) => M.Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    internal static readonly (string Name, (M.Color, M.Color, M.Color, M.Color, M.Color) Colours)[] ContrastThemes =
    [
        ("Aquatic", (Rgb(0x202020), Rgb(0xFFFFFF), Rgb(0x8EE3F0), Rgb(0x263B50), Rgb(0xA6A6A6))), ("Desert", (Rgb(0xFFFAEF), Rgb(0x3D3D3D), Rgb(0x903909), Rgb(0xFFF5E3), Rgb(0x676767))),
        ("Dusk", (Rgb(0x2D3236), Rgb(0xFFFFFF), Rgb(0xA1BFDE), Rgb(0x212D3B), Rgb(0xA6A6A6))), ("Night sky", (Rgb(0x000000), Rgb(0xFFFFFF), Rgb(0xD6B4FD), Rgb(0x2B2B2B), Rgb(0xA6A6A6))),
    ];

    // The colours keep text readable in both themes: 4.5 for text, 3 for control edges.
    private static void Contrast()
    {
        static double Light(M.Color c) { static double L(byte v) { var s = v / 255d; return s <= .04045 ? s / 12.92 : Math.Pow((s + .055) / 1.055, 2.4); } return .2126 * L(c.R) + .7152 * L(c.G) + .0722 * L(c.B); }
        static double Ratio(M.Color a, M.Color b) { double x = Light(a), y = Light(b); return (Math.Max(x, y) + .05) / (Math.Min(x, y) + .05); }
        foreach (var dark in new[] { false, true })
        {
            var c = Theme.Colours(dark, contrast: false);
            foreach (var back in new[] { "Surface", "Cell", "Side", "Tint" }) foreach (var text in new[] { "Ink", "Muted", "Accent" }) Check(Ratio(c[text], c[back]) >= 4.5);
            Check(Ratio(c["OnAccent"], c["Accent"]) >= 4.5 && Ratio(c["OnGo"], c["Go"]) >= 4.5 && Ratio(c["OnGo"], c["GoHover"]) >= 4.5);
            foreach (var back in new[] { "Surface", "Cell" }) Check(Ratio(c["Edge"], c[back]) >= 3);
        }
        // The contrast themes Windows 11 comes with.
        var chosen = Theme.Chosen;
        foreach (var (name, theme) in ContrastThemes)
        {
            Theme.Chosen = () => theme; var c = Theme.Colours(true, contrast: true);
            if (Ratio(c["Ink"], c["Surface"]) < 4.5 || Ratio(c["Accent"], c["Surface"]) < 4.5 || Ratio(c["OnAccent"], c["Accent"]) < 4.5 || Ratio(c["Off"], c["Surface"]) < 3) throw new Exception("Launcher window: unreadable in the contrast theme " + name);
        }
        Theme.Chosen = chosen;
        Check(Theme.Colours(true, contrast: true).Keys.Order().SequenceEqual(Theme.Colours(true, contrast: false).Keys.Order()));
    }

    // Every action and editor is allowed exactly when LauncherState says so.
    private static void Rules(Shell shell, Choices saved)
    {
        foreach (var (name, status) in Statuses)
            foreach (var mode in new[] { "Normal", "Online", "Practice", "Race" })
                foreach (var track in new[] { saved.Track, "p2p/okutama/route_1" })
                    foreach (var custom in new[] { false, true })
                        foreach (var advanced in new[] { false, true })
                        {
                            shell.Draft.Load(saved with { LaunchMode = mode, Track = track, CustomTracks = custom });
                            shell.SetAdvanced(advanced); shell.SetStatus(Json(status));
                            Lay(shell, 1200, 860);
                            var now = shell.Now;
                            void Is(string control, bool enabled)
                            {
                                var part = Part<W.FrameworkElement>(shell, control);
                                if (part.IsEnabled != enabled) throw new Exception($"Launcher window: {control} enabled={part.IsEnabled} for {name}, {mode}, {track}, custom={custom}, advanced={advanced}.");
                            }
                            Is("LaunchDesktop", now.CanLaunch); Is("LaunchVR", now.CanLaunchVr); Is("BarLaunchDesktop", now.CanLaunch); Is("BarLaunchVR", now.CanLaunchVr);
                            Is("StopVR", now.CanStopVr); Is("BarStopVR", now.CanStopVr); Is("EndSession", now.CanEndSession); Is("BarEndSession", now.CanEndSession);
                            Is("RestoreOriginalFiles", now.CanRecover); Is("BarRestoreOriginalFiles", now.CanRecover); Is("RefreshHeadset", now.CanRefreshHeadset);
                            Is("SaveSettings", now.CanSave && shell.Draft.Unsaved); Is("OpenLogs", true); Is("HelpAbout", true);
                            Is("LaunchMode", now.CanChangeSession); Is("Runtime", now.CanChangeSession);
                            foreach (var control in new[] { "PracticeEvent", "PracticeTrack", "PracticeCar", "CarSearch" }) Is(control, now.CanChangeEvent);
                            Is("Conditions", now.CanChangeConditions); Is("Laps", now.CanChangeLaps); Is("Opponents", now.CanChangeOpponents); Is("OpponentCars", now.CanChangeOpponents);
                            Is("CustomTracks", now.Editable);
                            // What cannot be used now is replaced by what can: launch, stop and end, or recovery.
                            bool shown(string control) => Part<W.FrameworkElement>(shell, control).IsVisibleIn(shell);
                            Check(shown("LaunchVR") == (!now.Active && !now.Pending) && shown("EndSession") == now.Active && shown("RestoreOriginalFiles") == (now.Pending && !now.Active));
                            now = now with { Advanced = false }; // The Drive page leaves out what the launch mode does not use.
                            Check(shown("StockTracks") == now.ShowStockTracks && shown("Opponents") == now.ShowOpponents && shown("PracticeCar") == now.ShowEvent);
                            Check(shown("CustomTrackList") == (custom && now.ShowEvent));
                        }
        shell.SetAdvanced(false); shell.Draft.Load(saved); shell.SetStatus(Json(Statuses[0].Status));
    }

    // Tooltips and marks belong to a control by its name, and every control says what it is.
    private static void Names(Shell shell)
    {
        string[] names = ["LaunchMode", "PracticeEvent", "PracticeTrack", "Conditions", "CarSearch", "PracticeCar", "Opponents", "OpponentCars", "Laps", "Runtime", "CustomTracks", "CustomTrackList", "CustomTrackDownloads",
            "CustomTrackLayout", "CustomTrackConditions", "CustomTrackHighQuality", "BuildCustomTrack", "InstallAllLayouts", "ChooseCustomTrackSource", "ManageCustomTrack", "RebuildCustomTrack",
            "ManageCustomTrackSource", "UninstallCustomTrack", "StopCustomTrack", "LaunchDesktop", "LaunchVR", "SaveSettings", "RestoreOriginalFiles", "StopVR", "EndSession", "OpenLogs",
            "HelpAbout", "UpdateAvailable", "SessionStatus", "SessionNotice", "RefreshHeadset", "VrResolutionSummary", "LastVrPerformance", "LauncherView"];
        foreach (var name in names)
        {
            var part = Part<W.FrameworkElement>(shell, name);
            if (LauncherTips.Text.TryGetValue(name, out var tip)) Check(Equals(part.ToolTip, tip) && W.Automation.AutomationProperties.GetHelpText(part) == tip);
        }
        foreach (var control in All(shell).OfType<C.Control>().Where(c => c is C.Primitives.Selector or C.Slider or C.TextBox && c.TemplatedParent is null))
            if (W.Automation.AutomationProperties.GetName(control).Length == 0) throw new Exception("Launcher window: no accessible name for " + control.Name);
    }

    // Both messages can be selected and copied, for a report, and a refresh keeps the selection.
    private static void Messages(Shell shell)
    {
        const string text = "Game exception recorded; inspect engine-faults.txt in: C:\\Users\\Driver & tester\\GRID2VR\\logs\\20261029-115519-843";
        ILaunchWindow launching = shell; launching.SetState(text); launching.SetNotice(text); Lay(shell, 1200, 860);
        foreach (var name in new[] { "SessionStatus", "SessionNotice" })
        {
            var box = Part<C.TextBox>(shell, name); box.Select(5, 20); shell.Refresh();
            Check(box is { IsReadOnly: true, Text: text, SelectionStart: 5, SelectionLength: 20 } && box.IsVisibleIn(shell));
        }
        launching.SetNotice(""); shell.SetStatus(Json(Statuses[0].Status));
    }

    // The controls edit the draft, and nothing is written until Save settings.
    private static void Editing(Shell shell, SessionClient client, Choices saved)
    {
        client.Save(saved); shell.Draft.Load(client.Load()); Lay(shell, 1200, 860);
        Check(!shell.Draft.Unsaved);
        Part<C.RadioButton>(shell, "ModePractice").IsChecked = true; Check(shell.Draft.Current.LaunchMode == "Practice" && shell.Draft.Unsaved);
        Part<C.RadioButton>(shell, "ModeRace").IsChecked = true; Check(!shell.Draft.Unsaved);
        Toggle(Part<C.CheckBox>(shell, "CustomTracks")); Check(shell.Draft.Current.CustomTracks && shell.Draft.Unsaved); Toggle(Part<C.CheckBox>(shell, "CustomTracks")); Check(!shell.Draft.Unsaved);
        Part<C.ComboBox>(shell, "PracticeEvent").SelectedItem = shell.Draft.Events.Single(e => e.Id == "cities/chicago"); Check(shell.Draft.Current.Track == "cities/chicago/route_0");
        Part<C.Slider>(shell, "Laps").Value = 7; Part<C.Slider>(shell, "Opponents").Value = 2; Check(shell.Draft.Current is { Laps: 7, Opponents: 2 });
        Part<C.ComboBox>(shell, "OpponentCars").SelectedIndex = 1; Check(shell.Draft.Current.OpponentCars == "mixed");
        // Searching never changes the car; a list without it shows no selection.
        var search = Part<C.TextBox>(shell, "CarSearch"); var list = Part<C.ListBox>(shell, "PracticeCar");
        search.Text = "zenvo"; Check(shell.Draft.Current.Car == "s15" && list.Items.Count == 1 && list.SelectedItem is null);
        list.SelectedIndex = 0; Check(shell.Draft.Current.Car == "zon");
        search.Text = ""; Check(list.Items.Count == Cars.Length && ((ContentItem)list.SelectedItem!).Id == "zon");
        Check(client.Load() == saved);
        Click(Part<C.Button>(shell, "SaveSettings"));
        Check(!shell.Draft.Unsaved && client.Load() == shell.Draft.Current && client.Load() is { Car: "zon", Laps: 7, Track: "cities/chicago/route_0" } && shell.NoticeText.StartsWith("Settings saved.", StringComparison.Ordinal));
        // A refresh while a list is open must not replace it.
        var tracks = Part<C.ComboBox>(shell, "PracticeTrack"); var source = tracks.ItemsSource; shell.SetStatus(Json(Statuses[0].Status)); Check(ReferenceEquals(source, tracks.ItemsSource));
        // A saved custom track that is not listed is never replaced silently.
        shell.Draft.Load(saved with { CustomTracks = true, CustomTrack = "circuits/g2vr_unknown/route_0" }); shell.Refresh();
        Check(shell.CustomTrack is null && shell.CustomTrackBlock.StartsWith("Choose a custom track", StringComparison.Ordinal) && !shell.Now.CanLaunch && !shell.Draft.Unsaved);
        shell.Draft.Load(saved);
    }

    private static void Pictures(string root, Shell shell, Choices saved, W.Application app)
    {
        shell.Draft.Load(saved); shell.Act(() => { }); FitsEverywhere(shell, "Drive");
        foreach (var dark in new[] { true, false })
        {
            Theme.Apply(app.Resources, dark, contrast: false); var theme = dark ? "dark" : "light";
            foreach (var (width, height) in new[] { (1180, 1010), (900, 720), (560, 720) }) Save(root, shell, width, height, $"drive-{theme}-{width}");
        }
        Theme.Apply(app.Resources, dark: true, contrast: true); Save(root, shell, 1180, 1010, "contrast"); // The colours chosen in Windows.
        Theme.Apply(app.Resources, dark: true, contrast: false);
        Save(root, shell, 460, 560, "smallest"); Save(root, shell, 1900, 1010, "wide");
        ILaunchWindow launching = shell;
        launching.OpenProgress(true);
        foreach (var step in new[] { "Checking the VR headset…", "Starting the launch worker…", "Preparing session…", "Waiting for the game engine…", "Waiting for the headset and tracking. Put on your headset…" }) launching.ShowProgress(new(step));
        Check(shell.Progress!.Done.Count() == 5 && shell.Progress.Current.StartsWith("Waiting for the headset", StringComparison.Ordinal));
        Save(root, shell, 1180, 820, "starting"); Save(root, shell, 560, 720, "starting-narrow");
        launching.ShowProgress(new("Preparing session…")); Check(shell.Progress.Current == "Preparing session…" && shell.Progress.Done.Count() == 5); // An earlier state again: no repeated row.
        launching.ShowProgress(new("Tracking was lost.", Failed: true)); launching.SetNotice("Tracking was lost."); Check(shell.Progress is null);
        foreach (var (name, status) in Statuses.Where(s => s.Name is "vr" or "recovery")) { shell.SetStatus(Json(status)); Save(root, shell, 1180, 820, name); Save(root, shell, 560, 720, name + "-narrow"); }
        shell.SetStatus(Json(Statuses[0].Status)); shell.Act(() => { });
        shell.Draft.Edit(c => c with { LaunchMode = "Normal" }); Save(root, shell, 1180, 820, "normal");
        shell.Draft.Load(saved);
        Toggle(Part<C.Primitives.ToggleButton>(shell, "SessionToggle")); Save(root, shell, 560, 720, "session-narrow"); Check(!Part<W.FrameworkElement>(shell, "PageScroll").IsVisibleIn(shell)); Toggle(Part<C.Primitives.ToggleButton>(shell, "SessionToggle"));
    }

    // Every custom track in every state shows its words and exactly the actions that are possible.
    private static void CustomTrackStates(string root, SessionClient client, Shell shell, Choices saved)
    {
        var built = new DateTime(2026, 11, 5, 14, 30, 0); var folder = Path.Combine(client.Root, "custom-pack");
        CustomTrackPack Pack(CustomTrackSource source, bool all, bool high)
        {
            var pack = Path.Combine(folder, $"{source.Pack}-{all}");
            foreach (var condition in all ? source.Conditions : [])
            {
                var set = Path.Combine([pack, "presets", condition.Lighting, "tracks", "locations", .. source.Id.Split('/')[..2]]);
                Directory.CreateDirectory(set); File.WriteAllText(Path.Combine(set, "lighting_day.xml"), "");
            }
            return new(pack, 512L << 20, built, high, new string('a', 64));
        }
        shell.Draft.Load(saved with { CustomTracks = true }); shell.SetStatus(Json(Statuses[0].Status));
        var compared = 0;
        foreach (var source in CustomTracks.Supported)
            foreach (var installed in new[] { null, Pack(source, false, false), Pack(source, true, true) })
                foreach (var from in new[] { null, "D:\\games\\source" })
                    foreach (var download in new[] { null, CustomTracks.Downloads.GetValueOrDefault(source.Pack) })
                        foreach (var update in new[] { false, true })
                        {
                            var status = new CustomTrackStatus(source, from, installed, update, download);
                            if (!CustomTracks.Listed(source, status)) continue;
                            // Coming from another track, as when a player picks this one.
                            var before = CustomTracks.Supported[source == CustomTracks.Supported[0] ? 1 : 0]; shell.Library.Preview(new(before, null, null)); shell.SelectCustomTrack(before);
                            shell.Library.Preview(status); shell.SelectCustomTrack(source); shell.Refresh();
                            var text = new CustomTrackText(source, status); var pack = source.Kind == CustomTrackKind.Pack; var there = installed is not null;
                            var found = CustomTracks.Available(status).Select(c => c.Id).ToArray(); var pending = CustomTracks.PendingLayouts(source, CustomTracks.Supported.Select(s => shell.Library.Status(s)).OfType<CustomTrackStatus>().ToDictionary(s => s.Source.Id));
                            foreach (var condition in source.Conditions)
                            {
                                shell.Edit(c => c with { CustomConditions = condition.Id });
                                Check(shell.CustomTrack == source && shell.CustomCondition == (found.Contains(condition.Id) ? condition.Id : found[0]));
                                Check(shell.CustomTrackBlock == (there ? "" : $"{(pack ? "Install" : "Build and install")} {source.RouteLabel} first, or turn CUSTOM tracks off."));
                                void Is(string name, bool shown, string words, bool enabled = true)
                                {
                                    var part = Part<W.FrameworkElement>(shell, name); var said = part is C.TextBlock block ? block.Text : (string)((C.ContentControl)part).Content;
                                    if (part.Visibility == W.Visibility.Visible != shown || shown && (said != words || part.IsEnabled != enabled)) throw new Exception($"Launcher window: {name} is wrong for {status}: '{said}' {part.Visibility} {part.IsEnabled}, expected '{words}' {shown} {enabled}.");
                                    compared++;
                                }
                                Is("CustomTrackTitle", true, source.Venue ?? source.Label); Is("CustomTrackDescription", true, source.Description);
                                Is("CustomTrackStatus", true, there ? update ? "Installed · Update available" : "Installed · Ready offline" : from is null && download is null ? "Needs " + source.SourceName : "Not installed");
                                Is("CustomTrackHint", true, text.Hint(installed?.HighQuality == true));
                                Is("BuildCustomTrack", !there || update, text.Install, from is not null || download is not null); Is("InstallAllLayouts", pending.Length > 0, "Install all layouts…");
                                Is("ChooseCustomTrackSource", !there, text.Choose); Is("ManageCustomTrack", there, text.Manage); Is("StopCustomTrack", false, "");
                                Is("CustomTrackHighQuality", !pack, "Build with high quality assets");
                            }
                        }
        Check(compared > 2000);
        // Commit keeps only conditions the installed track has.
        var misty = CustomTracks.PackSource("misty_loch")!; shell.Library.Preview(new(misty, "D:\\games\\assettocorsa", Pack(misty, true, false))); shell.SelectCustomTrack(misty);
        shell.Edit(c => c with { CustomConditions = "evening" }); Check(((ILaunchWindow)shell).Commit().CustomConditions == "evening");
        shell.Library.Preview(new(misty, "D:\\games\\assettocorsa", Pack(misty, false, false))); Check(((ILaunchWindow)shell).Commit().CustomConditions == "day");
        shell.Library.Preview(new(misty, "D:\\games\\assettocorsa", Pack(misty, true, false))); shell.Edit(c => c with { CustomConditions = "evening" });
        // Laps follow the custom track, whatever stock track is kept behind it.
        shell.Draft.Load(shell.Draft.Current with { Track = "p2p/okutama/route_1" }); Check(!shell.Now.PointToPoint && shell.Now.CanChangeLaps && shell.Now.CanLaunchVr);
        shell.Draft.Load(shell.Draft.Current with { Track = saved.Track }); shell.Refresh();
        Save(root, shell, 1180, 1240, "custom"); Save(root, shell, 560, 1240, "custom-narrow");
        var spillway = CustomTracks.PackSource("spillway_nine")!; shell.Library.Preview(new(spillway, null, null, Download: CustomTracks.Downloads["spillway_nine"])); shell.SelectCustomTrack(spillway); Save(root, shell, 1180, 1240, "custom-download");
        TrackGroups(root, shell, spillway);
        shell.Library.Preview(new(spillway, null, null, Download: CustomTracks.Downloads["spillway_nine"]), working: true); shell.Refresh();
        Part<CustomTracksView>(shell, "Custom").ShowProgress(62, "Installed 30/91: overlay/tracks/locations/circuits/g2vr_spillway_nine/route_0/track.jpk");
        Check(!shell.Now.CanLaunch && shell.CustomTrackBlock.StartsWith("Wait for the custom track", StringComparison.Ordinal) && Part<C.Button>(shell, "StopCustomTrack") is { Visibility: W.Visibility.Visible, IsEnabled: true });
        Save(root, shell, 1180, 1240, "custom-installing");
    }

    // Each group of custom tracks folds by its heading, which then names the chosen track. Nothing else changes.
    private static void TrackGroups(string root, Shell shell, CustomTrackSource chosen)
    {
        var manual = Part<C.Expander>(shell, "ManualTracks"); var downloads = Part<C.Expander>(shell, "DownloadTracks");
        var list = Part<C.ListBox>(shell, "CustomTrackList"); var offered = Part<C.ListBox>(shell, "CustomTrackDownloads");
        void Is(bool manualOpen, bool downloadsOpen, string manualChoice, string downloadsChoice)
        {
            Lay(shell, 1180, 1240);
            Check(list.IsVisibleIn(shell) == manualOpen && offered.IsVisibleIn(shell) == downloadsOpen && manual.IsVisibleIn(shell) && downloads.IsVisibleIn(shell));
            Check(Equals(manual.Tag, manualChoice) && Equals(downloads.Tag, downloadsChoice) && shell.Folded.Count == (manualOpen ? 0 : 1) + (downloadsOpen ? 0 : 1));
        }
        var draft = shell.Draft.Current; Is(true, true, "", ""); Check(list.SelectedItem is null && offered.SelectedItem is not null);
        Fold(downloads); Is(true, false, "", "Spillway Nine"); Save(root, shell, 1180, 1240, "custom-folded"); Save(root, shell, 560, 1240, "custom-folded-narrow");
        Check(W.Automation.AutomationProperties.GetName(downloads) == "In-app download, Spillway Nine" && W.Automation.AutomationProperties.GetName(manual) == "Manual install");
        Fold(manual); Is(false, false, "", "Spillway Nine"); Save(root, shell, 1180, 1240, "custom-folded-both"); Check(shell.CustomTrack == chosen && shell.Draft.Current == draft);
        Fold(manual); list.SelectedIndex = 0; Is(true, false, "", ""); Check(shell.CustomTrack == CustomTracks.Supported[0] && offered.SelectedItem is null);
        Fold(downloads); Is(true, true, "", ""); offered.SelectedIndex = offered.Items.Count - 1;
        Check(list.SelectedItem is null && shell.CustomTrack == shell.Library.Layouts(chosen).First(shell.Library.Installed)); // One that is installed comes first.
        Check(offered.SelectedItem!.ToString()!.StartsWith("Spillway Nine, 3 layouts, ", StringComparison.Ordinal));
        shell.SelectCustomTrack(chosen);
    }
    private static void Fold(C.Expander group) => Toggle((C.Primitives.ToggleButton)group.Template.FindName("HeaderSite", group));

    // The window remembers folded groups at once, and starts with those 0.2.38 saved.
    private static void FoldedGroups(SessionClient client, Choices saved)
    {
        var path = Path.Combine(client.Artifacts, "launcher-window.json"); File.WriteAllText(path, "{\"Width\":1100,\"Height\":810,\"CollapsedSections\":\"In-app Download|VR HUD\"}");
        void With(Action<Shell> act)
        {
            var window = new ShellWindow(client, new Shell(client, (_, _) => Task.FromResult<AppRelease?>(null)), passive: true); // Never shown.
            try { window.Shell.SetContent(Cars, Tracks, saved with { CustomTracks = true }); foreach (var pack in CustomTracks.Downloads) window.Shell.Library.Preview(new(CustomTracks.PackSource(pack.Key)!, null, null, Download: pack.Value)); window.Shell.Refresh(); Lay(window.Shell, 1180, 1240); act(window.Shell); }
            finally { window.Leave(); }
        }
        With(shell =>
        {
            Check(!Part<C.Expander>(shell, "DownloadTracks").IsExpanded && Part<C.Expander>(shell, "ManualTracks").IsExpanded);
            Fold(Part<C.Expander>(shell, "ManualTracks")); Fold(Part<C.Expander>(shell, "DownloadTracks"));
            Check(client.LoadWindow() is { Width: 1100, Height: 810, CollapsedSections: "Manual install|VR HUD" });
        });
        With(shell => { Check(!Part<C.Expander>(shell, "ManualTracks").IsExpanded && Part<C.Expander>(shell, "DownloadTracks").IsExpanded); Fold(Part<C.Expander>(shell, "ManualTracks")); });
        Check(client.LoadWindow().CollapsedSections == "VR HUD"); File.Delete(path);
    }

    internal const double Scale = 1.5; // As on a display set to 150%.
    // Everything fits at every width the window lays out differently, on displays set to 100, 150 and 200%.
    internal static void FitsEverywhere(W.FrameworkElement view, string name)
    {
        foreach (var scale in new[] { 1, 2, Scale })
        {
            foreach (var width in new[] { 460, 900, 1320 })
            {
                SetScale(view, scale); Lay(view, width, 900); SetScale(view, scale); Lay(view, width, 900); // Parts first shown at this width follow the second time.
                if (All(view).OfType<W.FrameworkElement>().FirstOrDefault(p => p.IsVisibleIn(view) && M.VisualTreeHelper.GetDpi(p).DpiScaleX != scale) is { } other) throw new Exception($"Launcher window {name}: {other.GetType().Name} {other.Name} is not drawn at {scale:0%}.");
                Fits(view, $"{name} {width} at {scale:0%}");
            }
        }
    }

    // As a window does on another display. WPF stops at a part that has the new scale already, whatever is inside it, so all get another one first.
    private static void SetScale(W.FrameworkElement view, double scale)
    {
        M.VisualTreeHelper.SetRootDpi(view, new(3, 3)); M.VisualTreeHelper.SetRootDpi(view, new(scale, scale));
        foreach (var part in All(view).OfType<W.UIElement>()) part.InvalidateMeasure();
    }

    internal static void Lay(W.FrameworkElement view, double width, double height)
    {
        view.UpdateLayout(); // Finishes earlier changes first, as WPF does in a window.
        view.Measure(new(width, height)); view.Arrange(new(0, 0, width, height)); view.UpdateLayout();
        view.Dispatcher.Invoke(() => { }, W.Threading.DispatcherPriority.ContextIdle); view.UpdateLayout();
    }

    internal static void Save(string root, W.FrameworkElement view, int width, int height, string name)
    {
        Lay(view, width, height); Lay(view, width, height);
        Fits(view, name);
        var image = new RenderTargetBitmap((int)(width * Scale), (int)(height * Scale), 96 * Scale, 96 * Scale, M.PixelFormats.Pbgra32); image.Render(view);
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4]; image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        Check(pixels.Chunk(4).Select(p => BitConverter.ToInt32(p)).Distinct().Take(200).Count() == 200); // Not blank.
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(root, "build", $"launcher-{name}.png")); encoder.Save(file);
    }

    // Nothing sticks out sideways, and no button cuts its caption off.
    private static void Fits(W.FrameworkElement view, string name)
    {
        foreach (var part in All(view).OfType<W.FrameworkElement>().Where(p => p.IsVisibleIn(view) && p.ActualWidth > 0 && p is C.TextBlock or C.Control))
        {
            var area = part.TransformToAncestor(view).TransformBounds(new(0, 0, part.ActualWidth, part.ActualHeight));
            if (area.Left < -.6 || area.Right > view.ActualWidth + .6) throw new Exception($"Launcher window {name}: {part.GetType().Name} {part.Name} is outside the window at {area}.");
            if (part is C.TextBlock { TextTrimming: W.TextTrimming.None, TextWrapping: W.TextWrapping.NoWrap, Text.Length: > 0 } text)
            {
                // Its own room, or that of the button around it, holds the whole line.
                var copy = new C.TextBlock { Text = text.Text, FontFamily = text.FontFamily, FontSize = text.FontSize, FontWeight = text.FontWeight, UseLayoutRounding = text.UseLayoutRounding };
                M.VisualTreeHelper.SetRootDpi(copy, M.VisualTreeHelper.GetDpi(view)); copy.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
                if (text.ActualWidth + 1.1 < copy.DesiredSize.Width) throw new Exception($"Launcher window {name}: text is cut off: {text.Text}");
                if (text.TemplatedParent is C.ContentPresenter { TemplatedParent: C.Primitives.ButtonBase button } && copy.DesiredSize.Width > button.ActualWidth + .6) throw new Exception($"Launcher window {name}: caption is cut off: {text.Text}, {copy.DesiredSize.Width} in {button.ActualWidth}");
            }
            // Wrapped text gets the height its lines need.
            if (part is C.TextBlock { TextWrapping: W.TextWrapping.Wrap, Text.Length: > 0 } lines && double.IsInfinity(lines.MaxHeight))
            {
                var copy = new C.TextBlock { Text = lines.Text, TextWrapping = lines.TextWrapping, FontFamily = lines.FontFamily, FontSize = lines.FontSize, FontWeight = lines.FontWeight, LineHeight = lines.LineHeight, UseLayoutRounding = lines.UseLayoutRounding };
                M.VisualTreeHelper.SetRootDpi(copy, M.VisualTreeHelper.GetDpi(view)); copy.Measure(new(lines.ActualWidth + 1, double.PositiveInfinity)); // Rounded widths are up to a pixel short.
                if (lines.ActualHeight + 1.1 < copy.DesiredSize.Height) throw new Exception($"Launcher window {name}: only {lines.ActualHeight} of {copy.DesiredSize.Height} high at width {lines.ActualWidth}: {lines.Text}");
            }
        }
    }

    internal static IEnumerable<W.DependencyObject> All(W.DependencyObject root)
    {
        for (var i = 0; i < M.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = M.VisualTreeHelper.GetChild(root, i); yield return child;
            foreach (var inner in All(child)) yield return inner;
        }
    }
    internal static bool IsVisibleIn(this W.FrameworkElement part, W.DependencyObject root)
    {
        for (W.DependencyObject? item = part; item is not null; item = M.VisualTreeHelper.GetParent(item)) { if (item is W.UIElement { Visibility: not W.Visibility.Visible }) return false; if (item == root) return true; }
        return false;
    }
    // By name anywhere in the window, also while hidden.
    internal static T Part<T>(W.DependencyObject root, string name) where T : class
    {
        static W.DependencyObject? Find(W.DependencyObject at, string name)
        {
            if (at is W.FrameworkElement { Name: var found } && found == name) return at;
            foreach (var child in W.LogicalTreeHelper.GetChildren(at).OfType<W.DependencyObject>().Concat(at is W.FrameworkElement { ContextMenu: { } menu } ? [menu] : [])) if (Find(child, name) is { } hit) return hit;
            return null;
        }
        return Find(root, name) as T ?? throw new Exception("Launcher window control missing: " + name);
    }
    // As a screen reader or voice control does it: the box changes without a click.
    internal static void Toggle(C.Primitives.ToggleButton box) => ((W.Automation.Provider.IToggleProvider)W.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(box)).Toggle();
    internal static void Click(C.Primitives.ButtonBase button) => button.RaiseEvent(new W.RoutedEventArgs(C.Primitives.ButtonBase.ClickEvent));
}
