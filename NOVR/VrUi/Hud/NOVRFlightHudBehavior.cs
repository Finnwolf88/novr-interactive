using UnityEngine;
using UnityEngine.UI;

namespace NOVR.VrUi.SpecialBehavior;

[DefaultExecutionOrder(200)]
public class NOVRFlightHudBehavior : UIRenderedCanvasBehavior
{
    private readonly HudCanvasVisibilityLease _recoveryVisibility = new();

    public override void Awake()
    {
        base.Awake();
        var hudcenter = FindChildStartingWith(transform, "HUDCenter");
        if (hudcenter != null)
            hudcenter.gameObject.AddComponent(typeof(NoVrHudBehavior));

        var hmdcenter = FindChildStartingWith(transform, "HMDCenter");
        if (hmdcenter != null)
            hmdcenter.gameObject.AddComponent(typeof(NOVRHMDBehavior));

        if (hudcenter != null)
        {
            MoveHmdPanelToHud("TopRightPanel", hudcenter, hmdcenter, new Vector3(330, 290, 0f), new Vector3(0.6f, 0.6f, 0.6f));
            MoveHmdPanelToHud("LowerLeftPanel", hudcenter, null, new Vector3(-400f, 80f, 0f), new Vector3(0.6f, 0.6f, 0.6f));
        }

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

        if (!gameObject.TryGetComponent<Fs20HudPresentation>(out _))
            gameObject.AddComponent<Fs20HudPresentation>();

    }

    protected override void Update()
    {
        base.Update();
        transform.position = new Vector3(0f, 0f, 1000f);
        transform.rotation = Quaternion.identity;
    }

    private void LateUpdate()
    {
        foreach (var placed in _placedPanels)
        {
            if (placed.Panel == null)
                continue;
            if ((placed.Panel.localPosition - placed.Position).sqrMagnitude > 1f || placed.Panel.localScale != placed.Scale)
            {
                if (!_reportedPanelDrift)
                {
                    _reportedPanelDrift = true;
                    Debug.Log("[NOVR] HUD panel '" + placed.Panel.name + "' was moved to " + placed.Panel.localPosition + " scale " + placed.Panel.localScale + "; restoring its VR place.");
                }
                placed.Panel.localPosition = placed.Position;
                placed.Panel.localScale = placed.Scale;
                placed.Panel.localEulerAngles = Vector3.zero;
            }
        }
        _recoveryVisibility.Apply(transform, CockpitAlerts.InRecovery);
    }

    private readonly struct PlacedPanel
    {
        internal readonly Transform Panel;
        internal readonly Vector3 Position, Scale;
        internal PlacedPanel(Transform panel, Vector3 position, Vector3 scale) { Panel = panel; Position = position; Scale = scale; }
    }
    private readonly System.Collections.Generic.List<PlacedPanel> _placedPanels = new();
    private bool _reportedPanelDrift;

    private void PlacePanel(Transform panel, string panelName, Vector3 localPosition, Vector3 localScale)
    {
        if (panel is RectTransform rect)
        {
            // A stretched desktop anchor would size the panel to its parent; centre it instead.
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        }
        panel.localPosition = localPosition;
        panel.localEulerAngles = Vector3.zero;
        panel.localScale = localScale;
        MakePanelInvisible(panel);
        HudReadability.Add(panel, panelName == "LowerLeftPanel");
        if (panelName == "TopRightPanel")
            PositionTopRightPanelChildren(panel);
        _placedPanels.Add(new PlacedPanel(panel, localPosition, localScale));
    }
    private void OnDisable() => _recoveryVisibility.Restore();
    private void OnDestroy() => _recoveryVisibility.Restore();

    private void MoveHmdPanelToHud(string panelName, Transform noVrHudParent, Transform? hmdPlaceholderParent, Vector3 localPosition, Vector3 localScale)
    {
        if (noVrHudParent == null)
            return;

        var panel = FindChildStartingWith(transform, panelName);
        if (panel == null)
            return;
        // Nuclear Option 0.35 already parents these panels to HUDCenter with a desktop
        // layout. Place and scale them for VR all the same, and keep them there.
        if (panel.parent == noVrHudParent)
        {
            PlacePanel(panel, panelName, localPosition, localScale);
            return;
        }

        var originalParent = panel.parent;
        var originalRect = panel as RectTransform;
        var anchorMin = originalRect != null ? originalRect.anchorMin : Vector2.zero;
        var anchorMax = originalRect != null ? originalRect.anchorMax : Vector2.zero;
        var pivot = originalRect != null ? originalRect.pivot : new Vector2(0.5f, 0.5f);
        var anchoredPosition = originalRect != null ? originalRect.anchoredPosition : Vector2.zero;
        var sizeDelta = originalRect != null ? originalRect.sizeDelta : Vector2.zero;
        var originalLocalRotation = panel.localRotation;
        var originalLocalScale = panel.localScale;

        panel.SetParent(noVrHudParent, false);
        panel.localPosition = localPosition;
        panel.localEulerAngles = Vector3.zero;
        panel.localScale = localScale;
        MakePanelInvisible(panel);
        HudReadability.Add(panel, panelName == "LowerLeftPanel");

        if (panelName == "TopRightPanel")
        {
            CreateTopRightPanelPlaceholder(
                hmdPlaceholderParent != null ? hmdPlaceholderParent : originalParent,
                originalRect != null,
                anchorMin,
                anchorMax,
                pivot,
                anchoredPosition,
                sizeDelta,
                originalLocalRotation,
                originalLocalScale);
            PositionTopRightPanelChildren(panel);
        }
    }

    // NOX.Hooks.RWRHud scans HeadMountedDisplay (HMDCenter) direct children for
    // "TopRightPanel" in Start() and reads TRPanel.anchoredPosition / rect in Update().
    private static void CreateTopRightPanelPlaceholder(
        Transform? parent,
        bool hasRectLayout,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPosition,
        Vector2 sizeDelta,
        Quaternion localRotation,
        Vector3 localScale)
    {
        if (parent == null || parent.Find("TopRightPanel") != null)
            return;

        var placeholder = new GameObject("TopRightPanel", typeof(RectTransform));
        placeholder.layer = parent.gameObject.layer;
        var rect = placeholder.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.localRotation = localRotation;
        rect.localScale = localScale;
        if (hasRectLayout)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.sizeDelta = sizeDelta;
            rect.anchoredPosition = anchoredPosition;
        }
        placeholder.SetActive(false);
    }

    private static void MakePanelInvisible(Transform panel)
    {
        var image = panel.GetComponent<Image>();
        if (image != null)
            image.enabled = false;
    }

    private static void MakeChildImageInvisible(Transform parent, string childName)
    {
        var child = FindChildStartingWith(parent, childName);
        if (child == null)
            return;

        var image = child.GetComponent<Image>();
        if (image != null)
            image.enabled = false;
    }


    private static void PositionTopRightPanelChildren(Transform topRightPanel)
    {
        SetChildLocalPosition(topRightPanel, "countermeasuresBackground", new Vector3(-750f, -55f, 0f));
        SetChildLocalPosition(topRightPanel, "weaponPanel", new Vector3(-100f, -55f, 0f));
        SetChildLocalPosition(topRightPanel, "PowerPanel", new Vector3(-350f, -80f, 0f));
        var powerPanel = FindChildStartingWith(topRightPanel, "PowerPanel");
        if (powerPanel == null)
            return;

        MakePanelInvisible(powerPanel);
        MakeChildImageInvisible(powerPanel, "chargeBarBackground");
    }

    private static void SetChildLocalPosition(Transform parent, string childName, Vector3 localPosition)
    {
        var child = FindChildStartingWith(parent, childName);
        if (child == null)
            return;

        child.localPosition = localPosition;
    }
}
