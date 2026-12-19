using NOVR.VrUi;
using UnityEngine;

internal static class WristMenuMotionChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var rest = new Vector3(.15f, -.03f, .52f);
        var target = rest + new Vector3(.15f, 0, 0);
        var turn = Quaternion.Euler(0, 25, 0);
        var forward = new Vector3(0, 0, 1);
        var baseline = 0f;
        foreach (var hz in new[] { 60, 72, 90, 120, 144 })
        {
            var position = rest;
            var rotation = Quaternion.identity;
            var dt = 1f / hz;
            for (var i = 0; i < hz; i++)
            {
                var direction = i % 2 == 0 ? 1 : -1;
                WristMenuMotion.Follow(ref position, ref rotation, rest + new Vector3(.0015f * direction, 0, 0),
                    Quaternion.Euler(0, direction * .15f, 0), dt);
            }
            check((position - rest).magnitude == 0 && (rotation * forward - forward).magnitude == 0,
                "Stationary hand tremor does not move the pane at " + hz);
            WristMenuMotion.Follow(ref position, ref rotation, target, turn, float.NaN);
            check((position - rest).magnitude == 0, "Malformed elapsed time leaves the menu stationary");
            for (var i = 0; i < hz; i++)
            {
                var remaining = (position - target).magnitude;
                WristMenuMotion.Follow(ref position, ref rotation, target, turn, dt);
                check(position.x <= target.x && (position - target).magnitude <= remaining,
                    "Menu follows a sweep without oscillation or overshoot");
                if (i == hz / 6 - 1)
                {
                    var travel = (position - rest).magnitude;
                    if (hz == 60) baseline = travel;
                    check(travel > .14f && Math.Abs(travel - baseline) < .002f,
                        "At one sixth of a second menu motion agrees across frame rates");
                }
            }
            check((position - target).magnitude < .002f && Quaternion.Angle(rotation, turn) < .26f,
                "The menu settles inside a 2 mm and quarter-degree tolerance");
        }
    }
}
