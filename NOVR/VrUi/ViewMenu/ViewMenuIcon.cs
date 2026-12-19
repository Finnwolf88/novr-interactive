using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi;

// Small vector symbols in a 32-unit square. One non-interactive graphic per
// symbol lets the button keep its full hit area even inside the linework.
internal sealed class ViewMenuIcon : MaskableGraphic
{
    internal enum Symbol { Quick, Aircraft, Controls, Cockpit, Hud, Hands, Display, Feedback, Recenter, Layout }
    internal Symbol Kind;
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var size = rectTransform.rect.width / 32f;
        void Line(float x, float y, float x2, float y2, float thickness = 2.4f)
        {
            var a = new Vector2(x, y);
            var b = new Vector2(x2, y2);
            var normal = new Vector2(y - y2, x2 - x).normalized * (.5f * thickness);
            var start = mesh.currentVertCount;
            foreach (var point in new[] { a - normal, a + normal, b + normal, b - normal })
                mesh.AddVert(point * size, color, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start, start + 2, start + 3);
        }
        void Box(float x, float y, float w, float h)
        {
            Line(x - 1, y, x + w + 1, y); Line(x, y, x, y + h);
            Line(x - 1, y + h, x + w + 1, y + h); Line(x + w, y, x + w, y + h);
        }
        void Ring(float r)
        {
            for (var i = 0; i < 24; i++)
            {
                var a = i * Mathf.PI / 12;
                var b = (i + 1) * Mathf.PI / 12;
                Line(r * Mathf.Cos(a), r * Mathf.Sin(a), r * Mathf.Cos(b), r * Mathf.Sin(b));
            }
        }
        switch (Kind)
        {
            case Symbol.Quick:
                Box(-12, 3, 9, 9); Box(3, 3, 9, 9); Box(-12, -12, 9, 9); Box(3, -12, 9, 9); break;
            case Symbol.Aircraft:
                Line(0, -11, 0, 13, 4); Line(-14, -5, 0, 5, 3); Line(14, -5, 0, 5, 3);
                Line(-6, -12, 0, -8); Line(6, -12, 0, -8); break;
            case Symbol.Controls:
                for (int i = -1; i <= 1; i++)
                {
                    var y = i * 9; var x = i == 0 ? 5 : -5;
                    Line(-13, y, x - 3, y); Line(x + 3, y, 13, y); Box(x - 2.5f, y - 2.5f, 5, 5);
                }
                break;
            case Symbol.Cockpit:
                Line(-14, -8, -8, 9); Line(-8, 9, 8, 9); Line(8, 9, 14, -8);
                Line(-14, -8, 14, -8); Line(-12, -2, 12, -2); Line(0, -2, 0, 9); break;
            case Symbol.Hud:
                Ring(10); Line(-15, 0, -5, 0); Line(5, 0, 15, 0); Line(0, 5, 0, 15); Line(0, -15, 0, -5); break;
            case Symbol.Hands:
                Line(-6, -10, -14, 0); Line(-14, 0, -11, 3); Line(-11, 3, -6, -1);
                for (var i = 0; i < 4; i++) Line(-6 + i * 5, -2, -6 + i * 5, new[] { 10, 14, 12, 7 }[i]);
                Line(9, -2, 6, -10); Line(-6, -10, 6, -10); break;
            case Symbol.Display:
                Box(-13, -6, 26, 17); Line(0, -6, 0, -12); Line(-8, -12, 8, -12); break;
            case Symbol.Feedback:
                for (var i = -2; i <= 2; i++)
                {
                    var h = i == 0 ? 13 : Mathf.Abs(i) == 1 ? 8 : 4;
                    Line(i * 6, -h, i * 6, h, 3);
                }
                break;
            case Symbol.Recenter:
                Ring(8); Line(-15, 0, -10, 0); Line(10, 0, 15, 0); Line(0, 10, 0, 15);
                Line(0, -15, 0, -10); Line(-2, 0, 2, 0, 4); break;
            case Symbol.Layout:
                Box(-12, -10, 24, 20); Line(-2, -10, -2, 10); Line(-2, 1, 12, 1); break;
        }
    }
}
