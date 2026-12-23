namespace GRID2VR;

internal static class NewFeaturesTests
{
    internal static void Run()
    {
        static void Check(bool ok, string message) { if (!ok) throw new Exception("New features: " + message); }
        var next = NewFeatures.NextVersion;
        Check(NewFeatures.Shown("0.2.1", false, next), "a development build before the release shows the marks");
        Check(NewFeatures.Shown(next, true, next) && NewFeatures.Shown(next + "+abc", true, next), "the release's Experimental build shows them");
        Check(!NewFeatures.Shown(next, false, next), "a Stable release never shows them");
        Check(!NewFeatures.Shown("0.2.17", true, "0.2.16") && !NewFeatures.Shown("0.3.0", false, "0.2.16"), "the next version drops them");
        Check(!NewFeatures.Shown("garbage", true, next) && !NewFeatures.Shown(null, true, next), "an unreadable version shows nothing");
        Check(NewFeatures.NamesFor(next, false).Count == 0 && NewFeatures.NamesFor(next, true).Count == NewFeatures.Listed.Count, "a Stable build marks nothing; the Experimental build marks every listed feature");
        // Release upkeep: after each release, move NextVersion on and drop the released entries.
        Check(NewFeatures.Listed.Values.All(v => v == next), "only the next release's features are listed");
        Check(Version.TryParse(Updates.CurrentVersion, out var build) && build <= Version.Parse(next),
            $"this build ({Updates.CurrentVersion}) is past {next}; update NewFeatures after a release");
    }
}
