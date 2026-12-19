using UnityEngine;

namespace NOVR.MotionControls;

// Only the remote Hammerhead seat puts the aircraft's own hull in the
// pilot's hand space. Never infer this from missing seats or display names.
internal static class HammerheadView
{
    internal static bool IsActive(Aircraft? aircraft) =>
        aircraft != null && aircraft.definition != null && aircraft.definition.jsonKey == "UCAV1";

    // The HUD camera follows the same tracked pose, but renders after the
    // aircraft with a fresh depth buffer. Keep the local grip poses unchanged.
    internal static Transform TrackingRoot(Aircraft? aircraft, Transform gameRoot)
    {
        if (IsActive(aircraft))
        {
            var hud = APIBus.CockpitHudCamera;
            if (hud != null && hud.transform.parent != null)
                return hud.transform.parent;
        }
        return gameRoot;
    }
}
