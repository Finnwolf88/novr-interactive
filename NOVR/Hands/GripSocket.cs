using UnityEngine;

namespace NOVR.MotionControls;

internal static class GripSocket
{
    // Mounts and handles use unit scale. Controls and gloves share the same
    // tracking origin, so the socket never needs to visit world space.
    internal static Pose TrackingPose(Transform mount, Transform handle, bool stick)
    {
        var rotation = mount.localRotation * handle.localRotation;
        var position = mount.localPosition + mount.localRotation * handle.localPosition;
        if (stick)
            position += rotation * (Vector3.up * .108f);
        return new Pose(position, rotation);
    }
}
