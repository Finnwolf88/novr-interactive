# Reproducible verification

The portable suites run with **.NET SDK 8** and **Python 3.10 or newer**. They
compile selected production source without a game installation, Unity assemblies,
a headset, or a packaged NOVR DLL:

```sh
python tools/verify.py portable
```

If .NET is not on `PATH`, supply its executable explicitly:

```sh
python tools/verify.py portable --dotnet /path/to/dotnet
```

For a focused change, list suite names and select only the relevant ones:

```sh
python tools/verify.py portable --list
python tools/verify.py portable --suite gaze-cue
python tools/verify.py portable --suite cockpit-map --suite cockpit-map-input
```

`--list` needs only Python. Repeat `--suite` to select several suites; each runs
once in registry order. Unknown names are errors. Focused reports go to
`artifacts/verification/portable-focused/` and are marked as partial verification,
so they do not replace the full-run summary. `--output` overrides either location.
Run the full portable command before submitting a change.

`tools/verification/global.json` selects a stable SDK 8 feature band even when
newer SDKs are installed. Restore uses only the public NuGet feed and the package
versions declared in each test project. No game paths are autodetected. Each
project has isolated build imports; the runner rejects assembly references,
project references or imports that would silently pull in the game build.

Without `--suite`, the command runs every registered suite and returns a
nonzero exit code if any fails. Read individual logs and JSON/Markdown summaries
under `artifacts/verification/portable/`; use `--verbose` to print passing output.
Every portable invocation, including focused runs and listing, checks the entire
registry for missing, duplicate or unregistered projects and validates isolation.
It also checks that linked source and embedded resources are present and inside
this repository, rejecting missing resource globs and binary dependencies.

| Area | Coverage |
| --- | --- |
| Core and lifecycle | Flight-control math, roll response across both stops, VR mouse joystick suppression and release, input ownership, detents, ejection rules, complete configuration publication, XR enable/disable and retry, camera discovery/ownership, API event subscriptions, canvas-camera rebinding, paused/reentrant UI attachment and UI open/close ownership |
| Controllers and menus | Steam Frame/Touch input mapping, Proton controller compatibility, pointer ownership and slider drag capture, binding validation and persistence, native Rewired map/axis-slot discovery, controller artwork/callouts/activity, View settings, binding editor, hand option wheel, native-menu handoff and recenter cancellation, native settings save/apply ordering, virtual-mouse binding ownership/restoration, lobby filtering/sorting and stable selection/password routing, deferred host ownership, and Workshop query/preview lifetime |
| Hands and feedback | Glove poses and finger transitions, tracking resets, elbow/wrist alignment, sleeve reach/bounds/geometry and resource lifetime, texture preparation/ownership and initialization failure cleanup, UI-depth restoration and feedback dispatch |
| HUD widgets | Per-aircraft layout slots, migration, saved placement, combined edit-session save/cancel/context transitions, corner acquisition, resizing/rotation, two-hand appearance-control highlights, three-panel presets and stereo reach checks, native weapon panel restoration, cockpit indicator fallback, kill-feed isolation, native notification refresh/expiry and depth handling |
| Map and flight cues | Minimap borrowing, terrain changes/tint/restoration, ownship follow and native zoom synchronization, redundant coordinate suppression, cue-aligned target selection by the game's score or by nearest angle and class tier, the one-time priority migration, live cue-offset changes, selected-target exclusions, native selection handoff, nozzle/collective visibility, threat-vector bounds, delayed pitch-ladder setup and native runway endpoints |
| Startup and installer | D3D11 launch argument/environment preservation, one-time handoff and parent-exit safety, flat/headless bypass, restart with or without VR (arguments, refusal and failure paths), mission-content readiness, splash progress, managed XR payload upgrades under preloader file locks, release selection, package validation, replacement/rollback, shared install/uninstall locks, stale-version rejection after transaction recovery, picker ownership/failure handling, destination capture and settings preservation |

These are executable check programs, so the runner uses `dotnet run` rather than
`dotnet test`. It trusts exit status, not a fixed assertion count or expected log
string. Some suites exercise pure math; others compile production components
against small Unity/game boundary doubles. HUD profile persistence uses real
temporary BepInEx config files; cockpit seat/handle profile checks use in-memory
configuration doubles. The HUD session fixture links the actual coordinator and
both profile stores, with rendering/contact endpoints and in-memory configuration
replaced at their boundaries. Installer service checks use real transactions in
temporary directories, including an older pending request racing a newer install;
same-version and partial-install repairs remain supported. Installer UI checks replace OS pickers and file/network
operations; they do not open the native desktop dialogs. None of these doubles
supplies a rendered game scene.

The runner's regression tests require only Python:

```sh
python -m unittest discover -s tools/verification -p "test_*.py"
```

## GitHub Actions

`.github/workflows/portable-checks.yml` runs the same command on Ubuntu and
Windows for pushes, pull requests and manual dispatch. Its sparse checkout
includes the source and controller/glove artwork needed by these suites,
excluding the repository's Unity/native binaries. It runs the Python runner
regressions before the portable suites. It uploads verification logs, not build
binaries or game files. Jobs have read-only repository permission and never
deploy the mod.

A separate **SDK 10 package-safety job** runs on both operating systems using
`python tests/Installer/check_build.py`. Its smaller sparse checkout contains
only build definitions/task source, the fixture and package notices. It creates
synthetic assemblies in a temporary directory to check current-output staging,
generated XR payloads, missing-game diagnostics, deployment and installer
publication opt-in, version matching, package metadata/checksums and rejection
without overwriting a previous package.
It records the installer's child publication commands instead of executing them.
It never builds or installs the runtime mod or needs game/native binaries.

A passing Linux run does not prove Windows passed; both matrix results need to
be checked in GitHub Actions. Local test output cannot establish that a hosted
workflow ran successfully.

## Optional local assembly contracts

After building the runtime locally against your installed game, explicitly opt
into its compatibility checks:

```sh
python tools/verify.py contracts \
  --plugin /path/to/built/NOVR.dll \
  --managed /path/to/NuclearOption_Data/Managed
```

This reads the supplied assemblies with Mono.Cecil. It runs the core checks
plus the embedded asset and patch/field compatibility checks. Reports are kept
separately under `artifacts/verification/contracts/`. It does not launch the
game, install a package, send game input, or upload local assemblies. Do not add
private game files or hardcoded installation paths to CI to make this check run.
`--suite` and `--list` apply only to portable verification; contracts always runs
the complete core/assembly contract program.

The SDK 10 package-safety check can also run locally with
`python tests/Installer/check_build.py /path/to/sdk10/dotnet`. It remains
separate from the SDK 8 portable command and the local assembly contracts.

## Runtime evidence still needed

The [FS-20 interaction matrix](FS20_INTERACTION_TEST_MATRIX.md) is a historical
record for the retired 0.4.7.5 replacement-panel experiment, not a current runtime
acceptance checklist. Its private probes and removed MFD harness are not run by
the portable command.

Portable checks and assembly contracts do not prove stereo appearance, rendered
occlusion, interaction comfort, haptic feel, multiplayer behavior or frame-time
performance. Verify those in the running game with a clearly recorded build,
aircraft, settings and device path. Keep synthetic interaction tests isolated
from online sessions, restore their settings afterward and remove temporary
diagnostic plugins before a normal play session.
