# NOVR Interactive 0.5.0.13 · Nuclear Option 0.35

An experimental OpenXR VR mod for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/) featuring virtual HOTAS flight controls, articulated pilot hands, native VR menus, customizable cockpit and wrist HUD widgets, and configurable Steam Frame / Quest Touch controller bindings.

**Disclaimer:**

> This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright (c) 2026 Shockfront Studios Pty Ltd. All rights reserved. Nuclear Option and Shockfront Studios are trademarks or registered trademarks of Shockfront Studios Pty Ltd. Original mod content and all other trademarks belong to their respective owners.

**A note from the maintainer:**

> Most of my contributions are AI-assisted. I’m not an experienced developer; I’m focused on creating a passable VR implementation while learning. This is an unofficial experiment intended as a stopgap, and I’m looking forward to the forthcoming official implementation from Shockfront. I’m doing my best to respect the game’s design and preserve the character of its excellent vanilla and modded aircraft.

---

## Compatibility

This build targets Nuclear Option **0.35**. The Windows x64 build uses OpenXR and defaults to D3D11 under Proton. Vulkan is experimental on Proton. A separate [native Linux preview](docs/LINUX_PREVIEW.md) uses Vulkan and LinuxXR. Native SteamVR startup and controller rendering reached the menu on Steam Frame. Both Vulkan paths also passed simulated stereo checks. Flight timing, multiplayer and in-headset alignment need validation.

The default VR HUD uses the game's LegacyCanvas and restores the previous choice on exit. To try the 0.35 physical HUD, select Physical 3D in the game and launch with `NOVR_PHYSICAL_HUD=1`. Verify both eyes on the ground first. Removing the launch option restores the default behavior.

### Changes in 0.5.0.13

- Some OpenXR runtimes provide a mesh that tells Unity which parts of each eye are visible. In 0.35 the game can turn black in flight when Unity tries to use a missing shader pass for that mesh. NOVR now uses the available fullscreen pass for affected views. The game still controls exposure and color grading.
- On Windows and Proton with Direct3D 11, NOVR can recover a desktop window stuck on the splash screen. If Unity’s mirror shader is unavailable and the runtime provides no native copy, NOVR copies the existing left eye to the monitor. Set `NOVR_DESKTOP_MIRROR=0` to disable this fallback or `1` to force the copy in multipass VR.
- The legacy helmet readouts now use **HMD Bearing Angle** to determine when they appear as you look away from the forward HUD. The HUD settings page also includes **HMD Dock Angle** and **HUD Time**.

Thanks to [Finnwolf88 for PR #8](https://github.com/SilentHeron/novr-interactive/pull/8), including the Unity 6 compatibility investigation, identification of the missing shader pass, and helmet display and settings fixes. This build adapts those changes to the existing 0.35 camera and HUD systems.

### Changes in 0.5.0.12

- **Half-rate screens** now starts on for new installs and upgrades, including 0.5.0.11. This reduces the work of drawing the cockpit video feed when you select a target. HUD markers and head tracking still update every frame.
- If you prefer both instruments to refresh every frame, turn off **View → Display → Performance → Half-rate screens** after updating. NOVR remembers that choice.

### Changes in 0.5.0.11

- On ground starts the VR pitch ladder, heading tape and individual instruments come online with the aircraft’s startup sequence. Air starts and aircraft without a startup sequence keep immediate HUD access.
- The loadout dropdown accepts a trigger click that drifts within the same weapon row. Dragging to another row still scrolls. Mouse aiming and clicks now use the VR UI camera’s pixel coordinates.
- Turning your head moves the aircraft’s visor instruments into view using the game’s docking angles. The weapons and countermeasures readouts also follow your head when the aircraft has no physical HUD definitions. The optional weapons panel keeps its saved position.
- On the Hammerhead only, the gloves, stick and throttle appear as open wireframes in the game’s HUD primary color. They stay visible over the hull. The drone camera vignette and optional sleeves are hidden.
- The damage effect follows the current stereo view through rapid rotation. The empty kill-feed background and map-sized missile alert background are hidden. Chat, HQ messages and individual threat rows keep their own contrast.

### Changes in 0.5.0.10

- Windows x64 gains opt-in NVIDIA D3D11 variable-rate shading for Nuclear Option 0.35. Open **View → Display → Performance → Foveated rendering** and enable **Eye tracking**. This selects Balanced if strength was Off. Look for **Eye tracking active in both eyes** in flight. Unsupported or stale gaze uses a wider fixed center and recovers automatically.
- **Clouds · solo** optionally reduces peripheral shading during the volumetric cloud raymarch in single-player. **Measure GPU cost** shows left and right world timings, shader calls and a separate frame time. See the [Windows setup and test guide](docs/PC_FOVEATION.md).
- The Layout page opens without entering edit mode. Saved choices and the active tab are easier to identify. Panel hints explain when an aircraft display or global setting controls visibility.
- To use a gamepad or HOTAS while in VR, press **F7** outside layout editing, or turn off **View → Quick view → Motion controls**. Your game bindings, VR views and gaze rendering continue to work independently.

### Changes in 0.5.0.9

- Fixed foveated rendering is available under **Display → Performance → Foveated rendering** on supported Vulkan setups. Choose a strength and clear center size. Look for **Active in both eyes** while flying. See the [test guide](docs/LINUX_PREVIEW.md) for Proton startup requirements and same-player measurements.
- The native player loads SteamVR controller models and shows the pointer as tracking starts. The LinuxXR provider submits the same pose used for rendering.
- Added native Steam Frame bindings, interaction profile detection and a seated setup prompt. The native session can recover from a stopped display. Proton retains the Windows OpenXR restart path.
- Improved grip transitions, elbow placement, stick tracking fault handling, menu focus, map pointing and HUD restoration after leaving the cockpit.
- Added optional physical HUD rendering and shader warmup. Optional performance trials include half-rate cockpit screens, single-player cloud scaling and reuse of matching stereo shadow maps. The native player can also test single-pass stereo.
- Both builds record cockpit frame times and report whether the requested rendering changes were active. The [Linux guide](docs/LINUX_PREVIEW.md) covers the full-rate gaze baseline and gaze-driven Vulkan shading.

### Changes in 0.5.0.8

- Added a separate Linux loader, session focus handling, controller poses and Touch bindings. Keep the Windows installer and patcher in the Windows build.
- Added optional cockpit frame timing and a [comparison tool](tools/compare_cockpit.py). Use matched render sizes, refresh rates and missions on both builds.
- Added optional gaze-driven Vulkan shading on Linux. Both baselines keep it off. See the [native test guide](docs/LINUX_PREVIEW.md) for tracking requirements and coverage checks.

### Changes in 0.5.0.7

- Open **View → Controls → Bindings** or **Settings → Controls → Visual VR Controller Bindings**. With the Touch profile active, pick **Classic** or **Compact**, review all changed buttons and select Apply. **Undo last change** restores the previous bindings for that profile during this session. Confirming a preset replaces custom assignments in the Touch bank. Frame settings, control response and aircraft layouts stay in place.
- Fresh Touch profiles use Classic. An existing profile without a map cancel button appears as **Custom**. To keep all your other bindings, assign just **Menu, map & view → Map target cancel**. Leaving it unassigned keeps the native TGT controls available.
- The flight stick hand's secondary button goes back one page in View. Unavailable buttons and conflicting actions are marked in the binding editor. Check them after changing handedness or connecting different controllers.
- To change the pointing hand, pull the other trigger once. Pull again to select. On the full map, the pointer stick zooms and the other stick pans. Gripping no longer moves the laser to the opposite hand. Return the sticks to center after a hand change.

### Changes in 0.5.0.6

- Looking down or turning toward a shoulder no longer hides that sleeve. The shoulder fabric extends toward the seat back. The glove, shoulder anchor and cockpit controls stay in place.
- Sleeves keep their width as you reach. The FS-20 sleeves now stay fully visible up to about 69 cm from shoulder to wrist. Try looking at both hands at idle and full throttle, then letting your hands rest beside you.
- Very close headset contact, collapsed elbows, excessive reach and tracking loss can still hide a sleeve. Your saved **Show sleeves** preference carries over.

### Changes in 0.5.0.5

- The cockpit map has no touch buttons. The A-19, C-75, SFB-81, EW-25 and KR-67 use the space freed up by the buttons for their default map placement. Saved layouts stay put.
- With VR motion controls enabled, moving the desktop mouse no longer steers the aircraft or leaves a joystick line over the reticle. Mouse input still works in menus and on the tactical map. Turning motion controls off restores the game's mouse flight behavior.
- Small roll corrections are about 18% gentler near center. Half roll command is 9% gentler. Pitch, yaw, visible stick travel and both roll stops are unchanged. This applies to wrist tilt and hand movement. In the BepInEx config, **Motion Controls → Roll Center Sensitivity** defaults to `0.82`. Set it to `1` for the previous response.

### Changes in 0.5.0.4

- The formation screen starts outside the desktop view with its spacing and filter controls still active. The VR display now hides the closed screen at startup, even when the game never sends a close event. The formation selector itself stays active.

### Changes in 0.5.0.3

- **Hand movement assist** is on by default. While gripping the stick, move forward or back for pitch and left or right for roll. At the default 15° wrist limit, 6 cm of movement gives full command on either axis. The first 4 mm are ignored. A natural wrist arc counts once, so you can mix the two motions. Release and grab again to set a new neutral. Switch the assist off under **View → Controls → Stick** for wrist-only input.
- The look cue and single-target tap use the same head direction and live contact markers, even if the game temporarily hides its weapon designator. **View → HUD & aim → Targeting** shows the active Select binding. To test on allied units in Free Flight, enable **Cue friendly units** there. It starts off. The game's own filters and gear-dependent marker visibility still apply.
- Map panels that receive the game's close event now hide their backgrounds in VR.
- Automatic HUD changes no longer post a mode message. The game still owns kill reports, other notifications and manual HUD messages. NOVR skips the HUD rebuild during shutdown.

### Changes in 0.5.0.2

- The startup and overlay cameras now use the 0.35 cockpit renderer to draw the interface in both eyes. The menu aligns to the first tracked headset heading when OpenXR gains focus.
- For a Proton window stuck on the loading image, set `NOVR_DESKTOP_MIRROR=1` before launch. In multipass VR this copies a centered crop of the left eye to the monitor. See the 0.5.0.13 notes above for automatic detection.

### Changes in 0.5.0.1

- Both gloves now follow a moving grip during the initial grasp. Fingers part slightly on the way around the grip. Pinching a panel corner uses the midpoint of the thumb and index finger.
- The look cue shares the target markers’ depth. Test it in each eye with zoom on and off. Only the primary target drives the off-screen arrow.
- Throttle stops and the MIL detent require a deliberate movement away before they can repeat. Disabled buttons no longer confirm a press. Pressed buttons retain their touch area.
- The moving menu filters small tracking movements and stays put during a drag. An empty kill feed sleeps until a new message arrives.
- New panel layouts use an average of settled tracking samples. Existing saved slots retain their positions. Try a fresh slot to see the new defaults.

### Flight controls

- Grab the stick in a comfortable neutral position. A wrist tilt of **15°** each way gives full pitch or roll by default. The visible grip follows combined hand movement and tilt up to the stop, including diagonals. The default 6% center deadzone and response curve apply only to the aircraft command. Adjust **View → Controls → Stick → Stick sensitivity** from 5° to 60°. Larger angles above about 22° also increase the hand travel needed for full input.
- On first load, older profiles with longer throws start at 15°. Existing shorter throws are retained. The new settings are **Wrist Tilt Limit** and **Wrist Tilt Deadzone**. The old keys and independent yaw choices are preserved.
- Gloves start on and IK sleeves start off for new profiles. Enable the arms under **View → Hands → Show sleeves**. Finger curl uses controller pressure and touch. Optical finger tracking is unnecessary.
- The throttle has no floating number, tick marks, MIL label or slider. Read thrust from cockpit instruments and feel the military-power detent on supported jets.
- The cockpit map follows your aircraft. Use layout editing to move it. Open the full tactical map to pan, zoom, select contacts and give orders.

### Key Features

- **Virtual HOTAS & Pilot Hands:** Grab and fly with a virtual FS-20 stick across fixed-wing aircraft and a native collective lever in helicopters, paired with faction-matched pilot gloves, military-power throttle detents, and haptic reach/limit cues. Prefer hardware controls? Toggle virtual motion controls off (**F7**) to fly with a physical HOTAS or gamepad while keeping full VR HUD and menu support.
- **Native VR Menus & Walkaround:** World-space main menu, single-player mission browser, multiplayer lobby browser, and Workshop browser with 3D controller models and live context-sensitive button callouts. At aircraft selection, teleport around your aircraft on the tarmac before takeoff.
- **View Menu & Hand-Following Quick Wheel:** Open the in-cockpit **View** menu (seat-anchored or attached to your controller) or click a free thumbstick for a quick radial wheel covering weapons, flight assist, external orbit view, map, and guarded 1.2-second hold-to-eject.
- **In-Headset Controller Binding Editor:** Customize bindings per controller profile (**Steam Frame** and **Quest / Touch**) with a live 3D/2D visual controller diagram, conflict resolution with undo, single-button **Fire selected weapon**, and bindable stereo-aligned **VR Zoom view**.
- **Cockpit panels.** Map and Kill feed are on by default. Weapons is optional and keeps the native upper-right box together, including power and countermeasures. The aircraft HUD shows the weapon and countermeasure information while the box is hidden. The game's own Hidden setting takes precedence.
- **Quick view.** Recenter, edit the layout, change instrument brightness or switch gloves, sleeves and motion controls directly on the first screen. The left column switches sections. Tabs switch related pages without adding Back steps.
- Head clearance, image filters, HUD placement and per-aircraft layouts remain available. The C-75 uses the pilot-side stick and leaves the other seat's control in place.

## Install or update

Close Nuclear Option and back up the game folder and settings. To keep the Steam installation vanilla, use a separate copy of the 0.35 Windows x64 game. On first launch NOVR may install its OpenXR files and restart the game once.

Choose one method from the [v0.5.0.13 release](https://github.com/SilentHeron/novr-interactive/releases/tag/v0.5.0.13).

- **Windows x64** — Run `NOVR.Installer-Win.exe` and select the game folder that contains `NuclearOption.exe`.
- **Linux with Proton** — Run `chmod +x NOVR.Installer-Linux` and then `./NOVR.Installer-Linux`. Select the Windows game installation. The [native Linux preview](docs/LINUX_PREVIEW.md) has separate setup instructions.
- **Manual installation with BepInEx 5 x64** — Download `NOVR-Interactive-0.5.0.13.zip` and verify it against `NOVR-Interactive-0.5.0.13.zip.sha256`. Move earlier NOVR plugin and patcher folders outside the game directory. Keep `BepInEx/config`. Copy the ZIP’s `plugins` and `patchers` folders into the game’s `BepInEx` folder.

1. Confirm that `BepInEx/plugins/NOVR/NOVR.dll` and `BepInEx/patchers/NOVR/NOVR.Patcher.dll` exist after installation.
2. Start the PC OpenXR runtime with the headset connected. Launch the test copy using `-force-d3d11`. For Windows BepInEx under Proton use `WINEDLLOVERRIDES="winhttp=n,b"` in the test process environment. Keep the default game launch options unchanged.
3. Check the BepInEx log for failed patches, then try a parked FS-20 in single player. Verify instrument startup when advancing the throttle, a comfortable full stick sweep, gaze selection, map transitions and recentering. Check the aiming cue in both eyes before relying on it.
4. Use `-novr-flat` for a diagnostic desktop session. To restore a fully unmodified game, discard the test copy or restore its pre-install backup. Disabling VR alone leaves loader files installed.

## Default Controls

#### Quest / Touch layouts

The following buttons assume the stick is in your right hand. With a left-handed stick, swap A with X, B with Y and left trigger with right trigger. The Menu button stays on the physical left.

| Action | Classic | Compact |
|---|---|---|
| Fire while holding the stick | Trigger fires guns, A releases ordnance | Trigger fires the selected weapon. Select guns before strafing. |
| Open the map | B with the stick hand free | A with the stick held or free |
| Close the map | B | A |
| Undo latest target or hold to clear | B while flying, Y on full map | B while flying or on full map |
| Give an order | Pointer grip or pointer primary | Pointer grip only |

Both presets keep trigger braking, X countermeasures, Y weapon cycling and both thumbstick clicks. A latched grip counts as held. Opening the full map releases the handles. Grip them again after returning. The cockpit minimap stays passive.

**On the full map**, use the TGT panel to toggle one contact or clear the list. The shortcut requires combat controls, a local aircraft and weapon targets. It pauses while commandable friendly units are selected. To give an order, select a commandable friendly unit, point at the destination and squeeze the pointer grip. Hold the opposite grip to append a waypoint.

#### Frame and Classic reference

Defaults assume **right-handed flight stick** (throttle/collective on left). Enabling **Left-handed mode** swaps role-based stick/throttle bindings automatically while keeping the View menu shortcut on the physical left controller. Customize any action in-game under **View → Controls → Bindings** or **Settings → Controls → Visual VR Controller Bindings**.

| Action | Steam Frame | Quest / Touch Classic | Context |
| --- | --- | --- | --- |
| **Guns** | Right trigger | Right trigger | Stick held |
| **Selected weapon release** | A | A | Stick held |
| **Select target in cue** *(hold: group)* | Right thumbstick click | Right thumbstick click | Stick held |
| **Unselect latest target** *(hold: clear all)* | B | B | Stick held |
| **Next weapon** | Y | Y | Frame: stick held; Touch: throttle held |
| **Deploy countermeasures** | Left D-pad down | X | Throttle held |
| **Next countermeasure type** | Left D-pad right | Left thumbstick click | Throttle held |
| **Wheel / air brake** | Left trigger | Left trigger | Throttle held |
| **Nozzle tilt / wing sweep / pusher fans** | Left thumbstick up/down | Left thumbstick up/down | Throttle or collective held |
| **Map / respawn** | B | B | Stick hand free, or spectating |
| **Map target cancel** | Optional | Y | Full map with targets, tap latest or hold to clear |
| **Outside view** | Quick wheel → `OUTSIDE VIEW` | Quick wheel → `OUTSIDE VIEW` | In cockpit, free hand |
| **Back to cockpit** | B *(or quick wheel)* | B *(or quick wheel)* | Outside view |
| **VR View menu** | Left View | Left Menu *(or wheel → `VR MENU`)* | Any grip state (free hand for wheel) |
| **Quick wheel** | Either thumbstick click | Either thumbstick click | That hand free |
| **Reopen layout menu** | Either thumbstick click | Either thumbstick click | Edit layout active |

### Keyboard Shortcuts

| Key | Function |
| --- | --- |
| **F7** | Toggle virtual motion flight controls on/off |
| **F8** | Start 3-second virtual stick/throttle handle placement |
| **F9** | Open/close **View** menu in cockpit (or toggle map outside cockpit) |
| **F11** | Retry OpenXR startup / restart into VR from flat mode |

---

## Gameplay & Feature Guide

### Virtual Flight Controls, Targeting & Zoom

- **Grabbing Handles:** A white outline highlights virtual handles within grab range (15 cm default). Squeeze **Grip** to hold, or switch stick/throttle independently between **Hold** and **Toggle** grip modes under **View → Controls**.
- **Auxiliary Controls:** Push the throttle thumbstick forward to extend swept wings or aft to sweep them back. For persistent manual Ibis pusher-fan pitch, turn Flight Assist off (enabling Flight Assist restores automatic control).
- **Weapons & Gaze Targeting:** Cycling acts on button release; guns, weapon release, countermeasures, and brakes act while held. To fire guns and ordnance with a single trigger, bind **Fire selected weapon** under **View → Controls → Bindings → Weapons & targets** and leave Guns and Weapon release unassigned. The look-direction cue defaults to Nuclear Option's diamond reticle (with circle, dot, crosshair, and bracket options under **View → HUD & aim → Look cue**) and supports game-ranked, Nearest, Units-first, or Aircraft-first prioritization.
- **Physical HOTAS & VR Zoom:** Turn **View → Quick view → Motion controls** off to fly with physical peripherals while keeping VR HUD widgets. Native **Zoom View**, **Zoom on Boresight**, and the bindable VR **Zoom view** action (**View → Controls → Bindings → Menu, map & view**, magnification under **VR View → Zoom Magnification**, capped at 2.5× to match vanilla's 20° cockpit zoom) preserve stereo convergence and HUD alignment.

### Quick Wheel, Views, Map & Menus

- **Quick Wheel:** Click a free hand's thumbstick, deflect to highlight, and return to center to activate (click again to cancel; pull trigger in flight to flip between Options and Weapons pages). **EJECT** requires a centered 1.2-second thumbstick-click hold (also available after surviving a crash in a detached cockpit to unlock respawn).
- **Outside View & Spectating:** Choose **OUTSIDE VIEW** on the quick wheel to orbit your aircraft while continuing to fly (left stick pitches/rolls, right stick orbits camera, grip + right stick adjusts distance, bound fire buttons stay active, **B** returns to cockpit). When spectating, right stick orbits, left stick adjusts distance, or choose **FREE CAMERA** on the wheel to fly the camera freely (hold grip for 10× speed).
- **3D Controller Hints & Aircraft Walkaround:** VR menus, aircraft selection, and the full-screen map display your tracked controller model; raise a controller toward your view to reveal 3D callout lines for the current screen. During aircraft selection, push your off-hand thumbstick forward to aim a teleport arc around the airframe, pull back to summon the menu to your spot, and flick the left stick to snap-turn.
- On the full-screen tactical map, point to select and use the two sticks for pan and zoom. In flight the minimap stays centered on your aircraft. Normal flight and gaze bindings remain active.

### Cockpit Layout & Wrist Widgets

- **New layouts.** Stock aircraft use the pilot viewpoint and a preset for their instrument panel. The map sits below the instrument stack. On the Q-4D and the other camera-only definition, look at your left wrist for the map and right wrist for the feed. If controllers are unavailable at initial placement the readouts sit low in front of the viewpoint. Unknown aircraft use generic offsets. Validate clearance at your preferred seat height.
- **Existing pilots.** Saved slots keep their panel positions and visibility. To try the new defaults without moving your handles or seat, use **View → Edit layout**, click either thumbstick, choose **Apply panel preset**, then **Continue moving**. Use **Save** or **Cancel** to finish. Three slots per aircraft are available under **Cockpit → Profiles**.
- **Appearance.** Use **View → Cockpit → Panels** to choose Map, Weapons or Kill feed and toggle **Visible**. The optional combined Weapons panel needs the game's corner display setting. The kill feed has a separate text-size slider. Empty feeds have no placeholder in flight.
- **Editing.** Grip a panel or control handle to move it. Tilt to change pitch and yaw. Grip opposite corners to resize. Click either thumbstick to return to the layout controls.
- **Wrist Widgets:** While editing layout, drag any widget onto your opposite wrist until the white outline and **Release to attach** prompt appear. Wrist-mounted widgets wake automatically when glanced at and hide when looking away.
- **Head Clearance:** Cuts eligible cockpit seat geometry within a configurable 5–40 cm radius (25 cm default) around your head so leaning back never clips into the headrest.

### VR performance

**Half-rate screens** is on by default. The cockpit tactical screen and target camera take turns updating on alternate VR frames. Head tracking and HUD markers update every frame. The expanded map keeps its normal refresh rate.

On the first VR launch after upgrading from 0.5.0.11 or earlier, NOVR enables half-rate screens once, even if you previously turned them off. For smoother instrument video, turn off **View → Display → Performance → Half-rate screens**. NOVR remembers your choice on subsequent launches.

**View → Display → Performance → Target camera** has settings for the camera behind the targeting and landing screens. Lower its **Resolution** or **Update rate** if frames drop while a target is selected. Turn **Target camera** off to skip it completely: its screens stay blank in VR, readouts included, but selecting and locking targets still works.

The game handles volumetric clouds and both eye shadow passes. The tracked camera inherits the base camera's cloud marker.

### Startup Recovery

If your headset or OpenXR runtime is not ready at launch, NOVR displays a status notice on the desktop window and retries three times during the first minute. Press **F11** at any time to retry OpenXR initialization without restarting, or click **Restart without VR**. If Nuclear Option updates ahead of the targeted game build, **View → Display → Performance** reports any skipped optional patches while keeping core VR functionality running.

## Build from source

With the .NET 10 SDK, point `NUCLEAR_OPTION_GAME_DIR` at a test directory containing the 0.35 Windows `NuclearOption_Data/Managed` libraries and `BepInEx/core`. The repository also uses SDK 8 for portable tests.

```sh
dotnet build NOVR.Build/NOVR.Build.csproj -c Release -p:DeployToGame=false
python3 tools/verify.py portable
python3 tools/verify.py contracts --plugin "$PWD/build-output/plugins/NOVR.dll" --managed "$NUCLEAR_OPTION_GAME_DIR/NuclearOption_Data/Managed"
```

To include Windows foveation, build `native/foveation/build.sh` first and add `-p:IncludeFixedFoveationNative=true` to the build command. The ZIP goes to `dist/`. Deployment stays disabled. Assembly checks verify bindings and reviewed game methods without executing the game.

## Credits and License

Maintained by **SilentHeron**. Forked from [NOVR](https://github.com/InfernoSuperNova/novr) by InfernoSuperNova (DeltaWing), based on [UUVR](https://github.com/Raicuparta/uuvr) by Raicuparta. Independent of the original projects and game developer.

Copyright (C) 2026 InfernoSuperNova (DeltaWing). Original UUVR / Rai Pal notice: Copyright (C) 2024 Raicuparta. Mod source code is licensed under [GPL-3.0-or-later](LICENSE), without warranty. Controller diagram artwork is licensed separately from mod code; Valve Steam Frame diagrams are CC BY-NC-SA 4.0. See [Third-party notices](docs/THIRD_PARTY_NOTICES.md).
