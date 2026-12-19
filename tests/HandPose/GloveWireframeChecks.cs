using NOVR.MotionControls;
using UnityEngine;

internal static class GloveWireframeChecks
{
    internal static void Run(Action<bool, string> check)
    {
        Time.unscaledDeltaTime = 1f / 90;
        foreach (var left in new[] { true, false })
        {
            var game = new GameObject("world tracking").transform;
            var hud = new GameObject("HUD tracking").transform;
            game.SetPositionAndRotation(new Vector3(2400, 500, -1200), Quaternion.Euler(7, 43, -12));
            CockpitWireframe.Last = null;
            using var ordinary = new RiggedGlove(left, game, new Material(), default);
            check(CockpitWireframe.Last == null, "Normal gloves must never request the wireframe renderer");
            using var remote = new RiggedGlove(left, hud, null, default, wireframe: true);
            var lines = CockpitWireframe.Last!;
            var source = remote.Renderer.sharedMesh;
            check(lines.Renderer == remote.Renderer && remote.Renderer.sharedMaterial == null &&
                  remote.Root.gameObject.Components.OfType<SkinnedMeshRenderer>().Count() == 1,
                "Hammerhead must use a single skinned renderer without a solid glove material");
            check(source.uv.Length == 0 && source.normals.Length == 0 &&
                  source.vertices.SequenceEqual(ordinary.Renderer.sharedMesh.vertices) &&
                  source.boneWeights.SequenceEqual(ordinary.Renderer.sharedMesh.boneWeights) &&
                  source.bindposes.SequenceEqual(ordinary.Renderer.sharedMesh.bindposes),
                "The wireframe source must preserve the authored glove geometry and skin");
            CheckGeometry(source, check);
            var sample = new ControllerSample { Valid = true, Position = new(.12f, -.1f, .18f), Rotation = Quaternion.identity };
            var socket = new Pose(new(.1f, -.2f, .25f), Quaternion.Euler(5, -12, 17));
            for (var frame = 0; frame < 40; frame++)
            {
                sample.Trigger = frame >= 10 ? 1 : 0;
                sample.Primary = frame >= 20;
                Pose? grip = frame is >= 5 and < 30 ? socket : null;
                ordinary.Pose(sample, grip, !left, false);
                remote.Pose(sample, grip, !left, false);
                check(remote.Root.localPosition.Equals(ordinary.Root.localPosition) &&
                      remote.Renderer.bones.Select(b => b.localRotation).SequenceEqual(ordinary.Renderer.bones.Select(b => b.localRotation)) &&
                      remote.TrackingTouchPoint(sample, true).Equals(ordinary.TrackingTouchPoint(sample, true)),
                    "Changing render space must preserve stick/throttle, finger animations and raw contact");
            }
            remote.Pose(default, null, false, false);
            check(!remote.Root.gameObject.activeSelf && lines.Refreshes == 40 && CockpitWireframe.Last == lines,
                "Refresh the tint on visible frames without recreating the wireframe or drawing stale tracking");
            remote.Pose(sample, null, false, false);
            check(remote.Root.gameObject.activeSelf && lines.Refreshes == 41, "The same hand must return after tracking recovery");
            remote.Dispose();
            remote.Dispose();
            check(lines.Disposals == 1 && source.DestroyCount == 1 && hud.Children.Count == 0,
                "Leaving the remote seat must release each owned resource once");
            CockpitWireframe.Fail = true;
            var failed = false;
            try
            {
                using var unexpected = new RiggedGlove(left, hud, null, default, wireframe: true);
            }
            catch (InvalidOperationException)
            {
                failed = true;
            }
            finally { CockpitWireframe.Fail = false; }
            check(failed && hud.Children.Count == 0, "A missing wireframe must release the entire glove hierarchy");
        }
    }

    private static void CheckGeometry(Mesh source, Action<bool, string> check)
    {
        var positions = source.vertices.Select(v => v.N).ToArray();
        var edges = CockpitWireGeometry.Build(positions, source.triangles, System.Numerics.Vector3.One, true);
        // Both bundled gloves previously drew about 1,710 lines each. Open
        // up the lattice while retaining the same ~585 surface landmarks.
        check(edges.Length is >= 1150 and <= 1400 &&
              edges.SelectMany(edge => new[] { edge.A, edge.B }).Distinct().Count() is >= 550 and <= 620,
            "Glove wires must remain sparse without flattening the silhouette");
        check(edges.Select(edge => (edge.A, edge.B)).Distinct().Count() == edges.Length &&
              edges.All(edge => edge.A < edge.B), "Each anatomical edge should glow only once");
        var joints = new HashSet<int>();
        foreach (var edge in edges)
        {
            foreach (var index in new[] { edge.A, edge.B })
            {
                var skin = source.boneWeights[index];
                if (skin.weight0 > .3f) joints.Add(skin.boneIndex0);
                if (skin.weight1 > .3f) joints.Add(skin.boneIndex1);
                if (skin.weight2 > .3f) joints.Add(skin.boneIndex2);
                if (skin.weight3 > .3f) joints.Add(skin.boneIndex3);
            }
        }
        // The five tip bones are unweighted contact markers. Each finger
        // must retain its full chain of deforming joints through the distal.
        for (var bone = GloveBones.Wrist; bone <= GloveBones.LittleDistal; bone++)
        {
            if (bone is GloveBones.ThumbTip or GloveBones.IndexTip or GloveBones.MiddleTip or GloveBones.RingTip)
                continue;
            check(joints.Contains(bone), "Wireframe simplification dropped a skinned glove joint: " + bone);
        }
    }
}

namespace NOVR.MotionControls
{
    // Exercise the real glove rig and observe its calls at the rendering boundary.
    internal sealed class CockpitWireframe(SkinnedMeshRenderer renderer) : IDisposable
    {
        internal static CockpitWireframe? Last;
        internal static bool Fail;
        internal readonly SkinnedMeshRenderer Renderer = renderer;
        internal int Refreshes, Disposals;
        internal static CockpitWireframe? TryCreate(SkinnedMeshRenderer renderer) => Last = Fail ? null : new(renderer);
        internal void Refresh() => Refreshes++;
        public void Dispose() => Disposals++;
    }
}
