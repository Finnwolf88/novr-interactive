using System;
using System.Collections.Generic;
using System.Linq;
using NOVR.MotionControls;
using NOVR.VrUi.Native;
using NOVR.VrUi.SpecialBehavior;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NOVR.VrUi;

[DefaultExecutionOrder(-1100)]
internal sealed partial class WristMenu : MonoBehaviour
{
    // A dedicated bit leaves every game-owned cursor reason untouched on close.
    private const CursorFlags WristCursorFlag = (CursorFlags)(1 << 28);
    private static WristMenu? _instance;
    private readonly ControllerButtonGate _toggle = new(), _back = new();
    private readonly LayoutMenuShortcut _layoutShortcut = new();
    private GameObject? _panel;
    private Text? _status;
    private Font? _font;
    private GameObject? _flightPage, _ejectPage, _controlsPage, _throttlePage, _helpPage, _bindingsPage, _handsPage, _resetPage, _homePage, _seatPage, _displayPage, _feedbackPage, _aimingPage, _lookCuePage, _gazeTargetingPage;
    private readonly Dictionary<GameObject, string> _pageTitles = new();
    private GameObject? _performancePage, _handPositionPage, _handAnglesPage;
    private bool _fittingLeftHand = true;
    private MenuHistory<GameObject>? _history;
    private Button? _backButton;
    private readonly List<(Text label, Func<string> text)> _liveLabels = new();
    private Text? _bindingHelp, _throttleHelp, _helpFooter;
    private float _nextHelpRefresh, _nextLabelRefresh;
    private (string? aircraft, int slot, bool editing)? _statusKey;
    private ControllerBindingProfile _menuProfile;
    private bool _menuLeft;
    private Aircraft? _ejectAircraft, _resetAircraft;
    private WristMenuGameplayContext? _openContext;
    private bool OpenInCockpit => _openContext?.Cockpit == true;
    private readonly List<Button> _cockpitButtons = new();
    private bool _resetLeftHanded, _followHand;
    private Vector3 _menuPosition;
    private Quaternion _menuRotation;
    private Button? _hoverButton, _assistButton;
    private bool _anchored;
    internal static bool IsOpen => _instance?._panel?.activeSelf == true;
    internal static bool IsPerformancePage => IsOpen && _instance?._performancePage?.activeSelf == true;
    private static bool CollectiveControls => GameManager.GetLocalAircraft(out var aircraft) && MotionFlightController.UsesLiftCollective(aircraft);
    private static bool UsableCockpit => WristMenuGameplayContext.UsableCockpit;
    private static bool GameplayMenuAvailable => WristMenuGameplayContext.Available(WristCursorFlag);
    private void Awake() => _instance = this;

    private void Update()
    {
        var config = ModConfiguration.Instance;
        var menuBinding = config.ControllerBindings.Get(ControllerActionId.WristMenu);
        var menuLeft = ControllerBindings.ResolveLeft(menuBinding.Hand, config.MotionControls.LeftHanded.Value);
        var hand = TrackedControllers.Read(menuLeft);
        var bindingVersion = config.ControllerBindings.ChangeVersion;
        if (_bindingVersion != bindingVersion || _menuProfile != config.ControllerBindings.EffectiveProfile || _menuLeft != menuLeft)
        {
            _toggle.Reset();
            _back.Reset();
            _bindingVersion = bindingVersion;
            _menuProfile = config.ControllerBindings.EffectiveProfile;
            _menuLeft = menuLeft;
        }
        var cockpit = UsableCockpit &&
                      Time.timeScale > 0f && !NativeRadialMenuState.IsBlockingInput &&
                      (GameManager.controlMapper == null || !GameManager.controlMapper.isOpen);
        var recoveryMap = !cockpit && ControllerActions.MapAccessAvailable;
        _toggle.Update(config.ControllerBindings.PointerEnabled.Value && hand.Valid && !NativeHandOptionWheel.OwnsHand(menuLeft) &&
            !config.ControllerBindings.IsSuppressed(ControllerActionId.WristMenu) &&
            (cockpit || recoveryMap || IsOpen && GameplayMenuAvailable),
            ControllerButtonNames.Resolve(menuBinding.Button, hand.NativeFrame) == ControllerButton.Trigger ? 0 : ControllerBindings.Read(hand, menuBinding.Button));
        var leftHand = menuLeft ? hand : TrackedControllers.Read(true);
        var rightHand = menuLeft ? TrackedControllers.Read(false) : hand;
        var reopenLayout = _layoutShortcut.Update(CockpitHudWidgets.Editing,
            cockpit && TrackedControllers.Available && config.ControllerBindings.PointerEnabled.Value &&
            !DynamicMap.mapMaximized && !CursorManager.GetFlag(CursorFlags.GameMenu), IsOpen,
            leftHand.Valid, leftHand.StickClick, rightHand.Valid, rightHand.StickClick);
        if (_toggle.Pressed || reopenLayout || ((cockpit || recoveryMap || IsOpen && GameplayMenuAvailable) && TrackedControllers.Available && Keyboard.current?.f9Key.wasPressedThisFrame == true))
        {
            if (IsOpen)
            {
                Close();
                return;
            }
            // Outside a usable cockpit, View offers the recovery map instead
            // of a cockpit-only setup menu which cannot stay open there.
            if (recoveryMap)
            {
                ControllerActions.ToggleMap();
                return;
            }
            Open();
        }
        if (!IsOpen)
            return;
        if (!GameplayMenuAvailable || _openContext == null || !_openContext.IsCurrent() || DynamicMap.mapMaximized)
        {
            Close();
            return;
        }
        // The editor has its own history. Back out of its confirmation first
        // instead of discarding the whole editor on a single secondary press.
        var stick = StickLeft ? leftHand : rightHand;
        _back.Update(stick.Valid && Bindings.PointerEnabled.Value && VrUiCursor.I?.PrimaryHeld != true &&
            !CockpitHudWidgets.Editing && !NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField,
            ControllerBindings.Read(stick, ControllerActions.CockpitReturnButton));
        if (_back.Pressed)
        {
            if (_bindingsPage?.activeInHierarchy == true && _bindingPanel != null)
                _bindingPanel.Back();
            else if (_history?.CanBack == true)
                Back();
            else
            {
                Close();
                return;
            }
        }
        var camera = _openContext.Camera;
        foreach (var button in _cockpitButtons)
            if (button != null) button.interactable = OpenInCockpit;
        if (_backButton != null)
            _backButton.interactable = _history?.CanBack == true;
        foreach (var setting in _settingRefresh)
            if (setting.page.activeInHierarchy)
                setting.refresh();
        // Secondary readouts can allocate formatted strings. Keep the
        // pointer, selection, toggles and slider values on the input frame.
        if (Time.unscaledTime >= _nextLabelRefresh)
        {
            _nextLabelRefresh = Time.unscaledTime + .1f;
            foreach (var item in _liveLabels)
                if (item.label != null && item.label.gameObject.activeInHierarchy)
                {
                    var text = item.text();
                    if (item.label.text != text)
                        item.label.text = text;
                }
        }
        if (_hoverButton != null && _flightPage?.activeSelf == true)
            _hoverButton.interactable = GameManager.GetLocalAircraft(out var hoverAircraft) &&
                HoverAssist.UnavailableReason(hoverAircraft) == null;
        if (_assistButton != null && _flightPage?.activeSelf == true)
            _assistButton.interactable = GameManager.GetLocalAircraft(out var assistAircraft) &&
                assistAircraft.GetControlsFilter()?.HasFlightAssist() == true;
        if (Time.unscaledTime >= _nextHelpRefresh)
        {
            if (_bindingHelp != null && _helpPage?.activeSelf == true)
            {
                _bindingHelp.text = HandHelp(true);
                _throttleHelp!.text = HandHelp(false);
                var layout = Bindings.EffectiveProfile == ControllerBindingProfile.Touch ? Bindings.TouchPreset.ToString() : "Frame";
                _helpFooter!.text = layout + " · Map " + ActiveShortcut(ControllerActionId.Map) +
                    " · View " + ActiveShortcut(ControllerActionId.WristMenu) +
                    "\nOn map · Cancel " + ActiveShortcut(ControllerActionId.MapCancel) +
                    "\nClick a free thumbstick for the wheel.";
            }
            RefreshBindingEditor();
            RefreshHudLayoutEditor();
            _nextHelpRefresh = Time.unscaledTime + .25f;
        }
        if (_ejectPage?.activeSelf == true &&
            (!GameManager.GetLocalAircraft(out var confirmAircraft) || confirmAircraft != _ejectAircraft))
        {
            Close();
            return;
        }
        var trackingRoot = camera.transform.parent;
        var followHand = config.MotionControls.ViewMenuFollowsHand.Value;
        if (_followHand != followHand)
        {
            _followHand = followHand;
            _anchored = false;
        }
        // Freeze the panel during a drag or a temporary tracking loss.
        // A new seat-anchored panel is positioned once, without smoothing.
        if (!_anchored || followHand && hand.Valid && VrUiCursor.I?.PrimaryHeld != true)
        {
            var head = camera.transform.localPosition;
            var look = camera.transform.localRotation;
            Vector3 position;
            Quaternion rotation;
            if (followHand && hand.Valid)
            {
                position = hand.Position + new Vector3(0, .19f, .16f);
                var forward = position - head;
                rotation = forward.sqrMagnitude > .01f ? Quaternion.LookRotation(forward, look * Vector3.up) : look;
            }
            else
            {
                var forward = Vector3.ProjectOnPlane(look * Vector3.forward, Vector3.up);
                if (forward.sqrMagnitude < .01f)
                    forward = Vector3.forward;
                forward.Normalize();
                position = head + forward * .72f - Vector3.up * .03f;
                rotation = Quaternion.LookRotation(forward, Vector3.up);
            }
            if (_anchored)
                WristMenuMotion.Follow(ref _menuPosition, ref _menuRotation, position, rotation, Time.unscaledDeltaTime);
            else
            {
                _menuPosition = position;
                _menuRotation = rotation;
                _anchored = true;
            }
        }
        _panel!.transform.SetPositionAndRotation(trackingRoot != null ? trackingRoot.TransformPoint(_menuPosition) : _menuPosition,
            trackingRoot != null ? trackingRoot.rotation * _menuRotation : _menuRotation);
        var aircraft = OpenInCockpit ? CockpitProfiles.Instance?.AircraftName ?? "Cockpit" : null;
        var slot = OpenInCockpit ? CockpitProfiles.ActiveSlot : 0;
        var editing = CockpitHudWidgets.Editing;
        if (_status != null && _statusKey != (aircraft, slot, editing))
        {
            _statusKey = (aircraft, slot, editing);
            var status = aircraft == null ? "Outside aircraft" : aircraft + "    /    Slot " + slot;
            _status.text = editing ? status + "    /    Unsaved layout" : status;
        }
    }

    internal static bool OpenFromHandWheel()
    {
        if (_instance == null || !_instance.isActiveAndEnabled || IsOpen ||
            !TrackedControllers.Available || !GameplayMenuAvailable || CockpitLayout.Active || CockpitHudWidgets.Editing)
            return false;
        _instance.Open();
        return IsOpen;
    }

    private void Open()
    {
        if (!GameplayMenuAvailable) return;
        _back.Reset();
        _layoutShortcut.Reset();
        if (DynamicMap.mapMaximized)
            SceneSingleton<DynamicMap>.i?.Minimize();
        var camera = APIBus.CockpitHudCamera;
        if (camera == null) return;
        _openContext = new WristMenuGameplayContext(camera);
        EnsurePanel();
        _panel!.GetComponent<Canvas>().worldCamera = camera;
        Home();
        if (CockpitHudWidgets.Editing)
            ShowLayoutControls();
        foreach (var button in _cockpitButtons)
            if (button != null) button.interactable = OpenInCockpit;
        _statusKey = null;
        _panel.SetActive(true);
        _anchored = false;
        CursorManager.SetFlag(WristCursorFlag, true);
        MotionFlightController.Instance?.ResetGrips();
    }

    internal static void Close()
    {
        _instance?._layoutShortcut.Reset();
        if (_instance?._resetPage?.activeSelf == true)
            _instance.ShowSetupPage();
        if (_instance?._ejectPage?.activeSelf == true)
            _instance.ShowFlightPage();
        if (_instance != null)
        {
            _instance._ejectAircraft = null;
            _instance._openContext = null;
        }
        if (_instance?._panel != null)
            _instance._panel.SetActive(false);
        CursorManager.SetFlag(WristCursorFlag, false);
        MotionFlightController.Instance?.ResetGrips();
    }

    private void ShowPage(GameObject page)
    {
        if (!OpenInCockpit && (page == _flightPage || page == _ejectPage || page == _seatPage ||
            page == _resetPage || page == _aircraftProfilesPage || page == _layoutPage)) return;
        _history!.Push(page);
        RefreshPage();
    }
    private void Back()
    {
        _history!.Back();
        RefreshPage();
    }
    private void Home()
    {
        _history!.Home();
        RefreshPage();
    }
    private void RefreshPage()
    {
        foreach (var page in _pageTitles.Keys)
            page.SetActive(page == _history!.Current);
        if (_history!.Current != _ejectPage)
            _ejectAircraft = null;
        if (_history.Current != _resetPage)
            _resetAircraft = null;
        RefreshNavigation(_history.Current);
        _nextLabelRefresh = _nextHelpRefresh = 0;
    }
    private void ShowFlightPage()
    {
        Home();
        ShowPage(_flightPage!);
    }
    private void ShowSetupPage()
    {
        Home();
        ShowPage(_seatPage!);
    }
    private void AskReset()
    {
        CockpitHudWidgets.Instance?.Finish(false);
        if (!UsableCockpit || !GameManager.GetLocalAircraft(out _resetAircraft))
            return;
        _resetLeftHanded = ModConfiguration.Instance.MotionControls.LeftHanded.Value;
        ShowPage(_resetPage!);
    }
    private void ConfirmReset()
    {
        if (UsableCockpit && GameManager.GetLocalAircraft(out var aircraft) && aircraft == _resetAircraft &&
            _resetLeftHanded == ModConfiguration.Instance.MotionControls.LeftHanded.Value)
            CockpitProfiles.Instance?.ResetProfile();
        Back();
    }
    private void AskToEject()
    {
        if (!UsableCockpit || !GameManager.GetLocalAircraft(out _ejectAircraft))
            return;
        ShowPage(_ejectPage!);
    }

    private void ConfirmEject()
    {
        if (UsableCockpit && GameManager.GetLocalAircraft(out var aircraft) && aircraft == _ejectAircraft)
            ControllerActions.Instance?.QueueWristAction(NativeControllerAction.Eject);
        Close();
    }

    private void EnsurePanel()
    {
        if (_panel != null)
            return;
        _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        _panel = new GameObject("NOVR Wrist Panel", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
        _panel.transform.SetParent(transform, false);
        _panel.transform.localScale = Vector3.one * 0.00083f;
        var rect = (RectTransform)_panel.transform;
        rect.sizeDelta = new Vector2(WristMenuNavigation.PanelWidth, WristMenuNavigation.PanelHeight);
        var canvas = _panel.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = APIBus.CockpitHudCamera;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 500;
        var background = _panel.AddComponent<Image>();
        background.color = new Color(.034f, .066f, .10f, 1);
        ViewMenuControls.Panel(rect, "Navigation", new Vector2(-331, 0), new Vector2(220, 724), RailColor);
        ViewMenuControls.Panel(rect, "Header", new Vector2(0, 326), new Vector2(884, 72), RailColor);
        var brand = ViewMenuControls.Text(rect, _font, "NOVR", new Vector2(-331, 327), new Vector2(186, 56), 29);
        brand.color = ViewMenuControls.Mint;
        brand.fontStyle = FontStyle.Bold;
        _status = ViewMenuControls.Text(rect, _font, "", new Vector2(106, 326), new Vector2(620, 54), 21, TextAnchor.MiddleRight);
        _title = ViewMenuControls.Text(rect, _font, "", new Vector2(106, 264), new Vector2(620, 48), 26);
        ViewMenuControls.Panel(rect, "Footer divider", new Vector2(0, -266), new Vector2(848, 2), RowColor);
        var home = BuildHomePage();
        BuildSeatPage();
        BuildResetPage();
        BuildFlightActionsPage();
        BuildEjectPage();
        BuildFlightControlsPage();
        BuildThrottlePage();
        CreateBindingPages();
        BuildGuidePage();
        BuildHandsPage();
        BuildHandPositionPage();
        BuildHandAnglesPage();
        BuildHudPage();
        CreateHudLayoutPages();
        BuildSymbolsPage();
        BuildLookCuePage();
        BuildGazeTargetingPage();
        BuildPerformancePage();
        BuildFeedbackPage();

        _history = new MenuHistory<GameObject>(home);
        CreateNavigation(rect);
        Home();
        LayerHelper.SetLayerRecursive(_panel.transform, LayerHelper.GetVrUiLayer());
    }

    private GameObject Page(string title)
    {
        var page = new GameObject(title, typeof(RectTransform));
        page.transform.SetParent(_panel!.transform, false);
        ((RectTransform)page.transform).anchoredPosition = new Vector2(WristMenuNavigation.ContentX, 0);
        page.SetActive(false);
        _pageTitles.Add(page, title);
        return page;
    }

    private void AddLiveButton(Transform parent, Func<string> text, int column, int row, Action action) =>
        _liveLabels.Add((AddButton(parent, text(), column, row, action), text));

    private void AddFeedbackPreview(Transform parent, string text, int column, int row, InteractionCue cue)
    {
        var button = AddButton(parent, text, column, row, null).transform.parent.GetComponent<Button>();
        ((RectTransform)button.transform).anchoredPosition = new Vector2(column == 0 ? -160 : 160, row == 3 ? -32 : -82);
        ((RectTransform)button.transform).sizeDelta = new Vector2(300, 42);
        var preview = button.gameObject.AddComponent<FeedbackPreviewButton>();
        preview.Cue = cue;
        button.onClick.AddListener(preview.Play);
    }

    private Text AddButton(Transform parent, string text, int column, int row, Action? action, int columns = 2)
    {
        var go = new GameObject(text, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        var bounds = WristMenuNavigation.ButtonBounds(column, row, columns);
        rect.sizeDelta = new Vector2(bounds.Width, bounds.Height);
        rect.anchoredPosition = new Vector2(bounds.X, bounds.Y);
        var button = go.GetComponent<Button>();
        button.targetGraphic = go.GetComponent<Image>();
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        if (action != null)
            button.onClick.AddListener(() => action());
        NativeButtonFeedback.Configure(button, new Color(0.10f, 0.24f, 0.29f));
        return Label(rect, text, Vector2.zero, new Vector2(bounds.Width - 10, 45), 20);
    }

    private Text Label(Transform parent, string text, Vector2 position, Vector2 size, int fontSize)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var label = go.GetComponent<Text>();
        label.font = _font;
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
        label.text = text;
        return label;
    }

    private void OnDisable()
    {
        Close();
        _toggle.Reset();
    }
    private void OnDestroy()
    {
        OnDisable();
        if (_instance == this)
            _instance = null;
    }
}
