using UnityEngine;

namespace NOVR.VrUi.SpecialBehavior;

[DefaultExecutionOrder(150)]
public class NOVRStatusDisplayBehavior : UIRenderedCanvasBehavior
{
    private void LateUpdate()
    {
        // FlightHud suppresses this native damage display during recovery.
        if (CockpitAlerts.InRecovery)
            return;
        transform.position = new Vector3(630f, 145f, 1000f);
    }
}
