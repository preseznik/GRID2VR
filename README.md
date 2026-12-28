# GRID2VR

Play GRID 2 in native stereo VR with head tracking and cockpit views.

## Get started

You need **Windows 10/11 (64-bit)**, a supported **GRID 2 build 1.0.85.8679**, and a headset connected through **Virtual Desktop / VDXR** or **SteamVR**. Steam builds remain supported. The standalone path accepts only the exact audited executable pair; other DVD or modified builds are not automatically compatible.

Standalone installations launch directly and use **Current game career**. Managed careers and Steam career imports require a supported Steam installation. Standalone save/load and headset acceptance are still pending testing.

**0.2.0 Stable** includes the features previously delivered in Experimental 0.1.4–0.1.11, including DLC cockpit preparation, supported standalone game launch and headset-relative VR render scale. Experimental updates are no longer required for these features.

| Channel | Published release | Downloads |
| --- | --- | --- |
| Stable | [0.2.0 Stable / Latest](https://github.com/preseznik/GRID2VR/releases/latest) | [Installer](https://github.com/preseznik/GRID2VR/releases/download/v0.2.0/GRID2VR-0.2.0-Setup.exe) · [Portable ZIP](https://github.com/preseznik/GRID2VR/releases/download/v0.2.0/GRID2VR-0.2.0.zip) · [SHA-256 checksums](https://github.com/preseznik/GRID2VR/releases/download/v0.2.0/SHA256SUMS.txt) |
| Experimental | [0.2.42 Experimental](https://github.com/preseznik/GRID2VR/releases/tag/v0.2.42) | [Installer](https://github.com/preseznik/GRID2VR/releases/download/v0.2.42/GRID2VR-0.2.42-Setup.exe) · [Portable ZIP](https://github.com/preseznik/GRID2VR/releases/download/v0.2.42/GRID2VR-0.2.42.zip) · [SHA-256 checksums](https://github.com/preseznik/GRID2VR/releases/download/v0.2.42/SHA256SUMS.txt) |

GitHub's **Latest** link selects Stable. **0.2.42 Experimental** moves the seat and the HUD with your wheel's hat switch while the seat and HUD panel is open. If VR closes during startup, find the last OpenXR step in `openxr-session.log` under **System → Diagnostics**. This release also includes your own key or button for opening that panel, race opponents with their own names, sessions that end promptly when the PC is busy, the new launcher window, a race that waits while you adjust your seat, VR HUD placement from the cockpit, a wheel in the car that can turn as far as yours, improved SteamVR detection, automatic cleanup of older sessions and verified downloads, the launcher update fix, a collapsible **In-app Download** section in CUSTOM tracks, Spillway Nine with Forward, Reverse and Snow Loop layouts, **Install all layouts** in CUSTOM tracks, Ljubljana City Circuit as a custom track installed from its track pack, stronger Xbox controller rumble with engine and braking that keeps D-BOX rigs moving, VR that starts with SteamVR 2.19, steady menus and loading screens in the headset, night headlights that stay ahead of the car with Faster stereo, Misty Loch as a custom track with Evening and Morning Fog conditions, high quality custom track assets, Look Back from the rear camera in VR, wheel controls that survive Windows re-registering your wheel, an optional rear-view mirror in VR, fewer missing trackside objects, faster launches, a working cockpit exposure limit with cockpit depth precision, full frame rate when the game window loses focus, the Nordschleife as a custom track (from your own Assetto Corsa), and earlier Experimental features. See [all releases](https://github.com/preseznik/GRID2VR/releases) for earlier versions.

1. Download the installer for your chosen channel above.
2. Close GRID 2 and the GRID2VR launcher, then run the installer. Select your existing GRID 2 game folder.
3. Open **GRID2VR** using its shortcut. Let the first-time preparation finish.
4. Connect your headset and select the matching VR runtime in the launcher. For direct VDXR, keep SteamVR closed.
5. Choose **Normal** to use the game's menus, **Online** to race online from them, or **Practice / Race** to pick a car and track in the launcher. Click **Launch VR**.

Supported installed DLC appears in the Practice / Race car and track lists. Stable 0.2.0 includes cockpit views and per-car seat adjustment for the **25 supported DLC cars**, introduced in Experimental 0.1.9. Enable **VR cockpit** to start VR Practice / Race in cockpit view, and adjust each car under **Controls → Seat**. Cockpit preparation requires supported, unchanged DLC sources; if preparation fails, original cameras are retained. The game's DLC ownership requirements still apply. These implemented views do not imply completed headset validation: DLC startup, cockpit placement and per-car headset checks remain pending.

## The new launcher window

From 0.2.39 Experimental, GRID2VR opens a new launcher window. **Drive**, **Graphics**, **Cockpit**, **Controls**, **Career** and **System** are pages on the left. Your car, the headset connection, your last VR session and the launch buttons stay in view on the right. Settings, seats, bindings and careers are the same ones as before.

The new window replaces the earlier one, including its **Modern interface** switch. If your graphics driver stops the window from opening, open GRID2VR again: it then draws the window without the graphics card.

The rest of this page uses the names in 0.2.38 and earlier. In the new window, look here:

| 0.2.38 and earlier | New window |
| --- | --- |
| **Simple / Advanced** beside **?** | **Advanced**, at the lower left |
| **Controls → Seat** | **Cockpit**, under **Seat position** |
| **Graphics → Cockpit textures** | **Cockpit**, under **Cockpit view** |
| **Graphics**: HUD settings | **Cockpit**, under **HUD in VR** |
| **Settings → VR compatibility**, FPS/GPU display | **System → VR** |
| **Settings → Log history** | **System → Diagnostics** |
| **Help / About** | **Help and about**, and **System → Updates** |

0.2.39 Experimental also adds:

- **Tab** in the cockpit opens the seat panel and pauses the race. The arrow keys, a controller's D-pad or, from 0.2.42, your wheel's hat switch move the seat. In VR, **H** switches the panel to the HUD's position and size. Online races don't have the panel. From 0.2.41, you can choose another key, or a button on a controller, wheel or button box, in **Cockpit → Seat position** or **Controls → Driving**.
- **Cockpit → Steering wheel** turns the wheel in the car as far as your own, 180–2520°. In **Normal** the driver’s hands stop it at 90° each way unless you choose **Hide entire driver**.

## While playing

**Simple / Advanced** beside **?** switches between quick setup and the full options without changing your choices. **Quality preset** mirrors the game's five DX11 quality presets; Advanced exposes individual quality controls. **Potato / Low-End** selects Ultra Low quality, VR MSAA Off and 70% VR render scale. Save settings or launch to keep it. These additions are not yet in the published downloads above and still need game/headset acceptance.

Launcher graphics preferences are applied on every launch. Changes made in the game's graphics menu last only for that session; the original live game settings are restored afterward. Use the launcher to keep your desired quality. Intel-only graphics extensions remain Off pending capability detection; native Automatic hardware detection is not mirrored as a fixed preset.

The unpublished **0.2.10 Experimental VR HUD camera candidate** fixes the race HUD appearing out of view and doubled at render sizes where GRID 2's HUD camera rounds slightly differently (tester-confirmed in the headset), and keeps the 0.2.9 nearby-opponent detail. The 0.2.9 candidate keeps the 0.2.7 loading fix (the updater's complete eleven-method interface) and the 0.2.8 motion refresh. It stops nearby floors from being skipped when VR permission flags change on another thread between the floor's two reads, and limits eye-pair suppression to the rendering thread. Stop and owner changes still refuse. The tester confirmed nearby opponents keep their detail alongside and behind in the headset. It keeps one guarded real attachment attempt; if both expected pointers commit, eligible nearby opponents can retain their best loaded LOD alongside and behind the player. **It can change native LOD state** and is not diagnostic-only. All 33 body guards, LOD lifetime/caller and full peer-stack checks remain required. Refusal or lost ownership disables the session rather than retrying attachment; restoration is separately bounded. Broader performance and track coverage still need testing. Do not retest 0.2.6. Launcher status and error messages are now read-only selectable text: use mouse selection, Ctrl+A/C or native right-click copy. Retain the newest logs through Open logs. Mouse-wheel scrolling over settings does not change sliders, numbers or closed dropdowns; click, drag, type or use keyboard arrows to edit them.

- **F10** recenters your view. Change it or bind a controller/wheel button under **Controls → VR**.
- With **VR cockpit** enabled, supported calibrated cars (including the 25 supported DLC cars) start VR Practice / Race in cockpit view. Adjust their seating position under **Controls → Seat**.
- Adjust resolution, MSAA and the HUD under **Graphics**. The FPS/GPU display is under **Advanced**.
- **VR render scale** uses the connected headset's OpenXR recommended per-eye resolution as 100%. Lower values trade detail for performance; higher values render more pixels. Headset output stays at the recommended size automatically. The launcher shows both dimensions and refreshes the recommendation at each VR launch. Old 720p-based VR scales start at 100% under this new control; desktop resolution is preserved.
- Finish with **Quit** in the game so the launcher can restore its temporary changes. After an interrupted session, use **Restore original files** before launching again.

## Updates and help

For the optional cockpit artwork, open **Graphics → Cockpit textures → New cockpit textures**. The launcher downloads, verifies and installs its compatible pack automatically, with download progress and cancellation. Save settings or launch to use it. **Old cockpit textures** switches back to the original artwork. The pack works in desktop and VR; no separate download or commands are needed. Its per-car headset visual checks are still pending.

Stable 0.2.0 also publishes its compatible [cockpit texture pack](https://github.com/preseznik/GRID2VR/releases/download/v0.2.0/GRID2VR-CockpitTextures-0.2.0-preview.2.zip) alongside the installer, portable ZIP and checksums. Prefer the launcher's automatic pack installation; use the pack matched to your release. Cockpit artwork is optional and separate from DLC cockpit camera and seat support.

Use **Help / About** to check for updates and read the instructions. Enable **Include experimental releases** to receive Experimental updates; Stable remains available through **Return to stable…** in Experimental builds or the Stable download above. Updates preserve your settings and careers.

**An OpenXR add-on stops VR from starting:** GRID 2 is a 32-bit game, and an add-on layer such as ReShade or OpenXR OBS Mirror that has no working 32-bit library can stop every OpenXR app in it from starting. In the current development build, **Launch VR** names the layer and offers **Disable and retry** when its installed registration provides its own disable switch. Review which features will be unavailable before accepting. The layer is disabled only for GRID2VR; other applications keep their settings. **Remember for this GRID2VR installation** is optional and is saved only after the retry succeeds. To undo it, use **Settings → VR compatibility → Manage layer bypasses… → Re-enable selected**. A changed layer registration needs approval again. This is not yet in the published downloads above and still needs testing by an affected player.

Having trouble? [Report an issue](https://github.com/preseznik/GRID2VR/issues) with your headset/runtime, what happened, and the latest session logs from **Open logs**.

GRID2VR requires your own copy of GRID 2. No game files or saves are included.

## Building and publishing

Run `tools/Package.ps1` with the new release's `-Version` and `-Channel Stable` or `-Channel Experimental`. Packaging builds the native renderer, XR runtime probe and controller-input DLL from the current source in `build/release-native` (Release, XR session/probe and nearby-opponent LOD on). The renderer embeds its source commit, and packaging refuses a renderer whose commit differs, so every committed fix ships. An uncommitted tree packages as `<commit>-dirty` for local testing and cannot be published; `-Publish` requires committed source.

Packaging requires the exact cockpit ZIP named by `tools/data/cockpit-texture-pack.json`, normally in `artifacts/cockpit-packs/all-cars`; use `-TexturePack` to supply another local path. Missing or changed artwork, or a native renderer built for another pack, stops packaging before the launcher build.

To package a specific renderer instead (for example a diagnostic test build), pass `-NativeBinary` with its exact `-NativeSha256`. The manifest records it as pinned. Publishing a pinned renderer also requires `-AllowPinnedNative`.

Nearby-opponent LOD (`GRID2VR_OPPONENT_LOD_CONTROLLED_ACTIVATION`) defaults On, and packaging refuses a renderer without it. The write-free diagnostic uses `-DGRID2VR_OPPONENT_LOD_SINGLE_ATTEMPT_DIAGNOSTIC=ON` with `-DGRID2VR_OPPONENT_LOD_CONTROLLED_ACTIVATION=OFF`; it is for local tests only. Do not publish test candidates automatically.

The package folder contains the installer, portable ZIP, matching cockpit ZIP, checksums and `release-assets.json`. The launcher embeds that pack's catalog and downloads from **its own build's GitHub release tag**. Every release carries its compatible pack, including when the artwork is unchanged. Older releases and download URLs stay intact.

Append `-Publish` to the package command to publish, or run `tools/Publish-Release.ps1 -PackageDirectory <package-folder>` afterward. The source commit must already be on GitHub. Publication uploads all four assets to a draft and verifies their sizes and SHA-256 hashes before making it public. Failed uploads leave the draft for a retry; published releases and conflicting assets are never overwritten. Experimental releases do not replace Stable Latest. Use `-Check` with `Publish-Release.ps1` for local validation without contacting GitHub.
