using NOVR.VrUi.SpecialBehavior;
using UnityEngine;

internal static class StockHudLayoutChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var stock = new[] { "AttackHelo1", "CAS1", "COIN", "CargoJet1", "Darkreach", "EW1", "FastBomber1",
            "Fighter1", "Multirole1", "QuadVTOL1", "SmallFighter1", "UtilityHelo1", "VTOLTrainer1", "trainer", "UCAV1", "UFO" };
        var head = new Vector3(.13f, .075f, -.11f);
        foreach (var key in stock)
        {
            var layout = HudWidgetDefaultPlacement.AtHead(head, key);
            var unshifted = HudWidgetDefaultPlacement.AtHead(Vector3.zero, key);
            check(layout.Count == 3 && layout["map"].Visible && layout["feed"].Visible && !layout["weapons"].Visible,
                key + " starts with two readouts");
            check(HudWidgetDefaultPlacement.AtHead(head, key, false).Values.All(p => p.Anchor == HudWidgetAnchor.Cockpit),
                key + " remains accessible on a HOTAS without tracked hands");
            var wrist = key is "UCAV1" or "UFO";
            check(layout["map"].Anchor == (wrist ? HudWidgetAnchor.LeftWrist : HudWidgetAnchor.Cockpit) &&
                  layout["feed"].Anchor == (wrist ? HudWidgetAnchor.RightWrist : HudWidgetAnchor.Cockpit),
                key + " defaults to the correct surfaces");
            foreach (var lean in new[]
            {
                Vector3.zero, new Vector3(-.06f, .035f, 0), new Vector3(.06f, .035f, 0),
                new Vector3(-.06f, -.035f, 0), new Vector3(.06f, -.035f, 0),
                new Vector3(0, .04f, .04f), new Vector3(0, -.04f, -.04f)
            })
            foreach (var eyeX in new[] { -.033f, 0, .033f })
            {
                var bounds = new List<(string id, float left, float right, float bottom, float top)>();
                foreach (var id in HudWidgetProfiles.Ids)
                {
                    var pose = layout[id];
                    var center = pose.Position - head;
                    var rot = Quaternion.Euler(pose.Euler);
                    var half = HudWidgetCatalog.Get(id).Size * (.5f * HudWidgetCatalog.MetresPerPixel * pose.Scale);
                    check((center - unshifted[id].Position).magnitude < .00001f &&
                          (center - rot * new Vector3(0, 0, center.magnitude)).magnitude < .001f,
                        key + " aligns " + id + " to the seated eye");
                    var projected = new List<Vector2>();
                    foreach (var x in new[] { -half.x, half.x })
                    foreach (var y in new[] { -half.y, half.y })
                    {
                        var corner = center + rot * new Vector3(x, y, 0);
                        var reach = Math.Min((corner - new Vector3(-.16f, -.18f, 0)).magnitude,
                            (corner - new Vector3(.16f, -.18f, 0)).magnitude);
                        check(reach < .60f && corner.z > .08f && corner.y < -.13f, key + " keeps " + id + " low and reachable");
                        var v = corner - lean - new Vector3(eyeX, 0, 0);
                        var z = v.z * .82903757f - v.y * .5591929f;
                        projected.Add(new Vector2(v.x / z, (v.y * .82903757f + v.z * .5591929f) / z));
                    }
                    var left = projected.Min(pt => pt.x);
                    var right = projected.Max(pt => pt.x);
                    var bottom = projected.Min(pt => pt.y);
                    var top = projected.Max(pt => pt.y);
                    foreach (var other in bounds)
                        check(right < other.left || left > other.right || top < other.bottom || bottom > other.top,
                            key + " separates " + id + " from " + other.id + " in both eyes, including optional readouts");
                    bounds.Add((id, left, right, bottom, top));
                }
            }
        }
        foreach (var name in new string?[] { null, "", "OtherMod", "Fighter1-custom" })
            foreach (var pair in HudWidgetDefaultPlacement.AtHead(head, name))
                check((pair.Value.Position - head - HudWidgetProfiles.FactoryDefaults[pair.Key].Position).magnitude < .001f,
                    "Unknown and loading aircraft leave the general layout intact");
    }
}
