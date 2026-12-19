namespace NOVR.VrUi.Native;

// Owns scene discovery, action callbacks and presentation teardown. Panels keep
// their selection during suspension; presentation input must not survive it.
public partial class NativeVrUiRoot
{
    private bool _nativeActionsSubscribed;
    private bool _menuAnchorInitialized, _waitingForTrackedAnchor;

    // A new XR session can have a different tracking origin. Observe shutdown
    // even while a stock dialog owns the UI. Opening the dashboard or briefly
    // losing tracking within a session must leave a settled menu in place.
    private void ObserveMenuSession()
    {
        if (!UnityEngine.XR.XRSettings.enabled)
            _waitingForTrackedAnchor = true;
    }

    private void UpdateMenuAnchor()
    {
        if (!_menuAnchorInitialized)
        {
            // Give a newly created camera one update to adopt its tracked pose.
            CaptureMenuAnchor(false);
            _menuAnchorInitialized = true;
            _waitingForTrackedAnchor = true;
        }
        else if (_waitingForTrackedAnchor && UnityEngine.XR.XRSettings.enabled && MenuPoseReady)
        {
            CaptureMenuAnchor(true);
            _waitingForTrackedAnchor = false;
        }
    }

    private void SuspendNativePresentation(UtilityWidgetMode utilityMode = UtilityWidgetMode.Hidden)
    {
        if (_root != null)
            _root.SetActive(false);
        _recenterPending = false;
        ClearNativeCursorProjectionReference();
        SetUtilityWidgetMode(utilityMode);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        _mainCanvasDiscovery.Enable();
        if (!_nativeActionsSubscribed)
        {
            _actions.ActionInvoked += OnNativeActionInvoked;
            _nativeActionsSubscribed = true;
        }
    }

    protected override void OnDisable()
    {
        ReleaseNativePresentation();
        base.OnDisable();
    }

    private void ReleaseNativePresentation()
    {
        _menuAnchorInitialized = false;
        _mainCanvasDiscovery.Disable();
        if (_nativeActionsSubscribed)
        {
            _actions.ActionInvoked -= OnNativeActionInvoked;
            _nativeActionsSubscribed = false;
        }
        RestoreOriginalMainCanvas();
        _startupSplash?.Dispose();
        NOUIManager.I?.SetStartupPresentation(false);
        SuspendNativePresentation();
    }

    private void OnDestroy()
    {
        ReleaseNativePresentation();
        if (_root != null)
            Destroy(_root);
        if (_recenterWidgetRoot != null)
            Destroy(_recenterWidgetRoot);
    }
}
