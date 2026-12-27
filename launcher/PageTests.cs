using System.Runtime.CompilerServices;
using System.Text.Json;
using GRID2VR.Wpf;
using static GRID2VR.ShellTests;
using W = System.Windows;
using C = System.Windows.Controls;

namespace GRID2VR;

// The Graphics, Cockpit, Controls, Career and System pages: every control changes exactly its own
// setting, everything can be saved and reaches the launch, and only what is possible is offered.
internal static class PageTests
{
    private static void Check(bool value, [CallerArgumentExpression(nameof(value))] string? expression = null)
    { if (!value) throw new Exception("Launcher pages regression failed: " + expression); }

    private static readonly string[] settingsPages = ["Graphics", "Cockpit", "Controls", "Career", "System"];
    // The setting a control changes, where it has another name.
    private static readonly Dictionary<string, string> settings = new(StringComparer.Ordinal)
    {
        ["VrMSAA"] = nameof(GraphicsOptions.VrMsaa), ["DesktopMSAA"] = nameof(GraphicsOptions.DesktopMsaa),
        ["SeatHeight"] = nameof(SeatOffset.Height), ["SeatForward"] = nameof(SeatOffset.Forward), ["SeatRight"] = nameof(SeatOffset.Right),
        ["DesktopCockpitFov"] = nameof(SeatAlignment.DesktopFov), ["DesktopSeatPosition"] = nameof(SeatAlignment.ApplyToDesktop), ["InGameSeatAdjustment"] = nameof(SeatAlignment.InGameSeat),
    };

    // What the settings are after each change, kept beside the window that is tested.
    private sealed class Expected(Choices choices, SeatAlignment seats)
    {
        public Choices Choices { get; set; } = choices;
        public SeatAlignment Seats { get; } = seats.Copy();
        public string SeatCar { get; set; } = choices.Car;
        public void Change(string control, object value)
        {
            var name = settings.GetValueOrDefault(control, control);
            if (typeof(SeatOffset).GetProperty(name) is not null) Seats.Set(SeatCar, With(Seats.For(SeatCar), name, value));
            else if (typeof(SeatAlignment).GetProperty(name) is not null) Put(Seats, name, value);
            else if (typeof(Choices).GetProperty(name) is not null) Choices = With(Choices, name, value);
            else Choices = Choices with { Graphics = With(Choices.Graphics, name, value) };
        }
        private static T With<T>(T from, string name, object value) where T : class { var copy = (T)typeof(T).GetMethod("<Clone>$")!.Invoke(from, null)!; Put(copy, name, value); return copy; }
        private static void Put(object target, string name, object value)
        {
            var property = target.GetType().GetProperty(name) ?? throw new Exception("Launcher pages: no setting is called " + name);
            property.SetValue(target, Convert.ChangeType(value, Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType, System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    internal static void Run(string root, SessionClient main, W.Application app)
    {
        rootFolder = root;
        var client = new SessionClient(Path.Combine(main.Root, "settings-pages")); Directory.CreateDirectory(client.Root);
        var saves = Path.Combine(client.Root, "game-saves"); Directory.CreateDirectory(saves); File.WriteAllBytes(Path.Combine(saves, "savegame@profile0#1234567890"), new byte[4096]);
        var store = new ProfileStore(client.Root, () => { }, () => saves);
        var offers = new Queue<AppRelease?>();
        var shell = new Shell(client, (_, _) => Task.FromResult(offers.Count > 0 ? offers.Dequeue() : null), store);
        shell.Present = view => throw new Exception("Unexpected question: " + view.Title);
        var host = new W.Window { Content = shell };
        W.Media.VisualTreeHelper.SetRootDpi(shell, new(Scale, Scale));
        var saved = new Choices("s15", "circuits/brands_hatch/route_2", Laps: 3) { LaunchMode = "Race", Opponents = 5, OpponentCars = "class", CustomTrack = CustomTracks.Supported[0].Id, CustomConditions = "day" };
        try
        {
            client.Save(saved); shell.SetContent(Cars, Tracks, client.Load()); shell.SetAdvanced(true); shell.SetStatus(Json(Statuses[0].Status));
            Settings(shell, saved);
            Presets(shell, saved);
            Saving(shell, client);
            Rules(shell);
            Simple(shell);
            Seats(shell, client);
            Careers(shell, store);
            Layers(shell, client);
            Updating(shell, client, offers);
            Help(root, shell, offers, app);
            TrackQuestions(shell);
            Dialogs(root, client);
            ControlsPageTests.Run(root, shell, client);
            shell.Draft.Load(saved with { ChaseFreeLook = true, ForceFeedbackOverride = true, RecenterDevice = ControlsPageTests.RecenterButton }); shell.Draft.LoadSeats(new()); shell.Draft.LoadDriving(ControlsPageTests.Example()); shell.Act(() => { });
            Lists(shell);
            Marks(shell);
            Pictures(root, shell, app);
        }
        finally { host.Content = null; host.Close(); shell.Close(); }
    }

    // Named controls of a page, without what their templates or parts are made of.
    private static IEnumerable<W.FrameworkElement> Named(W.DependencyObject root)
    {
        foreach (var child in W.LogicalTreeHelper.GetChildren(root).OfType<W.FrameworkElement>())
        {
            if (child is C.Control and not UpdatesView or SliderField && child.Name.Length > 0) yield return child;
            if (child is not (SliderField or Segments { Tabs: false } or C.ItemsControl)) foreach (var inner in Named(child)) yield return inner;
        }
    }
    private static void Set(C.CheckBox box, bool value) { if (box.IsChecked != value) Toggle(box); }
    internal static void Pick(Segments box, string id) => ((C.Panel)box.Content).Children.Cast<C.RadioButton>().Single(b => (string)b.Tag == id).IsChecked = true;
    private static readonly string[] separate = ["GraphicsPreset", "SeatCar", "StartFrom", "ProfileName", "PageRuntime", "CockpitTextures", "UpdatesAtStartup", "UpdatesExperimental",
        "DrivingEnabled", "DrivingWarnMissing", "SteeringLinearity", "ClutchShiftThreshold", "DrivingTransmission", "DrivingDirectLaunchDevice"]; // ControlsPageTests

    // Operates every control on every page: each changes its own setting and nothing else.
    private static void Settings(Shell shell, Choices saved)
    {
        var compared = 0; var expected = new Expected(saved, shell.Draft.Seats);
        var operated = new HashSet<string>();
        void Same(string control, object value)
        {
            operated.Add(control);
            if (expected.Choices != shell.Draft.Current) throw new Exception($"Launcher pages: {control} = {value} changes other settings than it should.\n{shell.Draft.Current}\n{expected.Choices}");
            if (!expected.Seats.Same(shell.Draft.Seats)) throw new Exception($"Launcher pages: {control} = {value} changes other seat positions than it should.");
            compared++;
        }
        void Changes(string control, object value) { expected.Change(control, value); Same(control, value); }
        Same("Loading", "saved settings");
        foreach (var (page, tab) in places)
        {
            Go(shell, page, tab); Lay(shell, 1200, 900);
            foreach (var control in Named((W.DependencyObject)Part<C.ContentControl>(shell, "Page").Content).Where(c => c.IsVisibleIn(shell) && !separate.Contains(c.Name)).ToArray())
                if (control.IsEnabled) switch (control)
                {
                    case Option box:
                        // The next options need these on, or this one off.
                        bool[] parent = box.Name is "VrCockpit" or "PerformanceDisplay" or "ForceFeedbackOverride" or "ChaseFreeLook" or "MatchWheel" ? [true] : box.Name is "ChaseHorizontalOnly" ? [false] : [];
                        foreach (var value in (bool[])[box.IsChecked != true, box.IsChecked == true, box.IsChecked != true, .. parent]) { Set(box, value); Changes(box.Name, value); }
                        break;
                    case Segments { Tabs: false } box:
                        foreach (var id in ((C.Panel)box.Content).Children.Cast<C.RadioButton>().Select(b => (string)b.Tag).ToArray()) { Pick(box, id); Changes(box.Name, id); }
                        break;
                    case SliderField box:
                        foreach (var value in new[] { box.Minimum, box.Maximum, box.Minimum + box.Step, box.Minimum + box.Step * 9 }) { box.Slider.Value = value; Changes(box.Name, value); }
                        break;
                    case C.ComboBox box:
                        foreach (var item in box.Items.Cast<ContentItem>().Append((ContentItem)box.Items[^1]).ToArray()) { box.SelectedItem = item; Changes(box.Name, item.Id); }
                        break;
                }
        }
        if (compared < 220 || operated.Count < 67) throw new Exception($"Launcher window: only {compared} changes checked, of {string.Join(", ", operated)}.");
        // Another car keeps its own seat, and Reset touches only the car on show.
        shell.Open("Cockpit"); var seat = shell.Draft.Seats; var first = Part<C.ComboBox>(shell, "SeatCar"); Check(((ContentItem)first.SelectedItem).Id == saved.Car);
        first.SelectedItem = Cars.Single(c => c.Id == "zon"); Check(Part<SliderField>(shell, "SeatHeight").Slider.Value == 0);
        expected.SeatCar = "zon"; Part<SliderField>(shell, "SeatHeight").Slider.Value = 12; Changes("SeatHeight", 12);
        Check(seat.Cars.Count == 2); Click(Part<C.Button>(shell, "ResetSeat")); expected.Seats.Cars.Remove("zon"); Same("ResetSeat", ""); Check(seat.Cars.Count == 1 && !Part<C.Button>(shell, "ResetSeat").IsEnabled);
        // A runtime is chosen here and beside every page. A running session keeps the headset query away.
        Go(shell, "System", "SystemVr"); shell.SetStatus(Json(Statuses.Single(s => s.Name == "recovery").Status));
        foreach (var runtime in LauncherModel.Runtimes) { Pick(Part<Segments>(shell, "PageRuntime"), runtime); Changes("Runtime", runtime); Check(((ContentItem)Part<C.ComboBox>(shell, "Runtime").SelectedItem).Id == runtime); }
        shell.SetStatus(Json(Statuses[0].Status));
        // New textures: kept once they are ready, otherwise back to the original ones with the reason.
        shell.Open("Cockpit"); var textures = Part<Segments>(shell, "CockpitTextures"); var present = shell.Present; string? result = null; var problems = new List<string>();
        shell.Present = view => { if (view is CockpitTextureView download) download.Problem = result; else problems.Add(string.Join(" ", All(Drawn(view)).OfType<C.TextBlock>().Select(b => b.Text))); };
        Pick(textures, "Replace"); Changes("CockpitTextures", "Replace"); Check(shell.NoticeText == "New cockpit textures are ready. Save settings or launch to use them.");
        Pick(textures, "Off"); Changes("CockpitTextures", "Off"); Check(shell.NoticeText.StartsWith("Original cockpit textures selected.", StringComparison.Ordinal));
        foreach (var failure in new[] { "", "The download was damaged." })
        {
            result = failure; Pick(textures, "Replace"); Same("CockpitTextures", "failed");
            Check(shell.NoticeText.StartsWith("Cockpit texture setup did not finish.", StringComparison.Ordinal) && problems.Count == (failure.Length > 0 ? 1 : 0) && problems.All(p => p.Contains(failure)));
        }
        result = null; Pick(textures, "Replace"); Changes("CockpitTextures", "Replace"); shell.Present = present;
    }

    // Presets, the recommendation, undo and both defaults change what they say, and say what they changed.
    private static void Presets(Shell shell, Choices saved)
    {
        var graphics = saved.Graphics; var notice = "";
        void Is(string step, bool undo, string? hint = null)
        {
            var preset = GraphicsCatalog.PresetId(graphics); hint ??= LauncherPresentation.PresetHint(preset);
            if (shell.Draft.Current != saved with { Graphics = graphics }) throw new Exception($"Launcher pages: {step} changes other settings than it should.\n{shell.Draft.Current}\n{saved with { Graphics = graphics }}");
            if (Part<C.TextBox>(shell, "GraphicsPresetHint").Text != hint || shell.NoticeText != notice || Part<C.Button>(shell, "UndoGraphicsPreset").IsEnabled != undo || ((ContentItem)Part<C.ComboBox>(shell, "GraphicsPreset").SelectedItem).Id != preset)
                throw new Exception($"Launcher pages: {step} is shown differently.\n'{Part<C.TextBox>(shell, "GraphicsPresetHint").Text}' / '{hint}'\n'{shell.NoticeText}' / '{notice}'\n{shell.Draft.GraphicsUndo is not null} / {undo}, {preset}");
        }
        shell.Draft.Load(saved); Go(shell, "Graphics", "GraphicsHeadset");
        var presets = Part<C.ComboBox>(shell, "GraphicsPreset"); var first = GraphicsCatalog.PresetId(saved.Graphics);
        void Choose(string preset) { presets.SelectedItem = LauncherModel.QualityPresets.Single(p => p.Id == preset); graphics = GraphicsCatalog.ApplyPreset(graphics, preset); notice = LauncherPresentation.PresetNotice(preset); Check(GraphicsCatalog.PresetId(graphics) == preset); }
        foreach (var preset in LauncherModel.QualityPresets.Select(p => p.Id).Where(p => p != "custom" && p != first))
        {
            Choose(preset); Is(preset, undo: true);
            Click(Part<C.Button>(shell, "UndoGraphicsPreset")); graphics = saved.Graphics; notice = "Previous graphics restored. Save settings or launch to keep them."; Is("undo " + preset, undo: false);
        }
        Click(Part<C.Button>(shell, "PotatoPreset")); graphics = GraphicsCatalog.ApplyPreset(graphics, "potato"); notice = LauncherPresentation.PresetNotice("potato"); Is("Potato", undo: true); Check(shell.Draft.GraphicsUndo == saved.Graphics);
        Choose(first); Is("the first preset again", undo: true);
        // A setting edited by hand is never discarded by an older undo.
        Pick(Part<Segments>(shell, "VrMSAA"), "4xmsaa"); graphics = graphics with { VrMsaa = "4xmsaa" }; notice = ""; Is("edit", undo: false); Check(shell.Draft.GraphicsUndo is null);
        var before = shell.Draft.Current; presets.SelectedItem = LauncherModel.QualityPresets.Single(p => p.Id == "custom"); Check(shell.Draft.Current == before); // Custom cannot be chosen.
        // Recommendations: from the measured session, from the graphics card, and one that changes nothing.
        shell.Open("Graphics"); var page = (GraphicsPage)Part<C.ContentControl>(shell, "Page").Content; GpuInfo? gpu = new("Test GPU", 0x10DE, 1, 8192); page.DetectGpu = () => gpu;
        var headset = new HeadsetResolution("VDXR", "Test", 2880, 2984); typeof(Shell).GetProperty("HeadsetResolution")!.SetValue(shell, headset);
        object Used(GraphicsOptions g) => new { vrRenderScale = g.VrRenderScale, vrMsaa = g.VrMsaa, vrFieldOfView = g.VrFieldOfView, vrFieldOfViewCrop = g.VrFieldOfViewCrop };
        var recommended = 0;
        foreach (var measured in new[] { null, Measured })
        {
            shell.SetStatus(Json(new { performance = measured, last = new { graphics = Used(shell.Draft.Current.Graphics) } }));
            Check(shell.Performance is null == measured is null);
            for (var again = 0; again < 2; again++)
            {
                var advice = GraphicsRecommendation.Recommend(headset, gpu, shell.Performance, graphics); var next = GraphicsRecommendation.Apply(graphics, advice);
                notice = LauncherPresentation.RecommendationNotice(advice.Preset, next.VrRenderScale, next != graphics); if (next != graphics) recommended++;
                graphics = next; Click(Part<C.Button>(shell, "RecommendGraphics")); Is("recommendation", undo: true, advice.Reason);
            }
        }
        Check(recommended > 0 && graphics.VrRenderScale == 80);
        Set(Part<Option>(shell, "RearMirrors"), true); Check(shell.Draft.Current.RearMirrors); Click(Part<C.Button>(shell, "GraphicsDefaults"));
        graphics = GraphicsOptions.Defaults; notice = "Graphics defaults restored. Save settings or launch to keep them."; Is("graphics defaults", undo: false); Check(shell.Draft.Current == saved);
        shell.Edit(c => c with { SkipIntro = true, Laps = 9 }); Go(shell, "System", "SystemLauncher"); Click(Part<C.Button>(shell, "LauncherDefaults")); shell.Open("Graphics");
        Check(shell.NoticeText == "Launcher defaults restored. Save settings or launch to keep them." && !Part<C.Button>(shell, "UndoGraphicsPreset").IsEnabled);
        Check(shell.Draft.Current == new Choices() with { CustomTrack = shell.Draft.Current.CustomTrack, CustomConditions = shell.Draft.Current.CustomConditions } && shell.Draft.Unsaved);
        shell.SetStatus(Json(Statuses[0].Status));
    }

    // Every setting can be changed here, is saved, comes back the same and reaches the launch.
    private static void Saving(Shell shell, SessionClient client)
    {
        // Old values kept for a downgrade, settings of a track that is not installed here, HUD parts that only test scripts hide, and unavailable features.
        string[] kept = ["RenderScale", "HeadsetScale", "UseVrResolutionPreset", "HudGauges", "HudLapTime", "HudPosition", "HudMap", "HudProgress", "CustomTracks", "CustomTrack", "CustomConditions", .. GraphicsCatalog.Categories.Where(c => !c.Available).Select(c => c.Field)];
        var start = new Choices("s15", "circuits/brands_hatch/route_2", Laps: 3) { LaunchMode = "Race", CustomTrack = CustomTracks.Supported[0].Id, CustomConditions = "day" };
        shell.Draft.Load(start); shell.Draft.LoadSeats(new()); var present = shell.Present;
        shell.Present = view => ((CockpitTextureView)view).Problem = null;
        // Drive has its own tests; its settings are changed directly.
        shell.Edit(c => c with { Car = "zon", Track = "cities/chicago/route_0", Laps = 6, Opponents = 3, OpponentCars = "mixed", Runtime = "SteamVR", LaunchMode = "Race" });
        if (LauncherModel.Conditions(shell.Draft.Current.Track) is { Length: > 1 } conditions) shell.Edit(c => c with { Conditions = conditions[^1].Id });
        foreach (var (page, tab) in places)
        {
            Go(shell, page, tab); Lay(shell, 1200, 900);
            foreach (var control in Named((W.DependencyObject)Part<C.ContentControl>(shell, "Page").Content).Where(c => c.IsVisibleIn(shell) && (!separate.Contains(c.Name) || c.Name == "CockpitTextures")).ToArray())
                if (control.IsEnabled) switch (control)
                {
                    case Option { IsEnabled: true } box: Set(box, box.IsChecked != true); break;
                    case Segments { Tabs: false } box: Pick(box, ((C.Panel)box.Content).Children.Cast<C.RadioButton>().Where(b => b.IsChecked != true).Select(b => (string)b.Tag).Last()); break;
                    case SliderField box: box.Slider.Value += box.Slider.Value >= box.Maximum ? -box.Step * 7 : box.Step * 3; break;
                    case C.ComboBox box: box.SelectedItem = box.Items.Cast<object>().First(i => i != box.SelectedItem); break;
                }
        }
        // Turning the cockpit view off locks its details, so they are changed while it is on.
        shell.Open("Cockpit"); Set(Part<Option>(shell, "VrCockpit"), true); Set(Part<Option>(shell, "CockpitExposureLimit"), false); Pick(Part<Segments>(shell, "CockpitDriver"), "HideDriver"); Set(Part<Option>(shell, "VrCockpit"), false);
        Go(shell, "System", "SystemVr"); Set(Part<Option>(shell, "PerformanceDisplay"), true); Set(Part<Option>(shell, "PerformanceFollowView"), false);
        Go(shell, "Controls", "ControlsCamera"); Set(Part<Option>(shell, "ChaseHorizontalOnly"), false); Set(Part<Option>(shell, "ChaseInvertVertical"), true); Set(Part<Option>(shell, "ChaseHorizontalOnly"), true);
        Go(shell, "Controls", "ControlsVr"); ControlsPageTests.Recenter(shell);
        var changed = shell.Draft.Current; var standard = new Choices();
        IEnumerable<string> Same(object one, object two) => one.GetType().GetProperties().Where(p => p.CanWrite && Equals(p.GetValue(one), p.GetValue(two))).Select(p => p.Name);
        var untouched = Same(changed, standard).Concat(Same(changed.Graphics, standard.Graphics)).Except(kept).ToArray();
        if (untouched.Length > 0) throw new Exception("Launcher window: no control changes " + string.Join(", ", untouched));

        var seats = shell.Draft.Seats; Check(seats is { ApplyToDesktop: true, InGameSeat: false, DesktopFov: not 0 } && seats.Cars.Count == 1);
        Click(Part<C.Button>(shell, "SaveSettings")); Check(!shell.Draft.Unsaved && shell.NoticeText.StartsWith("Settings saved.", StringComparison.Ordinal));
        var reopened = new SessionClient(client.Root); Check(reopened.Load() == changed && SeatAlignment.Load(client.Root).Same(seats));
        foreach (var vr in new[] { false, true })
        {
            string Line(Choices c) => string.Join("\n", client.LaunchCommand(c, vr, []).ArgumentList);
            Check(Line(reopened.Load()) == Line(changed) && Line(changed) != Line(standard));
        }
        // An unsaved seat alone also counts as a change, and saving again writes it.
        shell.EditSeats(s => s.Set("bac", new(1, 2, 3))); Check(shell.Draft.Unsaved && shell.Now.CanSave && Part<C.Button>(shell, "SaveSettings").IsEnabled);
        Click(Part<C.Button>(shell, "SaveSettings")); Check(!shell.Draft.Unsaved && SeatAlignment.Load(client.Root).For("bac") == new SeatOffset(1, 2, 3)); shell.Present = present;
    }

    // Every setting is editable exactly when LauncherState says so.
    private static void Rules(Shell shell)
    {
        var choices = shell.Draft.Saved;
        foreach (var (name, status) in Statuses) foreach (var on in new[] { false, true })
        {
            shell.Draft.Load(choices with { VrCockpit = on, PerformanceDisplay = on, ForceFeedbackOverride = on, ChaseFreeLook = on, ChaseHorizontalOnly = false, MatchWheel = on }); shell.SetStatus(Json(status));
            foreach (var (page, tab) in places)
            {
                Go(shell, page, tab); Lay(shell, 1200, 900); var now = shell.Now;
                foreach (var control in Named((W.DependencyObject)Part<C.ContentControl>(shell, "Page").Content).Where(c => c.IsVisibleIn(shell)))
                {
                    bool? expected = control.Name switch
                    {
                        "CockpitDriver" or "CockpitExposureLimit" => now.CanAdjustCockpit, "PerformanceFollowView" => now.CanPlacePerformance, "PageRuntime" => now.CanChangeSession, "PageRefreshHeadset" => now.CanRefreshHeadset,
                        "UndoGraphicsPreset" => now.CanUndoGraphics, "IntelAOIT" or "IntelAVSM" => false, "ProfileName" or "StartFrom" => now.Idle, "ResetSeat" => now.Editable && shell.Draft.Seats.For((Part<C.ComboBox>(shell, "SeatCar").SelectedItem as ContentItem)?.Id) != new SeatOffset(),
                        "DrivingEnabled" or "DrivingWizard" or "DrivingXboxPreset" or "DrivingLiveInput" or "DrivingBind" or "DrivingSaveProfile" or "DrivingLoadProfile" or "DrivingTransmission" or "DrivingDirectLaunchDevice" or "DrivingWarnMissing"
                            or "SteeringLinearity" or "ChosenBindings" or "RecenterKey" => now.CanChangeControls,
                        "ClutchShiftThreshold" or "DrivingResetAction" or "ResetPanel" => false, "ClearRecenterDevice" => now.Editable && choices.RecenterDevice is not null,
                        "ForceFeedbackOverride" or "ControllerRumble" or "RumbleEngine" or "RumbleBraking" or "ChaseFreeLook" => now.CanPrepareNext, "WheelRotation" => now.Editable && on, "CockpitWheel" => true,
                        "ForceFeedbackStrength" or "ForceFeedbackWeight" or "ForceFeedbackEffects" or "ChaseMouseMode" or "ChaseMaxZoomOut" or "ChaseMouseSensitivity" or "ChaseStickSensitivity" or "ChaseKeepAngle" or "ChaseHorizontalOnly" or "ChaseInvertVertical" => now.CanPrepareNext && on,
                        "ControlsTabs" or "DrivingActions" or "ChaseInstructions" => true,
                        "GraphicsTabs" or "SystemTabs" or "LogHistory" or "GitHubReleases" or "RefreshProfiles" or "CareerProfiles" or "RememberedLayerBypasses" or "GraphicsPresetHint" or "SessionDetails" or "GameFolder" => true,
                        "UseProfile" or "DeleteProfile" or "CreateProfile" or "InstallUpdate" or "CheckUpdates" or "UpdatesAtStartup" or "UpdatesExperimental" or "ReleaseNotes" or "ReturnStable" => null,
                        _ => control is C.RadioButton || control.Name.Length == 0 ? null : now.Editable,
                    };
                    if (expected is { } value && control.IsEnabled != value) throw new Exception($"Launcher window: {control.Name} enabled={control.IsEnabled} while {name}, on={on}.");
                }
            }
        }
        shell.Draft.Load(choices); shell.SetStatus(Json(Statuses[0].Status));
    }

    // Simple view keeps the preset and render scale, and says where the rest is.
    private static void Simple(Shell shell)
    {
        var present = shell.Present; var answer = -1; var asked = 0; var remembered = new List<bool>(); shell.AdvancedChanged += remembered.Add;
        shell.Present = view => { asked++; Check(view.Title == "Switch to Advanced mode"); if (answer >= 0) Click(Part<C.Button>(Drawn(view), "Answer" + answer)); };
        shell.SetAdvanced(false); shell.Open("Graphics"); Lay(shell, 1200, 900);
        bool shown(string name) => Part<W.FrameworkElement>(shell, name).IsVisibleIn(shell);
        Check(shown("GraphicsPreset") && shown("RecommendGraphics") && shown("VrRenderScale") && !shown("GraphicsTabs") && !shown("VrFieldOfView") && !shown("Quality") && !shown("DesktopVSync") && !shown("GraphicsDefaults"));
        // Bindings are for everyone; the rest of the page is said to be elsewhere.
        shell.Open("Controls"); Lay(shell, 1200, 900); Check(shown("DrivingActions") && shown("DrivingWizard") && shown("SimpleNote") && !shown("ControlsTabs") && !shown("FeedbackPart") && !shown("CameraPart") && !shown("VrPart")); Picture(shell, "controls-simple");
        foreach (var page in new[] { "Cockpit", "Career", "System" })
        {
            shell.Open(page); Check(Part<C.ContentControl>(shell, "Page").Content is NotePage); Click(Part<C.Button>(shell, "UseAdvanced")); Check(!shell.Advanced && Part<C.ContentControl>(shell, "Page").Content is NotePage);
        }
        answer = 0; Click(Part<C.Button>(shell, "UseAdvanced")); Check(shell.Advanced && Part<C.ContentControl>(shell, "Page").Content is SystemPage && asked == 4 && remembered.SequenceEqual([true]));
        var view = Part<C.CheckBox>(shell, "LauncherView"); Toggle(view); Check(!shell.Advanced && Part<C.ContentControl>(shell, "Page").Content is NotePage && asked == 4); // The way back is not a question.
        shell.SetAdvanced(true); shell.Present = present; shell.AdvancedChanged -= remembered.Add;
    }

    // The seat panel in the game writes the same file; the page follows it once the session has ended.
    private static void Seats(Shell shell, SessionClient client)
    {
        var positions = SeatAlignment.Load(client.Root); positions.Set("s15", new(4, 5, 6)); positions.DesktopFov = -8; shell.Draft.Load(shell.Draft.Saved with { Car = "s15" });
        shell.SetStatus(Json(Statuses.Single(s => s.Name == "vr").Status)); positions.Save(client.Root); Check(shell.Draft.Seats.For("s15") != new SeatOffset(4, 5, 6));
        shell.SetStatus(Json(Statuses[0].Status)); shell.Open("Cockpit");
        Check(!shell.Draft.SeatsUnsaved && Part<SliderField>(shell, "SeatHeight").Slider.Value == 4 && Part<SliderField>(shell, "SeatForward").Slider.Value == 5 && Part<SliderField>(shell, "SeatRight").Slider.Value == 6 && Part<SliderField>(shell, "DesktopCockpitFov").Slider.Value == -8);
        // The game's panel also saves the HUD's place in the settings file. Other edits stay, and so does the HUD when the game left it alone.
        var file = shell.Draft.Saved; client.Save(file); shell.Edit(c => c with { Laps = 11 }); shell.SetStatus(Json(Statuses.Single(s => s.Name == "vr").Status));
        client.Save(file with { Graphics = file.Graphics with { HudDistance = 3.5m, HudSize = 85, HudHeight = -6, HudRight = 4 } }); shell.SetStatus(Json(Statuses[0].Status));
        Check((Part<SliderField>(shell, "HudDistance").Slider.Value, Part<SliderField>(shell, "HudSize").Slider.Value, Part<SliderField>(shell, "HudHeight").Slider.Value, Part<SliderField>(shell, "HudRight").Slider.Value) == (3.5, 85, -6, 4));
        Check(shell.Draft.Saved == client.Load() && shell.Draft.Current == shell.Draft.Saved with { Laps = 11 });
        Part<SliderField>(shell, "HudSize").Slider.Value = 120; shell.SetStatus(Json(Statuses.Single(s => s.Name == "vr").Status)); shell.SetStatus(Json(Statuses[0].Status)); Check(shell.Draft.Current.Graphics.HudSize == 120);
        client.Save(file); shell.Draft.Load(file); Wheel(shell);
    }

    // The cockpit wheel says how far it turns and what lets it turn all the way.
    private static void Wheel(Shell shell)
    {
        var before = shell.Draft.Saved; var saved = before with { MatchWheel = false, WheelRotation = 900, CockpitDriver = "HeadOnly" }; shell.Draft.Load(saved);
        shell.Open("Controls"); Click(Part<C.Button>(shell, "CockpitWheel")); string Note() => Part<C.TextBlock>(shell, "WheelNote").Text; var rotation = Part<SliderField>(shell, "WheelRotation");
        Check(!rotation.IsEnabled && !Note().Contains("90°")); Set(Part<Option>(shell, "MatchWheel"), true);
        Check(rotation.IsEnabled && rotation.Slider.Value == 900 && Note().Contains("90° each way") && Note().Contains("Hide entire driver"));
        rotation.Slider.Value = 180; Check(!Note().Contains("90°")); rotation.Slider.Value = 540; Pick(Part<Segments>(shell, "CockpitDriver"), "HideDriver"); // The hands reach 180° in all.
        Check(Note().Contains("all the way") && !Note().Contains("90°") && shell.Draft.Current == saved with { MatchWheel = true, WheelRotation = 540, CockpitDriver = "HideDriver" });
        shell.Draft.Load(before);
    }

    // Every career with its details, and only the actions that are possible with it.
    private static void Careers(Shell shell, ProfileStore store)
    {
        var present = shell.Present; var answer = -1; var asked = new List<string>();
        shell.Present = view => { asked.Add(view.Title); if (answer >= 0) Click(Part<C.Button>(Drawn(view), "Answer" + answer)); };
        shell.Open("Career"); var list = Part<C.ListBox>(shell, "CareerProfiles");
        string Read(string name) => Part<C.TextBlock>(shell, name).Text;
        // The careers in the order they are listed, with the active one named.
        void Are(string active, params string[] names)
        {
            var careers = new CareerList(store); careers.Reload(null); Check(list.Items.Cast<CareerRow>().Select(r => r.Name).SequenceEqual(names));
            for (var i = 0; i < list.Items.Count; i++)
            {
                list.SelectedIndex = i; var row = (CareerRow)list.Items[i]; var other = names[i] != active; Check(row.Active == !other && row.ToString() == names[i] + (other ? "" : " — Active"));
                if (Part<C.Button>(shell, "UseProfile").IsEnabled != other || Part<C.Button>(shell, "DeleteProfile").IsEnabled != (other && names[i] != "Current game career")) throw new Exception($"Launcher pages: wrong actions for {row}.");
                Check((Read("CareerUsed"), Read("CareerMessage")) == ("Used for all launches: " + active, "Profile changes apply immediately to the next launch."));
                var (_, status, saved, files) = careers.Details(row); Check((Read("CareerStatus"), Read("CareerSaved"), Read("CareerFiles")) == (status, saved, files) && files.StartsWith(names[i] == "Driver1" ? "0 files" : "1 file ", StringComparison.Ordinal));
            }
        }
        Are("Current game career", "Current game career"); var name = Part<C.TextBox>(shell, "ProfileName"); var create = Part<C.Button>(shell, "CreateProfile"); var starts = Part<C.ComboBox>(shell, "StartFrom");
        foreach (var bad in new[] { "", "two words", "a/b", "é" }) { name.Text = bad; Check(!create.IsEnabled); }
        name.Text = "Driver1"; Check(create.IsEnabled && Read("StartAbout").StartsWith("Creates a separate career", StringComparison.Ordinal)); Click(create);
        Check(store.List().Count == 2 && ((CareerRow)list.SelectedItem).Name == "Driver1" && Read("CareerUsed") == "Used for all launches: Driver1" && name.Text == "" && !create.IsEnabled && shell.NoticeText == "Career Driver1 created."); Are("Driver1", "Current game career", "Driver1");
        name.Text = "Driver1"; Click(create); Check(store.List().Count == 2 && shell.NoticeText.Length > 0 && name.Text == "Driver1"); // The name is taken: say so and keep it.
        starts.SelectedItem = starts.Items.Cast<ContentItem>().Single(s => s.Id == "CopyCurrent"); name.Text = "Copy1"; Click(create); Check(store.List().Single(p => p.Info?.Name == "Copy1").Info!.FileCount == 1); Are("Copy1", "Current game career", "Copy1", "Driver1");
        void Choose(string career) => list.SelectedItem = list.Items.Cast<CareerRow>().Single(r => r.Name == career);
        Choose("Current game career"); Click(Part<C.Button>(shell, "UseProfile")); Check(store.SelectedId() == ProfileStore.CurrentCareer); Are("Current game career", "Current game career", "Copy1", "Driver1");
        Choose("Copy1"); Click(Part<C.Button>(shell, "DeleteProfile")); Check(asked.SequenceEqual(["Delete career"]) && store.List().Count == 3); // Cancelled.
        answer = 0; Choose("Copy1"); Click(Part<C.Button>(shell, "DeleteProfile")); Check(asked.Count == 2 && store.List().Count == 2); Are("Current game career", "Current game career", "Driver1");
        // A career made elsewhere appears after Refresh, and nothing can change during a session.
        store.Create("Elsewhere"); Check(list.Items.Count == 2); Click(Part<C.Button>(shell, "RefreshProfiles")); Check(list.Items.Count == 3);
        shell.SetStatus(Json(Statuses.Single(s => s.Name == "vr").Status)); name.Text = "Driver9"; foreach (CareerRow row in list.Items) { list.SelectedItem = row; Check(!Part<C.Button>(shell, "UseProfile").IsEnabled && !Part<C.Button>(shell, "DeleteProfile").IsEnabled && !create.IsEnabled); }
        shell.SetStatus(Json(Statuses[0].Status)); name.Text = ""; shell.Present = present;
    }

    // Remembered layer bypasses are listed with what they cost, and re-enabled one by one.
    private static void Layers(Shell shell, SessionClient client)
    {
        VrLayerBypass Layer(string name, string manifest) => new("XR_APILAYER_" + name, "C:\\layers\\" + manifest, new string('A', 64), "C:\\layers\\layer.dll", "DISABLE_XR_APILAYER_" + name + "_1");
        VrLayerBypass[] layers = [Layer("reshade", "ReShade32_XR.json"), Layer("NOVENDOR_OBSMirror", "obs.json")];
        Go(shell, "System", "SystemVr"); var list = Part<C.ItemsControl>(shell, "RememberedLayerBypasses"); Check(list.Items.Count == 0 && Part<C.TextBlock>(shell, "VrCompatibilitySummary").Text == LauncherPresentation.LayerBypasses(0));
        VrApiLayers.Remember(client.Artifacts, layers); Check(VrApiLayers.Remembered(client.Artifacts).Count == 2); ((ILaunchWindow)shell).LayersRemembered(); Lay(shell, 1200, 1100);
        Check(list.Items.Count == 2 && Part<C.TextBlock>(shell, "VrCompatibilitySummary").Text == LauncherPresentation.LayerBypasses(2));
        C.Button[] Buttons() => [.. All(list).OfType<C.Button>()]; Check(Buttons().Length == 2 && Buttons().All(b => W.Automation.AutomationProperties.GetName(b).StartsWith("Re-enable ", StringComparison.Ordinal)));
        Picture(shell, "system-layers"); Click(Buttons()[0]); Lay(shell, 1200, 1100); Check(Buttons().Length == 1 && VrApiLayers.Remembered(client.Artifacts).Count == 1); Click(Buttons()[0]); Check(VrApiLayers.Remembered(client.Artifacts).Count == 0);
    }

    private static void Updating(Shell shell, SessionClient client, Queue<AppRelease?> offers)
    {
        var offer = new AppRelease("v9.0.0", ReleaseVersion.Parse("9.0.0")!, new Uri(Updates.Repository + "/releases/tag/v9.0.0"),
            new("GRID2VR-9.0.0-Setup.exe", new Uri(Updates.Repository + "/releases/download/v9.0.0/GRID2VR-9.0.0-Setup.exe"), 3, new string('a', 64)));
        shell.Open("Drive"); var link = Part<C.Button>(shell, "UpdateAvailable"); Check(link.Visibility != W.Visibility.Visible);
        offers.Enqueue(offer); shell.Updating.Start().GetAwaiter().GetResult(); Check(link.Visibility == W.Visibility.Visible); // As the window does when it opens.
        // The offer at the side leads to the updates, which say what stands in the way.
        Click(link); Lay(shell, 1200, 900); string Status() => Part<C.TextBlock>(shell, "UpdateStatus").Text; C.Button Button(string name) => Part<C.Button>(shell, name);
        Check(Button("InstallUpdate").IsVisibleIn(shell) && Button("InstallUpdate").IsEnabled && Button("ReleaseNotes").IsEnabled && Status() == "Update available: v9.0.0. Ready to download.");
        foreach (var (name, status) in Statuses)
        {
            shell.SetStatus(Json(status)); var block = shell.Now.UpdateBlock;
            Check(Button("InstallUpdate").IsEnabled == (block is null) && Button("ReturnStable").IsEnabled == (block is null) && Status() == $"Update available: v9.0.0. {block ?? "Ready to download."}");
        }
        shell.SetStatus(Json(Statuses[0].Status));
        // The preferences have their own file, and changing the channel looks again.
        var startup = Part<Option>(shell, "UpdatesAtStartup"); Check(startup.IsChecked == true); Set(startup, false); Check(UpdatePreferences.Load(client.Root) is { CheckAtStartup: false, Experimental: false });
        offers.Enqueue(null); Set(Part<Option>(shell, "UpdatesExperimental"), true); Check(UpdatePreferences.Load(client.Root) is { CheckAtStartup: false, Experimental: true } && offers.Count == 0 && link.Visibility != W.Visibility.Visible && !Button("InstallUpdate").IsEnabled && Status() == "You have the latest available release.");
        Set(Part<Option>(shell, "UpdatesExperimental"), false); Set(startup, true); Check(UpdatePreferences.Load(client.Root) == new UpdatePreferences());
        // Installing closes the launcher, so unsaved settings come first; cancelling stops there.
        offers.Enqueue(offer); shell.Updating.Check().GetAwaiter().GetResult(); var present = shell.Present; var asked = 0; shell.Present = view => { asked++; Check(view is QuestionView); };
        shell.Edit(c => c with { SkipIntro = !c.SkipIntro }); shell.InstallUpdate().GetAwaiter().GetResult(); Check(asked == 1 && !shell.Updating.Working); shell.Present = present; shell.Draft.Load(shell.Draft.Saved);
        shell.Updating.SetRelease(null);
    }

    // The instructions name places and captions that exist, and lead back to where they were opened.
    private static void Help(string root, Shell shell, Queue<AppRelease?> offers, W.Application app)
    {
        string Reading() { var text = Part<C.RichTextBox>(shell, "InstructionText"); return new W.Documents.TextRange(text.Document.ContentStart, text.Document.ContentEnd).Text; }
        void Settle() { Lay(shell, 1180, 900); }
        var shortcut = RecenterShortcut.Label(shell.Draft.Current.RecenterKey, shell.Draft.Current.RecenterModifiers);
        var topics = HelpTopics.For(shortcut, shell.PanelLabel); var words = string.Join("\n", topics.SelectMany(t => t.Sections).Select(s => s.Title + "\n" + s.Text));
        string[] order = ["Drive", "Graphics", "Cockpit", "Controls", "Career", "System"]; Check(topics.Select(t => t.Id).SequenceEqual(order));
        var tabs = places.Where(p => p.Tab.Length > 0).Select(p => { Go(shell, p.Page, p.Tab); return p.Page + " › " + Part<C.RadioButton>(shell, p.Tab).Content; }).ToArray();
        for (var at = words.IndexOf('›'); at >= 0; at = words.IndexOf('›', at + 1))
        {
            var from = words.LastIndexOfAny([' ', '\n'], at - 2) + 1;
            if (!tabs.Any(t => words[from..].StartsWith(t, StringComparison.Ordinal))) throw new Exception("Launcher window: the instructions name a place that does not exist: " + words.Substring(from, 30));
        }
        var captions = new HashSet<string>();
        foreach (var (page, tab) in places.Append(("Drive", ""))) { Go(shell, page, tab); Settle(); captions.UnionWith(All(shell).Concat(Named((W.DependencyObject)Part<C.ContentControl>(shell, "Page").Content)).Select(c => c is C.ContentControl { Content: string text } ? text : c is C.TextBlock block ? block.Text : "")); }
        foreach (var caption in new[] { "Launch VR", "Launch", "Save settings", "Stop VR", "End session", "Restore original files", "Open logs", "Refresh headset", "Recommend for this PC", "Undo preset", "Hide head", "Hide entire driver", "Limit cockpit exposure", "Bind a key or button…", "Seat and HUD panel",
            "Use seat positions in Desktop", "HUD follows your view", "Bind…", "Binding wizard…", "Xbox preset", "Use these bindings in the game", "Keep the horizon level", "Skip intro / logos", "Log history", "Diagnostic logging", "Remove installed track ZIPs", "Download and install", "3D replays", "3D menus" })
            if (!words.Contains(caption, StringComparison.Ordinal) || !captions.Any(c => c.StartsWith(caption, StringComparison.Ordinal))) throw new Exception("Launcher window: instructions and pages differ: " + caption);

        // Every page's link opens its own topic, at the named heading, and Back returns there.
        foreach (var (page, tab) in places)
        {
            Go(shell, page, tab); Settle();
            foreach (var link in All(shell).OfType<HelpLink>().Where(l => l.IsVisibleIn(shell)).ToArray())
            {
                Click(link); Settle(); var topic = topics.Single(t => t.Id == page);
                Check(link.Topic == page && (link.Section.Length == 0 || topic.Sections.Any(s => s.Title == link.Section)));
                Check(topic.Sections.All(s => Reading().Contains(s.Title, StringComparison.Ordinal) && s.Text.Split('\n').All(line => Reading().Contains(line, StringComparison.Ordinal))));
                Check(Part<C.RadioButton>(shell, "HelpAbout").IsChecked == true && ((ContentItem)Part<C.ListBox>(shell, "HelpTopic").SelectedItem).Id == page);
                Click(Part<C.Button>(shell, "LeaveHelp")); Settle(); Check(!link.IsVisibleIn(shell) || Part<C.ContentControl>(shell, "Page").Content is not HelpPage);
                Check(tab.Length == 0 || Part<C.RadioButton>(shell, tab).IsChecked == true);
            }
        }
        // F1 and the entry at the lower left start with the page in front; the shortcut shown is the current one.
        shell.Open("Controls"); shell.ShowHelp(); Settle(); Check(Reading().Contains($"press {shortcut} while", StringComparison.Ordinal));
        shell.Edit(c => c with { RecenterKey = 122, RecenterModifiers = 0 }); Check(Reading().Contains("press F11 while", StringComparison.Ordinal)); shell.Draft.Load(shell.Draft.Saved); shell.Act(() => { });
        var list = Part<C.ListBox>(shell, "HelpTopic"); var picker = Part<C.ComboBox>(shell, "TopicPicker");
        list.SelectedIndex = 1; Check(Reading().Contains("VR render scale", StringComparison.Ordinal) && picker.SelectedIndex == 1); Lay(shell, 460, 900); Check(picker.IsVisibleIn(shell) && !list.IsVisibleIn(shell));
        picker.SelectedIndex = 4; Check(Reading().Contains("Steam Cloud", StringComparison.Ordinal) && list.SelectedIndex == 4);
        // About looks for a new version, and offers it in Simple view as well.
        var offer = new AppRelease("v9.0.0", ReleaseVersion.Parse("9.0.0")!, new Uri(Updates.Repository + "/releases/tag/v9.0.0"), new("GRID2VR-9.0.0-Setup.exe", new Uri(Updates.Repository + "/releases/download/v9.0.0/GRID2VR-9.0.0-Setup.exe"), 3, new string('a', 64)));
        offers.Enqueue(offer); list.SelectedIndex = topics.Length; Settle(); Check(offers.Count == 0 && Part<W.FrameworkElement>(shell, "AboutPart").IsVisibleIn(shell) && !Part<W.FrameworkElement>(shell, "InstructionText").IsVisibleIn(shell));
        Check(Part<C.TextBox>(shell, "BuildVersion").Text.Contains(Updates.CurrentVersion, StringComparison.Ordinal) && Part<C.Button>(shell, "InstallUpdate").IsVisibleIn(shell) && Part<C.Button>(shell, "InstallUpdate").IsEnabled);
        shell.Open("Drive"); shell.SetAdvanced(false); offers.Enqueue(offer); Click(Part<C.Button>(shell, "UpdateAvailable")); Settle(); Check(Part<C.Button>(shell, "InstallUpdate").IsVisibleIn(shell)); shell.SetAdvanced(true);
        foreach (var id in order.Append(HelpPage.About)) { shell.ShowHelp(id); FitsEverywhere(shell, "Help " + id); }
        foreach (var dark in new[] { true, false })
        {
            Theme.Apply(app.Resources, dark, contrast: false);
            foreach (var id in order.Append(HelpPage.About)) { shell.ShowHelp(id); offers.Clear(); Save(root, shell, 1180, 1100, $"help-{id.ToLowerInvariant()}-{(dark ? "dark" : "light")}"); if (dark) Save(root, shell, 460, 1100, $"help-{id.ToLowerInvariant()}-460"); }
        }
        Theme.Apply(app.Resources, dark: true, contrast: false); shell.Updating.SetRelease(null); shell.Open("Drive");
    }

    // The questions about custom tracks are asked in this window's own look, and Cancel leaves everything alone.
    private static void TrackQuestions(Shell shell)
    {
        var present = shell.Present; QuestionView? asked = null; shell.Present = view => asked = (QuestionView)view;
        foreach (var source in CustomTracks.Supported)
        {
            asked = null; var text = new CustomTrackText(source, shell.Library.Status(source));
            shell.Installs.Uninstall(source).GetAwaiter().GetResult();
            Check(asked!.Title == "Uninstall " + source.RouteLabel && Part<C.TextBlock>(asked, "Heading").Text + " " + Part<C.TextBlock>(asked, "Explanation").Text == text.UninstallQuestion);
            Check(Equals(Part<C.Button>(asked, "Answer0").Content, "Uninstall") && Part<C.Button>(asked, "CancelDialog").IsCancel);
            Check(text.InstallQuestion(false).IndexOf('?') is > 10 and < 160 && text.InstallAnswer is "Install" or "Build");
        }
        shell.Present = present;
    }

    private static T Drawn<T>(T view) where T : DialogView { Lay(view, view.MaxWidth, 700); return view; }
    private static void Picture(Shell shell, string name) => Save(rootFolder, shell, 1180, 1100, name);
    private static string rootFolder = "";

    private static void Dialogs(string root, SessionClient client)
    {
        void Picture(DialogView view, string name)
        {
            view.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); Save(root, view, (int)Math.Ceiling(view.DesiredSize.Width), (int)Math.Ceiling(view.DesiredSize.Height), "dialog-" + name);
        }
        static VrLayerBypass Layer(string name) => new("XR_APILAYER_" + name, "C:\\layers\\a.json", new string('A', 64), "C:\\layers\\a.dll", "DISABLE_XR_APILAYER_" + name + "_1");
        var request = new VrLayerRecovery("The headset did not start.", [Layer("reshade"), Layer("NOVENDOR_OBSMirror")], "Full report\nLine 2"); var finished = 0;
        LayerRecoveryView Ask() { var view = Drawn(new LayerRecoveryView(request)); view.Finished += () => finished++; return view; }
        var layers = Ask(); Check(layers.Choice == new VrLayerRecoveryChoice(false, false) && Part<C.Button>(layers, "CancelLayerRecovery").IsCancel);
        Check(request.Layers.All(l => Part<C.TextBlock>(layers, "LayerConsequences").Text.Contains(l.DisplayName + ": " + l.Consequence, StringComparison.Ordinal))); Picture(layers, "layers");
        var details = Part<C.TextBox>(layers, "LayerFailureDetails"); Check(!details.IsVisibleIn(layers)); Click(Part<C.Button>(layers, "ShowLayerDetails")); Check(details.IsVisibleIn(layers) && details.Text.Contains("Line 2", StringComparison.Ordinal)); Picture(layers, "layers-details");
        Part<C.CheckBox>(layers, "RememberLayerBypass").IsChecked = true; Click(Part<C.Button>(layers, "RetryWithoutLayers")); Check(finished == 1 && layers.Choice == new VrLayerRecoveryChoice(true, true));
        layers = Ask(); Click(Part<C.Button>(layers, "CancelLayerRecovery")); Check(finished == 2 && !layers.Choice.Retry);

        foreach (string[] names in new[] { new[] { "G29 Racing Wheel" }, ["G29 Racing Wheel", "Pedals"] })
        {
            var missing = Drawn(new MissingDevicesView(names)); Picture(missing, "controllers-" + names.Length); Check(missing.Choice == (false, false) && Part<C.Button>(missing, "CancelDialog").IsCancel);
            Check(Part<C.TextBlock>(missing, "Explanation").Text.StartsWith("Not connected: " + string.Join(", ", names) + ".", StringComparison.Ordinal));
            Part<C.CheckBox>(missing, "DontAskAgain").IsChecked = true; Check(missing.Choice == (false, true)); Click(Part<C.Button>(missing, "LaunchAnyway")); Check(missing.Choice == (true, true));
        }
        var question = Drawn(new QuestionView("GRID2VR", "Save your changes?", "Closing the launcher does not end a running session.", ["Save", "Don't save"], first: 0)); Picture(question, "unsaved");
        Check(question.Answer == -1); Click(Part<C.Button>(question, "Answer1")); Check(question.Answer == 1 && Part<C.Button>(question, "CancelDialog").IsCancel);
        Picture(Drawn(new QuestionView("Delete career", "Delete Driver1 and its career saves?", "This cannot be undone.", ["Delete"])), "delete");

        var textures = Drawn(new CockpitTextureView(client)); textures.Report(new("Downloading cockpit textures… 48 of 123 MB", 39)); Picture(textures, "textures");
        var cancel = Part<C.Button>(textures, "CancelTextures"); Check(cancel.IsEnabled && Part<C.ProgressBar>(textures, "TextureProgress").Value == 39 && textures.Problem == "");
        textures.Report(new("Preparing files…", CanCancel: false)); Check(!cancel.IsEnabled && !textures.MayClose()); // This step cannot be interrupted.
        textures.Report(new("Downloading…", 40)); Check(!textures.MayClose() && !cancel.IsEnabled && Part<C.TextBlock>(textures, "TextureStatus").Text == "Cancelling download…"); // Closing cancels, and waits for that.
    }

    private static readonly (string Page, string Tab)[] places =
        [("Graphics", "GraphicsHeadset"), ("Graphics", "GraphicsDetail"), ("Graphics", "GraphicsDesktop"), ("Cockpit", ""), ("Controls", "ControlsDriving"), ("Controls", "ControlsFeedback"), ("Controls", "ControlsCamera"), ("Controls", "ControlsVr"), ("Career", ""), ("System", "SystemVr"), ("System", "SystemLauncher"), ("System", "SystemUpdates"), ("System", "SystemDiagnostics")];
    internal static void Go(Shell shell, string page, string tab) { shell.Open(page); if (tab.Length > 0) Part<C.RadioButton>(shell, tab).IsChecked = true; }

    // Every listed new feature is marked on a page, and nothing else is.
    private static void Marks(Shell shell)
    {
        var marked = new HashSet<string>(StringComparer.Ordinal);
        void Collect(W.DependencyObject at)
        {
            if (at is NewMark { For.Length: > 0, Visibility: W.Visibility.Visible } mark) marked.Add(mark.For);
            if (at is Option { Mark.Length: > 0 } option) marked.Add(option.Name);
            foreach (var child in W.LogicalTreeHelper.GetChildren(at).OfType<W.DependencyObject>()) Collect(child);
        }
        foreach (var page in new[] { "Drive", "Graphics", "Cockpit", "Controls", "Career", "System" }) { shell.Open(page); Collect(shell); }
        var listed = NewFeatures.NamesFor(Updates.CurrentVersion, BuildInfo.Channel == "Experimental");
        if (!marked.SetEquals(listed)) throw new Exception("Launcher pages: new features not marked: " + string.Join(", ", listed.Except(marked)) + "; marked but not listed: " + string.Join(", ", marked.Except(listed)));
    }

    // The status arrives every second. It must not disturb a list, which would close it under the player's hand; and the wheel scrolls instead of choosing.
    private static void Lists(Shell shell)
    {
        var lists = 0; var status = Json(Statuses[0].Status); shell.SetStatus(status);
        foreach (var (page, tab) in places.Append(("Drive", "")))
        {
            Go(shell, page, tab); Lay(shell, 1180, 900); var changed = new List<string>(); var release = new List<Action>();
            foreach (var list in All(shell).OfType<C.Primitives.Selector>().Where(l => l.IsVisibleIn(shell)).ToArray())
            {
                void Items(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => changed.Add(list.Name + " items");
                void Chosen(object sender, C.SelectionChangedEventArgs e) => changed.Add(list.Name + " choice");
                void Enabled(object sender, W.DependencyPropertyChangedEventArgs e) => changed.Add(list.Name + " enabled");
                var items = (System.Collections.Specialized.INotifyCollectionChanged)list.Items; items.CollectionChanged += Items; list.SelectionChanged += Chosen; list.IsEnabledChanged += Enabled; lists++;
                release.Add(() => { items.CollectionChanged -= Items; list.SelectionChanged -= Chosen; list.IsEnabledChanged -= Enabled; });
            }
            for (var i = 0; i < 3; i++) { shell.SetStatus(status); shell.Refresh(); Lay(shell, 1180, 900); }
            foreach (var part in All(shell).OfType<C.Control>().Where(p => p is C.ComboBox or C.Slider && p.IsVisibleIn(shell)).ToArray())
                foreach (var delta in new[] { 120, -120 })
                {
                    var before = shell.Draft.Current; var wheel = new W.Input.MouseWheelEventArgs(W.Input.Mouse.PrimaryDevice, 0, delta) { RoutedEvent = W.UIElement.PreviewMouseWheelEvent }; part.RaiseEvent(wheel);
                    if (!wheel.Handled) { wheel.RoutedEvent = W.UIElement.MouseWheelEvent; part.RaiseEvent(wheel); }
                    if (shell.Draft.Current != before) changed.Add(part.Name + " by the wheel");
                    if (part is C.ComboBox && !wheel.Handled) changed.Add(part.Name + " gets the wheel");
                }
            foreach (var undo in release) undo();
            if (changed.Count > 0) throw new Exception($"Launcher window {page} {tab}: " + string.Join(", ", changed.Distinct()));
        }
        Check(lists > 30);
    }

    private static void Pictures(string root, Shell shell, W.Application app)
    {
        // Changing the theme in Windows recolours an open page completely, also what the pages draw themselves.
        byte[] Pixels() { Lay(shell, 1180, 900); var image = new W.Media.Imaging.RenderTargetBitmap(1180, 900, 96, 96, W.Media.PixelFormats.Pbgra32); image.Render(shell); var data = new byte[1180 * 900 * 4]; image.CopyPixels(data, 1180 * 4, 0); return data; }
        Go(shell, "Graphics", "GraphicsHeadset"); Theme.Apply(app.Resources, dark: false, contrast: false); var light = Pixels(); Theme.Apply(app.Resources, dark: true, contrast: false); var night = Pixels(); Theme.Apply(app.Resources, dark: false, contrast: false);
        Check(!light.SequenceEqual(night) && light.SequenceEqual(Pixels())); foreach (var part in All(shell).OfType<W.UIElement>()) part.InvalidateVisual(); Check(light.SequenceEqual(Pixels()));
        foreach (var dark in new[] { true, false })
        {
            Theme.Apply(app.Resources, dark, contrast: false); var theme = dark ? "dark" : "light";
            foreach (var (page, tab) in places)
            {
                Go(shell, page, tab); var name = (tab.Length > 0 ? tab : page).ToLowerInvariant();
                Save(root, shell, 1180, 1100, $"{name}-{theme}"); if (dark) { Save(root, shell, 900, 1100, name + "-900"); Save(root, shell, 460, 1500, name + "-460"); }
            }
        }
        foreach (var (page, tab) in places) { Go(shell, page, tab); FitsEverywhere(shell, page + " " + tab); }
        // High contrast: a dark and a light theme in turn, so that nothing depends on one of them.
        var chosen = Theme.Chosen; var turn = 0;
        foreach (var (page, tab) in places.Append(("Drive", "")).Append(("Help", "")))
        {
            var theme = ContrastThemes[turn++ % 2 == 0 ? 3 : 1].Colours; Theme.Chosen = () => theme; Theme.Apply(app.Resources, dark: true, contrast: true);
            Go(shell, page, tab); Save(root, shell, 1180, 1100, (tab.Length > 0 ? tab : page).ToLowerInvariant() + "-contrast");
        }
        Theme.Chosen = chosen;
        Theme.Apply(app.Resources, dark: true, contrast: false);
    }
}
