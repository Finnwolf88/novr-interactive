using NOVR;
using NOVR.Compatibility;
using NOVR.VrUi.Native;
using UnityEngine;
using UnityEngine.UI;

internal static class NativePreferencesChecks
{
    internal static void Run(Action<string, Action> check)
    {
        var root = new GameObject("Root");
        root.Rect.sizeDelta = new Vector2(2000, 1125);
        var panel = root.AddComponent<NativeVrUiSettingsPanel>();
        var config = ModConfiguration.Instance;
        var recentered = 0;
        var closed = 0;
        panel.Initialize(root.Rect, () => closed++, () => recentered++);
        IEnumerable<Transform> All(Transform parent) => parent.Children.SelectMany(c => All(c).Prepend(c));
        var objects = All(root.Rect).Select(t => t.gameObject).ToList();
        GameObject Find(string name) => objects.Single(t => t.name == name);
        T Get<T>(string name) where T : Component => Find(name).GetComponent<T>() ?? throw new Exception(name);
        void Click(string name)
        {
            var button = Get<Button>(name);
            if (!button.interactable || !button.gameObject.activeInHierarchy) throw new Exception("Not available: " + name);
            button.onClick.Invoke();
        }
        void Verify(bool condition, string reason)
        {
            if (!condition) throw new Exception(reason);
        }
        bool Near(float a, float b) => MathF.Abs(a - b) < .0001f;
        void CheckLayout()
        {
            var targets = objects.Where(o => o.activeInHierarchy &&
                (o.GetComponent<Button>() != null || o.GetComponent<Slider>() != null)).ToArray();
            Vector2 Center(Transform t) => t.parent == null ? Vector2.zero : t.transform.anchoredPosition + Center(t.parent);
            foreach (var target in targets)
            {
                var size = target.Rect.sizeDelta;
                var point = Center(target.Rect);
                Verify(size.x >= 54 && size.y >= 54 && MathF.Abs(point.x) + size.x / 2 < 1000 &&
                    MathF.Abs(point.y) + size.y / 2 < 562.5f, "Unsafe hit target " + target.name);
                Verify(target.GetComponent<Image>()?.raycastTarget == true, "Inactive button " + target.name);
                foreach (var other in targets.Where(o => o != target))
                {
                    var p = Center(other.Rect);
                    Verify(MathF.Abs(point.x - p.x) >= (size.x + other.Rect.sizeDelta.x) / 2 + 8 ||
                        MathF.Abs(point.y - p.y) >= (size.y + other.Rect.sizeDelta.y) / 2 + 8,
                        target.name + " overlaps " + other.name);
                }
            }
            Verify(objects.Select(o => o.GetComponent<Text>()).All(t => t == null || !t.raycastTarget && t.fontSize >= 21),
                "Labels must stay readable and cannot intercept input");
        }

        check("VR menu opens on one page with separated controls and no writes", () =>
        {
            Verify(!Find("Native VR UI Settings").activeInHierarchy, "Panel opened before navigation");
            panel.SetVisible(true);
            Verify(config.Config.Saves == 0 && objects.Count(o => o.GetComponent<Slider>() != null && o.activeInHierarchy) == 3,
                "Opening changed settings or omitted placement");
            CheckLayout();
        });
        check("Placement sliders and fine adjustments agree on bounds, units and persistence", () =>
        {
            foreach (var (name, setting, min, max, step) in new[]
            {
                ("Menu size", config.NativeMenuScale, .75f, 2f, .05f),
                ("Distance from headset", config.NativeMenuDistance, 1.5f, 6f, .1f),
                ("Height from eye level", config.NativeMenuHeightOffset, -.25f, 1f, .05f)
            })
            {
                var slider = Get<Slider>(name + " slider");
                var before = config.Config.Saves;
                slider.Drag(-2);
                Verify(Near(setting.Value, min) && !Get<Button>(name + " less").interactable, name + " minimum");
                Click(name + " more");
                Verify(Near(setting.Value, min + step), name + " fine increase");
                slider.Drag(500);
                Verify(Near(setting.Value, max) && !Get<Button>(name + " more").interactable, name + " maximum");
                Click(name + " less");
                Verify(Near(setting.Value, max - step) && config.Config.Saves == before + 4, name + " fine decrease");
                slider.Drag(slider.value);
                Verify(config.Config.Saves == before + 4, name + " redundant write");
            }
            Click("Reset");
            Verify(Near(config.NativeMenuScale.Value, 1.25f) && Near(config.NativeMenuDistance.Value, 3) &&
                Near(config.NativeMenuHeightOffset.Value, 0) && Get<Text>("Menu size value").text.EndsWith("×") &&
                Get<Text>("Distance from headset value").text.EndsWith(" m"), "Defaults and units");
        });
        check("Desktop restart needs explicit confirmation and ordinary actions withdraw the request", () =>
        {
            foreach (var action in new[] { "Cancel restart", "Reset", "Recenter", "Menu size more", "Main menu", "close panel" })
            {
                Click("Desktop restart");
                CheckLayout();
                Verify(Find("Confirm restart").activeInHierarchy && VrModeRestart.Requests == 0, "Unexpected restart");
                if (action == "close panel") { panel.SetVisible(false); panel.SetVisible(true); }
                else Click(action);
                Verify(!Find("Confirm restart").activeInHierarchy && Find("Desktop restart").activeInHierarchy,
                    "Stale confirmation after " + action);
            }
            Verify(closed == 1 && recentered == 1, "Original callbacks did not run once");
            Click("Desktop restart");
            Click("Confirm restart");
            Verify(VrModeRestart.Requests == 1 && Get<Text>("Status").text == "Restart unavailable" &&
                !Find("Confirm restart").activeInHierarchy, "Restart feedback or repeat protection");
        });
        check("VR menu switch displays and saves its actual state", () =>
        {
            var before = config.Config.Saves;
            Click("Menu switch");
            Verify(!config.EnableNativeMenuUi.Value && Get<Text>("Menu switch text").text == "Off", "Off state");
            Click("Menu switch");
            Verify(config.EnableNativeMenuUi.Value && Get<Text>("Menu switch text").text == "On" &&
                config.Config.Saves == before + 2, "Restoring NOVR mode");
        });
    }
}
