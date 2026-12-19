using NOVR.VrUi.SpecialBehavior;
using UnityEngine;

internal static class HudWidgetSightLineChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var projections = new List<(string id, Vector2[] corners)>();
        var sightLineMargin = MathF.Tan(15 * MathF.PI / 180);
        foreach (var definition in HudWidgetCatalog.All)
        {
            var pose = definition.DefaultPose;
            var direction = Quaternion.Euler(pose.Euler) * new Vector3(0, 0, 1);
            check((pose.Position - direction * pose.Position.magnitude).magnitude < .01f,
                "Each panel faces the seated eye position: " + definition.Id);
            var half = definition.Size * (HudWidgetCatalog.MetresPerPixel * pose.Scale * .5f);
            var corners = new List<Vector2>();
            foreach (var (x, y) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
            {
                var point = pose.Position + Quaternion.Euler(pose.Euler) * new Vector3(x * half.x, y * half.y, 0);
                check(point.z > .2f, "The entire panel stays forward of the head: " + definition.Id);
                check(definition.Id == "map" ? point.y < 0 : point.y > 0,
                    "Map below the horizon, weapons and kill feed above: " + definition.Id);
                var projected = new Vector2(point.x / point.z, point.y / point.z);
                check(definition.Id == "feed" ? projected.x < -sightLineMargin : projected.x > sightLineMargin,
                    "The entire panel clears the central 30 degrees with kill feed on the left: " + definition.Id);
                corners.Add(projected);
            }
            projections.Add((definition.Id, corners.ToArray()));
        }
        for (var i = 0; i < projections.Count; i++)
            for (var j = i + 1; j < projections.Count; j++)
                check(Separated(projections[i].corners, projections[j].corners),
                    "Default panels do not overlap in the seated view: " + projections[i].id + " / " + projections[j].id);
    }

    // Perspective-projected rectangles are convex quadrilaterals. An edge
    // normal from either polygon separates every nonoverlapping pair.
    private static bool Separated(Vector2[] a, Vector2[] b)
    {
        foreach (var polygon in new[] { a, b })
            for (var i = 0; i < polygon.Length; i++)
            {
                var v = polygon[i];
                var w = polygon[(i + 1) % polygon.Length];
                var nx = v.y - w.y;
                var ny = w.x - v.x;
                var aa = a.Select(p => p.x * nx + p.y * ny).ToArray();
                var bb = b.Select(p => p.x * nx + p.y * ny).ToArray();
                if (aa.Max() <= bb.Min() || bb.Max() <= aa.Min())
                    return true;
            }
        return false;
    }
}
