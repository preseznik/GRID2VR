namespace GRID2VR;

internal static class ControllerRumbleTests
{
    internal static void Run(string root, SessionClient client)
    {
        var saved = client.Load();
        try
        {
            var defaults = new Choices();
            Require(defaults.ControllerRumble == 300 && defaults.RumbleEngine == 40 && defaults.RumbleBraking == 60,
                "Controller rumble defaults are no longer 300% strength, 40% engine and 60% braking.");
            Require(SessionClient.ParseChoices("{}") == (defaults with { ModernInterface = false, Graphics = new() }), "Older settings did not gain controller rumble defaults.");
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
            Require(ControllerRumblePanel.StrengthHelp.Contains("100% is GRID 2's own") && ControllerRumblePanel.StrengthHelp.Contains("vibration setting still applies") &&
                ControllerRumblePanel.EffectsHelp.Contains("Only a controller you drive with") && ControllerRumblePanel.EffectsHelp.Contains("keeps on this PC") &&
                ControllerRumblePanel.EffectsHelp.Contains("extradata 3") && ControllerRumblePanel.EffectsHelp.Contains("still sent"), "Controller rumble help text lost a fact.");
            foreach (var modern in new[] { false, true })
                foreach (var dpi in new[] { 96, 144, 192 })
                {
                    using var panel = new ControllerRumblePanel();
                    using var font = new Font("Segoe UI", 10f * dpi / 96f);
                    panel.Font = font; panel.Dock = DockStyle.None; panel.Visible = true;
                    LauncherAppearance.Modern = modern; LauncherAppearance.Apply(panel); panel.LoadChoices(chosen);
                    Require(panel.ApplyTo(defaults) == chosen, "Controller rumble panel did not keep its values.");
                    ((ValueSlider)panel.Controls.Find("ControllerRumble", true).Single()).Value = 400;
                    ((ValueSlider)panel.Controls.Find("RumbleEngine", true).Single()).Value = 100;
                    ((ValueSlider)panel.Controls.Find("RumbleBraking", true).Single()).Value = 0;
                    client.Save(panel.ApplyTo(defaults));
                    using (var reopened = new ControllerRumblePanel())
                    {
                        reopened.LoadChoices(client.Load());
                        var restored = reopened.ApplyTo(defaults);
                        Require(restored == (defaults with { ControllerRumble = 400, RumbleEngine = 100, RumbleBraking = 0 }), "Controller rumble UI choices did not survive saving and reopening.");
                        var arguments = client.LaunchCommand(restored, true).ArgumentList;
                        Require(arguments[arguments.IndexOf("-Rumble") + 1] == "400,100,0", "Saved controller rumble did not reach the session worker in strength,engine,braking order.");
                    }
                    panel.LoadChoices(chosen);
                    foreach (var logicalWidth in new[] { 460, 820, 1320 })
                    {
                        panel.Width = logicalWidth * dpi / 96; panel.PerformLayout();
                        foreach (var row in panel.Controls.OfType<SettingRow>())
                            Require(row.Bottom <= panel.Height && row.Width <= panel.Width && !row.Controls[0].Bounds.IntersectsWith(row.Controls[1].Bounds), "Controller rumble row clipped or overlapped.");
                        foreach (var name in new[] { "ControllerRumbleNotice", "RumbleEffectsNotice" })
                        {
                            var notice = (Label)panel.Controls.Find(name, true).Single();
                            Require(notice.Right <= panel.Width && notice.Bottom <= panel.Height && !notice.UseMnemonic, "Controller rumble help clipped: " + name);
                        }
                        using var image = new Bitmap(panel.Width, panel.Height); panel.DrawToBitmap(image, panel.ClientRectangle);
                        if (logicalWidth is 460 or 1320) image.Save(Path.Combine(root, "build", $"launcher-controller-rumble-{logicalWidth}-{dpi}-{(modern ? "modern" : "classic")}.png"));
                    }
                    Require(panel.ApplyTo(defaults) == chosen, "Layout changed controller rumble preferences.");
                }
        }
        finally { client.Save(saved); }
    }
    private static void Require(bool condition, string reason) { if (!condition) throw new InvalidOperationException(reason); }
}
