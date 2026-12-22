using System.Text.Json;
using static GRID2VR.StatusJson;

namespace GRID2VR;

// Session status JSON readers. A missing or mistyped value reads as absent.
internal static class StatusJson
{
    public static JsonElement Child(JsonElement value, string key) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var child) && child.ValueKind == JsonValueKind.Object ? child : JsonSerializer.SerializeToElement(new { });
    public static bool Flag(JsonElement value, string key) => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.True;
    public static string TextValue(JsonElement value, string key, string fallback = "loading") => value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString()! : fallback;
}

// One reading of Session-Control.ps1 -Action Status, and the sentence that describes it.
internal sealed class SessionStatus(JsonElement data)
{
    public const string Ready = "Ready. Select a car and track, then Launch or Launch VR.";
    private readonly JsonElement session = Child(data, "session"), renderer = Child(data, "status");
    public JsonElement Last { get; } = Child(data, "last");
    public bool Pending => Flag(data, "pending");
    public bool Active => Flag(session, "workerAlive") || (Flag(Last, "workerAlive") && TextValue(Last, "state") == "starting");
    public bool Headset => TextValue(session, "mode") == "Headset";
    public bool Stopped => Flag(data, "stopped");

    // starting: a launch was requested moments ago and may not have reported yet.
    // Throws for a renderer state that is not a number: the session is then unreadable.
    public string Describe(bool starting, bool packaged)
    {
        var failed = Flag(renderer, "failed");
        var rendering = !failed && renderer.TryGetProperty("state", out var phase) && phase.GetInt32() == 0;
        if (Pending && !Active) return "Recovery pending. Close GRID 2 and choose Restore original files.";
        if (Pending && failed) return "VR stopped on a rendering guard. Quit GRID 2 or choose End session.";
        if (Pending && Stopped) return "VR stopped. Quit GRID 2 or choose End session to finish recovery.";
        if (Pending && rendering) return "VR active · " + TextValue(session, "runtime") + (!packaged && Flag(Last, "previewVrFixes") ? " · Preview VR fixes" : "");
        if (Pending) return Headset ? "Waiting for game / tracking: " + TextValue(Child(data, "readiness"), "reason") : "Desktop session running.";
        if (Active || starting) return "Preparing session…";
        return TextValue(Last, "state") == "failed" ? "Launch stopped. You can try again or open Logs for details." : TextValue(Last, "message", Ready);
    }
}

// What the launcher allows right now. A window fills in the facts, then applies the rules
// below to its own controls, so every window offers the same actions at the same time.
internal sealed record LauncherState
{
    // Session: Known once a status was read; Starting while a launch has not reported yet.
    public bool Known { get; init; }
    public bool Pending { get; init; }
    public bool Active { get; init; }
    public bool Headset { get; init; }
    public bool Stopped { get; init; }
    public bool Starting { get; init; }
    // Launcher: Loaded once the installed content was read; Selected with a car, track and runtime.
    public bool Loaded { get; init; }
    public bool Selected { get; init; }
    public bool Busy { get; init; }
    public bool CapturingRecenter { get; init; }
    public bool QueryingHeadset { get; init; }
    public bool Advanced { get; init; }
    // Choices that change what else can be chosen.
    public string Mode { get; init; } = "Practice";
    public bool PointToPoint { get; init; }
    public int ConditionCount { get; init; }
    public bool CustomTracks { get; init; }
    public bool CustomTrackBlocked { get; init; }
    public bool CustomTrackWorking { get; init; }
    public bool PerformanceDisplay { get; init; }
    public bool VrCockpit { get; init; }
    public bool GraphicsUndo { get; init; }

    public static bool ChosenInGame(string mode) => mode is "Normal" or "Online";
    public static bool UsesCustomTrack(bool customTracks, string mode) => customTracks && mode is "Practice" or "Race";
    private bool InGame => ChosenInGame(Mode);
    private bool Race => Mode == "Race";

    public bool Idle => Known && CanChangeSession && !Starting;
    public bool Editable => Loaded && Idle && !CapturingRecenter;

    public bool CanLaunch => Editable && Selected && !CustomTrackWorking && !(CustomTrackBlocked && UsesCustomTrack(CustomTracks, Mode));
    public bool CanLaunchVr => CanLaunch && !QueryingHeadset;
    public bool CanSave => Loaded && Selected && !Busy && !CapturingRecenter;
    public bool CanRecover => Known && Pending && !Active && !Busy;
    public bool CanStopVr => Known && Active && Headset && !Stopped && !Busy;
    public bool CanEndSession => Known && Active && Pending && !Busy;
    public bool CanRefreshHeadset => Loaded && CanChangeSession && !CapturingRecenter && !QueryingHeadset;

    // Launch mode and runtime.
    public bool CanChangeSession => !Busy && !Active && !Pending;
    public bool CanChangeEvent => CanChangeSession && !InGame;
    public bool CanChangeConditions => CanChangeEvent && ConditionCount > 1;
    public bool CanChangeLaps => Editable && !InGame && !PointToPoint;
    public bool CanChangeOpponents => Editable && Race;
    // Recenter key and driving bindings.
    public bool CanChangeControls => Loaded && Idle;
    // Chase camera, force feedback and rumble can be set for the next launch while a session runs.
    public bool CanPrepareNext => Loaded && !Busy && !CapturingRecenter;
    public bool CanPlacePerformance => Editable && PerformanceDisplay;
    public bool CanAdjustCockpit => Editable && VrCockpit;
    public bool CanUndoGraphics => Editable && GraphicsUndo;

    public bool ShowStockTracks => !CustomTracks && (Advanced || !InGame);
    // Simple view leaves out what the launch mode does not use.
    public bool ShowEvent => Advanced || !InGame;
    public bool ShowOpponents => Advanced || Race;

    public string LapsHint => InGame ? $"{Mode} uses the event options you choose in the game."
        : PointToPoint ? "Point-to-point route: one run. Your circuit lap setting is kept." : "Choose 1–20 laps for circuit and city routes.";

    // Why an update cannot be installed now; null when it can.
    public string? UpdateBlock => Active ? "End the GRID 2 session before updating."
        : Pending ? "Restore original files before updating."
        : Busy ? "Waiting for the launcher to finish…"
        : !Known ? "Waiting for session status. Check the Launcher tab if this continues."
        : !Idle ? "Waiting for GRID 2 to finish starting…"
        : CustomTrackWorking ? "Wait for the track installation to finish."
        : null;
}
