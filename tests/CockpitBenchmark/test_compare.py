"""Run with python3 tests/CockpitBenchmark/test_compare.py from the checkout."""
import csv
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools"))
import compare_cockpit as report


class CompareTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        tmp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(tmp.cleanup)
        cls.folder = Path(tmp.name)
        subprocess.run(["dotnet", "run", "--project", str(Path(__file__).parent),
                        "--", "--fixtures", tmp.name], cwd=ROOT, check=True)
        cls.proton, = cls.folder.glob("novr-proton-*.csv")
        cls.native, = cls.folder.glob("novr-native-*.csv")

    def altered(self, change):
        path = self.folder / "changed.csv"
        with self.native.open(encoding="utf-8", newline="") as source:
            rows = list(csv.reader(source))
        change(rows)
        with path.open("w", encoding="utf-8", newline="") as out:
            csv.writer(out).writerows(rows)
        return path

    def capture(self, source, name, status, coverage=None, **changes):
        path = self.folder / name
        with source.open(encoding="utf-8", newline="") as stream:
            rows = list(csv.DictReader(stream))
        for row in rows:
            row["foveation"] = status
            row["gaze_requested"] = row["vrs_requested"] = "False"
            if coverage is None:
                row.pop("vrs_stereo_frames", None)
            else:
                row["vrs_stereo_frames"] = coverage
            row.update(changes)
        fields = [key for key in rows[0] if key not in ("frame", "elapsed_ticks", "interval_ticks", "frame_ms")]
        fields += ["frame", "elapsed_ticks", "interval_ticks", "frame_ms"]
        with path.open("w", encoding="utf-8", newline="") as out:
            writer = csv.DictWriter(out, fields)
            writer.writeheader()
            writer.writerows(rows)
        return path

    def native_capture(self, name, status, coverage=None, **changes):
        settings = dict(benchmark_mode="gaze-baseline" if status.startswith("Off") else "foveated",
                        gaze_requested="True", vrs_requested=str(not status.startswith("Off")),
                        provider_sha256="same-provider")
        settings.update(changes)
        return self.capture(self.native, name, status, coverage, **settings)

    def test_fixed_vrs_coverage(self):
        status = "Fixed VRS Balanced 100%"
        proton = self.capture(self.proton, "first.csv", status, "95")
        native = self.capture(self.native, "second.csv", status, "100")
        result = report.compare(proton, native)
        self.assertIn("Fixed VRS coverage · 95 / 100 measured intervals (95.00%)", result)
        self.assertIn("Fixed VRS coverage · 100 / 100 measured intervals (100.00%)", result)
        self.assertIn("Recorded workload settings match.", result)
        self.assertNotIn("vrs_stereo_frames:", result)
        self.assertNotIn("Gaze VRS", result)
        for frames, warning in [(None, "Missing stereo"), ("", "Missing stereo"), ("0", "No stereo"),
                                ("94", "Low stereo coverage"), ("101", "exceeds measured intervals")]:
            with self.subTest(frames=frames):
                result = report.compare(proton, self.capture(self.native, "second.csv", status, frames))
                self.assertIn(warning, result)
                self.assertNotIn("settings match", result)
        for frames in ("-1", "NaN", "4.2"):
            with self.subTest(frames=frames), self.assertRaises(ValueError):
                report.compare(self.capture(self.proton, "bad.csv", status, frames), native)

    def test_fixed_vrs_preset_and_mode(self):
        status = "Fixed VRS Balanced 100%"
        proton = self.capture(self.proton, "first.csv", status, "100")
        for other in ("Fixed VRS Balanced 75%", "Fixed VRS Mild 100%", "Off"):
            with self.subTest(other=other):
                native = self.capture(self.native, "second.csv", other, "" if other == "Off" else "99")
                result = report.compare(proton, native)
                self.assertIn(f"Fixed VRS settings differ: {status} → {other}", result)
                self.assertNotIn("settings match", result)
        native = self.capture(self.native, "second.csv", status + " unavailable", "0")
        result = report.compare(proton, native)
        self.assertIn("native · Fixed VRS reported unavailable", result)
        self.assertIn("native · No stereo VRS attachments", result)
        self.assertNotIn("Fixed VRS settings differ", result)
        with self.assertRaises(ValueError):
            report.compare(proton, self.capture(self.native, "mixed.csv", "Gaze VRS", "99"))
        with self.assertRaises(ValueError):
            report.compare(self.native_capture("before.csv", "Off", ""),
                           self.native_capture("mixed.csv", status, "100"), foveated=True)

    def test_fixed_same_player_cli(self):
        for source in (self.proton, self.native):
            baseline = self.capture(source, "baseline.csv", "Off", "")
            trial = self.capture(source, "fixed.csv", "Fixed VRS Balanced 100%", "99")
            result = subprocess.run([sys.executable, report.__file__, "--fixed", baseline, trial],
                                    text=True, capture_output=True, check=True).stdout
            self.assertIn("Fixed VRS coverage · 99 / 100", result)
            self.assertIn("Recorded workload settings match.", result)
            self.assertNotIn("Fixed VRS settings differ", result)
            self.assertNotIn("difference to Proton", result)
            with self.assertRaises(ValueError):
                report.compare(baseline, trial)
        trial = self.capture(self.native, "unsupported.csv", "Fixed VRS Mild 100% unavailable", "0",
                             provider_sha256="other")
        result = report.compare(baseline, trial, fixed=True)
        for text in ("reported unavailable", "No stereo", "provider_sha256:"):
            self.assertIn(text, result)

    def test_proton_vulkan_isolated(self):
        vk = dict(benchmark_mode="proton-vulkan", graphics_api="Vulkan")
        status = "Fixed VRS Balanced 100%"
        off = self.capture(self.proton, "vkoff.csv", "Off", "", **vk)
        on = self.capture(self.proton, "vkon.csv", status, "98", **vk)
        output = report.compare(off, on, fixed=True)
        self.assertIn("VRS off on proton-vulkan", output)
        self.assertIn("Fixed VRS coverage · 98 / 100", output)
        self.assertIn("Recorded workload settings match.", output)
        with self.assertRaises(ValueError):
            report.compare(off, self.native)
        dx = self.capture(self.proton, "dx.csv", "Off", "")
        with self.assertRaises(ValueError):
            report.compare(dx, on, fixed=True)
        for options in [dict(benchmark_mode="proton-vulkan"), dict(graphics_api="Vulkan"),
                        dict(**vk, platform="LinuxPlayer"), dict(**vk, run="native")]:
            with self.subTest(options=options), self.assertRaises(ValueError):
                report.load(self.capture(self.proton, "bad.csv", status, "98", **options))

    def test_fixed_same_player_validation(self):
        status = "Fixed VRS Strong 90%"
        off = self.capture(self.native, "off.csv", "Off", "")
        trial = self.capture(self.native, "trial.csv", status, "100")
        bad = [(trial, off), (off, off), (trial, trial),
               (off, self.capture(self.native, "backend.csv", status, "99", graphics_api="other")),
               (self.capture(self.proton, "proton.csv", "Off", ""), trial),
               (self.capture(self.native, "unexpected.csv", "Off", "2"), trial),
               (off, self.capture(self.native, "wrong-platform.csv", status, "100", platform="WindowsPlayer")),
               (off, self.capture(self.native, "gaze.csv", "Gaze VRS", "100")),
               (off, self.capture(self.native, "wrong-mode.csv", status, "100", benchmark_mode="foveated"))]
        for a, b in bad:
            with self.subTest(a=a, b=b), self.assertRaises(ValueError):
                report.compare(a, b, fixed=True)
        with self.assertRaises(ValueError):
            report.compare(off, trial, fixed=True, foveated=True)

    def test_exact_rate_and_percentiles(self):
        info, stats, count, seconds = report.load(self.native)
        self.assertEqual((count, seconds), (100, 1))
        # Alternating 5/15 ms. Mean instantaneous FPS would incorrectly give 133.33.
        self.assertEqual(stats, {"Average FPS": 100, "p50 ms": 10, "p95 ms": 15, "p99 ms": 15,
                                 "Longest ms": 15, "slow": 0})
        self.assertEqual(info["scenario"], 'Synthetic test, "same route"')
        self.assertEqual(info["mission"], "'=Test  mission")
        self.assertEqual(report.percentile([1, 4, 10, 20, 60], .5), 10)
        self.assertAlmostEqual(report.percentile([1, 4, 10, 20, 60], .95), 52)
        self.assertAlmostEqual(report.percentile([1, 4, 10, 20, 60], .99), 58.4)
        self.assertAlmostEqual(report.percentile([1001], .99), 1001)

    def test_cli(self):
        result = subprocess.run([sys.executable, report.__file__, self.proton, self.native],
                                text=True, capture_output=True, check=True)
        self.assertIn("Recorded workload settings match.", result.stdout)
        self.assertIn("+50.00%", result.stdout)
        self.assertIn("reprojection", result.stdout)
        with self.assertRaises(ValueError):
            report.compare(self.native, self.proton)

    def test_mismatch_warnings(self):
        def mismatch(rows):
            for row in rows[1:]:
                row[rows[0].index("eye_width")] = "1500"
                row[rows[0].index("changed_at_end")] = "foveation"
                row[rows[0].index("refresh_hz")] = ""
        output = report.compare(self.proton, self.altered(mismatch))
        self.assertIn("eye_width: 2000 → 1500", output)
        self.assertIn("settings changed during capture: foveation", output)
        self.assertIn("native unknown: refresh_hz", output)
        self.assertNotIn("settings match", output)

    def test_partial_and_corrupt_data(self):
        for change in (lambda rows: rows.pop(), lambda rows: rows.pop(2), lambda rows: rows.clear(),
                       lambda rows: rows[1].pop(), lambda rows: rows[2].__setitem__(0, "proton"),
                       lambda rows: rows[2].__setitem__(-4, "400"), lambda rows: rows[1].__setitem__(-2, "0"),
                       lambda rows: rows[2].__setitem__(-1, "nan"), lambda rows: rows.append(rows[-1])):
            with self.subTest(change=change), self.assertRaises(ValueError):
                report.load(self.altered(change))

    def test_foveated_cli(self):
        before = self.native_capture("before.csv", "Off (eye input only), gaze=Tracked", "")
        after = self.native_capture("after.csv", "Gaze VRS requested (1x1/2x2)", "100")
        result = subprocess.run([sys.executable, report.__file__, "--foveated", before, after],
                                text=True, capture_output=True, check=True)
        self.assertIn("VRS off", result.stdout)
        self.assertIn("VRS trial", result.stdout)
        self.assertIn("100 / 100 measured intervals (100.00%)", result.stdout)
        self.assertIn("Recorded workload settings match.", result.stdout)
        self.assertNotIn("Proton", result.stdout)
        with self.assertRaises(ValueError):
            report.compare(before, after)

    def test_observation_integrity(self):
        trial = self.native_capture("after.csv", "Gaze VRS requested", "100", provider_sha256="different",
                                    refresh_hz="120", physical_hud="True", gc_collections="2")
        before = self.native_capture("before.csv", "Off (eye input only), gaze=Tracked", "", physical_hud="False",
                                     completed_utc="2021-01-01T01:02:03Z", gc_collections="7")
        output = report.compare(before, trial, foveated=True)
        self.assertIn("over a day old", output)
        self.assertIn("provider_sha256:", output)
        self.assertIn("physical_hud:", output)
        self.assertIn("50 / 100 intervals", output)
        self.assertNotIn("gc_collections:", output)
        self.assertIn("managed collections 2", output)
        for key, value in (("benchmark_mode", "native"), ("gaze_requested", "False"), ("vrs_requested", "True"),
                           ("simulated", "1"), ("headset", "Monado: Simulated HMD")):
            with self.subTest(key=key), self.assertRaises(ValueError):
                report.compare(self.native_capture("wrong.csv", "Off", "", **{key: value}), trial, foveated=True)
        with self.assertRaises(ValueError):
            report.compare(self.proton, self.native, expect_version="0.5.0.9")

    def test_render_observations(self):
        values = dict(tactical_renders="50", tactical_skips="50", tactical_cpu_ms="45",
                      target_renders="0", target_ui_renders="0", target_cpu_ms="0", target_ui_cpu_ms="0",
                      target_skips="0", half_rate_screens="True", mirror_override="False", mirror_frames="0",
                      reduced_cloud_passes="200", lighter_clouds_requested="True", shared_shadows_requested="True",
                      shared_shadow_frames="99", launch_config_sha256="matching-config")
        before = self.native_capture("before.csv", "Off gaze=Tracked", "", **values)
        values.update(tactical_cpu_ms="25", shared_shadow_frames="100")
        after = self.native_capture("after.csv", "Gaze VRS requested", "99", **values)
        result = report.compare(before, after, foveated=True)
        self.assertIn("tactical 50, 50 skipped, 0.500 ms", result)
        self.assertIn("NOVR mirror 0/100 · shared shadows 100/100 · reduced cloud passes 200", result)
        self.assertIn("Recorded workload settings match", result)
        values.update(tactical_renders="0", tactical_skips="0", shared_shadow_frames="0", mirror_frames="1",
                      reduced_cloud_passes="0", launch_config_sha256="changed-config")
        after = self.native_capture("after.csv", "Gaze VRS requested", "99", **values)
        result = report.compare(before, after, foveated=True)
        for text in ("No tactical camera renders", "no tactical updates", "No reduced cloud passes",
                     "Unexpected desktop mirror", "Requested shared shadows", "config entries differ"):
            self.assertIn(text, result)
        self.assertNotIn("changed-config", result)
        with self.assertRaises(ValueError):
            report.render_observations(dict(values, tactical_cpu_ms="nan"), 100, [])

    def test_legacy_pair(self):
        def legacy(rows):
            for key in ("benchmark_mode", "simulated", "completed_utc"):
                index = rows[0].index(key)
                for row in rows:
                    del row[index]
        old = self.altered(legacy)
        with old.open(encoding="utf-8", newline="") as stream:
            rows = list(csv.reader(stream))
        baseline = self.folder / "old-baseline.csv"
        candidate = self.folder / "old-trial.csv"
        for path, status, coverage in ((baseline, "Off", ""), (candidate, "Gaze VRS requested", "98")):
            with path.open("w", encoding="utf-8", newline="") as out:
                writer = csv.writer(out)
                for i, row in enumerate(rows):
                    extra = ["foveation", "vrs_stereo_frames"] if i == 0 else [status, coverage]
                    writer.writerow(row[:-4] + extra + row[-4:])
        self.assertIn("98.00%", report.compare(baseline, candidate, foveated=True))

    def test_foveated_coverage(self):
        before = self.native_capture("before.csv", "Off")
        for frames, warning in [(None, "Missing stereo"), ("", "Missing stereo"), ("0", "No stereo"),
                                ("94", "Low stereo coverage"), ("101", "exceeds measured intervals")]:
            with self.subTest(frames=frames):
                trial = self.native_capture("after.csv", "Gaze VRS requested", frames)
                output = report.compare(before, trial, foveated=True)
                self.assertIn(warning, output)
                self.assertIn("Comparability warnings", output)
                self.assertNotIn("settings match", output)
        trial = self.native_capture("after.csv", "Gaze VRS requested", "95", driver="alternate", changed_at_end="foveation")
        output = report.compare(before, trial, foveated=True)
        self.assertNotIn("Low stereo coverage", output)
        self.assertIn("95.00%", output)
        self.assertIn("VRS trial settings changed during capture", output)
        self.assertIn("driver:", output)
        unavailable = self.native_capture("after.csv", "Gaze VRS unavailable", "0")
        self.assertIn("reported Gaze VRS unavailable", report.compare(before, unavailable, foveated=True))

    def test_foveated_rejects_wrong_inputs(self):
        before = self.native_capture("before.csv", "Off", "")
        trial = self.native_capture("after.csv", "Gaze VRS requested", "100")
        bad_pairs = [(self.proton, trial), (trial, before), (before, before),
                     (before, self.native_capture("wrong.csv", "Gaze VRS requested", "100", platform="WindowsPlayer")),
                     (self.native_capture("bad-baseline.csv", "Off", "1"), trial)]
        for baseline, candidate in bad_pairs:
            with self.subTest(pair=(baseline, candidate)), self.assertRaises(ValueError):
                report.compare(baseline, candidate, foveated=True)
        for bad in ("-1", "NaN", "5.5"):
            with self.subTest(coverage=bad), self.assertRaises(ValueError):
                report.compare(before, self.native_capture("bad.csv", "Gaze VRS requested", bad), foveated=True)


if __name__ == "__main__":
    unittest.main()
