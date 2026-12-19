using NOVR.MotionControls;

var assertions = 0;
void Check(bool condition, string label) { assertions++; if (!condition) throw new Exception(label); }
// The handle itself now supplies the position cue. Keep both the lever and
// collective within their calibrated travel, including every MIL transition.
foreach (var travel in new[] { .05f, .12f, .22f, .6f })
{
    var last = -travel;
    foreach (var step in Enumerable.Range(0, 101))
    {
        var command = step / 100f;
        var position = ThrottleDetent.Position(command, .8f, travel);
        var lever = FlightControlMath.ThrottleOffset(false, position, travel);
        var collective = FlightControlMath.ThrottleOffset(true, command, travel);
        Check(lever.forward > last && lever.height == 0f, "The lever must move straight forward through the detent.");
        Check(MathF.Abs(collective.height - (command - .5f) * travel) < .000001f, "Collective follows vertical travel.");
        if (step == 0 || step == 100)
            Check(MathF.Abs(lever.forward - collective.height) < .000001f, "The lever reaches both physical stops.");
        last = lever.forward;
    }
}
foreach (var onset in new[] { .5f, .85f, .9f, .95f })
    foreach (var travel in new[] { .05f, .12f, .22f })
    {
        var mil = ThrottleDetent.MilitaryCommand(onset);
        var commandTravel = ThrottleDetent.CommandTravel(travel);
        var width = ThrottleDetent.TravelMeters / commandTravel;
        Check(mil < onset && onset - mil <= .000101f, "MIL shelf holds immediately below native AB onset");
        foreach (var shelfFraction in new[] { 0f, .01f, .5f, .99f, 1f })
        {
            var command = ThrottleDetent.Output(mil + width * shelfFraction, mil, width);
            // Native gauge chooses AB for >= onset; engine target is Clamp01 of
            // (command-onset)/(1-onset). Both must remain dry through the shelf.
            Check(command < onset && FlightControlMath.Clamp((command - onset) / (1 - onset), 0, 1) == 0,
                "Entire detent shelf stays outside native afterburner region and thrust ramp");
            var bindingRoundTrip = (FlightControlMath.ToSimulatedThrottle(command, true, false) + 1) * .5f;
            Check(bindingRoundTrip < onset, "Negative-axis binding conversion does not round the shelf back into AB");
            Check(Math.Abs(ThrottleDetent.Output(ThrottleDetent.Input(command, mil, width), mil, width) - command) < .000001f,
                "Release and regrab preserves protected MIL command");
        }
        Check(Math.Abs(ThrottleDetent.Output(travel / commandTravel, mil, width) - 1) < .000001f,
            "Protected detent retains full afterburner at end of travel");
        Check(ThrottleDetent.Output(mil + width + .001f, mil, width) > onset,
            "Moving through detent still enters afterburner");
    }
var aircraft = new Aircraft
{
    engineStates = new object[] { new Turbojet { nozzles = new[] { new JetNozzle { afterburners = new[] { new Burner(.9f) } } } } },
    parameters = new() { HUDExtras = new() { gauges = new[] { new ThrottleGauge { throttleRegions = new[] { new GaugeRegion(.88f), new GaugeRegion(.9f) } } } } }
};
var shelf = MilitaryPower.Find(aircraft, out var nativeOnset);
Check(nativeOnset == .9f && shelf < .9f && shelf >= .88f, "Verified FS-20 native gauge remains in MIL region at detent");
aircraft.parameters.HUDExtras!.gauges[0].throttleRegions = new[] { new GaugeRegion(.8f), new GaugeRegion(.85f) };
shelf = MilitaryPower.Find(aircraft, out nativeOnset);
Check(nativeOnset == .85f && shelf < .85f, "An earlier aircraft-authored gauge boundary is respected");
aircraft.parameters.HUDExtras = null;
shelf = MilitaryPower.Find(aircraft, out nativeOnset);
Check(nativeOnset == .9f && shelf < .9f, "Missing HUD uses actual nozzle threshold safely");
aircraft.engineStates = new object[] { new Turbojet { nozzles = new[] { new JetNozzle { afterburners = new[] { new Burner(.9f), new Burner(.85f), new Burner(.3f, force: 0), new Burner(.2f, force: float.PositiveInfinity) } } } } };
shelf = MilitaryPower.Find(aircraft, out nativeOnset);
Check(nativeOnset == .85f && shelf < .85f, "Earliest active burner wins; disabled/invalid burners are ignored");
aircraft.engineStates = Array.Empty<object>();
Check(MilitaryPower.Find(aircraft, out nativeOnset) == 1 && nativeOnset == 1, "Aircraft without afterburner gets no artificial MIL detent");

JetNozzle Burning(float start) => new() { afterburners = new[] { new Burner(start) } };
foreach (var engine in new object[]
{
    new Turbofan(Burning(.9f), Burning(.95f)),
    new ModdedTurbofan(Burning(.9f)),
    new ModdedTurbojet { nozzles = new[] { Burning(.9f) } }
})
{
    aircraft.engineStates = new[] { engine };
    shelf = MilitaryPower.Find(aircraft, out nativeOnset);
    Check(nativeOnset == .9f && shelf < .9f, "Both jet engine families and their subclasses receive a dry MIL shelf");
}
aircraft.engineStates = new object[]
{
    new Turbojet { nozzles = new[] { Burning(.9f) } },
    new Turbofan(Burning(.85f))
};
shelf = MilitaryPower.Find(aircraft, out nativeOnset);
Check(nativeOnset == .85f && shelf < .85f, "A later registered turbofan can lower an already discovered turbojet boundary");
aircraft.parameters.HUDExtras = new() { gauges = new[] { new ThrottleGauge { throttleRegions = new[] { new GaugeRegion(.9f) } } } };
Check(MilitaryPower.Find(aircraft, out nativeOnset) < .85f && nativeOnset == .85f,
    "A later cockpit gauge boundary cannot move an engine's detent into afterburner");
foreach (var engine in new object[]
{
    new Turbofan(), new Turbofan(new JetNozzle()),
    new Turbofan(new JetNozzle { afterburners = new[] { new Burner(.9f, force:0), new Burner(float.NaN), new Burner(.9f, maximum:.8f) } }),
    new DuctedThrustSystem { nozzles = new[] { Burning(.9f) } }
})
{
    aircraft.engineStates = new[] { engine };
    Check(MilitaryPower.Find(aircraft, out nativeOnset) == 1 && nativeOnset == 1,
        "Dry/invalid/ducted engines do not get a detent from a reused afterburner gauge alone");
}
Console.WriteLine($"Throttle travel and native MIL boundary checks passed: {assertions} assertions.");
