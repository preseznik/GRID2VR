using System.Text.Json;

namespace GRID2VR;

// Text shared by the UI and its window-free checks.
internal static class LauncherPresentation
{
    public static ContentItem[] FilterCars(IEnumerable<ContentItem> cars, string query) => cars
        .Where(car => car.Label.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase) || car.Id.Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();

    public static string CarCount(int matches, int installed) => matches == 0 ? "No matching cars. Clear or change the search." : $"{matches} of {installed} installed cars";

    public static string PresetHint(string id) => id switch
    {
        "potato" => "Potato: Ultra Low quality · VR MSAA Off · 70% VR scale (49% of the pixels at 100%). Headset output stays unchanged.",
        GraphicsRecommendation.Preset => "VR Balanced: High quality · Medium crowd · VR MSAA Off. Recommend for this PC also picks a VR render scale.",
        "custom" => "Custom quality settings are active, including options hidden in Simple view. Switching views never resets them.",
        "working" => "The original working VR quality profile. Presets change quality only; resolution and MSAA have their own controls.",
        _ => "Native DX11 quality preset. Intel-only extensions stay Off. Resolution and MSAA are unchanged."
    };

    public static string PresetNotice(string id) => id switch
    {
        "potato" => "Potato selected: Ultra Low, VR MSAA Off, 70% render scale. Save settings or launch to keep it.",
        GraphicsRecommendation.Preset => "VR Balanced selected: High quality, Medium crowd, VR MSAA Off. Render scale is unchanged. Save settings or launch to keep it.",
        _ => "Graphics preset selected. Save settings or launch to keep it. Resolution and anti-aliasing are unchanged."
    };

    public static string RecommendationNotice(string preset, int renderScale, bool changed) => !changed ? "Your current graphics settings are already the recommendation."
        : $"Recommended {preset switch { "potato" => "Potato", GraphicsRecommendation.Keep => "your current quality", _ => "VR Balanced" }} at {renderScale}% VR render scale. Save settings or launch to keep it, or select Undo preset.";

    public static string LayerBypasses(int count) => count switch { 0 => "No remembered OpenXR layer bypasses.", 1 => "1 remembered OpenXR layer bypass.", _ => $"{count} remembered OpenXR layer bypasses." };

    public static string LaunchNotice(bool vr, int key, int modifiers, string layerWarning) =>
        (vr ? $"Select GRID 2 while it loads. VR starts once the game and tracking are ready. Press {RecenterShortcut.Label(key, modifiers)} in the game to recenter." : "") + (layerWarning.Length > 0 ? " " + layerWarning : "");

    public static string OpponentHint(ContentItem? car, IEnumerable<ContentItem> cars, string mode, string selection)
    {
        if (mode != "Race") return "Your opponent car choice is kept for Race mode.";
        if (selection == "same") return "All opponents use your selected car.";
        if (selection == "mixed") return "Mixed: all installed vehicle classes. Models repeat when needed.";
        if (car == null) return "Select a car to see its class.";
        if (string.IsNullOrEmpty(car.ClassId)) return "Unknown vehicle class: opponents use your selected car.";
        return $"Class: {car.ClassName}. " + (cars.Any(c => c.Id != car.Id && c.ClassId == car.ClassId)
            ? "Vehicle category; no tier restriction." : "No other installed models in this class; opponents use your car.");
    }

    public static string CockpitNote(ContentItem car) => car.CockpitAvailable ? ""
        : $"{(car.Dlc ? "DLC car" : "This car")} uses original cameras; custom VR cockpit and seat alignment are unavailable.";

    public static string ModeHint(string mode) => mode switch
    {
        "Normal" => "Opens GRID 2's own menus. Choose your event in the game.",
        "Online" => "Opens the game menus for online races. Newer wheels drive through the launcher bindings, without the game's force feedback.",
        "Race" => "Goes straight to the track with computer-controlled opponents.",
        _ => "Goes straight to the track on your own.",
    };

    public static string MeasuredScene(JsonElement receipt, bool current)
    {
        var prefix = current ? "Current session: " : "Last session: ";
        var requested = Size(receipt, "requested", out var requestedWidth, out var requestedHeight);
        var observed = receipt.ValueKind == JsonValueKind.Object && receipt.TryGetProperty("sceneObserved", out var flag) && flag.ValueKind == JsonValueKind.True;
        if (!observed || !Size(receipt, "scene", out var width, out var height))
            return requested ? $"{prefix}scene not yet observed (requested {requestedWidth} × {requestedHeight})."
                : current ? "Current session: scene not yet measured." : "No measured scene from the last session.";
        var actual = $"{prefix}{width} × {height}";
        if (!requested) return actual + " · requested size unavailable.";
        return actual + (width == requestedWidth && height == requestedHeight
            ? " · matches this session's request."
            : $" · mismatch: requested {requestedWidth} × {requestedHeight}.");
    }

    private static bool Size(JsonElement receipt, string key, out int width, out int height)
    {
        width = height = 0;
        return receipt.ValueKind == JsonValueKind.Object && receipt.TryGetProperty(key, out var size) && size.ValueKind == JsonValueKind.Object &&
            size.TryGetProperty("width", out var w) && w.ValueKind == JsonValueKind.Number && w.TryGetInt32(out width) && width > 0 &&
            size.TryGetProperty("height", out var h) && h.ValueKind == JsonValueKind.Number && h.TryGetInt32(out height) && height > 0;
    }

    public const string ChaseCamera = "Enable Free look for close and far chase views while driving or watching an offline race replay, on desktop or in VR. " +
        "Choose Hold left or Hold right to require a mouse button, or Always on to look around without holding a button. You can also use the controller's right stick. Scroll to zoom without holding a mouse button.\n\n" +
        "Hold R3 to look behind; release returns to the ordinary chase angle, even with Keep camera angle enabled. " +
        "Keep camera angle retains your selected orbit while driving. Invert vertical applies to mouse and stick. " +
        "Left / right only turns the camera around the car without raising or lowering it. " +
        "Zoom changes distance while preserving the native field of view; obstructions can keep the camera closer.\n\n" +
        "Menus and loss of focus suspend camera input. Release camera inputs before resuming. " +
        "You can move the camera during paused replay. Pause and rewind suspend automatic camera return; native replay controls still work. " +
        "Orbit and zoom reset when the camera or car changes, after seeking, or on leaving replay. Flashback camera controls are not supported.\n\n" +
        "Changes apply on the next launch; the existing VR replay presentation setting still applies.";
}
