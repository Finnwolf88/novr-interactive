using System.Reflection;
using NOVR;
using NOVR.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;
using UnityEngine.XR;

var checks = 0;
void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }

MethodInfo MethodOf(Type type, string name) =>
    type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
    ?? throw new MissingMethodException(type.FullName, name);

CloudChecks.Run(Check);

// ---------------------------------------------------------------- LightTargetCameraSize
Check(LightTargetCameraSize.Scaled(1024, 1024, .5f) == (512, 512), "Half resolution halves each side");
Check(LightTargetCameraSize.Scaled(1280, 720, .5f) == (640, 360), "The light target camera keeps the screen's aspect");
Check(LightTargetCameraSize.Scaled(1024, 768, 1f) == (1024, 768), "A share of 1 keeps the screen's size");
Check(LightTargetCameraSize.Scaled(1024, 768, .9995f) == (1024, 768), "A share that rounds to 1 keeps the screen's size");
Check(LightTargetCameraSize.Scaled(1024, 1024, .1f) == (256, 256), "The share never drops below a quarter");
Check(LightTargetCameraSize.Scaled(256, 256, .25f) == (128, 128), "A small screen keeps at least 128 pixels a side");
Check(LightTargetCameraSize.Scaled(100, 80, .5f) == (100, 80), "A screen already below the minimum keeps its size");
Check(LightTargetCameraSize.Scaled(0, 0, .5f) == (0, 0), "An unsized texture is left alone");
Check(LightTargetCameraSize.Scaled(800, 600, float.NaN) == (800, 600), "An invalid share keeps the screen's size");

// ---------------------------------------------------------------- CockpitScreenCadence
var cadenceType = typeof(CockpitScreenCadence);
var orderAttr = cadenceType.GetCustomAttribute<DefaultExecutionOrderAttribute>();
Check(orderAttr != null && orderAttr.Order == -30000, "CockpitScreenCadence runs at execution order -30000 before game scripts");

var cadence = new CockpitScreenCadence();
var onEnable = MethodOf(cadenceType, "OnEnable");
var onDisable = MethodOf(cadenceType, "OnDisable");
var onDestroy = MethodOf(cadenceType, "OnDestroy");
var fixedUpdate = MethodOf(cadenceType, "FixedUpdate");
var update = MethodOf(cadenceType, "Update");

void EnableCadence() => onEnable.Invoke(cadence, null);
void DisableCadence() => onDisable.Invoke(cadence, null);
void DestroyCadence() => onDestroy.Invoke(cadence, null);
void StepFixed() => fixedUpdate.Invoke(cadence, null);
void StepUpdate() => update.Invoke(cadence, null);

ModConfiguration.Current = null;
Check(!CockpitScreenCadence.Enabled, "Enabled is false before configuration initializes");
ModConfiguration.Current = new ModConfiguration();
Check(CockpitScreenCadence.Enabled, "0.35 cockpit screens default to half rate");
CockpitScreenCadence.SetEnabled(false);
Check(!CockpitScreenCadence.Enabled, "SetEnabled(false) updates ModConfiguration");
CockpitScreenCadence.SetEnabled(true);
Check(CockpitScreenCadence.Enabled, "SetEnabled(true) re-enables cadence");

Camera ScreenCamera(string name, bool created = true)
{
    var rt = new RenderTexture { name = name + "RT" };
    rt.SetCreated(created);
    return new() { name = name, targetTexture = rt };
}

var tacCam = ScreenCamera("TacCam");
var targetCam = ScreenCamera("TargetCam");
var targetUiCam = ScreenCamera("TargetUICam");

// Null inputs are safely ignored.
CockpitScreenCadence.TrackTactical(null);
CockpitScreenCadence.TrackTarget(null, targetUiCam);

CockpitScreenCadence.TrackTactical(tacCam);
CockpitScreenCadence.TrackTarget(targetCam, targetUiCam);

EnableCadence();
Check(Application.Subscribers == 1 && RenderPipelineManager.Subscribers == 1,
    "OnEnable subscribes to onBeforeRender and endContextRendering once");
EnableCadence();
Check(Application.Subscribers == 1 && RenderPipelineManager.Subscribers == 1,
    "Repeated OnEnable does not double-subscribe");

// Gating conditions: must have Enabled && XRSettings.enabled && cockpit && !mapMaximized.
XRSettings.enabled = false;
CameraStateManager.cameraMode = CameraMode.cockpit;
DynamicMap.mapMaximized = false;
Time.frameCount = 10;
CockpitScreenCadence.StartMeasurement();
CockpitScreenCadence.StartMeasurement();
Check(RenderPipelineManager.CameraHooks == 2, "Camera timing attaches once per capture");
RenderPipelineManager.BeginCamera(tacCam);
RenderPipelineManager.EndCamera(tacCam);
CockpitScreenCadence.StartMeasurement(); // reset after warmup
var otherCamera = ScreenCamera("Not an instrument");
RenderPipelineManager.BeginCamera(otherCamera);
RenderPipelineManager.EndCamera(otherCamera);
RenderPipelineManager.BeginCamera(tacCam);
RenderPipelineManager.EndCamera(tacCam);
RenderPipelineManager.BeginCamera(targetCam);
RenderPipelineManager.BeginCamera(targetUiCam);
RenderPipelineManager.EndCamera(targetUiCam);
RenderPipelineManager.EndCamera(targetCam);
RenderPipelineManager.EndCamera(targetCam);
Application.BeforeRender();
Check(tacCam.enabled && targetCam.enabled && targetUiCam.enabled && !CockpitScreenCadence.Active,
    "Outside VR nothing is suppressed");

XRSettings.enabled = true;
CameraStateManager.cameraMode = CameraMode.orbit;
Time.frameCount = 11;
Application.BeforeRender();
Check(tacCam.enabled && targetCam.enabled && targetUiCam.enabled,
    "Outside cockpit camera mode nothing is suppressed");

CameraStateManager.cameraMode = CameraMode.cockpit;
DynamicMap.mapMaximized = true;
Time.frameCount = 12;
Application.BeforeRender();
Check(tacCam.enabled && targetCam.enabled && targetUiCam.enabled,
    "While map is maximized nothing is suppressed");

DynamicMap.mapMaximized = false;
CockpitScreenCadence.SetEnabled(false);
Time.frameCount = 13;
Application.BeforeRender();
Check(tacCam.enabled && targetCam.enabled && targetUiCam.enabled,
    "With Half-Rate option disabled nothing is suppressed");

// First-frame warm-up: first active frame renders immediately for both phases (even on off-phase frame).
CockpitScreenCadence.SetEnabled(true);
Time.frameCount = 15; // odd: TacCam would normally skip, TargetCam renders
Application.BeforeRender();
Check(tacCam.enabled && targetCam.enabled && targetUiCam.enabled && !CockpitScreenCadence.Active,
    "First active frame warms up both screens without skipping (zero 1-frame stale flash)");
RenderPipelineManager.EndContext();

// Subsequent frames interleave: even renders TacCam (phase 0) & skips TargetCam (phase 1),
// odd renders TargetCam (phase 1) & skips TacCam (phase 0).
Time.frameCount = 16; // even
Application.BeforeRender();
Check(tacCam.enabled && !targetCam.enabled && !targetUiCam.enabled && CockpitScreenCadence.Active,
    "Even warmed frame renders TacCam and atomically suppresses TargetCam + TargetUICam");

// Second onBeforeRender within the same frameCount must not double-process or restore mid-frame.
Application.BeforeRender();
Check(tacCam.enabled && !targetCam.enabled && !targetUiCam.enabled,
    "Duplicate onBeforeRender in the same frame keeps suppression intact");

RenderPipelineManager.EndContext();
Check(tacCam.enabled && targetCam.enabled && targetUiCam.enabled,
    "endContextRendering restores TargetCam and TargetUICam together");

Time.frameCount = 17; // odd
Application.BeforeRender();
Check(!tacCam.enabled && targetCam.enabled && targetUiCam.enabled && CockpitScreenCadence.Active,
    "Odd warmed frame suppresses TacCam and renders TargetCam + TargetUICam");
var stats = CockpitScreenCadence.StopMeasurement();
Check(stats.Tactical.Renders == 1 && stats.Target.Renders == 1 && stats.TargetUi.Renders == 1 &&
      stats.Tactical.Milliseconds >= 0 && stats.Target.Milliseconds >= 0 &&
      stats.Tactical.Skips == 1 && stats.Target.Skips == 1 && RenderPipelineManager.CameraHooks == 0,
    "Timing counts only completed camera pairs and actual skips within the measured interval");

// If endContextRendering did not fire (skipped render), FixedUpdate / Update restores cameras.
StepFixed();
Check(tacCam.enabled && targetCam.enabled && targetUiCam.enabled,
    "FixedUpdate restores suppressed cameras if endContextRendering did not fire");

Time.frameCount = 18; // even
Application.BeforeRender();
Check(!targetCam.enabled && !targetUiCam.enabled, "Even frame suppresses TargetCam + TargetUICam again");
StepUpdate();
Check(targetCam.enabled && targetUiCam.enabled,
    "Update at -30000 restores suppressed cameras before game Update/LateUpdate");

// Game-disabled UI camera preservation: if game turned UICam off, Restore must leave it off.
targetUiCam.enabled = false;
Time.frameCount = 20; // even
Application.BeforeRender();
Check(!targetCam.enabled && !targetUiCam.enabled,
    "When TargetCam suppresses on even frame while UICam is game-disabled, both are disabled");
RenderPipelineManager.EndContext();
Check(targetCam.enabled && !targetUiCam.enabled,
    "Restore re-enables TargetCam but preserves game-disabled TargetUICam");
targetUiCam.enabled = true;

// Uncreated RT resets warmth without touching enabled; first frame after RT creation renders immediately.
targetCam.targetTexture!.SetCreated(false);
Time.frameCount = 22; // even: TargetCam would skip if still warmed
Application.BeforeRender();
Check(targetCam.enabled && targetUiCam.enabled,
    "Uncreated targetTexture resets warmth and never suppresses");
targetCam.targetTexture.SetCreated(true);
Time.frameCount = 24; // even: off-phase for TargetCam, but first active frame after RT creation must render
Application.BeforeRender();
Check(targetCam.enabled && targetUiCam.enabled,
    "First active frame after targetTexture creation renders immediately");
RenderPipelineManager.EndContext();
Time.frameCount = 26; // next even frame skips TargetCam again
Application.BeforeRender();
Check(!targetCam.enabled && !targetUiCam.enabled,
    "Subsequent off-phase frame after warm-up suppresses TargetCam + TargetUICam");

// A longer target camera interval: one frame in three, the tactical screen still every other.
RenderPipelineManager.EndContext();
ModConfiguration.Current!.TargetCameraInterval.Value = 3;
Check(CockpitScreenCadence.TargetInterval == 3, "The target camera interval follows its setting");
void Frame(int frame) { RenderPipelineManager.EndContext(); Time.frameCount = frame; Application.BeforeRender(); }
Frame(28);
Check(tacCam.enabled && targetCam.enabled && targetUiCam.enabled, "Frame 28 (28 % 3 == 1) draws the target camera and the tactical screen");
Frame(29);
Check(!tacCam.enabled && !targetCam.enabled && !targetUiCam.enabled, "Frame 29 skips both screens at a third rate");
Frame(30);
Check(tacCam.enabled && !targetCam.enabled && !targetUiCam.enabled, "Frame 30 draws only the tactical screen");
Frame(31);
Check(!tacCam.enabled && targetCam.enabled && targetUiCam.enabled, "Frame 31 draws the target camera again, three frames later");
ModConfiguration.Current.TargetCameraInterval.Value = 9;
Check(CockpitScreenCadence.TargetInterval == 4, "The interval never exceeds a quarter rate");
ModConfiguration.Current.TargetCameraInterval.Value = 1;
Check(CockpitScreenCadence.TargetInterval == 2, "The interval never drops below half rate");
ModConfiguration.Current.TargetCameraInterval.Value = 2;
RenderPipelineManager.EndContext();

// The target camera switched off: never drawn, whatever the frame, half-rate or view.
var offScreen = targetCam.targetTexture!;
ModConfiguration.Current.TargetCamera.Value = false;
Frame(33);
Check(!targetCam.enabled && !targetUiCam.enabled && offScreen.Clears == 1, "Off skips the target camera on its own frame and blanks its screen");
RenderPipelineManager.EndContext();
Check(targetCam.enabled && targetUiCam.enabled, "Game scripts still see the target camera on after rendering");
Frame(34);
Check(tacCam.enabled && !targetCam.enabled && offScreen.Clears == 1, "Off leaves the tactical screen alone and blanks the target screen only once");
ModConfiguration.Current.HalfRateCockpitScreens.Value = false;
CameraStateManager.cameraMode = CameraMode.orbit;
Frame(35);
Check(tacCam.enabled && !targetCam.enabled && !targetUiCam.enabled, "Off holds with half-rate off and outside the cockpit view");
CameraStateManager.cameraMode = CameraMode.cockpit;
UnityEngine.XR.XRSettings.enabled = false;
Frame(36);
Check(targetCam.enabled && targetUiCam.enabled, "Off does nothing on a flat screen");
UnityEngine.XR.XRSettings.enabled = true;
Frame(37);
Check(!targetCam.enabled && offScreen.Clears == 2, "Back in VR the picture drawn in between is blanked again");
RenderPipelineManager.EndContext();
targetCam.enabled = false; // the game turned it off: no target selected
Frame(38);
Check(!targetCam.enabled && targetUiCam.enabled, "A target camera the game turned off is left alone");
RenderPipelineManager.EndContext();
Check(!targetCam.enabled, "Nothing turns on a target camera the game turned off");
targetCam.enabled = true;
ModConfiguration.Current.HalfRateCockpitScreens.Value = true;
ModConfiguration.Current.TargetCamera.Value = true;
Frame(39);
Check(targetCam.enabled && targetUiCam.enabled && RenderTexture.active is null, "Switched back on, the target camera draws at once");
Frame(26); // back to half rate, last skip on frame 26 as the checks below expect
RenderPipelineManager.EndContext();
targetCam.targetTexture = new RenderTexture();
Time.frameCount = 28;
Application.BeforeRender();
Check(targetCam.enabled && targetUiCam.enabled, "New render texture gets an immediate first frame");
RenderPipelineManager.EndContext();

// Active expires after 10 frames without a skipped frame.
tacCam.gameObject.activeInHierarchy = false;
targetCam.enabled = false; // game-disabled primary must never be touched
Time.frameCount = 35; // 35 - 26 = 9 < 10
Check(CockpitScreenCadence.Active, "Active stays true within 10 frames of last skip");
Time.frameCount = 36; // 36 - 26 = 10
Check(!CockpitScreenCadence.Active, "Active turns false once 10 frames pass without a skip");

Application.BeforeRender();
Check(!targetCam.enabled && targetUiCam.enabled,
    "Disabled primary camera resets warmth and does not touch primary or secondary enabled flags");
tacCam.gameObject.activeInHierarchy = true;
targetCam.enabled = true;

// Re-warm both, then test destroyed secondary & destroyed camera in Suppressed before Restore.
Time.frameCount = 37;
Application.BeforeRender(); // warms both
RenderPipelineManager.EndContext();

targetUiCam.Dead = true; // destroyed secondary
Time.frameCount = 38; // even: TargetCam suppresses safely without throwing on destroyed UICam
Application.BeforeRender();
Check(!targetCam.enabled && targetUiCam.Dead,
    "Destroyed secondary camera is cleared safely while primary camera still suppresses");
RenderPipelineManager.EndContext();
Check(targetCam.enabled, "Primary camera restores cleanly with destroyed secondary");

// Destroyed primary camera while suppressed is skipped by Restore and pruned on next BeforeRender.
var disposableCam = ScreenCamera("DisposableTac");
CockpitScreenCadence.TrackTactical(disposableCam);
Time.frameCount = 40; // even: warm disposableCam
Application.BeforeRender();
RenderPipelineManager.EndContext();
Time.frameCount = 41; // odd: suppress disposableCam
Application.BeforeRender();
Check(!disposableCam.enabled, "Disposable camera suppressed on odd frame");
disposableCam.Dead = true;
RenderPipelineManager.EndContext();
Check(!disposableCam.enabled, "Restore skips destroyed camera without throwing or re-enabling it");

// OnBeforeRender on a new frame restores any un-restored camera from the prior frame first.
Time.frameCount = 42; // even -> suppresses targetCam
Application.BeforeRender();
Check(!targetCam.enabled && tacCam.enabled, "Frame 42 suppresses targetCam");
Time.frameCount = 43; // odd, no EndFrame/Update in between
Application.BeforeRender();
Check(targetCam.enabled && !tacCam.enabled,
    "BeforeRender on a new frame restores prior frame's suppressed cameras before evaluating current frame");

// OnDisable and OnDestroy unsubscribe and restore suppressed cameras.
Check(CockpitScreenCadence.Active, "Active is true right after frame 43 skip");
CockpitScreenCadence.StartMeasurement();
DisableCadence();
Check(RenderPipelineManager.CameraHooks == 0, "Disable removes camera timing hooks during interrupted capture");
Check(Application.Subscribers == 0 && RenderPipelineManager.Subscribers == 0 && tacCam.enabled && !CockpitScreenCadence.Active,
    "OnDisable unsubscribes both events, restores suppressed cameras, and clears Active");

EnableCadence();
Time.frameCount = 44;
Application.BeforeRender(); // re-warm after OnDisable
RenderPipelineManager.EndContext();
Time.frameCount = 45;
Application.BeforeRender(); // skip tacCam
Check(!tacCam.enabled, "Re-enabled cadence resumes skipping after warm-up");
DestroyCadence();
Check(Application.Subscribers == 0 && RenderPipelineManager.Subscribers == 0 && tacCam.enabled && !CockpitScreenCadence.Active,
    "OnDestroy unsubscribes and restores suppressed cameras");

// ---------------------------------------------------------------- SharedEyeShadows
var shadowsType = typeof(SharedEyeShadows);
var setupPatchType = shadowsType.GetNestedType("SetupPatch", BindingFlags.NonPublic)!;
var configurePatchType = shadowsType.GetNestedType("ConfigurePatch", BindingFlags.NonPublic)!;
var executePatchType = shadowsType.GetNestedType("ExecutePatch", BindingFlags.NonPublic)!;
var slicePatchType = shadowsType.GetNestedType("RenderShadowSlicePatch", BindingFlags.NonPublic)!;

var setupPrefix = MethodOf(setupPatchType, "Prefix");
var setupPostfix = MethodOf(setupPatchType, "Postfix");
var configurePostfix = MethodOf(configurePatchType, "Postfix");
var executePrefix = MethodOf(executePatchType, "Prefix");
var executeFinalizer = MethodOf(executePatchType, "Finalizer");
var sliceTarget = MethodOf(slicePatchType, "TargetMethod");
var slicePrefix = MethodOf(slicePatchType, "Prefix");

Check(sliceTarget.Invoke(null, null) is MethodInfo targetMethod && targetMethod.Name == nameof(ShadowUtils.RenderShadowSlice),
    "RenderShadowSlicePatch targets ShadowUtils.RenderShadowSlice");

bool RunSetupPrefix(MainLightShadowCasterPass pass, ref RenderingData data, out bool result)
{
    var args = new object?[] { pass, data, false };
    var cont = (bool)setupPrefix.Invoke(null, args)!;
    data = (RenderingData)args[1]!;
    result = (bool)args[2]!;
    return cont;
}
void RunSetupPostfix(MainLightShadowCasterPass pass, ref RenderingData data, bool result)
{
    var args = new object?[] { pass, data, result };
    setupPostfix.Invoke(null, args);
    data = (RenderingData)args[1]!;
}
void RunConfigurePostfix(MainLightShadowCasterPass pass) => configurePostfix.Invoke(null, new object?[] { pass });
void RunExecutePrefix(MainLightShadowCasterPass pass) => executePrefix.Invoke(null, new object?[] { pass });
void RunExecuteFinalizer(MainLightShadowCasterPass pass) => executeFinalizer.Invoke(null, new object?[] { pass });
bool RunSlicePrefix() => (bool)slicePrefix.Invoke(null, null)!;

RenderingData EyeData(Camera? cam, int eye, bool shadows = true, bool xrEnabled = true, bool singlePass = false) => new()
{
    cameraData = new CameraData
    {
        camera = cam,
        xr = new XrPass { enabled = xrEnabled, singlePassEnabled = singlePass, multipassId = eye }
    },
    shadowData = new ShadowData { supportsMainLightShadows = shadows }
};

var pass = new MainLightShadowCasterPass();
var vrCam = new Camera { name = "VRCam" };
SharedEyeShadows.SetEnabled(true);
XRSettings.enabled = true;

// Eye 0 records shadow map; interface camera without shadows in between preserves it;
// Eye 1 consumes it once, and a second Eye 1 on the same frame cannot reuse it again.
Time.frameCount = 100;
var eye0 = EyeData(vrCam, 0);
Check(RunSetupPrefix(pass, ref eye0, out _) && pass.Setup(ref eye0), "Eye 0 runs normal shadow Setup");
pass.m_CreateEmptyShadowmap = false;
RunSetupPostfix(pass, ref eye0, true);

var hud = EyeData(new Camera { name = "HudCam" }, 0, shadows: false);
Check(RunSetupPrefix(pass, ref hud, out _), "Interface camera runs Setup");
RunSetupPostfix(pass, ref hud, false);

var eye1 = EyeData(vrCam, 1);
Check(!RunSetupPrefix(pass, ref eye1, out var eye1Result) && eye1Result,
    "Eye 1 reuses Eye 0's shadow map on first claim");
RunSetupPostfix(pass, ref eye1, eye1Result);
RunConfigurePostfix(pass);
Check(pass.LastClearFlag == ClearFlag.None && pass.ConfigureClearCalls == 1,
    "Reused pass keeps first eye's shadow map without clearing");
RunExecutePrefix(pass);
Check(!RunSlicePrefix(), "Reused pass skips RenderShadowSlice draws");
RunExecuteFinalizer(pass);
Check(RunSlicePrefix(), "Execute finalizer restores normal RenderShadowSlice drawing");
Check(SharedEyeShadows.Active, "SharedEyeShadows reports Active after reuse");

// Second Eye 1 claim on the same frame must fail because FirstEye was consumed immediately.
pass.LastClearFlag = ClearFlag.All;
var eye1Repeat = EyeData(vrCam, 1);
Check(RunSetupPrefix(pass, ref eye1Repeat, out _),
    "FirstEye record is consumed immediately on Eye 1 claim and cannot be reused twice");
RunSetupPostfix(pass, ref eye1Repeat, true);
RunConfigurePostfix(pass);
Check(pass.LastClearFlag == ClearFlag.All, "Unreused pass does not suppress shadow clear");

// Aborted pass cleanup: if Execute never runs (or throws before Finalizer), next SetupPatch.Prefix clears _reusing and _skipSlices.
Time.frameCount = 101;
eye0 = EyeData(vrCam, 0);
RunSetupPrefix(pass, ref eye0, out _);
pass.m_CreateEmptyShadowmap = false;
RunSetupPostfix(pass, ref eye0, true);
eye1 = EyeData(vrCam, 1);
Check(!RunSetupPrefix(pass, ref eye1, out eye1Result) && eye1Result, "Eye 1 claims reuse on frame 101");
RunExecutePrefix(pass);
Check(!RunSlicePrefix(), "Execute sets _skipSlices while reusing");
// Simulate pass abort before Finalizer, followed by a new SetupPatch.Prefix on another pass/frame.
var otherPass = new MainLightShadowCasterPass();
Time.frameCount = 102;
var nextEye0 = EyeData(vrCam, 0);
Check(RunSetupPrefix(otherPass, ref nextEye0, out _), "New SetupPatch.Prefix runs after aborted pass");
Check(RunSlicePrefix(), "SetupPatch.Prefix unconditionally clears _skipSlices after an aborted pass");
pass.LastClearFlag = ClearFlag.All;
RunConfigurePostfix(pass);
Check(pass.LastClearFlag == ClearFlag.All, "SetupPatch.Prefix unconditionally clears _reusing even across passes");

// XRSettings.enabled == false and camera == null (including destroyed camera) are rejected in Prefix and Postfix.
Time.frameCount = 103;
XRSettings.enabled = false;
eye0 = EyeData(vrCam, 0);
RunSetupPrefix(pass, ref eye0, out _);
pass.m_CreateEmptyShadowmap = false;
RunSetupPostfix(pass, ref eye0, true);
XRSettings.enabled = true;
eye1 = EyeData(vrCam, 1);
Check(RunSetupPrefix(pass, ref eye1, out _),
    "Eye 0 when XRSettings.enabled is false never records a reusable map");

var deadCam = new Camera { name = "DeadCam" };
deadCam.Dead = true;
var deadEye0 = EyeData(deadCam, 0);
RunSetupPrefix(pass, ref deadEye0, out _);
pass.m_CreateEmptyShadowmap = false;
RunSetupPostfix(pass, ref deadEye0, true);
var deadEye1 = EyeData(deadCam, 1);
Check(RunSetupPrefix(pass, ref deadEye1, out _),
    "Destroyed camera (Unity == null) is rejected in both Prefix and Postfix");

// Verify XRSettings.enabled == false also blocks Eye 1 reuse even after a valid Eye 0.
Time.frameCount = 104;
eye0 = EyeData(vrCam, 0);
RunSetupPrefix(pass, ref eye0, out _);
pass.m_CreateEmptyShadowmap = false;
RunSetupPostfix(pass, ref eye0, true);
XRSettings.enabled = false;
eye1 = EyeData(vrCam, 1);
Check(RunSetupPrefix(pass, ref eye1, out _),
    "Eye 1 does not reuse shadow map when XRSettings.enabled is false");

Console.WriteLine($"PASS {checks} source-linked vr-performance checks (CockpitScreenCadence + SharedEyeShadows).");
