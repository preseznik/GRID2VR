using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace GRID2VR;

// The rules every launcher window shares, checked without a window: status text, allowed
// actions, selection, driving-device check and key presses.
internal static class LauncherRulesTests
{
    private static void Check(bool value, [CallerArgumentExpression(nameof(value))] string? expression = null)
    { if (!value) throw new Exception("Launcher rules regression failed: " + expression); }

    internal static void Run(string fixture)
    {
        StatusText(); EveryCombination(); EachReason(); Buttons(Path.Combine(fixture, "launcher-rules")); Selection(); Devices(Path.Combine(fixture, "launcher-rules-devices")); KeyPresses();
    }

    private static SessionStatus Status(object value) => new(JsonSerializer.SerializeToElement(value));

    private static void StatusText()
    {
        bool[] both = [false, true];
        // Every combination of what the session worker, the renderer and the last launch can report.
        foreach (var pending in both) foreach (var worker in both) foreach (var launching in both) foreach (var headset in both) foreach (var stopped in both)
        foreach (var failed in both) foreach (var phase in new int?[] { null, 0, 1 }) foreach (var preview in both) foreach (var starting in both) foreach (var packaged in both)
        foreach (var ended in new[] { "complete", "failed" })
        {
            var value = Status(new
            {
                pending, stopped, session = new { workerAlive = worker, mode = headset ? "Headset" : "Desktop", runtime = "VDXR" },
                status = phase is null ? (object)new { failed } : new { failed, state = phase }, readiness = new { reason = "foreground" },
                last = new { state = launching ? "starting" : ended, workerAlive = launching, message = "Session finished.", previewVrFixes = preview }
            });
            var active = worker || launching;
            Check(value.Pending == pending && value.Active == active && value.Headset == headset && value.Stopped == stopped);
            var text = value.Describe(starting, packaged); var running = pending && active && !failed && !stopped;
            Check(text.StartsWith("Recovery pending.", StringComparison.Ordinal) == (pending && !active));
            Check((text == "VR stopped on a rendering guard. Quit GRID 2 or choose End session.") == (pending && active && failed));
            Check((text == "VR stopped. Quit GRID 2 or choose End session to finish recovery.") == (pending && active && !failed && stopped));
            Check((text == "VR active · VDXR") == (running && phase == 0 && (packaged || !preview)));
            Check((text == "VR active · VDXR · Preview VR fixes") == (running && phase == 0 && !packaged && preview));
            Check((text == "Waiting for game / tracking: foreground") == (running && phase != 0 && headset));
            Check((text == "Desktop session running.") == (running && phase != 0 && !headset));
            Check((text == "Preparing session…") == (!pending && (active || starting)));
            Check((text == "Launch stopped. You can try again or open Logs for details.") == (!pending && !active && !starting && ended == "failed"));
            Check((text == "Session finished.") == (!pending && !active && !starting && ended == "complete"));
        }
        Check(Status(new { }).Describe(false, true) == SessionStatus.Ready);
        // Mistyped fields read as absent, except a renderer state that cannot be understood.
        var odd = Status(new { pending = "yes", stopped = 1, session = "none", last = new { workerAlive = "true", state = 3 } });
        Check(!odd.Pending && !odd.Active && !odd.Headset && !odd.Stopped && odd.Describe(false, true) == SessionStatus.Ready);
        try { Status(new { status = new { state = "broken" } }).Describe(false, true); }
        catch (InvalidOperationException) { return; }
        throw new Exception("An unreadable renderer state was accepted.");
    }

    // Holds for all 4,194,304 combinations of the facts, not only the ones a session is expected to reach.
    private static void EveryCombination()
    {
        foreach (var mode in new[] { "Normal", "Online", "Practice", "Race" })
            for (var conditions = 1; conditions <= 2; conditions++)
                Parallel.For(0, 1 << 19, bits =>
                {
                    bool Bit(int n) => (bits & 1 << n) != 0;
                    var s = new LauncherState
                    {
                        Known = Bit(0), Pending = Bit(1), Active = Bit(2), Headset = Bit(3), Stopped = Bit(4), Starting = Bit(5), Loaded = Bit(6), Selected = Bit(7), Busy = Bit(8),
                        CapturingRecenter = Bit(9), QueryingHeadset = Bit(10), Advanced = Bit(11), Mode = mode, PointToPoint = Bit(12), ConditionCount = conditions, CustomTracks = Bit(13),
                        CustomTrackBlocked = Bit(14), CustomTrackWorking = Bit(15), PerformanceDisplay = Bit(16), VrCockpit = Bit(17), GraphicsUndo = Bit(18)
                    };
                    var quiet = s.Known && !s.Pending && !s.Active && !s.Starting && !s.Busy;
                    var good = s.Idle == quiet && s.Editable == (quiet && s.Loaded && !s.CapturingRecenter);
                    // Nothing launches, edits or updates unless the session is known to be over.
                    good &= quiet || !(s.CanLaunch || s.CanLaunchVr || s.CanChangeLaps || s.CanChangeOpponents || s.CanChangeControls || s.CanPlacePerformance || s.CanAdjustCockpit || s.CanUndoGraphics || s.UpdateBlock is null);
                    good &= !s.CanLaunch || s.Loaded && s.Selected && !s.CapturingRecenter;
                    good &= !s.CanLaunchVr || s.CanLaunch;
                    // An operation in progress blocks every other action.
                    good &= !s.Busy || !(s.CanSave || s.CanRecover || s.CanStopVr || s.CanEndSession || s.CanRefreshHeadset || s.CanChangeSession || s.CanChangeEvent || s.CanChangeConditions || s.CanPrepareNext);
                    // Recovery replaces game files, so it is never offered with the game running or alongside a launch.
                    good &= !s.CanRecover || s.Pending && !s.Active && !s.CanLaunch && !s.CanEndSession && !s.CanStopVr;
                    good &= !s.CanStopVr || s.Active && s.Headset && !s.Stopped;
                    // A known pending session always has a way out: End session while it runs, Restore afterwards.
                    good &= !(s.Known && s.Pending && !s.Busy) || s.CanEndSession != s.CanRecover;
                    // Choices that the launch mode ignores stay locked, and hidden in Simple view.
                    var inGame = mode is "Normal" or "Online";
                    good &= !inGame || !(s.CanChangeEvent || s.CanChangeConditions || s.CanChangeLaps || s.CanChangeOpponents);
                    good &= s.ShowEvent == (s.Advanced || !inGame) && s.ShowOpponents == (s.Advanced || mode == "Race");
                    good &= s.ShowStockTracks == (!s.CustomTracks && s.ShowEvent) && (mode == "Race" || !s.CanChangeOpponents);
                    if (!good) throw new Exception("Launcher rules regression failed: " + s);
                });
    }

    private static readonly PropertyInfo[] Rules = typeof(LauncherState).GetProperties().Where(p => p.Name.StartsWith("Can", StringComparison.Ordinal)).ToArray();
    private static string Allowed(LauncherState s) => string.Join(' ', Rules.Where(p => (bool)p.GetValue(s)!).Select(p => p.Name[3..]).Order(StringComparer.Ordinal));

    // Start with everything allowed, change one fact, and name exactly what is lost.
    private static void EachReason()
    {
        const string session = "RecoverStopVrEndSession";
        var ready = new LauncherState { Known = true, Loaded = true, Selected = true, Advanced = true, Mode = "Race", ConditionCount = 2, PerformanceDisplay = true, VrCockpit = true, GraphicsUndo = true };
        var all = Rules.Select(p => p.Name[3..]).Where(n => !session.Contains(n, StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToArray();
        Check(all.Length == 14 && Rules.Length == 17 && Allowed(ready) == string.Join(' ', all) && ready.Editable && ready.UpdateBlock is null);
        void Loses(LauncherState s, string lost)
        {
            var names = lost.Split(' '); Check(names.All(all.Contains));
            var expected = string.Join(' ', all.Except(names));
            if (Allowed(s) != expected) throw new Exception($"Launcher rules regression failed: {s}\nexpected {expected}\nactual   {Allowed(s)}");
        }
        void Leaves(LauncherState s, string left) { if (Allowed(s) != left) throw new Exception($"Launcher rules regression failed: {s}\nexpected {left}\nactual   {Allowed(s)}"); }
        const string idleOnly = "Launch LaunchVr ChangeLaps ChangeOpponents ChangeControls PlacePerformance AdjustCockpit UndoGraphics";
        Loses(ready with { Known = false }, idleOnly); Loses(ready with { Starting = true }, idleOnly);
        Loses(ready with { Selected = false }, "Launch LaunchVr Save");
        Loses(ready with { CapturingRecenter = true }, "Launch LaunchVr Save RefreshHeadset PrepareNext ChangeLaps ChangeOpponents PlacePerformance AdjustCockpit UndoGraphics");
        Loses(ready with { QueryingHeadset = true }, "LaunchVr RefreshHeadset");
        Loses(ready with { Mode = "Practice" }, "ChangeOpponents");
        foreach (var mode in new[] { "Normal", "Online" }) Loses(ready with { Mode = mode }, "ChangeEvent ChangeConditions ChangeLaps ChangeOpponents");
        Loses(ready with { PointToPoint = true }, "ChangeLaps"); Loses(ready with { ConditionCount = 1 }, "ChangeConditions");
        Loses(ready with { PerformanceDisplay = false }, "PlacePerformance"); Loses(ready with { VrCockpit = false }, "AdjustCockpit"); Loses(ready with { GraphicsUndo = false }, "UndoGraphics");
        // A missing custom track blocks only the modes that would use it; an installation blocks every launch.
        foreach (var mode in new[] { "Practice", "Race" })
        {
            Check(!(ready with { Mode = mode, CustomTracks = true, CustomTrackBlocked = true }).CanLaunch && (ready with { Mode = mode, CustomTracks = true }).CanLaunchVr);
            Check((ready with { Mode = mode, CustomTrackBlocked = true }).CanLaunch);
        }
        foreach (var mode in new[] { "Normal", "Online" }) Check((ready with { Mode = mode, CustomTracks = true, CustomTrackBlocked = true }).CanLaunchVr);
        Loses(ready with { CustomTrackWorking = true }, "Launch LaunchVr");
        Leaves(ready with { Loaded = false }, "ChangeConditions ChangeEvent ChangeSession"); Leaves(ready with { Busy = true }, "");
        // A running VR session, the same session after Stop VR, a desktop session, one still starting, and one to recover.
        var running = ready with { Pending = true, Active = true, Headset = true };
        Leaves(running, "EndSession PrepareNext Save StopVr"); Leaves(running with { Stopped = true }, "EndSession PrepareNext Save"); Leaves(running with { Headset = false }, "EndSession PrepareNext Save");
        Leaves(ready with { Active = true }, "PrepareNext Save"); Leaves(ready with { Pending = true }, "PrepareNext Recover Save"); Leaves(running with { Known = false }, "PrepareNext Save");

        Check((ready with { Active = true, Pending = true, Busy = true }).UpdateBlock == "End the GRID 2 session before updating.");
        Check((ready with { Pending = true, Busy = true }).UpdateBlock == "Restore original files before updating.");
        Check((ready with { Busy = true, Known = false }).UpdateBlock == "Waiting for the launcher to finish…");
        Check((ready with { Known = false, Starting = true }).UpdateBlock == "Waiting for session status. Check the Launcher tab if this continues.");
        Check((ready with { Starting = true, CustomTrackWorking = true }).UpdateBlock == "Waiting for GRID 2 to finish starting…");
        Check((ready with { CustomTrackWorking = true }).UpdateBlock == "Wait for the track installation to finish.");
        Check((ready with { Mode = "Online", PointToPoint = true }).LapsHint == "Online uses the event options you choose in the game.");
        Check((ready with { PointToPoint = true }).LapsHint.StartsWith("Point-to-point route: one run.", StringComparison.Ordinal) && ready.LapsHint.StartsWith("Choose 1–20 laps", StringComparison.Ordinal));
    }

    // The window applies the rules to the matching buttons.
    private static void Buttons(string root)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        using var form = new MainForm(new SessionClient(root));
        void Set(string name, object value) => typeof(MainForm).GetField(name, flags)!.SetValue(form, value);
        bool Enabled(string name) => form.Controls.Find(name, true).Single().Enabled;
        Set("cars", new ContentItem[] { new("foc", "Ford Focus ST") }); typeof(MainForm).GetMethod("FilterCars", flags)!.Invoke(form, []);
        typeof(MainForm).GetMethod("ApplyRoutes", flags)!.Invoke(form, [new ContentItem[] { new("circuits/brands_hatch/route_0", "Brands Hatch") }, null]);
        string[] names = ["known", "pending", "active", "headset", "stopped", "busy"];
        for (var bits = 0; bits < 1 << names.Length; bits++)
        {
            bool Bit(int n) => (bits & 1 << n) != 0;
            for (var n = 0; n < names.Length; n++) Set(names[n], Bit(n));
            typeof(MainForm).GetMethod("EnableActions", flags)!.Invoke(form, []);
            bool known = Bit(0), pending = Bit(1), active = Bit(2), headset = Bit(3), stopped = Bit(4), busy = Bit(5), idle = known && !pending && !active && !busy;
            Check(Enabled("LaunchDesktop") == idle && Enabled("LaunchVR") == idle && Enabled("LauncherDefaults") == idle && Enabled("DrivingControls") == idle && Enabled("SaveSettings") == !busy);
            Check(Enabled("RestoreOriginalFiles") == (known && pending && !active && !busy) && Enabled("EndSession") == (known && pending && active && !busy));
            Check(Enabled("StopVR") == (known && active && headset && !stopped && !busy) && Enabled("LaunchMode") == (!pending && !active && !busy));
        }
    }

    private static void Selection()
    {
        ContentItem[] tracks = [new("p2p/okutama/route_1", "Okutama 1"), new("circuits/brands_hatch/route_0", "Brands Hatch GP"), new("circuits/brands_hatch/route_2", "Brands Hatch Indy"), new("circuits/g2vr_nordschleife/route_0", "Nordschleife")];
        var routes = LauncherModel.StockRoutes(tracks); var events = LauncherModel.Events(routes);
        Check(routes.Length == 3 && events.Select(e => e.Id).SequenceEqual(["circuits/brands_hatch", "p2p/okutama"]));
        Check(LauncherModel.EventOf(events, "p2p/okutama/route_1")!.Id == "p2p/okutama" && LauncherModel.EventOf(events, "cities/gone/route_0") == events[0] && LauncherModel.EventOf(events, null) == events[0] && LauncherModel.EventOf([], "p2p/okutama/route_1") is null);
        var brands = LauncherModel.TracksIn(routes, "circuits/brands_hatch"); Check(brands.Length == 2 && LauncherModel.TracksIn(routes, null).Length == 0 && LauncherModel.TracksIn(routes, "circuits/brands").Length == 0);
        Check(LauncherModel.Keep(brands, "circuits/brands_hatch/route_2") == brands[1] && LauncherModel.Keep(brands, "gone") == brands[0] && LauncherModel.Keep(brands, null) == brands[0] && LauncherModel.Keep([], "gone") is null);
        Check(LauncherModel.Conditions(null).Single().Id == TrackNames.Day);
        foreach (var route in routes) Check(LauncherModel.Conditions(route.Id).Select(c => c.Id).SequenceEqual(TrackNames.Conditions(route.Id)));

        // Settings saved before the separate desktop scale stay unchanged until it is moved.
        Check(LauncherModel.DesktopRenderScale(237, new GraphicsOptions(237)) is null && LauncherModel.DesktopRenderScale(236, new GraphicsOptions(237)) == 236);
        Check(LauncherModel.DesktopRenderScale(237, new GraphicsOptions(237) { DesktopRenderScale = 100 }) == 237);
        var headset = new HeadsetResolution("VDXR", "Test headset", 2400, 2600); var view = new GraphicsOptions { VrRenderScale = 90, VrFieldOfView = 80 };
        Check(LauncherModel.HeadsetFor(headset, "VDXR") == headset && LauncherModel.HeadsetFor(headset, "SteamVR") is null && LauncherModel.HeadsetFor(null, "VDXR") is null);
        Check(LauncherModel.HeadsetSummary(headset, "SteamVR", view) is null && LauncherModel.HeadsetSummary(headset, "VDXR", view) == headset.Summary(90, 80, 80));
        Check(LauncherModel.HeadsetSummary(headset, "VDXR", view with { VrFieldOfViewCrop = "vertical" }) == headset.Summary(90, 100, 80));
    }

    private static void Devices(string root)
    {
        const string g29 = "{C24F046D-0000-0000-0000-504944564944}", first = "{267D2D20-E1EA-11F0-8005-444553540000}", second = "{9A0C1E40-F1B2-11F0-8001-444553540000}";
        DrivingControls Wheel(bool warn = true) => new() { Enabled = true, WarnMissingDevices = warn, Bindings = [
            new() { Action = "Steer Left", DeviceId = first, Device = "G29", DeviceType = g29, Input = "di_x_axis", Calibration = "biDirLower" },
            new() { Action = "Steer Right", DeviceId = first, Device = "G29", DeviceType = g29, Input = "di_x_axis", Calibration = "biDirUpper" }] };
        var asked = 0; var said = new List<string>();
        bool Launch(DrivingControls saved, (string, string, string)[]? connected, (bool, bool)? answer = null)
        {
            saved.Save(root); asked = 0; said.Clear();
            return DrivingDeviceCheck.Run(root, () => connected, names => { asked++; Check(names.SequenceEqual(["G29"])); return answer ?? throw new Exception("The missing-controller question was not expected."); }, said.Add);
        }
        // Nothing to check: bindings off, Xbox only, controllers unreadable, or the wheel connected.
        Check(Launch(new() { Bindings = Wheel().Bindings }, []) && Launch(new() { Enabled = true, Bindings = DrivingControls.XboxPreset() }, []) && Launch(Wheel(), null) && Launch(Wheel(), [(first, g29, "G29")]) && said.Count == 0);
        // Re-registered by Windows: the bindings move, and that is saved before the game starts.
        Check(Launch(Wheel(), [(second, g29, "G29 Racing Wheel")]) && said.Single().StartsWith("Driving controls now use G29 Racing Wheel:", StringComparison.Ordinal) && DrivingControls.Load(root).Bindings.All(b => b.DeviceId == second));
        // Missing: ask, unless the warning is off. Only Launch anyway can turn it off.
        Check(!Launch(Wheel(), [], (false, false)) && asked == 1 && said.Single().StartsWith("Launch cancelled.", StringComparison.Ordinal));
        Check(!Launch(Wheel(), [], (false, true)) && DrivingControls.Load(root).WarnMissingDevices);
        Check(Launch(Wheel(), [], (true, false)) && asked == 1 && said.Count == 0 && DrivingControls.Load(root).WarnMissingDevices);
        Check(Launch(Wheel(), [], (true, true)) && said.Single().StartsWith("This warning is off now.", StringComparison.Ordinal) && !DrivingControls.Load(root).WarnMissingDevices);
        Check(Launch(Wheel(warn: false), []) && asked == 0 && said.Single() == "Not connected: G29. Launching without it; your driving bindings can turn this warning back on.");
    }

    private static void KeyPresses()
    {
        for (var key = -1; key <= 300; key++)
        {
            var windows = key is (int)Keys.LWin or (int)Keys.RWin or (int)Keys.Apps;
            Check(DrivingControls.KeyInput(key) == (key is < 8 or > 254 || windows ? null : "vk_code_0x" + key.ToString("X2")));
            for (var modifiers = 0; modifiers < 8; modifiers++)
                Check(RecenterShortcut.Read(key, modifiers) == (key == (int)Keys.Escape ? ShortcutPress.Cancel
                    : key is (int)Keys.ControlKey or (int)Keys.ShiftKey or (int)Keys.Menu or (int)Keys.LWin or (int)Keys.RWin ? ShortcutPress.Wait
                    : RecenterShortcut.Valid(key, modifiers) ? ShortcutPress.Accept : ShortcutPress.Reserved));
        }
        Check(RecenterShortcut.Read((int)Keys.F10, 0) == ShortcutPress.Accept && RecenterShortcut.Read((int)Keys.F4, 2) == ShortcutPress.Reserved);
        Check(DrivingControls.KeyInput((int)(Keys.Control | Keys.W)) is null);
    }
}
