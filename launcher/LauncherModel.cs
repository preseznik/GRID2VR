namespace GRID2VR;

// Rules for the settings the launcher window is editing: what each list offers, what stays
// selected and what a graphics choice means. The window keeps the pending values; Choices
// stays the only saved format.
internal static class LauncherModel
{
    // Converted tracks live in the CUSTOM tracks panel, not in the stock Event list.
    public static bool IsCustomTrack(string id) => id.Split('/') is [_, var location, _] && location.StartsWith("g2vr_", StringComparison.Ordinal);
    public static ContentItem[] StockRoutes(IEnumerable<ContentItem> tracks) => tracks.Where(t => !IsCustomTrack(t.Id)).ToArray();
    public static ContentItem[] Events(IEnumerable<ContentItem> routes) => routes.Select(t => t.Id[..t.Id.LastIndexOf('/')]).Distinct()
        .Select(id => new ContentItem(id, SessionClient.LocationLabel(id))).OrderBy(e => e.Label).ToArray();
    public static ContentItem? EventOf(IReadOnlyCollection<ContentItem> events, string? track) =>
        events.FirstOrDefault(e => track?.StartsWith(e.Id + "/", StringComparison.Ordinal) == true) ?? events.FirstOrDefault();
    public static ContentItem[] TracksIn(IEnumerable<ContentItem> routes, string? eventId) =>
        routes.Where(t => t.Id.StartsWith(eventId + "/", StringComparison.Ordinal)).ToArray();
    // Day, plus Night or Sunset where the selected route offers it (ProJict ce6f7296).
    public static ContentItem[] Conditions(string? track) => (track is null ? [TrackNames.Day] : TrackNames.Conditions(track))
        .Select(c => new ContentItem(c, TrackNames.ConditionLabel(c))).ToArray();
    // A refreshed list keeps its selection while that is still offered, else takes the first item.
    public static ContentItem? Keep(IReadOnlyCollection<ContentItem> items, string? id) => items.FirstOrDefault(i => i.Id == id) ?? items.FirstOrDefault();

    public static readonly ContentItem[] LaunchModes = [new("Normal", "Normal"), new("Online", "Online"), new("Practice", "Practice"), new("Race", "Race")];
    public static readonly ContentItem[] OpponentCars = [new("same", "Same car"), new("mixed", "Mixed"), new("class", "Same class")];
    public static readonly string[] Runtimes = ["VDXR", "SteamVR", "Default"];
    public static ContentItem[] QualityPresets =>
    [
        new("working", "Working VR defaults (Custom)"), new(GraphicsRecommendation.Preset, "VR Balanced"), new("potato", "Potato / Low-End"),
        .. GraphicsCatalog.Presets.Select(p => new ContentItem(p.Id, p.Label)), new("custom", "Custom"),
    ];

    // Settings from before the separate desktop scale store none; keep it that way until it is changed.
    public static int? DesktopRenderScale(int value, GraphicsOptions saved) => value == saved.RenderScale && saved.DesktopRenderScale is null ? null : value;
    // A resolution read for one runtime says nothing about another.
    public static HeadsetResolution? HeadsetFor(HeadsetResolution? headset, string? runtime) => headset is not null && headset.Runtime == runtime ? headset : null;
    public static string? HeadsetSummary(HeadsetResolution? headset, string? runtime, GraphicsOptions value) =>
        HeadsetFor(headset, runtime)?.Summary(value.VrRenderScale, value.VrFieldOfViewX, value.VrFieldOfViewY);
}

// Bound wheels must be the connected ones: a wheel Windows re-registered moves its
// bindings to it; a missing one is reported before the game starts without it.
internal static class DrivingDeviceCheck
{
    // connected returns null when controllers cannot be read. ask runs only for a missing
    // controller whose warning is on. False means the player cancelled the launch.
    public static bool Run(string root, Func<IReadOnlyList<(string Id, string Product, string Name)>?> connected,
        Func<IReadOnlyList<string>, (bool Launch, bool DontAskAgain)> ask, Action<string> notice)
    {
        var controls = DrivingControls.Load(root);
        if (!controls.Enabled || controls.Bindings.All(b => b.Keyboard || b.DeviceType == "xinput_pad")) return true;
        if (connected() is not { } devices) return true;
        var (retargeted, missing) = controls.ResolveDevices(devices);
        if (retargeted.Count != 0)
        {
            controls.Save(root);
            notice("Driving controls now use " + string.Join(", ", retargeted) + ": Windows re-registered it since your bindings were made.");
        }
        if (missing.Count == 0) return true;
        var names = missing.Distinct().ToList();
        if (!controls.WarnMissingDevices)
        {
            notice("Not connected: " + string.Join(", ", names) + ". Launching without " + (names.Count == 1 ? "it" : "them") +
                "; your driving bindings can turn this warning back on.");
            return true;
        }
        var (launch, dontAskAgain) = ask(names);
        if (!launch)
        {
            notice("Launch cancelled. Connect the controller, then launch again.");
            return false;
        }
        if (!dontAskAgain) return true;
        controls.WarnMissingDevices = false;
        try { controls.Save(root); notice("This warning is off now. Your driving bindings can turn it back on."); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { notice("Don't ask again was not saved: " + error.Message); }
        return true;
    }

    // The same for the button that opens the seat and HUD panel. A key always opens it as well, so nothing needs to be asked.
    public static void Panel(string root, Func<IReadOnlyList<(string Id, string Product, string Name)>?> connected, Action<string> notice)
    {
        var seats = SeatAlignment.Load(root);
        if (!seats.InGameSeat || seats.PanelInputs.All(b => b.Keyboard || b.DeviceType == "xinput_pad") || connected() is not { } devices) return;
        var bound = new DrivingControls { Bindings = seats.PanelInputs }; var (retargeted, missing) = bound.ResolveDevices(devices);
        if (retargeted.Count != 0) { seats.PanelInputs = bound.Bindings; seats.Save(root); }
        if (missing.Count != 0) notice($"Not connected: {string.Join(", ", missing.Distinct())}. Open the seat and HUD panel with {Wpf.BindingRow.Name(PanelOpener.All(seats.PanelInputs)[0])}.");
    }
}
