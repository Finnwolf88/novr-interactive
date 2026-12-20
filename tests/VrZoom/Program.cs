using System;
using NOVR.VrCamera;

var checks = 0;
void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
void Near(float actual, float expected, float tolerance, string message) =>
    Check(MathF.Abs(actual - expected) <= tolerance, $"{message} (expected {expected}, got {actual})");

// 1. Native FOV magnification math and edge guards.
Near(VrZoomMath.NativeMagnification(50f, 50f), 1f, 1e-5f, "Equal FOV keeps 1x zoom");
Near(VrZoomMath.NativeMagnification(50f, 65f), 1f, 1e-5f, "Wider target FOV never zooms out below 1x");
Near(VrZoomMath.NativeMagnification(float.NaN, 20f), 1f, 1e-5f, "NaN base FOV falls back cleanly");
Near(VrZoomMath.NativeMagnification(50f, float.NaN), 1f, 1e-5f, "NaN target FOV falls back cleanly");
Near(VrZoomMath.NativeMagnification(50f, 20f), MathF.Tan(25f * MathF.PI / 180f) / MathF.Tan(10f * MathF.PI / 180f), 1e-4f,
    "Cockpit 50 deg -> 20 deg matches tangent ratio (~2.64x)");
Near(VrZoomMath.NativeMagnification(90f, 2f), VrZoomMath.HardMaxZoom, 1e-5f, "Extreme ratios clamp at HardMaxZoom");

// 2. Exponential zoom smoothing and snap-to-1 behavior.
var current = 1f;
for (var i = 0; i < 60; i++)
    current = VrZoomMath.StepZoom(current, 2.5f, 1f / 90f);
Check(current > 2.49f && current <= 2.5f, "StepZoom converges cleanly toward held magnification");
for (var i = 0; i < 120; i++)
    current = VrZoomMath.StepZoom(current, 1f, 1f / 90f);
Near(current, 1f, 0f, "StepZoom snaps cleanly back to exact 1.0f");

static VrZoomMath.Mat4 MakeEyeView(float eyeX, float eyeY, float eyeZ, float yawDeg)
{
    // Rotate camera about +Y by yawDeg, translated to eyePos.
    // View matrix maps world point w -> R^T * (w - eyePos), then negates Z row for Unity -Z camera forward.
    var rad = yawDeg * MathF.PI / 180f;
    var c = MathF.Cos(rad);
    var s = MathF.Sin(rad);
    // Camera axes in world: right = (c, 0, -s), up = (0, 1, 0), forward = (s, 0, c).
    // Row 0 = right, Row 1 = up, Row 2 = -forward.
    float m00 = c, m01 = 0f, m02 = -s;
    float m10 = 0f, m11 = 1f, m12 = 0f;
    float m20 = -s, m21 = 0f, m22 = -c;
    return new VrZoomMath.Mat4
    {
        M00 = m00, M01 = m01, M02 = m02, M03 = -(m00 * eyeX + m01 * eyeY + m02 * eyeZ),
        M10 = m10, M11 = m11, M12 = m12, M13 = -(m10 * eyeX + m11 * eyeY + m12 * eyeZ),
        M20 = m20, M21 = m21, M22 = m22, M23 = -(m20 * eyeX + m21 * eyeY + m22 * eyeZ),
        M30 = 0f, M31 = 0f, M32 = 0f, M33 = 1f
    };
}

static (float ndcX, float ndcY) ProjectWorldPoint(in VrZoomMath.Mat4 view, float m00, float m11, float m02, float m12, float wx, float wy, float wz)
{
    var vx = view.M00 * wx + view.M01 * wy + view.M02 * wz + view.M03;
    var vy = view.M10 * wx + view.M11 * wy + view.M12 * wz + view.M13;
    var vz = view.M20 * wx + view.M21 * wy + view.M22 * wz + view.M23;
    var xc = m00 * vx + m02 * vz;
    var yc = m11 * vy + m12 * vz;
    var wc = -vz;
    return (xc / wc, yc / wc);
}

// 3. Pose extraction roundtrip on translated and canted eyes.
var testView = MakeEyeView(0.12f, 1.5f, -0.35f, -7.5f);
VrZoomMath.ExtractEyeWorldPose(testView, out var ex, out var ey, out var ez, out var efx, out var efy, out var efz);
Near(ex, 0.12f, 1e-5f, "Extracted eye X");
Near(ey, 1.5f, 1e-5f, "Extracted eye Y");
Near(ez, -0.35f, 1e-5f, "Extracted eye Z");
Near(efx, MathF.Sin(-7.5f * MathF.PI / 180f), 1e-5f, "Extracted forward X");
Near(efy, 0f, 1e-5f, "Extracted forward Y");
Near(efz, MathF.Cos(-7.5f * MathF.PI / 180f), 1e-5f, "Extracted forward Z");

// 4. Non-canted asymmetric frustum zoom keeps m02/m12 unchanged.
var flatView = MakeEyeView(-0.032f, 0f, 0f, 0f);
VrZoomMath.ZoomProjection(1.1f, 1.05f, -0.08f, 0.04f, flatView, 0f, 0f, 1f, 2.5f,
    out var fm00, out var fm11, out var fm02, out var fm12);
Near(fm00, 1.1f * 2.5f, 1e-5f, "Non-canted scales m00");
Near(fm11, 1.05f * 2.5f, 1e-5f, "Non-canted scales m11");
Near(fm02, -0.08f, 1e-5f, "Non-canted asymmetric projection preserves m02");
Near(fm12, 0.04f, 1e-5f, "Non-canted asymmetric projection preserves m12");

// 5. Canted lenses (5 deg and 10 deg) + orthostereo IPD disparity invariance.
foreach (var cantDeg in new[] { 0f, 5f, 10f })
{
    var leftView = MakeEyeView(-0.032f, 1.2f, 0f, -cantDeg);
    var rightView = MakeEyeView(0.032f, 1.2f, 0f, cantDeg);
    const float m00 = 1.05f, m11 = 1.02f, m02L = -0.06f, m12L = 0.02f, m02R = 0.06f, m12R = 0.02f;
    var farPoint = (x: 0f, y: 1.2f, z: 1_000_000f);
    var (baseFarLX, baseFarLY) = ProjectWorldPoint(leftView, m00, m11, m02L, m12L, farPoint.x, farPoint.y, farPoint.z);
    var (baseFarRX, baseFarRY) = ProjectWorldPoint(rightView, m00, m11, m02R, m12R, farPoint.x, farPoint.y, farPoint.z);

    var cockpitTarget = (x: 0.01f, y: 1.23f, z: 0.5f);
    var worldTarget = (x: 12f, y: 8.5f, z: 2000f);
    var baseCockpitDisp = ProjectWorldPoint(leftView, m00, m11, m02L, m12L, cockpitTarget.x, cockpitTarget.y, cockpitTarget.z).ndcX
                        - ProjectWorldPoint(rightView, m00, m11, m02R, m12R, cockpitTarget.x, cockpitTarget.y, cockpitTarget.z).ndcX;
    var baseWorldDisp = ProjectWorldPoint(leftView, m00, m11, m02L, m12L, worldTarget.x, worldTarget.y, worldTarget.z).ndcX
                      - ProjectWorldPoint(rightView, m00, m11, m02R, m12R, worldTarget.x, worldTarget.y, worldTarget.z).ndcX;

    foreach (var zoom in new[] { 2.5f, 4.0f })
    {
        VrZoomMath.ScaleEyeViewBaseline(leftView, 0f, 1.2f, 0f, zoom, out var zLeftView);
        VrZoomMath.ScaleEyeViewBaseline(rightView, 0f, 1.2f, 0f, zoom, out var zRightView);
        VrZoomMath.ZoomProjection(m00, m11, m02L, m12L, leftView, 0f, 0f, 1f, zoom, out var lm00, out var lm11, out var lm02, out var lm12);
        VrZoomMath.ZoomProjection(m00, m11, m02R, m12R, rightView, 0f, 0f, 1f, zoom, out var rm00, out var rm11, out var rm02, out var rm12);

        var (zFarLX, zFarLY) = ProjectWorldPoint(zLeftView, lm00, lm11, lm02, lm12, farPoint.x, farPoint.y, farPoint.z);
        var (zFarRX, zFarRY) = ProjectWorldPoint(zRightView, rm00, rm11, rm02, rm12, farPoint.x, farPoint.y, farPoint.z);
        Near(zFarLX, baseFarLX, 1e-4f, $"cant={cantDeg} zoom={zoom}: left eye infinity NDC X unchanged");
        Near(zFarLY, baseFarLY, 1e-4f, $"cant={cantDeg} zoom={zoom}: left eye infinity NDC Y unchanged");
        Near(zFarRX, baseFarRX, 1e-4f, $"cant={cantDeg} zoom={zoom}: right eye infinity NDC X unchanged");
        Near(zFarRY, baseFarRY, 1e-4f, $"cant={cantDeg} zoom={zoom}: right eye infinity NDC Y unchanged");

        var zCockpitDisp = ProjectWorldPoint(zLeftView, lm00, lm11, lm02, lm12, cockpitTarget.x, cockpitTarget.y, cockpitTarget.z).ndcX
                         - ProjectWorldPoint(zRightView, rm00, rm11, rm02, rm12, cockpitTarget.x, cockpitTarget.y, cockpitTarget.z).ndcX;
        var zWorldDisp = ProjectWorldPoint(zLeftView, lm00, lm11, lm02, lm12, worldTarget.x, worldTarget.y, worldTarget.z).ndcX
                       - ProjectWorldPoint(zRightView, rm00, rm11, rm02, rm12, worldTarget.x, worldTarget.y, worldTarget.z).ndcX;
        Near(zCockpitDisp, baseCockpitDisp, 2e-3f, $"cant={cantDeg} zoom={zoom}: cockpit 0.5m stereo disparity preserved");
        Near(zWorldDisp, baseWorldDisp, 5e-4f, $"cant={cantDeg} zoom={zoom}: 2km target stereo disparity preserved");
    }
}

PostProcessingChecks.Run(Check);
Console.WriteLine($"VR zoom and post-processing checks passed: {checks} assertions.");
