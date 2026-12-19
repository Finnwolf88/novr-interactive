using System.Numerics;
using NOVR.MotionControls;

internal static class CockpitWireChecks
{
    internal static void Run(Action<string, Action> check, Action<bool> truth)
    {
        var panel = new[] { Vector3.Zero, Vector3.UnitX, Vector3.One - Vector3.UnitZ,
            Vector3.Zero, Vector3.One - Vector3.UnitZ, Vector3.UnitY };
        var faces = new[] { 0, 1, 2, 3, 4, 5 };
        check("Hammerhead wires weld UV seams, omit planar diagonals and preserve creases", () =>
        {
            var original = panel.ToArray();
            var flat = CockpitWireGeometry.Build(panel, faces, Vector3.One, false);
            truth(flat.Length == 4);
            truth(flat.All(e => Vector3.Distance(panel[e.A], panel[e.B]) == 1));
            var folded = panel.ToArray();
            folded[5] += Vector3.UnitZ;
            var ridge = CockpitWireGeometry.Build(folded, faces, Vector3.One, false);
            truth(ridge.Length == 5);
            truth(panel.SequenceEqual(original));
        });

        check("Crossed wire strips preserve width at asymmetric and mirrored handle scales", () =>
        {
            foreach (var scale in new[] { new Vector3(.025f, .05f, .025f), new Vector3(-.1f, .02f, .3f) })
            {
                var edges = CockpitWireGeometry.Build(panel, faces, scale, false);
                truth(edges.Length == 4);
                foreach (var line in edges)
                {
                    var delta = (panel[line.B] - panel[line.A]) * scale;
                    var across = line.Across * scale;
                    var up = line.Up * scale;
                    truth(Math.Abs(Vector3.Dot(across, up)) < 1e-9f);
                    truth(Math.Abs(Vector3.Dot(delta, across)) < 1e-9f);
                    truth(Math.Abs(Vector3.Dot(delta, up)) < 1e-9f);
                    truth(Math.Abs(across.Length() - CockpitWireGeometry.Radius) < 1e-7f);
                    truth(Math.Abs(up.Length() - CockpitWireGeometry.Radius) < 1e-7f);
                }
            }
        });

        check("Separate surfaces closer than the simplification grid never acquire bridging wires", () =>
        {
            var layers = panel.Concat(panel.Select(v => v + Vector3.UnitZ * .001f)).ToArray();
            var triangles = faces.Concat(faces.Select(i => i + panel.Length)).ToArray();
            var edges = CockpitWireGeometry.Build(layers, triangles, Vector3.One, false);
            truth(edges.Length == 8);
            truth(edges.All(e => layers[e.A].Z == layers[e.B].Z));
            truth(edges.Count(e => layers[e.A].Z == 0) == 4);
        });

        check("A curved grip can shed a diagonal without opening its boundary", () =>
        {
            var curve = panel.ToArray();
            curve[5] += new Vector3(.16f, 0, .11f);
            var lines = CockpitWireGeometry.Build(curve, faces, Vector3.One, false);
            truth(lines.Length == 4);
            truth(lines.SelectMany(l => new[] { l.A, l.B }).GroupBy(i => i).All(g => g.Count() == 2));
        });

        check("Degenerate controls never produce invalid wire offsets", () =>
        {
            truth(CockpitWireGeometry.Build(panel, new[] { 0, 1, 3 }, Vector3.One, false).Length == 0);
            var rejected = 0;
            foreach (var action in new Action[]
            {
                () => CockpitWireGeometry.Build(panel, faces, Vector3.Zero, false),
                () => CockpitWireGeometry.Build(panel, new[] { 1, 2 }, Vector3.One, false),
                () => CockpitWireGeometry.Build(panel, new[] { -1, 1, 2 }, Vector3.One, false),
                () => CockpitWireGeometry.Build(panel, faces, new Vector3(float.NaN), false)
            })
            {
                try { action(); }
                catch (ArgumentException) { rejected++; }
            }
            truth(rejected == 4);
        });
    }
}
