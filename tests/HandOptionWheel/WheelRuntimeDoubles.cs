using UnityEngine;

public sealed class Aircraft : UnityEngine.Object
{
    public bool disabled, Ejected;
    public Cockpit? cockpit = new();
    public Pilot?[] pilots = { new() };
    public int EjectionRequests;
    public bool HasEjected() => Ejected;
    // Native boundary: the real sequence also refuses an already-ejected aircraft.
    public void StartEjectionSequence()
    {
        if (Ejected) return;
        Ejected = true;
        EjectionRequests++;
    }
}
public sealed class Pilot
{
    public bool dead, ejected;
}
public sealed class Cockpit
{
    public bool Detached;
    public bool IsDetached() => Detached;
}
public sealed class ControlMapper { public bool isOpen; }
public enum CameraMode { cockpit, orbit, chase, tv, free, selection, relative }
public sealed class Unit : UnityEngine.Object { }
public sealed class CameraStateManager { public static CameraMode cameraMode; public Unit? followingUnit; }
public static class DynamicMap { public static bool mapMaximized, AllowedToOpen = true; }
[Flags]
public enum CursorFlags { None = 0, GameMenu = 1, Map = 2, SelectionMenu = 4, Dialogue = 8, NotInGame = 16, Chat = 32, Loading = 64, EmptyScene = 128, CameraControlUI = 256 }
public static class CursorManager
{
    public static CursorFlags Flags;
    public static CursorFlags GetFlags() => Flags;
}
public static class LayerHelper { public static int GetVrUiLayer() => 28; }

namespace UnityEngine.XR
{
    public readonly record struct InputDevice(bool isValid)
    {
        public void StopHaptics() { }
    }
}
namespace NOVR
{
    public static class APIBus { public static Camera? CockpitHudCamera, MainCamera; }
    internal sealed class ModConfiguration
    {
        internal static readonly ModConfiguration Instance = new();
        internal readonly MotionSettings MotionControls = new();
        internal sealed class MotionSettings { internal readonly BoolValue LeftHanded = new(); }
        internal sealed class BoolValue { internal bool Value; }
    }
}
namespace NOVR.MotionControls
{
    internal struct ControllerSample
    {
        internal bool Valid, HasAxis, StickClick, NativeFrame;
        internal float Trigger;
        internal Vector2 Axis;
        internal Vector3 Position;
        internal Quaternion Rotation;
        internal UnityEngine.XR.InputDevice Device;
    }
    internal static class TrackedControllers
    {
        internal static bool Available = true;
        internal static ControllerSample Left, Right;
        internal static ControllerSample Read(bool left) => left ? Left : Right;
    }
    // Outside-view thumbstick flight; its own rules have their own suite.
    internal static class ExternalFlightInput
    {
        internal static bool Active;
        internal static bool Sample() => Active;
    }
    internal static class HelmetNightVision
    {
        internal static bool Owns;
        internal static bool OwnsHand(bool left) => Owns;
    }
    internal static class CockpitLayout { internal static bool Active; }
    internal enum InteractionCue { Release, Eject, Guard }
    internal static class InteractionHaptics
    {
        internal static void Pulse(UnityEngine.XR.InputDevice device, float amplitude, float duration, InteractionCue? cue = null) { }
        internal static void PulseOnly(UnityEngine.XR.InputDevice device, float amplitude, float duration) { }
    }
    // Confirmation mesh is outside this coordinator boundary; its gesture is
    // already linked from production and covered by the dedicated checks.
    internal sealed class EjectConfirmationGraphic : MonoBehaviour
    {
        internal bool raycastTarget;
        internal float Progress;
        internal void Show(Sprite? sprite) => gameObject.SetActive(true);
    }
}
namespace NOVR.VrCamera
{
    // The camera rules themselves are covered by the spectator-input suite;
    // the wheel only asks what to offer and reports what was chosen.
    internal static class PilotView
    {
        internal static bool CanGoExternal, CanGoCockpit, CanReleaseTarget;
        internal static readonly List<string> Calls = new();
        internal static bool ToExternal() { Calls.Add("outside"); return CanGoExternal; }
        internal static bool ToCockpit() { Calls.Add("cockpit"); return CanGoCockpit; }
        internal static bool ReleaseTarget() { Calls.Add("free"); return CanReleaseTarget; }
        internal static void Reset() { CanGoExternal = CanGoCockpit = CanReleaseTarget = false; Calls.Clear(); }
    }
}
namespace NOVR.VrUi.SpecialBehavior
{
    internal static class CockpitHudWidgets { internal static bool Editing; }
}
