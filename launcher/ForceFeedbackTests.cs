namespace GRID2VR;

internal static class ForceFeedbackTests
{
    internal static void Run(SessionClient client)
    {
        var saved = client.Load();
        try
        {
            var defaults = new Choices();
            Require(!defaults.ForceFeedbackOverride && defaults.ForceFeedbackStrength == 100 && defaults.ForceFeedbackWeight == 100 && defaults.ForceFeedbackEffects == 100,
                "Force feedback defaults are no longer off with GRID 2's force unchanged (strength, weight and vibration 100%).");
            Require(SessionClient.ParseChoices("{}") == (defaults with { Graphics = new() }), "Older settings did not gain force feedback defaults.");
            var chosen = defaults with { ForceFeedbackOverride = true, ForceFeedbackStrength = 0, ForceFeedbackWeight = 1, ForceFeedbackEffects = 100 };
            client.Save(chosen); Require(client.Load() == chosen, "Force feedback preferences did not persist.");
            // Every mode, VR and Desktop; nothing at all while the override is off.
            foreach (var mode in new[] { "Normal", "Online", "Practice", "Race" })
                foreach (var vr in new[] { false, true })
                {
                    var arguments = client.LaunchCommand(chosen with { LaunchMode = mode }, vr).ArgumentList;
                    var at = arguments.IndexOf("-ForceFeedback");
                    Require(at >= 0 && arguments[at + 1] == "0,1,100" && arguments.Count(a => a == "-ForceFeedback") == 1, $"Force feedback lost in {mode} {(vr ? "VR" : "Desktop")}.");
                    Require(!client.LaunchCommand(chosen with { LaunchMode = mode, ForceFeedbackOverride = false }, vr).ArgumentList.Contains("-ForceFeedback"),
                        "Force feedback sent while launcher settings are off.");
                }
            foreach (var invalid in new[] { chosen with { ForceFeedbackStrength = -1 }, chosen with { ForceFeedbackStrength = 101 }, chosen with { ForceFeedbackWeight = 0 },
                chosen with { ForceFeedbackWeight = 101 }, chosen with { ForceFeedbackEffects = -1 }, chosen with { ForceFeedbackEffects = 101 } })
            {
                var rejected = false; try { SessionClient.Validate(invalid); } catch (ArgumentException) { rejected = true; }
                Require(rejected, "Invalid force feedback settings accepted.");
            }
        }
        finally { client.Save(saved); }
    }
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
