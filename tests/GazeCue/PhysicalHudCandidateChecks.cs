using NOVR;
using NOVR.MotionControls;
using NuclearOption.PhysicalHUD;
using UnityEngine;

// Nuclear Option 0.35's Physical3D HUD keeps its markers as world positions in
// PhysicalHUDMarkerManager instead of marker images on the canvas.
internal static class PhysicalHudCandidateChecks
{
    private static uint _nextId = 1000;

    private static Unit Add(PhysicalHUDMarkerManager manager, Vector3 worldPos, Unit? unit = null)
    {
        unit ??= new Unit();
        var id = _nextId++;
        UnitRegistry.Units[id] = unit;
        manager.ActiveMarkers.Add(new PhysicalHUDMarkerManager.MarkerData { worldPos = worldPos, persistentId = id });
        return unit;
    }

    internal static void Run(Action<bool, string> check)
    {
        CandidateChecks.ResetContext();
        // The world view is the game's main camera; the cue ray is measured in the interface space.
        var head = new GameObject("Tracked main camera").AddComponent<Camera>();
        head.transform.position = new Vector3(0, 0, 0);
        SceneSingleton<CameraStateManager>.i = new CameraStateManager { mainCamera = head };
        var manager = PhysicalHUDMarkerManager.i = new PhysicalHUDMarkerManager();
        var hud = CandidateChecks.Hud();
        hud.drawUnitMarkers = false;

        check(!TargetCueCandidates.Nearby(hud) && TargetCueCandidates.PickUnit(hud) == null, "physical HUD: no markers, no candidate");
        var ahead = Add(manager, new Vector3(0, 0, 5000));
        var aside = Add(manager, new Vector3(1500, 0, 5000));
        check(TargetCueCandidates.Nearby(hud) && TargetCueCandidates.PickUnit(hud) == ahead, "physical HUD: the marker on the cue ray is picked");
        check(TargetCueCandidates.Pick(hud) == null, "physical HUD: the legacy marker pick sees no canvas markers");
        hud.aircraft!.weaponManager!.Targets.Add(ahead);
        check(!TargetCueCandidates.Nearby(hud), "physical HUD: a locked unit is excluded and an off-axis one is out of the cone");
        hud.aircraft.weaponManager.Targets.Clear();

        head.transform.rotation = Quaternion.Euler(0, 16.7f, 0);
        check(TargetCueCandidates.PickUnit(hud) == aside, "physical HUD: turning the head moves the cue to the unit now in view");
        head.transform.rotation = Quaternion.identity;

        SceneSingleton<TargetListSelector>.i!.Excluded.Add(ahead);
        check(TargetCueCandidates.PickUnit(hud) == null, "physical HUD: game exclusions still apply");
        SceneSingleton<TargetListSelector>.i!.Excluded.Clear();

        var friend = new FactionHQ();
        DynamicMap.FriendlyFactions.Add(friend);
        ahead.NetworkHQ = friend;
        check(TargetCueCandidates.PickUnit(hud) == null, "physical HUD: friendly units stay off by default");
        ModConfiguration.Instance.LookCue.FriendlyUnits.Value = true;
        check(TargetCueCandidates.PickUnit(hud) == ahead, "physical HUD: friendly units are picked when enabled");
        ModConfiguration.Instance.LookCue.FriendlyUnits.Value = false;
        ahead.NetworkHQ = null;

        ahead.disabled = true;
        check(TargetCueCandidates.PickUnit(hud) == null, "physical HUD: a destroyed unit is skipped");
        ahead.disabled = false;
        var behind = Add(manager, new Vector3(0, 0, -5000));
        manager.ActiveMarkers.RemoveAt(0);
        check(TargetCueCandidates.PickUnit(hud) == null, "physical HUD: a unit behind the head is never picked");

        manager.ActiveMarkers.Clear();
        var enemy = new FactionHQ();
        var gazed = Add(manager, new Vector3(0, 0, 5000), new Unit { NetworkHQ = enemy });
        var threat = Add(manager, new Vector3(250, 0, 5000), new Unit { NetworkHQ = enemy });
        threat.definition.Threat = 1.5f;
        gazed.definition.Threat = 1f;
        ModConfiguration.Instance.LookCue.LockPriority.Value = GazeLockPriority.Game;
        check(TargetCueCandidates.PickUnit(hud) == gazed, "physical HUD, Game priority: the unit under the cue beats a bigger threat off to the side");
        head.transform.rotation = Quaternion.Euler(0, 2.6f, 0);
        check(TargetCueCandidates.PickUnit(hud) == threat, "physical HUD, Game priority: looking at the other unit picks it");
        head.transform.rotation = Quaternion.identity;
        var far = Add(manager, new Vector3(0, 0, 5000), new Unit { NetworkHQ = enemy });
        far.definition.Threat = 5f;
        check(TargetCueCandidates.PickUnit(hud) == far, "physical HUD, Game priority: at the same angle the bigger threat wins");
        ModConfiguration.Instance.LookCue.LockPriority.Value = GazeLockPriority.UnitsBeforeMissiles;

        hud.drawUnitMarkers = true;
        check(TargetCueCandidates.PickUnit(hud) == null, "legacy HUD: the physical marker list is not used");
        PhysicalHUDMarkerManager.i = null;
        SceneSingleton<CameraStateManager>.i = null;
        _ = behind;
    }
}
