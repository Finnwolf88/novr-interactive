using NOVR.VrUi;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

namespace NOVR.MotionControls;

// NOVR's own look-direction cue (the game's diamond by default) replaces the
// native designator image; its adjusted centre defines the selection ray.
[DefaultExecutionOrder(110)]
internal sealed class TargetAcquisitionCue : MonoBehaviour
{
    private MeshRenderer? _physicalDesignator;
    private bool _wasOff;
    private Image? _native;
    private CanvasGroup? _nativeGroup;
    private bool _ownsNativeGroup;
    private float _originalAlpha;
    private GameObject? _view;
    private Canvas? _canvas;
    private CanvasGroup? _group;
    private GazeRingGraphic? _ring;
    private float _opacity;
    private Aircraft? _reportedAircraft;
    private bool _reportedCue;

    private void LateUpdate()
    {
        if (!XRSettings.enabled || NOUIManager.I == null)
        {
            _reportedAircraft = null;
            ReleaseNative();
            Hide();
            return;
        }
        var hud = SceneSingleton<CombatHUD>.i;
        var native = hud != null ? hud.targetDesignator : null;
        if (native == null)
            native = null;
        if (!ReferenceEquals(native, _native))
        {
            ReleaseNative();
            _native = native;
            if (native != null)
            {
                var existing = native.GetComponent<CanvasGroup>();
                _ownsNativeGroup = existing == null;
                _nativeGroup = existing != null ? existing : native.gameObject.AddComponent<CanvasGroup>();
                _originalAlpha = _nativeGroup.alpha;
            }
        }
        var physical = hud == null ? null : PhysicalCueCandidates.Root(hud);
        if (hud == null || !hud.isActiveAndEnabled || !hud.drawUnitMarkers && physical == null || BootHandler.IsBooting)
        {
            if (hud == null || hud.aircraft == null)
                _reportedAircraft = null;
            Restore();
            Hide();
            return;
        }
        if (_nativeGroup != null)
            _nativeGroup.alpha = 0;
        // The tracked camera defines the cue. The native weapon graphic can
        // be hidden or still at its desktop position during a HUD transition.
        var ready = hud.aircraft != null && !hud.aircraft.disabled &&
            CameraStateManager.cameraMode == CameraMode.cockpit && hud.aircraft.cockpit != null && !hud.aircraft.cockpit.IsDetached() &&
            GameManager.flightControlsEnabled && Time.timeScale > 0 && !WristMenu.IsOpen && !CockpitLayout.Active && !DynamicMap.mapMaximized &&
            !CursorManager.GetFlag(CursorFlags.GameMenu) && (GameManager.controlMapper == null || !GameManager.controlMapper.isOpen) &&
            (SceneSingleton<RadialMenuMain>.i == null || !RadialMenuMain.IsInUse());
        SetPhysicalDesignator(ready && physical != null && physical.HMDCenterController != null
            ? physical.HMDCenterController.TargetDesignator : null);
        var candidate = ready && (physical != null
            ? PhysicalCueCandidates.Find(hud, physical, false, out _) != null
            : TargetCueCandidates.Nearby(hud));
        if (ready && !ReferenceEquals(_reportedAircraft, hud.aircraft))
        {
            _reportedAircraft = hud.aircraft;
            _reportedCue = false;
            Debug.Log($"[NOVR] Look cue ready, mode={ModConfiguration.Instance.TargetCue.Value}, friendly={ModConfiguration.Instance.LookCue.FriendlyUnits.Value}, filters={SceneSingleton<TargetListSelector>.i != null}.");
        }
        var selecting = ready && (ControllerActions.Instance?.TargetSelecting == true || GameManager.playerInput.GetButton("Select"));
        var show = TargetCueVisibility.Show(ModConfiguration.Instance.TargetCue.Value, ready, candidate, selecting);
        var desired = show ? candidate || selecting ? 1f : .8f : 0;
        _opacity = Mathf.MoveTowards(_opacity, desired, Time.unscaledDeltaTime * 6);
        if (!ready || _opacity <= .001f)
        {
            Hide();
            return;
        }
        var camera = APIBus.CockpitHudCamera;
        if (camera == null)
        {
            Hide();
            return;
        }
        EnsureView(camera);
        if (_canvas!.worldCamera != camera)
            _canvas.worldCamera = camera;
        if (_group!.alpha != _opacity)
            _group.alpha = _opacity;
        // Refresh before activation too. While the cue was hidden the user
        // could have moved the selection ray or changed the HUD theme.
        _ring!.RefreshAppearance();
        GazeCueRay.PlaceCanvas(_view!.transform, camera.transform, physical?.CollimationDistance ?? VrUi.HarmonyPatches.VrHudProjection.HudDistance);
        if (!_view.activeSelf)
            _view.SetActive(true);
        if (!_reportedCue && candidate)
        {
            _reportedCue = true;
            Debug.Log($"[NOVR] Look cue acquired an eligible contact, layer={_view.layer}, camera={camera.name}, far={camera.farClipPlane}.");
        }
    }
    private void EnsureView(Camera camera)
    {
        if (_view != null)
            return;
        _view = new GameObject("NOVR contextual target cue", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
        _canvas = _view.GetComponent<Canvas>();
        _canvas.renderMode = RenderMode.WorldSpace;
        _canvas.worldCamera = camera;
        _canvas.overrideSorting = true;
        _canvas.sortingOrder = 180;
        _group = _view.GetComponent<CanvasGroup>();
        _group.blocksRaycasts = false;
        _ring = GazeRingGraphic.Create(_view.transform);
        LayerHelper.SetLayerRecursive(_view.transform, LayerHelper.GetVrUiLayer());
    }
    // Preserve the weapon state's own enabled flag. Only its aim diamond is
    // replaced. The reticle, seeker, lead indicators and gauges stay native.
    private void SetPhysicalDesignator(MeshRenderer? renderer)
    {
        if (ReferenceEquals(renderer, _physicalDesignator))
            return;
        if (_physicalDesignator != null)
            _physicalDesignator.forceRenderingOff = _wasOff;
        _physicalDesignator = renderer;
        if (renderer == null)
            return;
        _wasOff = renderer.forceRenderingOff;
        renderer.forceRenderingOff = true;
    }
    private void Restore()
    {
        SetPhysicalDesignator(null);
        if (_nativeGroup != null)
            _nativeGroup.alpha = _originalAlpha;
    }
    private void ReleaseNative()
    {
        Restore();
        if (_ownsNativeGroup && _nativeGroup != null)
            Destroy(_nativeGroup);
        _ownsNativeGroup = false;
        _nativeGroup = null;
        _native = null;
    }
    private void Hide()
    {
        _opacity = 0;
        if (_view != null && _view.activeSelf)
            _view.SetActive(false);
    }
    private void OnDisable()
    {
        _reportedAircraft = null;
        ReleaseNative();
        Hide();
    }
    private void OnDestroy()
    {
        OnDisable();
        if (_view != null)
            Destroy(_view);
    }
}
