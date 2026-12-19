using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR.VrUi;

// The native canvas remains the default. The opt-in path keeps the game's
// physical mode only if its own camera can participate in the stereo stack.
internal sealed class LegacyHudSession
{
    private HUDModeManager? _owner;
    private HUDMode _previousMode;
    private bool _quitting;

    private readonly PhysicalHudStereo _stereo;

    internal LegacyHudSession() : this(System.Environment.GetEnvironmentVariable("NOVR_PHYSICAL_HUD") == "1") { }
    internal LegacyHudSession(bool physical) => _stereo = new PhysicalHudStereo(physical);

    internal void LateUpdate()
    {
        var mode = SceneSingleton<HUDModeManager>.i;
        if (_quitting || mode == null || !mode.isActiveAndEnabled)
            _stereo.Release();
        else if (!_stereo.Present(mode))
            Update();
    }

    internal void Update()
    {
        if (_quitting)
            return;
        var current = XRSettings.enabled ? SceneSingleton<HUDModeManager>.i : null;
        if (_owner is not null && !ReferenceEquals(current, _owner))
            Release();

        if (current != null && current.isActiveAndEnabled && _stereo.RequestedFor(current))
            return;
        _stereo.Release();
        if (current == null || !current.isActiveAndEnabled || current.CurrentMode == HUDMode.LegacyCanvas)
            return;

        // Run from the persistent UI manager, not the flight canvas. Opening
        // the tactical map temporarily disables the latter.
        if (_owner == null)
            Application.quitting += OnQuit;
        _owner = current;
        _previousMode = current.CurrentMode;
        HudModeNotice.SetMode(current, HUDMode.LegacyCanvas);
    }

    private void OnQuit()
    {
        // CombatHUD's mode callback rebuilds the active weapon sight. Its
        // renderer can already be destroyed by the time OnDisable runs.
        _quitting = true;
        Release();
    }

    internal void Release()
    {
        _stereo.Release();
        var owner = _owner;
        if (owner is null)
            return;
        Application.quitting -= OnQuit;
        _owner = null;
        // SetMode dispatches to the live scene's singletons. Never restore a
        // stale scene via that event after a replacement has taken ownership.
        if (!_quitting && owner != null && owner == SceneSingleton<HUDModeManager>.i &&
            owner.isActiveAndEnabled && owner.CurrentMode == HUDMode.LegacyCanvas)
            HudModeNotice.SetMode(owner, _previousMode);
    }
}

// 0.35 sends a synchronous game message before applying the HUD and raising
// OnHUDModeChanged. Consume only that one notification on NOVR's own calls.
[HarmonyPatch(typeof(MessageUI), nameof(MessageUI.GameMessage), new[] { typeof(string) })]
internal static class HudModeNotice
{
    [System.ThreadStatic] private static (MessageUI? Target, string? Text) _expected;

    internal static void SetMode(HUDModeManager owner, HUDMode mode)
    {
        var previous = _expected;
        var ui = SceneSingleton<GameplayUI>.i;
        _expected = ui == null ? default : (ui.MessageUI, $"HUD Mode: {mode}");
        try { owner.SetMode(mode); }
        finally { _expected = previous; }
    }

    [HarmonyPrefix]
    internal static bool Prefix(MessageUI __instance, string __0)
    {
        if (!ReferenceEquals(_expected.Target, __instance) || _expected.Text != __0)
            return true;
        _expected = default;
        return false;
    }
}
