using System.Reflection;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using TMPro;
using Object = UnityEngine.Object;

var count = 0;
void Check(bool value, string message) { if (!value) throw new Exception(message); count++; }
void Near(float a, float b, string message) => Check(Math.Abs(a - b) < .001f, message);

using (var f = new Fixture())
{
    var native = f.Panel.Children.ToArray();
    var geometry = native.Select(Fixture.Geometry).ToArray();
    f.Power.gameObject.SetActive(false);
    f.Tick();
    Check(f.Panel.parent == f.Slot && CockpitHudWidgets.Content["weapons"], "The weapons slot contains the complete live TopRightPanel");
    Check(f.Panel.Children.SequenceEqual(native), "Native charge, weapon and countermeasure children stay together in authored order");
    Check(f.Panel.Children.Select(Fixture.Geometry).SequenceEqual(geometry), "The game keeps all child anchors, sizes and positions");
    Check(f.Panel.GetComponent<Image>().enabled && f.Weapon.GetComponent<Image>().enabled &&
        f.Countermeasures.GetComponent<Image>().enabled, "Native panel and both readout backgrounds remain intact");
    Check(f.Weapon.GetComponent<WeaponStatus>() != null && f.Power.GetComponent<ChargeIndicator>() != null,
        "Native weapon station and capacitor components remain live");
    Check(!f.Power.gameObject.activeSelf, "Borrowing does not activate a dormant capacitor");
    Check(f.Ammo.transform.IsChildOf(f.Slot) && f.CounterAmmo.transform.IsChildOf(f.Slot) &&
        f.Power.IsChildOf(f.Slot), "One slot owns all three native readouts");
    Check(f.Panel.gameObject.layer == 30 && f.Ammo.gameObject.layer == 30 && f.CounterAmmo.gameObject.layer == 30 &&
        f.Power.gameObject.layer == 30, "Active and dormant graphics use the widget camera layer");
    var fitted = Fixture.Geometry(f.Panel);
    f.Power.gameObject.SetActive(true);
    f.Weapon.gameObject.SetActive(false);
    f.CounterAmmo.text = "32";
    f.Tick(.01f);
    Check(f.CounterAmmo.text == "32" && f.Power.gameObject.activeSelf && !f.Weapon.gameObject.activeSelf &&
        CockpitHudWidgets.Content["weapons"], "Native station visibility, countermeasure count and capacitor activation are independent");
    f.Weapon.gameObject.SetActive(true);
    f.Ammo.text = "4";
    f.Safety.enabled = false;
    f.Reload.rectTransform.sizeDelta = new Vector2(65, 20);
    f.Cargo.enabled = f.Airdrop.enabled = true;
    f.Tick();
    Check(f.Ammo.text == "4" && f.Reload.rectTransform.sizeDelta.x == 65 && f.Cargo.enabled && f.Airdrop.enabled,
        "A weapon change preserves native ammo, progressive reload and cargo art");
    Check(!f.Safety.enabled && f.Safety.GetComponent<CanvasGroup>() == null && f.Weapon.Find("NOVR weapon safety") == null,
        "The native safety image is never covered or replaced");
    f.Safety.enabled = true;
    f.Tick();
    Check(f.Safety.enabled && f.Safety.color.a == .8f, "Native safety activation keeps its original opacity");
    Check(Fixture.Geometry(f.Panel) == fitted, "Station, cargo and power changes cannot shift the panel fit");
    CockpitStatusSources.ReleaseAll();
    Check(f.Panel.parent == f.Center && f.Panel.Children.Select(Fixture.Geometry).SequenceEqual(geometry),
        "Release restores the original parent without touching child layout");
    Check(f.Power.gameObject.activeSelf && f.Ammo.text == "4" && f.CounterAmmo.text == "32",
        "Release preserves live native values and active state");
    Check(f.Panel.gameObject.layer == 9 && f.Ammo.gameObject.layer == 7 && f.CounterAmmo.gameObject.layer == 6,
        "Release restores per-node camera layers");
    Check(!f.Safety.transform.IsChildOf(f.Slot) && !CockpitHudWidgets.Content["weapons"], "Ownership and replacement content release together");
}
using (var f = new Fixture())
{
    var rect = f.Panel;
    var original = Fixture.Geometry(rect);
    var index = rect.GetSiblingIndex();
    f.Tick();
    Near(rect.localScale.x, 1, "A native-size panel fills its slot");
    Near(rect.localPosition.x, 230, "The upper-right native pivot is horizontally centered in the slot");
    Near(rect.localPosition.y, 112.5f, "The upper-right native pivot is vertically centered in the slot");
    var placeholder = (RectTransform)f.Center.Find("TopRightPanel")!;
    Check(placeholder != rect && !placeholder.gameObject.activeSelf && placeholder.childCount == 0 &&
        Fixture.Geometry(placeholder) == original, "RWR integrations retain a layout-only HMD reference");
    f.Slot.sizeDelta = new(230, 225);
    f.Tick(.01f);
    Near(rect.localScale.x, .5f, "Resizing uses the native panel width");
    Near(rect.localScale.y, .5f, "Resizing preserves aspect ratio");
    f.Tick();
    Near(rect.localScale.y, .5f, "Periodic layer refresh cannot accumulate scale");
    var late = Fixture.Child("late native decoration", f.Weapon);
    late.gameObject.layer = 12;
    f.Tick(.01f);
    Check(late.gameObject.layer == 12, "No repeated layer scan in between discovery passes");
    f.Tick();
    Check(late.gameObject.layer == 30, "A later native graphic joins its parent's layer");
    CockpitStatusSources.ReleaseAll();
    Check(Fixture.Geometry(rect) == original && rect.GetSiblingIndex() == index && late.gameObject.layer == 12,
        "Original transform, sibling index and late graphics restore exactly");
    Check(placeholder == null && f.Center.Find("TopRightPanel") == rect, "The original panel replaces the temporary HMD reference");
}
using (var f = new Fixture())
{
    var group = f.Panel.gameObject.AddComponent<CanvasGroup>();
    group.alpha = .37f;
    f.Tick();
    f.Center.gameObject.SetActive(false);
    f.Tick(.01f);
    Check(group.alpha == 0 && f.Panel.gameObject.activeSelf && !CockpitHudWidgets.Content["weapons"],
        "Hiding the original HMD also hides its borrowed panel without forcing activeSelf");
    f.Center.gameObject.SetActive(true);
    f.Tick(.01f);
    Near(group.alpha, .37f, "HMD reactivation restores original opacity");
    f.Panel.gameObject.SetActive(false);
    f.Tick(.01f);
    Check(!CockpitHudWidgets.Content["weapons"], "A natively hidden box is not advertised as visible");
    CockpitStatusSources.ReleaseAll();
    Check(!f.Panel.gameObject.activeSelf && !group.Dead && group.interactable && group.blocksRaycasts,
        "Release preserves native active state and restores the existing CanvasGroup");
    Object.Destroy(f.Slot.gameObject);
    Check(f.Panel != null && f.Panel.parent == f.Center, "Destroying the released slot cannot destroy the native HUD");
}
using (var f = new Fixture())
{
    f.Panel.gameObject.FailNextCanvasGroup = true;
    f.Tick();
    f.Tick();
    Check(f.Panel.parent == f.Center && f.Panel.GetComponent<Image>().enabled && !f.Weapon.IsChildOf(f.Slot),
        "Failed attachment keeps all native sources together");
    Check(Debug.Warnings == 1 && f.Center.Find("TopRightPanel") == f.Panel, "A failed attachment reports once without leaving a placeholder");
}
using (var f = new Fixture())
{
    Object.Destroy(f.Weapon.GetComponent<WeaponStatus>());
    var impostor = Fixture.Child("TopRightPanel", f.Hud.transform);
    Fixture.Child("weaponPanel", impostor).gameObject.AddComponent<WeaponStatus>();
    f.Tick();
    Check(f.Panel.parent == f.Center && impostor.parent == f.Hud.transform && f.Slot.childCount == 0,
        "Debug panels and an incomplete HMD are never borrowed");
    f.Weapon.gameObject.AddComponent<WeaponStatus>();
    f.Tick();
    Check(f.Panel.parent == f.Slot, "A late native weapon component allows subsequent discovery");
}
using (var f = new Fixture())
{
    var others = new List<RectTransform>();
    foreach (var type in new[] { typeof(StatusDisplay), typeof(NozzleGauge), typeof(AircraftActionsReport), typeof(AirbaseOverlay) })
    {
        var native = Fixture.Child(type.Name, f.Center);
        native.gameObject.AddComponent<Image>().enabled = true;
        others.Add(native);
    }
    foreach (var id in new[] { "damage", "countermeasures", "power", "auxiliary", "objectives" })
        CockpitHudWidgets.Slots[id] = new GameObject(id).transform;
    var markers = Fixture.Child("markers", f.Hud.transform);
    for (var i = 0; i < 300; i++)
        Fixture.Child("marker", markers);
    Component.Visited.Clear();
    f.Tick();
    Check(others.All(x => x.parent == f.Center && x.GetComponent<Image>().enabled && !x.IsChildOf(f.Slot)),
        "Damage, auxiliary gauges, aircraft reports and taxi guidance stay in the native hierarchy");
    Check(CockpitHudWidgets.Content.Keys.SequenceEqual(new[] { "weapons" }) && CockpitHudWidgets.Slots.Values.Where(slot => slot != f.Slot).All(slot => slot.childCount == 0),
        "Old saved widget slots cannot split the live panel or create extra movable instruments");
    Check(Component.Visited.All(x => x.Object.transform == f.Panel || x.Object.transform.IsChildOf(f.Panel)),
        "Only the immediate HMD anchor and native panel are needed, never the marker hierarchy");
}
using (var f = new Fixture())
{
    f.Tick();
    var replacement = new GameObject("replacement slot").transform;
    CockpitHudWidgets.Slots["weapons"] = replacement;
    f.Tick(.01f);
    Check(f.Panel.parent == replacement && f.Slot.childCount == 0, "A profile switch immediately rebinds the existing native panel");
    Object.Destroy(f.Slot.gameObject);
    GameManager.Aircraft = new Aircraft();
    f.Tick(.01f);
    Check(f.Panel.parent == f.Center && !f.Weapon.IsChildOf(f.Slot), "Aircraft mismatch releases before the next cockpit is ready");
    CockpitHudWidgets.CurrentAircraft = GameManager.Aircraft;
    f.Tick(.01f);
    Check(f.Panel.parent == replacement, "A new aircraft can use the same HUD");
    XRSettings.enabled = false;
    f.Tick(.01f);
    Check(f.Panel.parent == f.Center && f.Panel.GetComponent<CanvasGroup>() == null, "Leaving XR releases the box and temporary visibility lease");
    XRSettings.enabled = true;
    f.Tick(.01f);
    CockpitHudWidgets.Slots.Clear();
    f.Tick(.01f);
    Check(f.Panel.parent == f.Center && !CockpitHudWidgets.Content["weapons"], "A missing slot restores the native panel");
}
using (var f = new Fixture())
{
    f.Tick();
    Object.Destroy(f.Center.gameObject);
    CockpitStatusSources.ReleaseAll();
    Check(f.Panel == null, "A destroyed scene cannot orphan its old panel in the persistent rig");
}
LegacyIndicatorChecks.Run(Check);
HelmetChecks.Run(Check);
Console.WriteLine($"{count} native weapon panel and legacy indicator checks passed.");

sealed class Fixture : IDisposable
{
    internal readonly FlightHud Hud;
    internal readonly RectTransform Center, Panel, Slot, Power, Weapon, Countermeasures;
    internal readonly Image Safety, Cargo, Airdrop, Reload;
    internal readonly TextMeshProUGUI Ammo, CounterAmmo;
    private readonly CockpitStatusSources _adapter;
    internal static RectTransform Child(string name, Transform parent)
    {
        var rect = new GameObject(name).transform;
        rect.SetParent(parent, false);
        return rect;
    }
    internal static (Vector2, Vector2, Vector2, Vector2, Vector2, Vector3, Vector3, Quaternion) Geometry(Transform t)
    {
        var r = (RectTransform)t;
        return (r.anchorMin, r.anchorMax, r.anchoredPosition, r.pivot, r.sizeDelta, r.localPosition, r.localScale, r.localRotation);
    }
    private static Image Art(string name, RectTransform parent) => Child(name, parent).gameObject.AddComponent<Image>();
    private RectTransform Readout(string name, Vector2 size, Vector2 position)
    {
        var rect = Child(name, Panel);
        rect.gameObject.AddComponent<Image>();
        rect.anchorMin = rect.anchorMax = rect.pivot = new(1, 1);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }
    internal Fixture()
    {
        CockpitStatusSources.ReleaseAll();
        CockpitHudWidgets.Slots.Clear();
        CockpitHudWidgets.Content.Clear();
        Debug.Warnings = 0;
        PlayerSettings.hudWeapons = 1;
        PlayerSettings.hudTextSize = 17;
        CockpitHudWidgets.Instance = new();
        SceneSingleton<HUDAppManager>.i = null;
        SceneSingleton<NuclearOption.PhysicalHUD.HUDModeManager>.i = null;
        XRSettings.enabled = true;
        GameManager.Aircraft = CockpitHudWidgets.CurrentAircraft = new Aircraft();
        SceneSingleton<FlightHud>.i = Hud = new GameObject("HUDCanvas").AddComponent<FlightHud>();
        Hud.HMDCenter = Center = Child("HMDCenter", Hud.transform);
        Child("bearing", Center);
        Panel = Child("TopRightPanel", Center);
        Panel.gameObject.AddComponent<Image>();
        Panel.gameObject.layer = 9;
        Panel.anchorMin = Panel.anchorMax = Panel.pivot = new(1, 1);
        Panel.anchoredPosition = new(5.4f, 59.2f);
        Panel.localPosition = new(17, -31, 2);
        Panel.sizeDelta = new(460, 225);
        Child("speed", Center);
        Power = Readout("PowerPanel", new(392, 45), new(-2, -161));
        Power.gameObject.AddComponent<ChargeIndicator>();
        Weapon = Readout("weaponPanel", new(240, 100), new(-2, -55));
        Weapon.gameObject.AddComponent<WeaponStatus>();
        Safety = Art("weaponDisabled", Weapon);
        Safety.color = new(.689f, .689f, .689f, .8f);
        Cargo = Art("CargoType", Weapon);
        Airdrop = Art("CargoAirdroppable", Weapon);
        Reload = Art("reloadProgress", Weapon);
        Ammo = Child("ammoCount", Weapon).gameObject.AddComponent<TextMeshProUGUI>();
        Ammo.gameObject.layer = 7;
        Countermeasures = Readout("countermeasuresBackground", new(140, 100), new(-243, -55));
        CounterAmmo = Child("countermeasureAmmo", Countermeasures).gameObject.AddComponent<TextMeshProUGUI>();
        CounterAmmo.gameObject.layer = 6;
        Slot = new GameObject("weapons content") { layer = 30 }.transform;
        Slot.sizeDelta = new(460, 225);
        CockpitHudWidgets.Slots.Add("weapons", Slot);
        _adapter = new GameObject("adapter").AddComponent<CockpitStatusSources>();
    }
    internal void Tick(float delta = 1)
    {
        Time.unscaledTime += delta;
        typeof(CockpitStatusSources).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_adapter, null);
    }
    public void Dispose()
    {
        typeof(CockpitStatusSources).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_adapter, null);
        Object.Destroy(_adapter.gameObject);
        Object.Destroy(Hud.gameObject);
        Object.Destroy(Slot.gameObject);
    }
}
