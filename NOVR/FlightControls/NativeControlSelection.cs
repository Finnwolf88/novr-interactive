using System.Collections.Generic;
using UnityEngine;

namespace NOVR.MotionControls;

// A helicopter changes the throttle assembly, never the shared flight stick.
internal static class NativeControlSelection
{
    internal static string Source(bool stick, bool collective) =>
        !stick && collective ? "UtilityHelo1" : "SmallFighter1";

    internal static bool FittedFs20(bool stick, bool collective, bool foundStandard) =>
        foundStandard && (stick || !collective);

    // The C-75 exposes both seats' sticks through one Cockpit. Only take
    // ownership of the stick closest to the game's occupied seat anchor.
    internal static void LimitToPilotStick(List<Transform> sources, bool stick, int crewCount, Transform? viewpoint)
    {
        if (!stick || crewCount < 2 || sources.Count < 2)
            return;

        Transform? nearest = null;
        if (viewpoint != null)
        {
            var eye = viewpoint.position;
            var best = float.PositiveInfinity;
            foreach (var source in sources)
            {
                var distance = (source.position - eye).sqrMagnitude;
                if (distance < best)
                {
                    best = distance;
                    nearest = source;
                }
            }
        }
        // Leave every native stick visible when the seat cannot be identified.
        sources.Clear();
        if (nearest != null)
            sources.Add(nearest);
    }
}
