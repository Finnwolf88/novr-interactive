using System;
using System.Collections.Generic;

namespace NOVR.VrUi.Controllers;

// A small, generic controller in Unity grip space (metres, +Z toward the
// trigger). One mesh, no colliders, external files or device-specific labels.
internal sealed class ControllerGripMesh
{
    internal readonly List<(float x, float y, float z)> Points = new();
    internal readonly List<int> Shell = new(), Trim = new();

    internal ControllerGripMesh(bool left)
    {
        const int sides = 16;
        bool previousRing = false;
        // Join elliptical rings. Coordinates below are millimetres.
        void Ring(List<int> triangles, float x, float y, float z, float rx, float ry, bool start = false)
        {
            int first = Points.Count;
            for (int i = 0; i < sides; i++)
            {
                double angle = i * Math.PI * 2 / sides;
                Points.Add(((x + rx * (float)Math.Cos(angle)) * .001f,
                    (y + ry * (float)Math.Sin(angle)) * .001f, z * .001f));
                if (start) continue;
                int a = first + i, b = first + (i + 1) % sides;
                if (rx > 0) { triangles.Add(a); triangles.Add(a - sides); triangles.Add(b); }
                if (previousRing) { triangles.Add(a - sides); triangles.Add(b - sides); triangles.Add(b); }
            }
            previousRing = rx > 0;
        }

        // Rounded grip and a contrasting band at the palm.
        Ring(Shell, 0, -5, -67, 0, 0, true);
        Ring(Shell, 0, -5, -63, 13, 12);
        Ring(Shell, 0, -4, -56, 16, 15);
        Ring(Trim, 0, -4, -51, 16, 15);
        Ring(Shell, 0, 0, 9, 17, 17);
        Ring(Shell, 0, -2, 32, 26, 22);
        Ring(Shell, 0, -8, 55, 30, 24);
        Ring(Trim, 0, -11, 62, 28, 21);
        Ring(Shell, 0, -14, 74, 20, 14);
        Ring(Shell, 0, -15, 79, 0, 0);
        // A raised thumb rest toward the inside of each hand.
        float side = left ? 12 : -12;
        Ring(Trim, side, 16, 31, 0, 0, true);
        Ring(Trim, side, 19, 36, 9, 7);
        Ring(Trim, side, 17, 48, 9, 7);
        Ring(Trim, side, 13, 53, 0, 0);
        Ring(Trim, 0, -29, 31, 0, 0, true);
        Ring(Trim, 0, -32, 43, 9, 10);
        Ring(Trim, 0, -29, 58, 9, 9);
        Ring(Trim, 0, -22, 65, 0, 0);
    }
}
