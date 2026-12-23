namespace GRID2VR.Wpf;

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

/// <summary>What the next launch will do, how a launch is going, and the actions on a running session.</summary>
internal sealed partial class SessionPanel : UserControl
{
    internal static readonly ContentItem[] Runtimes = [.. LauncherModel.Runtimes.Select(r => new ContentItem(r, r == "Default" ? "Windows default" : r))];
    private Shell shell = null!;
    private bool showing;

    public SessionPanel()
    {
        showing = true;
        InitializeComponent();
        Runtime.ItemsSource = Runtimes;
        showing = false;
    }

    internal void Attach(Shell owner) => shell = owner;

    internal void Show(LauncherState now)
    {
        showing = true;
        try
        {
            var draft = shell.Draft; var value = draft.Current; var progress = shell.Progress;
            ReadyPart.Visibility = DrivePage.Shown(progress is null); StartingPart.Visibility = DrivePage.Shown(progress is not null);
            ShowText(SessionStatus, shell.StatusText);
            var (headline, route) = Describe(draft, shell.CustomTrack, now.PointToPoint);
            Set(Headline, headline); Set(Route, route);
            ShowText(CockpitNote, !LauncherState.ChosenInGame(value.LaunchMode) && draft.Car is { } car ? LauncherPresentation.CockpitNote(car) : "");
            Set(ModeText, value.LaunchMode switch { "Race" => "Race, " + DrivePage.Count(value.Opponents, "opponent"), "Practice" => "Practice, solo", _ => value.LaunchMode });
            Runtime.SelectedItem = Runtime.Items.Cast<ContentItem>().FirstOrDefault(r => r.Id == value.Runtime);
            Runtime.IsEnabled = now.CanChangeSession;
            ShowHeadset(value);
            RefreshHeadset.IsEnabled = now.CanRefreshHeadset;
            Set(QualityText, LauncherModel.QualityPresets.First(p => p.Id == GraphicsCatalog.PresetId(value.Graphics)).Label + ", " + (value.Graphics.VrMsaa == "off" ? "MSAA off" : value.Graphics.VrMsaa.Replace("xmsaa", "× MSAA")));
            Set(RecenterText, RecenterShortcut.Label(value.RecenterKey, value.RecenterModifiers) + (value.RecenterDevice is null ? "" : " or " + DrivingInput.Description(value.RecenterDevice)));
            ShowPerformance(shell.Performance, now.Active);
            if (progress is not null) ShowProgress(progress, now.Starting);

            ShowText(SessionNotice, shell.NoticeText);
            ShowText(LaunchBlock, LauncherState.UsesCustomTrack(value.CustomTracks, value.LaunchMode) ? shell.CustomTrackBlock : "");
            Set(SavedText, draft.Unsaved ? "Unsaved changes" : "Settings saved");
            SaveSettings.IsEnabled = now.CanSave && draft.Unsaved;
            var recover = now.Pending && !now.Active; var running = progress is not null || now.Active;
            RestoreOriginalFiles.Visibility = DrivePage.Shown(recover); RestoreOriginalFiles.IsEnabled = now.CanRecover;
            RunningPart.Visibility = DrivePage.Shown(running && !recover);
            LaunchPart.Visibility = DrivePage.Shown(!running && !recover);
            LaunchVR.IsEnabled = now.CanLaunchVr; LaunchDesktop.IsEnabled = now.CanLaunch;
            StopVR.IsEnabled = now.CanStopVr; EndSession.IsEnabled = now.CanEndSession;
        }
        finally { showing = false; }
    }

    // The bar of a narrow window has these buttons already.
    internal void ShowActions(bool value) => Actions.Visibility = DrivePage.Shown(value);

    // The car and route, or what the game's own menus will ask for.
    internal static (string Headline, string Route) Describe(LauncherDraft draft, CustomTrackSource? custom, bool pointToPoint)
    {
        var value = draft.Current;
        if (value.LaunchMode == "Normal") return ("GRID 2 menus", "Choose your event in the game.");
        if (value.LaunchMode == "Online") return ("GRID 2 online", "Join or host a race from the game's menus.");
        if (draft.Car is null || draft.Track is null) return ("Choose a car and track", "");
        var (track, conditions) = value.CustomTracks
            ? (custom?.RouteLabel ?? "No custom track chosen", custom?.Conditions.FirstOrDefault(c => c.Id == value.CustomConditions)?.Label ?? CustomTracks.Daylight.Label)
            : (draft.Track.Label, TrackNames.ConditionLabel(value.Conditions));
        return (draft.Car.Label, $"{track}\n{(pointToPoint ? "Point-to-point" : DrivePage.Count(value.Laps, "lap"))}, {conditions.ToLowerInvariant()}");
    }

    private void ShowHeadset(Choices value)
    {
        var graphics = value.Graphics; var headset = LauncherModel.HeadsetFor(shell.HeadsetResolution, value.Runtime);
        Set(VrResolutionSummary, headset?.SceneLabel(graphics.VrRenderScale, graphics.VrFieldOfViewX, graphics.VrFieldOfViewY) ?? shell.HeadsetText);
        var details = LauncherModel.HeadsetSummary(headset, value.Runtime, graphics);
        if (!Equals(VrResolutionSummary.ToolTip, details)) { if (details is null) VrResolutionSummary.ToolTip = null; else Tips.Set(VrResolutionSummary, details); }
        ShowText(ResolutionProblem, headset?.SceneProblem(graphics.VrRenderScale, graphics.VrFieldOfViewX, graphics.VrFieldOfViewY) ?? "");
    }

    private void ShowPerformance(MeasuredPerformance? value, bool current)
    {
        Set(PerformanceTitle, current ? "This session so far" : "Last VR session");
        var usable = value is { Usable: true };
        PerformanceMeter.Visibility = PerformanceValue.Visibility = DrivePage.Shown(usable);
        if (value is null) { Set(PerformanceText, "None measured yet. Launch VR and drive for at least 10 seconds."); return; }
        if (!usable) { Set(PerformanceText, value.Describe()); return; }
        Set(PerformanceValue, $"{value.FpsMedian:0} of {value.TargetFps:0} FPS");
        PerformanceMeter.Value = 100 * value.FpsMedian / value.TargetFps; PerformanceMeter.Low = 100 * value.FpsLow / value.TargetFps;
        Set(PerformanceText, $"Low {value.FpsLow:0} FPS · {value.Limits()}");
    }

    private void ShowProgress(LaunchSteps progress, bool started)
    {
        Set(StartingTitle, progress.Vr ? "Starting VR" : "Starting GRID 2");
        Set(StartingStep, progress.Current);
        if (StartingSteps.ItemsSource is not IEnumerable<string> old || !old.SequenceEqual(progress.Done)) StartingSteps.ItemsSource = progress.Done.ToArray();
        Set(StartingHint, started ? "You can close this launcher. The session keeps running." : "");
        ShowElapsed();
    }
    internal void ShowElapsed() { if (shell.Progress is { } progress) Set(Elapsed, progress.Elapsed); }

    // Assigning the same text again would make a screen reader repeat it.
    private static void Set(TextBlock box, string text) { if (box.Text != text) box.Text = text; }
    private static void ShowText(TextBlock box, string text) { Set(box, text); box.Visibility = DrivePage.Shown(text.Length > 0); }
    private static void ShowText(TextBox box, string text) { if (box.Text != text) box.Text = text; box.Visibility = DrivePage.Shown(text.Length > 0); }

    private void RuntimeChanged(object sender, SelectionChangedEventArgs e) { if (!showing && Runtime.SelectedItem is ContentItem item) shell.ChooseRuntime(item.Id); }
    private void LaunchClick(object sender, RoutedEventArgs e) => shell.Launch(false);
    private void LaunchVrClick(object sender, RoutedEventArgs e) => shell.Launch(true);
    private void SaveClick(object sender, RoutedEventArgs e) => shell.Save();
    private void RecoverClick(object sender, RoutedEventArgs e) => shell.Recover();
    private void StopClick(object sender, RoutedEventArgs e) => shell.StopVr();
    private void EndClick(object sender, RoutedEventArgs e) => shell.EndSession();
    private void LogsClick(object sender, RoutedEventArgs e) => shell.OpenLogs();
    private void RefreshHeadsetClick(object sender, RoutedEventArgs e) => shell.RefreshHeadset();
}

/// <summary>The steps a launch has reported so far. The session reports only what it is doing
/// now, so nothing here predicts the steps to come.</summary>
internal sealed class LaunchSteps(bool vr)
{
    private readonly Stopwatch watch = Stopwatch.StartNew();
    private readonly List<string> seen = ["Saving launch settings…"];
    public bool Vr => vr;
    public string Current { get; private set; } = "Saving launch settings…";
    public IEnumerable<string> Done => seen.Where(s => s != Current).Select(s => s.TrimEnd('…'));
    public string Elapsed => $"{(int)watch.Elapsed.TotalMinutes}:{watch.Elapsed.Seconds:00}";
    public void Report(string message) { Current = message; if (!seen.Contains(message)) seen.Add(message); }
}
