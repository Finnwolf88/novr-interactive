using System;

namespace NOVR.MotionControls;

// Engine-independent control rules, also exercised by NOVR.Tests without the game or a headset.
internal static class FlightControlMath
{
    public static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

    public static float Clamp(float value, float min, float max) => Math.Max(min, Math.Min(max, value));

    // Some runtimes expose squeeze click independently of squeeze pressure.
    // A real click is intentional input; capacitive presence is never passed here.
    public static float GripValue(bool hasAnalog, float analog, bool pressed) =>
        pressed ? 1f : !hasAnalog ? 0f : IsFinite(analog) ? Clamp(analog, 0f, 1f) : float.NaN;

    // Valve Index maps capacitive finger curl (/input/squeeze/value) to both
    // CommonUsages.grip and CommonUsages.gripButton, keeping grip above 0.35
    // while fingers rest passively inside the hand strap. When the physical
    // squeeze force sensor (/input/squeeze/force) is present, remap gentle
    // intentional pressure (0.20 -> 0.65 grab, <= 0.10 -> <= 0.35 release) into
    // GripLatch's [0.35, 0.65] window so relaxing muscle tension releases cleanly.
    public static float IndexGripValue(bool hasForce, float force, bool hasAnalog, float analog)
    {
        if (hasForce)
        {
            if (!IsFinite(force))
                return float.NaN;
            var clamped = Clamp(force, 0f, 1f);
            return clamped <= 0.20f
                ? clamped * (0.65f / 0.20f)
                : 0.65f + (clamped - 0.20f) * (0.35f / 0.80f);
        }
        return !hasAnalog ? 0f : IsFinite(analog) ? Clamp(analog, 0f, 1f) : float.NaN;
    }

    public static float Axis(float value, float deadzone, float exponent)
    {
        if (!IsFinite(value))
            return 0f;
        deadzone = IsFinite(deadzone) ? Clamp(deadzone, 0f, 0.95f) : 0.06f;
        exponent = IsFinite(exponent) ? Clamp(exponent, 1f, 3f) : 1.5f;
        var magnitude = Clamp((Math.Abs(value) - deadzone) / (1f - deadzone), 0f, 1f);
        return Math.Sign(value) * (float)Math.Pow(magnitude, exponent);
    }

    public static float Throttle(float initialValue, float initialPosition, float position, float travel)
    {
        if (!IsFinite(initialValue) || !IsFinite(initialPosition) || !IsFinite(position) ||
            !IsFinite(travel) || travel < 0.05f)
            return Clamp(IsFinite(initialValue) ? initialValue : 0f, 0f, 1f);
        return Clamp(initialValue + (position - initialPosition) / travel, 0f, 1f);
    }

    // Both input hit testing and the model use this path. Collective input is
    // measured vertically; the small fore/aft arc is visual, not another axis.
    // The shared native utility-helicopter lever is bent: its palm sleeve sits
    // above and ahead of the authored pivot. Keep that full-size assembly rigid
    // while preserving the configured vertical displacement and neutral socket.
    internal const float CollectiveGripHeight = .289435f;
    internal const float CollectiveGripForward = .570f;
    public static float CollectiveArmLength(float travel) => Math.Max(
        (float)Math.Sqrt(CollectiveGripHeight * CollectiveGripHeight + CollectiveGripForward * CollectiveGripForward), travel);
    public static float CollectiveNeutralForward(float travel)
    {
        var length = CollectiveArmLength(travel);
        return (float)Math.Sqrt(length * length - CollectiveGripHeight * CollectiveGripHeight);
    }

    public static (float height, float forward) ThrottleOffset(bool collective, float value, float travel)
    {
        var displacement = (Clamp(value, 0f, 1f) - .5f) * travel;
        if (!collective)
            return (0f, displacement);
        var length = CollectiveArmLength(travel);
        var height = CollectiveGripHeight + displacement;
        return (displacement, (float)Math.Sqrt(Math.Max(0, length * length - height * height)) - CollectiveNeutralForward(travel));
    }

    public static (float pitch, float roll) Stick(float tiltX, float tiltY, float tiltZ,
        float angle, float deadzone, float exponent)
    {
        var stick = SampleStick(tiltX, tiltY, tiltZ, angle, deadzone, exponent);
        return (stick.pitch, stick.roll);
    }

    internal const float DefaultRollCenterSensitivity = .82f;

    // One sample drives both the mechanical stop and the flight command.
    // Shaping the visible angle with Axis made the socket lag behind the wrist.
    internal static (float pitch, float roll, float pitchDegrees, float rollDegrees) SampleStick(
        float tiltX, float tiltY, float tiltZ, float limit, float deadzone, float exponent,
        float lateral = 0f, float forward = 0f, float rollCenterSensitivity = DefaultRollCenterSensitivity)
    {
        if (!IsFinite(tiltX) || !IsFinite(tiltY) || !IsFinite(tiltZ) || !IsFinite(limit) ||
            !IsFinite(lateral) || !IsFinite(forward) || limit <= 0f || limit >= 90f)
            return default;
        const float degrees = 180f / (float)Math.PI;
        // A pull toward the pilot is negative Z, i.e. negative pitch.
        var pitch = AssistedTilt((float)Math.Atan2(tiltZ, tiltY) * degrees, forward, limit);
        var roll = AssistedTilt((float)Math.Atan2(tiltX, tiltY) * degrees, lateral, limit);
        // Soften only the roll command after the pilot's existing response
        // curve. The gain rises smoothly to one at either mechanical stop.
        var rollCommand = Axis(roll / limit, deadzone, exponent);
        var gain = IsFinite(rollCenterSensitivity) ? Clamp(rollCenterSensitivity, .5f, 1f) : DefaultRollCenterSensitivity;
        rollCommand *= 1f - (1f - gain) * (1f - Math.Abs(rollCommand));
        return (Axis(pitch / limit, deadzone, exponent), rollCommand, pitch, roll);
    }

    private static float AssistedTilt(float degrees, float movement, float limit)
    {
        var wrist = Clamp(degrees, -limit, limit);
        const float noise = .004f;
        if (Math.Abs(movement) <= noise)
            return wrist;

        // A hand following the 148 mm stick arc already supplied that tilt.
        // Count only extra travel in that direction. Using arc length bounds
        // the projected movement on diagonals too. For long custom throws,
        // cap the gain so further wrist tilt can never reduce the command.
        const float arcPerDegree = .148f * (float)Math.PI / 180f;
        var direction = Math.Sign(movement);
        var overlap = Math.Max(0f, direction * wrist) * arcPerDegree;
        var extra = Math.Max(0f, Math.Abs(movement) - noise - overlap);
        var travel = Math.Max(.060f - noise, limit * arcPerDegree);
        return Clamp(wrist + direction * limit * Math.Min(1f, extra / travel), -limit, limit);
    }

    public static float StickTwist(float rotationY, float rotationW, float angle, float deadzone, float exponent)
    {
        // Swing/twist decomposition around cockpit up: project the relative
        // quaternion onto Y. Pure pitch/roll swing contributes no rudder.
        if (!IsFinite(rotationY) || !IsFinite(rotationW) || !IsFinite(angle) || angle <= 0f ||
            rotationY * rotationY + rotationW * rotationW < 0.000001f)
            return 0f;
        var degrees = 2f * (float)Math.Atan2(rotationY, rotationW) * (180f / (float)Math.PI);
        if (degrees > 180f)
            degrees -= 360f;
        if (degrees < -180f)
            degrees += 360f;
        return Axis(degrees / angle, deadzone, exponent);
    }

    // The game's simulatedThrottle is in binding space, before negative-range/collective conversion.
    public static float ToSimulatedThrottle(float throttle, bool negativeRange, bool invertedCollective)
    {
        var value = Clamp(throttle, 0f, 1f);
        if (invertedCollective)
            value = 1f - value;
        return negativeRange ? value * 2f - 1f : value;
    }

    public static float SmoothingWeight(float elapsed, float response)
    {
        if (!IsFinite(elapsed) || !IsFinite(response) || elapsed <= 0f || response <= 0f)
            return 0f;
        return 1f - (float)Math.Exp(-elapsed * response);
    }
}

internal sealed class GripLatch
{
    private bool _armed;
    public bool Held
    {
        get; private set;
    }

    // A release is required after activation, tracking loss, or a press outside the handle.
    // This avoids grabbing a control unexpectedly when tracking/menu focus returns.
    public bool Update(bool valid, float grip, bool withinReach)
    {
        if (!valid || !FlightControlMath.IsFinite(grip))
        {
            Reset();
            return false;
        }
        if (grip <= 0.35f)
        {
            Held = false;
            _armed = true;
        }
        else if (grip >= 0.65f && !Held)
        {
            Held = _armed && withinReach;
            _armed = false;
        }
        return Held;
    }

    public void Reset()
    {
        Held = false;
        _armed = false;
    }
}
