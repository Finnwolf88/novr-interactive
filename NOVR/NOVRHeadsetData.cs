using System;
using UnityEngine;
using UnityEngine.XR;

namespace NOVR;

[DefaultExecutionOrder(-100)]
public class NOVRHeadsetData : NOVRBehaviour
{
    private static Func<XRNode, Quaternion>? _trackingRotation;
    private static Func<XRNode, Vector3>? _trackingPosition;
    internal static bool HasFullPose { get; private set; }
    private static bool _seatOriginSet;
    private static (CalibrationAxes axes, bool preserve)? _pendingTranslation, _pendingRotation;

    // A runtime can keep publishing an orientation when its positional fix
    // is gone. Never replace the last usable pose or calibrate against zero.
    private static bool TryPose(out Vector3 position, out Quaternion rotation)
    {
        position = default;
        rotation = Quaternion.identity;
        if (!XRSettings.enabled || _trackingRotation == null || _trackingPosition == null)
            return false;
        var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        const InputTrackingState required = InputTrackingState.Position | InputTrackingState.Rotation;
        if (!head.isValid || !head.TryGetFeatureValue(CommonUsages.isTracked, out var tracked) || !tracked ||
            !head.TryGetFeatureValue(CommonUsages.trackingState, out var flags) || (flags & required) != required)
            return false;
        position = _trackingPosition(XRNode.CenterEye);
        rotation = _trackingRotation(XRNode.CenterEye);
        var length = rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w;
        return length is > .5f and < 1.5f && position.sqrMagnitude < float.MaxValue;
    }
    public static Vector3 TranslationAnchor
    {
        get; private set;
    }
    public static Vector3 Translation
    {
        get; private set;
    }
    public static Vector3 TranslationCalibrationOffset
    {
        get; private set;
    }
    public static Vector3 TranslationError => Quaternion.Inverse(RotationCalibrationOffset) * (Translation - TranslationAnchor) - TranslationCalibrationOffset;

    public static Quaternion Rotation
    {
        get; private set;
    } = Quaternion.identity;
    public static Quaternion RotationCalibrationOffset { get; private set; } = Quaternion.identity;
    public static Quaternion RotationError => Quaternion.Inverse(RotationCalibrationOffset) * Rotation;

    // One rigid tracking-space transform for the head, grip and aim poses.
    // Previously only orientations were rotated on recenter, leaving controller
    // positions in the old room axes and moving their markers away from the hands.
    internal static Vector3 MapTrackingPosition(Vector3 position) =>
        TranslationAnchor + RotationCalibrationOffset * (TranslationCalibrationOffset + position);

    public static void SetAnchor(Vector3 anchor)
    {
        TranslationAnchor = anchor;
    }

    // Snap turn: yaw the whole mapped tracking space about a point in it,
    // normally the head. Rotation and anchor change together, so that point
    // stays where it is and the head, grips and aim poses turn around it.
    internal static void TurnAbout(Vector3 pivot, float yawDegrees)
    {
        var turn = Quaternion.Euler(0f, yawDegrees, 0f);
        RotationCalibrationOffset = turn * RotationCalibrationOffset;
        TranslationAnchor = pivot + turn * (TranslationAnchor - pivot);
    }

    // Hands back a rotation that was changed by TurnAbout.
    internal static void RestoreRotation(Quaternion rotation) => RotationCalibrationOffset = rotation;

    // Note: despite the historical parameter name, overrideExistingInNonCalibratedAxes == true
    // preserves existing offsets on non-calibrated axes while false clears them to 0.
    // Keep this behavior for public API and existing caller/test compatibility.
    public static void CalibrateTranslation(CalibrationAxes calibrationAxes = CalibrationAxes.All, bool overrideExistingInNonCalibratedAxes = false)
    {
        if (_trackingPosition == null)
            return;
        _pendingTranslation = (calibrationAxes, overrideExistingInNonCalibratedAxes);
        UpdateTransform();
    }

    private static void ApplyTranslation(Vector3 position, CalibrationAxes calibrationAxes, bool preserveNonCalibrated)
    {
        Vector3 currentError = -position;
        TranslationCalibrationOffset = new Vector3(
            (calibrationAxes & CalibrationAxes.X) != 0 ? currentError.x : preserveNonCalibrated ? TranslationCalibrationOffset.x : 0,
            (calibrationAxes & CalibrationAxes.Y) != 0 ? currentError.y : preserveNonCalibrated ? TranslationCalibrationOffset.y : 0,
            (calibrationAxes & CalibrationAxes.Z) != 0 ? currentError.z : preserveNonCalibrated ? TranslationCalibrationOffset.z : 0
        );
    }

    // Note: despite the historical parameter name, overrideExistingInNonCalibratedAxes == true
    // preserves existing offsets on non-calibrated axes while false clears them to 0.
    public static void CalibrateRotation(CalibrationAxes calibrationAxes = CalibrationAxes.Yaw, bool overrideExistingInNonCalibratedAxes = false)
    {
        if (_trackingRotation == null)
            return;
        _pendingRotation = (calibrationAxes, overrideExistingInNonCalibratedAxes);
        UpdateTransform();
    }

    internal static void Recenter()
    {
        // A cockpit transition must use one coherent sample for both offsets.
        _pendingTranslation = (CalibrationAxes.All, false);
        _pendingRotation = (CalibrationAxes.Yaw, false);
        UpdateTransform();
    }

    // Acquiring positional tracking and entering aircraft may both fire, even
    // after a momentary occlusion while leaning. Only establish the session
    // origin once. Explicit centering can always replace it.
    internal static void EnsureSeatOrigin()
    {
        if (_seatOriginSet || _pendingTranslation.HasValue) return;
        _pendingTranslation = (CalibrationAxes.All, false);
        UpdateTransform();
    }

    private static void ApplyRotation(Quaternion currentRotation, CalibrationAxes calibrationAxes, bool overrideExistingInNonCalibratedAxes)
    {
        if (calibrationAxes == CalibrationAxes.None)
        {
            if (!overrideExistingInNonCalibratedAxes)
                RotationCalibrationOffset = Quaternion.identity;
            return;
        }
        if (calibrationAxes == CalibrationAxes.All)
        {
            RotationCalibrationOffset = Quaternion.Inverse(currentRotation);
            return;
        }

        var currentEuler = currentRotation.eulerAngles;
        var hasX = (calibrationAxes & CalibrationAxes.X) != 0;
        var hasY = (calibrationAxes & CalibrationAxes.Y) != 0;
        var hasZ = (calibrationAxes & CalibrationAxes.Z) != 0;

        // Invert the calibrated rotation as a quaternion rather than negating Euler
        // angles, because Unity applies Z-X-Y Euler rotations non-commutatively.
        var calibrated = Quaternion.Euler(
            hasX ? Mathf.DeltaAngle(0f, currentEuler.x) : 0f,
            hasY ? Mathf.DeltaAngle(0f, currentEuler.y) : 0f,
            hasZ ? Mathf.DeltaAngle(0f, currentEuler.z) : 0f
        );
        var inverseCalibrated = Quaternion.Inverse(calibrated);
        if (!overrideExistingInNonCalibratedAxes)
        {
            RotationCalibrationOffset = inverseCalibrated;
            return;
        }

        var existingEuler = RotationCalibrationOffset.eulerAngles;
        var preserved = Quaternion.Euler(
            hasX ? 0f : existingEuler.x,
            hasY ? 0f : existingEuler.y,
            hasZ ? 0f : existingEuler.z
        );
        RotationCalibrationOffset = preserved * inverseCalibrated;
    }

    protected override void Awake()
    {
        base.Awake();
        // Keep the installed game's existing center-eye API and calibration
        // semantics. Typed delegates avoid boxing two pose structs per sample.
#pragma warning disable CS0618
        _trackingRotation = InputTracking.GetLocalRotation;
        _trackingPosition = InputTracking.GetLocalPosition;
#pragma warning restore CS0618
    }

    protected override void OnBeforeRender()
    {
        base.OnBeforeRender();
        UpdateTransform();
    }

    protected override void OnDisable()
    {
        HasFullPose = false;
        _seatOriginSet = false;
        _pendingTranslation = _pendingRotation = null;
        base.OnDisable();
    }

    private void Update()
    {
        UpdateTransform();
    }

    private void LateUpdate()
    {
        UpdateTransform();
    }

    private static void UpdateTransform()
    {
        if (!XRSettings.enabled) _seatOriginSet = false;
        HasFullPose = TryPose(out var position, out var rotation);
        if (!HasFullPose) return;
        if (_pendingTranslation is { } t)
        {
            ApplyTranslation(position, t.axes, t.preserve);
            if (t.axes == CalibrationAxes.All) _seatOriginSet = true;
        }
        if (_pendingRotation is { } r) ApplyRotation(rotation, r.axes, r.preserve);
        _pendingTranslation = _pendingRotation = null;
        Translation = MapTrackingPosition(position);
        Rotation = RotationCalibrationOffset * rotation;
    }
}
