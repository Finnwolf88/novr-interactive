# Native Linux preview for Nuclear Option 0.35

NOVR 0.5.0.12 targets Steam build 27462665. Both players use Unity 6000.3.28f1, OpenXR, multipass stereo and the same cockpit recorder. Windows defaults to D3D11 through Proton. Linux uses Vulkan with [LinuxXR 0.3.3](https://github.com/Tyroonis/UnityXR-Linux/releases/tag/v0.3.3). A simulated OpenXR system verified Vulkan submission and controller discovery. Physical headset behavior and performance need a live flight.

## SteamVR startup fix

The December 17 hotfix enables Vulkan timeline semaphores when launching the native player with SteamVR. Without them SteamVR could crash in `xrEndFrame` immediately after the first images arrived. Always use the supplied launcher. It loads the private Vulkan layer for the game process and leaves your system configuration alone. Desktop and other OpenXR runtimes skip the layer. If SteamVR lacks the required device commands, LinuxXR now refuses to start the session and logs which command is missing.

The layer ships with the source and MIT license in `provider/NOVR-Timeline/`. Rebuild it with `bash build.sh` from that folder using a C compiler and Vulkan headers. The staging tool verifies both distributed native libraries by checksum. Update the corresponding checksum for your own rebuild.

## Install into a new directory

The packaged Linux preview includes the managed mod files and an x86-64 LinuxXR provider requiring glibc 2.38 or newer. Its corresponding source and build instructions are in `provider/LinuxXR-NOVR-source.tar.gz`. The staging script uses Bash, GNU coreutils and findutils, tar, unzip and curl. For offline staging, set NOVR_BEPINEX_ZIP and NOVR_LINUXXR_TGZ to the two pinned archives. The new destination’s parent must exist. Obtain a clean licensed x86-64 Linux copy through Steam. The Linux depot for this build is 2168682, manifest 8424736609122966542. The Steam console command below downloads that depot separately for owners of the game.

```
download_depot 2168680 2168682 8424736609122966542
```

From the unpacked Linux preview, pass the clean depot path and a **new** destination to the staging tool. This makes an isolated copy and downloads checksum-pinned BepInEx 5.4.23.6 and LinuxXR 0.3.3. Allow about 4 GB for the copy. Keep the original game unchanged.

```bash
bash tools/stage_linux_preview.sh /path/to/depot_2168682 /path/to/novr-native
```

Start Steam and SteamVR, connect the headset, then run the new copy's `run-native.sh`. The native player needs Vulkan, the LinuxXR manifest, the Linux BepInEx bootstrap, the two Unity XR assemblies and the native provider at startup. Keep Windows-only patchers, winhttp.dll and UnityOpenXR.dll out of this copy. To remove the preview, close it and remove only its separate folder after saving any settings or captures you want to keep. Game-owned Steam data can still be shared through the same Steam account.

For source builds use the native game directory as `NuclearOptionGameDir` when compiling `NOVR/NOVR.csproj` with `-p:DeployToGame=false`. Stage the plugin, Assets and ThirdParty under `payload/BepInEx/plugins/NOVR` and the two Unity.XR assemblies under `payload/NuclearOption_Data/Managed`. Keep the provider files under `provider/` beside the payload directory. Keep the packaged LinuxXR manifest and update the plugin version file. Build the Windows package separately because both targets share intermediate paths.

## Controls and display

Use `run-native.sh --flat` for a desktop start. Switching modes in the game writes a request to the running launcher. It starts a new process only after a clean shutdown. Each launch has a separate `logs/<mode>-*/Player.log`.

Sit normally and use **Home** or the center action. Stay facing forward for the two-second countdown. The native loader can use Steam Frame, Touch and simple profiles. The game log shows which profile and inputs are actually available per hand. A simple controller generally has neither a grip nor a stick. If either is missing, check SteamVR bindings before flight. Gaze targeting follows head direction in all modes.

If the headset stays black, check the player log for `LinuxXR display=True input=True`, a focused session and nonzero per-eye dimensions. SteamVR must have the headset before the player starts. A working monitor mirror alone cannot establish headset delivery. On a lost native session, reconnect and use **F11** if automatic recovery has stopped. Keep the game's AnyCPU directory out of LD_LIBRARY_PATH because its Steam API conflicts with vrserver.

## Fixed foveated rendering

Open **Display → Performance → Foveated rendering** on the wrist menu. A fresh install starts at **Off**. Try **Balanced** at **100%**. Choose Mild for better peripheral detail or Strong for a smaller full-detail region. Extreme and Maximum shrink it further. The clear center slider adjusts the preset radius from 60% to 140% in 5% steps. Increase it if objects blur too close to the center. **Turn off** restores full shading immediately. **Reset size to 100%** preserves your strength selection.

Check **Active in both eyes** in a multipass cockpit. A waiting status is expected at the main menu. The effect requires Vulkan per-tile variable rate shading and compatible opaque render passes. A fixed mask stays centered on each eye's forward optical projection through head motion and zoom. Each eye gets full-rate center tiles, a transition band where the device supports it, and 2×2 shading toward the edge. Opaque cockpit surfaces can lose detail. Separate UI passes, transparent geometry, map cameras and the SteamVR render resolution are unchanged. No eye tracker is needed. Explicit native gaze tests take priority over saved fixed settings.

Use the supplied native launcher for Linux. For the local Windows preview, run `Launch-NOVR-9-Proton.sh --vulkan` with SteamVR already running. Direct3D 11 keeps full shading. The experimental Proton path needs both `-force-vulkan` and `NOVR_PROTON_VULKAN=1`, a verified Wine session, and the bundled Vulkan layer enabled **inside** the Steam Linux Runtime container before Proton starts. The Windows ZIP alone does not install this Linux launcher or layer. On a runtime offering both OpenXR Vulkan bindings the loader selects `XR_KHR_vulkan_enable`. The private layer enables timeline semaphores and external file-descriptor fence support for this process. Omit `--vulkan` to return to D3D11.

To measure the effect, record **Off** and then a chosen preset on the same player and backend. Run `python3 tools/compare_cockpit.py --fixed off.csv fixed.csv`. Use the same mission and settings as described below. Each file reports the preset and measured stereo coverage. Zero covered frames means that run cannot demonstrate a VRS gain. The local Proton Vulkan launcher tags its recordings `proton-vulkan` to keep them separate from D3D11. A simulated headset verified both Vulkan paths and the uploaded tile data. Live cockpit clarity, frame time and streaming performance still need testing.

## Isolate one rendering change per run

With the game closed, set the desired variable to 1 in the launch environment. Remove it to finish the trial. Check each change on the ground before flying.

| Variable | What to check |
| --- | --- |
| `NOVR_PHYSICAL_HUD` | Select Physical 3D in the game. Verify alignment, cue selection, zoom, map return and ejection. The legacy canvas is the default VR path. |
| `NOVR_HALF_SCREENS` | Set to 1 to force half-rate screens for this session. Fresh installs and upgrades from 0.5.0.11 start at half rate. For a full-rate comparison, turn off **View → Display → Performance → Half-rate screens** in the wrist menu. |
| `NOVR_LIGHTER_CLOUDS` | Single-player cloud effects use 75% of each original dimension down to a one-eighth floor. Check cloud edges. |
| `NOVR_SHARED_SHADOWS` | The second eye can reuse an exact match of the sun shadow cascades. Mismatched projections can give zero reuse. Check both eyes for flicker. |
| `NOVR_LINUX_SINGLE_PASS` | Native stereo trial. Disable VRS and recording for this test. Inspect both eyes for missing effects and UI. |

Use `NOVR_DESKTOP_MIRROR=0` to skip the extra desktop view. The VR runtime may still show its own preview. The mirror setting must match across comparison runs.

## Compare cockpit frame times

1. Keep the same headset, fixed SteamVR resolution and refresh, motion smoothing, streaming quality and game settings. Check the actual per-eye pixel dimensions on both runs. Use the same aircraft, mission, camera, weather, route and AI load. Avoid the first shader compilation run.
2. Launch each player separately with `NOVR_BENCHMARK=native` or `NOVR_BENCHMARK=proton` and the same `NOVR_BENCHMARK_SCENARIO` tag. Set `NOVR_DESKTOP_MIRROR=1` for both. Enter the cockpit, close all menus and stay in control for 150 uninterrupted seconds. A menu, pause, map, focus loss or new aircraft restarts the warmup. Each process writes one completed capture.
3. Look for `Cockpit benchmark saved` in the player log before exiting. The default output is `BepInEx/NOVR-benchmarks`. An absolute `NOVR_BENCHMARK_DIR` selects another folder. Use a Windows path visible inside Proton. The warmup and sample defaults are 30 and 120 seconds. Override with `NOVR_BENCHMARK_WARMUP` (0–900) and `NOVR_BENCHMARK_DURATION` (1–900).
4. Run `python3 tools/compare_cockpit.py proton.csv native.csv`. Repeat in reverse order and compare several pairs. Investigate warnings before judging a run. The recorder checks settings at the beginning and end. Differences in route, mission state or changes during the run can still bias results.

Higher average FPS and lower p95 and p99 frame times are better. At 90 Hz the frame budget is 11.11 ms, and at 120 Hz it is 8.33 ms. The recorder measures Unity LateUpdate spacing, including stalls and compositor waits. Use SteamVR frame timing alongside it to check GPU load, dropped frames and reprojection. A flat FPS result at the refresh limit can coexist with improved headroom.

## Optional eye-tracked Vulkan shading

The same provider handles both runs. Request gaze input for both. Add Vulkan shading-rate images for the second run only.

```bash
NOVR_LINUX_FOVEATION=1 NOVR_LINUX_VRS=0 NOVR_BENCHMARK=native /path/to/novr-native/run-native.sh
NOVR_LINUX_FOVEATION=1 NOVR_LINUX_VRS=1 NOVR_BENCHMARK=native /path/to/novr-native/run-native.sh
```

Use the same scenario tag and headset settings as the plain native run. Compare with `python3 tools/compare_cockpit.py --foveated native.csv trial.csv`. The report counts frames in which both opaque eye passes received a shading-rate image. Check coverage before interpreting timing. With zero coverage no stereo shading change was recorded. Mask attachment counts do not prove a GPU speedup.

For gaze input diagnostics only, omit `NOVR_LINUX_VRS` and `NOVR_BENCHMARK`. Look in the player log for `gaze=Tracked`. Check SteamVR eye-tracking permissions and calibration if tracking is missing. The provider checks focus, binding, orientation and sample age. It does not save gaze directions or history. A missing or invalid sample leaves the frame at full shading. The clear region follows the unzoomed optical projection during zoom. Previously sharp boundary tiles stay sharp briefly to reduce shimmer. Cockpit targeting continues to use head direction.

For ordinary cross-player baseline runs, turn fixed shading off in both players. This experiment uses Unity 6 Render Graph directly. It binds a per-eye Vulkan shading-rate image only to supported main opaque passes on the XR base camera in cockpit mode. The projected center has a protected radius of roughly 27 degrees, with one shading invocation per pixel. The periphery requests 2×2 shading. Separate HUD, transparent, overlay and map cameras retain their normal rates. Opaque scenery and cockpit geometry drawn together can both be affected. Streaming resolution and headset lens correction remain independent.

The initial Vulkan path was exercised on an RTX 4080 with a simulated OpenXR session. A test-only camera and moving synthetic gaze exercised both passes. Reading the two 20×15 rate images back from Vulkan returned the expected 300 bytes per eye. The production path also handled a missing gaze device without applying masks. Live tracking, correct visual centering, individual aircraft displays and actual frame-time improvement remain unverified. Stop using the experimental mode if text blurs, the clear region moves incorrectly or frame pacing worsens.
