using System;
using NOVR.VrUi;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;

namespace NOVR.MotionControls;

// Read-only performance information, refreshed on demand after the startup log.
internal sealed class PcVrCapabilities : MonoBehaviour
{
    internal static string Report { get; private set; } = "Waiting for the VR runtime…";
    private float _nextCheck;
    private bool _reported;
    private bool _queryWarning;
    private void Update()
    {
        if (Time.unscaledTime < _nextCheck)
            return;
        _nextCheck = Time.unscaledTime + 1;
        if (!XRSettings.enabled)
        {
            Report = "VR runtime is not active.";
            _reported = false;
            _queryWarning = false;
            return;
        }
        if (_reported && !WristMenu.IsPerformancePage)
            return;
        try
        {
            var runtime = OpenXRRuntime.name;
            if (string.IsNullOrWhiteSpace(runtime))
                runtime = "OpenXR";
            var backend = SystemInfo.graphicsDeviceType.ToString();
            var width = XRSettings.eyeTextureWidth;
            var height = XRSettings.eyeTextureHeight;
            var eyeSize = width > 0 && height > 0 ? $"{width} × {height} per eye" : "Waiting for eye textures";
            var shadowStatus = Rendering.SharedEyeShadows.Enabled
                ? (Rendering.SharedEyeShadows.Active ? "Shadows: one map shared by both eyes\n" : "Shadows: sharing is on but not in use right now\n")
                : "";
            var screenStatus = Rendering.CockpitScreenCadence.Enabled
                ? (Rendering.CockpitScreenCadence.Active ? "Cockpit screens: alternating half-rate\n" : "Cockpit screens: half-rate on, waiting for cockpit\n")
                : "";
            Report = $"Runtime: {runtime}\nGraphics: {backend}\n\nHeadset rendering: {eyeSize}\n" +
                $"Desktop mirror: {Screen.width} × {Screen.height}\n" +
                shadowStatus + screenStatus + "\n" +
                // Startup problems (another game version, adjustments that
                // could not be installed) take the place of the general advice.
                (Compatibility.StartupDiagnostics.Warnings.Count > 0
                    ? Compatibility.StartupDiagnostics.Summary
                    : "Lower headset resolution if the GPU is overloaded.\n" +
                      "A lower refresh rate allows more time per frame.\n\n" +
                      "Mirror size does not change headset resolution.");
            _queryWarning = false;
            // The Linux provider creates the eye textures on the render
            // thread after XR starts. Wait for the actual size before logging.
            if (!_reported && width > 0 && height > 0)
            {
                Debug.Log($"[NOVR] PC VR performance: runtime={runtime} {OpenXRRuntime.version}; graphics={backend}; " +
                    $"eyeTexture={width}x{height}; desktopMirror={Screen.width}x{Screen.height}.");
                _reported = true;
            }
        }
        catch (Exception e)
        {
            Report = "VR performance information is not available yet.";
            if (!_queryWarning)
                Debug.LogWarning("[NOVR] VR performance query deferred: " + e.GetType().Name);
            _queryWarning = true;
        }
    }
}
