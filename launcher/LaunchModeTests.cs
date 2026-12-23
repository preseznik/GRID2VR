namespace GRID2VR;

internal static class LaunchModeTests
{
    internal static void Run(SessionClient client)
    {
        static void Check(bool value) { if (!value) throw new InvalidOperationException("Launch mode regression."); }
        var original = client.Load();
        Check(new Choices().LaunchMode == "Practice" && new Choices().Opponents == 7 && new Choices().VrGarageMenus && new Choices().OpponentCars == "same");
        foreach (var mode in new[] { "Normal", "Online", "Practice", "Race" })
            foreach (var vr in new[] { false, true })
            foreach (var opponentCars in new[] { "same", "mixed", "class" })
            {
                var selected = original with { LaunchMode = mode, Opponents = 3, OpponentCars = opponentCars, Laps = 20, VrGarageMenus = !vr };
                client.Save(selected); Check(client.Load() == selected);
                var args = client.LaunchCommand(selected, vr).ArgumentList;
                Check(args[args.IndexOf("-LaunchMode") + 1] == mode);
                Check(args[args.IndexOf("-Opponents") + 1] == "3");
                Check(args[args.IndexOf("-OpponentCars") + 1] == opponentCars);
                Check(args[args.IndexOf("-Mode") + 1] == (vr ? "VR" : "Desktop"));
                Check(vr ? args[args.IndexOf("-VrGarageMenus") + 1] == "0" : !args.Contains("-VrGarageMenus"));
                Check(selected.Graphics == original.Graphics);
            }
        client.Save(original);
        foreach (var invalid in new[] { original with { LaunchMode = "Race; Stop-Process" }, original with { Opponents = 0 }, original with { Opponents = 8 }, original with { OpponentCars = "unknown" }, original with { OpponentCars = null! } })
        {
            var rejected = false;
            try { client.Save(invalid); } catch (ArgumentException) { rejected = true; }
            Check(rejected && client.Load() == original);
        }
        var focus = new ContentItem("foc", "Ford Focus ST", "hot_hatches", "Hot hatches");
        ContentItem[] cars = [focus, new("gol", "Volkswagen Golf R", "hot_hatches", "Hot hatches")];
        Check(LauncherPresentation.OpponentHint(focus, cars, "Race", "class").Contains("Class: Hot hatches"));
        Check(LauncherPresentation.OpponentHint(focus, [focus], "Race", "class").Contains("No other installed models"));
        Check(LauncherPresentation.OpponentHint(new("mod", "Custom"), cars, "Race", "class").Contains("Unknown vehicle class"));
        Check(LauncherPresentation.OpponentHint(focus, cars, "Practice", "mixed").Contains("kept for Race"));
    }
}
