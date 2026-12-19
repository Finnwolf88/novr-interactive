# Hand fit and sleeve reach

Open **View → Hands & arms**, then choose **Fit left hand** or
**Fit right hand**. Hold the hand being fitted comfortably, with its thumb up,
and use the other controller to make adjustments.

- **Position:** use the sliders to move the glove in 5 mm steps along the controller's left/right,
  up/down or forward/back axes. Start with the wrist, then check the fingertips.
- **Wrist & palm angle:** use the sliders to adjust tilt, turn and roll in 1°
  steps. The **Upright · thumbs up** preset gives the handshake pose; **Down**
  gives the horizontal-palm pose.
- Changes save automatically for that physical hand, across aircraft and stick
  handedness. Changing the left hand never changes the right hand.
- **Reset this hand**, **Reset position** and **Reset angle** remove only the new
  corrections. They restore the existing shared fit, including previous custom
  settings. The other hand is unaffected.

The visible free hand and the physical cockpit touch point use the same fit.
Menu pointers, flight input, placed control positions, and fitted stick, throttle
and collective grips keep their existing anchors. Releasing a handle returns the hand
to its calibrated free pose.

The previous `Glove Wrist Offset` and `Glove Wrist Rotation` settings remain the
baseline. New left/right corrections default to zero, so upgrading does not
replace an existing fit. Position corrections are limited to ±15 cm per axis and
angle corrections to ±180°; malformed corrections fall back to zero.

## Sleeves

Gloves work independently of the experimental IK sleeves. **Show sleeves** is off by default, including for older profiles with **Pilot Sleeves** enabled. Enabling it creates private sleeve meshes for an eligible pilot. The game’s original pilot remains untouched.

The solver limits arm swivel near singular directions. Upper-arm cloth turns at most 12° and forearm cloth at most 64°. The private cuff bone eases back as the wrist approaches inversion. The rendered glove keeps its position and orientation. The back of the sleeve follows the seat. Neither head direction nor gaze at a control affects arm visibility.

The solver extends the copied arm bones along their length, preserving sleeve width and the glove attachment. The FS-20 pilot has a 45.5 cm bind pose. Its sleeves remain opaque out to about 69 cm from shoulder to wrist, then fade over 4 cm. The sleeve may also fade when the headset comes within 15 cm of the shoulder panel or the elbow folds nearly flat. Tracking loss hides the sleeve immediately. Shaders without alpha blending can make the cutoff abrupt.

## Animation and materials

Grip drives the middle, ring and little fingers with separate response times and relaxed curves. The index tracks the trigger. Thumb contacts and presses drive separate poses. Contact points still come from the calibrated controller. Grip entry takes 120 ms and release takes 90 ms. The wrist leads on a grab and fingers lead on release.

The FS-20 trigger finger flexes slightly under pressure. Smoothed glove shading
removes seams at matching UV boundaries without changing the mesh shape.
Sleeves use a finer fabric tile, filtered into a copy of the native atlas at up
to 2048 pixels per side. The original markings, colors, normal maps and UV layout
are preserved. Texture preparation runs once per source atlas on a background
worker; GPU readback and upload still occur on Unity's main thread.

## Validation

From the repository root:

```sh
python tools/verify.py portable --suite hand-comfort --suite hand-pose --suite arm-pose
```

The focused checks cover seated reaches, wrist placement, head turns, both shoulder seams, tracking recovery, correction bounds and invalid input. They include the FS-20 stick and throttle through a backward lean as well as helicopter collective poses. Headset comfort and shader appearance still need in-game checks.

The installed 0.4.7.4 integration checks confirm independent fitting, fingertip
alignment, fixed held grips, and actual partial transparency with the native
sleeve shader. Baked sleeve vertices were independently compared with four-bone
world skinning before bounds containment was checked across five free reaches
and the fitted held control on each side. This matches the tested game
configuration (Auto renderer quality with FourBones global skin weights).
