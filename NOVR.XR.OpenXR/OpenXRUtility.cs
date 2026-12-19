using System.Runtime.InteropServices;
using System.Collections.Generic;
using UnityEngine.XR;
using UnityEngine;

namespace UnityEngine.XR.OpenXR
{
    /// <summary>
    /// OpenXR Utility Class contains helper methods that any script can use.
    /// </summary>
    public static class OpenXRUtility
    {
        /// <summary>
        /// Computes the inverse of the given pose.
        /// </summary>
        static Pose Inverse(Pose p)
        {
            Pose ret;
            ret.rotation = Quaternion.Inverse(p.rotation);
            ret.position = ret.rotation * -p.position;
            return ret;
        }

        /// <summary>
        /// Recalculate object position and rotation from tracking-space to world-space, for use cases like teleporting.
        /// </summary>
        /// <param name="t">original transform of the object in the scene, typically obtained by gameObject.transform</param>
        /// <param name="camera">camera the calculation is based on, normally it is the main camera</param>
        /// <returns>the recalculated pose <see cref="UnityEngine.Pose"/> in world-space.</returns>
        public static Pose ComputePoseToWorldSpace(Transform t, Camera camera)
        {
            if (camera == null)
                return default;

            var cameraTransform = camera.transform;
            var headPose = new Pose(cameraTransform.localPosition, cameraTransform.localRotation);
            var camPose = new Pose(cameraTransform.position, cameraTransform.rotation);
            var transformPose = new Pose(t.position, t.rotation);

            var headSpacePose = transformPose.GetTransformedBy(Inverse(camPose));
            return headSpacePose.GetTransformedBy(headPose);
        }

        /// <summary>
        /// Returns if the current session is in the focused state.
        /// See <a href="https://registry.khronos.org/OpenXR/specs/1.0/html/xrspec.html#session-states">XR_SESSION_STATE_FOCUSED.</a> for reference.
        /// </summary>
        // LinuxXR publishes session state via its own ABI. Never call the
        // Windows UnityOpenXR library on the native Linux player.
        [StructLayout(LayoutKind.Sequential)]
        private struct LinuxStatus
        {
            public int preinitRan, preinitRuntimeQueried, displayState, inputState, sessionState, runtimeReachable;
            public float refreshRate;
            public ulong framesSubmitted;
        }
        [DllImport("LinuxXR", EntryPoint = "LinuxXR_GetStatus", CallingConvention = CallingConvention.Cdecl)]
        private static extern void GetLinuxStatus(out LinuxStatus status);
        [DllImport("LinuxXR", EntryPoint = "LinuxXR_NOVR_SessionV1", CallingConvention = CallingConvention.Cdecl)]
        private static extern int ReadSession(out float refreshRate);
        private static bool useStockStatus;
        private static int linuxFrame = -1;
        private static LinuxStatus linuxStatus;
        // Reuse the same provider snapshot for focus and refresh queries.
        private static LinuxStatus CurrentLinuxStatus()
        {
            var frame = Time.frameCount;
            if (frame != linuxFrame)
            {
                // Only the stock provider needs to enumerate runtime manifests.
                // Probe the older ABI once and cache one snapshot per Unity frame.
                if (!useStockStatus)
                {
                    try { linuxStatus.sessionState = ReadSession(out linuxStatus.refreshRate); }
                    catch (System.EntryPointNotFoundException) { useStockStatus = true; }
                }
                if (useStockStatus)
                    GetLinuxStatus(out linuxStatus);
                linuxFrame = frame;
            }
            return linuxStatus;
        }
        public static int LinuxSessionState =>
            Application.platform == RuntimePlatform.LinuxPlayer ? CurrentLinuxStatus().sessionState : 0;
        public static float LinuxDisplayRefreshRate =>
            Application.platform == RuntimePlatform.LinuxPlayer && XRSettings.enabled
                ? CurrentLinuxStatus().refreshRate : 0f;
        public static bool IsSessionFocused
        {
            get
            {
                if (Application.platform != RuntimePlatform.LinuxPlayer)
                    return Internal_IsSessionFocused();
                if (!XRSettings.enabled)
                    return false;
                return CurrentLinuxStatus().sessionState == 5; // XR_SESSION_STATE_FOCUSED
            }
        }

        /// <summary>
        /// Returns the change of user presence, such as when the user has taken off or put on an XR headset.
        /// If the system does not support user presence sensing, runtime assumes that the user is always present and IsUserPresent always returns True.
        /// If the system supports the sensing of user presence, returns true when detected the presence of a user and returns false when detected the absence of a user.
        /// See <a href="https://registry.khronos.org/OpenXR/specs/1.0/html/xrspec.html#XR_EXT_user_presence">XR_EXT_user_presence.</a> for reference.
        /// </summary>
        public static bool IsUserPresent => Application.platform == RuntimePlatform.LinuxPlayer || Internal_GetUserPresence();

        static readonly List<XRDisplaySubsystem> s_DisplaySubsystems = new List<XRDisplaySubsystem>();

        internal static XRDisplaySubsystem GetFirstDisplaySubsystem()
        {
            SubsystemManager.GetSubsystems(s_DisplaySubsystems);
            if (s_DisplaySubsystems.Count == 0)
                return null;

            return s_DisplaySubsystems[0];
        }

        const string LibraryName = "UnityOpenXR";

        [DllImport(LibraryName, EntryPoint = "NativeConfig_IsSessionFocused")]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool Internal_IsSessionFocused();

        [DllImport(LibraryName, EntryPoint = "NativeConfig_GetUserPresence")]
        [return: MarshalAs(UnmanagedType.U1)]
        static extern bool Internal_GetUserPresence();
    }
}
