using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrCamera;

internal static class VrCockpitPose
{
    internal static bool Apply(CameraStateManager rig, bool center)
    {
        var view = rig.mainCamera;
        if (!XRSettings.enabled || CameraStateManager.cameraMode != CameraMode.cockpit ||
            view == null || !view.isActiveAndEnabled || view.transform.parent != rig.transform ||
            view.GetComponent<VrCamera>() == null)
            return false;

        // 0.35 writes both position and rotation from desktop head tracking.
        // Leave the aircraft pivot and the tracked child (including seat offset)
        // alone. Only neutralize the intermediate desktop view transform.
        rig.transform.localPosition = Vector3.zero;
        rig.transform.localRotation = Quaternion.identity;
        if (center) NOVRHeadsetData.Recenter();
        return true;
    }
}
