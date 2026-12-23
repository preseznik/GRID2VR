namespace GRID2VR;

internal static class ControllerRumbleTests
{
    internal static void Run(SessionClient client)
    {
        var saved = client.Load();
        try
        {
            var defaults = new Choices();
            Require(defaults.ControllerRumble == 300 && defaults.RumbleEngine == 40 && defaults.RumbleBraking == 60,
                "Controller rumble defaults are no longer 300% strength, 40% engine and 60% braking.");
            Require(SessionClient.ParseChoices("{}") == (defaults with { Graphics = new() }), "Older settings did not gain controller rumble defaults.");
            // An invalid saved value falls back to its default; the other settings are kept.
            var parsed = SessionClient.ParseChoices("{\"ControllerRumble\":305,\"RumbleEngine\":101,\"RumbleBraking\":-5,\"Laps\":3}");
            Require(parsed.ControllerRumble == 300 && parsed.RumbleEngine == 40 && parsed.RumbleBraking == 60 && parsed.Laps == 3, "Invalid saved rumble settings were not reset to their defaults.");
            parsed = SessionClient.ParseChoices("{\"ControllerRumble\":90,\"RumbleEngine\":7,\"RumbleBraking\":55}");
            Require(parsed.ControllerRumble == 300 && parsed.RumbleEngine == 40 && parsed.RumbleBraking == 55, "Rumble settings off the slider steps were kept.");
            var chosen = defaults with { ControllerRumble = 150, RumbleEngine = 0, RumbleBraking = 85 };
            client.Save(chosen); Require(client.Load() == chosen, "Controller rumble preferences did not persist.");
            foreach (var invalid in new[] { chosen with { ControllerRumble = 90 }, chosen with { ControllerRumble = 410 }, chosen with { ControllerRumble = 155 },
                chosen with { RumbleEngine = -5 }, chosen with { RumbleEngine = 105 }, chosen with { RumbleBraking = 3 } })
            {
                var rejected = false; try { SessionClient.Validate(invalid); } catch (ArgumentException) { rejected = true; }
                Require(rejected, "Invalid controller rumble settings accepted.");
            }
            // Every mode, VR and Desktop; nothing while all three are off.
            foreach (var mode in new[] { "Normal", "Online", "Practice", "Race" })
                foreach (var vr in new[] { false, true })
                {
                    foreach (var (value, expected) in new[] { (defaults, "300,40,60"), (chosen, "150,0,85"), (defaults with { ControllerRumble = 100, RumbleEngine = 0, RumbleBraking = 5 }, "100,0,5"),
                        (defaults with { ControllerRumble = 110, RumbleEngine = 0, RumbleBraking = 0 }, "110,0,0") })
                    {
                        var arguments = client.LaunchCommand(value with { LaunchMode = mode }, vr).ArgumentList;
                        var at = arguments.IndexOf("-Rumble");
                        Require(at >= 0 && arguments[at + 1] == expected && arguments.Count(a => a == "-Rumble") == 1, $"Controller rumble lost in {mode} {(vr ? "VR" : "Desktop")}.");
                    }
                    Require(!client.LaunchCommand(defaults with { LaunchMode = mode, ControllerRumble = 100, RumbleEngine = 0, RumbleBraking = 0 }, vr).ArgumentList.Contains("-Rumble"),
                        "Controller rumble sent while it is the game's own with no engine or braking rumble.");
                }
            var (strength, effects) = (LauncherTips.Text["ControllerRumble"], LauncherTips.Text["RumbleEngine"]);
            Require(strength.Contains("100% is GRID 2's own") && strength.Contains("vibration setting still applies") && effects.Contains("Only a controller you drive with") &&
                effects.Contains("keeps on this PC") && effects.Contains("extradata 3") && effects.Contains("still sent") && effects == LauncherTips.Text["RumbleBraking"], "Controller rumble help text lost a fact.");
        }
        finally { client.Save(saved); }
    }
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
