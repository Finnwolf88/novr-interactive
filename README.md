# NOVR Interactive

An experimental OpenXR VR mod for [Nuclear Option](https://store.steampowered.com/app/2168680/Nuclear_Option/) featuring virtual HOTAS flight controls, articulated pilot hands, native VR menus, customizable cockpit and wrist HUD widgets, and configurable Steam Frame / Quest Touch controller bindings.

**Disclaimer:**

> This project is an unofficial community modification and is not affiliated with, sponsored by, or endorsed by Shockfront Studios Pty Ltd. Original Nuclear Option assets, vehicle designs, audio, and code are Copyright (c) 2026 Shockfront Studios Pty Ltd. All rights reserved. Nuclear Option and Shockfront Studios are trademarks or registered trademarks of Shockfront Studios Pty Ltd. Original mod content and all other trademarks belong to their respective owners.

**A note from the maintainer:**

> Most of my contributions are AI-assisted. I’m not an experienced developer; I’m focused on creating a passable VR implementation while learning. This is an unofficial experiment intended as a stopgap, and I’m looking forward to the forthcoming official implementation from Shockfront. I’m doing my best to respect the game’s design and preserve the character of its excellent vanilla and modded aircraft.

---

## Overview

- **Latest release:** **0.4.9.0** — [Release notes](docs/RELEASE_0.4.9.0.md)
- **Game version:** Targets Nuclear Option **0.35** (Unity 6). Use 0.4.9.0 for 0.34.x.
- **VR runtime:** PC VR via **OpenXR** on DirectX 11 (Windows native and Linux via Proton/DXVK)
- **Tested headsets & controllers:** Valve Steam Frame, Meta Quest 3 (via SteamVR / Steam Link), Valve Index, HP Reverb G2, and standard OpenXR Touch motion controllers

### Key Features

- **Virtual HOTAS & Pilot Hands:** Grab and fly with a virtual FS-20 stick across fixed-wing aircraft and a native collective lever in helicopters, paired with faction-matched pilot gloves, military-power throttle detents, and haptic reach/limit cues. Prefer hardware controls? Toggle virtual motion controls off (**F7**) to fly with a physical HOTAS or gamepad while keeping full VR HUD and menu support.
- **Native VR Menus & Walkaround:** World-space main menu, single-player mission browser, multiplayer lobby browser, and Workshop browser with 3D controller models and live context-sensitive button callouts. At aircraft selection, teleport around your aircraft on the tarmac before takeoff.
- **View Menu & Hand-Following Quick Wheel:** Open the in-cockpit **View** menu (seat-anchored or attached to your controller) or click a free thumbstick for a quick radial wheel covering weapons, flight assist, external orbit view, map, and guarded 1.2-second hold-to-eject.
- **In-Headset Controller Binding Editor:** Customize bindings per controller profile (**Steam Frame** and **Quest / Touch**) with a live 3D/2D visual controller diagram, conflict resolution with undo, single-button **Fire selected weapon**, and bindable stereo-aligned **VR Zoom view**.
- **Movable Cockpit & Wrist Widgets:** Grab, tilt, resize, or hide floating HUD, status, notification, auxiliary nozzle/sweep gauges, and minimap panels—or dock widgets directly onto either wrist—saved across three independent profile slots per aircraft.
- **VR Comfort & Performance Suite:** Single-pass shared eye shadows, half-rate cockpit MFD/camera cadence, sky/haze gradient dithering, mipmapped MFD & terrain map textures, dynamic seat head-clearance cutouts, extended 250 km horizon clip, optional distant cloud-wall removal, and experimental fixed or eye-tracked foveated rendering on Windows D3D11 NVIDIA GPUs.

---

## Installation

> **Important:** NOVR Interactive replaces upstream NOVR—do not keep both installed at the same time. Close Nuclear Option before installing or updating.

### Option 1: Automated Installer (Recommended)

Download **`NOVR.Installer-Win.exe`** (Windows) or **`NOVR.Installer-Linux`** (Linux) from [Releases](https://github.com/SilentHeron/novr-interactive/releases).

1. Run the installer executable. It automatically detects your Steam Nuclear Option folder (or lets you browse to `NuclearOption.exe`).
2. Click **Install** to automatically set up Windows x64 **BepInEx 5**, back up any prior NOVR files while preserving your configuration and other mods, and install the latest experimental package (or click **Install a downloaded NOVR package…** to install a local `NOVR-Interactive-<version>.zip`).
3. **Linux / Proton users:** Add the launch option below in Steam before starting the game (the installer does not modify Steam launch options).
4. Start your PC VR runtime (e.g., SteamVR), connect your headset, and press **Play** in Steam.

*(You can re-run the installer at any time to update or click **Uninstall NOVR**.)*

### Option 2: Manual Install

1. Close Nuclear Option. In Steam, right-click **Nuclear Option → Manage → Browse local files** to open the directory containing `NuclearOption.exe`.
2. Download **BepInEx 5 for Windows x64** (`BepInEx_win_x64_5.x.y.zip`) from [BepInEx Releases](https://github.com/BepInEx/BepInEx/releases) and extract its contents into the game folder so `winhttp.dll`, `doorstop_config.ini`, and the `BepInEx/` directory sit directly beside `NuclearOption.exe`.
3. Download **`NOVR-Interactive-0.4.9.0.zip`** from [Releases](https://github.com/SilentHeron/novr-interactive/releases) and extract its contents into the **`BepInEx/`** folder.
4. Confirm both folders exist:
   - `BepInEx/plugins/NOVR/NOVR.dll`
   - `BepInEx/patchers/NOVR/NOVR.Patcher.dll`
5. Connect your headset to your PC VR runtime and launch Nuclear Option from Steam. NOVR requires DirectX 11 and automatically restarts once with `-force-d3d11` if launched on another renderer.

### Option 3: NOMM (Nuclear Option Mod Manager)

Starting in **0.4.8.36**, NOVR Interactive supports installation through **NOMM** and cleanly upgrades setups that previously ran upstream NOVR:

- Ensure **BepInEx 5 (Windows x64)** and **NOVR Interactive** are enabled in NOMM (disable upstream NOVR if present).
- For zero-restart startup, ensure both `BepInEx/plugins/NOVR` and `BepInEx/patchers/NOVR` are deployed. If a mod manager stages only `plugins/NOVR` or skips preloader patchers, `0.4.8.36+` automatically bootstraps the OpenXR runtime files into `NuclearOption_Data/` on first launch and prompts/restarts cleanly into VR.
- Combining NOVR with Blueprinter aircraft, custom maps, or HUD/flight plugins? See the [Mod Compatibility Guide](docs/MOD_COMPATIBILITY.md) for tested NOMM mods and VR configuration tips.

### Linux / Proton Setup

- **Always use Windows x64 BepInEx 5:** Nuclear Option runs as a Windows executable under Proton. Do **not** use the native Linux BepInEx archive or `run_bepinex.sh`. (Note: `NOVR.Installer-Linux` is a native Linux GUI tool that installs the correct Windows BepInEx files for you.)
- **Required Steam Launch Option:** Right-click **Nuclear Option → Properties → Launch Options** and set:
  ```sh
  WINEDLLOVERRIDES="winhttp=n,b" %command%
  ```
  *(If you already have other launch flags, keep them alongside a single `%command%`; Proton translates DirectX 11 to Vulkan automatically via DXVK.)*

<a id="playing-without-vr"></a>

### Playing Without VR (Switching Between VR and Flat Desktop)

- **From inside VR:** Open **VR UI SETTINGS** on the main menu and click **RESTART WITHOUT VR** twice. Nuclear Option closes and relaunches on your flat desktop with NOVR temporarily disabled for that session.
- **Returning to VR:** From the flat main menu, press **F11** or click the VR restart button in the bottom-left corner (or simply launch the game again from Steam).
- **Always start flat:** Add `-novr-flat` to your Steam launch options.

For headset connection tips and common startup notices, see [Steam Frame & Installation Troubleshooting](docs/STEAM_FRAME.md#installation-troubleshooting).

---

## Default Controls

Defaults assume **right-handed flight stick** (throttle/collective on left). Enabling **Left-handed mode** swaps role-based stick/throttle bindings automatically while keeping the View menu shortcut on the physical left controller. Customize any action in-game under **View → Controller bindings** or **Settings → Controls → Visual VR Controller Bindings**.

| Action | Steam Frame | Quest / Touch | Context |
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

- **Grabbing Handles:** A white outline highlights virtual handles within grab range (15 cm default). Squeeze **Grip** to hold, or switch stick/throttle independently between **Hold** and **Toggle** grip modes under **View → Flight controls**.
- **Auxiliary Controls:** Push the throttle thumbstick forward to extend swept wings or aft to sweep them back. For persistent manual Ibis pusher-fan pitch, turn Flight Assist off (enabling Flight Assist restores automatic control).
- **Weapons & Gaze Targeting:** Cycling acts on button release; guns, weapon release, countermeasures, and brakes act while held. To fire guns and ordnance with a single trigger, bind **Fire selected weapon** under **View → Controller bindings → Weapons & targets** and leave Guns and Weapon release unassigned. The look-direction cue defaults to Nuclear Option's diamond reticle (with circle, dot, crosshair, and bracket options under **View → Look direction cue**) and supports game-ranked, Nearest, Units-first, or Aircraft-first prioritization.
- **Physical HOTAS & VR Zoom:** Turn **View → Flight controls → Motion controls** off to fly with physical peripherals while keeping VR HUD widgets. Native **Zoom View**, **Zoom on Boresight**, and the bindable VR **Zoom view** action (**View → Controller bindings → Menu, map & view**, magnification under **VR View → Zoom Magnification**, capped at 2.5× to match vanilla's 20° cockpit zoom) preserve stereo convergence and HUD alignment.

### Quick Wheel, Views, Map & Menus

- **Quick Wheel:** Click a free hand's thumbstick, deflect to highlight, and return to center to activate (click again to cancel; pull trigger in flight to flip between Options and Weapons pages). **EJECT** requires a centered 1.2-second thumbstick-click hold (also available after surviving a crash in a detached cockpit to unlock respawn).
- **Outside View & Spectating:** Choose **OUTSIDE VIEW** on the quick wheel to orbit your aircraft while continuing to fly (left stick pitches/rolls, right stick orbits camera, grip + right stick adjusts distance, bound fire buttons stay active, **B** returns to cockpit). When spectating, right stick orbits, left stick adjusts distance, or choose **FREE CAMERA** on the wheel to fly the camera freely (hold grip for 10× speed).
- **3D Controller Hints & Aircraft Walkaround:** VR menus, aircraft selection, and the full-screen map display your tracked controller model; raise a controller toward your view to reveal 3D callout lines for the current screen. During aircraft selection, push your off-hand thumbstick forward to aim a teleport arc around the airframe, pull back to summon the menu to your spot, and flick the left stick to snap-turn.
- **Full-Screen Map & Cockpit Minimap:** On the full-screen map, point with the laser, pan with left stick, zoom with right stick, and pull trigger to select. On the cockpit minimap, touch its face with a free fingertip to engage right-thumbstick panning and target selection; touch `+ / −` to zoom, or touch the face again to recenter and resume flight bindings.

### Cockpit Layout & Wrist Widgets

- **Editing Layouts (`View → Edit layout`):** Reach any HUD widget or control handle with a fingertip and hold **Grip** to reposition and tilt (pitch/yaw; roll stays level). Pinch opposite corners with both hands to scale width/height independently. Tap the eye icon to hide a widget or the pencil icon to adjust opacity, scale, and text size (65–150% for Notifications and Instructions). Click either thumbstick to reopen the layout menu and save to one of **three per-aircraft profile slots**.
- **Wrist Widgets:** While editing layout, drag any widget onto your opposite wrist until the white outline and **Release to attach** prompt appear. Wrist-mounted widgets wake automatically when glanced at and hide when looking away.
- **Head Clearance:** Cuts eligible cockpit seat geometry within a configurable 5–40 cm radius (25 cm default) around your head so leaning back never clips into the headrest.

### VR Performance & Visual Settings (`View → VR performance`)

- **Share Eye Shadows *(On by default)*:** Renders the directional sun shadow map once per frame and shares it across both eyes. Toggle off if you notice single-eye shadow artifacts.
- **Half-Rate Screens *(On by default)*:** Alternates cockpit tactical map and target camera updates on even/odd frames to cut render-target overhead in half.
- **Image Quality Enhancements *(On by default)*:** Applies sky/haze gradient dithering, removes resting vignette darkening (preserving G-force tunnel vision), enables mipmaps + anisotropic filtering on cockpit displays, and maintains a mipmapped terrain texture for zoomed-out minimaps.
- **Horizon & Cloud Fixes:** Extends the VR camera far clip plane from 80 km to **250 km** (configurable via **VR View → Far Clip Distance**) while locking foliage detail centers to aircraft heading, and hides flat distant horizon cloud walls by default in single-player sessions (**Hide distant cloud banks**, automatically inactive in multiplayer to preserve PvP weather parity).
- **Game Graphics & HUD Scaling:** Adjust tree distance, shadow quality, and cloud detail live in VR. Under **View → HUD & markers → Symbols**, target markers and reticles scale alongside **Flight HUD Scale**.
- **Experimental Foveated Rendering *(Windows D3D11 + NVIDIA)*:** Variable-rate peripheral shading under **View → VR performance → Foveated rendering**, supporting fixed presets and OpenXR eye-gaze tracking (including Steam Frame) with automatic fixed fallback. See [PC Foveated Rendering Details](docs/PC_FOVEATION.md).

### Startup Recovery

If your headset or OpenXR runtime is not ready at launch, NOVR displays a status notice on the desktop window and retries three times during the first minute. Press **F11** at any time to retry OpenXR initialization without restarting, or click **Restart without VR**. If Nuclear Option updates ahead of the targeted game build, **View → VR performance** reports any skipped optional patches while keeping core VR functionality running.

**Further Reading:** [Controller Bindings Reference](docs/CONTROLLER_BINDINGS.md) · [Mod Compatibility Guide](docs/MOD_COMPATIBILITY.md) · [Steam Frame & Troubleshooting](docs/STEAM_FRAME.md) · [PC Foveation Guide](docs/PC_FOVEATION.md) · [0.4.9.0 Release Notes](docs/RELEASE_0.4.9.0.md)

---

## Build from Source

Requires **.NET SDK 8** (or **.NET SDK 10** for the full solution and installer projects) and a local Nuclear Option installation:

```sh
dotnet build NOVR/NOVR.csproj -c Release -p:DeployToGame=false
dotnet build NOVR.Patcher/NOVR.Patcher.csproj -c Release -p:DeployToGame=false
```

Building with `DeployToGame=false` compiles to `build-output/` without modifying your game installation. Publishing standalone installer binaries uses `-p:PublishInstallers=true`.

Developer documentation: [Contributing](CONTRIBUTING.md) · [Code Architecture](docs/ARCHITECTURE.md) · [Verification Suite](docs/VERIFICATION.md)

---

## Credits and License

Maintained by **SilentHeron**. Forked from [NOVR](https://github.com/InfernoSuperNova/novr) by InfernoSuperNova (DeltaWing), based on [UUVR](https://github.com/Raicuparta/uuvr) by Raicuparta. Independent of the original projects and game developer.

Copyright (C) 2026 InfernoSuperNova (DeltaWing). Original UUVR / Rai Pal notice: Copyright (C) 2024 Raicuparta. Mod source code is licensed under [GPL-3.0-or-later](LICENSE), without warranty. Controller diagram artwork is licensed separately from mod code; Valve Steam Frame diagrams are CC BY-NC-SA 4.0. See [Third-party notices](docs/THIRD_PARTY_NOTICES.md).
