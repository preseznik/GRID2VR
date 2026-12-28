# GRID2VR 0.2.42 — Experimental

- **The hat switch on your wheel moves the seat.** With the seat and HUD panel open, a hat switch or D-pad on any wheel, button box or controller now works like the arrow keys: up and down for the height, left and right for back and forward. In VR it moves the HUD the same way on the HUD page. Until you close the panel, the game doesn’t react to it.

# GRID2VR 0.2.41 — Experimental

- **Choose what opens the seat and HUD panel.** It was always **Tab**. In **Cockpit → Seat position**, press **Bind a key or button…**, then the key, or the button on your controller, wheel or button box. The same setting is **Seat and HUD panel** in **Controls → Driving**. You can have one key and a button on each device, and they also save and close the panel. While you drive in the cockpit, the game no longer reacts to that key or button.

# GRID2VR 0.2.40 — Experimental

- **Opponents have their own names.** In **Race**, the race list showed every AI driver as Austin Page. Each one now has a different GRID 2 driver’s name. How they drive hasn’t changed.
- **Ending a session no longer gets stuck when the PC is busy.** If another program was using the whole processor, GRID 2 could stop responding for seconds and outlast the launcher, which then asked you to restore the original files. The same wait could freeze the picture as a VR race started.

# GRID2VR 0.2.39 — Experimental

- **New launcher window.** Drive, Graphics, Cockpit, Controls, Career and System are now pages in one window. Your car, headset connection, last VR session and launch buttons stay in view beside them. Your settings, seats, bindings and careers carry over.
- **The earlier window is gone**, along with the **Modern interface** switch between its two looks. If your graphics driver stops the new window from opening, open GRID2VR again: it then draws the window without the graphics card.
- **The race waits while you adjust your seat.** Press **Tab** in the cockpit: the panel opens and the race pauses until you save or cancel. Online races don’t have the panel.
- **Place the VR HUD from the cockpit.** Press **Tab**, then **H**. Move the HUD up, down or sideways, and change its distance and size while you look at it. The same settings are in **Cockpit → HUD in VR**.
- **The top of the VR HUD is no longer cut off.** Your position and the race time were sliced in half in headsets with a tall picture.
- **The wheel in the car can turn with yours.** Turn on **Turn the wheel in the car with mine** in **Cockpit** and set your wheel’s rotation, 180–2520°. It turns all the way in **Practice** and **Race**. In **Normal** it stops at 90° each way, as far as the driver’s hands go, unless you choose **Hide entire driver**. Off by default, and not used online.
- **Easier bindings.** Press **Bind…**, then the key, button or axis you want. The launcher finds the device for you. When you press a bound key or button, its action lights up in the list.
- **Unsaved changes.** The launcher asks before it closes if you have settings you haven’t saved.
- **Help and about** is now a page with a topic for each part of the launcher. Every page links to its own instructions.
- **Clearer messages.** If you launch without a bound controller, the launcher keeps telling you which one is missing. If the settings file is damaged, it tells you which file to delete.
- **Custom tracks.** You can now collapse **Manual install** as well as **In-app download**. A collapsed group still shows the track you chose.

# GRID2VR 0.2.38 — Experimental

- **SteamVR detection.** GRID2VR now checks SteamVR’s registered location and your Steam libraries, even if Windows still lists an old Steam folder. If it can’t find a valid 32-bit OpenXR runtime, it tells you what to check in Steam.
- **OpenXR startup logs.** If GRID 2 closes as VR starts, `openxr-session.log` now shows the last startup step reached, even with **Diagnostic logging** off. Open **Advanced → Settings → Log history** to find the affected session.
- **Session recovery.** If Windows briefly blocks an update to the recovery file, GRID2VR now retries for up to a second so the launch can continue.

# GRID2VR 0.2.37 — Experimental

- **Automatic cleanup** keeps all sessions from the last 14 days and at least your five most recent sessions. After verifying recovery, GRID2VR clears older temporary files and removes duplicate backups only when a complete matching copy exists. Unique save backups stay protected.
- **Log history** in Advanced → Settings opens your session folders. Look for ZIPs there to troubleshoot older sessions, including failed launches.
- **Download cleanup** now removes verified Stable and Experimental installers over 24 hours old once the same or a newer version is installed.
- **Remove installed track ZIPs** is on by default. Daily cleanup removes ZIPs over 24 hours old from GRID2VR’s local `updates` and `track-packs` folders only after verifying the ZIP and installed track. Turn this off in Advanced → Settings to keep offline copies.

# GRID2VR 0.2.36 — Experimental

- **CUSTOM tracks** now shows manual installs first. Ljubljana City Circuit and Spillway Nine appear below a divider under **In-app Download**. You can collapse that section, and the launcher remembers your choice.
- **Launcher updates** now work even if you open Help / About during startup. **Download and install** becomes available as soon as the launcher is ready. If you need to wait, the launcher explains why.

# GRID2VR 0.2.35 — Experimental

- **Spillway Nine** is a new street circuit above a futuristic city. Race through the industrial market in **Daylight**, under neon towers in **Market Night**, or past white buildings and blue domes in **Golden Sunset**. All three settings are available on **Forward** and **Reverse**.
- **Snow Loop** takes you through a Christmas market with flying sleighs and a mandatory vertical loop. Choose **Snow Mist** or **Winter Sun**. Bring a fast car and carry speed into the loop. The snow is visual and the road keeps normal asphalt grip. AI drivers can miss the loop, and recovery after a stall can be unreliable.
- In **Launcher → CUSTOM tracks → Spillway Nine**, install one layout or choose **Install all layouts** (about 184 MB to download and 1.2 GB installed). If you stop, completed layouts stay installed. Play offline in Practice or Race, on desktop or in VR.
- **Automatic download cleanup** frees space by removing verified older Experimental installers and redundant cockpit texture downloads. The newest installer and all Stable installers are kept.

# GRID2VR 0.2.34 — Experimental

- **Ljubljana City Circuit installs without every GRID 2 language.** In 0.2.33, **Install…** stopped with "Your GRID 2 is missing language/language_bra.lng" when that language file wasn't in the game folder. The track uses the language files only to show its name in the race intro. **Install…** now skips any language your GRID 2 doesn't have, or has changed, and installs the rest. The track pack is updated to 0.1.0-preview.6 for this (124 MB); the track itself is the same. With 0.2.33's track already installed, the track shows **Update available**; installing it again is optional.

# GRID2VR 0.2.33 — Experimental

- **Custom tracks: Ljubljana City Circuit (Experimental).** With **CUSTOM tracks** on, Ljubljana City Circuit is a 2.9 km street circuit through Ljubljana's old town and along the Ljubljanica river, from GoRacer. It passes the pink Franciscan church on Prešeren Square and St Nicholas Cathedral, both modelled after the real buildings, below the castle on its hill. **Install…** downloads its track pack (124 MB) from GRID2VR's releases, then copies the files it needs from your own GRID 2 and patches those copies; GRID 2 itself is not changed. Installing takes about 2 minutes and 550 MB, and the installed track works offline. Practice and Race, in VR and Desktop, with **Daylight**, **Evening** and **Morning Fog**. AI pace is approximate.

- **Track packs.** If one of the GRID 2 files the track needs is missing or changed, **Install…** names it; verify the game files in Steam and install again. If you already have the track pack's .zip, **Choose track pack…** installs from it without downloading. When a later release brings a newer pack, the track shows **Update available**.

# GRID2VR 0.2.32 — Experimental

- **D-BOX motion rigs keep moving.** 0.2.31's engine and braking rumble took over GRID 2's motion output for every session, so a D-BOX rig would stop moving when the game was started from the launcher. With D-BOX's software installed, the session now leaves that output as it is. Engine and braking rumble are then off, and the session log says why. Controller rumble strength still works. Not yet tried with a D-BOX rig.

# GRID2VR 0.2.31 — Experimental

- **Controller rumble.** New in **Controls → Driving → Controller rumble**, for Xbox controllers. GRID 2's own controller rumble is weak, so you mostly feel hard hits. **Controller rumble** makes it stronger (300% by default; 100% is GRID 2's own) while crashes still stand out. **Engine** (40 by default) adds a hum that rises with the revs and a pulse on the rev limiter. **Braking** (60 by default) adds rumble as you brake at speed and a fast pulse when a wheel locks. Set Engine or Braking to 0 to turn it off. The extra rumble only goes to the controller you drive with.

- **Engine and braking rumble from motion telemetry.** They come from GRID 2's motion telemetry. The session turns it on for itself and keeps it on this PC, then puts your GRID 2 settings back. If you already send telemetry with extradata 3 to SimHub or another app, GRID2VR reads it and still sends it on. If you send telemetry with a lower extradata setting, GRID2VR leaves it alone: you get the stronger rumble without engine and braking, and the session log says why.

# GRID2VR 0.2.30 — Experimental

- **New cockpit textures.** In 0.2.29, choosing **New cockpit textures** stopped the launch with "Cockpit textures could not be prepared" and went back to the original textures. A file in the 0.2.29 download had different line endings from the copy its own check expects. New cockpit textures work again, including a pack that 0.2.29 already downloaded.

# GRID2VR 0.2.29 — Experimental

- **VR with SteamVR 2.19.** With SteamVR 2.19, the game could stay on the monitor instead of starting in VR (reported with a Pico Neo 3 and a PSVR2). SteamVR can suggest a different picture size to the game than to the launcher's headset check, and GRID2VR refused VR when the two differed. VR now starts at the size the launcher set up.

- **Flat screens shaking in the headset.** After the SteamVR 2.19 update, menus, loading screens and other flat pictures shook inside their panel when you moved your head. GRID2VR now draws the flat screen into the headset picture itself, the same way as the race, instead of handing it to SteamVR as a separate panel. The screen keeps its place and size.

- **Night headlights with Faster stereo.** With **Advanced lighting** off and **Faster stereo** on (the default), the patch of road lit by your headlights at night turned with your head instead of staying ahead of the car. It now stays ahead of the car in both eyes, as it already did with Faster stereo off.

- **VR with Advanced lighting off.** With **Advanced lighting** off and **Soft ambient occlusion** on, the race could stay on the monitor instead of starting in VR. It now starts in VR.

- **Don't ask again for a disconnected controller.** The warning that a controller from **Driving controls** is not connected now has a **Don't ask again** box. Tick it and choose **Launch anyway**, and later launches go ahead without asking. To get the warning back, turn on **Warn at launch when a bound controller is not connected** in **Driving controls**.

# GRID2VR 0.2.27 — Experimental

- **Custom tracks: Misty Loch (Experimental).** With **CUSTOM tracks** on, **Build and install…** converts Misty Loch, a 6.4 km lakeside road circuit in the Scottish mountains, from your own Assetto Corsa copy of the free Misty Loch 1.4 add-on (Reboot Team). It builds both directions, **Misty Loch** and **Misty Loch Reverse**, for Practice and Race, in VR and Desktop, with moving lake water, sailing boats and a turning helicopter rotor. AI pace is approximate.

- **Conditions for custom tracks.** Misty Loch offers **Daylight**, **Evening** and **Morning Fog**. Evening has low sunset light with car lights on; Morning Fog is dense grey fog that hides the hills. The Nordschleife stays Daylight only.

- **Build with high quality assets.** Keeps Assetto Corsa textures at up to 4096 px instead of 1024, so surfaces look sharper. Misty Loch then takes about 710 MB instead of 430 MB, and more graphics card memory. Rebuild a track to change its quality.

- **Look Back in VR cockpit view.** Look Back now shows the view from the car's own rear camera, above the boot, instead of turning you around in your seat to face the headrest. Desktop cockpit and chase views are unchanged.

- **Race intro on custom tracks.** The shots before a race now show the grid and the cars. Before, they showed empty hillside, often from inside it. On the Nordschleife, rebuild the track (**Manage… → Rebuild from source…**) to get them.

- **Clearer warning for a missing controller.** When a controller from **Driving controls** isn't connected, the warning now offers **Launch anyway** or **Cancel launch** instead of Yes and No.

# GRID2VR 0.2.26 — Experimental

- **Wheel controls after Windows re-registers your wheel.** A driver or G HUB update, plugging the wheel into another USB port, or reinstalling Windows can make Windows treat your wheel as a new device. Your bindings then still showed in **Driving controls**, but did nothing in the game, and force feedback was gone. Before each launch, the launcher now moves your bindings to the connected wheel of the same model and tells you it did. If a bound controller isn't connected, or two of the same model are connected so it can't tell which is yours, the launcher asks before starting instead of launching with dead controls.

# GRID2VR 0.2.25 — Experimental

- **Rear-view mirror (experimental).** **Graphics → VR rendering → Rear-view mirrors (experimental)** shows the view behind the car in the centre mirror while you drive in VR cockpit view. The picture stays put when you move or lean your head, and stays right after Look Back or a camera change. The side mirrors keep the game's own look. It costs about 3 ms of CPU time per frame, so it is off by default and needs **Faster stereo** (Advanced).

- **Fewer missing trackside objects.** During VR sessions, GRID 2's buffer for braking boards, barriers, marshals and similar trackside objects is larger, so the game no longer leaves some of them out when many are in view.

- **Faster launches.** The launcher no longer repeats **Preparing local game assets** on every launch when your seat settings haven't changed.

# GRID2VR 0.2.24 — Experimental

- **Limit cockpit exposure works again.** With **Cockpit depth precision** on, 0.2.23 stopped applying **Limit cockpit exposure**, so the cockpit view could be blinding on bright tracks such as Barcelona. Both options now work together.

- **Frame rate when you click away.** When the game window lost focus during a session, for example after clicking another program, GRID 2 slowed itself to about 16 fps in VR. It now keeps its normal frame rate. Sessions where the game window stays in front are unchanged.

- **Faster banner flicker fix.** **Banner flicker fix (experimental)** now costs much less CPU time per frame in VR. Since 0.2.19 it checked every object the game drew for sponsor banners; it now only checks when a banner texture is actually in use. Banners are fixed the same way as before.

# GRID2VR 0.2.23 — Experimental

- **Custom tracks: the Nordschleife (Experimental).** Turn on **CUSTOM tracks (Experimental)** in the launcher, then **Build and install…** converts the Nürburgring Nordschleife from your own Assetto Corsa copy into a GRID 2 track for Practice and Race, in VR and Desktop. **Manage…** rebuilds or uninstalls it, or picks another Assetto Corsa folder. Only the supported Assetto Corsa version is accepted, and GRID 2's own files are never changed. Turning CUSTOM tracks off restores your original track selection. After installing a new GRID2VR version, rebuild the track to get its latest fixes.

- **Night and sunset.** **Event selection → Conditions** lets Practice and Race run at **Night** or **Sunset** where GRID 2 has that lighting for the layout. Other layouts offer Day only. VR now works at night: before, night sessions stayed on the monitor.

- **Track layout names.** The Track list shows each layout's name, such as **Brands Hatch — Indy Circuit** or **Okutama — Tenshi Way**, instead of Route 0, 1, 2.

- **Lens flares in VR.** The lens flare ghosts no longer appear in different places in each eye; VR now leaves them out. Desktop is unchanged.

- **Hide lens dust.** **Graphics → VR rendering → Hide lens dust** removes the dirty-lens layer that lights up when you look towards the sun. It stays fixed to your view in both eyes; turn it on if it bothers you. Off by default.

- **Cockpit depth precision (experimental).** **Advanced → VR presentation → Cockpit depth precision** stops distant surfaces that lie close together, such as graffiti on walls, from flickering in VR cockpit view, while the roof and pillars near your head stay drawn. On by default; turn it off if anything near the camera looks wrong.

- **VR crash fix.** VR sessions no longer crash right as the game starts drawing the first eye.

- **Chase camera after a stutter.** A turned chase camera no longer snaps back behind the car after a short hitch.

- **Drop-down lists.** The Track and Car lists in the launcher stay open until you pick something.

- **Installer.** Installing over an earlier version now replaces GRID2VR's bundled Python completely, so a leftover file can no longer stop setup from preparing the game.

# GRID2VR 0.2.22 — Experimental

- **Force Feedback settings.** **Controls → Driving → Force Feedback** adjusts the force GRID 2 sends to your wheel, in VR and Desktop. Turn on **Use launcher force feedback**, then set **Wheel weight** (the steady steering force), **Vibration** (kerbs, road surface and impacts) and **Strength** (both). 100% is GRID 2's force unchanged. GRID 2's own Vibration & Feedback settings still apply and are not changed.

- **Menu cards in VR.** The see-through cards in the menus, such as the endgame garage car list and the post-race rewards, no longer show a ghost of the car behind them that moves with your head. The game blends in a copy of its own screen, not your eyes' view, so VR now shows the cards plain. Desktop is unchanged.

- **Chase camera: Horizontal only.** **Controls → General → Chase camera → Horizontal only** turns the camera around the car with the mouse or right stick without tilting it up or down. **Invert vertical** is greyed out while it is on.

- **Steering wheel rotation hint.** **Controls → Driving → Driving controls** now suggests setting your wheel to 180° in its own software (G HUB, Fanatec, Thrustmaster), so the in-car steering wheel turns with yours. GRID 2 reaches full lock at the ends of that range.

- **Cockpit texture updates.** Installing a newer cockpit texture pack now removes the earlier version's folder, once its files are confirmed to be the unchanged GRID2VR pack. Anything else in that folder is left alone.

# GRID2VR 0.2.21 — Experimental

- **Garage floor in VR.** The shiny garage and online menu floors no longer show a reflection that slides around as you look. The game draws that reflection for its own camera, not your eyes, so VR now shows the plain floor. Desktop is unchanged.

- **Wheel D-pad binding.** Binding menu directions to a wheel D-pad (such as a Logitech G920) now picks the D-pad even while an H-shifter gear is engaged, and finishes when the D-pad returns to center.

- **FPS / GPU display in VR.** The FPS / GPU strip no longer flickers where it overlaps the HUD. It now always sits slightly in front of the HUD, at the same size in view.

- **Pre-race shots in VR.** The camera shots that circle your car before a race, and race replays, no longer cut the ground away just below the camera. The game draws them with a 20 cm near clip, which the headset's wider view exposes; VR now uses 5 cm during these shots only.

- **VR on headsets that don't report tracking.** Some headsets, such as a Pico Neo 3 over SteamVR with DisplayPort, never report the head as tracked, so VR never started and the game stayed on the monitor. If the headset is focused for 3 seconds with valid poses that are never reported as tracked, GRID2VR now uses them, and the session log says so. Headsets that report tracking behave as before.

# GRID2VR 0.2.20 — Experimental

- **Seat position in Desktop.** Use the saved per-car cockpit position in Desktop, with an independent cockpit field-of-view adjustment.

- **In-game seat adjustment.** Press Tab in an offline cockpit to move the seat, save or cancel without relaunching. The panel uses GRID2VR red accents and supports Normal-menu races as well as direct launches. Desktop can adjust FOV too; VR keeps the headset FOV.

- **100% career profiles.** Choose **Profile → Create new profile → 100% career** to start a completed career under your chosen driver name on Steam or a supported standalone installation.

- **OpenXR runtime selection.** The launcher labels the system runtime **OpenXR (system Default)**.

- **Cockpits in offline Normal races.** DLC cars now use the calibrated cockpit with in-game seat adjustment turned off. The Corvette Z06 and Camaro SS also use it when the game loads their archived hood camera.

# GRID2VR 0.2.19 — Experimental

- **Trackside sponsor board flicker.** **Banner flicker fix (experimental)** reduces distance flicker on stock sponsor boards while keeping cockpit clipping unchanged. On by default; it can be switched off under **Advanced → VR presentation** for the next VR launch.

- **Faster launcher startup.** GRID2VR reuses successful local preparation while the installed files and prepared assets are unchanged. First setup, changed files and pending recovery still take the full checking path.

- **Practice result menus.** Direct Practice now keeps the result screen available so you can watch the replay, restart or quit after finishing.

- **Default OpenXR runtime.** The OpenXR runtime choice now includes **Default**, which follows this PC's configured 32-bit OpenXR runtime alongside the existing VDXR and SteamVR choices. It leaves the system default unchanged and names the runtime found by the headset check. A compatible 32-bit runtime is required; additional runtimes and headsets still need acceptance testing.

# GRID2VR 0.2.18 — Experimental

Fixes for 0.2.17:

- **Career progress is saved again with a wheel (GitHub #4).** For a wheel GRID 2 has no preset for (such as a Logitech G920), **Normal** launches added GRID2VR's session wheel preset to the game's preset list, and GRID 2 stops saving while that list is changed. Normal now leaves the preset out, like **Online**. The launcher's driving bindings still drive.
- **Force feedback for newer wheels.** Wheels GRID 2 has no preset for (such as a Logitech G920 or Moza) now get the game's own force feedback through its built-in generic wheel setting, online too. Their clashing default buttons and axes are switched off, so your launcher bindings stay in control.

# GRID2VR 0.2.17 — Experimental

Fixes for 0.2.16:

- **Online launch mode now works.** In 0.2.16 it still added GRID2VR's session wheel preset, so online races with a bound wheel could still disconnect at race start. Online now leaves the preset out, as intended.
- **VR with a reduced field of view now starts.** In 0.2.16 every VR launch with **Field of view** below 100% stopped before the game started.
- **Field of view down to 10%.** **Graphics → VR rendering → Field of view** now goes down to 10% with either **Crop** (was 70%), for example to match a real helmet's narrower vertical view. 50% is marked under the slider as the suggested minimum. Very low values on some headsets fall below the renderer's minimum size, which the launcher shows before you launch.

# GRID2VR 0.2.16 — Experimental

Changes since 0.2.15:

- **VR field of view (experimental).** **Graphics → VR rendering → Field of view** trims the VR view from 100% down to 70% and renders a proportionally smaller scene, for more performance. **Crop** chooses **All edges** or **Top and bottom (helmet)**, which keeps the full width, like looking out of a helmet visor (GitHub #3).
- **Fix online races disconnecting at race start** when **Skip intro / logos** is on.
- **New launch mode: Online.** It opens the game's menus like **Normal**, for online races. It leaves out GRID2VR's session wheel preset, which GRID 2's online check rejects. A wheel GRID 2 has no preset for (such as a Logitech G920) drives through the launcher's driving bindings, without the game's force feedback, in Online for now.
- **New features are marked \*new\*.** Experimental builds show a red \*new\* next to settings and buttons added since the last release. Stable releases don't show it.
- The cockpit texture pack now includes **CARS.txt**, a readable list of the cars it covers.

This is an Experimental pre-release. The online fix was tested on Steam with two PCs: GRID2VR in Desktop mode joining a plain GRID 2 host.

# GRID2VR 0.2.15 — Experimental

Changes since 0.2.14:

- **Faster stereo rendering, on by default.** Reduce the rendering work while driving in VR. Turn it off under **Advanced → VR presentation → Faster stereo (experimental)** if you notice visual problems.
- **Graphics recommendations for your PC.** **Graphics** now shows your **Last VR session** and offers **Recommend for this PC**, using comparable session measurements or an estimate from your graphics card and headset. Includes **VR Balanced**: High quality, Medium crowd and VR anti-aliasing off. **Undo preset** restores your previous choices; changes are kept only after **Save settings** or launching.
- **Complete driving-control wizard.** Bind steering, pedals and essential buttons first, then optional groups for H-pattern shifting, replays, menus and extra controls. Skipping a group preserves its bindings; cancelling the wizard keeps completed groups.
- **Help with OpenXR startup failures.** When a supported add-on blocks VR startup, the launcher names it and offers **Disable and retry** for GRID2VR. You can remember a successful retry and undo it under **Settings → VR compatibility**. Failed headset queries now show more useful errors.

This is an Experimental pre-release. Faster stereo improved performance in the tested Quest 3/VDXR scenes on an RTX 4080 SUPER.

# GRID2VR 0.2.14 — Experimental

Changes since 0.2.13:

- **Flashback now works in Practice / Race launches**, with pause/resume, in-game Quit and race completion preserved.
- **Fix wheel steering and force feedback in Normal launches.** Launcher wheel bindings now work with larger grids, and force feedback works when the game is using its Keyboard preset. **Driving controls → Driving device** now applies to every launch mode; an existing in-game wheel or controller preset is kept.
- **Improve Test force feedback compatibility.** The launcher now tries alternative effects when a wheel rejects the first test. Confirmed working with the Logitech G920 and Fanatec CS DD+.
- **Remove the stray grey bar beneath VR menus**, including the intro and replay screens.
- **Show clear errors when the VR renderer cannot load.** The launcher checks for Windows or Steam settings that block it and explains the recovery steps, instead of silently running unmodified GRID 2.
- Improve compatibility with older Visual C++ runtimes when loading the VR renderer.

This is an Experimental pre-release. Wheel controls and force feedback were tested with a Logitech G920 and Fanatec CS DD+; other hardware and SteamVR setups still need testing. A reported Desktop Alt+F4 shutdown fault remains under investigation.

For experimental updates, enable **Include experimental releases** under **Help / About**.

# GRID2VR 0.2.13 — Experimental

Changes since 0.2.12:

- **Recover from stale or damaged prepared files.** The launcher now rebuilds its prepared startup and cockpit files when needed, including after Steam replaces the game executable. If preparation still fails, the error shows the reason and suggested next steps.
- **Improve VR recovery during flashback.** Temporary camera changes can now pause and resume VR instead of switching the rest of the session to flat rendering.
- **Hide the flat impact-glitch overlay in VR.** The new **Graphics → VR rendering → Hide impact glitch effect** option is on by default. Turn it off to restore the game's original effect.
- **Improve in-game Quit handling in VR** to avoid the shutdown crash seen after races.
- **Collapse launcher sections** by clicking their headings or pressing Space while a heading is focused. The launcher remembers which sections you collapsed.

This is an Experimental pre-release. The new flashback recovery path still needs confirmation in an affected player's run. For flashback, use **Normal** launch; direct **Practice / Race** support remains pending. Clean in-game Quit was verified in one VR Race with VDXR; Practice, closing the window and SteamVR still need testing.

For experimental updates, enable **Include experimental releases** under **Help / About**.

# GRID2VR 0.2.12 — Experimental

- **Rumble and force feedback now work in Practice and Race.** These launches skip the game's Press Start screen, where GRID 2 normally picks your controller or wheel, so the game stayed on its keyboard setup and sent no rumble or force feedback. GRID2VR now makes that choice for you once the race loads. Pick the device under **Driving controls → Practice/Race device**: **Auto** (your steering device, then an Xbox controller), **Keyboard only**, **Xbox controller**, or a bound wheel. Normal launches are unchanged.
- **Wheels newer than GRID 2** (for example the Logitech G920) now get force feedback in Practice and Race too. GRID2VR adds a temporary preset for the wheel, made only from your launcher bindings, and restores the game's files when the session ends.
- **VR is no longer capped at 60 FPS on a 60 Hz monitor.** VR launches now turn the game's VSync off, so the headset sets the frame rate. The desktop VSync choice is unchanged.
- **Test rumble / Test force feedback** buttons in **Live inputs** play a one-second effect on each controller or wheel. Close GRID 2 before testing a wheel.
- **Nearby opponents keep their full detail** beside and behind you in VR, instead of dropping to low-detail models.
- **The race HUD** is no longer out of view or doubled in the headset at some render resolutions.
- **Graphics presets in the launcher:** the game's five quality presets and its individual advanced quality settings, plus a one-click **Potato / Low-End** preset (Ultra Low quality, VR MSAA off, 70% VR render scale) with Undo.
- **Simple / Advanced views** of the launcher. Scrolling the page with the mouse wheel no longer changes sliders or dropdowns by accident.
- Session and error messages in the launcher can be selected and copied.
- **Help / About** links to the Patreon page.

This is an Experimental pre-release. Practice/Race rumble and force feedback were tested with an Xbox controller and a Logitech G920; other wheels need testing. Higher-detail nearby cars can cost some performance, including with Potato selected. A reported fault when quitting some VR Practice sessions remains under investigation.

For experimental updates, enable **Include experimental releases** under **Help / About**.

Under the hood: each run's logs add `device-claim.json` and `ffb-observer.json` for diagnosing controller and force-feedback issues. Release packages now build the renderer, XR runtime probe and controller-input helper from the released source, and the renderer reports its source commit at startup.

# GRID2VR 0.2.10 — Experimental VR HUD camera local candidate

- Fix the race HUD appearing out of view and doubled in the headset at some render resolutions. GRID 2 draws the HUD through a perspective camera whose inverse-projection terms round slightly differently per render size. At the tester's 2150×2284 eye size one value differed in its last bit from the recorded camera, so every race-HUD draw was rejected and drawn flat in each eye: 54,243 draws per eye from four HUD shaders, none placed. Those two rounding-sensitive values are now checked within a small bound, and normalised only to roundings already seen in recorded cameras. Every other camera value must still match exactly, and unknown cameras are still rejected.
- Add the tester's live camera as a regression fixture, with bounds cases.

The tester confirmed the race HUD is now in view and no longer doubled in the headset.

# GRID2VR 0.2.9 — Experimental nearby-LOD thread gate local candidate

- Fix nearby opponents still dropping to low detail once alongside or behind in 0.2.8. The 0.2.8 user run refused 1,406 of 1,503 floors at the confirming check because VR permission flags changed between the two reads, with zero motion-only cases. The game selects car detail on its own thread, while GRID2VR clears permission at the start of every frame and marks eye-pair rendering on the render thread. Each such flip refused the floor and let the game's forward-only low detail through.
- The confirming check now refuses only on Stop or an owner/manager change. Transient permission flips are counted (`transientGates`) instead of refusing.
- Eye-pair suppression now applies only to the thread rendering the eyes. Previously it also blocked raises on the game's thread during replay, which applied low detail mid-pair, exactly what the suppression was meant to prevent.

The 30-unit nearby radius is unchanged and matches the DiRT2VR fix the user accepted. The tester confirmed nearby opponents now keep their detail alongside and behind in the headset, with a single brief flicker seen once. Broader performance and track coverage remain to be checked.

# GRID2VR 0.2.8 — Experimental nearby-LOD motion refresh local candidate

- Fix most nearby-opponent floors being skipped in 0.2.7. The floor read the cars twice and refused whenever anything differed, but other game threads keep moving cars and the camera between those reads. In the 0.2.7 user run 2379 of 3302 selection passes refused and only 361 of 3941 planned floors were written; each refused pass let native low LOD through, which matches the reported low detail with flicker.
- Motion-only differences now recompute the floor from the newer positions. Changes to owner, list, mesh, LOD bounds or the native selection value, and any VR/eye-replay gate change, still refuse with no write.
- Runtime receipts now count refusals per reason (`floorRefusals`), plus `motionRefreshes`, `retainedPasses` and why native routes ran (`originalByReason`), so any remaining flicker can be attributed.

Nearby body/wheel detail in both eyes, flicker, performance and normal exit still need a user test. Nothing is installed automatically.

# GRID2VR 0.2.7 — Experimental corrected activation local candidate

- Fix the concrete 0.2.6 track-loading crash: preserve and guard the updater's complete eleven-method table instead of copying only its first three methods. The loading lifecycle and clock callbacks remain unchanged; only the intended update method is replaced.
- Make both launcher session/error messages selectable and read-only. Select text or use Ctrl+A then Ctrl+C; native right-click copy is available. Messages wrap, long messages stay bounded, and unchanged status polling preserves selection.
- Add full-interface/slot-corruption/owned virtual-dispatch regressions and offscreen selectable-text tests. Keep the one-attempt controlled activation, full instruction/ownership guards and separate restoration budget.

This unpublished candidate corrects an identified loading bug; successful loading, actual LOD body/wheel behavior in both eyes, performance and normal exit still require a new user test. Do not retest the faulty 0.2.6 binary. Nothing is installed automatically.

# GRID2VR 0.2.6 — Experimental controlled activation local candidate

- Enable one guarded, real opponent-LOD attachment attempt per game process, using the scoped checks that passed the 0.2.5 user probe. Both expected native heap pointers must commit together before the nearby policy can run. Refusal or ownership loss disables the controlled session instead of retrying attachment.
- Keep all 33 instruction/body guards, complete peer-stack checks, foreign-pointer preservation and separate bounded restoration. Eligible nearby opponents use their best loaded native detail within 30 native units; player/cockpit, distant budgets, unsupported assets and replay/eye exclusions remain intact.
- Add specific snapshot-refusal reasons, separate attachment/restoration counts and bounded policy-result counters. Planned floors are distinct from confirmed selected-record writes.

**This is an activation test, not the earlier write-free diagnostic.** It can now change native LOD pointers and selected records after successful qualification. Actual private-caller behavior, adjacent/behind body and wheel appearance in both eyes, performance and normal exit still need user acceptance. Nearby higher-detail cars can cost more rendering time, including with Potato selected. This candidate remains unpublished and is not installed automatically.

# GRID2VR 0.2.5 — Experimental scoped diagnostic-only local candidate

- Separate the two shared critical-section helpers' code-integrity checks from LOD ownership-busy intervals. Both helpers remain fully fingerprinted; all LOD callers, lifecycle routes and private code remain protected by complete peer-stack checks.
- Bind the scope proof to the exact game image and all 33 body guards. Add real transaction fixtures showing that a shared-helper stack word alone can pass, while a parked LOD caller still refuses. Corrupt shared-helper instructions still refuse preparation.
- Keep one write-free probe per process, no native pointer writes/publication and no LOD floors. Logs now report 33 integrity bodies and 32 ownership-busy ranges.
- Keep the old stricter 34-range list in normal write-capable builds; the narrowed list is diagnostic-only pending live qualification.

**Diagnostic only: opponent detail is still expected to remain unchanged.** This tests whether the remaining target-specific guards pass after correcting the broad shared-helper exclusion. Start a VR Race, wait about ten seconds after the grid appears, then Quit normally and retain the transaction/runtime receipts. No full-race replay or visual acceptance test is needed yet. This is unpublished and does not claim a visual or performance fix.

# GRID2VR 0.2.4 — Experimental diagnostic-only local candidate

- Make one write-free opponent-LOD attachment probe per game process. Record the blocking thread, instruction/stack addresses, first matching value/range and transaction/pause-scope durations, then stop retrying and skip further LOD world checks.
- Keep all executable, lifetime, complete-stack and ownership guards. Even a successful probe does not write native pointers, call the ownership publisher or enable LOD floors. Logs retain only scalar witnesses, not full stacks or bulky render captures.

**Diagnostic only: opponent detail is expected to remain unchanged.** This unpublished candidate investigates 0.2.3's `BusyStack` refusal and possible attachment-scan hitches; it is not a visual LOD fix or a performance fix. Start the same VR Race, wait about ten seconds after the grid appears, then Quit normally and retain the latest run logs, especially `opponent-lod-transaction.json` and `opponent-lod-runtime.json`.

# GRID2VR 0.2.3 — Experimental local test candidate

- Correct the startup check that prevented 0.2.2's nearby-opponent LOD candidate from activating when Windows rebased the executable's PE header. Accept only the audited file's preferred base or the actual loaded base; all executable/instruction and VR safety guards remain required.
- Record the loaded/header bases and specific PE refusal reason in the bounded opponent-LOD run log. Add rebased-header integration, malformed-header rejection and Windows nonexecuting image-mapping regressions.

This is an unpublished corrective candidate. The reported 0.2.2 run made zero LOD changes because preparation was refused. This correction addresses that activation defect; adjacent/behind body and wheel detail, both-eye consistency, performance and normal exit still require a new user test. It does not claim a separate wheel-animation fix.

# GRID2VR 0.2.2 — Experimental local test candidate

- Add a guarded VR-only correction for nearby opponents dropping to low-detail models beside or behind the player. Nearby cars use their best loaded detail; distant-car settings and the player cockpit retain native handling. This new runtime path still needs gameplay/headset acceptance.
- Mirror the game's five graphics-quality presets and individual advanced quality controls in the launcher. **Potato / Low-End** selects Ultra Low quality, VR MSAA Off and 70% VR render scale; Undo restores the previous selection until another graphics edit or reset.
- Add **Simple / Advanced** views without resetting hidden custom choices. Entering Advanced asks for approval; the controls/seat/profile shortcuts are aligned and equally sized.
- Make wheel scrolling over sliders, numbers and closed dropdowns scroll the page rather than silently change settings. Clicking, dragging, typing and keyboard editing remain available; open dropdowns retain wheel selection.

This is an unpublished local candidate, not a new public release. Nearby higher-detail cars can increase rendering cost, including with Potato selected. Test adjacent/behind opponents, both-eye consistency, normal exit and restoration before treating the LOD correction as accepted. A failed qualification retains native behavior and is recorded in the session logs. Intel-only graphics extensions remain unavailable; native Automatic hardware detection is not represented as a fixed preset. The prior VR Practice Quit limitation remains under investigation.

# GRID2VR 0.2.1 — Experimental

- Apply launcher driving bindings in game, including combined keyboard, controller, wheel, pedal and separate shifter setups, on desktop and in VR.
- Make controls easier to set up with improved input capture, a **Live input** view, and saved driving profiles.
- Adjust pedal deadzones, saturation and wheel steering linearity in the launcher. New bindings default to **0% deadzone / 100% saturation**; existing calibration is preserved.
- Choose automatic, sequential, H-pattern or H-pattern with clutch from the launcher, without resetting the game's saved bindings.
- Choose how far to press the clutch before a gear engages. A held gear now engages when the pedal reaches that threshold, without returning the shifter to neutral. The pedal's analogue response is preserved.
- Improve desktop borderless fullscreen with a **Borderless fullscreen** setting under **Graphics → Desktop → Window**, enabled by default. The VR mirror setting remains separate.
- Improve HUD placement and correct a grey strip that could appear during loading and camera sweeps.
- Improve VR startup and menu/video resizing with launcher driving bindings enabled, and avoid false failure reports after successful desktop sessions.

Enable **Launcher driving bindings** in **Driving controls** to use the launcher assignments and transmission options.

This is an Experimental pre-release. Desktop driving inputs and the VR candidate have been tested on one setup; other wheel and shifter combinations still need testing. A reported fault when quitting some VR Practice sessions remains under investigation.

For experimental updates, enable **Include experimental releases** under **Help / About**.

# GRID2VR 0.2.0 — Stable

GRID2VR 0.2.0 brings the 0.1.11 Experimental feature set to the Stable channel. Get it through normal launcher updates or GitHub's **Latest** release, without enabling experimental updates.

Highlights since 0.1.3 Stable:

- Select supported installed DLC cars and tracks in **Practice / Race**, including Spa-Francorchamps and Bathurst. Supported DLC cars have cockpit views and per-car seat adjustment. You still need to own the corresponding DLC.
- Use optional **New cockpit textures** for all 76 supported cars, including the Caterham SP/300.R. The launcher downloads the matching artwork; **Old cockpit textures** switches back to the originals.
- Look around and zoom from chase cameras while driving or watching offline replays, on desktop and in VR. Enable **Free look** under **Controls → General**; it is off by default.
- Set **VR render scale** relative to your connected headset's recommended resolution, shown as 100%. The launcher displays the rendered and headset-output dimensions.
- Improve VR graphics changes, garage-to-Custom Event transitions and menu framing. Keep headlights aligned with **Advanced Lighting** off, and the steering wheel animated with **Vehicle Detail** set to **Low**.
- Choose your GRID 2 folder during installation and upgrades. Use a supported Steam or standalone copy of GRID 2, build 1.0.85.8679; standalone copies use **Current game career**.
- See automatic update notices beside **?**, and follow preparation progress when launching desktop or VR sessions.
- Improve shutdown cleanup and prevent expected startup checks from falsely marking successful sessions as failed.

Existing 720p-based VR scales move to the new 100% baseline; desktop resolution is preserved.

This release promotes the existing 0.1.11 functionality and adds no gameplay changes. **Known issue:** a reported fault when quitting some VR Practice sessions still needs further verification. Broader headset, DLC, standalone save/load and performance coverage remains limited.

# GRID2VR 0.1.11 — Experimental

- **VR render scale** now uses your connected headset's recommended resolution as 100%. The launcher shows the rendered and headset-output dimensions. Lower values favour performance; higher values add detail.
- Keep VR working when changing video mode, anti-aliasing, graphics presets and advanced quality settings.
- Improve VR transitions from the garage into Custom Events, and correct menu framing at higher resolutions.
- Keep headlights aligned with the car when **Advanced Lighting** is off.
- Keep the cockpit steering wheel animated with **Vehicle Detail** set to **Low**.
- Improve VR cleanup when closing the game, and stop expected game startup checks from falsely marking successful sessions as failed.

Existing 720p-based VR scales move to the new 100% baseline; desktop resolution is preserved.

This is an Experimental pre-release. A reported fault when quitting some VR Practice sessions still needs further verification. Broader headset, graphics and performance coverage remains limited.

# GRID2VR 0.1.10 — Experimental

- Look around from the close and far chase cameras with the mouse or right stick, on desktop and in VR, while driving or watching an offline replay. Enable **Free look** under **Controls → General**; it is off by default.
- Scroll to zoom. Choose hold-left, hold-right or always-on mouse look, invert vertical movement, keep your camera angle and adjust mouse and stick sensitivity separately.
- Move the replay camera while paused, then return to VR driving. Camera rotation stays centered on the car when nearby scenery pushes the camera closer.
- Keep the selected VR scene resolution when resizing the desktop mirror. Enable **Graphics → VR mirror → Maximize windowed screen** to fill the monitor with a borderless mirror.
- Correct the initial cockpit view for supported DLC cars when the race loads.
- Extend the optional **New cockpit textures** pack to all 76 cars, including the Caterham SP/300.R. The matching pack downloads through the launcher (about 125 MB); **Old cockpit textures** switches back to the originals.
- Choose your GRID 2 folder during both fresh installation and upgrades, using **Browse GRID 2 Installation**.
- Support the standalone GRID 2 1.0.85.8679 build with direct launch and optional intro skipping. Use **Current game career** for this build; managed careers and Steam career imports remain available for supported Steam copies.

This is an Experimental pre-release. Broader car/controller coverage, standalone save/load and clean VR shutdown still need testing. No game files are included.

**Known issue:** closing a VR session with **Alt+F4** can report a shutdown fault after successful driving and replay. This remains unresolved.

# GRID2VR 0.1.9 — Experimental

- Add cockpit views and per-car seat adjustment for the 25 supported DLC cars. You still need to own the corresponding DLC.
- Start VR Practice and Race in cockpit view when **VR cockpit** is enabled.
- Fix SteamVR launch preparation failing in installed copies of GRID2VR.
- Restore temporary changes and unlock the launcher after a failed launch or normal game exit, including when GRID 2 refreshes its detected memory or display modes.
- Recover untouched interrupted launches automatically when reopening the launcher or upgrading. Changed files still require recovery checks.
- Support game hardware settings stored in OneDrive Documents folders.
- Make **Open Logs** find early startup failures and show the underlying error. Each launch keeps its logs, diagnostics and recovery backups in a separate dated folder.

For sharper cockpit artwork, select **Graphics → Cockpit textures → New cockpit textures**. The optional 123 MB pack downloads and installs through the launcher; **Old cockpit textures** switches back to the originals. This option was introduced in 0.1.7 and remains available in 0.1.9.

This is an Experimental pre-release. DLC startup, cockpit placement and headset checks with this build are still pending.

# GRID2VR 0.1.7 — Experimental

- Select **Graphics → Cockpit textures → New cockpit textures** to download, verify and install the optional artwork inside the launcher.
- Show download progress and allow cancellation. Reuse an already installed pack after verification, and check it before launching with new textures.
- Keep the core installer compact and self-contained. The optional 123 MB pack downloads once, when selected; no separate download or commands are needed.

Save settings or launch after selecting the textures. **Old cockpit textures** switches back to the original artwork. This release retains the Steam compatibility fixes from 0.1.6. Per-car headset visual acceptance for the texture preview remains pending.

# GRID2VR 0.1.6 — Experimental

- Fix installation and launch checks rejecting valid Steam copies of the supported GRID 2 version because their executable hashes differ.
- Reduce installer size by about one third while keeping all required runtimes bundled.
- Add Old / New cockpit texture choices for desktop and VR. The optional texture pack covers 75 cars; the Caterham SP/300.R retains its original texture.

New cockpit textures require the separate optional pack. Headset visual acceptance for this preview remains pending.

# GRID2VR 0.1.5 — Experimental

- Automatically check for updates at startup and show New version available beside ? when an update is found.
- Check for updates automatically when Help / About opens or the experimental-release preference changes.
- Mark DLC cars and tracks with (DLC) in the selection lists and session summary.

Startup checks respect your saved setting. Experimental updates remain optional; installation starts only when you choose Download and install.

# GRID2VR 0.1.4 — Experimental

- Select supported installed DLC cars and tracks in Practice / Race, including Spa-Francorchamps and Bathurst.
- Include DLC cars in Same car, Mixed and Same class opponent selections.
- Show the current preparation step and elapsed time while launching desktop and VR sessions.

DLC cars use their original game cameras; custom VR cockpit views and seat adjustments are not yet available for them. DLC ownership is required. Live DLC gameplay and headset checks are still pending.

# GRID2VR 0.1.3 — Stable

- Choose Same car, Mixed or Same class for Race opponents.
- Same class groups cars by vehicle type; Mixed draws from all installed selectable models.
- Remember your opponent car choice between launches and show the selected class in Race options.
- Start desktop Normal, Practice and Race sessions in borderless windowed mode.

# GRID2VR 0.1.2 — Stable

- Fix VR failing to enter gameplay when the instance-buffer diagnostic log fills.
- Track live instance buffers independently of the bounded log, while retaining resource validation.
- Choose whether the FPS/GPU display follows your view or stays fixed below your recentered forward view.

Verified with the Ford Focus on Okutama through VDXR, including driving, pause/resume and normal Quit. Graphics defaults and saved settings are unchanged.

# GRID2VR 0.1.1 — Stable

- Show preparation progress and the current task, including individual cockpit cameras.
- Include the missing shutdown report helper so quitting releases the launcher normally.
- Preserve recovery receipts if optional report collection fails, and recover interrupted sessions without claiming a clean game exit.

VR rendering and graphics defaults are unchanged.

# GRID2VR 0.1.0 — Stable

First standalone release of GRID2VR.

- Native stereo VR with head tracking through Virtual Desktop VDXR or SteamVR.
- Normal, Practice and Race launches, with car and track selection.
- Custom cockpit cameras, head hiding and individual seat adjustments.
- Render resolution, headset texture scale, MSAA and VR HUD controls.
- Custom driving controls and keyboard, controller or wheel recenter bindings.
- Separate career profiles, startup skipping and a performance display.
- A red modern interface, responsive layout, Help / About and verified GitHub updates.

Requires the supported Steam GRID 2 executable (1.0.85.8679). No game files or careers are included. Gameplay and device coverage varies; report issues with the session logs.
