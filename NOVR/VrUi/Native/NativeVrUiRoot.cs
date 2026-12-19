using NOVR.VrUi.SpecialBehavior;
using System.Collections.Generic;
using NuclearOption.Networking;
using NuclearOption.Networking.Lobbies;
using NuclearOption.Workshop;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NOVR.VrUi.Native;

[DefaultExecutionOrder(10)] // Read the camera after NOVRPoseDriver has applied tracking.
public partial class NativeVrUiRoot : NOVRBehaviour
{
    private const float BaseCanvasScale = 0.0015625f;
    private const float DefaultMenuScale = 1.25f;
    private const float DefaultMenuDistanceMeters = 3f;
    private const float DefaultMenuHeightOffsetMeters = 0f;
    private static readonly Vector2 NativeCanvasSize = new(2000f, 1125f);
    private const float RequestedMenuTransitionSeconds = 0.5f;
    private const float AnchorResetAfterHiddenSeconds = 1.5f;
    private const float MinimumMenuCenterHeightBelowHeadMeters = -0.25f;
    private const float RecenterWidgetDistanceMeters = 1.35f;
    private const float RecenterWidgetVerticalOffsetMeters = -0.42f;
    private const float RecenterWidgetCanvasScale = 0.0018f;
    private const float RecenterWidgetMenuScale = 2f;
    private const float RecenterWidgetMenuGap = 24f;
    private const float MenuDiscoveryRefreshSeconds = 0.25f;
    private static readonly Vector2 RecenterWidgetCanvasSize = new(320f, 96f);

    private readonly NativeGameActionAdapter _actions = new();
    private readonly VrPointerState _pointerState = new();
    private readonly NativeStockMenuHandoff _stockDialogs = new();
    private readonly NativeMainCanvasDiscovery _mainCanvasDiscovery = new();
    private readonly List<SuppressedCanvasState> _suppressedCanvasStates = new();
    private readonly List<global::MissionPicker> _missionPickers = new();
    private readonly List<LobbyList> _lobbyLists = new();
    private readonly List<global::SettingsMenu> _settingsMenus = new();
    private readonly List<WorkshopMenu> _workshopMenus = new();
    private readonly List<Canvas> _canvasScanBuffer = new();
    private float _nextMissionPickerRefreshTime;
    private float _nextLobbyListRefreshTime;
    private float _nextSettingsMenuRefreshTime;
    private float _nextWorkshopMenuRefreshTime;
    private float _nextCanvasSuppressRefreshTime;
    private string? _lastRecenterButtonText;
    private int _lastRecenterTenths = -1;
    private GameObject? _root;
    private Canvas? _canvas;
    private NativeMainMenuShell? _mainMenuShell;
    private NativeStartupSplash? _startupSplash;
    private Camera? _startupAnchorCamera;
    private NativeMultiplayerPanel? _multiplayerPanel;
    private NativeSinglePlayerMissionPanel? _singlePlayerMissionPanel;
    private NativeSettingsPanel? _settingsPanel;
    private NativeWorkshopPanel? _workshopPanel;
    private NativeVrUiSettingsPanel? _vrUiSettingsPanel;
    private GameObject? _recenterWidgetRoot;
    private Canvas? _recenterWidgetCanvas;
    private Button? _recenterWidgetButton;
    private Text? _recenterButtonText;
    private GameObject? _mainCanvas;
    private CanvasGroup? _suppressedMainCanvasGroup;
    private bool _mainCanvasHadCanvasGroup;
    private float _mainCanvasOriginalAlpha;
    private bool _mainCanvasOriginalInteractable;
    private bool _mainCanvasOriginalBlocksRaycasts;
    private bool _singlePlayerMissionPickerRequested;
    private float _singlePlayerMissionPickerRequestTime;
    private bool _multiplayerRequested;
    private float _multiplayerRequestTime;
    private bool _settingsRequested;
    private float _settingsRequestTime;
    private bool _workshopRequested;
    private float _workshopRequestTime;
    private bool _vrUiSettingsOpen;
    private MotionControls.SeatCenterCountdown _centerCountdown;
    private bool _recenterPending;
    private float _lastNativeUiVisibleTime = -100f;
    private Vector3 _menuAnchorPosition;
    private Quaternion _menuAnchorRotation = Quaternion.identity;
    private UtilityWidgetMode _utilityWidgetMode = UtilityWidgetMode.Hidden;

    public VrPointerState PointerState => _pointerState;
    internal bool IsVisible => isActiveAndEnabled && _root != null && _root.activeInHierarchy;
    public GameObject? OriginalMainCanvas => _mainCanvas;
    public NativeGameActionAdapter Actions => _actions;

    private void Start()
    {
        RefreshEnabledState();
    }

    private void Update()
    {
        ObserveMenuSession();
        _pointerState.Update(VrUiCursor.I);
        EnsureRoot();
        ScanForMainMenuCanvas();

        if (UpdateStartupSplash())
            return;

        if (!IsNativeMenuUiEnabled)
        {
            RestoreOriginalMainCanvas();
            _menuAnchorInitialized = false;
            SuspendNativePresentation(ShouldShowStockNativeUiToggle()
                ? UtilityWidgetMode.EnableNativeUi
                : UtilityWidgetMode.Hidden);
            return;
        }

        if (_stockDialogs.IsVisible(_mainCanvas))
        {
            RestoreOriginalMainCanvas();
            // Suspend the replacement canvas without resetting its panels. On
            // return, keep the chosen mission and its edited settings intact.
            SuspendNativePresentation();
            return;
        }

        var mainCanvasActive = _mainCanvas != null && _mainCanvas.activeInHierarchy;
        var controlMapperOpen = IsControlMapperOpen();
        var topLevelMainMenuAvailable = _actions.IsTopLevelMainMenuAvailable;
        var waitingForSinglePlayerMissionPicker = _singlePlayerMissionPickerRequested &&
                                                  Time.unscaledTime - _singlePlayerMissionPickerRequestTime < RequestedMenuTransitionSeconds;
        var waitingForMultiplayer = _multiplayerRequested &&
                                    Time.unscaledTime - _multiplayerRequestTime < RequestedMenuTransitionSeconds;
        var shouldShowSinglePlayerMissionPicker = _singlePlayerMissionPickerRequested &&
                                                  !controlMapperOpen &&
                                                  mainCanvasActive &&
                                                  (waitingForSinglePlayerMissionPicker ||
                                                   !topLevelMainMenuAvailable ||
                                                   IsMissionPickerAvailable());
        var shouldShowMultiplayer = _multiplayerRequested &&
                                    !controlMapperOpen &&
                                    mainCanvasActive &&
                                    (waitingForMultiplayer ||
                                     !topLevelMainMenuAvailable ||
                                     IsMultiplayerMenuAvailable());
        var shouldShowSettings = _settingsRequested &&
                                 !controlMapperOpen &&
                                 mainCanvasActive &&
                                 IsSettingsMenuAvailable();
        var waitingForSettingsMenu = _settingsRequested &&
                                     !shouldShowSettings &&
                                     Time.unscaledTime - _settingsRequestTime < RequestedMenuTransitionSeconds;
        var waitingForWorkshop = _workshopRequested &&
                                 Time.unscaledTime - _workshopRequestTime < RequestedMenuTransitionSeconds;
        var shouldShowWorkshop = _workshopRequested &&
                                 !controlMapperOpen &&
                                 mainCanvasActive &&
                                 (waitingForWorkshop ||
                                  !topLevelMainMenuAvailable ||
                                  IsWorkshopMenuAvailable());
        var shouldShowVrUiSettings = _vrUiSettingsOpen &&
                                     !controlMapperOpen &&
                                     mainCanvasActive &&
                                     topLevelMainMenuAvailable;
        var shouldShowMainMenu = mainCanvasActive &&
                                 !controlMapperOpen &&
                                 topLevelMainMenuAvailable &&
                                 !shouldShowSinglePlayerMissionPicker &&
                                 !shouldShowMultiplayer &&
                                 !shouldShowSettings &&
                                 !waitingForSettingsMenu &&
                                 !shouldShowWorkshop &&
                                 !shouldShowVrUiSettings;

        if (shouldShowMainMenu)
        {
            _singlePlayerMissionPickerRequested = false;
            _multiplayerRequested = false;
            _settingsRequested = false;
            _workshopRequested = false;
            _vrUiSettingsOpen = false;
        }

        var panel = shouldShowMainMenu ? MenuPanel.Main :
            shouldShowSinglePlayerMissionPicker ? MenuPanel.SinglePlayer :
            shouldShowMultiplayer ? MenuPanel.Multiplayer :
            shouldShowSettings ? MenuPanel.Settings :
            shouldShowWorkshop ? MenuPanel.Workshop :
            shouldShowVrUiSettings ? MenuPanel.VrUiSettings : MenuPanel.None;
        ShowPanel(panel);

        var shouldShowNativeUi = panel != MenuPanel.None;
        HandleRecenterShortcut(shouldShowNativeUi);
        UpdatePlacement(shouldShowNativeUi);
        UpdatePendingRecenter(shouldShowNativeUi);
        if (_root != null && _root.activeSelf != shouldShowNativeUi)
        {
            _root.SetActive(shouldShowNativeUi);
        }

        SuppressOriginalMainCanvas(shouldShowNativeUi);
    }

    private bool UpdateStartupSplash()
    {
        if (_startupSplash?.Finished == true)
            return false;
        var manager = NetworkManagerNuclearOption.IsLoaded ? NetworkManagerNuclearOption.i : null;
        var multiplayer = StartupSplashState.IsMultiplayerSession(GameManager.gameState == GameState.Multiplayer,
            manager != null && manager.Server.Active, manager != null && manager.Server.Listening,
            manager != null && manager.Client.Active);
        var visible = _startupSplash?.Update(BlueprinterContentReadiness.Read().Phase,
            UnityEngine.XR.XRSettings.enabled, GameManager.GetLocalAircraft(out _), multiplayer) == true;
        NOUIManager.I?.SetStartupPresentation(visible);
        if (!visible)
            return false;

        // The loader's temporary offline host may replace the main camera and scene.
        // Keep the loading view in the same useful place relative to the new tracked rig.
        if (_startupAnchorCamera != APIBus.MainCamera)
        {
            _startupAnchorCamera = APIBus.MainCamera;
            _menuAnchorInitialized = false;
            _mainCanvasDiscovery.Invalidate();
            ScanForMainMenuCanvas();
        }
        ShowPanel(MenuPanel.None);
        _singlePlayerMissionPickerRequested = _multiplayerRequested = _settingsRequested = _workshopRequested = _vrUiSettingsOpen = false;
        HandleRecenterShortcut(true);
        UpdatePlacement(true);
        UpdatePendingRecenter(true);
        if (_root != null)
            _root.SetActive(true);
        SuppressOriginalMainCanvas(true);
        return true;
    }

    protected override void OnSettingChanged()
    {
        base.OnSettingChanged();
        RefreshEnabledState();
    }

    private void RefreshEnabledState()
    {
        if (_startupSplash?.IsVisible == true)
            return;
        if (IsNativeMenuUiEnabled)
        {
            EnsureRoot();
            return;
        }

        RestoreOriginalMainCanvas();
        _menuAnchorInitialized = false;
        SuspendNativePresentation();
    }

    private void EnsureRoot()
    {
        if (_root != null)
            return;

        _root = new GameObject("NOVR Native VR UI");
        DontDestroyOnLoad(_root);

        var rectTransform = _root.AddComponent<RectTransform>();
        rectTransform.sizeDelta = NativeCanvasSize;
        rectTransform.pivot = new Vector2(0.5f, 0.5f);

        _canvas = _root.AddComponent<Canvas>();
        _canvas.renderMode = RenderMode.WorldSpace;
        _canvas.overrideSorting = true;
        _canvas.sortingOrder = 5000;

        _root.AddComponent<GraphicRaycaster>();
        LayerHelper.SetLayerRecursive(_root.transform, LayerHelper.GetVrUiLayer());

        _mainMenuShell = _root.AddComponent<NativeMainMenuShell>();
        _mainMenuShell.Initialize(_actions, rectTransform, OpenVrUiSettingsPanel);
        _mainMenuShell.SetOriginalMainCanvas(_mainCanvas);
        _multiplayerPanel = _root.AddComponent<NativeMultiplayerPanel>();
        _multiplayerPanel.Initialize(_actions, rectTransform);
        _singlePlayerMissionPanel = _root.AddComponent<NativeSinglePlayerMissionPanel>();
        _singlePlayerMissionPanel.Initialize(_actions, rectTransform);
        _settingsPanel = _root.AddComponent<NativeSettingsPanel>();
        _settingsPanel.Initialize(_actions, rectTransform);
        _workshopPanel = _root.AddComponent<NativeWorkshopPanel>();
        _workshopPanel.Initialize(_actions, rectTransform);
        _vrUiSettingsPanel = _root.AddComponent<NativeVrUiSettingsPanel>();
        _vrUiSettingsPanel.Initialize(rectTransform, CloseVrUiSettingsPanel, RecenterMenu);
        ShowPanel(MenuPanel.None);
        _startupSplash = new NativeStartupSplash(rectTransform, _actions);
        CreateRecenterWidget();
        _root.SetActive(false);

        Debug.Log("[NOVR] Native VR UI root created.");
    }

    private void UpdatePlacement(bool shouldShowNativeUi)
    {
        if (_root == null)
            return;

        var loading = _startupSplash?.IsVisible == true;
        var menuDistance = loading ? DefaultMenuDistanceMeters : GetNativeMenuDistance();
        var menuHeightOffset = loading ? DefaultMenuHeightOffsetMeters : GetNativeMenuHeightOffset();
        var menuScale = BaseCanvasScale * (loading ? DefaultMenuScale : GetNativeMenuScale());
        _root.transform.localScale = Vector3.one * menuScale;

        if (_canvas != null)
        {
            _canvas.worldCamera = APIBus.CockpitHudCamera;
            _canvas.planeDistance = menuDistance;
        }

        if (!shouldShowNativeUi)
        {
            ClearNativeCursorProjectionReference();
            SetUtilityWidgetMode(UtilityWidgetMode.Hidden);
            if (_menuAnchorInitialized && Time.unscaledTime - _lastNativeUiVisibleTime > AnchorResetAfterHiddenSeconds)
            {
                _menuAnchorInitialized = false;
            }
            return;
        }

        _lastNativeUiVisibleTime = Time.unscaledTime;
        SetUtilityWidgetMode(UtilityWidgetMode.Recenter);

        UpdateMenuAnchor();

        _root.transform.SetParent(null, true);
        ApplyMenuAnchor(menuDistance, menuHeightOffset);
        ApplyNativeCursorProjectionReference();
    }

    // LinuxXR can publish orientation before it has a position. A vertical
    // look direction also lacks a useful heading for the menu.
    private static bool MenuPoseReady => UnityEngine.XR.OpenXR.OpenXRUtility.IsSessionFocused &&
        NOVRHeadsetData.HasFullPose &&
        Vector3.ProjectOnPlane(APIBus.CockpitHudCamera.transform.forward, Vector3.up).sqrMagnitude > .01f;

    private void CaptureMenuAnchor(bool tracked)
    {
        var reference = tracked ? APIBus.CockpitHudCamera.transform : APIBus.CockpitHudReference.transform;
        var forward = Vector3.ProjectOnPlane(reference.forward, Vector3.up);
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = _menuAnchorInitialized
                ? _menuAnchorRotation * Vector3.forward
                : Vector3.ProjectOnPlane(_root != null ? _root.transform.forward : Vector3.forward, Vector3.up);
        }
        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.forward;
        }

        forward.Normalize();

        _menuAnchorPosition = reference.position;
        _menuAnchorRotation = Quaternion.LookRotation(forward, Vector3.up);
    }

    private void ApplyMenuAnchor(float menuDistance, float menuHeightOffset)
    {
        if (_root == null || !_menuAnchorInitialized)
            return;

        var position = _menuAnchorPosition + (_menuAnchorRotation * Vector3.forward) * menuDistance + Vector3.up * menuHeightOffset;
        var minimumHeight = _menuAnchorPosition.y + MinimumMenuCenterHeightBelowHeadMeters;
        if (position.y < minimumHeight)
        {
            position.y = minimumHeight;
        }

        _root.transform.position = position;
        _root.transform.rotation = _menuAnchorRotation;
    }

    private void ApplyNativeCursorProjectionReference()
    {
        if (!_menuAnchorInitialized)
            return;

        VrUiCursor.I?.SetProjectionReferenceRotation(_menuAnchorRotation);
    }

    private static void ClearNativeCursorProjectionReference()
    {
        VrUiCursor.I?.ClearProjectionReferenceRotation();
    }

    private void HandleRecenterShortcut(bool shouldShowNativeUi)
    {
        if (!shouldShowNativeUi)
            return;

        var keyboard = Keyboard.current;
        if (keyboard?.homeKey.wasPressedThisFrame == true)
        {
            RecenterMenu();
        }
    }

    private void RecenterMenu()
    {
        _recenterPending = true;
        _centerCountdown.Start(Time.unscaledTime);
        UpdateRecenterButtonText();
        Debug.Log("[NOVR] Waiting for a tracked, forward-facing seated pose.");
    }

    private void RecenterMenuImmediately()
    {
        NOVRHeadsetData.Recenter();
        if (!NOVRHeadsetData.HasFullPose)
            return;
        ModConfiguration.Instance.SeatedSetupComplete.Value = true;
        // Capture on the next frame after the tracked pose has adopted calibration.
        _menuAnchorInitialized = false;
        _recenterPending = false;
        UpdateRecenterButtonText();
        Debug.Log("[NOVR] Native VR UI recentered.");
    }

    private void UpdatePendingRecenter(bool shouldShowNativeUi)
    {
        if (!_recenterPending)
        {
            UpdateRecenterButtonText();
            return;
        }

        if (!shouldShowNativeUi)
        {
            _recenterPending = false;
            UpdateRecenterButtonText();
            return;
        }

        var ready = NOVRHeadsetData.HasFullPose && UnityEngine.XR.OpenXR.OpenXRUtility.IsSessionFocused &&
            Vector3.ProjectOnPlane(NOVRHeadsetData.Rotation * Vector3.forward, Vector3.up).sqrMagnitude > .01f;
        if (_centerCountdown.Tick(Time.unscaledTime, ready))
        {
            RecenterMenuImmediately();
            return;
        }

        UpdateRecenterButtonText();
    }

    private void UpdateRecenterButtonText()
    {
        if (_recenterButtonText == null)
            return;

        string text;
        if (_utilityWidgetMode == UtilityWidgetMode.EnableNativeUi)
        {
            _lastRecenterTenths = -1;
            text = "VR UI ON";
        }
        else if (!_recenterPending)
        {
            _lastRecenterTenths = -1;
            text = ModConfiguration.Instance.SeatedSetupComplete.Value ? "VR CENTER" : "SIT & CENTER  ·  HOME";
        }
        else if (_centerCountdown.Waiting)
        {
            _lastRecenterTenths = -1;
            text = NOVRHeadsetData.HasFullPose ? "FACE FORWARD IN VR" : "WAITING FOR TRACKING";
        }
        else
        {
            var tenths = Mathf.CeilToInt(_centerCountdown.Remaining * 10f);
            if (_lastRecenterTenths == tenths && _lastRecenterButtonText != null)
                return;
            _lastRecenterTenths = tenths;
            text = $"FACE FORWARD  {tenths * 0.1f:0.0}";
        }

        if (_lastRecenterButtonText != text)
        {
            _lastRecenterButtonText = text;
            _recenterButtonText.text = text;
        }
    }

    private void CreateRecenterWidget()
    {
        if (_recenterWidgetRoot != null)
            return;

        _recenterWidgetRoot = new GameObject("NOVR Native VR UI Recenter Widget");
        DontDestroyOnLoad(_recenterWidgetRoot);

        var rectTransform = _recenterWidgetRoot.AddComponent<RectTransform>();
        rectTransform.sizeDelta = RecenterWidgetCanvasSize;
        rectTransform.pivot = new Vector2(0.5f, 0.5f);

        _recenterWidgetCanvas = _recenterWidgetRoot.AddComponent<Canvas>();
        _recenterWidgetCanvas.renderMode = RenderMode.WorldSpace;
        _recenterWidgetCanvas.overrideSorting = true;
        _recenterWidgetCanvas.sortingOrder = 6000;
        _recenterWidgetCanvas.planeDistance = RecenterWidgetDistanceMeters;

        _recenterWidgetRoot.AddComponent<GraphicRaycaster>();
        LayerHelper.SetLayerRecursive(_recenterWidgetRoot.transform, LayerHelper.GetVrUiLayer());

        var button = CreateRecenterButton(
            "VR CENTER",
            rectTransform,
            Vector2.zero,
            new Vector2(260f, 54f),
            new Color(0.18f, 0.23f, 0.26f, 0.96f),
            OnUtilityWidgetClicked,
            14);

        _recenterWidgetButton = button;
        _recenterButtonText = button.GetComponentInChildren<Text>();
        SetUtilityWidgetMode(UtilityWidgetMode.Hidden);
    }

    private void UpdateRecenterWidgetPlacement()
    {
        if (_recenterWidgetRoot == null)
            return;

        if (_utilityWidgetMode == UtilityWidgetMode.Recenter && _root != null)
        {
            // Share the menu's fixed world anchor instead of following the head.
            // Keep the whole button below its lower edge at every menu size.
            _recenterWidgetRoot.transform.SetParent(_root.transform, false);
            _recenterWidgetRoot.transform.localPosition = new Vector3(0f,
                -NativeCanvasSize.y * .5f - RecenterWidgetMenuGap - RecenterWidgetCanvasSize.y * RecenterWidgetMenuScale * .5f, 0f);
            // Preserve the former button's readable angular size at the default menu distance.
            _recenterWidgetRoot.transform.localScale = Vector3.one * RecenterWidgetMenuScale;
        }
        else
        {
            // Keep the stock-menu recovery control accessible when the native menu is disabled.
            _recenterWidgetRoot.transform.SetParent(APIBus.CockpitHudReference.transform, false);
            _recenterWidgetRoot.transform.localPosition = new Vector3(0f, RecenterWidgetVerticalOffsetMeters, RecenterWidgetDistanceMeters);
            _recenterWidgetRoot.transform.localScale = Vector3.one * RecenterWidgetCanvasScale;
        }
        _recenterWidgetRoot.transform.localRotation = Quaternion.identity;

        if (_recenterWidgetCanvas != null)
        {
            _recenterWidgetCanvas.worldCamera = APIBus.CockpitHudCamera;
            _recenterWidgetCanvas.planeDistance = _utilityWidgetMode == UtilityWidgetMode.Recenter && _canvas != null
                ? _canvas.planeDistance : RecenterWidgetDistanceMeters;
        }
    }

    private void SetUtilityWidgetMode(UtilityWidgetMode mode)
    {
        var modeChanged = _utilityWidgetMode != mode;
        _utilityWidgetMode = mode;

        if (_recenterWidgetRoot == null)
            return;

        var visible = mode != UtilityWidgetMode.Hidden;
        if (_recenterWidgetRoot.activeSelf != visible)
        {
            _recenterWidgetRoot.SetActive(visible);
        }

        if (!visible)
            return;

        UpdateRecenterWidgetPlacement();
        UpdateRecenterButtonText();

        if (modeChanged && _recenterWidgetButton != null)
        {
            var color = mode == UtilityWidgetMode.EnableNativeUi
                ? new Color(0.12f, 0.34f, 0.20f, 0.96f)
                : new Color(0.18f, 0.23f, 0.26f, 0.96f);
            NativeButtonFeedback.SetNormalColor(_recenterWidgetButton, color);
        }
    }

    private void OnUtilityWidgetClicked()
    {
        if (_utilityWidgetMode == UtilityWidgetMode.EnableNativeUi)
        {
            EnableNativeMenuUiFromStock();
            return;
        }

        RecenterMenu();
    }

    private void EnableNativeMenuUiFromStock()
    {
        var config = ModConfiguration.Instance;
        config.EnableNativeMenuUi.Value = true;
        config.Config.Save();
        _menuAnchorInitialized = false;
        InvalidateMenuCaches();
        SetNativeMenuRequestFromCurrentStockMenu();
        SetUtilityWidgetMode(UtilityWidgetMode.Hidden);
        Debug.Log("[NOVR] Native VR UI enabled from stock menu fallback button.");
    }

    private void SetNativeMenuRequestFromCurrentStockMenu()
    {
        _singlePlayerMissionPickerRequested = false;
        _multiplayerRequested = false;
        _settingsRequested = false;
        _workshopRequested = false;
        _vrUiSettingsOpen = false;

        if (IsMissionPickerAvailable())
        {
            _singlePlayerMissionPickerRequested = true;
            _singlePlayerMissionPickerRequestTime = Time.unscaledTime;
        }
        else if (IsMultiplayerMenuAvailable())
        {
            _multiplayerRequested = true;
            _multiplayerRequestTime = Time.unscaledTime;
        }
        else if (IsSettingsMenuAvailable())
        {
            _settingsRequested = true;
            _settingsRequestTime = Time.unscaledTime;
        }
        else if (IsWorkshopMenuAvailable())
        {
            _workshopRequested = true;
            _workshopRequestTime = Time.unscaledTime;
        }
    }

    private bool ShouldShowStockNativeUiToggle()
    {
        if (_mainCanvas == null || !_mainCanvas.activeInHierarchy || IsControlMapperOpen())
        {
            return false;
        }

        return _actions.IsTopLevelMainMenuAvailable ||
               IsMissionPickerAvailable() ||
               IsMultiplayerMenuAvailable() ||
               IsSettingsMenuAvailable() ||
               IsWorkshopMenuAvailable();
    }

    private static Button CreateRecenterButton(
        string label,
        RectTransform parent,
        Vector2 anchoredPosition,
        Vector2 size,
        Color color,
        UnityEngine.Events.UnityAction onClick,
        int fontSize)
    {
        var rectTransform = CreateImage(label, parent, color, anchoredPosition, size);
        var button = rectTransform.gameObject.AddComponent<Button>();
        button.targetGraphic = rectTransform.GetComponent<Image>();
        button.onClick.AddListener(onClick);
        NativeButtonFeedback.Configure(button, color);
        CreateText($"{label} Text", rectTransform, label, Vector2.zero, size, fontSize, TextAnchor.MiddleCenter, Color.white);
        return button;
    }

    private static RectTransform CreateImage(string name, RectTransform parent, Color color, Vector2 anchoredPosition, Vector2 size)
    {
        var gameObject = new GameObject(name);
        gameObject.transform.SetParent(parent, false);
        LayerHelper.SetLayerRecursive(gameObject.transform, LayerHelper.GetVrUiLayer());

        var rectTransform = gameObject.AddComponent<RectTransform>();
        rectTransform.sizeDelta = size;
        rectTransform.anchoredPosition = anchoredPosition;

        var image = gameObject.AddComponent<Image>();
        image.color = color;
        return rectTransform;
    }

    private static Text CreateText(string name, RectTransform parent, string text, Vector2 anchoredPosition, Vector2 size, int fontSize, TextAnchor alignment, Color color)
    {
        var gameObject = new GameObject(name);
        gameObject.transform.SetParent(parent, false);
        LayerHelper.SetLayerRecursive(gameObject.transform, LayerHelper.GetVrUiLayer());

        var rectTransform = gameObject.AddComponent<RectTransform>();
        rectTransform.sizeDelta = size;
        rectTransform.anchoredPosition = anchoredPosition;

        var textComponent = gameObject.AddComponent<Text>();
        textComponent.text = text;
        textComponent.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textComponent.fontSize = fontSize;
        textComponent.alignment = alignment;
        textComponent.color = color;
        textComponent.horizontalOverflow = HorizontalWrapMode.Wrap;
        textComponent.verticalOverflow = VerticalWrapMode.Truncate;
        textComponent.raycastTarget = false;
        return textComponent;
    }

    private void ScanForMainMenuCanvas()
    {
        var mainCanvas = _mainCanvasDiscovery.Find(Time.unscaledTime);
        if (mainCanvas == null)
            mainCanvas = null;
        if (ReferenceEquals(mainCanvas, _mainCanvas))
            return;

        RestoreOriginalMainCanvas();
        ClearMenuCaches();
        _mainCanvas = mainCanvas;
        _actions.SetOriginalMainCanvas(_mainCanvas);
        _mainMenuShell?.SetOriginalMainCanvas(_mainCanvas);
    }

    private void ClearMenuCaches()
    {
        _missionPickers.Clear();
        _lobbyLists.Clear();
        _settingsMenus.Clear();
        _workshopMenus.Clear();
        _canvasScanBuffer.Clear();
        InvalidateMenuCaches();
    }

    private void InvalidateMenuCaches()
    {
        _nextMissionPickerRefreshTime = 0f;
        _nextLobbyListRefreshTime = 0f;
        _nextSettingsMenuRefreshTime = 0f;
        _nextWorkshopMenuRefreshTime = 0f;
        _nextCanvasSuppressRefreshTime = 0f;
    }

    private bool IsMenuComponentAvailable<T>(List<T> cache, ref float nextRefreshTime) where T : Component
    {
        if (_mainCanvas == null)
        {
            cache.Clear();
            return false;
        }

        var hasDead = false;
        for (var index = 0; index < cache.Count; index++)
        {
            var component = cache[index];
            if (component == null)
            {
                hasDead = true;
                continue;
            }
            if (component.gameObject.activeInHierarchy)
            {
                return true;
            }
        }

        if (hasDead || Time.unscaledTime >= nextRefreshTime)
        {
            nextRefreshTime = Time.unscaledTime + MenuDiscoveryRefreshSeconds;
            _mainCanvas.GetComponentsInChildren(true, cache);
            for (var index = 0; index < cache.Count; index++)
            {
                if (cache[index] != null && cache[index].gameObject.activeInHierarchy)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool IsMissionPickerAvailable() => IsMenuComponentAvailable(_missionPickers, ref _nextMissionPickerRefreshTime);

    private bool IsMultiplayerMenuAvailable() => IsMenuComponentAvailable(_lobbyLists, ref _nextLobbyListRefreshTime);

    private bool IsSettingsMenuAvailable() => IsMenuComponentAvailable(_settingsMenus, ref _nextSettingsMenuRefreshTime);

    private bool IsWorkshopMenuAvailable() => IsMenuComponentAvailable(_workshopMenus, ref _nextWorkshopMenuRefreshTime);

    private static bool IsControlMapperOpen()
    {
        return GameManager.controlMapper != null && GameManager.controlMapper.isOpen;
    }

    private void OnNativeActionInvoked(NativeGameAction action)
    {
        InvalidateMenuCaches();
        _vrUiSettingsOpen = false;
        _singlePlayerMissionPickerRequested = action == NativeGameAction.SinglePlayer;
        if (_singlePlayerMissionPickerRequested)
        {
            _singlePlayerMissionPickerRequestTime = Time.unscaledTime;
            ActivatePanel(MenuPanel.SinglePlayer);
        }

        _multiplayerRequested = action == NativeGameAction.Multiplayer;
        if (_multiplayerRequested)
        {
            _multiplayerRequestTime = Time.unscaledTime;
            ActivatePanel(MenuPanel.Multiplayer);
        }

        _settingsRequested = action == NativeGameAction.Settings;
        if (_settingsRequested)
        {
            _settingsRequestTime = Time.unscaledTime;
            SuppressOriginalMainCanvas(true);
        }

        _workshopRequested = action == NativeGameAction.Workshop;
        if (_workshopRequested)
        {
            _workshopRequestTime = Time.unscaledTime;
            ActivatePanel(MenuPanel.Workshop);
        }
    }

    private void OpenVrUiSettingsPanel()
    {
        _singlePlayerMissionPickerRequested = false;
        _multiplayerRequested = false;
        _settingsRequested = false;
        _workshopRequested = false;
        _vrUiSettingsOpen = true;

        ActivatePanel(MenuPanel.VrUiSettings);
    }

    private void CloseVrUiSettingsPanel()
    {
        _vrUiSettingsOpen = false;
        ShowPanel(MenuPanel.None);
    }

    private void SuppressOriginalMainCanvas(bool suppress)
    {
        if (!suppress)
        {
            RestoreOriginalMainCanvas();
            return;
        }

        if (_mainCanvas == null)
            return;

        SuppressOriginalCanvases();

        if (_suppressedMainCanvasGroup != null)
            return;

        _mainCanvasHadCanvasGroup = _mainCanvas.TryGetComponent(out _suppressedMainCanvasGroup);
        if (_suppressedMainCanvasGroup == null)
        {
            _suppressedMainCanvasGroup = _mainCanvas.AddComponent<CanvasGroup>();
        }

        _mainCanvasOriginalAlpha = _suppressedMainCanvasGroup.alpha;
        _mainCanvasOriginalInteractable = _suppressedMainCanvasGroup.interactable;
        _mainCanvasOriginalBlocksRaycasts = _suppressedMainCanvasGroup.blocksRaycasts;

        _suppressedMainCanvasGroup.alpha = 0f;
        _suppressedMainCanvasGroup.interactable = false;
        _suppressedMainCanvasGroup.blocksRaycasts = false;
    }

    private void SuppressOriginalCanvases()
    {
        if (_mainCanvas == null)
            return;

        var hasDead = false;
        for (var index = 0; index < _suppressedCanvasStates.Count; index++)
        {
            var canvas = _suppressedCanvasStates[index].Canvas;
            if (canvas == null)
            {
                hasDead = true;
                continue;
            }

            if (canvas.enabled)
            {
                canvas.enabled = false;
            }
        }

        if (_suppressedCanvasStates.Count > 0 && !hasDead && Time.unscaledTime < _nextCanvasSuppressRefreshTime)
            return;

        _nextCanvasSuppressRefreshTime = Time.unscaledTime + MenuDiscoveryRefreshSeconds;
        if (hasDead)
        {
            for (var index = _suppressedCanvasStates.Count - 1; index >= 0; index--)
            {
                if (_suppressedCanvasStates[index].Canvas == null)
                {
                    _suppressedCanvasStates.RemoveAt(index);
                }
            }
        }

        _canvasScanBuffer.Clear();
        _mainCanvas.GetComponentsInChildren(true, _canvasScanBuffer);
        for (var index = 0; index < _canvasScanBuffer.Count; index++)
        {
            var canvas = _canvasScanBuffer[index];
            if (canvas == null)
                continue;

            if (!HasSuppressedCanvasState(canvas))
            {
                _suppressedCanvasStates.Add(new SuppressedCanvasState(canvas, canvas.enabled));
            }

            if (canvas.enabled)
            {
                canvas.enabled = false;
            }
        }
        _canvasScanBuffer.Clear();
    }

    private bool HasSuppressedCanvasState(Canvas canvas)
    {
        for (var index = 0; index < _suppressedCanvasStates.Count; index++)
        {
            if (_suppressedCanvasStates[index].Canvas == canvas)
            {
                return true;
            }
        }

        return false;
    }

    private void RestoreOriginalMainCanvas()
    {
        RestoreOriginalCanvases();

        if (_suppressedMainCanvasGroup == null)
        {
            _suppressedMainCanvasGroup = null;
            return;
        }

        _suppressedMainCanvasGroup.alpha = _mainCanvasOriginalAlpha;
        _suppressedMainCanvasGroup.interactable = _mainCanvasOriginalInteractable;
        _suppressedMainCanvasGroup.blocksRaycasts = _mainCanvasOriginalBlocksRaycasts;

        if (!_mainCanvasHadCanvasGroup)
        {
            Destroy(_suppressedMainCanvasGroup);
        }

        _suppressedMainCanvasGroup = null;
    }

    private void RestoreOriginalCanvases()
    {
        for (var index = 0; index < _suppressedCanvasStates.Count; index++)
        {
            var state = _suppressedCanvasStates[index];
            if (state.Canvas != null)
            {
                state.Canvas.enabled = state.WasEnabled;
            }
        }

        _suppressedCanvasStates.Clear();
        _nextCanvasSuppressRefreshTime = 0f;
    }

    private static float GetNativeMenuScale()
    {
        return Mathf.Clamp(ModConfiguration.Current?.NativeMenuScale.Value ?? DefaultMenuScale, 0.75f, 2.0f);
    }

    private static float GetNativeMenuDistance()
    {
        return Mathf.Clamp(ModConfiguration.Current?.NativeMenuDistance.Value ?? DefaultMenuDistanceMeters, 1.5f, 6.0f);
    }

    private static float GetNativeMenuHeightOffset()
    {
        return Mathf.Clamp(ModConfiguration.Current?.NativeMenuHeightOffset.Value ?? DefaultMenuHeightOffsetMeters, MinimumMenuCenterHeightBelowHeadMeters, 1.0f);
    }

    private static bool IsNativeMenuUiEnabled =>
        ModConfiguration.Current?.EnableNativeMenuUi.Value == true;

    private enum UtilityWidgetMode
    {
        Hidden,
        Recenter,
        EnableNativeUi
    }

    private readonly struct SuppressedCanvasState
    {
        public SuppressedCanvasState(Canvas canvas, bool wasEnabled)
        {
            Canvas = canvas;
            WasEnabled = wasEnabled;
        }

        public Canvas Canvas
        {
            get;
        }
        public bool WasEnabled
        {
            get;
        }
    }
}
