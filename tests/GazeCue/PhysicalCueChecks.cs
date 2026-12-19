using System.Reflection;
using NOVR;
using NOVR.MotionControls;
using NOVR.VrUi;
using NOVR.VrUi.HarmonyPatches;
using NuclearOption.PhysicalHUD;
using UnityEngine;

internal static class PhysicalCueChecks
{
    internal static void Run(Action<bool, string> check)
    {
        CandidateChecks.ResetContext();
        var main = APIBus.MainCamera = new GameObject("World").AddComponent<Camera>();
        main.transform.position = new Vector3(82, 3, -19);
        main.transform.rotation = Quaternion.Euler(12, 31, -10);
        var one = CandidateChecks.Marker(Vector3.zero);
        var two = CandidateChecks.Marker(Vector3.zero);
        var hud = SceneSingleton<CombatHUD>.i = CandidateChecks.Hud(one, two);
        hud.drawUnitMarkers = false;
        var root = PhysicalHudStereo.Current = new PhysicalHUDRoot { CurrentAircraft = hud.aircraft! };
        var settings = ModConfiguration.Instance.LookCue;
        settings.VerticalDegrees.Value = 4;
        settings.LockPriority.Value = GazeLockPriority.Game;
        var aim = GazeCueRay.Direction(main.transform);
        root.MarkerManager.Add(one.unit!, main.transform.position + aim * 5000, 100);
        root.MarkerManager.Add(two.unit!, main.transform.position + aim * 600 + main.transform.rotation * new Vector3(15, 0, 0), 200);
        var cue = new GameObject("cue").AddComponent<TargetAcquisitionCue>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var tick = typeof(TargetAcquisitionCue).GetMethod("LateUpdate", flags)!.CreateDelegate<Action>(cue);
        tick();
        var view = (GameObject)typeof(TargetAcquisitionCue).GetField("_view", flags)!.GetValue(cue)!;
        check(view.activeSelf && view.transform.localPosition.z > 98 && view.transform.localPosition.z <= 100 &&
            root.HMDCenterController.TargetDesignator.forceRenderingOff && hud.PhysicalScores == 0,
            "Only the stereo cue replaces the native diamond at physical collimation distance without scoring each frame");
        check(!GazeTargetSelectionPatch.Prefix(hud, false) && hud.SelectedCalls.Single() == two.unit &&
            hud.PhysicalScores == 2 && one.unit!.PositionReads == 0 && two.unit!.PositionReads == 0,
            "Native physical priority sees only the rendered marker buffer and selects once");
        DynamicMap.FriendlyFactions.Add(one.unit!.NetworkHQ = new FactionHQ());
        check(!GazeTargetSelectionPatch.Prefix(hud, false) && hud.SelectedCalls.Count == 1 &&
            Debug.Messages.Last().Contains("excludedFriendly=1"), "No duplicate or accidental allied physical lock");
        settings.FriendlyUnits.Value = true;
        SceneSingleton<TargetListSelector>.i!.Excluded.Add(one.unit);
        check(!GazeTargetSelectionPatch.Prefix(hud, false) && hud.SelectedCalls.Count == 1, "Native filters apply even with allies enabled");
        SceneSingleton<TargetListSelector>.i.Excluded.Clear();
        check(!GazeTargetSelectionPatch.Prefix(hud, false) && hud.SelectedCalls.Last() == one.unit, "Explicit ally selection reaches native endpoint");
        check(GazeTargetSelectionPatch.Prefix(hud, true) && hud.targetDesignator.transform.position.z == 0 &&
            hud.targetDesignator.transform.position.y > 540, "Physical paint uses the adjusted screen-pixel position and native group selection");
        PhysicalHudStereo.Current = null;
        tick();
        check(!view.activeSelf && !root.HMDCenterController.TargetDesignator.forceRenderingOff, "Release restores the native diamond and hides any old cue");
        CandidateChecks.ResetContext();
    }
}
namespace UnityEngine { public sealed class MeshRenderer { public bool forceRenderingOff; } }
namespace NOVR.VrUi { internal static class PhysicalHudStereo { internal static PhysicalHUDRoot? Current; } }
namespace NuclearOption.PhysicalHUD
{
    internal sealed class PhysicalHUDRoot
    {
        internal Aircraft CurrentAircraft = null!;
        internal float CollimationDistance = 100;
        internal readonly MarkerManager MarkerManager = new();
        internal readonly Hmd HMDCenterController = new();
    }
    internal sealed class Hmd { internal readonly MeshRenderer TargetDesignator = new(); }
    internal sealed class MarkerManager
    {
        internal bool isActiveAndEnabled = true;
        internal int ActiveMarkerCount => ActiveMarkers.Count;
        internal readonly List<(Vector3 worldPos, Vector2 screenPos, Unit unit)> ActiveMarkers = new();
        internal void Add(Unit unit, Vector3 world, float x) => ActiveMarkers.Add((world, new Vector2(x, 540), unit));
        internal Unit GetUnit(int i) => ActiveMarkers[i].unit;
    }
}
