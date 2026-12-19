using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi.HarmonyPatches;

// Native map side panels close by moving beyond Screen.width. Those positions
// remain visible beside a world-space VR canvas. The screen's own Image is
// outside the displayPanel that CloseScreen deactivates. In 0.35 this is a
// filled black sheet on the left FormationPanel and an outline elsewhere.
internal sealed class ClosedMfdBorder : MonoBehaviour
{
    private MFDScreen? _screen;
    private Image? _backing;
    private GameObject? _hiddenDisplay;
    private bool _suppressed, _originalEnabled;

    private void Awake()
    {
        _screen = GetComponent<MFDScreen>();
        _backing = GetComponent<Image>();
    }

    // A disabled screen can return between LateUpdate and the next camera
    // render. Reassert its closed state immediately on reactivation.
    private void OnEnable() => Refresh();

    private bool Owns(GameObject display) => display != gameObject && display.transform.IsChildOf(transform);

    internal void Refresh(bool nativeClosed = false)
    {
        // CloseScreen deactivates the display itself, so the game now owns
        // that inactive state even if we hid the child before the call.
        if (nativeClosed)
            _hiddenDisplay = null;
        if (UnityEngine.XR.XRSettings.enabled && _screen != null && !_screen.isActive)
        {
            // The 0.35 formation screen is missing from both VirtualMFD
            // screen lists. Its DisplayPanel starts active and never gets
            // CloseScreen. Hide the actual control subtree, keeping the root
            // alive for UnitGroupSelector and the game's event subscriptions.
            var display = _screen.displayPanel;
            if (display != null && display.activeSelf && Owns(display))
            {
                _hiddenDisplay = display;
                display.SetActive(false);
            }
            if (_backing == null)
            {
                _suppressed = false;
                _backing = GetComponent<Image>();
                if (_backing == null)
                    return;
            }
            if (!_suppressed)
            {
                _originalEnabled = _backing.enabled;
                _suppressed = true;
            }
            if (_backing.enabled)
                _backing.enabled = false;
        }
        else
            Restore();
    }

    private void LateUpdate() => Refresh();
    private void Restore()
    {
        if (_suppressed && _backing != null)
            _backing.enabled = _originalEnabled;
        _suppressed = false;
        var display = _hiddenDisplay;
        _hiddenDisplay = null;
        if (display != null && !display.activeSelf && Owns(display))
            display.SetActive(true);
    }
    private void OnDisable() => Restore();
    private void OnDestroy() => Restore();
}

internal static class ClosedMfdBorderPatch
{
    private static void Refresh(MFDScreen screen, bool nativeClosed = false)
    {
        var border = screen.GetComponent<ClosedMfdBorder>();
        if (border == null)
            border = screen.gameObject.AddComponent<ClosedMfdBorder>();
        border.Refresh(nativeClosed);
    }

    // Every screen starts, even those that VirtualMFD never opens or closes.
    [HarmonyPatch(typeof(MFDScreen), "Start")]
    internal static class Started
    {
        [HarmonyPostfix]
        internal static void Postfix(MFDScreen __instance) => Refresh(__instance);
    }

    [HarmonyPatch(typeof(MFDScreen), nameof(MFDScreen.CloseScreen))]
    internal static class Close
    {
        [HarmonyPostfix]
        internal static void Postfix(MFDScreen __instance) => Refresh(__instance, nativeClosed: true);
    }

    [HarmonyPatch(typeof(MFDScreen), nameof(MFDScreen.ShowScreen))]
    private static class Show
    {
        [HarmonyPostfix]
        private static void Postfix(MFDScreen __instance) => Refresh(__instance);
    }
}
