using System;
using System.Collections.Generic;
using System.Numerics;

namespace NOVR.MotionControls;

// Build once in the rest pose. Every endpoint is an original vertex, so a wire
// can use its exact skin weights even when a fingertip moves across the palm.
internal static class CockpitWireGeometry
{
    internal readonly struct Segment
    {
        internal readonly int A, B;
        internal readonly Vector3 Across, Up;
        internal Segment(int a, int b, Vector3 direction, Vector3 scale)
        {
            A = a;
            B = b;
            // Two perpendicular ribbons keep a line visible to both eyes at
            // grazing angles without any camera-facing or per-frame geometry.
            var axis = Math.Abs(direction.Y) < .8f ? Vector3.UnitY : Vector3.UnitX;
            var across = Vector3.Normalize(Vector3.Cross(direction, axis));
            Across = across * Radius / scale;
            Up = Vector3.Cross(direction, across) * Radius / scale;
        }
    }

    internal const float Radius = .00115f; // Includes the soft outer glow.

    internal static Segment[] Build(Vector3[] positions, int[] triangles, Vector3 scale, bool glove)
    {
        if (positions.Length == 0 || triangles.Length % 3 != 0 || !Finite(scale) ||
            Math.Abs(scale.X) < 1e-7f || Math.Abs(scale.Y) < 1e-7f || Math.Abs(scale.Z) < 1e-7f)
            throw new ArgumentException("Invalid control size or topology.");
        var points = new Vector3[positions.Length];
        var low = new Vector3(float.MaxValue);
        var high = new Vector3(float.MinValue);
        var welded = new Dictionary<Vector3, int>();
        var parent = new int[positions.Length];
        for (var i = 0; i < positions.Length; i++)
        {
            var p = points[i] = positions[i] * scale;
            if (!Finite(p))
                throw new ArgumentException("Non-finite control vertex.");
            low = Vector3.Min(low, p);
            high = Vector3.Max(high, p);
            if (!welded.TryGetValue(p, out parent[i]))
                welded[p] = parent[i] = i;
        }

        // Collapse small adjoining faces, never nearby disconnected surfaces
        // (two fingers or buttons). Tiny switch meshes keep their own detail.
        var step = Math.Min(glove ? .0105f : .0075f, (high - low).Length() * .08f);
        if (step < .000001f)
            return Array.Empty<Segment>();
        var cells = new (int, int, int)[positions.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var p = (points[i] - low) / step;
            cells[i] = ((int)p.X, (int)p.Y, (int)p.Z);
        }
        int Root(int i)
        {
            while (i != parent[i])
                i = parent[i] = parent[parent[i]];
            return i;
        }
        for (var i = 0; i < triangles.Length; i++)
        {
            var a = triangles[i];
            var b = triangles[i % 3 == 2 ? i - 2 : i + 1];
            if ((uint)a >= points.Length || (uint)b >= points.Length)
                throw new ArgumentException("Invalid control triangle index.");
            if (cells[a] == cells[b])
                parent[Root(a)] = Root(b);
        }
        var center = new Vector3[points.Length];
        var count = new int[points.Length];
        var representative = new int[points.Length];
        for (var i = 0; i < points.Length; i++)
        {
            var root = parent[i] = Root(i);
            center[root] += points[i];
            count[root]++;
        }
        for (var i = 0; i < points.Length; i++)
        {
            var root = parent[i];
            var mean = center[root] / count[root];
            var best = representative[root] - 1;
            if (best < 0 || Vector3.DistanceSquared(points[i], mean) < Vector3.DistanceSquared(points[best], mean))
                representative[root] = i + 1;
        }

        // Prefer open four-sided cells to a dense triangular lattice. Pair
        // adjacent faces across their most nearly planar, square diagonal.
        // Preserve boundaries, hard creases and non-manifold junctions.
        var edges = new Dictionary<(int, int), (int first, int second, Vector3 normal, float cost)>();
        void Edge(int a, int b, int opposite, Vector3 normal, int face)
        {
            var key = a < b ? (a, b) : (b, a);
            var u = Vector3.Normalize(points[a] - points[opposite]);
            var v = Vector3.Normalize(points[b] - points[opposite]);
            var skew = Math.Abs(Vector3.Dot(u, v));
            if (!edges.TryGetValue(key, out var adjacent))
            {
                edges[key] = (face, -1, normal, skew);
                return;
            }
            var tilt = 1 - Vector3.Dot(normal, adjacent.normal);
            var cost = Math.Max(skew, adjacent.cost) + tilt;
            var eligible = adjacent.second == -1 && tilt < .34f && cost < .9f;
            edges[key] = (adjacent.first, eligible ? face : -2, normal, cost);
        }
        int Vertex(int index) => representative[parent[triangles[index]]] - 1;
        for (var i = 0; i < triangles.Length; i += 3)
        {
            var a = Vertex(i);
            var b = Vertex(i + 1);
            var c = Vertex(i + 2);
            if (a == b || b == c || a == c)
                continue;
            var normal = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
            if (normal.LengthSquared() < 1e-18f)
                continue;
            normal = Vector3.Normalize(normal);
            Edge(a, b, c, normal, i / 3);
            Edge(b, c, a, normal, i / 3);
            Edge(c, a, b, normal, i / 3);
        }
        var candidates = new List<(float cost, (int, int) key)>();
        foreach (var edge in edges)
            if (edge.Value.second >= 0)
                candidates.Add((edge.Value.cost, edge.Key));
        candidates.Sort();
        var paired = new bool[triangles.Length / 3];
        foreach (var candidate in candidates)
        {
            var face = edges[candidate.key];
            if (paired[face.first] || paired[face.second])
                continue;
            paired[face.first] = paired[face.second] = true;
            edges.Remove(candidate.key);
        }
        var segments = new List<Segment>(edges.Count);
        foreach (var (a, b) in edges.Keys)
            segments.Add(new Segment(a, b, Vector3.Normalize(points[b] - points[a]), scale));
        return segments.ToArray();
    }

    private static bool Finite(Vector3 v) => !float.IsNaN(v.LengthSquared()) && !float.IsInfinity(v.LengthSquared());
}
