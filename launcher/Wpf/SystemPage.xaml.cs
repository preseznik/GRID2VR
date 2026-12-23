namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Controls;

/// <summary>The headset connection, VR rendering, launcher preferences, updates and diagnostics.</summary>
internal sealed partial class SystemPage : SettingsPage
{
    private static readonly ContentItem[] tabs = [new("Vr", "VR"), new("Launcher", "Launcher"), new("Updates", "Updates"), new("Diagnostics", "Diagnostics")];
    private string tab = "Vr";

    public SystemPage(Shell owner)
    {
        InitializeComponent(); Attach(owner);
        SystemTabs.Fill(tabs, "System"); SystemTabs.Chosen += id => { tab = id; owner.Refresh(); };
        PageRuntime.Fill(SessionPanel.Runtimes); PageRuntime.Chosen += id => { if (!Showing) owner.ChooseRuntime(id); };

        Bind(PerformanceDisplay, c => c.PerformanceDisplay, (c, v) => c with { PerformanceDisplay = v });
        Bind(PerformanceFollowView, c => c.PerformanceFollowView, (c, v) => c with { PerformanceFollowView = v }, now => now.CanPlacePerformance);
        Bind(VrReplayCameras, c => c.VrReplayCameras, (c, v) => c with { VrReplayCameras = v });
        Bind(VrGarageMenus, c => c.VrGarageMenus, (c, v) => c with { VrGarageMenus = v });
        Bind(NativeLeftEye, c => c.NativeLeftEye, (c, v) => c with { NativeLeftEye = v });
        Bind(SponsorDepthBias, c => c.SponsorDepthBias, (c, v) => c with { SponsorDepthBias = v });
        Bind(CockpitDepthPrecision, c => c.CockpitDepthPrecision, (c, v) => c with { CockpitDepthPrecision = v });
        Bind(PreviewVrFixes, c => c.PreviewVrFixes, (c, v) => c with { PreviewVrFixes = v });
        PreviewVrFixes.Visibility = DrivePage.Shown(!owner.Packaged);

        GameFolder.Text = owner.GameFolder;
        Bind(SkipIntro, c => c.SkipIntro, (c, v) => c with { SkipIntro = v });
        Bind(CleanTrackZips, c => c.CleanTrackZips, (c, v) => c with { CleanTrackZips = v });
        Bind(ModernInterface, c => c.ModernInterface, (c, v) => c with { ModernInterface = v });
        Bind(DiagnosticLogging, c => c.DiagnosticLogging, (c, v) => c with { DiagnosticLogging = v });

        UpdateVersion.Text = $"GRID2VR {GRID2VR.Updates.CurrentVersion}";
        Updates.Attach(owner);
    }

    internal void Select(string id) { tab = id; Shell.Refresh(); }
    public override void Opened() => ShowLayers();

    protected override void Draw(LauncherState now)
    {
        SystemTabs.Show(tab);
        VrPart.Visibility = DrivePage.Shown(tab == "Vr"); LauncherPart.Visibility = DrivePage.Shown(tab == "Launcher");
        UpdatesPart.Visibility = DrivePage.Shown(tab == "Updates"); DiagnosticsPart.Visibility = DrivePage.Shown(tab == "Diagnostics");
        PageRuntime.Show(Value.Runtime); PageRuntime.IsEnabled = now.CanChangeSession;
        Set(RuntimeAbout, Value.Runtime switch
        {
            "VDXR" => "Connect the headset through Virtual Desktop and keep SteamVR closed.",
            "SteamVR" => "Connect the headset through SteamVR.",
            _ => "Uses the 32-bit OpenXR runtime chosen on this PC.",
        } + " The Windows setting stays as it is.");
        LauncherDefaults.IsEnabled = now.Editable;
        if (SessionDetails.Text != Shell.SessionJson) SessionDetails.Text = Shell.SessionJson;
    }

    internal void ShowLayers()
    {
        var layers = Shell.LayerBypasses();
        Set(VrCompatibilitySummary, LauncherPresentation.LayerBypasses(layers.Count));
        RememberedLayerBypasses.ItemsSource = layers;
    }

    private void ReenableClick(object sender, RoutedEventArgs e) { Shell.ReenableLayer((string)((Button)sender).Tag); ShowLayers(); }
    private void DefaultsClick(object sender, RoutedEventArgs e)
    {
        Shell.Edit(_ => new Choices());
        Shell.Say("Launcher defaults restored. Save settings or launch to keep them.");
    }
    private void HistoryClick(object sender, RoutedEventArgs e) => Shell.OpenLogHistory();
}
