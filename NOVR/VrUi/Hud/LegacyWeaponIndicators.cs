using HarmonyLib;
using NOVR.Compatibility;
using NuclearOption.PhysicalHUD;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NOVR.VrUi.SpecialBehavior;

// Temporary bridge for LegacyHudSession. The 0.35 aircraft HUD prefabs still
// contain both indicators at their authored locations, inactive and omitted
// from HUDAppManager.apps. Their old Refresh methods require the corner-panel
// setting and can post duplicate safety reports. Use only their graphics.
internal sealed class LegacyWeaponIndicators
{
    private static readonly AccessTools.FieldRef<HUDAppManager, Aircraft>? Owner = GameField.Optional<HUDAppManager, Aircraft>("aircraft");
    private static readonly AccessTools.FieldRef<HUDAppManager, HUDApp[]>? Apps = GameField.Optional<HUDAppManager, HUDApp[]>("apps");
    private static readonly AccessTools.FieldRef<WeaponIndicator, Image>? WeaponIcon = GameField.Optional<WeaponIndicator, Image>("weaponImage");
    private static readonly AccessTools.FieldRef<WeaponIndicator, Text>? WeaponName = GameField.Optional<WeaponIndicator, Text>("weaponName");
    private static readonly AccessTools.FieldRef<WeaponIndicator, Text>? WeaponAmmo = GameField.Optional<WeaponIndicator, Text>("weaponAmmo");
    private static readonly AccessTools.FieldRef<CountermeasureIndicator, Image>? CounterIcon = GameField.Optional<CountermeasureIndicator, Image>("counterImage");
    private static readonly AccessTools.FieldRef<CountermeasureIndicator, Text>? CounterName = GameField.Optional<CountermeasureIndicator, Text>("counterName");
    private static readonly AccessTools.FieldRef<CountermeasureIndicator, Text>? CounterAmmo = GameField.Optional<CountermeasureIndicator, Text>("counterAmmo");

    private sealed class Readout
    {
        private readonly HUDApp _app;
        private readonly Image _icon;
        private readonly Text _name, _amount;
        private readonly Sprite? _sprite;
        private readonly string _originalName, _originalAmount;
        private readonly Color _iconColor, _nameColor, _amountColor;
        private readonly int _nameSize, _amountSize;
        private readonly bool _iconEnabled, _nameEnabled, _amountEnabled;
        private int? _lastValue;
        private bool _lastPercent;
        private string _caption = "";

        internal Readout(HUDApp app, Image icon, Text name, Text amount)
        {
            _app = app;
            _icon = icon;
            _name = name;
            _amount = amount;
            _sprite = icon.sprite;
            _originalName = name.text;
            _originalAmount = amount.text;
            _iconColor = icon.color;
            _nameColor = name.color;
            _amountColor = amount.color;
            _nameSize = name.fontSize;
            _amountSize = amount.fontSize;
            _iconEnabled = icon.enabled;
            _nameEnabled = name.enabled;
            _amountEnabled = amount.enabled;
        }

        internal bool Valid => _app != null && _icon != null && _name != null && _amount != null;
        internal void Hide()
        {
            if (_app != null && _app.gameObject.activeSelf)
                _app.gameObject.SetActive(false);
        }

        internal void Display(Sprite? icon, string name, int? value, bool percent, Color color)
        {
            if (_lastValue != value || _lastPercent != percent)
            {
                _lastValue = value;
                _lastPercent = percent;
                _caption = value.HasValue ? value.Value.ToString() + (percent ? "%" : "") : "";
            }
            if (_icon.sprite != icon)
                _icon.sprite = icon!;
            _icon.enabled = icon != null;
            _name.enabled = !string.IsNullOrEmpty(name);
            _amount.enabled = value.HasValue;
            _name.text = name;
            _amount.text = _caption;
            _name.fontSize = _amount.fontSize = (int)PlayerSettings.hudTextSize;
            _icon.color = _name.color = _amount.color = color;
            if (!_app.gameObject.activeSelf)
                _app.gameObject.SetActive(true);
        }

        internal void Release()
        {
            Hide();
            if (_icon != null)
            {
                _icon.sprite = _sprite!;
                _icon.color = _iconColor;
                _icon.enabled = _iconEnabled;
            }
            if (_name != null)
            {
                _name.text = _originalName;
                _name.fontSize = _nameSize;
                _name.color = _nameColor;
                _name.enabled = _nameEnabled;
            }
            if (_amount != null)
            {
                _amount.text = _originalAmount;
                _amount.fontSize = _amountSize;
                _amount.color = _amountColor;
                _amount.enabled = _amountEnabled;
            }
        }
    }

    private HUDAppManager? _manager;
    private HUDApp[]? _managed;
    private Readout? _weapon, _counter;

    internal void Update(FlightHud hud, Aircraft aircraft, bool panelRequested)
    {
        var mode = SceneSingleton<HUDModeManager>.i;
        var manager = SceneSingleton<HUDAppManager>.i;
        var setting = PlayerSettings.hudWeapons;
        if (!XRSettings.enabled || mode == null || mode.CurrentMode != HUDMode.LegacyCanvas ||
            setting != 0 && (setting != 1 || panelRequested) ||
            manager == null || !manager.isActiveAndEnabled || manager.transform.parent != hud.GetHUDCenter() ||
            Owner == null || Owner(manager) != aircraft || Apps == null || Apps(manager) is not { Length: > 0 } managed)
        {
            Release();
            return;
        }
        if (_manager != manager || !ReferenceEquals(_managed, managed))
        {
            Release();
            _manager = manager;
            _managed = managed;
            // Never take over an app already addressed by the native update loop.
            var weapon = manager.GetComponentInChildren<WeaponIndicator>(true);
            var counter = manager.GetComponentInChildren<CountermeasureIndicator>(true);
            foreach (var app in managed)
            {
                if (app is WeaponIndicator)
                    weapon = null!;
                if (app is CountermeasureIndicator)
                    counter = null!;
            }
            if (weapon != null && !weapon.gameObject.activeSelf && WeaponIcon != null && WeaponName != null && WeaponAmmo != null)
                _weapon = Create(weapon, WeaponIcon(weapon), WeaponName(weapon), WeaponAmmo(weapon));
            if (counter != null && !counter.gameObject.activeSelf && CounterIcon != null && CounterName != null && CounterAmmo != null)
                _counter = Create(counter, CounterIcon(counter), CounterName(counter), CounterAmmo(counter));
        }
        if (_weapon?.Valid == true)
            RefreshWeapon(_weapon, aircraft);
        if (_counter?.Valid == true)
            RefreshCountermeasure(_counter, aircraft);
    }

    private static Readout? Create(HUDApp app, Image icon, Text name, Text amount) =>
        icon != null && name != null && amount != null && icon.transform.IsChildOf(app.transform) &&
        name.transform.IsChildOf(app.transform) && amount.transform.IsChildOf(app.transform)
            ? new Readout(app, icon, name, amount) : null;

    private static int? Charge(Aircraft aircraft)
    {
        var supply = aircraft.GetPowerSupply();
        if (supply == null)
            return null;
        var charge = supply.GetCharge();
        return float.IsNaN(charge) || float.IsInfinity(charge) ? null : Mathf.Clamp(Mathf.RoundToInt(charge * 100), 0, 100);
    }

    private static void RefreshWeapon(Readout readout, Aircraft aircraft)
    {
        var station = aircraft.weaponManager != null ? aircraft.weaponManager.currentWeaponStation : null;
        if (station == null || !station.Cargo && station.WeaponInfo == null)
        {
            readout.Hide();
            return;
        }
        var info = station.WeaponInfo;
        var energy = info != null && info.energy;
        int? value = energy ? Charge(aircraft) : station.Ammo;
        var color = station.SafetyIsOn(aircraft) ? Color.gray : value == 0 ? Color.red : Color.green;
        if (station.Cargo)
        {
            var cargo = station.GetNextCargo();
            var unit = cargo != null ? cargo.shownDefinition : null;
            readout.Display(unit != null ? unit.friendlyIcon : null, unit != null ? unit.unitName : "Cargo Empty", value, false, color);
            return;
        }
        readout.Display(info!.weaponIcon, string.IsNullOrEmpty(info.shortName) ? info.weaponName : info.shortName, value, energy, color);
    }

    private static void RefreshCountermeasure(Readout readout, Aircraft aircraft)
    {
        var counter = aircraft.countermeasureManager?.GetActiveCountermeasure();
        if (counter == null)
        {
            readout.Hide();
            return;
        }
        if (counter is FlareEjector flare)
        {
            var ammo = flare.GetAmmo();
            readout.Display(flare.displayImage, "FLARE", ammo, false, ammo == 0 ? Color.gray : Color.green);
        }
        else
        {
            var charge = Charge(aircraft);
            readout.Display(counter.displayImage, counter.displayName, charge, true, charge == 0 ? Color.red : Color.green);
        }
    }

    internal void Release()
    {
        _weapon?.Release();
        _counter?.Release();
        _weapon = _counter = null;
        _manager = null;
        _managed = null;
    }
}
