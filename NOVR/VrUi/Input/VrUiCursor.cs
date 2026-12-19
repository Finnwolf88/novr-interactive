using System.Collections.Generic;
using NOVR.MotionControls;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;

namespace NOVR.VrUi;

[DefaultExecutionOrder(-1000)]
public class VrUiCursor : NOVRBehaviour
{
    public static VrUiCursor? Instance
    {
        get; private set;
    }
    public static VrUiCursor? I => Instance;

    public bool IsActive => _cursor != null && _cursor.activeSelf;
    public bool IsControllerPointer
    {
        get; private set;
    }
    public bool PrimaryHeld
    {
        get; private set;
    }
    public bool PrimaryPressed
    {
        get; private set;
    }
    public Vector2 Scroll
    {
        get; private set;
    }
    internal bool ControllerOverMap => IsControllerPointer && _controllerPointer.OverMap;
    internal bool ControllerTriggerCapture => IsControllerPointer && _controllerPointer.TriggerCapture;
    internal bool ControllerOverSelectable => IsControllerPointer && _controllerPointer.OverSelectable;
    private readonly ControllerUiPointer _controllerPointer = new();
    private readonly ControllerButtonGate _mouseClick = new();
    private readonly ControllerButtonGate _mouseRight = new(), _mouseMiddle = new();
    private readonly UiPointerOwnership _pointerOwnership = new();
    private readonly List<RaycastResult> _mouseRaycastResults = new();
    private EventSystem? _mouseRaycastSystem;
    private PointerEventData? _mouseRaycastData;
    private LineRenderer? _laser;
    private Material? _laserMaterial;
    private readonly VirtualMouseBindingOwnership _uiBindings = new();
    private Native.NativeVrUiRoot? _nativeMenu;
    private string? _reportedPointerState;
    private float _nextPointerReport;
    // Map icon click handlers query the position during dispatch, before the
    // rendered cursor has moved to this frame's laser hit.
    public Vector3 CursorPosition => IsControllerPointer ? _controllerPointer.HitPosition :
        _cursor != null ? _cursor.transform.position : Vector3.zero;

    protected override void Awake()
    {
        base.Awake();
        Instance = this;
    }

    private void OnDestroy()
    {
        _uiBindings.Release();
        _controllerPointer.Cancel();
        if (_cursor != null)
            Destroy(_cursor);
        if (_laser != null)
            Destroy(_laser.gameObject);
        if (_laserMaterial != null)
            Destroy(_laserMaterial);
        if (_texture != null)
            Destroy(_texture);
        if (Instance == this)
        {
            Instance = null;
        }
        DisposeVirtualMouse();
    }

    private Texture2D? _texture;
    private const float MaxYawDegrees = 65f;
    private const float MaxPitchDegrees = 45f;
    private const float DefaultProjectionDistance = 5;
    private const float CursorCanvasScale = 0.001f;
    private const int CursorTextureSize = 64;
    private const float CursorRingRadius = 12f;
    private const float CursorRingThickness = 4f;
    private const float CursorIdlePulseScale = 0.035f;
    private const float CursorIdlePulseSpeed = 5.5f;
    private const float CursorHoverScale = 1.18f;
    private const float CursorPressedScale = 0.84f;
    private const float CursorClickPulseScale = 0.22f;
    private const float CursorClickPulseDuration = 0.18f;
    private const float CursorAnimationLerpSpeed = 24f;
    private static readonly Color CursorNormalColor = new Color32(100, 200, 100, 255);
    private static readonly Color CursorHoverColor = new Color32(155, 255, 175, 255);
    private static readonly Color CursorPressedColor = new Color32(255, 224, 92, 255);
    private GameObject? _cursor;
    private RectTransform? _cursorRectTransform;
    private Canvas? _cursorCanvas;
    private RawImage? _cursorImage;
    private bool _cursorOverInteractive;
    private float _lastCursorClickTime = -100f;
    private bool _hasProjectionReferenceOverride;
    private Quaternion _projectionReferenceRotation = Quaternion.identity;

    private bool _reportedMissingUiModule;
    private Mouse? _virtualMouse;
    private Mouse? _realMouse;


    private int ScreenWidth => Screen.width;
    private int ScreenHeight => Screen.height;
    // The mod's own VR menus (main menu, mission select, lobby and the rest).
    internal bool NativeMenuVisible => _nativeMenu?.IsVisible == true;
    // The hand whose laser drives the menus; the other hand is free.
    internal bool PointerHandLeft => _controllerPointer.LeftHand;
    public Camera? UiCamera
    {
        get
        {
            return APIBus.CockpitHudCamera;
        }
    }


    public Vector2 GetScreenPoint()
    {
        var camera = UiCamera;
        if (_cursor != null && camera != null)
        {
            Vector3 viewportPoint = camera.WorldToViewportPoint(CursorPosition, Camera.MonoOrStereoscopicEye.Mono);
            float screenX = Mathf.Clamp(viewportPoint.x * Screen.width, 0f, Screen.width);
            float screenY = Mathf.Clamp(viewportPoint.y * Screen.height, 0f, Screen.height);
            return new Vector2(screenX, screenY);
        }
        return Vector2.zero;
    }

    public void SetProjectionReferenceRotation(Quaternion referenceRotation)
    {
        _projectionReferenceRotation = referenceRotation;
        _hasProjectionReferenceOverride = true;
    }

    public void ClearProjectionReferenceRotation()
    {
        _hasProjectionReferenceOverride = false;
    }


    private void Start()
    {
        _texture = CreateCursorTexture();
    }

    private void Update()
    {
        // Release the previous scene's actions even while the pointer is hidden.
        var currentModule = EventSystem.current?.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        if (!_uiBindings.Matches(currentModule))
        {
            if (_uiBindings.IsAcquired)
            {
                // A new input module/action must not interpret an old held
                // desktop button as a new press in the replacement scene.
                _mouseClick.Reset();
                _mouseRight.Reset();
                _mouseMiddle.Reset();
                _pointerOwnership.Reset();
                if (_virtualMouse != null)
                    InputState.Change(_virtualMouse, new MouseState { position = new Vector2(-10000, -10000) });
            }
            _uiBindings.Release();
        }
        var camera = UiCamera;
        // A normal desktop launch keeps the native mouse actions. During VR,
        // desktop focus and XR focus are independent: removing the headset must
        // not prevent a focused game window from accepting mouse input.
        if (!XRSettings.enabled || !OpenXRUtility.IsSessionFocused && !Application.isFocused)
        {
            ReportPointerState(!XRSettings.enabled ? "native desktop input" : "hidden: input focus");
            HidePointer();
            if (!XRSettings.enabled)
                DisposeVirtualMouse();
            return;
        }
        if (_nativeMenu == null && transform.parent != null)
            _nativeMenu = transform.parent.GetComponentInChildren<Native.NativeVrUiRoot>(true);
        // The native menu owns its own visibility. A stale desktop cursor flag
        // after a loading-scene transition must not disable its tracked pointer.
        // The game can keep a locked desktop cursor through a map transition.
        // Only bypass that flag for a live full map, never a loading canvas.
        var fullMap = DynamicMap.mapMaximized && CursorManager.GetFlag(CursorFlags.Map) &&
            !CursorManager.GetFlag(CursorFlags.Loading) && SceneSingleton<DynamicMap>.i != null;
        if (camera == null || (!IsRealCursorVisible() && _nativeMenu?.IsVisible != true && !WristMenu.IsOpen && !fullMap))
        {
            ReportPointerState(camera == null ? "hidden: no UI camera" : "hidden: no interactive UI");
            HidePointer();
            return;
        }
        if (_realMouse == null || !_realMouse.added)
        {
            _realMouse = null;
            foreach (var device in InputSystem.devices)
                if (device is Mouse mouse && mouse != _virtualMouse)
                {
                    _realMouse = mouse;
                    break;
                }
        }
        if (_texture == null)
        {
            HidePointer();
            return;
        }
        EnsureCursorCanvas(camera);
        var mouseAvailable = Application.isFocused && _realMouse != null;
        UpdateMouseButton(_mouseClick, mouseAvailable, _realMouse?.leftButton);
        UpdateMouseButton(_mouseRight, mouseAvailable, _realMouse?.rightButton);
        UpdateMouseButton(_mouseMiddle, mouseAvailable, _realMouse?.middleButton);
        var mouseMoved = mouseAvailable && _realMouse!.delta.ReadValue().sqrMagnitude >= 1f;
        var mouseScrolled = mouseAvailable && _realMouse!.scroll.ReadValue().sqrMagnitude > 0f;
        var mouseInput = mouseMoved || mouseScrolled || _mouseClick.Pressed || _mouseRight.Pressed || _mouseMiddle.Pressed;
        var mouseCapture = _mouseClick.Held || _mouseClick.Released || _mouseRight.Held || _mouseRight.Released ||
                           _mouseMiddle.Held || _mouseMiddle.Released;
        var controllerAvailable = _controllerPointer.Prepare(camera, OpenXRUtility.IsSessionFocused,
            _pointerOwnership.Owner == UiPointerOwner.Mouse && mouseCapture);
        var owner = _pointerOwnership.Update(mouseAvailable, mouseInput, mouseCapture,
            controllerAvailable, _controllerPointer.InputPressed, _controllerPointer.Capturing, Time.unscaledTime);
        if (owner == UiPointerOwner.None)
        {
            ReportPointerState("hidden: no available input");
            HidePointer(false);
            return;
        }
        if (_virtualMouse == null)
            _virtualMouse = InputSystem.AddDevice<Mouse>("VirtualMouse");
        // Menus may recreate their EventSystem after a scene transition. Both
        // input owners use this lease; returning real mouse bindings here would
        // send a second click in addition to the projected mouse/controller event.
        if (!_uiBindings.Matches(currentModule))
            RestrictUIModuleToVirtualMouse();
        IsControllerPointer = owner == UiPointerOwner.Controller;
        if (IsControllerPointer)
        {
            _controllerPointer.Dispatch(camera);
            // A mouse press rejected during controller capture is consumed,
            // not queued until a later movement transfers ownership.
            _mouseClick.Reset();
            _mouseRight.Reset();
            _mouseMiddle.Reset();
            _cursor!.SetActive(true);
            _cursor.transform.position = _controllerPointer.HitPosition;
            // Keep the marker at the exact surface hit in stereo, facing the
            // viewer even when the controller points across the panel.
            _cursor.transform.rotation = camera.transform.rotation;
            _cursorOverInteractive = _controllerPointer.OverInteractive;
            PrimaryHeld = _controllerPointer.Held;
            PrimaryPressed = _controllerPointer.Pressed;
            Scroll = _controllerPointer.Scroll;
            // The tracked pointer sends UGUI events at its exact surface hit. Keep the
            // separate mouse pointer off-screen to avoid duplicate hover/click events.
            InputState.Change(_virtualMouse, new MouseState { position = new Vector2(-10000, -10000) });
            UpdateLaser(_controllerPointer.Ray.origin, _controllerPointer.HitPosition, camera);
            ReportPointerState("controller pointer active");
        }
        else
        {
            _controllerPointer.Suspend();
            if (_laser != null)
                _laser.enabled = false;
            ReportPointerState(controllerAvailable ? "mouse pointer active" : "mouse pointer active (controller unavailable)");
            UpdateCursorAngles();
            PrimaryHeld = _mouseClick.Held;
            PrimaryPressed = _mouseClick.Pressed;
            Scroll = _realMouse!.scroll.ReadValue();
            ushort buttons = PrimaryHeld ? (ushort)1 : (ushort)0;
            if (_mouseRight.Held)
                buttons |= 2;
            if (_mouseMiddle.Held)
                buttons |= 4;
            InputState.Change(_virtualMouse, new MouseState
            {
                position = GetScreenPoint(),
                delta = _realMouse.delta.ReadValue(),
                scroll = Scroll,
                buttons = buttons
            });
        }
        UpdateCursorAnimation();
    }

    private static void UpdateMouseButton(ControllerButtonGate gate, bool available, UnityEngine.InputSystem.Controls.ButtonControl? button)
    {
        // Unlike a held button on focus/tracking restoration, an actual fresh
        // mouse-down may also be the first frame this menu exists. Accept it.
        if (available && button?.wasPressedThisFrame == true && !gate.Held)
            gate.Update(true, 0f);
        gate.Update(available, button?.isPressed == true ? 1f : 0f);
    }

    private void ReportPointerState(string state)
    {
        if (state == _reportedPointerState || Time.unscaledTime < _nextPointerReport)
            return;
        _reportedPointerState = state;
        _nextPointerReport = Time.unscaledTime + 2f;
        var left = _controllerPointer.LeftHand;
        var hand = InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
        hand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out var tracked);
        hand.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trackingState, out var tracking);
        var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out var headTracked);
        var hasPresence = head.TryGetFeatureValue(UnityEngine.XR.CommonUsages.userPresence, out var present);
        Debug.Log($"[NOVR] UI input: {state}; desktopFocused={Application.isFocused}, xrFocused={OpenXRUtility.IsSessionFocused}, cursor={Cursor.visible}/{Cursor.lockState}, nativeMenu={_nativeMenu?.IsVisible}, pointerEnabled={ModConfiguration.Instance.ControllerBindings.PointerEnabled.Value}, handValid={hand.isValid}, handTracked={tracked}/{tracking}, headTracked={headTracked}, presence={(hasPresence ? present.ToString() : "unreported")}, eventSystem={EventSystem.current != null}.");
        if (IsControllerPointer && _laser != null && _laser.enabled)
            Debug.Log($"[NOVR] UI pointer: hand={(left ? "left" : "right")}, beamLayer={_laser.gameObject.layer}, " +
                $"cameraBound={_cursorCanvas != null && _cursorCanvas.worldCamera != null}, interactive={_controllerPointer.OverInteractive}.");
    }

    private void HidePointer(bool cancelController = true)
    {
        // Update already canceled any unavailable capture. Preserve its edge
        // observation here so an available non-owner can deliberately take over.
        if (cancelController)
            _controllerPointer.Cancel();
        _pointerOwnership.Reset();
        _mouseClick.Reset();
        _mouseRight.Reset();
        _mouseMiddle.Reset();
        IsControllerPointer = PrimaryHeld = PrimaryPressed = false;
        Scroll = Vector2.zero;
        if (_cursor != null)
            _cursor.SetActive(false);
        if (_laser != null)
            _laser.enabled = false;
        if (_virtualMouse != null)
            InputState.Change(_virtualMouse, new MouseState { position = new Vector2(-10000, -10000) });
        _uiBindings.Release();
    }

    private void UpdateLaser(Vector3 start, Vector3 end, Camera camera)
    {
        if (_laser == null)
        {
            var go = new GameObject("NOVR Controller Laser");
            go.transform.SetParent(transform, false);
            go.layer = (int)LayerHelper.GetVrUiLayer();
            _laser = go.AddComponent<LineRenderer>();
            _laser.useWorldSpace = true;
            _laser.positionCount = 2;
            _laser.startWidth = .0016f;
            _laser.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _laser.receiveShadows = false;
            _laserMaterial = CockpitMaterials.Opaque("NOVR menu pointer", CursorHoverColor);
            if (_laserMaterial.HasProperty("_Cull"))
                _laserMaterial.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            _laser.sharedMaterial = _laserMaterial;
        }
        _laser.enabled = true;
        // The old 0.7 mm tip was subpixel at ordinary menu distances. Bound
        // its angular width without moving the hit or the controller origin.
        _laser.endWidth = Mathf.Clamp(Vector3.Distance(camera.transform.position, end) * .0014f, .0016f, .005f);
        _laser.SetPosition(0, start);
        _laser.SetPosition(1, end);
    }

    protected override void OnDisable()
    {
        try
        {
            HidePointer();
        }
        finally
        {
            _uiBindings.Release();
            DisposeVirtualMouse();
            base.OnDisable();
        }
    }

    private void DisposeVirtualMouse()
    {
        if (_virtualMouse == null)
            return;
        try
        {
            // Once native desktop bindings are restored, our offscreen device
            // must no longer match <Mouse> or shadow Mouse.current.
            InputSystem.RemoveDevice(_virtualMouse);
            _virtualMouse = null;
            if (_realMouse != null && _realMouse.added)
                _realMouse.MakeCurrent();
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[{nameof(VrUiCursor)}] Failed to remove VirtualMouse: {ex}");
        }
    }

    private void UpdateCursorAngles()
    {
        var camera = UiCamera;
        if (camera == null)
            return;

        EnsureCursorCanvas(camera);

        if (_cursor == null || _cursorRectTransform == null)
        {
            return;
        }

        if (!_cursor.activeSelf)
        {
            _cursor.SetActive(true);
        }

        var mouse = _realMouse;
        if (mouse == null)
            return;

        var mousePos = mouse.position.ReadValue();
        float cursorPitch = ProjectPitchAngle(mousePos.y);
        float cursorYaw = ProjectYawAngle(mousePos.x);

        Vector3 localDirection = Quaternion.Euler(-cursorPitch, cursorYaw, 0f) * Vector3.forward;
        Quaternion referenceRotation = GetProjectionReferenceRotation();
        Vector3 worldDirection = referenceRotation * localDirection;
        Vector3 viewportSpace = camera.WorldToViewportPoint(camera.transform.position + worldDirection * DefaultProjectionDistance, Camera.MonoOrStereoscopicEye.Mono);
        Vector2 inScreenSpace = new Vector2(viewportSpace.x * Screen.width, viewportSpace.y * Screen.height);
        float cursorDistance = GetDistanceUnderCursor(inScreenSpace, new Ray(camera.transform.position, worldDirection), camera);
        Vector3 pos = camera.transform.position + worldDirection * cursorDistance;
        _cursor.transform.position = pos;
        _cursor.transform.rotation = Quaternion.LookRotation(worldDirection, camera.transform.up);
    }

    private Quaternion GetProjectionReferenceRotation()
    {
        if (_hasProjectionReferenceOverride)
        {
            return _projectionReferenceRotation;
        }

        return transform.parent != null ? transform.parent.rotation : Quaternion.identity;
    }

    private void EnsureCursorCanvas(Camera uiCaptureCamera)
    {
        if (_cursor != null)
        {
            if (_cursorCanvas != null && _cursorCanvas.worldCamera != uiCaptureCamera)
                _cursorCanvas.worldCamera = uiCaptureCamera;
            if (_cursorImage != null)
            {
                _cursorImage.texture = _texture;
            }
            return;
        }

        _cursor = new GameObject("VrUiCursorCanvas");
        _cursor.transform.localScale = Vector3.one * CursorCanvasScale;
        _cursorCanvas = _cursor.AddComponent<Canvas>();
        _cursorCanvas.renderMode = RenderMode.WorldSpace;
        _cursorCanvas.worldCamera = uiCaptureCamera;
        _cursorCanvas.planeDistance = Mathf.Max(uiCaptureCamera.nearClipPlane + 0.01f, 0.11f);
        _cursorCanvas.overrideSorting = true;
        _cursorCanvas.sortingOrder = short.MaxValue;
        _cursorCanvas.pixelPerfect = true;

        _cursorRectTransform = _cursor.GetComponent<RectTransform>();
        _cursorRectTransform.sizeDelta = new Vector2(CursorTextureSize, CursorTextureSize);
        _cursorImage = _cursor.AddComponent<RawImage>();
        _cursorImage.raycastTarget = false;
        _cursorImage.texture = _texture;
        _cursorImage.color = CursorNormalColor;
        LayerHelper.SetLayerRecursive(_cursor.transform, LayerHelper.GetVrUiLayer());
    }


    // The cursor must sit on the surface it points at; at any other depth each eye sees it shifted
    // relative to that surface, even though clicks (resolved along the centre ray) are correct.
    private float GetDistanceUnderCursor(Vector2 screenPos, Ray cursorRay, Camera camera)
    {
        _cursorOverInteractive = false;
        if (TryGetUiDistanceUnderCursor(screenPos, cursorRay, out var uiDistance, out var overInteractive))
        {
            _cursorOverInteractive = overInteractive;
            return uiDistance;
        }

        // The map image is not a raycast target, so empty map areas return no hits.
        if (TryGetMapDistanceUnderCursor(screenPos, cursorRay, camera, out var mapDistance))
        {
            return mapDistance;
        }

        return DefaultProjectionDistance;
    }

    private bool TryGetUiDistanceUnderCursor(Vector2 screenPos, Ray cursorRay, out float distance, out bool overInteractive)
    {
        distance = default;
        overInteractive = false;

        var eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            _mouseRaycastSystem = null;
            _mouseRaycastData = null;
            return false;
        }

        if (_mouseRaycastSystem != eventSystem || _mouseRaycastData == null)
        {
            _mouseRaycastSystem = eventSystem;
            _mouseRaycastData = new PointerEventData(eventSystem);
        }
        _mouseRaycastData.Reset();
        _mouseRaycastData.position = screenPos;

        try
        {
            eventSystem.RaycastAll(_mouseRaycastData, _mouseRaycastResults);
            foreach (var result in _mouseRaycastResults)
            {
                if (result.gameObject == null || result.gameObject == _cursor || result.distance < 0f)
                {
                    continue;
                }

                if (!TryGetPlaneDistance(cursorRay, result.gameObject.transform, out distance))
                {
                    continue;
                }

                overInteractive = ControllerUiPointer.Interactive(result.gameObject);
                return true;
            }
            return false;
        }
        finally
        {
            // Retain capacity, but do not keep the last scene's UI alive.
            _mouseRaycastResults.Clear();
        }
    }

    private static bool TryGetMapDistanceUnderCursor(Vector2 screenPos, Ray cursorRay, Camera camera, out float distance)
    {
        distance = default;
        var map = SceneSingleton<global::DynamicMap>.i;
        if (map == null || map.mapBackground == null || !map.mapBackground.gameObject.activeInHierarchy)
        {
            return false;
        }

        var background = map.mapBackground.rectTransform;
        return RectTransformUtility.RectangleContainsScreenPoint(background, screenPos, camera) &&
               TryGetPlaneDistance(cursorRay, background, out distance);
    }

    private static bool TryGetPlaneDistance(Ray ray, Transform surface, out float distance)
    {
        return new Plane(surface.forward, surface.position).Raycast(ray, out distance) && distance > 0f;
    }

    private void UpdateCursorAnimation()
    {
        if (_cursor == null || _cursorImage == null)
            return;

        if (PrimaryPressed)
        {
            _lastCursorClickTime = Time.unscaledTime;
        }

        var isPressed = PrimaryHeld;
        var idlePulse = Mathf.Sin(Time.unscaledTime * CursorIdlePulseSpeed) * CursorIdlePulseScale;
        var clickProgress = Mathf.Clamp01((Time.unscaledTime - _lastCursorClickTime) / CursorClickPulseDuration);
        var clickPulse = clickProgress < 1f
            ? Mathf.Sin((1f - clickProgress) * Mathf.PI) * CursorClickPulseScale
            : 0f;

        var targetVisualScale = 1f + idlePulse + clickPulse;
        if (_cursorOverInteractive)
        {
            targetVisualScale *= CursorHoverScale;
        }
        if (isPressed)
        {
            targetVisualScale *= CursorPressedScale;
        }

        var targetScale = Vector3.one * (CursorCanvasScale * targetVisualScale);
        _cursor.transform.localScale = Vector3.Lerp(_cursor.transform.localScale, targetScale, Time.unscaledDeltaTime * CursorAnimationLerpSpeed);

        var targetColor = CursorNormalColor;
        if (_cursorOverInteractive)
        {
            targetColor = CursorHoverColor;
        }
        if (isPressed)
        {
            targetColor = CursorPressedColor;
        }

        _cursorImage.color = Color.Lerp(_cursorImage.color, targetColor, Time.unscaledDeltaTime * CursorAnimationLerpSpeed);
    }


    private float ProjectPitchAngle(float y)
    {
        int height = ScreenHeight;
        if (height <= 0)
            throw new System.InvalidOperationException($"[{nameof(VrUiCursor)}] Screen height is invalid ({height}).");
        return Mathf.Lerp(-MaxPitchDegrees, MaxPitchDegrees, y / height);
    }
    private float ProjectYawAngle(float x)
    {
        int width = ScreenWidth;
        if (width <= 0)
            throw new System.InvalidOperationException($"[{nameof(VrUiCursor)}] Screen width is invalid ({width}).");
        return Mathf.Lerp(-MaxYawDegrees, MaxYawDegrees, x / width);
    }
    private static bool IsRealCursorVisible()
    {
        if (!Cursor.visible || Cursor.lockState == CursorLockMode.Locked)
            return false;
        var state = GameManager.gameState;
        if (state != GameState.SinglePlayer && state != GameState.Multiplayer)
            return true;
        // Desktop-only OnGUI overlays (ConfigurationManager F1, RuntimeUnityEditor F12)
        // flip UnityEngine.Cursor.visible without setting any Nuclear Option CursorFlags.
        return CursorManager.GetFlags() != CursorFlags.None ||
               (GameManager.controlMapper != null && GameManager.controlMapper.isOpen);
    }

    private static Texture2D CreateCursorTexture()
    {
        var texture = new Texture2D(CursorTextureSize, CursorTextureSize, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };

        var colors = new Color32[CursorTextureSize * CursorTextureSize];
        var center = new Vector2((CursorTextureSize - 1) * 0.5f, (CursorTextureSize - 1) * 0.5f);
        var innerRadius = CursorRingRadius - CursorRingThickness * 0.5f;
        var outerRadius = CursorRingRadius + CursorRingThickness * 0.5f;
        var transparent = new Color32(0, 0, 0, 0);

        for (var y = 0; y < CursorTextureSize; y++)
        {
            for (var x = 0; x < CursorTextureSize; x++)
            {
                var distanceFromCenter = Vector2.Distance(new Vector2(x, y), center);
                var isRing = distanceFromCenter >= innerRadius && distanceFromCenter <= outerRadius;
                colors[y * CursorTextureSize + x] = isRing ? Color.white : transparent;
            }
        }

        texture.SetPixels32(colors);
        texture.Apply();
        return texture;
    }

    private bool RestrictUIModuleToVirtualMouse()
    {
        try
        {
            if (_virtualMouse == null)
                return false;
            var uiModule = EventSystem.current?.GetComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
            if (uiModule != null)
            {
                _reportedMissingUiModule = false;
                Debug.Log($"[NOVR] Restricting InputSystemUIInputModule actions to VirtualMouse (path: {_virtualMouse.path})");
                return _uiBindings.Acquire(uiModule, _virtualMouse.path);
            }
            else
            {
                if (!_reportedMissingUiModule)
                {
                    Debug.LogWarning("[NOVR] InputSystemUIInputModule not found in scene yet; waiting for it to become available.");
                    _reportedMissingUiModule = true;
                }
                return false;
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[NOVR] Exception while restricting UI actions to VirtualMouse: {ex}");
            return false;
        }
    }

}
