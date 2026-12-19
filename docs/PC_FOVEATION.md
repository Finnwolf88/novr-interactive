# Windows eye-tracked rendering for NOVR 0.5.0.11

## First flight

Use native Windows x64, Direct3D 11, NVIDIA hardware with variable-rate shading and a headset whose OpenXR runtime supplies eye gaze. Allow eye tracking in the headset and runtime. Use the Windows package containing `BepInEx/plugins/NOVR/Native/NovrFoveation.dll`. The Windows driver component stays inactive on Wine and Proton.

1. Start a flight in the cockpit. Press **F9** and open **Display → Performance → Foveated rendering**.
2. Turn on **Eye tracking**. With strength previously Off, this selects **Balanced**. Start at **100%** center size. Existing preset and size choices are preserved.
3. Wait for **Eye tracking active in both eyes**. With your head still, look up, down and to the side. Check distant terrain and fine edges. Zoom and recenter, then check again.
4. If the edge of the clear region is distracting, increase **Clear center size** or choose **Mild**. Try **Strong** for more savings. Use **Extreme** and **Maximum** for deliberate image-quality tests.
5. Switch off **Eye tracking** to keep a fixed center at the current strength. **Turn off** restores full shading. GPU measurement has a separate switch.

Foveation starts off on a clean install. Existing settings can carry over. The mod leaves antialiasing, headset resolution, streaming bandwidth and refresh rate alone. Avoid combining it with a second shading-rate override. A provider-owned eye view is skipped.

**Gamepad or HOTAS** — Press F7 outside layout editing to release the virtual controls. Press it again to switch back. You can also switch Motion controls on the Quick view page. Gamepad bindings come from Nuclear Option. The view, HUD and eye rendering stay in VR. The targeting cue still follows your head.

## Reading the indicators

- **Eye tracking active in both eyes** requires recent eye input and a driver report that a matching pair of draws completed and returned to full shading. When the runtime stops providing a valid gaze, the center returns to the view axis. Extreme and Maximum fall back to Strong. Fallback restores at least the normal preset size even if you chose a smaller center.
- **Gaze detected · Waiting for both eye draws** means input is available and the renderer has yet to confirm a pair. Check from the cockpit with VR focus. The menu, mirror and offscreen cameras do not count.
- A fixed-center message reports lost tracking, stale input, missing gaze support or lost focus. Check the headset calibration, permissions and active OpenXR runtime. The mod discards invalid samples and resumes automatically. It saves no gaze coordinates.
- **Clouds · solo** is an independent, optional single-player test. Enable it with eye tracking active. **Clouds · Both eyes confirmed** means the cloud pass returned to full shading in both eyes. The option needs volumetric clouds. It skips frames without tracked gaze. Disable it if cloud edges shimmer or smear.

## Comparing performance

Use the same parked aircraft, weather, viewing direction and headset resolution. Let loading and shader warmup finish. Enable **Measure GPU cost** and observe each mode for 20–30 seconds. Compare Off, Balanced fixed, Balanced with eyes, then Off again. Next compare the eye-tracked mode with and without Clouds in a cloudy scene. Keep the performance menu in the same place throughout.

The **World GPU** and **Pixel shader calls** lines show asynchronous per-eye samples of the opaque scenery pass. These exclude the cloud raymarch. **Whole frame** shows the application frame interval, which includes CPU and pacing effects. Compare **app GPU** for the broader effect if the XR runtime supplies it. At 90 Hz one frame lasts 11.1 ms. Lower GPU time can provide more headroom while the displayed FPS stays at the refresh cap. Disable measurement when finished.

## Coverage

The Unity 6 renderer brackets only the opaque renderer list of the main multipass world view. Cockpit overlays, menu, HUD, transparent objects, shadows, mirror, targeting screens and post-processing stay outside it. Geometry drawn directly in that world list, including foliage, shares its shading rate. The older full-rate foliage checkbox has no effect on 0.35.

Both zones move together with gaze. Listed radii are fractions of the half-width and half-height of the eye image at 100% size. Each 16-pixel tile touching the full-detail ellipse stays full rate.

| Strength | Fixed inner / outer | Tracked inner / outer | Center, middle, edge |
| --- | --- | --- | --- |
| Mild | 0.70 / 0.95 | 0.52 / 0.82 | 1×1, 2×1, 2×2 |
| Balanced | 0.55 / 0.85 | 0.36 / 0.64 | 1×1, 2×1, 2×2 |
| Strong | 0.40 / 0.75 | 0.28 / 0.53 | 1×1, 2×1, 2×2 |
| Extreme | 0.30 / 0.60 | 0.23 / 0.48 | 1×1, 2×2, up to 4×4 |
| Maximum | 0.18 / 0.40 | 0.18 / 0.40 | 1×1, 2×2, up to 4×4 |

The inner radius has a floor of 0.15. On a centered 2,504 × 2,504 test target, Balanced covered 24.4% of the pixels at full rate with a fixed center and 10.6% with gaze. Actual work depends on which objects are visible, shader cost and driver behavior. With 2× or 4× MSAA, or if the driver rejects 4×4, the coarsest rate is 2×2.

The optional cloud pass uses a separate rate texture, a wider protected area and a 2×2 limit. Weather, simulation, cloud depth, shadows and the final composite retain their original settings. World timings and confirmation counters stay separate.

One fresh OpenXR sample supplies both eyes. Each eye uses its own view, asymmetric projection and render-target orientation. The unzoomed projection keeps the clear region at the physical point of fixation. Small movements within a 16-pixel box are held to reduce edge shimmer. The sample age limit is 100 ms, tightened to 50 ms for Extreme and Maximum. This is device event age. End-to-end latency still needs headset testing.

## Validation

An isolated Unity 6 flight with synthetic gaze tested scope order, eye separation, projection, tracking loss and recovery. The last run dispatched 281 world pairs and 68 cloud pairs through a counting render callback. A separate mock-driver test covered the Windows backend. Real Windows NVIDIA shading, visual comfort and end-to-end frame-time gains require a headset run.

Build the Windows backend with `native/foveation/build.sh` and add `-p:IncludeFixedFoveationNative=true` to the Release build. The packaged backend uses the NVIDIA driver already installed on the PC.
