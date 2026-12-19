using NOVR;
using NOVR.MotionControls;
using NOVR.VrUi;
using NOVR.VrUi.Native;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
        throw new Exception(message);
    checks++;
}
void Near(float actual, float expected, string message) => Check(Math.Abs(actual - expected) < .0001f, $"{message}: {actual} != {expected}");

// All coordinates are observed through the real ControllerUiPointer dispatch.
// Controller and camera origins differ, making wrong-depth screen projection
// measurably wrong rather than accidentally passing a centre-origin fixture.
{
    var s = new Scene();
    s.Frame(0);
    s.Frame(1);
    Check(s.Slider.Downs == 1 && s.Slider.Begins == 1, "A trigger press captures the actual UGUI slider");
    s.Aim(false, new(.2f, .8f, 1));
    s.Frame(1);
    Near(s.Slider.Value, .7f, "A different-depth background does not shift the captured slider value");
    Check(s.Pointer.HitPosition.z == 1, "Captured drag laser terminates at its original control plane");
    s.Background.gameObject.activeSelf = false;
    s.Aim(false, new(.1f, .8f, 1));
    s.Frame(1);
    Near(s.Slider.Value, .6f, "Dragging into empty space uses the control plane rather than the 5m fallback");
    s.Right.AimRotation = Quaternion.Forward(new(1, 0, 0));
    s.Frame(1);
    Near(s.Slider.Value, .6f, "Parallel rays retain the last usable surface point");
    s.Right.AimRotation = Quaternion.Forward(new(0, 0, -1));
    s.Frame(1);
    Near(s.Slider.Value, .6f, "Backward rays retain the last usable surface point");
    s.Slider.transform.position = new(.3f, 0, 1.4f);
    s.Aim(false, new(.5f, .8f, 1.4f));
    s.Frame(1);
    Near(s.Slider.Value, .7f, "A repositioned menu keeps its captured local surface coordinates");
    s.Frame(0);
    Check(s.Slider.Ends == 1 && !s.Pointer.Held, "Release ends drag once");
}

foreach (var loss in new[] { "hidden", "disabled", "noninteractable", "destroyed" })
{
    var s = new Scene();
    s.Frame(0);
    s.Frame(1);
    var drags = s.Slider.Drags;
    if (loss == "hidden")
        s.Slider.gameObject.activeSelf = false;
    if (loss == "disabled")
        s.Slider.enabled = false;
    if (loss == "noninteractable")
        s.Slider.interactable = false;
    if (loss == "destroyed")
        s.Slider.gameObject.Destroyed = true;
    s.Frame(1);
    Check(!s.Pointer.Held && s.Slider.Drags == drags, $"{loss} control cancels capture");
    s.Slider.gameObject.activeSelf = s.Slider.enabled = s.Slider.interactable = true;
    s.Slider.gameObject.Destroyed = false;
    s.Frame(1);
    Check(!s.Pointer.Held && s.Slider.Downs == 1, $"{loss} control cannot reacquire a still-held trigger");
    s.Frame(0);
    s.Frame(1);
    Check(s.Slider.Downs == 2, $"{loss} control can be pressed after release");
}

{
    var s = new Scene();
    s.Frame(0);
    s.Frame(1);
    EventSystem.current = new GameObject("replacement event system").AddComponent<EventSystem>();
    s.Frame(1);
    Check(!s.Pointer.Held && s.Slider.Ends == 1, "Changing EventSystem cancels the old gesture");
    s.Frame(1);
    Check(s.Slider.Downs == 1, "New EventSystem cannot replay a held trigger");
    s.Frame(0);
    s.Frame(1);
    Check(s.Slider.Downs == 2, "New EventSystem accepts a fresh press");
}

{
    var s = new Scene();
    s.Slider.Destroyed = true;
    var toggle = s.Slider.gameObject.AddComponent<TestToggle>();
    s.Frame(0);
    s.Frame(1);
    s.Frame(1);
    s.Frame(0);
    Check(toggle.Clicks == 1 && toggle.Value, "Toggle fires one click on release");
    s.Frame(1);
    s.Pointer.Cancel();
    s.Frame(1);
    s.Frame(0);
    Check(toggle.Clicks == 1, "Focus cancellation never releases a click");
}

// Native full map owns its own pointer/world coordinate behavior. Its drag is
// deliberately not forced onto a UGUI slider plane by this fix.
{
    var s = new Scene();
    var map = s.Slider.gameObject.AddComponent<DynamicMap>();
    map.mapBackground = s.Slider.gameObject.GetComponent<Image>();
    SceneSingleton<DynamicMap>.i = map;
    DynamicMap.mapMaximized = true;
    s.Frame(0);
    s.Frame(1);
    s.Aim(false, new(.2f, .8f, 1));
    s.Frame(1);
    Check(s.Slider.Drags >= 2 && s.Pointer.HitPosition.z > 2, "Native maximized map keeps its existing drag coordinate path");
}

{
    var s = new Scene();
    s.EnableLeft();
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x > 0, "Pointer initially belongs to the right hand");
    for (var i = 0; i < 60; i++)
    {
        s.Aim(false, new(i % 2 == 0 ? 2 : 0, 0, 1));
        s.Aim(true, new(i % 2 == 0 ? 0 : -2, 0, 1));
        s.Left.Axis = new(.9f, .8f);
        s.Right.Axis = new(-.9f, -.8f);
        s.Frame(0);
        Check(s.Pointer.Ray.origin.x > 0, "Hover, distance and noisy axes never transfer ownership");
    }
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x < 0 && !s.Pointer.Held && s.Slider.Downs == 0, "Transfer pull only switches the laser");
    s.Frame(0);
    s.Left.Trigger = 0;
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x < 0 && s.Slider.Downs == 0 && s.Slider.Ups == 0, "Takeover release is not a UI release");
    s.Pointer.Cancel();
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x < 0, "Menu/focus cancellation retains the last deliberately selected hand");
}

// A trigger is the sole handoff control in both menu and map contexts.
foreach (var mapOpen in new[] { false, true })
foreach (var button in new[] { "Primary", "Secondary", "Menu", "Shoulder", "Top", "Outside", "StickClick", "Grip" })
{
    var s = new Scene();
    s.EnableLeft();
    DynamicMap.mapMaximized = mapOpen;
    s.Frame(0);
    object boxed = s.Left;
    typeof(ControllerSample).GetField(button)!.SetValue(boxed, button == "Grip" ? (object)1f : true);
    s.Left = (ControllerSample)boxed;
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x > 0 && !s.Pointer.InputPressed, $"{button} never changes the laser or reclaims mouse ownership");
}

foreach (var order in new[] { "primary", "grip", "append" })
{
    var s = new Scene();
    s.EnableLeft();
    DynamicMap.mapMaximized = true;
    s.Frame(0);
    s.Right.Primary = order == "primary";
    s.Right.Grip = order == "grip" ? 1 : 0;
    s.Left.Grip = order == "append" ? 1 : 0;
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(!s.Pointer.LeftHand && s.Pointer.Capturing, $"A simultaneous {order} and takeover trigger retains the laser");
    s.Right.Primary = false;
    s.Right.Grip = s.Left.Grip = 0;
    s.Frame(0);
    s.Frame(0);
    Check(!s.Pointer.LeftHand && s.Slider.Downs == 0, $"A blocked {order} takeover stays consumed");
    s.Left.Trigger = 0;
    s.Frame(0);
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(s.Pointer.LeftHand && s.Slider.Downs == 0, $"Fresh trigger transfers the laser after {order}");
}

{
    var s = new Scene();
    s.EnableLeft();
    DynamicMap.mapMaximized = true;
    ModConfiguration.Instance.ControllerBindings.AllowPrimaryOrder = false;
    s.Frame(0);
    s.Right.Primary = true;
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(s.Pointer.LeftHand && !s.Pointer.Held, "Compact primary is never mistaken for an order");
}

// The game's TGT rows and Clear control are ordinary UGUI buttons in a
// separate MFDScreen, at nearly the same depth as the map.
foreach (var left in new[] { true, false })
foreach (var terrainFirst in new[] { true, false })
{
    var s = new Scene();
    s.EnableLeft();
    s.Slider.Destroyed = true;
    var panel = s.Slider.gameObject;
    panel.AddComponent<MFDScreen>();
    var map = s.Background.gameObject.AddComponent<DynamicMap>();
    map.mapBackground = s.Background;
    map.mapImage = s.Background.gameObject;
    SceneSingleton<DynamicMap>.i = map;
    DynamicMap.mapMaximized = true;
    s.Background.transform.position = new(0, 0, .98f);
    var images = GraphicRegistry.All.Single().Value;
    s.Frame(0);
    Check(!s.Pointer.OverMap, "A raycastable MFD panel gap shields the map without a Selectable");
    var rows = new List<TestToggle>();
    for (var i = 0; i < 4; i++)
    {
        var go = new GameObject(i == 3 ? "Clear Targets" : $"Target {i}");
        go.transform.SetParent(panel.transform, false);
        go.transform.position = new(0, .3f - i * .2f, 1);
        ((RectTransform)go.transform).rect = new(-.3f, -.08f, .6f, .16f);
        rows.Add(go.AddComponent<TestToggle>());
        var image = go.AddComponent<Image>();
        image.depth = 4;
        images.Add(image);
    }
    if (terrainFirst)
        images.Reverse();
    void Pull(float amount)
    {
        s.Left.Trigger = left ? amount : 0;
        s.Frame(left ? 0 : amount);
    }
    if (left)
    {
        s.Aim(true, rows[1].transform.position);
        Pull(1);
        Pull(0);
        Check(rows.All(row => row.Clicks == 0), "First left pull takes the pointer without deleting the hovered target");
    }
    foreach (var row in rows)
    {
        s.Aim(left, row.transform.position);
        Pull(1);
        Check(s.Pointer.OverSelectable && !s.Pointer.OverMap, "Target-list button wins over terrain");
        Pull(0);
        Check(row.Clicks == 1, "Target rows and Clear receive exactly one deliberate click");
    }
    Check(rows.Sum(row => row.Clicks) == 4, "No row received a neighbouring click");
}

foreach (var backgroundFirst in new[] { true, false })
{
    var s = new Scene();
    var map = s.Background.gameObject.AddComponent<DynamicMap>();
    map.mapBackground = s.Background;
    map.mapImage = s.Background.gameObject;
    SceneSingleton<DynamicMap>.i = map;
    DynamicMap.mapMaximized = true;
    s.Background.transform.position = new(0, 0, .98f);
    if (backgroundFirst)
        GraphicRegistry.All.Single().Value.Reverse();
    s.Frame(0);
    s.Frame(1);
    Check(s.Slider.Downs == 1 && !s.Pointer.OverMap && s.Pointer.OverSelectable,
        "Native UI above a map wins even when terrain is slightly closer to the ray");
    s.Slider.interactable = false;
    s.Frame(1);
    Check(!s.Pointer.OverMap && s.Pointer.OverSelectable, "Disabled controls still block map gestures");
    s.Slider.gameObject.activeSelf = false;
    s.Frame(0);
    Check(s.Pointer.OverMap && !s.Pointer.OverSelectable, "Exposed map background becomes interactive again");
}

{
    var s = new Scene();
    s.Frame(0);
    s.Frame(1);
    DynamicMap.mapMaximized = true;
    s.Frame(1);
    Check(!s.Pointer.Held && s.Slider.Ends == 1 && s.Slider.Downs == 1, "Entering the map cancels a captured UI gesture");
    s.Frame(0);
    s.Frame(1);
    DynamicMap.mapMaximized = false;
    s.Frame(1);
    Check(!s.Pointer.Held && s.Slider.Ends == 2 && s.Slider.Downs == 2, "Closing the map cannot carry the held trigger to a menu");
}

{
    var s = new Scene();
    s.EnableLeft();
    s.Frame(0);
    s.Frame(1);
    s.Left.Primary = true;
    s.Left.Trigger = 1;
    s.Frame(1);
    Check(s.Pointer.Ray.origin.x > 0 && s.Slider.Downs == 1, "Other-hand input cannot steal an active drag");
    s.Left.Secondary = true;
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x > 0 && s.Slider.Ends == 1, "The release frame remains owned by the drag hand");
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x > 0, "Ignored input during capture does not queue a later hand switch");
    s.Left.Trigger = 0;
    s.Left.Primary = s.Left.Secondary = false;
    s.Frame(0);
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x < 0 && s.Slider.Downs == 1, "A fresh trigger takes the pointer without clicking");
    s.Left.Trigger = 0;
    s.Frame(0);
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(s.Slider.Downs == 2, "The second pull selects once");
}

{
    var s = new Scene();
    s.EnableLeft();
    s.Frame(0);
    s.Frame(1);
    s.Right.Valid = false;
    Check(!s.Frame(1), "Losing the owner hides its pointer rather than choosing a hovering hand");
    Check(s.Slider.Ends == 1 && !s.Pointer.Held, "Tracking loss cancels the gesture without clicking");
    for (var i = 0; i < 5; i++)
        Check(!s.Frame(1), "Available idle hand never takes over on its own");
    s.Left.Trigger = 1;
    Check(s.Frame(1) && s.Pointer.Ray.origin.x < 0, "Deliberate other-hand input works while owner tracking is lost");
    s.Right.Valid = true;
    s.Frame(1);
    Check(s.Pointer.Ray.origin.x < 0 && !s.Pointer.Pressed, "Returning tracking with a held trigger cannot reclaim the pointer");
    s.Right.Trigger = 0;
    s.Frame(0);
    s.Frame(1);
    Check(s.Pointer.Ray.origin.x > 0 && !s.Pointer.Pressed, "Returned hand can take over after release and fresh press without clicking");
}

foreach (var wheel in new[] { false, true })
{
    var s = new Scene();
    s.EnableLeft();
    s.Frame(0);
    if (wheel)
        NativeHandOptionWheel.Left = true;
    else
        HelmetNightVision.Left = true;
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x > 0, "A hand reserved by another interaction cannot steal the pointer");
    NativeHandOptionWheel.Left = HelmetNightVision.Left = false;
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x > 0, "Returning a reserved hand with a held button is not a fresh input");
    s.Left.Trigger = 0;
    s.Frame(0);
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(s.Pointer.Ray.origin.x < 0, "A released reserved hand can deliberately acquire the pointer");
}

{
    var s = new Scene();
    var rootCanvasGo = s.Slider.transform.parent!.gameObject;
    var subCanvasGo = new GameObject("WmcPanelSubCanvas");
    subCanvasGo.transform.SetParent(rootCanvasGo.transform, false);
    subCanvasGo.transform.position = new(0, 0, 1);
    subCanvasGo.layer = 0; // Starts unpromoted on Default layer
    var subCanvas = subCanvasGo.AddComponent<Canvas>();
    subCanvas.renderMode = RenderMode.ScreenSpaceOverlay; // Default on newly added nested Canvas component
    subCanvas.overrideSorting = true;
    subCanvas.sortingOrder = 50;
    var subRaycaster = subCanvasGo.AddComponent<GraphicRaycaster>();
    subRaycaster.eventCamera = s.Camera;
    RaycasterManager.All.Add(subRaycaster);
    var subButtonGo = new GameObject("SubCanvasButton");
    subButtonGo.transform.SetParent(subCanvasGo.transform, false);
    subButtonGo.transform.position = new(0, 0, 1);
    var subToggle = subButtonGo.AddComponent<TestToggle>();
    GraphicRegistry.All[subCanvas] = new() { subButtonGo.AddComponent<Image>() };
    s.Frame(0);
    s.Frame(1);
    s.Frame(0);
    Check(subToggle.Clicks == 0 && s.Slider.Downs == 1, "Unpromoted Layer-0 nested sub-canvas is ignored until promoted to VrUi");
    subCanvasGo.layer = (int)LayerHelper.GetVrUiLayer();
    subButtonGo.layer = (int)LayerHelper.GetVrUiLayer();
    s.Frame(1);
    s.Frame(0);
    Check(subToggle.Clicks == 1 && subToggle.Value && s.Slider.Downs == 1,
        "Promoted nested overrideSorting sub-canvas under WorldSpace VrUi root canvas is raycastable and sorts in front");
}

{
    var s = new Scene();
    InteractionHaptics.Events.Clear();
    s.Right.Device = 17;
    s.Slider.interactable = false;
    s.Frame(0);
    s.Frame(1);
    Check(!s.Pointer.OverInteractive && s.Slider.Downs == 0 && s.Slider.Drags == 0 &&
        InteractionHaptics.Events.Count == 0, "Disabled controls cannot capture a trigger or confirm a click");
    s.Slider.interactable = true;
    s.Frame(1);
    s.Frame(0);
    Check(s.Slider.Downs == 0 && InteractionHaptics.Events.Count == 0, "Enabling under a held trigger stays quiet");
    s.Frame(1);
    s.Frame(1);
    s.Frame(0);
    Check(s.Slider.Downs == 1 && InteractionHaptics.Events.Single() == (17, InteractionCue.Click),
        "An enabled slider emits exactly one click on the active controller");
    s.EnableLeft();
    s.Left.Device = 41;
    s.Frame(0);
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(InteractionHaptics.Events.Count == 1, "Transfer pull emits no click haptic");
    s.Left.Trigger = 0;
    s.Frame(0);
    s.Left.Trigger = 1;
    s.Frame(0);
    Check(InteractionHaptics.Events.Count == 2 && InteractionHaptics.Events.Last() == (41, InteractionCue.Click),
        "Fresh click stays on the selecting controller");
}

{
    var s = new Scene();
    s.Slider.Destroyed = true;
    InteractionHaptics.Events.Clear();
    var root = s.Slider.gameObject;
    var button = root.AddComponent<Button>();
    var preview = root.AddComponent<FeedbackPreviewButton>();
    button.targetGraphic = root.GetComponent<Image>();
    NativeButtonFeedback.Configure(button, Color.white);
    var outline = root.GetComponent<Outline>();
    var observer = root.AddComponent<HoverObserver>();
    var child = new GameObject("button label");
    child.transform.SetParent(root.transform, false);
    child.transform.position = root.transform.position;
    var label = child.AddComponent<Image>();
    label.depth = 2;
    GraphicRegistry.All.Single().Value.Add(label);
    var originalScale = root.transform.localScale;
    s.Frame(0);
    var hoverAlpha = outline.effectColor.a;
    Check(outline.enabled && observer.Enters == 1 && InteractionHaptics.Events.Count == 0,
        "Pointer hover highlights a button silently");
    s.Frame(1);
    var pressedAlpha = outline.effectColor.a;
    Check(pressedAlpha > hoverAlpha && preview.Arms == 1 && InteractionHaptics.Events.Count == 0,
        "The pressed outline is distinct and the sample button skips the generic click");
    label.raycastTarget = false;
    s.Frame(1);
    Check(outline.effectColor.a == pressedAlpha && observer.Enters == 1 && observer.Exits == 0,
        "Crossing child graphics preserves the parent hover and press");
    s.Frame(0);
    Check(button.Clicks == 1 && outline.effectColor.a == hoverAlpha && root.transform.localScale == originalScale,
        "Release activates the same button without moving the raycast bounds");
    s.Frame(1);
    s.Right.Valid = false;
    s.Frame(1);
    Check(!outline.enabled && observer.Exits == 1 && button.Clicks == 1, "Tracking loss clears press and hover without clicking");
}

{
    var s = new Scene();
    s.Slider.Destroyed = true;
    var toggle = s.Slider.gameObject.AddComponent<TestToggle>();
    s.Frame(0);
    s.Frame(1);
    s.Right.UnavailableButtons = 1 << (int)ControllerButton.Trigger;
    s.Frame(0);
    s.Right.UnavailableButtons = 0;
    s.Frame(1);
    s.Frame(0);
    Check(toggle.Clicks == 0, "A lost trigger path cancels a pending press and cannot click on reconnect");
    s.Frame(1);
    s.Frame(0);
    Check(toggle.Clicks == 1, "A restored trigger works after neutral");
}
{
    var s = new Scene();
    NativeButtonFeedback.Highlight(s.Slider);
    var outline = s.Slider.GetComponent<Outline>();
    s.Frame(0);
    Check(outline.enabled && s.Pointer.OverInteractive, "Whole slider hit bounds receive the same hover feedback as a button");
    var alpha = outline.effectColor.a;
    s.Frame(1);
    Check(outline.enabled && outline.effectColor.a > alpha, "Dragging a live slider has distinct feedback");
    s.Slider.interactable = false;
    s.Frame(1);
    Check(!outline.enabled && !s.Pointer.OverInteractive && !ControllerUiPointer.Interactive(s.Slider.gameObject),
        "Disabled rows clear the pressed outline and reject mouse and controller hover");
}
checks += CursorChecks.Run();
checks += DropdownChecks.Run();
checks += MapChecks.Run();
Console.WriteLine($"Controller pointer: {checks} assertions passed (production cursor, focus, dispatch and ownership; no headset simulation).");

sealed class Scene
{
    public readonly ControllerUiPointer Pointer = new();
    public readonly Camera Camera;
    public readonly TestSlider Slider;
    public readonly Image Background;
    public ControllerSample Left, Right;
    public Scene()
    {
        RaycasterManager.All.Clear();
        GraphicRegistry.All.Clear();
        SceneSingleton<DynamicMap>.i = null;
        DynamicMap.mapMaximized = false;
        HelmetNightVision.Left = HelmetNightVision.Right = NativeHandOptionWheel.Left = NativeHandOptionWheel.Right = false;
        EventSystem.current = new GameObject("EventSystem").AddComponent<EventSystem>();
        Camera = new GameObject("camera").AddComponent<Camera>();
        var canvasGo = new GameObject("canvas");
        var canvas = canvasGo.AddComponent<Canvas>();
        var raycaster = canvasGo.AddComponent<GraphicRaycaster>();
        raycaster.eventCamera = Camera;
        RaycasterManager.All.Add(raycaster);
        GraphicRegistry.All[canvas] = new();
        var slider = new GameObject("slider");
        slider.transform.parent = canvasGo.transform;
        slider.transform.position = new(0, 0, 1);
        Slider = slider.AddComponent<TestSlider>();
        GraphicRegistry.All[canvas].Add(slider.AddComponent<Image>());
        var background = new GameObject("background");
        background.transform.parent = canvasGo.transform;
        background.transform.position = new(0, 0, 3);
        ((RectTransform)background.transform).rect = new(-3, -3, 6, 6);
        Background = background.AddComponent<Image>();
        GraphicRegistry.All[canvas].Add(Background);
        Right = new ControllerSample { Valid = true, AimPosition = new(.25f, 0, 0) };
        Aim(false, new(0, 0, 1));
        ModConfiguration.Instance.ControllerBindings.AllowPrimaryOrder = true;
        ModConfiguration.Instance.ControllerBindings.PointerEnabled.Value = true;
    }
    public void EnableLeft()
    {
        Left = new ControllerSample { Valid = true, AimPosition = new(-.25f, 0, 0) };
        Aim(true, new(0, 0, 1));
    }
    public void Aim(bool left, Vector3 world)
    {
        ref var sample = ref (left ? ref Left : ref Right);
        sample.AimRotation = Quaternion.Forward(world - sample.AimPosition);
    }
    public bool Frame(float rightTrigger)
    {
        Right.Trigger = rightTrigger;
        TrackedControllers.Left = Left;
        TrackedControllers.Right = Right;
        Time.unscaledTime += Time.unscaledDeltaTime;
        return Pointer.Update(Camera);
    }
}

sealed class TestSlider : Selectable, IPointerDownHandler, IPointerUpHandler, IDragHandler, IBeginDragHandler, IEndDragHandler, IInitializePotentialDragHandler
{
    public int Downs, Ups, Drags, Begins, Ends;
    public float Value;
    public void OnPointerDown(PointerEventData d)
    {
        Downs++;
        Set(d);
    }
    public void OnPointerUp(PointerEventData d) => Ups++;
    public void OnInitializePotentialDrag(PointerEventData d) => d.useDragThreshold = false;
    public void OnBeginDrag(PointerEventData d) => Begins++;
    public void OnEndDrag(PointerEventData d) => Ends++;
    public void OnDrag(PointerEventData d)
    {
        Drags++;
        Set(d);
    }
    private void Set(PointerEventData d)
    {
        if (!interactable)
            return;
        var ray = d.pressEventCamera!.ScreenRay(d.position);
        if (new Plane(transform.forward, transform.position).Raycast(ray, out var distance))
            Value = Math.Clamp(transform.InverseTransformPoint(ray.GetPoint(distance)).x + .5f, 0, 1);
    }
}
sealed class TestToggle : Selectable, IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
{
    public int Clicks; public bool Value;
    public void OnPointerDown(PointerEventData d)
    {
    }
    public void OnPointerUp(PointerEventData d)
    {
    }
    public void OnPointerClick(PointerEventData d)
    {
        Clicks++;
        Value = !Value;
    }
}

sealed class HoverObserver : Behaviour, IPointerEnterHandler, IPointerExitHandler
{
    public int Enters, Exits;
    public void OnPointerEnter(PointerEventData data) => Enters++;
    public void OnPointerExit(PointerEventData data) => Exits++;
}
