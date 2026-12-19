using UnityEngine;

namespace NOVR.VrUi.SpecialBehavior;

// Pilot viewpoint bones can inherit a 100x model-import scale. Widget offsets
// and controller positions are meters, so use the rigid pose, never bone scale.
internal readonly struct CockpitWidgetSpace
{
    // Subtract the two world origins first. At long range, adding a controller
    // or panel offset to a world position can round away several millimetres.
    // Callers use TransformVector for the tracking rig's scale and rotation.
    private readonly Vector3 _eyeFromRig;
    internal readonly Quaternion EyeRotation;

    internal CockpitWidgetSpace(Vector3 eye, Quaternion rotation, Vector3 rig)
    {
        _eyeFromRig = eye - rig;
        EyeRotation = rotation;
    }

    internal Vector3 FromRigVector(Vector3 offset) => Quaternion.Inverse(EyeRotation) * (offset - _eyeFromRig);
    internal Vector3 ToRigVector(Vector3 point) => _eyeFromRig + EyeRotation * point;

    internal static Vector3 ToWorld(Vector3 origin, Quaternion rotation, Vector3 local) => origin + rotation * local;
    internal static Vector3 ToLocal(Vector3 origin, Quaternion rotation, Vector3 world) => Quaternion.Inverse(rotation) * (world - origin);
}
