namespace GRID2VR;

internal static class ChaseCameraTests
{
    internal static void Run(SessionClient client)
    {
        var saved = client.Load();
        try
        {
            var defaults = new Choices();
            Require(!defaults.ChaseFreeLook && !defaults.ChaseKeepAngle && !defaults.ChaseInvertVertical && !defaults.ChaseHorizontalOnly && defaults.ChaseMouseMode == "right" &&
                defaults.ChaseMaxZoomOut == 180 && defaults.ChaseMouseSensitivity == 100 && defaults.ChaseStickSensitivity == 100, "Chase defaults changed.");
            Require(SessionClient.ParseChoices("{}") == (defaults with { Graphics = new() }), "Older settings did not gain disabled chase defaults.");
            var chosen = defaults with { ChaseFreeLook = true, ChaseKeepAngle = true, ChaseMouseMode = "always", ChaseMaxZoomOut = 1000,
                ChaseMouseSensitivity = 25, ChaseStickSensitivity = 300, ChaseInvertVertical = true };
            client.Save(chosen); Require(client.Load() == chosen, "Chase preferences did not persist.");
            foreach (var mode in new[] { "Normal", "Practice", "Race" })
                foreach (var vr in new[] { false, true })
                    foreach (var mouseMode in new[] { "left", "right", "always" })
                    {
                        var arguments = client.LaunchCommand(chosen with { LaunchMode = mode, ChaseMouseMode = mouseMode, ChaseHorizontalOnly = true }, vr).ArgumentList;
                        foreach (var (key, value) in new[] { ("ChaseFreeLook", "1"), ("ChaseKeepAngle", "1"), ("ChaseMouseMode", mouseMode),
                            ("ChaseMaxZoomOut", "1000"), ("ChaseMouseSensitivity", "25"), ("ChaseStickSensitivity", "300"), ("ChaseInvertVertical", "1"), ("ChaseHorizontalOnly", "1") })
                            Require(arguments[arguments.IndexOf("-" + key) + 1] == value, "Launch route lost " + key);
                    }
            foreach (var invalid in new[] { chosen with { ChaseMouseMode = "unknown" }, chosen with { ChaseMaxZoomOut = 170 }, chosen with { ChaseMaxZoomOut = 181 },
                chosen with { ChaseMaxZoomOut = 1010 }, chosen with { ChaseMouseSensitivity = 24 }, chosen with { ChaseMouseSensitivity = 301 },
                chosen with { ChaseStickSensitivity = 24 }, chosen with { ChaseStickSensitivity = 301 } })
            {
                var rejected = false; try { SessionClient.Validate(invalid); } catch (ArgumentException) { rejected = true; }
                Require(rejected, "Invalid chase preferences accepted.");
            }
        }
        finally { client.Save(saved); }
    }
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
