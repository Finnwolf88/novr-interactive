using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi.SpecialBehavior;

[DefaultExecutionOrder(200)]
public class NOVRFlightHudBehavior : UIRenderedCanvasBehavior
{
    private readonly HudCanvasVisibilityLease _recoveryVisibility = new();
    private readonly VrVisorInstruments _visor = new();

    private HudGraphicVisibilityLease? _droneVignette;

    public override void Awake()
    {
        base.Awake();
        // FlightHud enables this 16:9 monitor texture for mechanical pilots.
        // Leave its activation under game control and cull only its image in VR.
        var pixels = transform.Find("PixelVignette")?.GetComponent<Image>();
        if (pixels != null)
            _droneVignette = new HudGraphicVisibilityLease(pixels);
        var hudcenter = FindChildStartingWith(transform, "HUDCenter");
        if (hudcenter != null)
            hudcenter.gameObject.AddComponent(typeof(NoVrHudBehavior));

        var hmdcenter = FindChildStartingWith(transform, "HMDCenter");
        if (hmdcenter != null)
            hmdcenter.gameObject.AddComponent(typeof(NOVRHMDBehavior));

        // CockpitStatusSources borrows the native TopRightPanel as one unit.
        // Keep its authored hierarchy and layout intact until the slot exists.
        if (hudcenter != null)
            MoveLowerLeftPanel(hudcenter);

        var targetDesignator = FindChildStartingWith(transform, "targetDesignator");
        if (targetDesignator != null)
            targetDesignator.gameObject.AddComponent(typeof(NOVRTargetDesignatorBehavior));

        if (!gameObject.TryGetComponent<PitchCompassBehavior>(out _))
        {
            gameObject.AddComponent<PitchCompassBehavior>();
        }

        if (!gameObject.TryGetComponent<TargetingHudStyle>(out _))
            gameObject.AddComponent<TargetingHudStyle>();

        if (!gameObject.TryGetComponent<FocusedFlightHud>(out _))
            gameObject.AddComponent<FocusedFlightHud>();
    }

    protected override void Update()
    {
        base.Update();
        transform.position = new Vector3(0f, 0f, 1000f);
        transform.rotation = Quaternion.identity;
    }

    private void LateUpdate()
    {
        VrHudStartup.Render(transform);
        _visor.Update(transform);
        _recoveryVisibility.Apply(transform, CockpitAlerts.InRecovery);
        if (UnityEngine.XR.XRSettings.enabled)
            _droneVignette?.Apply();
        else
            _droneVignette?.Restore();
    }

    private void OnDisable()
    {
        _droneVignette?.Restore();
        VrHudStartup.Suspend(transform);
        _visor.Release();
        _recoveryVisibility.Restore();
    }

    private void MoveLowerLeftPanel(Transform hudCenter)
    {
        var panel = FindChildStartingWith(transform, "LowerLeftPanel");
        if (panel == null || panel.parent == hudCenter)
            return;

        panel.SetParent(hudCenter, false);
        panel.localPosition = new Vector3(-400f, 80f, 0f);
        panel.localEulerAngles = Vector3.zero;
        panel.localScale = new Vector3(.6f, .6f, .6f);
        var image = panel.GetComponent<Image>();
        if (image != null)
            image.enabled = false;
        HudReadability.Add(panel, true);
    }
}
