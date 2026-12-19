using System.Reflection;
using NOVR;
using NOVR.MotionControls;
using NOVR.VrCamera;
using NOVR.VrUi.HarmonyPatches;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

internal static class MarkerProjectionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        CandidateChecks.ResetContext();
        var main = APIBus.MainCamera = new GameObject("Aircraft view").AddComponent<Camera>();
        var overlay = APIBus.CockpitHudCamera!;
        var primary = CandidateChecks.Marker(Vector3.zero);
        var secondary = CandidateChecks.Marker(Vector3.zero);
        var hud = SceneSingleton<CombatHUD>.i = CandidateChecks.Hud(primary, secondary);
        hud.targetArrow = new GameObject("Arrow").AddComponent<Image>();
        hud.targetArrowTail = new GameObject("Tail").transform;
        hud.targetText = new GameObject("Label").AddComponent<TextMeshProUGUI>();
        var hq = new FactionHQ();
        var prefix = typeof(HUDUnitMarkerViewPositionPatch).GetNestedType("UpdatePositionPatch", BindingFlags.NonPublic)!
            .GetMethod("Prefix", BindingFlags.NonPublic | BindingFlags.Static)!
            .CreateDelegate<Func<HUDUnitMarker, FactionHQ, GlobalPosition, Vector3, bool>>();
        bool Update(HUDUnitMarker marker) => prefix(marker, hq, default, default);

        var image = primary.image!;
        image.gameObject.layer = 5;
        primary.outdated = true;
        foreach (var position in new[] { Vector3.zero, new Vector3(.13f, -.3f, -.2f), new Vector3(42, -17, 6) })
        {
            main.transform.SetPositionAndRotation(new Vector3(1340, 452, 917) + position, Quaternion.Euler(-18, 142, 39));
            overlay.transform.SetPositionAndRotation(position, Quaternion.Euler(14, -48, -34));
            hq.Known = main.transform.position + main.transform.forward * 125;
            check(!Update(primary) && image.enabled && TargetCueCandidates.Pick(hud) == primary,
                "known contact is projected and selectable after lean or recenter");
            check(image.gameObject.layer == 30, "fresh desktop unitIcon is on the XR UI layer from its first projection");
            var expected = overlay.transform.position + overlay.transform.forward * 1000;
            check((expected - image.transform.position).sqrMagnitude < .00001f && image.transform.rotation == overlay.transform.rotation,
                "world bearing and billboard roll use the current pair of camera poses");
            hq.Known = null;
            Update(primary);
            check(!image.enabled && !TargetCueCandidates.Nearby(hud) && TargetCueCandidates.Pick(hud) == null,
                "lost last-known position immediately retires the image from native paint, the cue and tap selection");
        }
        check(primary.unit!.PositionReads == 0, "outdated contacts never consult live unit coordinates");
        primary.outdated = false;
        main.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        overlay.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        foreach (var bad in new[] { Vector3.zero, Vector3.forward * 1e-7f, Vector3.forward * -10, new Vector3(4, 2, 0),
                     new Vector3(0, 0, float.NaN), Vector3.forward * float.MaxValue })
        {
            primary.unit.Position = Vector3.forward * 100;
            Update(primary);
            check(image.enabled && TargetCueCandidates.Nearby(hud), "next valid projection restores eligibility");
            primary.unit.Position = bad;
            Update(primary);
            check(!image.enabled && !TargetCueCandidates.Nearby(hud), "failed projection cannot leave the old on-axis marker active");
        }

        primary.selected = secondary.selected = true;
        hud.Targets.Add(primary.unit);
        hud.Targets.Add(secondary.unit!);
        primary.unit.Position = new Vector3(100, 0, 30);
        secondary.unit!.Position = Vector3.forward * 120;
        foreach (var zoom in new[] { 1f, 1.5f, 2.5f, 6f })
        {
            VrCameraZoom.CurrentFactor = zoom;
            Update(primary);
            var pinned = hud.targetArrow.transform.position;
            Update(secondary);
            check(!image.enabled && secondary.image!.enabled && hud.targetArrow.enabled && hud.targetText.enabled &&
                hud.targetArrow.transform.position == pinned, "secondary target cannot steal or clear the primary arrow");
            // A symmetric 90-degree frustum has unit slope. The old fixed
            // 25-degree world edge projected beyond both eyes at 2.5x.
            var eye = new VrZoomMath.Mat4
            {
                M00 = 1, M01 = 0, M02 = 0, M03 = 0,
                M10 = 0, M11 = 1, M12 = 0, M13 = 0,
                M20 = 0, M21 = 0, M22 = -1, M23 = 0,
                M30 = 0, M31 = 0, M32 = 0, M33 = 1
            };
            VrZoomMath.ZoomProjection(1, 1, 0, 0, eye, 0, 0, 1, zoom, out var xScale, out _, out var offset, out _);
            var x = xScale * pinned.x / pinned.z - offset;
            check(Math.Abs(x - MathF.Tan(25 * Mathf.Deg2Rad)) < .0001f, "arrow stays at the same visible projected radius under XR zoom");
            check(secondary.image!.transform.position == Vector3.forward * 1000, "zoom preserves on-axis marker bearings");
        }
        primary.outdated = true;
        Update(primary);
        check(!hud.targetArrow.enabled && !hud.targetText.enabled && !image.enabled, "old primary arrow and label clear as soon as tracking is lost");
        hq.Known = Vector3.forward * 170;
        Update(primary);
        check(image.enabled && !hud.targetArrow.enabled, "reacquired primary can return to an on-axis marker");
        XRSettings.enabled = false;
        hq.Known = null;
        check(Update(primary) && image.enabled, "desktop passes untouched to native positioning");
        VrCameraZoom.CurrentFactor = 1;
        CandidateChecks.ResetContext();
        CheckVelocityVector(check, main);
        APIBus.MainCamera = null;
        CandidateChecks.ResetContext();
    }

    private static void CheckVelocityVector(Action<bool, string> check, Camera main)
    {
        var project = typeof(FlightHudVelocityVectorPatch).GetNestedType("UpdatePatch", BindingFlags.NonPublic)!
            .GetMethod("Postfix", BindingFlags.NonPublic | BindingFlags.Static)!.CreateDelegate<Action<FlightHud>>();
        var hud = new FlightHud();
        var vector = hud.velocityVector;
        var body = hud.CurrentAircraft!.cockpit!.rb!;
        var overlay = APIBus.CockpitHudCamera!;
        body.linearVelocity = Vector3.forward * 140;
        vector.transform.position = new Vector3(960, 540, 0);
        APIBus.MainCamera = null;
        project(hud);
        check(!vector.enabled, "no desktop pixel coordinates leak into XR when the world camera is unavailable");
        APIBus.MainCamera = main;
        APIBus.CockpitHudCamera = null;
        vector.enabled = true;
        project(hud);
        check(!vector.enabled, "missing overlay camera suppresses the flight path vector");
        APIBus.CockpitHudCamera = overlay;
        overlay.transform.SetPositionAndRotation(new Vector3(.12f, .3f, -.2f), Quaternion.Euler(24, -153, 43));
        project(hud);
        var expected = overlay.transform.position + overlay.transform.forward * 1000;
        check(vector.enabled && (expected - vector.transform.position).sqrMagnitude < .00001f &&
            vector.transform.rotation == overlay.transform.rotation, "returning camera restores vector using current pose and roll");
        body.linearVelocity = Vector3.forward * -120;
        project(hud);
        check(!vector.enabled, "rearward flight path cannot leave a stale forward vector");
        body.linearVelocity = Vector3.forward * 100;
        vector.gameObject.SetActive(false);
        project(hud);
        check(!vector.gameObject.activeSelf && !vector.enabled, "native inactive vector stays inactive");
        vector.gameObject.SetActive(true);
        hud.LegacyHUDVisible = false;
        project(hud);
        check(!vector.enabled, "physical mode retains native ownership");
    }
}
