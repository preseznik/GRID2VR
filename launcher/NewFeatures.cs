namespace GRID2VR;

// "*new*" marks on launcher features added since the last release (iztok's d7611e2c, as in DIRT3VR),
// drawn in the launcher's red accent. A mark shows in development builds before the release that
// first ships it and in that release's Experimental builds; Stable releases never show marks, and
// the next version drops them.
internal static class NewFeatures
{
    public const string Mark = "*new*";
    // The next release. After each release, set the next version and remove the released entries
    // (NewFeaturesTests fails once this build is past NextVersion). Marks should stay until the next
    // Stable (ProJict 93f6bbb7), so until that rule lands, 0.2.16's entries carry forward.
    public const string NextVersion = "0.2.42";

    // Control or section names, and the version that first marks them. 0.2.15 shipped before the
    // marks existed, so its launcher additions are marked in 0.2.16.
    private static readonly Dictionary<string, string> Since = new(StringComparer.Ordinal)
    {
        ["NativeLeftEye"] = NextVersion, ["LastVrPerformance"] = NextVersion, ["RecommendGraphics"] = NextVersion,
        ["SectionVRcompatibility"] = NextVersion, ["DrivingControls"] = NextVersion, ["VrFieldOfView"] = NextVersion, ["VrFieldOfViewCrop"] = NextVersion,
        ["LaunchMode"] = NextVersion,
        ["Runtime"] = NextVersion,
        ["SponsorDepthBias"] = NextVersion,
        ["CockpitDepthPrecision"] = NextVersion,
        ["DesktopSeatPosition"] = NextVersion, ["Desktop cockpit FOV"] = NextVersion, ["InGameSeatAdjustment"] = NextVersion, ["BindPanel"] = NextVersion,
        ["MatchWheel"] = NextVersion, ["HudSize"] = NextVersion, ["HudHeight"] = NextVersion, ["HudRight"] = NextVersion,
        ["ForceFeedbackOverride"] = NextVersion,
        ["ChaseHorizontalOnly"] = NextVersion,
        ["Conditions"] = NextVersion, ["HideLensDust"] = NextVersion, ["CustomTracks"] = NextVersion,
        ["RearMirrors"] = NextVersion,
        ["ControllerRumble"] = NextVersion, ["RumbleEngine"] = NextVersion, ["RumbleBraking"] = NextVersion,
        ["LogHistory"] = NextVersion, ["CleanTrackZips"] = NextVersion,
    };

    public static IReadOnlyDictionary<string, string> Listed => Since;

    // Whether a feature first marked in firstVersion is marked in a build of buildVersion.
    public static bool Shown(string? buildVersion, bool experimental, string firstVersion)
    {
        if (buildVersion is null || !Version.TryParse(buildVersion.Split('-', '+')[0], out var build) || !Version.TryParse(firstVersion, out var first)) return false;
        var order = build.CompareTo(first);
        return order < 0 || (order == 0 && experimental);
    }

    public static IReadOnlyList<string> NamesFor(string? buildVersion, bool experimental) =>
        Since.Where(entry => Shown(buildVersion, experimental, entry.Value)).Select(entry => entry.Key).ToArray();
}
