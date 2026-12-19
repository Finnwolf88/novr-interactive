using HarmonyLib;
using NOVR.MotionControls;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NOVR.VrUi.SpecialBehavior;

// Only the game's kill feed is moved. The mission/chat history, rewards,
// ranks, missile list and radar warnings keep their native presentation.
[DefaultExecutionOrder(120)]
internal sealed class CockpitAlerts : MonoBehaviour
{
    private static readonly AccessTools.FieldRef<MessageUI, TextMeshProUGUI> FeedOf =
        AccessTools.FieldRefAccess<MessageUI, TextMeshProUGUI>("killFeedText");
    private static readonly AccessTools.FieldRef<MessageUI, ChatBox> ChatOf =
        AccessTools.FieldRefAccess<MessageUI, ChatBox>("chat");
    private static readonly AccessTools.FieldRef<MessageUI, MessageFeed> MessagesOf =
        AccessTools.FieldRefAccess<MessageUI, MessageFeed>("messageFeed");
    private static readonly AccessTools.FieldRef<MessageUI, Image> BackgroundOf =
        AccessTools.FieldRefAccess<MessageUI, Image>("backgroundImage");
    // The layout editor and feed share one design size. Keep the text inset
    // from the frame while changing its scale independently of the widget.
    private static readonly Vector2 WindowSize = CockpitHudWidgets.Size("feed");
    private static readonly Vector2 TextSize = new(WindowSize.x - 24f, WindowSize.y - 14f);
    private static CockpitAlerts? Instance { get; set; }
    internal static bool InRecovery => Instance?._recovering == true;

    private CockpitNotificationMirror? _feed;
    private Image? _nativeBackground;
    private HudGraphicVisibilityLease? _hideBackground;
    private RectTransform? _feedRoot;
    private Canvas? _feedCanvas;
    private Image? _feedBackplate;
    private bool _hadCockpit, _recovering;
    private FlightHud? _sessionHud;
    private CockpitFeedMode _feedMode;
    private HudWidgetPose _feedPose = HudWidgetProfiles.FactoryDefaults["feed"];
    private CockpitAlertSettings Settings => ModConfiguration.Instance.CockpitAlerts;

    private void Awake() => Instance = this;
    private void OnEnable() => Application.onBeforeRender += Place;

    private void LateUpdate()
    {
        var playing = GameManager.gameState == GameState.SinglePlayer || GameManager.gameState == GameState.Multiplayer;
        var hud = SceneSingleton<FlightHud>.i;
        if (hud == null)
            hud = null;
        if (!playing || !XRSettings.enabled)
        {
            _hadCockpit = false;
            _feedPose = HudWidgetProfiles.FactoryDefaults["feed"];
        }
        // A respawn may tear down the flight canvas before replacing the
        // message source. Never give the old flat feed a frame to flash.
        if (!ReferenceEquals(hud, _sessionHud) && _feedRoot != null)
            ReleaseWidgetParents();
        _sessionHud = hud;
        GameManager.GetLocalAircraft(out var aircraft);
        var lostCockpit = LostCockpit(aircraft);
        var cockpit = !lostCockpit && CameraStateManager.cameraMode == CameraMode.cockpit;
        if (playing && XRSettings.enabled && cockpit)
            _hadCockpit = true;
        _recovering = XRSettings.enabled && playing && _hadCockpit && lostCockpit;

        var cameraState = SceneSingleton<CameraStateManager>.i;
        var spectator = NOUIManager.I != null && APIBus.CockpitHudCamera != null && cameraState != null &&
            CameraStateManager.cameraMode is CameraMode.orbit or CameraMode.free or CameraMode.chase or CameraMode.tv;
        var owned = CockpitFeedPresentation.SuppressNative(XRSettings.enabled, playing, _hadCockpit, spectator);
        if (!owned || NOUIManager.I == null || APIBus.CockpitHudCamera == null)
        {
            ReleaseSource();
            return;
        }

        // MessageUI can change independently of the aircraft. Bind immediately
        // so a new source cannot sit beside the previous scene's feed.
        var messages = SceneSingleton<MessageUI>.i;
        var source = messages != null ? FeedOf(messages) : null;
        if (source == null)
        {
            ReleaseSource();
            return;
        }
        EnsureUi();
        if (!ReferenceEquals(_feed?.Source, source))
        {
            _feed?.Release();
            _feed = new CockpitNotificationMirror(source, _feedRoot!, Vector2.zero, TextSize,
                CockpitTextPresentation.FeedFontSize, true);
        }

        var widget = cockpit && CockpitHudWidgets.CurrentAircraft == aircraft && CockpitHudWidgets.Owns("feed");
        if (widget && CockpitHudWidgets.Instance != null)
            _feedPose = CockpitHudWidgets.Instance.GetCockpitPose("feed");
        var chat = ChatOf(messages!);
        var chatOpen = chat != null && chat.gameObject.activeSelf;
        var unobstructed = APIBus.MainCamera != null && !PlayerSettings.cinematicMode && !DynamicMap.mapMaximized &&
            !CursorManager.GetFlag(CursorFlags.GameMenu) && !chatOpen &&
            !WristMenu.IsOpen && !NativeRadialMenuState.IsBlockingInput && (GameManager.controlMapper == null || !GameManager.controlMapper.isOpen);
        var cockpitReady = widget && cameraState != null && cameraState.followingUnit == aircraft &&
            GameManager.flightControlsEnabled && Time.timeScale > 0;
        _feedMode = CockpitFeedPresentation.Choose(XRSettings.enabled, playing, unobstructed,
            cockpitReady, _hadCockpit, lostCockpit, spectator);
        var external = _feedMode is CockpitFeedMode.Recovery or CockpitFeedMode.Spectator;
        var visible = external ? _feedPose.Visible :
            _feedMode == CockpitFeedMode.Cockpit && CockpitHudWidgets.IsVisible("feed");
        // Only the compact copy is hidden by the per-layout visibility toggle.
        // Keep the native geometry culled across map, menu and chat transitions.
        _feed!.Refresh(visible, Settings.Feed.Value, true, external ? _feedPose.Opacity : 1, true,
            external ? _feedPose.TextScale : CockpitHudWidgets.GetTextScale("feed"));
        // MessageUI keeps the shared chat backing active for kills alone. Cull
        // only its Image, never the parent containing HQ messages and chat.
        // Use the game's feed state because the TMP getter can return stale text.
        SetNativeBackground(BackgroundOf(messages!), !chatOpen && MessagesOf(messages!)?.NoText == true);
        // Keep the native lease alive while empty. The compact canvas can
        // sleep until there is text to draw, including after a source swap.
        if (_feedRoot!.gameObject.activeSelf != _feed.Visible)
            _feedRoot.gameObject.SetActive(_feed.Visible);
        if (_feed.Visible)
        {
            Place();
            if (_feedBackplate!.enabled != external)
                _feedBackplate.enabled = external;
            if (external && _feedBackplate.color.a != _feedPose.Background)
                _feedBackplate.color = new Color(.015f, .025f, .03f, _feedPose.Background);
        }
        CockpitHudWidgets.SetHasContent("feed", !external && _feed.Visible);
    }

    private void SetNativeBackground(Image? image, bool hide)
    {
        if (!ReferenceEquals(image, _nativeBackground))
        {
            _hideBackground?.Release();
            _hideBackground = null;
            _nativeBackground = image;
        }
        if (hide && image != null && image.isActiveAndEnabled)
            (_hideBackground ??= new HudGraphicVisibilityLease(image)).Apply();
        else
            _hideBackground?.Restore();
    }

    internal static bool LostCockpit(Aircraft? aircraft)
    {
        if (aircraft == null || aircraft.disabled || aircraft.HasEjected() || aircraft.cockpit == null || aircraft.cockpit.IsDetached() || aircraft.pilots == null)
            return true;
        foreach (var pilot in aircraft.pilots)
            if (pilot != null && !pilot.dead && !pilot.ejected)
                return false;
        return true;
    }

    private void Place()
    {
        var camera = APIBus.CockpitHudCamera;
        if (_feed?.Visible != true || _feedRoot == null || _feedCanvas == null || camera == null || NOUIManager.I == null)
            return;
        if (_feedMode == CockpitFeedMode.Cockpit && CockpitHudWidgets.TryGetContent("feed", out var content))
        {
            if (_feedRoot.parent != content)
            {
                _feedRoot.SetParent(content, false);
                _feedRoot.anchorMin = _feedRoot.anchorMax = _feedRoot.pivot = new Vector2(.5f, .5f);
                _feedRoot.sizeDelta = WindowSize;
                _feedRoot.localPosition = Vector3.zero;
                _feedRoot.localRotation = Quaternion.identity;
            }
            var fit = Mathf.Min(content.rect.width / WindowSize.x, content.rect.height / WindowSize.y);
            if (_feedRoot.localScale.x != fit)
                _feedRoot.localScale = Vector3.one * fit;
        }
        else if (_feedMode is CockpitFeedMode.Recovery or CockpitFeedMode.Spectator)
        {
            if (_feedRoot.parent != transform)
                _feedRoot.SetParent(transform, false);
            var placement = CockpitFeedPresentation.ViewPlacement(Settings.Scale.Value);
            _feedRoot.SetPositionAndRotation(camera.transform.TransformPoint(new Vector3(placement.x, placement.y, placement.z)), camera.transform.rotation);
            if (_feedRoot.localScale.x != placement.scale)
                _feedRoot.localScale = Vector3.one * placement.scale;
        }
        if (_feedCanvas.worldCamera != camera)
            _feedCanvas.worldCamera = camera;
    }

    // The feed outlives a layout change or crash. Keep its native source
    // suppressed while LateUpdate selects the new cockpit or recovery parent.
    internal static void ReleaseWidgetParents()
    {
        var self = Instance;
        if (self == null || self._feedRoot == null)
            return;
        self._feedRoot.SetParent(self.transform, false);
        self._feedRoot.gameObject.SetActive(false);
        self._feedMode = CockpitFeedMode.Native;
    }

    private void EnsureUi()
    {
        if (_feedRoot != null)
            return;
        // A destroyed slot can also take its children with it. Rebind even
        // when the message source survived that layout change.
        _feed?.Release();
        _feed = null;
        var window = new GameObject("NOVR kill feed", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        _feedRoot = (RectTransform)window.transform;
        _feedRoot.SetParent(transform, false);
        _feedRoot.sizeDelta = WindowSize;
        _feedCanvas = window.GetComponent<Canvas>();
        _feedCanvas.renderMode = RenderMode.WorldSpace;
        var group = window.GetComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        var background = new GameObject("Spectator backing", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(_feedRoot, false);
        ((RectTransform)background.transform).sizeDelta = WindowSize;
        _feedBackplate = background.GetComponent<Image>();
        _feedBackplate.color = new Color(.015f, .025f, .03f, 0);
        _feedBackplate.raycastTarget = false;
        LayerHelper.SetLayerRecursive(_feedRoot, LayerHelper.GetVrUiLayer());
    }

    private void ReleaseSource()
    {
        _feedMode = CockpitFeedMode.Native;
        SetNativeBackground(null, false);
        _feed?.Release();
        _feed = null;
        if (_feedRoot != null)
            _feedRoot.gameObject.SetActive(false);
        CockpitHudWidgets.SetHasContent("feed", false);
    }
    private void OnDisable()
    {
        Application.onBeforeRender -= Place;
        _hadCockpit = _recovering = false;
        _sessionHud = null;
        ReleaseSource();
    }
    private void OnDestroy()
    {
        ReleaseSource();
        if (_feedRoot != null)
            Destroy(_feedRoot.gameObject);
        if (Instance == this)
            Instance = null;
    }
}
