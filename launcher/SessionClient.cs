using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GRID2VR;

internal sealed record Choices(string Car = "pag", string Track = "p2p/okutama/route_1", string Runtime = "VDXR", int RecenterKey = 121, int RecenterModifiers = 0, int Laps = 1)
{
    public GraphicsOptions Graphics { get; init; } = GraphicsOptions.Defaults;
    public bool PreviewVrFixes { get; init; }
    public bool SkipIntro { get; init; }
    public bool DiagnosticLogging { get; init; }
    public bool CleanTrackZips { get; init; } = true;
    public bool PerformanceDisplay { get; init; }
    public bool PerformanceFollowView { get; init; } = true;
    public string LaunchMode { get; init; } = "Practice";
    public int Opponents { get; init; } = 7;
    public string OpponentCars { get; init; } = "same";
    public bool VrReplayCameras { get; init; } = true;
    public bool VrGarageMenus { get; init; } = true;
    // Faster stereo, on by default: the game's own render is the left eye; only the right eye is replayed.
    public bool NativeLeftEye { get; init; } = true;
    // Experimental banner flicker fix (ProJict 6a887534): depth-bias stock sponsor board draws. On by default.
    public bool SponsorDepthBias { get; init; } = true;
    // Experimental cockpit depth precision: 10 cm VR cockpit near plane while driving, nearer
    // geometry depth-clamped so the roof stays drawn (custom-track trackside flicker). On by default.
    public bool CockpitDepthPrecision { get; init; } = true;
    public bool VrCockpit { get; init; } = true;
    public string CockpitDriver { get; init; } = "HeadOnly";
    // The cockpit wheel turns as far as the player's (src/wheel_rotation.h). Off is the game's 90° each way at full lock.
    public const int MinWheelRotation = 180, MaxWheelRotation = 2520, WheelRotationStep = 10;
    public bool MatchWheel { get; init; }
    public int WheelRotation { get; init; } = 900;
    public bool CockpitExposureLimit { get; init; } = true;
    public bool HideImpactGlitch { get; init; } = true;
    // Head-locked lens dust (ProJict 41e89b79): the game's look by default; opt-in to hide in VR.
    public bool HideLensDust { get; init; }
    // Rear-view mirrors (ProJict 18da44dc): off by default. Renders one extra rear camera each
    // frame (about 4–5 ms CPU, ~20 fps on a fast PC) and shows it in the cockpit mirrors; needs faster stereo.
    public bool RearMirrors { get; init; }
    // Time of day for selected Practice/Race sessions (ProJict ce6f7296): day, night or sunset,
    // applied only where the route offers it (TrackNames.Conditions), otherwise day.
    public string Conditions { get; init; } = TrackNames.Day;
    public string CockpitTextures { get; init; } = "Off";
    public DrivingBinding? RecenterDevice { get; init; }
    public bool KeepHorizonLevel { get; init; } = true;
    public bool ChaseFreeLook { get; init; }
    public bool ChaseKeepAngle { get; init; }
    public string ChaseMouseMode { get; init; } = "right";
    public int ChaseMaxZoomOut { get; init; } = 180;
    public int ChaseMouseSensitivity { get; init; } = 100;
    public int ChaseStickSensitivity { get; init; } = 100;
    public bool ChaseInvertVertical { get; init; }
    public bool ChaseHorizontalOnly { get; init; }
    // Launcher Force Feedback: shapes GRID 2's wheel force; 100% each is unchanged.
    public bool ForceFeedbackOverride { get; init; }
    public int ForceFeedbackStrength { get; init; } = 100;
    public int ForceFeedbackWeight { get; init; } = 100;
    public int ForceFeedbackEffects { get; init; } = 100;
    // Controller rumble (ControllerRumblePanel, src/controller_rumble.h): the strength of GRID 2's own
    // Xbox controller rumble (100% is the game's own), and engine and braking rumble from its motion telemetry.
    public const int MinControllerRumble = 100, MaxControllerRumble = 400, ControllerRumbleStep = 10, RumbleEffectStep = 5;
    public const int DefaultControllerRumble = 300, DefaultRumbleEngine = 40, DefaultRumbleBraking = 60;
    public int ControllerRumble { get; init; } = DefaultControllerRumble;
    public int RumbleEngine { get; init; } = DefaultRumbleEngine;
    public int RumbleBraking { get; init; } = DefaultRumbleBraking;
    internal static bool ValidControllerRumble(int value) => value is >= MinControllerRumble and <= MaxControllerRumble && value % ControllerRumbleStep == 0;
    internal static bool ValidRumbleEffect(int value) => value is >= 0 and <= 100 && value % RumbleEffectStep == 0;
    // CUSTOM tracks (Launcher tab): Practice and Race use CustomTrack instead of Track.
    public bool CustomTracks { get; init; }
    public string CustomTrack { get; init; } = "circuits/g2vr_nordschleife/route_0";
    // The custom track's lighting preset (CustomTrackSource.Conditions), e.g. Misty Loch's Morning Fog.
    public string CustomConditions { get; init; } = "day";
    // The track a Practice/Race session actually loads.
    [System.Text.Json.Serialization.JsonIgnore]
    public string SessionTrack => CustomTracks && LaunchMode is "Practice" or "Race" ? CustomTrack : Track;
}
internal sealed record ContentItem(string Id, string Label, string? ClassId = null, string? ClassName = null, bool CockpitAvailable = true, bool Dlc = false)
{
    public override string ToString() => Label;
}

internal sealed class SessionClient(string root)
{
    public string Root { get; } = Path.GetFullPath(root);
    public string Artifacts => AppPaths.Data(Root);
    private string SettingsPath => Path.Combine(Artifacts, "launcher-settings.json");
    private string WindowPath => Path.Combine(Artifacts, "launcher-window.json");
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public static string FindRoot(string start)
    {
        if (File.Exists(Path.Combine(start, "GRID2VR", "package.json"))) return Path.Combine(start, "GRID2VR");
        for (var folder = new DirectoryInfo(start); folder != null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "tools", "Start-UserSession.ps1"))) return folder.FullName;
        throw new IOException("Keep this prototype inside the GRID2VR workspace.");
    }

    public ProcessStartInfo Command(string script, params string[] arguments)
    {
        if (script is not ("Start-UserSession.ps1" or "Session-Control.ps1" or "Cockpit-TexturePack.ps1" or "Get-VrResolution.ps1")) throw new ArgumentException("Unknown command.");
        var shell = AppPaths.Shell(Root);
        if (!File.Exists(shell)) throw new IOException("PowerShell 7 is required for this workspace prototype.");
        var info = new ProcessStartInfo(shell) { WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true };
        if (BuildInfo.ExperimentalLab.Length > 0 && !AppPaths.Packaged(Root))
            info.Environment["GRID2VR_LAB_VERSION"] = BuildInfo.ExperimentalLab;
        foreach (var arg in new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(Root, "tools", script) }.Concat(arguments))
            info.ArgumentList.Add(arg);
        return info;
    }

    public static void Validate(Choices value)
    {
        if (!Regex.IsMatch(value.Car, @"\A[a-z0-9_]+\z") ||
            !Regex.IsMatch(value.Track, @"\A(circuits|cities|p2p|australia|europe)/[a-z0-9_]+/route_[0-9]+\z") ||
            value.Runtime is not ("VDXR" or "SteamVR" or "Default")) throw new ArgumentException("Invalid session selection.");
        if (value.LaunchMode is not ("Practice" or "Race" or "Normal" or "Online")) throw new ArgumentException("Choose Normal, Online, Practice or Race.");
        if (!Regex.IsMatch(value.CustomTrack, @"\A(circuits|cities|p2p)/g2vr_[a-z0-9_]+/route_[0-9]+\z")) throw new ArgumentException("Invalid custom track selection.");
        if (value.Conditions is not (TrackNames.Day or TrackNames.Night or TrackNames.Sunset)) throw new ArgumentException("Choose Day, Night or Sunset.");
        if (!Regex.IsMatch(value.CustomConditions, @"\A[a-z_]{1,24}\z")) throw new ArgumentException("Invalid custom track conditions.");
        if (value.Opponents is < 1 or > 7) throw new ArgumentException("Choose between 1 and 7 opponents.");
        if (value.OpponentCars is not ("same" or "mixed" or "class")) throw new ArgumentException("Choose Same car, Mixed or Same class.");
        if (value.CockpitDriver is not ("HeadOnly" or "HideDriver")) throw new ArgumentException("Choose a cockpit driver visibility option.");
        if (value.WheelRotation is < Choices.MinWheelRotation or > Choices.MaxWheelRotation || value.WheelRotation % Choices.WheelRotationStep != 0) throw new ArgumentException("Choose your wheel's rotation between 180° and 2520°, in 10° steps.");
        if (value.CockpitTextures is not ("Off" or "Replace")) throw new ArgumentException("Choose old or new cockpit textures.");
        if (!RecenterShortcut.Valid(value.RecenterKey, value.RecenterModifiers)) throw new ArgumentException("Invalid recenter shortcut; system shortcuts are reserved.");
        if (value.Laps is < 1 or > 20) throw new ArgumentException("Choose between 1 and 20 circuit laps.");
        if (value.Graphics == null) throw new ArgumentException("Graphics settings are missing.");
        if (value.ChaseMouseMode is not ("left" or "right" or "always")) throw new ArgumentException("Choose Hold left, Hold right or Always on for mouse look.");
        if (value.ChaseMaxZoomOut is < 180 or > 1000 || value.ChaseMaxZoomOut % 10 != 0) throw new ArgumentException("Choose maximum zoom out between 180% and 1000%, in 10% steps.");
        if (value.ChaseMouseSensitivity is < 25 or > 300 || value.ChaseStickSensitivity is < 25 or > 300) throw new ArgumentException("Choose chase-camera sensitivity between 25% and 300%.");
        if (value.ForceFeedbackStrength is < 0 or > 100 || value.ForceFeedbackWeight is < 1 or > 100 || value.ForceFeedbackEffects is < 0 or > 100)
            throw new ArgumentException("Choose force feedback strength and vibration between 0% and 100%, and wheel weight between 1% and 100%.");
        if (!Choices.ValidControllerRumble(value.ControllerRumble) || !Choices.ValidRumbleEffect(value.RumbleEngine) || !Choices.ValidRumbleEffect(value.RumbleBraking))
            throw new ArgumentException("Choose controller rumble between 100% and 400% in 10% steps, and engine and braking rumble between 0% and 100% in 5% steps.");
        value.Graphics.Validate();
        if (value.RecenterDevice is not null) DeviceRecenter.Validate(value.RecenterDevice);
    }

    public Choices Load()
    {
        if (!File.Exists(SettingsPath)) return new();
        if (new FileInfo(SettingsPath).Length > 8192) throw new IOException("Launcher settings exceed their size limit.");
        try { return ParseChoices(File.ReadAllText(SettingsPath)); }
        catch (JsonException error) { throw new IOException($"The launcher settings file is damaged. Delete {SettingsPath} and open GRID2VR again to start with the defaults.", error); }
    }

    internal static Choices ParseChoices(string text)
    {
        var value = JsonSerializer.Deserialize<Choices>(text, Json) ?? throw new IOException("Invalid launcher settings.");
        using var document = JsonDocument.Parse(text);
        // Retain the accepted Focus preview choice when upgrading old settings.
        if (!document.RootElement.EnumerateObject().Any(p => p.Name.Equals("CockpitTextures", StringComparison.OrdinalIgnoreCase)))
        {
            var legacy = document.RootElement.EnumerateObject().FirstOrDefault(p => p.Name.Equals("FocusCockpit", StringComparison.OrdinalIgnoreCase));
            if (legacy.Value.ValueKind == JsonValueKind.String)
                value = value with { CockpitTextures = legacy.Value.GetString() == "Replace" ? "Replace" : "Off" };
        }
        // An invalid rumble value falls back to its default instead of discarding every setting.
        if (!Choices.ValidControllerRumble(value.ControllerRumble)) value = value with { ControllerRumble = Choices.DefaultControllerRumble };
        if (!Choices.ValidRumbleEffect(value.RumbleEngine)) value = value with { RumbleEngine = Choices.DefaultRumbleEngine };
        if (!Choices.ValidRumbleEffect(value.RumbleBraking)) value = value with { RumbleBraking = Choices.DefaultRumbleBraking };
        Validate(value);
        return value;
    }

    public void Save(Choices value)
    {
        Validate(value);
        Directory.CreateDirectory(Artifacts);
        var temporary = SettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(value, Json)); File.Move(temporary, SettingsPath, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public LauncherWindow LoadWindow()
    {
        try
        {
            if (!File.Exists(WindowPath) || new FileInfo(WindowPath).Length > 4096) return new();
            var value = JsonSerializer.Deserialize<LauncherWindow>(File.ReadAllText(WindowPath), Json);
            return value is { Valid: true } ? value : new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    internal bool UseAdvancedView(LauncherWindow window) => window.AdvancedView ?? File.Exists(SettingsPath);

    public void SaveWindow(LauncherWindow value)
    {
        if (!value.Valid) return;
        Directory.CreateDirectory(Artifacts);
        var temporary = WindowPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, JsonSerializer.Serialize(value, Json)); File.Move(temporary, WindowPath, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    internal string LogHistoryFolder()
    {
        var path = Path.Combine(Artifacts, "logs");
        Updates.PlainPath(path);
        Directory.CreateDirectory(path);
        Updates.PlainPath(path);
        return path;
    }

    public string LogsFolder()
    {
        Updates.PlainPath(Artifacts);
        Directory.CreateDirectory(Artifacts);
        foreach (var name in new[] { "session-pending.json", "user-session-last.json" })
        {
            var path = Path.Combine(Artifacts, name);
            if (!File.Exists(path)) continue;
            try
            {
                Updates.PlainPath(path);
                if (new FileInfo(path).Length > 256 * 1024) return Artifacts;
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                var receipt = document.RootElement;
                if (receipt.ValueKind != JsonValueKind.Object) return Artifacts;
                if (receipt.TryGetProperty("logDirectory", out var logDirectory) && logDirectory.ValueKind == JsonValueKind.String &&
                    logDirectory.GetString() is { Length: > 0 } current && OwnedLogFolder(current) is { } currentLogs) return currentLogs;
                if (receipt.TryGetProperty("run", out var run) && run.ValueKind == JsonValueKind.String && run.GetString() is { Length: > 0 } folder &&
                    OwnedLogFolder(folder) is { } found) return found;
                // Early launch failures have a worker log here, but no diagnostic run yet.
                if (receipt.TryGetProperty("log", out var log) && log.ValueKind == JsonValueKind.String && log.GetString() is { } file &&
                    Path.IsPathFullyQualified(file) && string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), Artifacts, StringComparison.OrdinalIgnoreCase) &&
                    Regex.IsMatch(Path.GetFileName(file), @"\Auser-session-[0-9a-f]{32}\.log\z")) return Artifacts;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                // Broken or incomplete status must not prevent access to the actual logs.
                return Artifacts;
            }
        }
        var logs = Path.Combine(Artifacts, "logs");
        Updates.PlainPath(logs);
        if (Directory.Exists(logs))
            foreach (var folder in Directory.EnumerateDirectories(logs).OrderDescending(StringComparer.OrdinalIgnoreCase))
                if (OwnedLogFolder(folder) is { } found) return found;
        if (Directory.Exists(Artifacts))
            foreach (var folder in Directory.EnumerateDirectories(Artifacts, "diagnostic-*").OrderDescending(StringComparer.OrdinalIgnoreCase))
                if (OwnedLogFolder(folder) is { } found) return found;
        return Artifacts;
    }

    internal string? OwnedLogFolder(string path) => OwnedLogFolder(Artifacts, path);
    internal static string? OwnedLogFolder(string artifacts, string path)
    {
        if (!Path.IsPathFullyQualified(path)) return null;
        var folder = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);
        var parent = Path.GetDirectoryName(folder);
        var legacy = string.Equals(parent, artifacts, StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(Path.GetFileName(folder), @"\Adiagnostic-\d{8}-\d{6}-\d{3}\z");
        var grouped = string.Equals(parent, Path.Combine(artifacts, "logs"), StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(Path.GetFileName(folder), @"\A\d{8}-\d{6}-\d{3}\z");
        if ((!legacy && !grouped) || !Directory.Exists(folder)) return null;
        for (var current = new DirectoryInfo(folder); current != null; current = current.Parent)
            if (current.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Linked log folder retained: " + folder);
        return folder;
    }

    public ProcessStartInfo LaunchCommand(Choices value, bool vr, IReadOnlyList<VrLayerBypass>? layers = null)
    {
        Validate(value);
        var command = Command("Start-UserSession.ps1", "-Mode", vr ? "VR" : "Desktop", "-XrRuntime", value.Runtime, "-Car", value.Car, "-Track", value.SessionTrack,
            "-LaunchMode", value.LaunchMode, "-Opponents", value.Opponents.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-OpponentCars", value.OpponentCars,
            "-RecenterKey", value.RecenterKey.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-RecenterModifiers", value.RecenterModifiers.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-Laps", EffectiveLaps(value.SessionTrack, value.Laps).ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-RenderScale", (vr ? value.Graphics.RenderScale : value.Graphics.EffectiveDesktopRenderScale).ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-DesktopVSync", value.Graphics.DesktopVSync ? "1" : "0", "-DesktopMsaa", value.Graphics.DesktopMsaa,
            "-VrMsaa", value.Graphics.VrMsaa,
            "-TreeDetail", value.Graphics.TreeDetail, "-ObjectDetail", value.Graphics.ObjectDetail,
            "-CrowdDetail", value.Graphics.CrowdDetail, "-TextureFiltering", value.Graphics.TextureFiltering,
            "-GraphicsQualityBase64", GraphicsCatalog.EncodeExpanded(value.Graphics));
        foreach (var arg in new[] { "-ChaseFreeLook", value.ChaseFreeLook ? "1" : "0", "-ChaseKeepAngle", value.ChaseKeepAngle ? "1" : "0",
            "-ChaseMouseMode", value.ChaseMouseMode, "-ChaseMaxZoomOut", value.ChaseMaxZoomOut.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-ChaseMouseSensitivity", value.ChaseMouseSensitivity.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-ChaseStickSensitivity", value.ChaseStickSensitivity.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-ChaseInvertVertical", value.ChaseInvertVertical ? "1" : "0", "-ChaseHorizontalOnly", value.ChaseHorizontalOnly ? "1" : "0" }) command.ArgumentList.Add(arg);
        if (vr)
        {
            foreach (var arg in new[] { "-HudDistance", value.Graphics.HudDistance.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-HudPlacement", string.Join(',', new[] { value.Graphics.HudSize, value.Graphics.HudHeight, value.Graphics.HudRight }.Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                "-CockpitMode", value.VrCockpit ? value.CockpitDriver : "Off",
                "-VrReplayCameras", value.VrReplayCameras ? "1" : "0",
                "-VrGarageMenus", value.VrGarageMenus ? "1" : "0",
                "-HudFollowView", value.Graphics.HudFollowView ? "1" : "0", "-HudHiddenElements", value.Graphics.HiddenHudElements.ToString(System.Globalization.CultureInfo.InvariantCulture) })
                command.ArgumentList.Add(arg);
        }
        if (vr) {
            command.ArgumentList.Add("-VrRenderScale");
            command.ArgumentList.Add(value.Graphics.VrRenderScale.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (value.Graphics.VrFieldOfView < 100)
            {
                command.ArgumentList.Add("-VrFieldOfView");
                command.ArgumentList.Add(value.Graphics.VrFieldOfView.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (value.Graphics.VrFieldOfViewCrop == "vertical") { command.ArgumentList.Add("-VrFieldOfViewCrop"); command.ArgumentList.Add("Vertical"); }
            }
        }
        if (vr && value.Graphics.VrMirrorBorderless) command.ArgumentList.Add("-VrMirrorBorderless");
        if (!vr)
        {
            command.ArgumentList.Add("-DesktopBorderless");
            command.ArgumentList.Add(value.Graphics.DesktopBorderless ? "1" : "0");
            var seat = SeatAlignment.Load(Root);
            if (seat.ApplyToDesktop || seat.DesktopFov != 0)
                foreach (var arg in new[] { "-CockpitMode", value.CockpitDriver, "-DesktopSeatPosition", seat.ApplyToDesktop ? "1" : "0",
                    "-DesktopCockpitFov", seat.DesktopFov.ToString(System.Globalization.CultureInfo.InvariantCulture) }) command.ArgumentList.Add(arg);
        }
        if (vr && value.PerformanceDisplay)
        {
            command.ArgumentList.Add("-PerformanceDisplay");
            command.ArgumentList.Add("-PerformanceFollowView");
            command.ArgumentList.Add(value.PerformanceFollowView ? "1" : "0");
        }
        if (vr && !value.KeepHorizonLevel) command.ArgumentList.Add("-RecenterTilt");
        if (vr && value.NativeLeftEye) command.ArgumentList.Add("-NativeLeftEye");
        if (vr && value.SponsorDepthBias) command.ArgumentList.Add("-SponsorDepthBias");
        if (vr && value.CockpitDepthPrecision) command.ArgumentList.Add("-CockpitDepthPrecision");
        if (vr && !value.CockpitExposureLimit) command.ArgumentList.Add("-NativeCockpitExposure");
        if (vr && !value.HideImpactGlitch) command.ArgumentList.Add("-NativeImpactEffect");
        if (vr && value.HideLensDust) command.ArgumentList.Add("-HideLensDust");
        if (vr && value.RearMirrors && value.NativeLeftEye) command.ArgumentList.Add("-RearMirrors");
        // Normal/Online use the game's own menus; selected sessions get the route's chosen lighting.
        // CUSTOM tracks use their own presets; session_config refuses a set the installed pack lacks.
        var lighting = value.LaunchMode is not ("Practice" or "Race") ? "day"
            : value.CustomTracks ? CustomTracks.Lighting(value.CustomTrack, value.CustomConditions) : TrackNames.Lighting(value.SessionTrack, value.Conditions);
        if (lighting != "day") { command.ArgumentList.Add("-Lighting"); command.ArgumentList.Add(lighting); }
        if (vr && value.RecenterDevice is not null) { command.ArgumentList.Add("-RecenterDeviceBase64"); command.ArgumentList.Add(DeviceRecenter.Encode(value.RecenterDevice)); }
        if (value.MatchWheel) { command.ArgumentList.Add("-WheelRotation"); command.ArgumentList.Add(value.WheelRotation.ToString(System.Globalization.CultureInfo.InvariantCulture)); }
        if (value.ForceFeedbackOverride)
        {
            command.ArgumentList.Add("-ForceFeedback");
            command.ArgumentList.Add(string.Join(',', new[] { value.ForceFeedbackStrength, value.ForceFeedbackWeight, value.ForceFeedbackEffects }
                .Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }
        // Only when it differs from off: 100% strength, no engine and no braking rumble.
        if (value.ControllerRumble != Choices.MinControllerRumble || value.RumbleEngine > 0 || value.RumbleBraking > 0)
        {
            command.ArgumentList.Add("-Rumble");
            command.ArgumentList.Add(string.Join(',', new[] { value.ControllerRumble, value.RumbleEngine, value.RumbleBraking }
                .Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        }
        if (value.SkipIntro) command.ArgumentList.Add("-SkipIntro");
        if (value.DiagnosticLogging) command.ArgumentList.Add("-DiagnosticLogging");
        if (value.CockpitTextures != "Off") { command.ArgumentList.Add("-CockpitTextures"); command.ArgumentList.Add(value.CockpitTextures); }
        if (vr && (value.PreviewVrFixes || AppPaths.Packaged(Root))) command.ArgumentList.Add("-PreviewVrFixes");
        if (vr && layers is { Count: > 0 }) { command.ArgumentList.Add("-XrLayerBypassBase64"); command.ArgumentList.Add(VrApiLayers.Encode(layers)); }
        return command;
    }

    internal ProcessStartInfo PrepareLaunchCommand(Choices value, bool vr, IReadOnlyList<VrLayerBypass>? layers = null)
    {
        var command = LaunchCommand(value, vr, layers);
        var controls = ExportDrivingControls();
        if (controls is not null)
        {
            command.ArgumentList.Add("-DrivingControls");
            command.ArgumentList.Add(controls);
        }
        // Every mode: the claim only fills a keyboard-only profile map, so a device the
        // game's Press Start screen or the player's own Controls preset bound is kept.
        if (DrivingControls.Load(Root).DeviceClaimSpec() is { } claim)
        {
            command.ArgumentList.Add("-DeviceClaim");
            command.ArgumentList.Add(claim);
        }
        return command;
    }

    public Process Launch(Choices value, bool vr, IReadOnlyList<VrLayerBypass>? layers = null)
    {
        var command = PrepareLaunchCommand(value, vr, layers);
        Save(value);
        // No redirected streams: the independent worker survives closing this UI.
        return Process.Start(command) ?? throw new IOException("Could not start the session worker.");
    }

    internal string? ExportDrivingControls()
    {
        var controls = DrivingControls.Load(Root);
        if (!controls.Enabled || controls.Bindings.Count == 0 && controls.Transmission == "game") return null;
        var problems = controls.Problems();
        if (problems.Count != 0) throw new IOException(string.Join(Environment.NewLine, problems));
        Directory.CreateDirectory(Artifacts);
        var path = Path.Combine(Artifacts, "driving-controls.xml");
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { controls.ToXml().Save(temporary); File.Move(temporary, path, true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return path;
    }

    public async Task<JsonElement> Control(string action)
    {
        if (action is not ("Status" or "Recenter" or "StopVR" or "End" or "Recover")) throw new ArgumentException("Unknown session action.");
        return JsonDocument.Parse(await ReadCommand(Command("Session-Control.ps1", "-Action", action))).RootElement.Clone();
    }

    public async Task<(ContentItem[] Cars, ContentItem[] Tracks)> Catalog()
    {
        var info = new ProcessStartInfo(AppPaths.Python(Root)) { WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true };
        if(AppPaths.Packaged(Root)) { info.Environment.Remove("PYTHONHOME");info.Environment.Remove("PYTHONPATH");info.Environment["PYTHONNOUSERSITE"]="1";info.Environment["PYTHONDONTWRITEBYTECODE"]="1"; }
        info.ArgumentList.Add(Path.Combine(Root, "tools", "session_config.py")); info.ArgumentList.Add("--game-root"); info.ArgumentList.Add(AppPaths.Game(Root)); info.ArgumentList.Add("catalog");
        using var doc = JsonDocument.Parse(await ReadCommand(info));
        return ParseCatalog(doc.RootElement);
    }

    internal static (ContentItem[] Cars, ContentItem[] Tracks) ParseCatalog(JsonElement catalog)
    {
        static bool Flag(JsonElement item, string name, bool fallback) => item.TryGetProperty(name, out var value) ? value.GetBoolean() : fallback;
        static string Label(JsonElement item, string fallback)
        {
            var label = item.TryGetProperty("label", out var value) && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! : fallback;
            return Flag(item, "dlc", false) ? label + " (DLC)" : label;
        }
        var cars = catalog.GetProperty("cars").EnumerateArray()
            .Where(c => c.GetProperty("liveries").EnumerateArray().Any(l => l.GetString() == "user"))
            .Select(c =>
            {
                var id = c.GetProperty("id").GetString()!;
                var dlc = Flag(c, "dlc", false);
                return new ContentItem(id, Label(c, CarLabel(id)), c.GetProperty("classId").GetString(), c.GetProperty("className").GetString(),
                    Flag(c, "cockpitAvailable", !dlc), dlc);
            }).OrderBy(c => c.Label).ToArray();
        var tracks = catalog.GetProperty("tracks").EnumerateArray().Select(t =>
        {
            var id = t.GetProperty("id").GetString()!;
            return new ContentItem(id, Label(t, TrackLabel(id)), Dlc: Flag(t, "dlc", false));
        }).OrderBy(t => t.Label).ToArray();
        return (cars, tracks);
    }

    internal static string CarLabel(string id) => CarNames.Label(id);
    internal static bool IsPointToPoint(string track) => track.StartsWith("p2p/", StringComparison.Ordinal);
    internal static int EffectiveLaps(string track, int laps) => IsPointToPoint(track) ? 1 : laps;
    internal static string LocationLabel(string id)
    {
        var name = id[(id.LastIndexOf('/') + 1)..];
        // Converted tracks use g2vr_ locations (tools/session_config.py CUSTOM_PREFIX).
        var custom = name.StartsWith("g2vr_", StringComparison.Ordinal) && name.Length > 5;
        if (!custom && TrackNames.Location(name) is { } known) return known;
        var label = System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase((custom ? name[5..] : name).Replace('_', ' '));
        return custom ? label + " (custom)" : label;
    }
    internal static string TrackLabel(string id)
    {
        var separator = id.LastIndexOf('/');
        var location = id[..separator]; var route = id[(separator + 1)..];
        return $"{LocationLabel(location)} — {TrackNames.Route(location, route) ?? LocationLabel(route)}";
    }

    internal ProcessStartInfo HeadsetQueryCommand(string runtime, IReadOnlyList<VrLayerBypass> layers)
    {
        var command = Command("Get-VrResolution.ps1", "-Runtime", runtime);
        if (layers.Count > 0) { command.ArgumentList.Add("-LayerBypassBase64"); command.ArgumentList.Add(VrApiLayers.Encode(layers)); }
        return command;
    }

    // Remembered layer bypasses apply to every headset query; new ones need the launch prompt.
    internal async Task<HeadsetResolution> ReadHeadsetResolution(string runtime) => HeadsetResolution.Parse(
        await ReadCommand(HeadsetQueryCommand(runtime, VrApiLayers.Remembered(Artifacts)), TimeSpan.FromSeconds(25)), runtime);

    internal async Task<VrHeadsetPreflight> HeadsetPreflight(string runtime, IReadOnlyList<VrLayerBypass> layers)
    {
        var (exitCode, output, error) = await RunCommand(HeadsetQueryCommand(runtime, layers), TimeSpan.FromSeconds(25));
        return VrHeadsetPreflight.Parse(exitCode, output, error, runtime, layers);
    }

    private static async Task<string> ReadCommand(ProcessStartInfo info, TimeSpan? timeout = null)
    {
        var (exitCode, text, failure) = await RunCommand(info, timeout);
        if (exitCode != 0) throw new IOException(string.IsNullOrWhiteSpace(failure) ? text : failure);
        return text;
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunCommand(ProcessStartInfo info, TimeSpan? timeout = null)
    {
        info.RedirectStandardOutput = info.RedirectStandardError = true;
        using var process = Process.Start(info) ?? throw new IOException("Could not start command.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var cancellation = new CancellationTokenSource(timeout ?? Timeout.InfiniteTimeSpan);
        try { await process.WaitForExitAsync(cancellation.Token); }
        catch (OperationCanceledException) {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw new IOException("Headset query timed out. Connect the headset and refresh.");
        }
        return (process.ExitCode, await output, await error);
    }
}
