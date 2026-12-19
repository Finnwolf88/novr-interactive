using NOVR.VrUi.SpecialBehavior;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

internal static class LegacyIndicatorChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var f = new Fixture();
        var aircraft = GameManager.Aircraft!;
        var mode = SceneSingleton<HUDModeManager>.i = new GameObject("mode").AddComponent<HUDModeManager>();
        var root = f.Hud.HUDCenter = Fixture.Child("HUDCenter", f.Hud.transform);
        var manager = SceneSingleton<HUDAppManager>.i = Fixture.Child("CargoJet1_HUDExtras", root).gameObject.AddComponent<HUDAppManager>();
        manager.aircraft = aircraft;
        var managed = manager.apps;
        var weapon = Fixture.Child("WeaponIndicator", manager.transform).gameObject.AddComponent<WeaponIndicator>();
        var counter = Fixture.Child("CountermeasureIndicator", manager.transform).gameObject.AddComponent<CountermeasureIndicator>();
        weapon.gameObject.SetActive(false);
        counter.gameObject.SetActive(false);
        weapon.transform.localPosition = new(200, 100, 0);
        counter.transform.localPosition = new(-200, 100, 0);
        var geometry = (Fixture.Geometry(weapon.transform), Fixture.Geometry(counter.transform));
        var image = weapon.weaponImage = Fixture.Child("WeaponImage", weapon.transform).gameObject.AddComponent<Image>();
        var name = weapon.weaponName = Fixture.Child("WeaponName", weapon.transform).gameObject.AddComponent<Text>();
        var amount = weapon.weaponAmmo = Fixture.Child("WeaponAmmo", weapon.transform).gameObject.AddComponent<Text>();
        counter.counterImage = Fixture.Child("CounerMeasureImage", counter.transform).gameObject.AddComponent<Image>();
        counter.counterName = Fixture.Child("CounterMeasureName", counter.transform).gameObject.AddComponent<Text>();
        counter.counterAmmo = Fixture.Child("CounterMeasureQuantity", counter.transform).gameObject.AddComponent<Text>();
        var originalSprite = image.sprite = new Sprite();
        name.text = "original";
        image.enabled = false;
        name.enabled = false;
        amount.text = "original count";
        var station = aircraft.weaponManager.currentWeaponStation = new WeaponStation { Ammo = 6 };
        station.WeaponInfo.shortName = "IR";
        var flare = new FlareEjector { Ammo = 41 };
        aircraft.countermeasureManager.Current = flare;
        bool Both(bool active) => weapon.gameObject.activeSelf == active && counter.gameObject.activeSelf == active;
        void Restored(string why) => check(Both(false) && name.text == "original" && !name.enabled && amount.fontSize == 12 &&
            amount.text == "original count" && image.sprite == originalSprite && !image.enabled && manager.apps == managed, why);
        f.Tick();
        check(Both(true) && image.sprite == station.WeaponInfo.weaponIcon && name.text == "IR" && amount.text == "6",
            "The hidden default overlay uses the two native cockpit indicators");
        check(counter.counterImage.sprite == flare.displayImage && counter.counterAmmo.text == "41" && counter.counterName.text == "FLARE",
            "Flares reflect the actual active ejector");
        check(geometry == (Fixture.Geometry(weapon.transform), Fixture.Geometry(counter.transform)) &&
            weapon.transform.parent == manager.transform && counter.transform.parent == manager.transform,
            "No legacy cockpit readout is relocated or resized");
        check(name.fontSize == 17 && amount.fontSize == 17 && PlayerSettings.hudWeapons == 1 && manager.apps == managed,
            "Game font preferences and manager registration remain native");
        station.Safe = true;
        station.Ammo = 4;
        flare.Ammo = 0;
        f.Tick(.01f);
        check(amount.text == "4" && name.color == Color.gray && counter.counterAmmo.text == "0",
            "Live safety state and changing ammunition update without reporting duplicate notifications");
        station.Safe = false;
        station.WeaponInfo.energy = true;
        aircraft.Power!.Charge = .47f;
        aircraft.countermeasureManager.Current = new Countermeasure { displayName = "Jammer" };
        f.Tick(.01f);
        check(amount.text == "47%" && counter.counterAmmo.text == "47%" && counter.counterName.text == "Jammer",
            "Energy weapons and the jammer use current aircraft charge");
        aircraft.Power = null;
        f.Tick(.01f);
        check(!amount.enabled && !counter.counterAmmo.enabled && amount.text == "" && counter.counterAmmo.text == "",
            "No power supply means no invented charge");
        station.WeaponInfo.energy = false;
        station.Cargo = true;
        var cargo = station.CargoItem = new UnitCargo();
        cargo.shownDefinition.unitName = "Relief cargo";
        station.Ammo = 1;
        f.Tick(.01f);
        check(name.text == "Relief cargo" && image.sprite == cargo.shownDefinition.friendlyIcon && amount.text == "1",
            "Current cargo name and icon replace the weapon art");
        station.CargoItem = null;
        station.Ammo = 0;
        f.Tick(.01f);
        check(name.text == "Cargo Empty" && !image.enabled && amount.text == "0", "Empty cargo clears stale art");
        aircraft.weaponManager.currentWeaponStation = null;
        aircraft.countermeasureManager.Current = null;
        f.Tick(.01f);
        check(Both(false), "Missing stations never show outdated indicators");
        aircraft.weaponManager.currentWeaponStation = station;
        aircraft.countermeasureManager.Current = flare;
        CockpitHudWidgets.Instance.Visible = true;
        f.Tick(.01f);
        Restored("Turning the optional panel on returns both indicators unchanged");
        PlayerSettings.hudWeapons = 0;
        f.Panel.gameObject.SetActive(false);
        f.Tick(.01f);
        check(Both(true) && PlayerSettings.hudWeapons == 0 && !CockpitHudWidgets.Content["weapons"],
            "The native cockpit option still has readouts when its physical compositor is unavailable");
        PlayerSettings.hudWeapons = 2;
        f.Tick(.01f);
        Restored("The native hidden setting overrides all NOVR presentation choices");
        CockpitHudWidgets.Instance.Visible = false;
        PlayerSettings.hudWeapons = 1;
        f.Panel.gameObject.SetActive(true);
        f.Tick(.01f);
        check(Both(true), "Compatibility readouts resume after settings change");
        mode.CurrentMode = HUDMode.Physical3D;
        f.Tick(.01f);
        Restored("A live physical HUD excludes the legacy compatibility path");
        mode.CurrentMode = HUDMode.LegacyCanvas;
        manager.aircraft = new Aircraft();
        f.Tick(.01f);
        Restored("An old aircraft's HUD manager cannot receive new values");
        manager.aircraft = aircraft;
        weapon.gameObject.SetActive(true);
        manager.apps = new HUDApp[] { counter };
        f.Tick(.01f);
        check(weapon.gameObject.activeSelf && name.text == "original" && !counter.gameObject.activeSelf,
            "Already active and manager-registered instruments remain game-owned");
        manager.apps = managed;
        weapon.gameObject.SetActive(false);
        f.Tick(.01f);
        check(Both(true), "The legacy instruments can be reacquired when their owner is ready");
        CockpitHudWidgets.Instance.Available = false;
        f.Tick(.01f);
        Restored("Leaving cockpit view releases both original slots");
        CockpitHudWidgets.Instance.Available = true;
        f.Tick(.01f);
        check(Both(true), "Returning to the cockpit resumes the live values");
        XRSettings.enabled = false;
        f.Tick(.01f);
        Restored("Desktop mode releases all compatibility graphics");
        XRSettings.enabled = true;
        f.Tick(.01f);
        check(Both(true), "Re-entering XR remains reversible");
        CockpitStatusSources.ReleaseAll();
        Restored("Profile and scene teardown restore original values before slot destruction");
    }
}
