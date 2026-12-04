namespace GRID2VR;

// Controls -> Driving -> Controller rumble (src/controller_rumble.h, ported from GRID Autosport VR
// 0.2.16). Rumble sets the strength of GRID 2's own Xbox controller rumble; Engine and Braking add
// rumble the game does not have, from its motion telemetry. Every launch, VR and Desktop.
internal sealed class ControllerRumblePanel : VerticalStack
{
    private readonly ValueSlider strength = new("ControllerRumble", Choices.MinControllerRumble, Choices.MaxControllerRumble, Choices.DefaultControllerRumble, Choices.ControllerRumbleStep, "%");
    private readonly ValueSlider engine = new("RumbleEngine", 0, 100, Choices.DefaultRumbleEngine, Choices.RumbleEffectStep, "%");
    private readonly ValueSlider braking = new("RumbleBraking", 0, 100, Choices.DefaultRumbleBraking, Choices.RumbleEffectStep, "%");
    internal const string StrengthHelp = "Sets how strongly an Xbox controller rumbles. GRID 2's own rumble is weak: you mostly feel hard hits, " +
        "and hardly kerbs, surfaces or scrapes. Above 100%, weak rumble is about that many times stronger and strong rumble rises towards full, " +
        "so crashes still stand out. 100% is GRID 2's own. GRID 2's own vibration setting still applies. Changes apply on the next launch.";
    internal const string EffectsHelp = "GRID 2 has no rumble for the engine while you drive, or for braking. Engine adds a hum that rises with the revs " +
        "and a pulse on the rev limiter. Braking adds rumble as you brake at speed, and a fast pulse when a wheel locks or ABS works. 0% turns either off. " +
        "Only a controller you drive with gets them. They come from GRID 2's motion telemetry, which the session keeps on this PC. " +
        "If you already send telemetry to SimHub or another app with extradata 3, it is read on its way and still sent.";

    public ControllerRumblePanel()
    {
        Name = "ControllerRumbleControls";
        Controls.Add(new SettingRow("Controller rumble", strength));
        Controls.Add(new Label { Name = "ControllerRumbleNotice", Text = StrengthHelp, AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 4, 0, 8) });
        Controls.Add(new SettingRow("Engine", engine));
        Controls.Add(new SettingRow("Braking", braking));
        Controls.Add(new Label { Name = "RumbleEffectsNotice", Text = EffectsHelp, AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 4, 0, 8) });
    }

    internal void LoadChoices(Choices value)
    {
        strength.Value = value.ControllerRumble; engine.Value = value.RumbleEngine; braking.Value = value.RumbleBraking;
    }

    internal Choices ApplyTo(Choices value) => value with { ControllerRumble = strength.Value, RumbleEngine = engine.Value, RumbleBraking = braking.Value };
}
