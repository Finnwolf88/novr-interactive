using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace NOVR.Rendering;

// Keep just one timestamp per eligible LateUpdate. No formatting, logging,
// file IO, or growing collections in the timed section.
internal sealed class CockpitBenchmarkSeries
{
    internal enum Step { Waiting, Prepare, Sampling, Complete }
    internal readonly string Run, DirectoryPath, Scenario, Mode;
    private readonly bool _simulated;
    internal readonly int Warmup, Duration;
    private readonly long _hz;
    private readonly long[] _ticks;
    private int _lastFrame, _aircraft, _count;
    private long _warmStart, _lastTick;
    private bool _warming, _prepared;

    internal static CockpitBenchmarkSeries? Read(Func<string, string?> env, string bepInExRoot, long frequency)
    {
        var run = env("NOVR_BENCHMARK");
        if (string.IsNullOrWhiteSpace(run) || run == "0")
            return null;
        if (run is not ("proton" or "native"))
            throw new ArgumentException("NOVR_BENCHMARK must be proton or native.");
        int Seconds(string key, int fallback, int minimum)
        {
            var value = env(key);
            if (string.IsNullOrEmpty(value))
                return fallback;
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) ||
                seconds < minimum || seconds > 900)
                throw new ArgumentException($"{key} must be {minimum} to 900 whole seconds.");
            return seconds;
        }
        var directory = env("NOVR_BENCHMARK_DIR");
        var mode = run == "proton" || env("NOVR_LINUX_FOVEATION") != "1" ? run :
            env("NOVR_LINUX_VRS") == "1" ? "foveated" : "gaze-baseline";
        var requested = env("NOVR_BENCHMARK_MODE");
        if (run == "proton" && env("NOVR_PROTON_VULKAN") == "1")
        {
            if (requested != "proton-vulkan")
                throw new ArgumentException("Proton Vulkan requires its own proton-vulkan benchmark mode.");
            mode = "proton-vulkan";
        }
        if (!string.IsNullOrEmpty(requested) && requested != mode)
            throw new ArgumentException("Requested benchmark, renderer and eye tracking flags do not match.");
        var simulated = env("NOVR_BENCHMARK_SIMULATED") == "1" || env("XRT_SIMULATED") == "1" ||
            SimulationName(env("XR_RUNTIME_JSON")) || SimulationName(env("LINUXXR_RUNTIME"));
        return new CockpitBenchmarkSeries(run, string.IsNullOrWhiteSpace(directory)
                ? Path.Combine(bepInExRoot, "NOVR-benchmarks") : directory!,
            env("NOVR_BENCHMARK_SCENARIO") ?? "", mode, simulated, frequency,
            Seconds("NOVR_BENCHMARK_WARMUP", 30, 0), Seconds("NOVR_BENCHMARK_DURATION", 120, 1));
    }

    internal void ValidatePlayer(string platform, string graphics)
    {
        var expected = Mode == "proton" ? "Direct3D11" : "Vulkan";
        if (platform != (Run == "proton" ? "WindowsPlayer" : "LinuxPlayer") || graphics != expected)
            throw new ArgumentException($"Benchmark mode {Mode} requires {expected} on the matching player, got {platform}/{graphics}.");
    }

    private static bool SimulationName(string? identifier)
    {
        if (string.IsNullOrEmpty(identifier)) return false;
        var value = identifier!.Replace('\\', '/').ToLowerInvariant();
        return value.Contains("simulated") || value.Contains("simulator") || value.Contains("/mock/") ||
            value.Contains("mockxr") || value.Contains("mock_hmd");
    }

    private CockpitBenchmarkSeries(string run, string directory, string scenario, string mode, bool simulated,
        long hz, int warmup, int duration)
    {
        if (hz <= 0 || hz > long.MaxValue / 900)
            throw new ArgumentOutOfRangeException(nameof(hz));
        Run = run;
        Mode = mode;
        _simulated = simulated;
        DirectoryPath = Path.GetFullPath(directory);
        Scenario = scenario;
        Warmup = warmup;
        Duration = duration;
        _hz = hz;
        _ticks = new long[duration * 512 + 1];
    }

    internal void Interrupt()
    {
        _warming = _prepared = false;
        _count = 0;
    }

    // A menu, a different aircraft, a missing Unity frame or a clock
    // discontinuity invalidates the entire segment. A long frame is a real
    // hitch, never an excuse to discard a slow observation.
    internal Step Sample(int frame, long tick, int aircraft)
    {
        if (!_warming || frame != _lastFrame + 1 || _aircraft != aircraft || tick <= _lastTick)
        {
            Interrupt();
            _warming = true;
            _aircraft = aircraft;
            _warmStart = tick;
        }
        _lastTick = tick;
        _lastFrame = frame;
        if (tick - _warmStart < Warmup * _hz)
            return Step.Waiting;
        if (!_prepared)
        {
            _prepared = true;
            return Step.Prepare; // Collect metadata now. Start timing next frame.
        }
        if (_count == _ticks.Length)
            throw new InvalidOperationException("Cockpit sampling exceeded the 512 FPS buffer.");
        _ticks[_count++] = tick;
        return tick - _ticks[0] >= Duration * _hz ? Step.Complete : Step.Sampling;
    }

    // Only called after completion. The worker owns immutable snapshots,
    // never a Unity object. A .csv name is published only after a full close.
    internal string Write(Dictionary<string, string> metadata)
    {
        if (_count < 2 || _ticks[_count - 1] - _ticks[0] < Duration * _hz)
            throw new InvalidOperationException("Incomplete benchmark.");
        var culture = CultureInfo.InvariantCulture;
        var now = DateTime.UtcNow;
        var stamp = now.ToString("yyyyMMdd-HHmmss-fff", culture);
        var simulated = _simulated || metadata.TryGetValue("headset", out var headset) && SimulationName(headset) ||
            metadata.TryGetValue("xr_runtime", out var runtime) && SimulationName(runtime);
        var destination = simulated ? Path.Combine(DirectoryPath, "simulated") : DirectoryPath;
        Directory.CreateDirectory(destination);
        var path = Path.Combine(destination, $"novr-{Run}-{stamp}-{Guid.NewGuid().ToString("N").Substring(0, 8)}.csv");
        var header = new StringBuilder("run,scenario,warmup_s,duration_s,clock_hz,benchmark_mode,simulated,completed_utc");
        var prefix = new StringBuilder(Run).Append(',').Append(Cell(Scenario)).Append(',')
            .Append(Warmup.ToString(culture)).Append(',').Append(Duration.ToString(culture)).Append(',').Append(_hz.ToString(culture))
            .Append(',').Append(Mode).Append(',').Append(simulated ? "1" : "0").Append(',').Append(now.ToString("s", culture)).Append('Z');
        foreach (var item in metadata)
        {
            header.Append(',').Append(item.Key);
            prefix.Append(',').Append(Cell(item.Value));
        }
        var common = prefix.Append(',').ToString();
        try
        {
            using (var file = new StreamWriter(path + ".tmp", false, new UTF8Encoding(false), 65536))
            {
                file.WriteLine(header.Append(",frame,elapsed_ticks,interval_ticks,frame_ms").ToString());
                for (var i = 1; i < _count; i++)
                {
                    var interval = _ticks[i] - _ticks[i - 1];
                    file.Write(common);
                    file.WriteLine(string.Format(culture, "{0},{1},{2},{3:F6}",
                        _lastFrame - (_count - 1 - i), _ticks[i] - _ticks[0], interval, interval * 1000d / _hz));
                }
            }
            File.Move(path + ".tmp", path);
            return path;
        }
        finally
        {
            if (File.Exists(path + ".tmp"))
                File.Delete(path + ".tmp");
        }
    }

    private static string Cell(string text)
    {
        // Scenario and mission names may be supplied by users. Keep one CSV
        // record per line and avoid spreadsheet formulas in shared captures.
        text = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (text.Length > 0 && "=+-@".IndexOf(text[0]) >= 0 &&
            !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
