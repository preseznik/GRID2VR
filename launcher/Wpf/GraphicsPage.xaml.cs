namespace GRID2VR.Wpf;

using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

/// <summary>Quality presets and everything about the picture. Simple view keeps the preset and VR render scale.</summary>
internal sealed partial class GraphicsPage : SettingsPage
{
    private static readonly ContentItem[] tabs = [new("Headset", "Headset"), new("Detail", "Detail"), new("Desktop", "Desktop")],
        smoothing = [new("off", "Off"), new("2xmsaa", "2×"), new("4xmsaa", "4×"), new("8xmsaa", "8×")];
    // Tests supply their own; the first use otherwise reads this PC's.
    internal Func<GpuInfo?> DetectGpu { get; set; } = GraphicsRecommendation.DetectGpu;
    private (bool Known, GpuInfo? Gpu) gpu;
    // Why the last recommendation chose what it did, while that is still what is chosen.
    private (GraphicsOptions For, string Text)? reason;
    private string tab = "Headset";

    public GraphicsPage(Shell owner)
    {
        InitializeComponent(); Attach(owner);
        GraphicsPreset.ItemsSource = LauncherModel.QualityPresets;
        GraphicsTabs.Fill(tabs, "Graphics"); GraphicsTabs.Chosen += id => { tab = id; owner.Refresh(); };
        VrFieldOfView.SuggestedText = $"{GraphicsOptions.SuggestedMinimumFieldOfView}% suggested minimum";

        Bind(VrRenderScale, c => c.Graphics.VrRenderScale, Graphics<double>((g, v) => g with { VrRenderScale = (int)v }));
        Bind(VrFieldOfView, c => c.Graphics.VrFieldOfView, Graphics<double>((g, v) => g with { VrFieldOfView = (int)v }));
        Bind(VrFieldOfViewCrop, [new("all", "All edges"), new("vertical", "Top and bottom")], c => c.Graphics.VrFieldOfViewCrop, Graphics<string>((g, v) => g with { VrFieldOfViewCrop = v }));
        Bind(VrMSAA, smoothing, c => c.Graphics.VrMsaa, Graphics<string>((g, v) => g with { VrMsaa = v }));
        Bind(HideImpactGlitch, c => c.HideImpactGlitch, (c, v) => c with { HideImpactGlitch = v });
        Bind(HideLensDust, c => c.HideLensDust, (c, v) => c with { HideLensDust = v });
        Bind(RearMirrors, c => c.RearMirrors, (c, v) => c with { RearMirrors = v });
        Bind(VrMirrorBorderless, c => c.Graphics.VrMirrorBorderless, Graphics<bool>((g, v) => g with { VrMirrorBorderless = v }));

        foreach (var category in GraphicsCatalog.Categories.OrderBy(c => !c.Available))
        {
            var box = new ComboBox { Name = category.Field };
            AutomationProperties.SetName(box, category.Label);
            Bind(box, [.. category.Choices.Where(c => category.Available || c.Id == category.Default).Select(c => new ContentItem(c.Id, c.Label))], c => GraphicsCatalog.Get(c.Graphics, category.Field),
                Graphics<string>((g, v) => GraphicsCatalog.WithQuality(g, [new(category.Field, v)])), now => now.Editable && category.Available);
            if (!category.Available) Tips.Set(box, "Requires Intel-specific graphics extensions. Kept Off until capability detection is qualified; presets do not enable it.");
            var label = new TextBlock { Text = category.Label, Margin = new Thickness(0, 0, 0, 6), TextTrimming = TextTrimming.CharacterEllipsis };
            label.SetResourceReference(StyleProperty, "Label");
            Quality.Children.Add(new StackPanel { Children = { label, box } });
        }

        Bind(DesktopRenderScale, c => c.Graphics.EffectiveDesktopRenderScale, Graphics<double>((g, v) => g with { DesktopRenderScale = LauncherModel.DesktopRenderScale((int)v, g with { DesktopRenderScale = Shell.Draft.Saved.Graphics.DesktopRenderScale }) }));
        Bind(DesktopBorderless, c => c.Graphics.DesktopBorderless, Graphics<bool>((g, v) => g with { DesktopBorderless = v }));
        Bind(DesktopVSync, c => c.Graphics.DesktopVSync, Graphics<bool>((g, v) => g with { DesktopVSync = v }));
        Bind(DesktopMSAA, smoothing, c => c.Graphics.DesktopMsaa, Graphics<string>((g, v) => g with { DesktopMsaa = v }));
    }

    protected override void Draw(LauncherState now)
    {
        var graphics = Value.Graphics; var preset = GraphicsCatalog.PresetId(graphics);
        DrivePage.Fill(GraphicsPreset, (IReadOnlyList<ContentItem>)GraphicsPreset.ItemsSource, preset);
        ShowText(GraphicsPresetHint, reason is { } last && last.For == graphics ? last.Text : LauncherPresentation.PresetHint(preset));
        GraphicsPreset.IsEnabled = PotatoPreset.IsEnabled = RecommendGraphics.IsEnabled = GraphicsDefaults.IsEnabled = now.Editable;
        UndoGraphicsPreset.IsEnabled = now.CanUndoGraphics;

        GraphicsTabs.Visibility = HeadsetMore.Visibility = DefaultsPart.Visibility = DrivePage.Shown(now.Advanced); SimpleNote.Visibility = DrivePage.Shown(!now.Advanced);
        GraphicsTabs.Show(tab);
        HeadsetPart.Visibility = DrivePage.Shown(!now.Advanced || tab == "Headset");
        DetailPart.Visibility = DrivePage.Shown(now.Advanced && tab == "Detail"); DesktopPart.Visibility = DrivePage.Shown(now.Advanced && tab == "Desktop");

        var headset = LauncherModel.HeadsetFor(Shell.HeadsetResolution, Value.Runtime); int across = graphics.VrFieldOfViewX, down = graphics.VrFieldOfViewY;
        Set(VrSize, headset is null ? "Resolution per eye: " + Shell.HeadsetText : $"{headset.SceneLabel(graphics.VrRenderScale, across, down)} per eye. Your headset takes {headset.Width} × {headset.Height}; up to {headset.MaximumRenderScaleAt(across, down)}% is supported.");
        ShowText(VrSizeProblem, headset?.SceneProblem(graphics.VrRenderScale, across, down) ?? "");
        ShowText(MeasuredScene, Shell.MeasuredScene);
        PageRefreshHeadset.Visibility = DrivePage.Shown(headset is null); PageRefreshHeadset.IsEnabled = now.CanRefreshHeadset;
        Lenses.Show(graphics);
        Set(DesktopSize, new GraphicsOptions(RenderScale: graphics.EffectiveDesktopRenderScale).SceneLabel);
    }

    private void PresetChosen(object sender, SelectionChangedEventArgs e)
    {
        if (Showing || GraphicsPreset.SelectedItem is not ContentItem item) return;
        if (item.Id == "custom") Shell.Refresh(); // Custom is what single settings make; it cannot be chosen.
        else Apply(item.Id);
    }
    private void PotatoClick(object sender, RoutedEventArgs e) => Apply("potato");
    private void Apply(string preset)
    {
        Shell.Act(() => Shell.Draft.ApplyPreset(g => GraphicsCatalog.ApplyPreset(g, preset)));
        Shell.Say(LauncherPresentation.PresetNotice(preset));
    }

    private void RecommendClick(object sender, RoutedEventArgs e)
    {
        if (!gpu.Known) gpu = (true, DetectGpu());
        var recommendation = GraphicsRecommendation.Recommend(LauncherModel.HeadsetFor(Shell.HeadsetResolution, Value.Runtime), gpu.Gpu, Shell.Performance, Value.Graphics);
        var changed = false;
        Shell.Act(() =>
        {
            changed = Shell.Draft.ApplyPreset(g => GraphicsRecommendation.Apply(g, recommendation));
            reason = (Value.Graphics, recommendation.Reason);
        });
        Shell.Say(LauncherPresentation.RecommendationNotice(recommendation.Preset, Value.Graphics.VrRenderScale, changed));
    }

    private void UndoClick(object sender, RoutedEventArgs e)
    {
        Shell.Act(Shell.Draft.UndoPreset);
        Shell.Say("Previous graphics restored. Save settings or launch to keep them.");
    }

    private void DefaultsClick(object sender, RoutedEventArgs e)
    {
        var standard = new Choices();
        Shell.Edit(c => c with
        {
            Graphics = GraphicsOptions.Defaults, VrCockpit = standard.VrCockpit, CockpitDriver = standard.CockpitDriver, CockpitExposureLimit = standard.CockpitExposureLimit,
            CockpitTextures = standard.CockpitTextures, HideImpactGlitch = standard.HideImpactGlitch, HideLensDust = standard.HideLensDust, RearMirrors = standard.RearMirrors,
        });
        Shell.Say("Graphics defaults restored. Save settings or launch to keep them.");
    }
    private void ReadHeadsetClick(object sender, RoutedEventArgs e) => Shell.RefreshHeadset();
}
