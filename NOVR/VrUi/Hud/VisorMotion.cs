using System;

namespace NOVR.VrUi.SpecialBehavior;

// Time and angles use the same units as PhysicalHUDAppManager. Separate
// thresholds prevent repeated attach/detach near the edge of the forward HUD.
internal struct VisorMotion
{
    private float _progress;
    internal bool Docked { get; private set; }
    internal float Advance(float angle, float dock, float undock, float seconds)
    {
        if (angle > dock) Docked = true;
        else if (angle < undock) Docked = false;
        var step = Math.Max(0f, seconds) * 4f;
        _progress = Docked ? Math.Min(1f, _progress + step) : Math.Max(0f, _progress - step);
        return _progress * _progress * (3f - 2f * _progress);
    }
}
