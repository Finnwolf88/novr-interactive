using System.Globalization;
using NOVR.Rendering;
using Step = NOVR.Rendering.CockpitBenchmarkSeries.Step;

var checks = 0;
void Check(bool pass, string message)
{
    if (!pass)
        throw new Exception(message);
    checks++;
}

var fixtures = args.Length == 2 && args[0] == "--fixtures";
var root = fixtures ? args[1] : Path.Combine(Path.GetTempPath(), "novr-perf-" + Guid.NewGuid().ToString("N"));
var env = new Dictionary<string, string>();
CockpitBenchmarkSeries? Read(long hz = 1000) => CockpitBenchmarkSeries.Read(env.GetValueOrDefault, root, hz);
try
{
    Check(Read() == null, "Sampling is opt-in");
    env["NOVR_BENCHMARK"] = "0";
    Check(Read() == null, "Explicit off does not allocate a series");
    env["NOVR_BENCHMARK"] = "proton";
    var series = Read()!;
    Check(series.Duration == 120 && series.Warmup == 30 &&
        series.DirectoryPath == Path.GetFullPath(Path.Combine(root, "NOVR-benchmarks")), "Default window and game-local destination");
    Check(!Directory.Exists(series.DirectoryPath), "Opt-in does not write anything while waiting");
    Check(series.Mode == "proton", "Proton capture has its own identity");
    series.ValidatePlayer("WindowsPlayer", "Direct3D11");
    void Reject(Action action, string message)
    {
        var failed = false;
        try { action(); } catch (ArgumentException) { failed = true; }
        Check(failed, message);
    }
    Reject(() => series.ValidatePlayer("WindowsPlayer", "Vulkan"), "Ordinary Proton excludes Vulkan fallback");
    env["NOVR_BENCHMARK_MODE"] = "proton-vulkan";
    Reject(() => Read(), "A Proton Vulkan tag requires the Vulkan renderer request");
    env["NOVR_PROTON_VULKAN"] = "1";
    var vk = Read()!;
    Check(vk.Run == "proton" && vk.Mode == "proton-vulkan", "Vulkan retains Proton identity and has a distinct mode");
    vk.ValidatePlayer("WindowsPlayer", "Vulkan");
    Reject(() => vk.ValidatePlayer("WindowsPlayer", "Direct3D11"), "A D3D fallback cannot masquerade as Vulkan");
    Reject(() => vk.ValidatePlayer("LinuxPlayer", "Vulkan"), "Proton Vulkan requires the Windows player");
    env.Remove("NOVR_BENCHMARK_MODE");
    Reject(() => Read(), "An untagged Vulkan launch never records into ordinary Proton");
    env.Remove("NOVR_PROTON_VULKAN");
    env["NOVR_BENCHMARK"] = "native";
    Check(Read()!.Mode == "native", "Ordinary native recording excludes eye polling");
    env["NOVR_LINUX_FOVEATION"] = "1";
    Check(Read()!.Mode == "gaze-baseline", "Gaze baseline requests eye tracking only");
    env["NOVR_LINUX_VRS"] = "1";
    Check(Read()!.Mode == "foveated", "Both flags identify the shading trial");
    env["NOVR_BENCHMARK_MODE"] = "native";
    var mismatch = false;
    try { _ = Read(); } catch (ArgumentException) { mismatch = true; }
    Check(mismatch, "Mismatched launcher and shading modes are rejected");
    env.Clear();
    env["NOVR_BENCHMARK"] = "proton";
    foreach (var (key, invalid) in new[] { ("NOVR_BENCHMARK_WARMUP", "-1"), ("NOVR_BENCHMARK_DURATION", "0"),
        ("NOVR_BENCHMARK_DURATION", "901"), ("NOVR_BENCHMARK_DURATION", "12.4"), ("NOVR_BENCHMARK", "../bad") })
    {
        env[key] = invalid;
        var rejected = false;
        try { _ = Read(); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "Reject unsafe or malformed option " + invalid);
        env.Remove(key);
    }
    env["NOVR_BENCHMARK"] = "proton";
    env["NOVR_BENCHMARK_WARMUP"] = "2";
    env["NOVR_BENCHMARK_DURATION"] = "1";
    env["NOVR_BENCHMARK_SCENARIO"] = "Synthetic test, \"same route\"";
    env["NOVR_BENCHMARK_DIR"] = root;
    series = Read()!;
    Check(series.Sample(1, 100, 42) == Step.Waiting && series.Sample(2, 2099, 42) == Step.Waiting &&
        series.Sample(3, 2100, 42) == Step.Prepare, "Warmup uses wall time and reserves one metadata frame");
    Check(series.Sample(4, 3450, 42) == Step.Sampling && series.Sample(5, 4400, 42) == Step.Sampling,
        "No warmup or metadata time leaks into the capture");
    series.Interrupt();
    Check(series.Sample(6, 5400, 42) == Step.Waiting && series.Sample(7, 7400, 42) == Step.Prepare,
        "A menu discards all earlier frames and restarts warmup");
    Check(series.Sample(8, 7500, 42) == Step.Sampling && series.Sample(9, 8600, 99) == Step.Waiting,
        "A respawn cannot join two aircraft");
    Check(series.Sample(11, 10700, 99) == Step.Waiting && series.Sample(12, 12699, 99) == Step.Waiting,
        "A missing Unity frame invalidates the segment");
    Check(series.Sample(13, 1000, 99) == Step.Waiting && series.Sample(14, 3000, 99) == Step.Prepare,
        "A non-monotonic clock cannot produce a negative sample");
    var incomplete = false;
    try { series.Write(new()); } catch (InvalidOperationException) { incomplete = true; }
    Check(incomplete, "Interrupted captures cannot become CSV files");
    Check(series.Sample(15, 3001, 99) == Step.Sampling && series.Sample(16, 4620, 99) == Step.Complete,
        "A single hitch longer than the requested window remains counted");

    env["NOVR_BENCHMARK_WARMUP"] = "0";
    env["NOVR_BENCHMARK_DURATION"] = "30";
    var sample = Read()!;
    for (var i = 0; i < 100; i++)
        sample.Sample(i, i * 10L, 1);
    var bytes = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 100; i < 2100; i++)
        sample.Sample(i, i * 10L, 1);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
    Check(allocated == 0, "Steady-state timestamp sampling allocates no managed memory");

    // Emit both CSV fixtures through the production writer for the CLI tests.
    env["NOVR_BENCHMARK_DURATION"] = "1";
    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
    foreach (var run in new[] { "proton", "native" })
    {
        var native = run == "native";
        env["NOVR_BENCHMARK"] = run;
        var factor = native ? 10000L : 1L;
        series = Read(1000 * factor)!;
        long clock = 4242;
        Check(series.Sample(150, clock++, 1) == Step.Prepare && series.Sample(151, clock, 1) == Step.Sampling,
            "Zero warmup starts with a baseline, not a synthetic frame");
        for (var i = 1; i <= 100; i++)
        {
            clock += factor * (native ? i % 2 == 0 ? 15 : 5 : 10);
            Check(series.Sample(151 + i, clock, 1) == (i == 100 ? Step.Complete : Step.Sampling),
                "First interval crossing the deadline finishes exactly one window");
        }
        var output = series.Write(new Dictionary<string, string>
        {
            ["platform"] = native ? "LinuxPlayer" : "WindowsPlayer", ["game"] = "0.35", ["novr"] = "test",
            ["unity"] = "test", ["mission"] = "=Test\r\nmission", ["gpu"] = "Test GPU", ["aircraft"] = "Test plane",
            ["graphics_api"] = native ? "Vulkan" : "Direct3D11", ["xr_provider"] = native ? "LinuxXR" : "OpenXR",
            ["stereo"] = "MultiPass", ["eye_width"] = "2000", ["eye_height"] = "2100",
            ["headset"] = "Test HMD", ["refresh_hz"] = "100", ["urp_scale"] = "1", ["changed_at_end"] = ""
        });
        var lines = File.ReadAllLines(output);
        Check(lines.Length == 101 && lines[^1].EndsWith(native ? ",251,10000000,150000,15.000000" : ",251,1000,10,10.000000"),
            "One row per real interval with invariant clock units, frames and decimal point");
        Check(lines[1].Contains("\"Synthetic test, \"\"same route\"\"\"") && lines[1].Contains("\"'=Test  mission\""),
            "CSV safely quotes mission and scenario fields");
        Check(!File.Exists(output + ".tmp"), "Only complete files are published");
        if (native)
        {
            var simulated = series.Write(new() { ["headset"] = "Monado: Simulated HMD" });
            Check(Path.GetDirectoryName(simulated) == Path.Combine(series.DirectoryPath, "simulated") &&
                File.ReadLines(simulated).Skip(1).First().Contains(",native,1,"), "Mock headsets never publish alongside real captures");
        }
    }
    Console.WriteLine($"Cockpit benchmark checks passed: {checks} assertions (synthetic clock, no game launch).");
}
finally
{
    if (!fixtures && Directory.Exists(root))
        Directory.Delete(root, true);
}
