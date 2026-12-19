#!/usr/bin/env python3
"""Compare two completed NOVR cockpit captures.

Set NOVR_BENCHMARK=proton or NOVR_BENCHMARK=native before launching each build.
Give matched runs the same NOVR_BENCHMARK_SCENARIO label. Fly the same mission
and route continuously in the cockpit. Menus or lost tracking restart warmup.

NOVR_BENCHMARK_WARMUP defaults to 30 seconds (0–900).
NOVR_BENCHMARK_DURATION defaults to 120 seconds (1–900).
NOVR_BENCHMARK_DIR defaults to BepInEx/NOVR-benchmarks in each game install.
Wait for the saved CSV before quitting. Omit NOVR_BENCHMARK for ordinary play.

For --foveated, record --gaze-baseline first, then --foveated on the same
native player. Fixed VRS is reported separately on regular Proton/native
comparisons. Both modes flag stereo attachment coverage below 95%.
"""
import argparse
import csv
from datetime import datetime, timezone
import math
from pathlib import Path


def percentile(ordered, fraction):
    """Linear interpolation at zero-based position (n - 1) * fraction."""
    position = (len(ordered) - 1) * fraction
    index = int(position)
    return ordered[index] + (ordered[math.ceil(position)] - ordered[index]) * (position - index)


def load(path):
    values = []
    elapsed = 0
    previous = None
    metadata = None
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = csv.reader(stream, strict=True)
        header = next(rows, [])
        required = {"run", "scenario", "warmup_s", "duration_s", "clock_hz", "platform", "game",
                    "novr", "unity", "aircraft", "mission", "gpu", "graphics_api", "xr_provider",
                    "headset", "stereo", "eye_width", "eye_height", "refresh_hz", "changed_at_end"}
        if (not required.issubset(header) or len(set(header)) != len(header)
                or header[-4:] != ["frame", "elapsed_ticks", "interval_ticks", "frame_ms"]):
            raise ValueError(f"{path}: unrecognized NOVR capture header")
        for number, row in enumerate(rows, 2):
            if len(row) != len(header):
                raise ValueError(f"{path}:{number}: incomplete row")
            if metadata is None:
                metadata = row[:-4]
                info = dict(zip(header[:-4], metadata))
                mode = info.get("benchmark_mode")
                if mode in ("proton", "proton-vulkan"):
                    expected_api = "Vulkan" if mode == "proton-vulkan" else "Direct3D11"
                    if info["run"] != "proton" or info["platform"] != "WindowsPlayer" or info["graphics_api"] != expected_api:
                        raise ValueError(f"{mode} requires a Windows player capture using {expected_api}.")
                if info.get("simulated", "0") != "0" or any(
                        marker in info.get(key, "").lower()
                        for key in ("headset", "xr_runtime", "xr_manifest")
                        for marker in ("simulated", "simulator", "mockxr", "mock_hmd")):
                    raise ValueError("Simulated or mock captures are excluded from headset comparisons.")
                hz = int(info["clock_hz"])
                target = int(info["duration_s"]) * hz
                if hz <= 0 or target <= 0 or int(info["warmup_s"]) < 0:
                    raise ValueError(f"{path}: invalid sampling window")
                if int(info["eye_width"]) <= 0 or int(info["eye_height"]) <= 0:
                    raise ValueError(f"{path}: no active eye textures")
            elif row[:-4] != metadata:
                raise ValueError(f"{path}:{number}: run metadata changed")
            frame, end, ticks = map(int, row[-4:-1])
            ms = 1000 * ticks / hz
            if (ticks <= 0 or end != elapsed + ticks or elapsed >= target
                    or previous is not None and frame != previous + 1
                    or not math.isclose(float(row[-1]), ms, rel_tol=1e-10, abs_tol=0.000001)):
                raise ValueError(f"{path}:{number}: inconsistent frame sequence, interval or duration")
            previous, elapsed = frame, end
            values.append(ms)
    if not values or elapsed < target:
        raise ValueError(f"{path}: empty or truncated capture")
    values.sort()
    stats = {"Average FPS": len(values) * hz / elapsed}
    for p in (50, 95, 99):
        stats[f"p{p} ms"] = percentile(values, p / 100)
    stats["Longest ms"] = values[-1]
    if info["refresh_hz"]:
        refresh = float(info["refresh_hz"])
        if not math.isfinite(refresh) or refresh <= 0:
            raise ValueError(f"{path}: invalid headset refresh rate")
        stats["slow"] = sum(ms > 1500 / refresh for ms in values)
    return info, stats, len(values), elapsed / hz


def stereo_coverage(info, intervals, issues, label="Stereo VRS"):
    raw = info.get("vrs_stereo_frames", "").strip()
    if not raw:
        issues.append("Missing stereo attachment count. VRS use is unverified.")
        return f"{label} coverage unknown across {intervals} measured intervals."
    if not raw.isascii() or not raw.isdecimal():
        raise ValueError("vrs_stereo_frames must be a nonnegative integer.")
    frames = int(raw)
    if frames > intervals:
        issues.append("Stereo attachment count exceeds measured intervals. Coverage is inconsistent.")
        return f"{label} coverage invalid ({frames} attachments / {intervals} measured intervals)."
    ratio = frames / intervals
    if not frames:
        issues.append("No stereo VRS attachments were recorded. This run cannot establish a VRS performance effect.")
    elif ratio < .95:
        issues.append("Low stereo coverage (below 95%). The trial mixes intervals with and without VRS attachments.")
    return f"{label} coverage · {frames} / {intervals} measured intervals ({ratio:.2%})."


def fixed_vrs(info):
    return info.get("foveation", "").startswith("Fixed VRS")


def fixed_coverage(info, intervals, issues):
    if "unavailable" in info["foveation"].lower():
        issues.append("Fixed VRS reported unavailable at the start of the measurement.")
    return stereo_coverage(info, intervals, issues, "Fixed VRS")


OBSERVATIONS = {"mirror_frames", "shared_shadow_frames", "reduced_cloud_passes",
                "tactical_renders", "tactical_cpu_ms", "tactical_skips",
                "target_renders", "target_cpu_ms", "target_skips", "target_ui_renders", "target_ui_cpu_ms"}


def render_observations(info, intervals, issues):
    """Only fixed labels and validated numbers here, also used by local diagnostics."""
    if not OBSERVATIONS.intersection(info):
        return []
    if not OBSERVATIONS.issubset(info):
        issues.append("Incomplete rendering counters. Check that both players use the same build.")
        return []
    counts = {}
    for key in OBSERVATIONS:
        raw = info[key]
        if key.endswith("_ms"):
            counts[key] = float(raw)
            if not math.isfinite(counts[key]) or counts[key] < 0:
                raise ValueError(f"Invalid duration for {key}.")
        elif raw.isascii() and raw.isdecimal():
            counts[key] = int(raw)
        else:
            raise ValueError(f"Invalid counter for {key}.")
    for key, flag, name in (("mirror_frames", "mirror_override", "desktop mirror"),
                            ("shared_shadow_frames", "shared_shadows_requested", "shared shadows")):
        if counts[key] > intervals:
            issues.append(f"The {name} counter exceeds measured intervals.")
        elif info.get(flag) == "True" and counts[key] < .95 * intervals:
            issues.append(f"Requested {name} active in fewer than 95% of intervals.")
        elif info.get(flag) == "False" and counts[key]:
            issues.append(f"Unexpected {name} activity with the option off.")
    if info.get("lighter_clouds_requested") == "True" and not counts["reduced_cloud_passes"]:
        issues.append("No reduced cloud passes recorded. Check single-player weather and cloud quality.")
    if not counts["tactical_renders"]:
        issues.append("No tactical camera renders recorded. Check aircraft instruments and tracking.")
    if info.get("half_rate_screens") == "True" and not counts["tactical_skips"]:
        issues.append("Half-rate screens enabled but no tactical updates were skipped.")
    if counts["tactical_skips"] and counts["tactical_renders"] + counts["tactical_skips"] > 1.05 * intervals:
        issues.append("Tactical renders plus skip requests exceed interval count. Half-rate operation is unverified.")
    cameras = []
    for key, name in (("tactical", "tactical"), ("target", "target"), ("target_ui", "target UI")):
        rendered = counts[key + "_renders"]
        skipped = "" if key == "target_ui" else f", {counts[key + '_skips']} skipped"
        elapsed = f", {counts[key + '_cpu_ms'] / rendered:.3f} ms" if rendered else ""
        cameras.append(f"{name} {rendered}{skipped}{elapsed}")
    return [f"NOVR mirror {counts['mirror_frames']}/{intervals} · shared shadows {counts['shared_shadow_frames']}/{intervals} · "
            f"reduced cloud passes {counts['reduced_cloud_passes']}",
            "Camera renders and mean CPU elapsed per render · " + " · ".join(cameras)]


def compare(proton, native, *, foveated=False, fixed=False, expect_version=None):
    if fixed and foveated:
        raise ValueError("Choose either --fixed or --foveated.")
    a, b = load(proton), load(native)
    issues = []
    if expect_version and any(run[0]["novr"] != expect_version for run in (a, b)):
        raise ValueError(f"Use captures from NOVR {expect_version} for this comparison.")
    paired = ("gaze-baseline", "foveated") if foveated else ("proton", "native")
    if fixed:
        player = a[0]["run"]
        platforms = {"proton": "WindowsPlayer", "native": "LinuxPlayer"}
        if player not in platforms or any(info["run"] != player or info["platform"] != platforms[player]
                                          for info, *_ in (a, b)):
            raise ValueError("--fixed requires two captures from the same player and platform.")
        if a[0].get("foveation") != "Off" or a[0].get("vrs_stereo_frames") or not fixed_vrs(b[0]):
            raise ValueError("Supply the VRS-off baseline first and the fixed VRS trial second.")
        if a[0]["graphics_api"] != b[0]["graphics_api"]:
            raise ValueError("--fixed requires the same graphics backend in both recordings.")
        mode = "proton-vulkan" if player == "proton" and a[0]["graphics_api"] == "Vulkan" else player
        paired = (mode, mode)
    # Keep old 0.5.0.8 files readable with the previous launchers. Never
    # silently compare the new tracking-enabled trial with a no-tracking run.
    tagged = any("benchmark_mode" in run[0] or run[0]["novr"] == "0.5.0.9" for run in (a, b))
    if tagged and tuple(run[0].get("benchmark_mode") for run in (a, b)) != paired:
        raise ValueError(f"Expected {paired[0]} first and {paired[1]} second. Check capture modes.")
    if tagged:
        for tag, (info, _, _, _) in zip(paired, (a, b)):
            if "gaze_requested" in info and (info["gaze_requested"] == "True") != foveated:
                raise ValueError(f"Unexpected gaze setting for {tag}.")
            # vrs_requested describes the launch-time gaze experiment. A fixed
            # preset selected in the headset is identified by its status string.
            if not fixed_vrs(info) and "vrs_requested" in info and (info["vrs_requested"] == "True") != (tag == "foveated"):
                raise ValueError(f"Unexpected VRS setting for {tag}.")
            if info.get("completed_utc"):
                when = datetime.strptime(info["completed_utc"], "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc)
                age = (datetime.now(timezone.utc) - when).total_seconds()
                if age > 86400 or age < -60:
                    issues.append(f"{tag} capture time is over a day old or in the future. Confirm this is the intended file.")
    if fixed:
        headings = ("VRS off", "Fixed VRS")
        direction = f"Change is the fixed VRS trial relative to VRS off on {paired[0]}."
    elif foveated:
        if any(run[0]["run"] != "native" or run[0]["platform"] != "LinuxPlayer" for run in (a, b)):
            raise ValueError("--foveated requires two native Linux captures.")
        if not a[0].get("foveation", "").startswith("Off") or a[0].get("vrs_stereo_frames"):
            raise ValueError("Supply the native gaze baseline with no VRS request first.")
        if tagged and "gaze=Tracked" not in a[0]["foveation"]:
            issues.append("The baseline did not confirm tracked gaze at the start. Recheck calibration and eye tracking.")
        if tagged and not all(run[0].get("provider_sha256") for run in (a, b)):
            issues.append("Cannot verify that both runs used the same LinuxXR provider binary.")
        if not b[0].get("foveation", "").startswith("Gaze VRS"):
            raise ValueError("The second native capture must identify a Gaze VRS trial.")
        if "unavailable" in b[0]["foveation"].lower():
            issues.append("The trial reported Gaze VRS unavailable at the start of the measurement.")
        headings = ("VRS off", "VRS trial")
        direction = "Change is the native VRS trial relative to native with VRS off."
    else:
        if (a[0]["run"], b[0]["run"]) != ("proton", "native"):
            raise ValueError("Supply the Proton capture first and the native Linux capture second.")
        if (a[0]["platform"], b[0]["platform"]) != ("WindowsPlayer", "LinuxPlayer"):
            raise ValueError("Expected a Windows player under Proton and a native Linux player.")
        if any(run[0].get("foveation", "").startswith("Gaze VRS") for run in (a, b)):
            raise ValueError("Use --foveated for the separate native gaze trial.")
        headings = ("Proton", "Native")
        direction = "Change is native relative to Proton."
    lines = ["Unity cockpit frame timing", f"{'':14} {headings[0]:>12} {headings[1]:>12} {'Change':>10}",
             f"{'Intervals':14} {a[2]:12} {b[2]:12}", f"{'Seconds':14} {a[3]:12.3f} {b[3]:12.3f}"]
    for key, baseline in a[1].items():
        if key == "slow":
            continue
        candidate = b[1][key]
        lines.append(f"{key:14} {baseline:12.3f} {candidate:12.3f} {candidate / baseline - 1:+10.2%}")
    lines.append(direction + " Higher FPS and lower frame times are better.")
    if foveated:
        lines.append(stereo_coverage(b[0], b[2], issues))
    has_fixed = any(fixed_vrs(run[0]) for run in (a, b))
    if foveated or has_fixed:
        lines.append("Coverage counts both-eye attachments. It cannot verify hardware shading rates or image quality.")
    for heading, (data, stats, count, _) in zip(headings, (a, b)):
        label = heading if foveated or fixed else data["run"]
        runtime = data.get("xr_runtime") or data.get("xr_manifest") or "runtime unknown"
        lines.append(f"\n{label} · {data['platform']} · Unity {data['unity']} · "
                     f"game {data['game']} · NOVR {data['novr']}")
        if data.get("completed_utc"):
            lines.append(f"  Recorded {data['completed_utc']} · {data['benchmark_mode']}")
        lines.append(f"  {data['graphics_api']} · {data['gpu']} · {data.get('driver', '')}")
        lines.append(f"  {data['xr_provider'] or 'XR'} · {runtime} {data.get('xr_version', '')} · "
                     f"{data['headset'] or 'headset unknown'} · {data['refresh_hz'] or '?'} Hz · {data['stereo']}")
        lines.append(f"  Eye texture {data['eye_width']}x{data['eye_height']} · "
                     f"URP scale {data.get('urp_scale') or '?'} · desktop {data.get('desktop') or '?'} · "
                     f"foveation {data.get('foveation') or '?'}")
        if fixed_vrs(data):
            warnings = []
            lines.append("  " + fixed_coverage(data, count, warnings))
            issues.extend(f"{label} · {warning}" for warning in warnings)
        lines.append(f"  {data['mission'] or 'mission unknown'} · {data['aircraft'] or 'aircraft unknown'} · "
                     f"{data['scenario'] or 'scenario unspecified'} · {data['warmup_s']}s warmup")
        if tagged:
            lines.append(f"  XR passes {data.get('xr_passes') or '?'} · eye MSAA {data.get('eye_msaa') or '?'} · "
                         f"mirror override {data.get('mirror_override') or '?'} · physical HUD {data.get('physical_hud') or '?'} · "
                         f"half-rate screens {data.get('half_rate_screens') or '?'}")
            lines.append(f"  Render threading {data.get('render_thread') or '?'} · managed collections {data.get('gc_collections', '?')}")
            if "volumetric_cloud_quality" in data:
                lines.append(f"  Cloud quality {data['volumetric_cloud_quality']} · lighter clouds requested {data.get('lighter_clouds_requested')} · "
                             f"shared shadows requested {data.get('shared_shadows_requested')} · far clip {data.get('far_clip_m') or '?'} m")
            warnings = []
            lines.extend("  " + line for line in render_observations(data, count, warnings))
            issues.extend(f"{label} · {warning}" for warning in warnings)
        if "slow" in stats:
            lines.append(f"  {stats['slow']} / {count} intervals ({stats['slow'] / count:.2%}) longer than "
                         f"1.5 refresh periods ({1500 / float(data['refresh_hz']):.2f} ms)")
        if data["changed_at_end"]:
            issues.append(f"{label} settings changed during capture: {data['changed_at_end']}")
        missing = [key for key in ("aircraft", "mission", "headset", "refresh_hz", "urp_scale", "scenario")
                   if not data.get(key)]
        if missing:
            issues.append(f"{label} unknown: {', '.join(missing)}")
        if count < 100:
            issues.append(f"{label} has fewer than 100 intervals. p99 is especially uncertain.")
    # Different platforms, APIs and providers are intrinsic to this comparison.
    # Leave those visible above, without mistaking them for workload changes.
    implementation = {"run", "platform", "clock_hz", "changed_at_end", "benchmark_mode", "completed_utc",
                      "gc_collections", "vrs_stereo_frames"}
    if foveated or fixed:
        implementation.update(("foveation", "vrs_requested"))
    else:
        implementation.update(("graphics_api", "driver", "xr_provider", "xr_runtime", "xr_version", "xr_manifest", "provider_sha256", "render_thread"))
        if has_fixed:
            implementation.add("foveation")
            first, second = [run[0].get("foveation", "").removesuffix(" unavailable") or "unknown" for run in (a, b)]
            if first != second:
                issues.append(f"Fixed VRS settings differ: {first} → {second}. Match the preset and center scale.")
    if a[0].get("launch_config_sha256") != b[0].get("launch_config_sha256"):
        issues.append("Pre-launch NOVR config entries differ. Confirm only the intended fixed VRS settings changed."
                      if fixed else "Pre-launch NOVR config entries differ. This can include missing defaults or unrelated controls. Check measured settings.")
    if all(OBSERVATIONS.issubset(run[0]) for run in (a, b)):
        first, second = [(int(run[0]["target_renders"]) + int(run[0]["target_skips"])) / run[2] for run in (a, b)]
        if abs(first - second) > .10:
            issues.append(f"Target camera activity differs ({first:.0%} vs {second:.0%}). Match target locks and landing camera use.")
    implementation.add("launch_config_sha256")
    for key in sorted((a[0].keys() | b[0].keys()) - implementation - OBSERVATIONS):
        if a[0].get(key) != b[0].get(key):
            issues.append(f"{key}: {a[0].get(key) or '?'} → {b[0].get(key) or '?'}")
    lines.append("\nComparability warnings" if issues else "\nRecorded workload settings match.")
    lines.extend(f"  - {item}" for item in issues)
    lines.extend([
        "FPS = intervals / elapsed seconds. Percentiles interpolate sorted intervals at (n - 1) × p.",
        "LateUpdate spacing includes stalls and runtime pacing. It cannot measure headset delivery,",
        "reprojection, input latency or GPU time. XR manifest names are hints when runtime queries are unavailable.",
        "Confirm identical hardware, route, weather, AI load, refresh rate and compositor settings.",
        "Metadata samples the start and end. Repeat alternating runs before attributing a difference to " +
        ("VRS." if foveated or fixed else "Proton.")
    ])
    return "\n".join(lines)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    modes = parser.add_mutually_exclusive_group()
    modes.add_argument("--foveated", action="store_true", help="Compare native Linux with VRS off against a native Gaze VRS trial.")
    modes.add_argument("--fixed", action="store_true", help="Compare OFF.csv FIXED.csv from the same native or Proton player.")
    parser.add_argument("--expect-version", help="Reject captures from any other NOVR version.")
    parser.add_argument("baseline", type=Path, help="Proton CSV or the VRS-off baseline.")
    parser.add_argument("trial", type=Path, help="Native CSV or the VRS trial.")
    args = parser.parse_args()
    try:
        print(compare(args.baseline, args.trial, foveated=args.foveated, fixed=args.fixed, expect_version=args.expect_version))
    except (OSError, ValueError, csv.Error, OverflowError) as error:
        parser.error(str(error))


if __name__ == "__main__":
    main()
