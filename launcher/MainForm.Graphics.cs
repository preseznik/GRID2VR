using System.Text.Json;

namespace GRID2VR;

internal sealed partial class MainForm
{
    private readonly ComboBox graphicsPreset = Choice("GraphicsPreset");
    private readonly Button potatoPreset = Button("Potato / Low-End", "PotatoPreset");
    private readonly Button recommendPreset = Button("Recommend for this PC", "RecommendGraphics");
    private readonly Button undoPreset = Button("Undo preset", "UndoGraphicsPreset");
    private readonly FlowLayoutPanel presetActions = new() { Name = "GraphicsPresetActions", AutoSize = true, Dock = DockStyle.Top, WrapContents = true };
    // Recommendation reasons are worth quoting, so the hint is selectable text.
    private readonly SelectableStatusText presetHint = new() { AccessibleName = "Graphics preset explanation", Margin = new Padding(0, 4, 0, 10) };
    private readonly Label lastPerformance = TextLabel("None measured yet. Launch VR and drive for at least 10 seconds.");
    private readonly Dictionary<string, ComboBox> qualityEditors = new();
    private GraphicsOptions? presetUndo;
    private MeasuredPerformance? measuredPerformance;
    private GpuInfo? detectedGpu;
    private bool gpuDetected;

    private void InitializeGraphicsPresets(Control parent)
    {
        Section(parent, "Graphics preset");
        graphicsPreset.Items.AddRange(LauncherModel.QualityPresets);
        graphicsPreset.SelectedIndex = 0;
        Field(parent, "Quality preset", graphicsPreset);
        presetActions.Controls.AddRange([recommendPreset, potatoPreset, undoPreset]); parent.Controls.Add(presetActions);
        presetHint.Name = "GraphicsPresetHint"; parent.Controls.Add(presetHint);
        lastPerformance.Name = "LastVrPerformance"; lastPerformance.Tag = "hint";
        Field(parent, "Last VR session", lastPerformance);
        undoPreset.Enabled = false;
        graphicsPreset.SelectionChangeCommitted += (_, _) => SelectGraphicsPreset(ChoiceId(graphicsPreset));
        potatoPreset.Click += (_, _) => SelectGraphicsPreset("potato");
        recommendPreset.Click += (_, _) => RecommendGraphics();
        undoPreset.Click += (_, _) =>
        {
            if (presetUndo is not { } previous) return;
            presetUndo = null; ApplyGraphics(previous); undoPreset.Enabled = false;
            notice.Text = "Previous graphics restored. Save settings or launch to keep them.";
        };
    }

    private void InitializeQualityEditors(Control parent)
    {
        qualityEditors.Add("TreeDetail", treeDetail); qualityEditors.Add("ObjectDetail", objectDetail);
        qualityEditors.Add("CrowdDetail", crowdDetail); qualityEditors.Add("TextureFiltering", textureFiltering);
        foreach (var category in GraphicsCatalog.Categories)
        {
            if (!qualityEditors.TryGetValue(category.Field, out var editor))
            {
                editor = Choice(category.Field); qualityEditors.Add(category.Field, editor);
                Field(parent, category.Label, editor);
            }
            editor.Items.Clear();
            editor.Items.AddRange(category.Choices.Where(c => category.Available || c.Id == category.Default)
                .Select(c => new ContentItem(c.Id, c.Label)).ToArray());
            SelectChoice(editor, category.Default);
            editor.SelectedIndexChanged += (_, _) => GraphicsEdited();
            if (!category.Available) tips.SetToolTip(editor, "Requires Intel-specific graphics extensions. Kept Off until capability detection is qualified; presets do not enable it.");
        }
        parent.Controls.Add(TextLabel("Intel-specific extensions remain Off until capability detection is verified. Automatic hardware detection is not a fixed preset and is not offered here. VR keeps motion blur suppressed and the low-detail cockpit wheel animated."));
        parent.Controls.Add(TextLabel("Launcher settings are applied on every launch. Changes made inside GRID 2 affect that session only; use these controls to keep your preferences."));
    }

    private GraphicsOptions CurrentQuality(GraphicsOptions value) => GraphicsCatalog.WithQuality(value,
        qualityEditors.Where(p => !GraphicsCatalog.LegacyFields.Contains(p.Key))
            .Select(p => new KeyValuePair<string, string>(p.Key, ChoiceId(p.Value))));

    private void InitializeGraphicsEditTracking()
    {
        foreach (var editor in new[] { vrMsaa, desktopMsaa, vrFieldOfViewCrop }) editor.SelectedIndexChanged += (_, _) => GraphicsEdited();
        foreach (var editor in new[] { desktopVSync, desktopBorderless, vrMirrorBorderless, hudFollow }) editor.CheckedChanged += (_, _) => GraphicsEdited();
        renderScale.ValueChanged += (_, _) => GraphicsEdited();
        vrFieldOfView.ValueChanged += (_, _) => GraphicsEdited();
        desktopRenderScale.ValueChanged += (_, _) => GraphicsEdited();
        hudDistance.ValueChanged += (_, _) => GraphicsEdited();
    }

    private void ClearGraphicsPresetUndo() { presetUndo = null; undoPreset.Enabled = false; }

    private void GraphicsEdited()
    {
        if (updatingResolution) return;
        // An old whole-selection snapshot must never discard later manual edits.
        ClearGraphicsPresetUndo(); UpdateGraphicsPreset();
    }

    private void SelectGraphicsPreset(string id)
    {
        if (id == "custom") { UpdateGraphicsPreset(); return; }
        var previous = CurrentGraphics();
        var next = GraphicsCatalog.ApplyPreset(previous, id);
        if (next != previous) presetUndo = previous;
        ApplyGraphics(next); EnableActions();
        notice.Text = LauncherPresentation.PresetNotice(id);
    }

    private void RecommendGraphics()
    {
        if (!gpuDetected) { detectedGpu = GraphicsRecommendation.DetectGpu(); gpuDetected = true; }
        var previous = CurrentGraphics();
        var recommendation = GraphicsRecommendation.Recommend(LauncherModel.HeadsetFor(headsetResolution, runtime.SelectedItem as string), detectedGpu, measuredPerformance, previous);
        var next = GraphicsRecommendation.Apply(previous, recommendation);
        if (next != previous) presetUndo = previous;
        ApplyGraphics(next); EnableActions();
        presetHint.Text = recommendation.Reason;
        notice.Text = LauncherPresentation.RecommendationNotice(recommendation.Preset, next.VrRenderScale, changed: next != previous);
    }

    private void UpdateMeasuredPerformance(JsonElement summary, JsonElement graphics, bool current)
    {
        measuredPerformance = MeasuredPerformance.Parse(summary, graphics);
        lastPerformance.Text = measuredPerformance is null ? "None measured yet. Launch VR and drive for at least 10 seconds."
            : (current ? "Current session so far: " : "") + measuredPerformance.Describe();
    }

    private void UpdateGraphicsPreset()
    {
        if (updatingResolution || qualityEditors.Count != GraphicsCatalog.Categories.Count) return;
        var id = GraphicsCatalog.PresetId(CurrentGraphics());
        SelectChoice(graphicsPreset, id);
        presetHint.Text = LauncherPresentation.PresetHint(id);
    }

    private void EnableGraphicsEditors(LauncherState now)
    {
        graphicsPreset.Enabled = potatoPreset.Enabled = recommendPreset.Enabled = now.Editable;
        undoPreset.Enabled = now.CanUndoGraphics;
        foreach (var category in GraphicsCatalog.Categories) qualityEditors[category.Field].Enabled = now.Editable && category.Available;
    }
}
