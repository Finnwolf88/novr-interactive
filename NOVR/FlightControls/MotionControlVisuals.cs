using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace NOVR.MotionControls;

// Native aircraft handles are reused when separate meshes are available. Runtime
// primitives remain a fallback for aircraft without reusable control geometry.
internal sealed class MotionControlVisuals : IDisposable
{
    private static MotionControlVisuals? _active;
    internal static bool HasFittedHandle(bool stick) => _active != null && _active.Root != null &&
        _active.Root.gameObject.activeInHierarchy && (stick ? _active._nativeStick : _active._nativeThrottle)?.UsesFittedPose == true;
    // The visible flight controls, or null while hidden.
    internal static Transform? ActiveRoot => _active != null && _active.Root != null && _active.Root.gameObject.activeInHierarchy ? _active.Root : null;
    internal static bool HasFittedCollective => _active != null && _active.Root != null &&
        _active.Root.gameObject.activeInHierarchy && _active._nativeThrottle?.UsesCollectivePose == true;
    public Transform Root
    {
        get;
    }
    private readonly Transform _stickBase, _stickPivot, _throttleBase, _throttleHandle;
    private readonly Transform _stickHand, _throttleHand, _rail;
    private readonly Transform _sliderParts, _collectiveParts, _collectiveJoint, _collectiveShaft;
    private ControlHoverOutline? _stickOutline, _throttleOutline, _collectiveOutline;
    private readonly WireframeHandle? _stickWires, _throttleWires;
    private readonly Material _baseMaterial, _idleMaterial, _handMaterial;
    private NativeControlModel? _nativeStick, _nativeThrottle;
    private MirroredControlGeometry? _fallbackStickMirror, _fallbackThrottleMirror;
    private bool? _mirrored;
    private readonly List<Renderer> _fallbackStick = new(), _fallbackThrottle = new();
    private float _lastTravel = -1;
    private bool? _lastCollective;
    private readonly Dictionary<Mesh, Mesh> _shadedMeshes = new();

    public MotionControlVisuals(Transform trackingRoot, bool wireframe)
    {
        Root = Child("NOVR Motion Flight Controls", trackingRoot);
        try
        {
            _baseMaterial = CockpitMaterials.Opaque("NOVR flight control", new Color(0.12f, 0.15f, 0.19f));
            _idleMaterial = CockpitMaterials.Opaque("NOVR flight control", new Color(0.35f, 0.65f, 0.8f));
            _handMaterial = CockpitMaterials.Opaque("NOVR flight control", new Color(0.85f, 0.9f, 1f));

            _stickBase = Child("Stick", Root);
            Shape("Base", PrimitiveType.Cylinder, _stickBase, Vector3.zero, new Vector3(0.12f, 0.015f, 0.12f), _baseMaterial);
            _stickPivot = Child("Pivot", _stickBase);
            Shape("Shaft", PrimitiveType.Cylinder, _stickPivot, new Vector3(0, 0.05f, 0), new Vector3(0.025f, 0.05f, 0.025f), _idleMaterial);
            Shape("Grip", PrimitiveType.Capsule, _stickPivot, new Vector3(0, 0.12f, 0), new Vector3(0.05f, 0.04f, 0.05f), _idleMaterial);
            Shape("Top", PrimitiveType.Sphere, _stickPivot, new Vector3(0, 0.155f, 0), new Vector3(0.025f, 0.012f, 0.025f), _baseMaterial);

            _throttleBase = Child("Throttle", Root);
            _rail = Shape("Rail", PrimitiveType.Cube, _throttleBase, new Vector3(0, -0.05f, 0), new Vector3(0.1f, 0.02f, 0.3f), _baseMaterial).transform;
            _throttleHandle = Child("Handle", _throttleBase);
            _sliderParts = Child("Sliding throttle", _throttleHandle);
            Shape("Post", PrimitiveType.Cube, _sliderParts, new Vector3(0, -0.025f, 0), new Vector3(0.025f, 0.05f, 0.025f), _idleMaterial);
            Shape("Grip", PrimitiveType.Cube, _sliderParts, Vector3.zero, new Vector3(0.1f, 0.045f, 0.05f), _idleMaterial);
            _collectiveParts = Child("Collective grip", _throttleHandle);
            var collectiveGrip = Shape("Grip", PrimitiveType.Capsule, _collectiveParts, Vector3.zero,
                new Vector3(.045f, .055f, .045f), _idleMaterial);
            collectiveGrip.transform.localRotation = Quaternion.Euler(90, 0, 0);
            Shape("Grip head", PrimitiveType.Cube, _collectiveParts, new Vector3(0, .012f, .047f),
                new Vector3(.065f, .035f, .035f), _baseMaterial);
            _collectiveJoint = Shape("Collective hinge", PrimitiveType.Cylinder, _throttleBase, Vector3.zero,
                new Vector3(.065f, .04f, .065f), _baseMaterial).transform;
            _collectiveJoint.localRotation = Quaternion.Euler(0, 0, 90);
            _collectiveShaft = Shape("Collective arm", PrimitiveType.Cylinder, _throttleBase, Vector3.zero,
                new Vector3(.023f, .14f, .023f), _baseMaterial).transform;
            _stickHand = Shape("Stick Hand", PrimitiveType.Sphere, Root, Vector3.zero, Vector3.one * 0.025f, _handMaterial).transform;
            _throttleHand = Shape("Throttle Hand", PrimitiveType.Sphere, Root, Vector3.zero, Vector3.one * 0.025f, _handMaterial).transform;
            // Capture the hulls before mirroring, so the same winding correction
            // applies to both hands without negative-scale render transforms.
            if (wireframe)
            {
                _stickWires = new WireframeHandle();
                _throttleWires = new WireframeHandle();
            }
            else
            {
                _stickOutline = ControlHoverOutline.TryCreate(_stickBase, _stickPivot.GetComponentsInChildren<Renderer>(true));
                _throttleOutline = ControlHoverOutline.TryCreate(_throttleBase, _sliderParts.GetComponentsInChildren<Renderer>(true));
                _collectiveOutline = ControlHoverOutline.TryCreate(_throttleBase, _collectiveParts.GetComponentsInChildren<Renderer>(true));
            }
            _fallbackStickMirror = new MirroredControlGeometry(_stickBase, _stickBase.GetComponentsInChildren<MeshFilter>(true));
            var fallbackGeometry = new List<MeshFilter>();
            foreach (var group in new[] { _rail, _sliderParts, _collectiveParts, _collectiveJoint, _collectiveShaft })
                fallbackGeometry.AddRange(group.GetComponentsInChildren<MeshFilter>(true));
            _fallbackThrottleMirror = new MirroredControlGeometry(_throttleBase, fallbackGeometry);
        }
        catch { Dispose(); throw; }
    }

    internal void UseAircraftModels(Aircraft aircraft)
    {
        _fallbackStick.AddRange(_stickPivot.GetComponentsInChildren<Renderer>(true));
        _fallbackStick.Add(_stickBase.Find("Base").GetComponent<Renderer>());
        foreach (var group in new[] { _rail, _sliderParts, _collectiveParts, _collectiveJoint, _collectiveShaft })
            _fallbackThrottle.AddRange(group.GetComponentsInChildren<Renderer>(true));
        _nativeStick = NativeControlModel.TryCreate(aircraft, true, _stickPivot);
        _nativeThrottle = NativeControlModel.TryCreate(aircraft, false, _throttleHandle);
        if (_nativeStick != null)
            foreach (var renderer in _fallbackStick)
                renderer.enabled = false;
        if (_nativeThrottle != null)
            foreach (var renderer in _fallbackThrottle)
                renderer.enabled = false;
        if (_stickWires != null && APIBus.CockpitHudCamera != null && Root.parent == APIBus.CockpitHudCamera.transform.parent)
            LayerHelper.SetLayerRecursive(Root, LayerHelper.GetVrUiLayer());
        SetMirrored(ModConfiguration.Instance.MotionControls.LeftHanded.Value);
        _active = this;
    }
    internal void SetVisible(bool visible)
    {
        Root.gameObject.SetActive(visible);
        if (!visible)
        {
            _stickOutline?.SetVisible(false);
            _throttleOutline?.SetVisible(false);
            _collectiveOutline?.SetVisible(false);
        }
        _nativeStick?.SetVisible(visible);
        _nativeThrottle?.SetVisible(visible);
    }

    internal Pose TrackingGripPose(bool stick) => stick
        ? GripSocket.TrackingPose(_stickBase, _stickPivot, true)
        : GripSocket.TrackingPose(_throttleBase, _throttleHandle, false);

    private void SetMirrored(bool mirrored)
    {
        if (_mirrored == mirrored)
            return;
        _mirrored = mirrored;
        // Restore the mesh filters before the geometry swaps, then derive
        // the new edges once from the selected left/right handle.
        _stickWires?.Clear();
        _throttleWires?.Clear();
        _fallbackStickMirror?.SetMirrored(mirrored);
        _fallbackThrottleMirror?.SetMirrored(mirrored);
        _nativeStick?.SetMirrored(mirrored);
        _nativeThrottle?.SetMirrored(mirrored);
        _stickWires?.Bind(ref _nativeStick, _fallbackStick, _stickHand.GetComponent<Renderer>());
        _throttleWires?.Bind(ref _nativeThrottle, _fallbackThrottle, _throttleHand.GetComponent<Renderer>());
    }

    public void Update(Vector3 stick, Vector3 throttle, float travel, Quaternion stickRotation,
        Vector3 throttleOffset, bool stickHeld, bool throttleHeld, bool stickNear, bool throttleNear,
        bool stickTracked, Vector3 stickHand, bool throttleTracked, Vector3 throttleHand, bool collective)
    {
        SetMirrored(ModConfiguration.Instance.MotionControls.LeftHanded.Value);
        _stickBase.localPosition = stick - Vector3.up * 0.12f;
        // Swing the complete grip/socket assembly around a point 4 cm farther
        // down the shaft. The neutral grip and saved layout stay in place, and
        // the fitted glove travels with the handle throughout the arc.
        var pivotDrop = Vector3.up * .04f;
        _stickPivot.localPosition = stickRotation * pivotDrop - pivotDrop;
        _stickPivot.localRotation = stickRotation;
        _throttleBase.localPosition = throttle;
        if (_lastTravel != travel || _lastCollective != collective)
        {
            _lastTravel = travel;
            _lastCollective = collective;
            _rail.gameObject.SetActive(!collective);
            _sliderParts.gameObject.SetActive(!collective);
            _collectiveParts.gameObject.SetActive(collective);
            _collectiveJoint.gameObject.SetActive(collective);
            _collectiveShaft.gameObject.SetActive(collective);
            _rail.localScale = new Vector3(0.1f, 0.02f, travel + 0.05f);
        }
        // Render the exact handle location used for acquiring the grip. Native
        // engine instruments and the tactile detent provide throttle feedback.
        _throttleHandle.localPosition = throttleOffset;
        _throttleHandle.localRotation = Quaternion.identity;
        if (collective)
        {
            var length = FlightControlMath.CollectiveArmLength(travel);
            var neutralArm = new Vector3(0, FlightControlMath.CollectiveGripHeight, FlightControlMath.CollectiveNeutralForward(travel));
            var pivot = -neutralArm;
            var arm = _throttleHandle.localPosition - pivot;
            _collectiveJoint.localPosition = pivot;
            _collectiveShaft.localPosition = pivot + arm * .5f;
            _collectiveShaft.localRotation = Quaternion.FromToRotation(Vector3.up, arm);
            _collectiveShaft.localScale = new Vector3(.023f, length * .5f, .023f);
            _throttleHandle.localRotation = Quaternion.FromToRotation(neutralArm, arm);
        }
        var stickState = stickHeld || CockpitLayout.Held(CockpitLayout.Element.Stick) ? 2 : stickNear ? 1 : 0;
        var throttleState = throttleHeld || CockpitLayout.Held(CockpitLayout.Element.Throttle) ? 2 : throttleNear ? 1 : 0;
        _stickWires?.Refresh(stickState);
        _throttleWires?.Refresh(throttleState);
        _nativeStick?.Highlight(stickState);
        _nativeThrottle?.Highlight(throttleState);
        _stickOutline?.SetVisible(_nativeStick == null && stickState == 1);
        _throttleOutline?.SetVisible(_nativeThrottle == null && !collective && throttleState == 1);
        _collectiveOutline?.SetVisible(_nativeThrottle == null && collective && throttleState == 1);
        _stickHand.gameObject.SetActive(stickTracked && !PilotHandVisuals.Visible(ModConfiguration.Instance.MotionControls.LeftHanded.Value));
        _stickHand.localPosition = stickHand;
        _throttleHand.gameObject.SetActive(throttleTracked && !PilotHandVisuals.Visible(!ModConfiguration.Instance.MotionControls.LeftHanded.Value));
        _throttleHand.localPosition = throttleHand;
    }

    private static Transform Child(string name, Transform parent)
    {
        var child = new GameObject(name);
        child.layer = (int)LayerHelper.Layers.Cockpit;
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    private Renderer Shape(string name, PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        var shape = GameObject.CreatePrimitive(type);
        shape.name = name;
        shape.layer = (int)LayerHelper.Layers.Cockpit;
        shape.transform.SetParent(parent, false);
        shape.transform.localPosition = position;
        shape.transform.localScale = scale;
        var collider = shape.GetComponent<Collider>();
        collider.enabled = false;
        Object.Destroy(collider);
        var filter = shape.GetComponent<MeshFilter>();
        var original = filter.sharedMesh;
        if (!_shadedMeshes.TryGetValue(original, out var shaded))
        {
            // Unity primitives share their source meshes with the rest of the game.
            // Shade our own copy and reuse it across matching shapes.
            shaded = Object.Instantiate(original);
            shaded.name = "NOVR shaded " + original.name;
            var normals = shaded.normals;
            var light = new Vector3(-.3f, .6f, -.8f).normalized;
            var colors = new Color[normals.Length];
            for (var i = 0; i < colors.Length; i++)
            {
                var value = .58f + .42f * Mathf.Max(0, Vector3.Dot(normals[i], light));
                colors[i] = new Color(value, value, value, 1);
            }
            shaded.colors = colors;
            _shadedMeshes.Add(original, shaded);
        }
        filter.sharedMesh = shaded;
        var renderer = shape.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return renderer;
    }

    public void Dispose()
    {
        if (_active == this)
            _active = null;
        _stickWires?.Dispose();
        _throttleWires?.Dispose();
        _fallbackStickMirror?.Dispose();
        _fallbackThrottleMirror?.Dispose();
        _stickOutline?.Dispose();
        _throttleOutline?.Dispose();
        _collectiveOutline?.Dispose();
        _nativeStick?.Dispose();
        _nativeThrottle?.Dispose();
        if (Root != null)
            Object.Destroy(Root.gameObject);
        foreach (var mesh in _shadedMeshes.Values)
            Object.Destroy(mesh);
        _shadedMeshes.Clear();
        Object.Destroy(_baseMaterial);
        Object.Destroy(_idleMaterial);
        Object.Destroy(_handMaterial);
    }
}
