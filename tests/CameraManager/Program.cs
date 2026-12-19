using NuclearOption.Effects.VolumetricClouds;
using NOVR;
using UnityEngine.XR;
using System.Reflection;
using NOVR.VrCamera;
using UnityEngine;
using UnityEngine.Rendering.Universal;
var checks = 0;
void Check([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool value, string name) { if (!value) throw new Exception(name); checks++; }
var manager = new GameObject("manager").AddComponent<VrCameraManager>();
var update = (Action)Delegate.CreateDelegate(typeof(Action), manager, typeof(VrCameraManager).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance)!);
var handle = typeof(VrCameraManager).GetMethod("HandleChildCameras", BindingFlags.NonPublic | BindingFlags.Instance)!;
Camera Make(string name, Transform? parent = null)
{
    var go = new GameObject(name);
    if (parent != null)
        go.transform.SetParent(parent, false);
    return go.AddComponent<Camera>();
}
Camera[] Buffer() => (Camera[])typeof(VrCameraManager).GetField("_cameraBuffer", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(manager)!;
var dead = Make("old menu");
dead.Destroyed = true;
var live = Make("ignored instrument");
live.enabled = false;
VrCameraManager.IgnoredCameras.Add(dead);
VrCameraManager.IgnoredCameras.Add(live);
update();
Check(!VrCameraManager.IgnoredCameras.Contains(dead), "Scene-destroyed wrapper is released");
Check(VrCameraManager.IgnoredCameras.Contains(live), "Live disabled camera ownership remains");
Check(VrCameraManager.IgnoredCameras.Count == 1, "Pruning does not reset unrelated registry ownership");
for (var i = 0; i < 100; i++) { var c = Make("old scene"); VrCameraManager.IgnoredCameras.Add(c); c.Destroyed = true; update(); }
Check(VrCameraManager.IgnoredCameras.Count == 1, "Repeated scenes cannot grow stale ignore entries");

var parent = Make("test parent");
var child = Make("child", parent.transform);
handle.Invoke(manager, new object[] { parent });
handle.Invoke(manager, new object[] { parent });
Check(child.gameObject.Count<StereoCamera>() == 1, "Repeated child discovery wraps only once");
Check(parent.gameObject.Count<StereoCamera>() == 0, "Parent is not wrapped as its own child");
var trackedChild = Make("already tracked", parent.transform);
trackedChild.gameObject.AddComponent<VrCamera>();
handle.Invoke(manager, new object[] { parent });
Check(trackedChild.gameObject.Count<StereoCamera>() == 1, "Derived VR camera already satisfies stereo wrapping");
var ignored = Make("externally ignored", parent.transform);
VrCameraManager.IgnoredCameras.Add(ignored);
handle.Invoke(manager, new object[] { parent });
Check(ignored.gameObject.Count<StereoCamera>() == 0, "Live ignored child remains untouched");
child.GetComponent<StereoCamera>()!.Destroyed = true;
handle.Invoke(manager, new object[] { parent });
Check(child.gameObject.Count<StereoCamera>() == 1, "Destroyed child wrapper can be replaced");

var main = Make("Main Camera");
main.tag = "MainCamera";
main.gameObject.AddComponent<VolumetricCloudCamera>();
main.fieldOfView = 75;
var stateManager = main.gameObject.AddComponent<CameraStateManager>();
stateManager.mainCamera = main;
SceneSingleton<CameraStateManager>.i = stateManager;
var originalData = main.gameObject.AddComponent<UniversalAdditionalCameraData>();
originalData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
originalData.antialiasingQuality = AntialiasingQuality.Medium;
var overlay = Make("native overlay");
originalData.cameraStack.Add(overlay);
var listener = main.gameObject.AddComponent<AudioListener>();
var cockpit = Make("cockpitRenderer", main.transform);
cockpit.gameObject.AddComponent<StereoCamera>();
update();
var tracked = VrCameraManager.GetTrackedMainCamera(main.gameObject)!;
Check(tracked != null && !main.enabled && tracked.enabled, "Main root transfers rendering to one tracked camera");
Check(ReferenceEquals(stateManager.mainCamera, tracked), "CameraStateManager.mainCamera binds to the tracked view during rig setup");
Check(tracked.fieldOfView == 75 && tracked.tag == "MainCamera" && main.tag == "Untagged", "Native camera settings and main ownership preserved");
Check(tracked.GetComponent<UniversalAdditionalCameraData>()!.cameraStack.Single() == overlay, "Native overlay stack is copied intact");
Check(tracked.gameObject.Count<VolumetricCloudCamera>() == 1 && main.gameObject.Count<VolumetricCloudCamera>() == 1 &&
      cockpit.gameObject.Count<VolumetricCloudCamera>() == 0 && overlay.gameObject.Count<VolumetricCloudCamera>() == 0,
    "Cloud rendering follows the tracked base camera without modifying overlays or the native marker");
var trackedData = tracked.GetComponent<UniversalAdditionalCameraData>()!;
Check(trackedData.antialiasing == AntialiasingMode.None,
    "By default the tracked view skips the native camera's costly post-process anti-aliasing");
NOVR.ModConfiguration.Instance.VrGameAntialiasing.Value = true;
update();
Check(trackedData.antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing && trackedData.antialiasingQuality == AntialiasingQuality.Medium,
    "Opting in applies the native camera's post-process anti-aliasing live (stock SMAA Medium)");
originalData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
update();
Check(trackedData.antialiasing == AntialiasingMode.FastApproximateAntialiasing, "While opted in, a native change to the base camera's anti-aliasing is followed");
NOVR.ModConfiguration.Instance.VrGameAntialiasing.Value = false;
update();
Check(trackedData.antialiasing == AntialiasingMode.None, "Opting out removes post-process anti-aliasing live");
originalData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
update();
// Dithering is the stack base camera's setting too. The game asks for none.
Check(!originalData.dithering && trackedData.dithering, "The tracked view dithers by default although the native camera does not");
NOVR.ModConfiguration.Instance.ImageQuality.DitherGradients.Value = false;
update();
Check(!trackedData.dithering && !originalData.dithering, "Switching dithering off applies live and never touches the native camera");
originalData.dithering = true;
update();
Check(trackedData.dithering, "A native camera that asks for dithering itself is followed even with the option off");
originalData.dithering = false;
NOVR.ModConfiguration.Instance.ImageQuality.DitherGradients.Value = true;
update();
Check(trackedData.dithering && trackedData.antialiasing == AntialiasingMode.None, "Dithering returns with the option and is independent of anti-aliasing");
Check(!listener.enabled && tracked.GetComponent<AudioListener>()!.enabled, "Audio listener moves to tracked view");
Check(ReferenceEquals(cockpit.transform.parent, tracked.transform), "Tracked cockpit subtree is reparented");
Check(cockpit.gameObject.Count<StereoCamera>() == 1, "Existing cockpit stereo wrapper is not duplicated by setup");
var creations = Camera.Creations;
for (var i = 0; i < 20; i++) { main.enabled = true; stateManager.mainCamera = main; update(); }
Check(Camera.Creations == creations && ReferenceEquals(tracked, VrCameraManager.GetTrackedMainCamera(main.gameObject)), "Native root re-enables reuse the same tracked rig");
Check(ReferenceEquals(stateManager.mainCamera, tracked), "EnsureTrackedMainCameraRig keeps CameraStateManager.mainCamera bound to the tracked view");
Check(tracked.gameObject.Count<VrCamera>() == 1, "Rig maintenance does not duplicate tracking behaviour");
Check(tracked.gameObject.Count<VrCockpitNearClip>() == 1, "Tracked main view owns exactly one cockpit near-plane lease");
Check(tracked.gameObject.Count<VrFarClip>() == 1, "Tracked main view owns exactly one far-plane lease");
Check(VrCameraManager.IgnoredCameras.Contains(main) && VrCameraManager.IgnoredCameras.Contains(tracked), "Both live main-camera owners remain registered");

Check(tracked.gameObject.Count<VolumetricCloudCamera>() == 1, "Re-enabling the root cannot duplicate the marker");
var desktopOffset = new Vector3(.13f, -.08f, .04f);
var desktopRotation = new Quaternion(0, .6f, 0, .8f);
var headOffset = new Vector3(.05f, .1f, -.02f);
main.transform.localPosition = desktopOffset;
main.transform.localRotation = desktopRotation;
tracked.transform.localPosition = headOffset;
CameraStateManager.cameraMode = CameraMode.cockpit;
XRSettings.enabled = false;
Check(!VrCockpitPose.Apply(stateManager, true) && main.transform.localPosition == desktopOffset &&
      main.transform.localRotation == desktopRotation, "Flat mode preserves desktop tracking");
XRSettings.enabled = true;
CameraStateManager.cameraMode = CameraMode.external;
Check(!VrCockpitPose.Apply(stateManager, true), "A cockpit exit during native update leaves the external rig untouched");
CameraStateManager.cameraMode = CameraMode.cockpit;
stateManager.mainCamera = main;
Check(!VrCockpitPose.Apply(stateManager, true), "A native root without a tracked view retains desktop tracking");
stateManager.mainCamera = tracked;
Check(VrCockpitPose.Apply(stateManager, false) && main.transform.localPosition == Vector3.zero &&
      main.transform.localRotation == Quaternion.identity && tracked.transform.localPosition == headOffset,
    "Only the intermediate desktop transform is neutralized");
Check(NOVRHeadsetData.Translations == 0 && NOVRHeadsetData.Rotations == 0, "No incidental recenter");
Check(VrCockpitPose.Apply(stateManager, true) && NOVRHeadsetData.Translations == 1 && NOVRHeadsetData.Rotations == 1,
    "The cockpit center action recalibrates both translation and yaw");
XRSettings.enabled = false;
var menu = Make("Menu Camera");
update();
update();
Check(menu.gameObject.Count<VrCamera>() == 1, "Stable menu camera receives one tracking wrapper");
Check(menu.gameObject.Count<VrCockpitNearClip>() == 0 && cockpit.gameObject.Count<VrCockpitNearClip>() == 0 &&
      menu.gameObject.Count<VrFarClip>() == 0 && cockpit.gameObject.Count<VrFarClip>() == 0,
    "Menu and native cockpit overlay cameras retain their original clipping behaviour");
menu.Destroyed = true;
update();
Check(!VrCameraManager.IgnoredCameras.Contains(menu), "Destroyed menu is released without a UI manager callback");
Check(!Buffer().Any(c => ReferenceEquals(c, menu)), "Shrinking camera buffer clears old scene references");
for (var i = 0; i < 1000; i++) update();
var callsBefore = GameObject.GetComponentCalls;
var before = GC.GetAllocatedBytesForCurrentThread();
for (var i = 0; i < 10000; i++) update();
Check(GC.GetAllocatedBytesForCurrentThread() == before, "Stable source discovery and registry pruning allocate no managed memory in boundary fixture");
Check(GameObject.GetComponentCalls == callsBefore, "Steady-state tracked view updates do not re-query GetComponent");

// Replacing cached rig components re-resolves safely and then stays cached.
originalData.Destroyed = true;
var replacementRootData = main.gameObject.AddComponent<UniversalAdditionalCameraData>();
replacementRootData.antialiasing = AntialiasingMode.TemporalAntiAliasing;
replacementRootData.antialiasingQuality = AntialiasingQuality.High;
NOVR.ModConfiguration.Instance.VrGameAntialiasing.Value = true;
update();
Check(trackedData.antialiasing == AntialiasingMode.TemporalAntiAliasing &&
      trackedData.antialiasingQuality == AntialiasingQuality.High,
    "Destroyed root URP data is re-resolved when replaced");
callsBefore = GameObject.GetComponentCalls;
for (var i = 0; i < 200; i++) update();
Check(GameObject.GetComponentCalls == callsBefore, "Re-resolved rig data remains cached across frames");

trackedData.Destroyed = true;
var replacementTrackedData = tracked.gameObject.AddComponent<UniversalAdditionalCameraData>();
update();
Check(replacementTrackedData.antialiasing == AntialiasingMode.TemporalAntiAliasing &&
      replacementTrackedData.antialiasingQuality == AntialiasingQuality.High,
    "Destroyed tracked URP data is re-resolved when replaced");

stateManager.Destroyed = true;
var replacementStateManager = main.gameObject.AddComponent<CameraStateManager>();
replacementStateManager.mainCamera = main;
SceneSingleton<CameraStateManager>.i = replacementStateManager;
main.enabled = true;
update();
Check(ReferenceEquals(replacementStateManager.mainCamera, tracked),
    "Destroyed root CameraStateManager is re-resolved when replaced");

checks += NearClipChecks.Run(tracked, main);
checks += FarClipChecks.Run(tracked, main);

// Replacing the whole main-camera rig clears stale cache and resolves the new rig.
main.Destroyed = true;
tracked.Destroyed = true;
update();
var nextMain = Make("Main Camera");
nextMain.tag = "MainCamera";
var nextRootData = nextMain.gameObject.AddComponent<UniversalAdditionalCameraData>();
nextRootData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
nextRootData.antialiasingQuality = AntialiasingQuality.Low;
var nextStateManager = nextMain.gameObject.AddComponent<CameraStateManager>();
nextStateManager.mainCamera = nextMain;
SceneSingleton<CameraStateManager>.i = nextStateManager;
update();
var nextTracked = VrCameraManager.GetTrackedMainCamera(nextMain.gameObject)!;
Check(nextTracked.gameObject.Count<VolumetricCloudCamera>() == 0, "An unmarked scene camera remains unmarked");
var nextTrackedData = nextTracked.GetComponent<UniversalAdditionalCameraData>()!;
Check(nextTracked != null && !ReferenceEquals(nextTracked, tracked) &&
      ReferenceEquals(nextStateManager.mainCamera, nextTracked) &&
      nextTrackedData.antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing &&
      nextTrackedData.antialiasingQuality == AntialiasingQuality.Low,
    "Destroyed main rig is cleared and re-resolved cleanly for the next scene rig");
callsBefore = GameObject.GetComponentCalls;
for (var i = 0; i < 200; i++) update();
Check(GameObject.GetComponentCalls == callsBefore, "Replacement rig also updates without GetComponent calls");
Console.WriteLine($"{checks} source-linked camera manager lifecycle checks passed (Unity boundary doubles; no GPU claim).");
