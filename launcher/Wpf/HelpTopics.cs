namespace GRID2VR.Wpf;

internal sealed record HelpSection(string Title, string Text);
internal sealed record HelpTopic(string Id, string Title, HelpSection[] Sections);

/// <summary>The instructions, one topic per page and named after it. A setting is referred to as
/// Page › Tab; the tests check that each of these places exists.</summary>
internal static class HelpTopics
{
    // shortcut: the recenter key as the player set it. panel: what opens the seat and HUD panel.
    public static HelpTopic[] For(string shortcut, string panel = "Tab") =>
    [
        new("Drive", "Getting started",
        [
            new("Your first drive", "1. On Drive, choose a mode. For Practice and Race, also choose a car and a track.\n" +
                "2. For VR, choose the headset connection in the session panel and connect the headset.\n" +
                "3. Press Launch VR for the headset, or Launch for the monitor.\n" +
                "4. Select GRID 2 while it loads. VR begins once the game and tracking are ready."),
            new("Modes", "Normal opens GRID 2's own menus, and you choose the event in the game.\n" +
                "Online opens the same menus for online races. It leaves out GRID2VR's wheel preset, which online races reject. A wheel GRID 2 has no preset for, such as a Logitech G920, then drives through the launcher bindings without the game's force feedback.\n" +
                "Practice starts a solo session with your car and track. Race adds 1–7 computer-controlled opponents."),
            new("Opponents and laps", "Same car gives every opponent your car. Mixed uses any installed car. Same class uses cars of your car's category. If there is no other car to choose from, opponents drive yours.\n" +
                "You can choose 1–20 laps on circuits and city routes. Point-to-point routes are always one run, and your lap choice is kept."),
            new("Headset connection", "VDXR: connect the headset through Virtual Desktop and keep SteamVR closed.\n" +
                "SteamVR: connect the headset through SteamVR.\n" +
                "Default: uses the 32-bit OpenXR runtime chosen on this PC. The Windows setting is never changed."),
            new("Custom tracks", "Turn on custom tracks on Drive, choose a track and install it. The launcher copies the files it needs from your own GRID 2 and patches the copies; the game itself is not changed. Keep GRID 2 closed until it finishes.\n" +
                "Click Manual install or In-app download to fold that part of the list.\n" +
                "Custom tracks run in Practice and Race. Turn the option off to return to GRID 2's own tracks."),
            new("Saving your choices", "Save settings keeps your choices, and so does every launch. The launcher asks before it closes with unsaved changes. The career in use, update settings and the Simple or Advanced view are saved at once."),
            new("Simple and Advanced", "Simple shows the essential choices. Advanced, at the lower left, adds every other setting. Changing the view never changes a setting."),
            new("While the game runs", "Closing the launcher leaves the game running. Open it again to see the session.\n" +
                "Stop VR releases the headset and leaves GRID 2 open on the monitor. To return to VR, quit the game and launch again.\n" +
                "End session closes the game and restores the original files. Quitting inside the game does the same."),
        ]),
        new("Graphics", "Graphics",
        [
            new("Quality preset", "The presets from Ultra Low to Ultra are GRID 2's own DX11 choices. They change quality only, not resolution or anti-aliasing. Every single setting is under Graphics › Detail.\n" +
                "Working VR defaults is the profile GRID2VR was made with. Custom appears once your settings match no preset."),
            new("VR render scale", "100% is the resolution the headset's OpenXR runtime recommends for each eye. The scale applies to width and height, so 200% draws four times the pixels. Lower values are faster and higher values are sharper. The headset always receives the recommended size.\n" +
                "Refresh headset reads the resolution again after you connect a headset or change its settings. Every VR launch reads it too, and stops with an explanation if there is no headset or the size is not supported."),
            new("Field of view (experimental)", "Lower values trim the edges of the VR view and draw a smaller picture. Objects keep their size. At 80%, All edges draws about 64% of the pixels. Top and bottom keeps the full width, like looking out of a helmet, and draws 80%. Below 50% the view becomes very narrow."),
            new("When the frame rate is low", "Recommend for this PC suggests a render scale, and a lighter preset if needed. It uses your last VR session if that ran the same quality and anti-aliasing; otherwise it estimates from your graphics card and headset.\n" +
                "Potato / Low-End sets Ultra Low quality, no anti-aliasing in VR and a 70% render scale, which is about half of the pixels.\n" +
                "Undo preset brings back your earlier graphics until you change another graphics setting."),
            new("Anti-aliasing", "MSAA smooths jagged edges and costs GPU time and memory. VR and desktop each have their own setting, under Graphics › Headset and Graphics › Desktop."),
            new("Desktop and the mirror window", "The settings under Graphics › Desktop are for Launch only. Launch VR always turns VSync off, so that the headset sets the frame rate.\n" +
                "Graphics › Headset has an option that fills the monitor with the VR mirror window. The resolution in the headset stays the same."),
            new("Changes made inside GRID 2", "The launcher applies its graphics choices on every launch. What you change in the game's graphics menu lasts for that session only, and your original game settings are restored afterwards."),
        ]),
        new("Cockpit", "Cockpit and HUD",
        [
            new("Cockpit view", "Calibrated cars start VR in the driver's seat. The game's camera button still changes the view. DLC cars without calibration keep their original cameras.\n" +
                "Hide head keeps the driver's body and arms. Hide entire driver helps if something blocks your view in a car. In Practice and Race the car has no driver, so both look the same.\n" +
                "Limit cockpit exposure stops a dark interior from over-brightening the track outside."),
            new("Steering wheel", "GRID 2 turns the wheel in the car 90° each way at full lock, whatever your wheel's rotation. With Turn the wheel in the car with mine on, it turns as far as yours. Set Your wheel's rotation to the value in your wheel's driver software, lock to lock.\n" +
                "In Practice and Race the wheel turns all the way. In Normal the driver's hands can follow only 90° each way: the wheel turns with yours up to there and then holds. Hide entire driver lets it turn all the way; on desktop that also needs Use seat positions in Desktop.\n" +
                "Leave it off with a controller. Online races keep the game's wheel. Without this option, 180° in your wheel's driver software gives the same match."),
            new("Seat position", "Choose a car and move the seat in centimetres. Each car keeps its own position, also for cars you choose inside the game. Zero is the calibrated position.\n" +
                $"With in-game seat adjustment on, {panel} opens the panel in the cockpit, and saves and closes it. The race pauses until then; online races do not have the panel. The arrow keys, a controller's D-pad or your wheel's hat switch move the seat, Shift moves it sideways, Backspace puts it back, Enter saves and Escape cancels. On desktop this also needs Use seat positions in Desktop, and Page Up and Page Down change the field of view.\n" +
                "Bind a key or button… chooses another key, or adds a button on a controller, wheel or button box. In the cockpit it no longer does what the game uses it for, so choose one you can spare. The same setting is Seat and HUD panel under Controls › Driving."),
            new("Cockpit textures", "New cockpit textures download once, 123 MB, and are checked and installed for you. Choose Original to go back at any time."),
            new("HUD in VR", "Distance changes the stereo depth of the HUD and of results. Text keeps its apparent size. Size, Up / down and Right / left change how large it is and where you see it.\n" +
                $"To place it while you look at it, press {panel} in the cockpit and then H. Up and Down move it, Shift with Left and Right moves it sideways, Left and Right alone change the distance, and + and − the size. A D-pad or hat switch works like the arrow keys. Enter saves it here too.\n" +
                "With HUD follows your view on, it stays in front of your head. Off keeps it in front of the seat, and recentering moves it. Loading and pause screens have their own fixed place."),
        ]),
        new("Controls", "Controls",
        [
            new("Bind an action", "Select an action and press Bind…, or double-click it. Then press a key or button, or move an axis: the launcher notices which. Each device can have its own binding for the same action.\n" +
                "Binding wizard… asks for one input after another. Xbox preset binds an Xbox controller the way GRID 2 does.\n" +
                "Press a bound key or button and its action lights up in the list."),
            new("Which bindings the game uses", "Your bindings apply while Use these bindings in the game is on, from the next launch. Actions without a binding keep the game's own. Turn it off to use only the game's bindings.\n" +
                "H-pattern transmission uses Gear 1–7 and Reverse. With clutch, a held gear engages once the clutch reaches the shift threshold."),
            new("Wheel force feedback", "Under Controls › Feedback you can shape the force GRID 2 sends to your wheel. Wheel weight is the steady steering force, Vibration is kerbs, road and impacts, and Strength scales both. 100% is the game's force unchanged. GRID 2's own vibration and feedback settings still apply."),
            new("Controller rumble", "GRID 2's own Xbox controller rumble is weak. Above 100%, weak rumble becomes stronger while crashes still stand out. Engine and Braking add rumble the game does not have; 0% turns them off."),
            new("Chase camera (experimental)", "With free look on, look around the car in the close and far chase views, also in offline replays. Use the mouse or the right stick, scroll to zoom, and hold R3 to look behind. The settings are under Controls › Chase camera."),
            new("Recenter", $"Sit comfortably, face forward and press {shortcut} while GRID 2 is active. It also works with the launcher closed.\n" +
                "Under Controls › VR you can change the key, or add a button on a controller, wheel or button box. That button keeps its usual action in the game, so choose an unused one.\n" +
                "Keep the horizon level resets your position and direction but not the pitch and roll of your head."),
        ]),
        new("Career", "Career",
        [
            new("The career in use", "Every launch uses the career marked as in use, on desktop and in VR. Current game career is GRID 2's existing save. Close GRID 2 before you switch, create or delete careers."),
            new("New careers", "Steam installations can also start a fresh career, or a separate copy of the current one. A fresh career needs its first setup in Normal mode. These careers stay on this PC and belong to the Steam account that made them; they do not sync to Steam Cloud.\n" +
                "To delete one, use another career first. Current game career cannot be deleted here."),
        ]),
        new("System", "System and recovery",
        [
            new("In the headset", "System › VR can show the frame rate and GPU usage in the headset. FPS counts the frames the game delivers, not the refresh rate of the headset. GPU usage includes other programs.\n" +
                "3D replays and 3D menus show replays and the garage in stereo. Off shows them on the flat VR screen. Loading and ordinary menus always use that screen."),
            new("An OpenXR add-on stops VR", "Add-ons such as ReShade or OBS Mirror can stop VR from starting in a 32-bit game. Launch VR then names the add-on and offers to disable it for GRID2VR only. System › VR lists the add-ons you disabled for good and turns them on again."),
            new("Startup", "Skip intro / logos, under System › Launcher, skips the startup videos. The flythrough before a race and the first career race remain."),
            new("Updates", "The launcher checks GitHub for a new version when it opens, unless you turn that off under System › Updates. An update installs only when you choose Download and install, and its size and checksum are verified first. Your settings, careers and bindings are kept."),
            new("After a crash or an interrupted session", "If the session panel offers Restore original files, close GRID 2 and press it. Your save progress is kept. Finish with Quit in the game so that this happens by itself."),
            new("Logs", "Open logs shows the running or latest session. Older sessions are under System › Diagnostics, in Log history. " +
                $"The newest {DownloadCleanup.KeepSessions} sessions and the past {DownloadCleanup.KeepDays} days stay complete; older ones are packed into {DownloadCleanup.ReportArchive} and, for failed sessions, {DownloadCleanup.LogArchive}.\n" +
                "Turn on Diagnostic logging only while you look for a problem."),
            new("Your files", "Settings, new careers, logs and backups are kept in the GRID2VR folder under Local AppData, separately for each game installation. Updating or uninstalling the launcher keeps them.\n" +
                "Downloaded installers, and track packs once their track is installed, are removed after a day. Turn Remove installed track ZIPs off to keep the track packs."),
        ]),
    ];
}
