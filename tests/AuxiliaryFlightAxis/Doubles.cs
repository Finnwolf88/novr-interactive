// Boundary doubles only. The production auxiliary property, component discovery
// and Rewired postfix run unchanged; no native physics or controller SDK runs.
namespace UnityEngine
{
    public readonly record struct Vector2(float x, float y);
    public readonly record struct Vector3(float x, float y, float z)
    {
        public static Vector3 zero => default;
    }
    public static class Mathf
    {
        public static float Abs(float value) => MathF.Abs(value);
        public static float Sign(float value) => value >= 0 ? 1 : -1;
    }
}
namespace UnityEngine.XR
{
    public static class XRSettings
    {
        public static bool enabled;
    }
}
public static class SceneSingleton<T> where T : class
{
    public static T? i;
}
public sealed class FlightHud
{
    public sealed class Indicator
    {
        public Indicator transform => this;
        public UnityEngine.Vector3 localPosition;
    }
    public Indicator? virtualJoystickPos = new();
    public int Writes;
    public void SetVirtualJoystick(UnityEngine.Vector3 position)
    {
        Writes++;
        virtualJoystickPos!.localPosition = position;
    }
}
namespace NOVR
{
    internal sealed class ModConfiguration
    {
        internal static ModConfiguration? Current;
        internal readonly MotionControls.MotionControlSettings MotionControls = new();
    }
}
namespace HarmonyLib
{
    // FieldRef and FieldRefAccess come from tests/Shared/FieldRefDouble.cs.
    public static partial class AccessTools
    {
        public static System.Reflection.FieldInfo? Field(Type type, string name) => type.GetField(name,
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
    }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch(Type type, string method)
        {
        }
        public HarmonyPatch(Type type, string method, Type[] arguments)
        {
        }
    }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyPrefix : Attribute
    {
    }
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class HarmonyPostfix : Attribute
    {
    }
    public static class Priority
    {
        public const int Last = 0;
        public const int Normal = 400;
        public const int High = 600;
    }
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class HarmonyPriority(int priority) : Attribute
    {
        public int Priority => priority;
    }
}
namespace Rewired
{
    public sealed class Player
    {
    }
}
public static class GameManager
{
    public static Rewired.Player playerInput = new();
}
public static class PlayerSettings
{
    public static bool throttleUseNegative, invertCollective;
}
public sealed class Pilot
{
}
public sealed class PilotPlayerState
{
}
public sealed class ControlInputs
{
    public float pitch, roll, yaw, throttle;
}
public sealed class Aircraft
{
    public object[] Components = Array.Empty<object>();
    public bool Hover;
    public bool FlightAssist = true;
    public bool IsAutoHoverEnabled() => Hover;
    public T? GetComponentInChildren<T>(bool includeInactive) where T : class => Components.OfType<T>().FirstOrDefault();
}
public class TiltWingController
{
    private bool autoTilt = true;
    public bool Automatic => autoTilt;
}
public sealed class ModdedTiltWing : TiltWingController
{
}
public sealed class DuctedThrustSystem
{
}
public sealed class SwivelDuctSystem
{
}
public sealed class DuctedFan
{
}
public class SwingWingController
{
}
public sealed class ModdedSwingWing : SwingWingController
{
}
public sealed class CustomAircraftSystem
{
}

namespace NOVR.MotionControls
{
    internal sealed class BoolSetting
    {
        internal bool Value;
    }
    internal sealed class MotionControlSettings
    {
        internal BoolSetting Enabled = new();
        internal BoolSetting LeftHanded = new();
    }
    internal struct ControllerSample
    {
        internal bool Valid, HasAxis;
        internal UnityEngine.Vector2 Axis;
    }
    // Outside-view thumbstick flight, as the pilot input hooks see it. Its own
    // mapping and gating are covered by the spectator-input suite.
    internal static class ExternalFlightInput
    {
        internal static bool Active, Flying;
        internal static float Pitch, Roll;
        internal static bool SampleFor(Pilot pilot) => Active;
    }
    // Rest-of-coordinator state supplied to the source-linked auxiliary partial.
    // Physical tracking/handle latch behavior has its own source-linked suites.
    public sealed partial class MotionFlightController
    {
        internal static MotionFlightController? Instance;
        internal bool FlightActive = true, ThrottleHeld = true, StickHeld = false, HasYaw = false;
        internal float Pitch = 0, Roll = 0, Yaw = 0, Throttle = 0;
        private readonly MotionControlSettings Settings = new();
        private ControllerSample _throttleHand = new() { Valid = true, HasAxis = true, Axis = new(0, .8f) };
        private Aircraft? _aircraft;
        internal void Configure(Aircraft aircraft)
        {
            _aircraft = aircraft;
            ConfigureAuxiliaryControls(aircraft);
        }
        internal void SetHand(float y, bool valid = true, bool hasAxis = true) =>
            _throttleHand = new()
            {
                Valid = valid,
                HasAxis = hasAxis,
                Axis = new(0, y)
            };
        internal void SetLeftHanded(bool left) => Settings.LeftHanded.Value = left;
        internal bool SampleFor(Pilot pilot) => FlightActive;
        internal void ResetGrips()
        {
            StickHeld = false;
            ThrottleHeld = false;
        }
        internal float LastObservedThrottle = float.NaN;
        internal int ObserveCount;
        internal void ObserveThrottle(Pilot pilot, float command)
        {
            LastObservedThrottle = command;
            ObserveCount++;
        }
    }
}
