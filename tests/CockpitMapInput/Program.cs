using NOVR.MotionControls;

var checks = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
// Maximized map unit orders and waypoint chaining: held grips from flight cannot
// issue orders on open; Selectable buttons block orders; off-hand grip chains routes.
var maxMap = new MaximizedMapCommandInput();
maxMap.Update(overMap: true, overSelectableUi: false, pointerValid: true, pointerGrip: 0.9f, pointerPrimary: true, otherValid: true, otherGrip: 0.9f);
Check(!maxMap.CommandPressed && !maxMap.AppendHeld, "Held grips/buttons on maximized map entry stay disarmed until released");
maxMap.Update(overMap: true, overSelectableUi: false, pointerValid: true, pointerGrip: 0f, pointerPrimary: false, otherValid: true, otherGrip: 0f);
Check(!maxMap.CommandPressed && !maxMap.AppendHeld, "Releasing initial grips arms maximized map gates quietly");
maxMap.Update(overMap: true, overSelectableUi: false, pointerValid: true, pointerGrip: 0.8f, pointerPrimary: false, otherValid: true, otherGrip: 0f);
Check(maxMap.CommandPressed && !maxMap.AppendHeld, "Pointer-hand grip over map issues a single right-click unit order");
maxMap.Update(overMap: true, overSelectableUi: false, pointerValid: true, pointerGrip: 0.8f, pointerPrimary: false, otherValid: true, otherGrip: 0f);
Check(!maxMap.CommandPressed, "Holding pointer-hand grip does not spam repeated unit orders");
maxMap.Update(overMap: true, overSelectableUi: false, pointerValid: true, pointerGrip: 0f, pointerPrimary: false, otherValid: true, otherGrip: 0.8f);
Check(!maxMap.CommandPressed && maxMap.AppendHeld, "Off-hand grip engages LeftShift modifier for multi-select and route chaining");
maxMap.Update(overMap: true, overSelectableUi: false, pointerValid: true, pointerGrip: 0f, pointerPrimary: true, otherValid: true, otherGrip: 0.8f);
Check(maxMap.CommandPressed && maxMap.AppendHeld, "Pointer Primary (A/X) while holding off-hand grip appends a chained waypoint");
maxMap.Update(overMap: true, overSelectableUi: true, pointerValid: true, pointerGrip: 0f, pointerPrimary: false, otherValid: true, otherGrip: 0.8f);
maxMap.Update(overMap: true, overSelectableUi: true, pointerValid: true, pointerGrip: 0.9f, pointerPrimary: true, otherValid: true, otherGrip: 0.8f);
Check(!maxMap.CommandPressed && !maxMap.AppendHeld, "Selectable UI consumes orders and append input");
maxMap.Update(true, false, true, 1, true, true, 1);
Check(!maxMap.CommandPressed && !maxMap.AppendHeld, "Leaving a panel with grips down does not issue or append");
maxMap.Update(true, false, true, 0, false, true, 0);
maxMap.Update(true, false, true, 1, true, true, 1);
Check(maxMap.CommandPressed && maxMap.AppendHeld, "Grip and face combined produce a single order with Shift");
maxMap.Update(true, false, true, 0, true, true, 1);
maxMap.Update(true, false, true, 1, true, true, 1);
Check(!maxMap.CommandPressed, "Pressing grip while the alias is already down cannot duplicate an order");
maxMap.Update(true, false, true, 0, false, true, 0);
maxMap.Update(true, false, true, 0, true, true, 0, allowPrimaryOrder: false);
Check(!maxMap.CommandPressed, "Compact and custom map bindings disable the primary order alias");
maxMap.Update(true, false, true, 1, false, true, 0, allowPrimaryOrder: false);
Check(maxMap.CommandPressed, "Compact retains the grip route");
maxMap.Update(true, false, true, 0, false, true, 0);
maxMap.Update(true, false, true, 1, true, true, 1, selecting: true);
Check(!maxMap.CommandPressed && maxMap.AppendHeld, "Trigger plus Shift can select icons without issuing an order");
maxMap.Update(true, false, true, 1, true, true, 1);
Check(!maxMap.CommandPressed, "An order blocked during selection needs a fresh press");

foreach (var change in new[] { "handoff", "reopen", "binding", "loss", "nonfinite" })
{
    maxMap.Reset();
    Check(maxMap.BeginFrame(10, false, 1), "First frame observed");
    maxMap.Update(true, false, true, 0, false, true, 0);
    maxMap.UpdateSticks(true, 0, 0, true, 0, 0);
    Check(maxMap.ZoomReady && maxMap.PanReady, "Centred controls arm pan and zoom");
    Check(!maxMap.BeginFrame(10, false, 1), "Icon callbacks and map update share one sample per frame");
    Check(maxMap.BeginFrame(11, false, 1), "Next frame sampled");
    maxMap.UpdateSticks(true, 0, 1, true, 1, 0);
    Check(maxMap.ZoomReady && maxMap.PanReady, "Deliberate deflection keeps the same roles");
    if (change is "loss" or "nonfinite")
    {
        maxMap.UpdateSticks(change != "loss", float.NaN, 0, change != "loss", 0, float.PositiveInfinity);
        maxMap.Update(true, false, false, 0, false, false, 0);
    }
    Check(maxMap.BeginFrame(change == "reopen" ? 15 : 12, change == "handoff", change == "binding" ? 2 : 1), change);
    maxMap.Update(true, false, true, 1, true, true, 1);
    maxMap.UpdateSticks(true, 1, 0, true, 0, 1);
    Check(!maxMap.ZoomReady && !maxMap.PanReady && !maxMap.CommandPressed && !maxMap.AppendHeld,
        change + " cannot reuse an old pan as a zoom, or issue/append orders");
    maxMap.UpdateSticks(true, .1f, .1f, true, .7f, 0);
    Check(maxMap.ZoomReady && !maxMap.PanReady, "A single neutral stick rearms independently");
    maxMap.UpdateSticks(true, 0, 1, true, 0, 0);
    Check(maxMap.ZoomReady && maxMap.PanReady, "The second role rearms after centring");
}

// A cockpit map face has no command context. Closing the full-screen map
// while deflected cannot leak orders or append mode into the next session.
foreach (var valid in new[] { true, false })
foreach (var primary in new[] { true, false })
foreach (var grip in new[] { 0f, .4f, .8f, 1f, float.NaN })
{
    maxMap.Update(false, false, valid, grip, primary, true, 1f);
    Check(!maxMap.CommandPressed && !maxMap.AppendHeld, "An unmaximized map cannot issue or append commands.");
    maxMap.Update(true, false, true, 1f, true, true, 1f);
    Check(!maxMap.CommandPressed && !maxMap.AppendHeld, "Reopening with held buttons cannot fire stale commands.");
    maxMap.Update(true, false, true, 0f, false, true, 0f);
    maxMap.Update(true, false, true, 1f, false, true, 1f);
    Check(maxMap.CommandPressed && maxMap.AppendHeld, "Rearming restores deliberate full-screen orders.");
}
Console.WriteLine($"Full-screen map input checks passed ({checks} assertions).");
