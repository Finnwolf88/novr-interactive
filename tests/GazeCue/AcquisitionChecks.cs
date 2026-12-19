using System.Reflection;
using NOVR;
using NOVR.MotionControls;
using NOVR.VrUi.HarmonyPatches;
using UnityEngine;
using UnityEngine.XR;

internal static class AcquisitionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        CandidateChecks.ResetContext();
        var config = ModConfiguration.Instance;
        config.TargetCue.Value = TargetCueMode.Context;
        config.LookCue.LockPriority.Value = GazeLockPriority.Game;
        var marker = CandidateChecks.Marker(Vector3.forward * 1000);
        var hud = SceneSingleton<CombatHUD>.i = CandidateChecks.Hud(marker);
        var camera = APIBus.CockpitHudCamera!;
        var native = hud.targetDesignator;
        native.gameObject.SetActive(false);
        native.transform.position = Vector3.forward * -1000;
        marker.image!.canvasRenderer.Alpha = 0;
        var ally = marker.unit!.NetworkHQ = new FactionHQ();
        DynamicMap.FriendlyFactions.Add(ally);
        var owner = new GameObject("Owner").AddComponent<TargetAcquisitionCue>();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        var tick = typeof(TargetAcquisitionCue).GetMethod("LateUpdate", flags)!.CreateDelegate<Action>(owner);
        GameObject? View() => (GameObject?)typeof(TargetAcquisitionCue).GetField("_view", flags)!.GetValue(owner);
        Debug.Messages.Clear();
        tick();
        check(View() == null && !GazeTargetSelectionPatch.Prefix(hud, false) && hud.SelectedCalls.Count == 0 &&
            Debug.Messages.Last().Contains("excludedFriendly=1"), "the default cue and tap skip allies and explain the missed tap");
        config.LookCue.FriendlyUnits.Value = true;
        var filters = SceneSingleton<TargetListSelector>.i!;
        filters.Excluded.Add(marker.unit);
        tick();
        check(View() == null && !GazeTargetSelectionPatch.Prefix(hud, false) && hud.SelectedCalls.Count == 0,
            "friendly opt-in still respects the game's active target filters");
        filters.Excluded.Clear();
        native.transform.position = Vector3.forward * -1000;
        tick();
        var view = View()!;
        check(view.activeSelf && view.layer == 30 && view.GetComponent<Canvas>().worldCamera == camera &&
            view.transform.parent == camera.transform && view.transform.localPosition.z < camera.farClipPlane &&
            view.GetComponent<CanvasGroup>().alpha > 0 && !view.GetComponent<CanvasGroup>().blocksRaycasts,
            "tracked cue appears on the HUD camera with an inactive and stale weapon graphic");
        var messages = Debug.Messages.Count;
        tick();
        check(Debug.Messages.Count == messages && ControllerActions.Instance == null && hud.SelectedCalls.Count == 0,
            "a steady hands-free look requires no grip, never auto-selects and emits no repeated log");
        check(!GazeTargetSelectionPatch.Prefix(hud, false) && hud.SelectedCalls.Single() == marker.unit &&
            marker.Assessed.Count == 1, "explicit tap uses game priority while native designator is hidden");
        tick();
        check(!view.activeSelf, "cue retires after the last eligible contact is selected");
        var other = CandidateChecks.Marker(Vector3.forward * 1000);
        hud.Add(other);
        hud.targetDesignator = null!;
        tick();
        check(view.activeSelf && native.GetComponent<CanvasGroup>() == null &&
            !GazeTargetSelectionPatch.Prefix(hud, false) && hud.SelectedCalls.Last() == other.unit && other.Assessed.Count == 0,
            "missing graphic releases native suppression and uses angular fallback for a valid tap");
        config.TargetCue.Value = TargetCueMode.Always;
        tick();
        check(view.activeSelf, "Always mode can display the cue over empty space");
        BootHandler.IsBooting = true;
        tick();
        check(!view.activeSelf, "boot still owns the HUD");
        BootHandler.IsBooting = false;
        hud.isActiveAndEnabled = false;
        tick();
        check(!view.activeSelf, "the whole HUD being disabled still suppresses the cue");
        hud.isActiveAndEnabled = true;
        hud.targetDesignator = native;
        tick();
        XRSettings.enabled = false;
        tick();
        check(!view.activeSelf && native.GetComponent<CanvasGroup>() == null, "leaving XR restores the native designator");
        config.TargetCue.Value = TargetCueMode.Context;
        CandidateChecks.ResetContext();
    }
}
