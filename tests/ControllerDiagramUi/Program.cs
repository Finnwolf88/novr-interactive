using BepInEx.Configuration;
using NOVR.MotionControls;
using NOVR.VrUi;
using UnityEngine;
using UnityEngine.UI;

var checks = 0;
var directory = Path.Combine(Path.GetTempPath(), "novr-diagram-ui-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var config = new ConfigFile(Path.Combine(directory, "bindings.cfg"), false) { SaveOnConfigSet = false };
    var bindings = new ControllerBindings(config);
    bindings.Profile.Value = ControllerBindingProfile.Frame;
    ModConfiguration.Instance.ControllerBindings = bindings;
    var host = new GameObject("Native settings host");
    var closes = 0;
    var panel = new ControllerBindingPanel(host.transform, new Font(), () => closes++);
    panel.Refresh();
    Check(Page("CONTROLLER BINDINGS").activeInHierarchy && Texts("CONTROLLER BINDINGS").Contains("Steam Frame"),
        "Native settings opens directly on the active profile without requiring a cockpit");
    CheckLandingBounds();
    Click("Restore defaults…");
    Check(Page("RESTORE BINDINGS").activeInHierarchy, "Frame retains its reset confirmation");
    Click("Keep my bindings");
    Click("Visual controller diagram");
    Check(Page("CONTROLLER DIAGRAM").activeInHierarchy, "Diagram is one press away without a cockpit/camera");
    Check(!Control("Left controller", "Grip").activeInHierarchy && Control("Right controller", "Grip").activeInHierarchy,
        "One physical controller is shown at a time, initially the flight-stick hand");
    Check(Tab(true).activeInHierarchy && Tab(false).activeInHierarchy, "Both physical hand tabs remain visible");
    Check(Control("Left controller", "Top").activeSelf && Control("Right controller", "Shoulder").activeSelf,
        "Frame exposes D-pad/extra face buttons and bumpers");
    CheckArtwork();
    var previews = new List<object>();
    foreach (var profile in new[] { ControllerBindingProfile.Frame, ControllerBindingProfile.Touch })
    {
        bindings.Profile.Value = profile;
        panel.Refresh();
        foreach (var left in new[] { true, false })
        {
            Tab(left).GetComponent<Button>().onClick.Invoke();
            panel.Refresh();
            CheckArtwork();
            previews.Add(Preview(profile, left));
        }
    }
    if (args.Length > 0)
        File.WriteAllText(args[0], System.Text.Json.JsonSerializer.Serialize(previews, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    bindings.Profile.Value = ControllerBindingProfile.Frame;
    panel.Refresh();
    ActivityChecks.Run(Check);
    Tab(false).GetComponent<Button>().onClick.Invoke();
    panel.Refresh();
    var baselineBinding = bindings.Get(ControllerActionId.WeaponRelease);
    var baselineColor = Control("Right controller", "Primary").GetComponent<Image>().color;
    TrackedControllers.RightSample = new ControllerSample { Valid = true, Primary = true };
    panel.Refresh();
    Check(Ring("Right controller", "Primary").enabled && Ring("Right controller", "Primary").color.g > .8f,
        "Physical press lights a green ring on the diagram without a click");
    Check(!Ring("Right controller", "Secondary").enabled && Page("CONTROLLER DIAGRAM").activeInHierarchy,
        "Activity never selects another button or opens the binding editor");
    Check(Control("Right controller", "Primary").GetComponent<Image>().color == baselineColor,
        "Live activity does not overwrite the assignment-selection background");
    Check(bindings.Get(ControllerActionId.WeaponRelease).Hand == baselineBinding.Hand && bindings.Get(ControllerActionId.WeaponRelease).Button == baselineBinding.Button,
        "Live input never mutates a binding");
    TrackedControllers.RightSample = new ControllerSample { Valid = true, SecondaryTouched = true };
    panel.Refresh();
    Check(!Ring("Right controller", "Primary").enabled && Ring("Right controller", "Secondary").enabled && Ring("Right controller", "Secondary").color.r == 1,
        "Release removes press ring while exact secondary touch shows amber");
    TrackedControllers.RightSample = new ControllerSample { Valid = false, Secondary = true };
    panel.Refresh();
    Check(!Ring("Right controller", "Secondary").enabled, "Invalid tracking clears a stale physical press");
    TrackedControllers.RightSample = new ControllerSample { Valid = true, Primary = true };
    panel.Refresh();
    var lifecycle = GameObject.All.Single(g => Within(g, host) && g.Has<ControllerDiagramActivityLifecycle>()).GetComponent<ControllerDiagramActivityLifecycle>();
    typeof(ControllerDiagramActivityLifecycle).GetMethod("OnDisable", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(lifecycle, null);
    Check(!Ring("Right controller", "Primary").enabled, "Host/menu disable immediately clears hidden live highlights");
    TrackedControllers.RightSample = default;
    panel.Refresh();
    if (args.Length > 0)
    {
        var livePreviews = new List<object>();
        foreach (var profile in new[] { ControllerBindingProfile.Frame, ControllerBindingProfile.Touch })
        {
            bindings.Profile.Value = profile;
            Tab(false).GetComponent<Button>().onClick.Invoke();
            TrackedControllers.RightSample = new ControllerSample { Valid = true, Primary = true, TriggerTouched = true };
            panel.Refresh();
            livePreviews.Add(Preview(profile, false));
        }
        File.WriteAllText(args[0].Replace(".json", "-live.json"), System.Text.Json.JsonSerializer.Serialize(livePreviews, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        bindings.Profile.Value = ControllerBindingProfile.Frame;
        TrackedControllers.RightSample = default;
        panel.Refresh();
    }
    var navigation = GameObject.All.Where(g => Within(g, host) && g.Has<Button>() && g.transform.parent.gameObject.name == "Visual controller bindings").ToArray();
    Check(navigation.Length == 3 && navigation.All(g => ((RectTransform)g.transform).anchoredPosition.y - ((RectTransform)g.transform).sizeDelta.y * .5f > -254.5f),
        "Shared navigation stays above the cockpit host footer without overlap");
    ClickControl("Right controller", "Primary");
    Check(Page("CONTROLLER BUTTON").activeInHierarchy && Texts("CONTROLLER BUTTON").Any(t => t.Contains("Missile / weapon release · gripped")),
        "Selecting physical A displays its real gripped assignment");
    Click("Edit · Missile / weapon release");
    Check(Page("EDIT BINDING").activeInHierarchy && Texts("EDIT BINDING").Any(t => t.Contains("R · A")), "Physical selection prefills existing shared edit page");
    Click("Cancel");
    Check(Page("CONTROLLER BUTTON").activeInHierarchy && bindings.Get(ControllerActionId.WeaponRelease).Hand == ControllerHandRole.Stick,
        "Cancel returns to button details without changing role or bindings");
    Click("Back");
    ClickControl("Left controller", "Primary");
    Click("Assign · Missile / weapon release");
    Click("Save binding");
    Check(Page("SHARED BUTTON").activeInHierarchy && Texts("SHARED BUTTON").Any(t => t.Contains("Countermeasures")),
        "Assigning occupied physical button enters existing conflict review");
    Check(bindings.Get(ControllerActionId.WeaponRelease).Hand == ControllerHandRole.Stick && bindings.Get(ControllerActionId.Countermeasures).Button != ControllerButton.None,
        "Conflict review does not mutate either action before approval");
    Click("Replace assignments");
    Check(bindings.Get(ControllerActionId.WeaponRelease).Hand == ControllerHandRole.Left && bindings.Get(ControllerActionId.WeaponRelease).Button == ControllerButton.Primary &&
        bindings.Get(ControllerActionId.Countermeasures).Button == ControllerButton.None, "Replace commits clicked physical hand and clears conflicting assignment through real binding service");
    Click("Bindings");
    Click("Undo last change");
    Check(bindings.Get(ControllerActionId.WeaponRelease).Hand == ControllerHandRole.Stick && bindings.Get(ControllerActionId.Countermeasures).Button == ControllerButton.Primary,
        "Shared Undo restores both the moved action and displaced assignment");
    Click("Visual controller diagram");
    ClickControl("Right controller", "Primary");
    Click("Edit · Missile / weapon release");
    var before = bindings.Get(ControllerActionId.WeaponRelease);
    bindings.Profile.Value = ControllerBindingProfile.Touch;
    FindButton("Save binding").onClick.Invoke();
    panel.Refresh();
    Check(!Page("EDIT BINDING").activeInHierarchy && !Page("CONTROLLER BUTTON").activeInHierarchy,
        "A profile change cancels stale physical-button and edit contexts");
    Check(bindings.Get(ControllerActionId.WeaponRelease).Hand == before.Hand && bindings.Get(ControllerActionId.WeaponRelease).Button == before.Button,
        "Stale save cannot write the newly active controller preset");
    Check(!Control("Left controller", "Top").activeSelf && !Control("Right controller", "Shoulder").activeSelf,
        "Touch hides unsupported Frame controls");
    Check(!Control("Right controller", "Menu").GetComponent<Button>().interactable &&
        Control("Right controller", "Menu").transform.children.Any(t => t.gameObject.Has<Text>() && t.gameObject.GetComponent<Text>().text == "System"),
        "Touch right system button is clearly unavailable");
    ModConfiguration.Instance.MotionControls.LeftHanded.Value = true;
    panel.Refresh();
    ClickControl("Left controller", "Primary");
    Check(Texts("CONTROLLER BUTTON").Any(t => t.Contains("LEFT · X") && t.Contains("Missile / weapon release")),
        "Changing handedness moves stick actions to physical left X in the diagram");
    Click("Edit · Missile / weapon release");
    Click("Save binding");
    Check(bindings.Get(ControllerActionId.WeaponRelease).Hand == ControllerHandRole.Stick, "Saving an existing diagram binding preserves handedness-relative Stick semantics");
    Click("Back");
    ClickControl("Left controller", "StickClick");
    Click("More actions");
    Check(!FindButton("Assign · Map / respawn").interactable && !FindButton("Assign · View menu").interactable,
        "Free thumbstick click remains reserved for wheel rather than map/View rebinding");
    Check(Texts("CONTROLLER BUTTON").Any(t => t.Contains("Held click is editable; free click stays the wheel")), "Click detail explains fixed free versus editable held behavior");
    Click("Previous actions");
    Check(FindButton("Edit · Select target").interactable, "Held stick-click target selection remains editable");
    Click("Back");
    ClickControl("Left controller", "Grip");
    Check(Texts("CONTROLLER BUTTON").Any(t => t.Contains("HOLD / TOGGLE")) &&
        !GameObject.All.Any(g => Within(g, Page("CONTROLLER BUTTON")) && g.activeInHierarchy && g.Has<Button>()),
        "Grip detail explains its fixed function and offers no rebind actions");
    Click("Bindings");
    CheckLayoutReview(true);
    Click("Done");
    Check(closes == 1, "Native Settings host has an explicit Done callback independent of cockpit state");

    // Create the same panel under a second host, as the View menu does.
    host.SetActive(false);
    host = new GameObject("Cockpit View host");
    var viewCloses = 0;
    panel = new ControllerBindingPanel(host.transform, new Font(), () => viewCloses++);
    panel.Refresh();
    Check(Page("CONTROLLER BINDINGS").activeInHierarchy, "Cockpit host opens directly on the same binding choices");
    ModConfiguration.Instance.MotionControls.LeftHanded.Value = false;
    panel.Refresh();
    CheckLayoutReview(false);
    Click("Menu, map & view");
    Click("Map target cancel\nL · Y");
    Check(Texts("EDIT BINDING").Any(text => text.Contains("Full map")), "Map target cancel has a full-map context in the action editor");
    Click("Leave unassigned");
    Click("Save binding");
    Check(bindings.Get(ControllerActionId.MapCancel).Button == ControllerButton.None && bindings.TouchPreset == TouchLayout.Custom,
        "Manually clearing map cancel marks this layout custom");
    Click("Bindings");
    Click("Undo last change");
    Click("Menu, map & view");
    Click("View menu\nL · Menu");
    Check(Page("EDIT BINDING").activeInHierarchy, "Action-list entry still opens the same editor after refactoring");
    Click("Leave unassigned");
    Click("Save binding");
    Check(bindings.Get(ControllerActionId.WristMenu).Button == ControllerButton.None, "Existing action editor can still unassign via real binding service");
    Click("Bindings");
    Click("Undo last change");
    Check(bindings.Get(ControllerActionId.WristMenu).Button == ControllerButton.Menu, "Undo restores View menu after unassignment");
    CheckUnavailable();
    CheckStaleReview();
    CheckCustomLayout();
    CheckResetFrame();
    Click("Done");
    Check(viewCloses == 1 && closes == 1, "Hosts keep their own navigation and close callbacks");
    Console.WriteLine($"Controller diagram UI checks passed: {checks} assertions (actual shared UI callbacks and BepInEx binding persistence; Unity UI doubles, no rendering).");

    GameObject Page(string name) => GameObject.All.Single(g => g.name == name && Within(g, host));
    GameObject Control(string hand, string name) => GameObject.All.Single(g => g.name == name && g.transform.parent?.gameObject.name == hand && Within(g, host));
    IEnumerable<string> Texts(string page) => GameObject.All.Where(g => Within(g, Page(page)) && g.activeInHierarchy && g.Has<Text>()).Select(g => g.GetComponent<Text>().text);
    Button FindButton(string text) => GameObject.All.Where(g => Within(g, host) && g.activeInHierarchy && g.Has<Button>()).Single(g =>
        g.transform.children.Any(t => t.gameObject.Has<Text>() && t.gameObject.GetComponent<Text>().text == text)).GetComponent<Button>();
    void Click(string text)
    {
        panel.Refresh();
        var button = FindButton(text);
        if (button.interactable)
            button.onClick.Invoke();
        panel.Refresh();
    }
    void CheckLayoutReview(bool left)
    {
        const string classic = "Classic\nSeparate guns", compact = "Compact\nDedicated map";
        Check(Texts("CONTROLLER BINDINGS").Contains("Touch / Quest · Classic") && !FindButton(classic).interactable && FindButton(compact).interactable,
            "Landing names and highlights the active Touch layout, with a direct choice of the alternative");
        CheckLandingBounds();
        Click(compact);
        CheckLandingBounds();
        var details = Texts("TOUCH LAYOUT").ToArray();
        Check(details.Contains("Touch · Classic → Compact") && details.Any(t => t.Contains("Select guns to strafe")) &&
            details.Contains("Guns") && details.Contains("Weapon release") && details.Count(t => t == "Unassigned") >= 2 &&
            details.Contains("Fire selected") && details.Contains("Grip or primary") && details.Contains("Grip only"),
            "Compact preview covers lost gun and release shortcuts, selected trigger and map orders");
        Check(details.Contains(left ? "Stick L · X" : "Stick R · A") && details.Contains(left ? "Throttle R · B" : "Throttle L · Y") &&
            details.Contains(left ? "Stick L · Y" : "Stick R · B"), "Before and after show the actual handedness of map and cancel");
        Check(bindings.TouchPreset == TouchLayout.Classic, "Review never mutates the active preset");
        Click("Keep my bindings");
        Check(bindings.TouchPreset == TouchLayout.Classic, "Cancel leaves the layout untouched");
        Click(compact);
        Click("Apply Compact");
        Check(bindings.TouchPreset == TouchLayout.Compact && !bindings.AllowPrimaryOrder && !FindButton(compact).interactable,
            "Confirmed Compact commits the complete layout and updates its highlight");
        Click("Undo last change");
        Check(bindings.TouchPreset == TouchLayout.Classic && bindings.AllowPrimaryOrder, "One undo restores Classic and the order shortcut");
        Click(compact);
        Click("Apply Compact");
        Click("Visual controller diagram");
        ClickControl(left ? "Left controller" : "Right controller", "Primary");
        Check(Texts("CONTROLLER BUTTON").Any(t => t.Contains("Map / respawn · free or gripped")), "Compact map diagram explains the dedicated button");
        Click("Back");
        ClickControl(left ? "Left controller" : "Right controller", "Secondary");
        Check(Texts("CONTROLLER BUTTON").Any(t => t.Contains("Map target cancel · full map only") &&
            t.Contains("Unselect latest target · gripped")), "Diagram explains both contexts for the same secondary button");
        Click("Bindings");
        Click(classic);
        Check(Texts("TOUCH LAYOUT").Contains("Touch · Compact → Classic") && Texts("TOUCH LAYOUT").Any(t => t.Contains("Let go of the stick")),
            "Classic has its own reverse preview including the free-hand map tradeoff");
        Click("Apply Classic");
        Check(bindings.TouchPreset == TouchLayout.Classic, "Choosing Classic also requires confirmation");
        Click("Undo last change");
        Check(bindings.TouchPreset == TouchLayout.Compact, "One undo restores Compact");
        Click(classic);
        Click("Apply Classic");
    }

    void CheckUnavailable()
    {
        TrackedControllers.RightUnavailable = 1 << (int)ControllerButton.Primary;
        TrackedControllers.LeftUnavailable = 1 << (int)ControllerButton.Trigger;
        panel.Refresh();
        Check(Texts("CONTROLLER BINDINGS").Any(t => t.Contains("Blocked")), "Missing controller controls raise a repair notice on the landing screen");
        Click("Compact\nDedicated map");
        Check(Texts("TOUCH LAYOUT").Contains("R · A missing") && Texts("TOUCH LAYOUT").Contains("L · Trigger missing") &&
            Texts("TOUCH LAYOUT").Contains("Wheel / air brake"), "Review identifies unavailable inputs, including unchanged essential controls");
        Click("Keep my bindings");
        Click("Visual controller diagram");
        ClickControl("Right controller", "Primary");
        Check(!Control("Right controller", "Primary").GetComponent<Button>().interactable &&
            Texts("CONTROLLER DIAGRAM").Contains("Unavailable"), "A missing button is labelled and cannot start an edit in the diagram");
        Click("Bindings");
        Click("Weapons & targets");
        Click("Missile / weapon release\nBlocked · R · A");
        Check(!FindButton("✓ A").interactable && !FindButton("Save binding").interactable,
            "An unavailable binding can be reviewed and repaired but not re-saved");
        TrackedControllers.RightUnavailable = TrackedControllers.LeftUnavailable = 0;
        panel.Refresh();
        Check(!Page("EDIT BINDING").activeInHierarchy && bindings.TouchPreset == TouchLayout.Classic &&
            bindings.ConflictSummary.Length == 0, "Changing capabilities clears stale reviews and restores valid saved inputs");
        Click("Bindings");
    }

    void CheckStaleReview()
    {
        Click("Compact\nDedicated map");
        var apply = FindButton("Apply Compact");
        ModConfiguration.Instance.MotionControls.LeftHanded.Value = true;
        apply.onClick.Invoke();
        panel.Refresh();
        Check(bindings.TouchPreset == TouchLayout.Classic && Page("CONTROLLER BINDINGS").activeInHierarchy,
            "Hand switch after preview cannot apply the stale layout even before refresh");
        Click("Compact\nDedicated map");
        TrackedControllers.Left = ControllerHardwareProfile.Touch;
        apply.onClick.Invoke();
        panel.Refresh();
        Check(bindings.TouchPreset == TouchLayout.Classic && Page("CONTROLLER BINDINGS").activeInHierarchy,
            "Reconnecting a controller invalidates the pending layout");
        TrackedControllers.Left = ControllerHardwareProfile.Unknown;
        panel.Refresh();
        Click("Visual controller diagram");
        ClickControl("Right controller", "Primary");
        Click("Assign · Missile / weapon release");
        Click("Save binding");
        var replace = FindButton("Replace assignments");
        ModConfiguration.Instance.MotionControls.LeftHanded.Value = false;
        replace.onClick.Invoke();
        panel.Refresh();
        Check(bindings.TouchPreset == TouchLayout.Classic && !Page("SHARED BUTTON").activeInHierarchy &&
            !Page("EDIT BINDING").activeInHierarchy, "Switching hands never replaces an unreviewed assignment");
        Click("Bindings");
        Click("Compact\nDedicated map");
        bindings.Set(ControllerActionId.Gear, new(ControllerButton.Primary, ControllerHandRole.Left));
        apply.onClick.Invoke();
        panel.Refresh();
        Check(bindings.TouchPreset == TouchLayout.Custom && bindings.Get(ControllerActionId.Gear).Button == ControllerButton.Primary &&
            Texts("CONTROLLER BINDINGS").Any(t => t.Contains("Blocked") && t.Contains("Landing gear") && t.Contains("Countermeasures")),
            "A concurrent binding change cancels the preview and identifies both conflicting actions");
        Click("Flight & defense");
        Check(Texts("FLIGHT & DEFENSE").Any(t => t.Contains("Landing gear") && t.Contains("Blocked")),
            "Suppressed actions remain discoverable and editable");
        Click("Bindings");
    }

    void CheckCustomLayout()
    {
        foreach (var action in ControllerBindingDefaults.Actions)
            bindings.Set(action, new ControllerActionBinding(ControllerButton.Primary, ControllerHandRole.Left));
        panel.Refresh();
        var before = ControllerBindingDefaults.Actions.Select(bindings.Get).ToArray();
        Click("Compact\nDedicated map");
        CheckLandingBounds();
        Check(!FindButton("Apply Compact").interactable, "Review all displaced assignments before replacing a large custom layout");
        FindButton("Apply Compact").onClick.Invoke();
        Check(bindings.TouchPreset == TouchLayout.Custom, "A premature confirmation cannot apply unseen replacements");
        var pages = 1;
        var changes = Texts("TOUCH LAYOUT").ToList();
        while (FindButton("Next").interactable && pages++ < 5)
        {
            Click("Next");
            CheckLandingBounds();
            changes.AddRange(Texts("TOUCH LAYOUT"));
        }
        Check(pages == 3 && changes.Contains("Landing gear") && changes.Contains("Zoom view") && changes.Contains("Map target cancel") &&
            changes.Count(t => t == "L · X") == before.Length, "Every displaced custom button appears across the same review page");
        Click("Apply Compact");
        Check(bindings.TouchPreset == TouchLayout.Compact, "Layout confirmation clears displaced custom actions together");
        Click("Undo last change");
        Check(ControllerBindingDefaults.Actions.Select(bindings.Get).SequenceEqual(before), "One undo restores every prior hand, button and blocked assignment");
    }

    void CheckResetFrame()
    {
        bindings.Profile.Value = ControllerBindingProfile.Frame;
        bindings.Set(ControllerActionId.Guns, new(ControllerButton.None, ControllerHandRole.Stick));
        panel.Refresh();
        Click("Restore defaults…");
        Click("Restore defaults");
        Check(bindings.Get(ControllerActionId.Guns).Button == ControllerButton.Trigger && bindings.TouchPreset == TouchLayout.Custom,
            "Frame-only restore leaves the custom Touch bank intact");
        Click("Undo last change");
        Check(bindings.Get(ControllerActionId.Guns).Button == ControllerButton.None, "One-step undo also covers the Frame reset");
    }

    void CheckLandingBounds()
    {
        var root = Page("Visual controller bindings");
        var visible = GameObject.All.Where(g => Within(g, root) && g.activeInHierarchy &&
            (g.Has<Button>() || g.Has<Text>() && !g.transform.parent.gameObject.Has<Button>())).ToArray();
        var rects = visible.Select(g => Bounds(g, root)).ToArray();
        Check(rects.All(b => b.left >= -260 && b.right <= 260 && b.bottom > -254.5f && b.top <= 206),
            "Layout summaries, confirm buttons and shared navigation fit both hosts");
        for (var i = 0; i < rects.Length; i++)
            for (var j = i + 1; j < rects.Length; j++)
                Check(Separate(rects[i], rects[j]), "Layout choices and review cells never overlap each other or navigation");
    }
    ControllerDiagramActivityRing Ring(string hand, string control) => GameObject.All.Single(g => Within(g, host) && g.name == control + " live ring" && g.transform.parent.gameObject.name == hand).GetComponent<ControllerDiagramActivityRing>();
    GameObject Tab(bool left) => GameObject.All.Single(g => g.name == (left ? "Left tab" : "Right tab") && Within(g, host));
    void ClickControl(string hand, string name)
    {
        Tab(hand == "Left controller").GetComponent<Button>().onClick.Invoke();
        panel.Refresh();
        var button = Control(hand, name).GetComponent<Button>();
        if (button.interactable)
            button.onClick.Invoke();
        panel.Refresh();
    }
    void CheckArtwork()
    {
        var page = Page("CONTROLLER DIAGRAM");
        var images = GameObject.All.Where(g => Within(g, page) && g.activeInHierarchy && g.Has<RawImage>()).ToArray();
        Check(images.Length == (bindings.EffectiveProfile == ControllerBindingProfile.Frame ? 2 : 1), "Selected hand uses original Frame views or supplied Touch crop");
        foreach (var image in images)
        {
            var raw = image.GetComponent<RawImage>();
            Check(raw.texture is Texture2D t && t.width > 200 && t.height > 200, "Real embedded PNG resource is present");
            var uv = raw.uvRect;
            Check(uv.x >= 0 && uv.y >= 0 && uv.x + uv.width <= 1.0001f && uv.y + uv.height <= 1.0001f, "Artwork crop stays within original image");
        }
        var controls = GameObject.All.Where(g => Within(g, page) && g.activeInHierarchy && g.Has<Button>() && g.transform.parent.gameObject.name.EndsWith("controller")).ToArray();
        var bounds = controls.Select(g => Bounds(g, page)).ToArray();
        Check(bounds.All(b => b.left >= -260 && b.right <= 260 && b.bottom >= -155 && b.top <= 155), "Callouts fit the area above instructions/navigation");
        for (var i = 0; i < bounds.Length; i++)
        {
            foreach (var image in images)
                Check(Separate(bounds[i], Bounds(image, page)), "All binding callouts remain outside controller artwork");
            for (var j = i + 1; j < bounds.Length; j++)
                Check(Separate(bounds[i], bounds[j]), "Callout hit targets do not overlap");
        }
        if (images.Length > 1)
            Check(Separate(Bounds(images[0], page), Bounds(images[1], page)), "Main and trigger views do not overlap");
        if (bindings.EffectiveProfile == ControllerBindingProfile.Touch)
            Check(GameObject.All.Any(g => Within(g, page) && g.activeInHierarchy && g.name == "Touch artwork light card" && g.GetComponent<Image>().color.r > .9f), "Black Touch line art has a plain light backing");
        var leaders = GameObject.All.Single(g => Within(g, page) && g.activeInHierarchy && g.Has<ControllerDiagramLeaders>()).GetComponent<ControllerDiagramLeaders>();
        var segments = (List<(Vector2 from, Vector2 to)>)typeof(ControllerDiagramLeaders).GetField("_segments", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(leaders)!;
        Check(segments.Count == controls.Length, "Each visible physical control has exactly one leader");
        for (var i = 0; i < segments.Count; i++)
            for (var j = i + 1; j < segments.Count; j++)
                Check(!Intersects(segments[i], segments[j]), "Actual rendered label leaders have no segment intersections across either bank");
        Check(Debug.Warnings.Count == 0, "No missing controller artwork resource warnings");
    }
    bool Intersects((Vector2 from, Vector2 to) first, (Vector2 from, Vector2 to) second)
    {
        static float Cross(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
        var a = Cross(first.from, first.to, second.from);
        var b = Cross(first.from, first.to, second.to);
        var c = Cross(second.from, second.to, first.from);
        var d = Cross(second.from, second.to, first.to);
        if (a * b < -.00001f && c * d < -.00001f)
            return true;
        // Also reject collinear overlap, not only transverse crossings.
        if (MathF.Abs(a) < .00001f && MathF.Abs(b) < .00001f)
            return Math.Max(Math.Min(first.from.x, first.to.x), Math.Min(second.from.x, second.to.x)) <
                Math.Min(Math.Max(first.from.x, first.to.x), Math.Max(second.from.x, second.to.x)) - .001f &&
                Math.Max(Math.Min(first.from.y, first.to.y), Math.Min(second.from.y, second.to.y)) <=
                Math.Min(Math.Max(first.from.y, first.to.y), Math.Max(second.from.y, second.to.y)) + .001f;
        return false;
    }
    bool Separate((float left, float right, float bottom, float top) a, (float left, float right, float bottom, float top) b) => a.right <= b.left || b.right <= a.left || a.top <= b.bottom || b.top <= a.bottom;
    object Preview(ControllerBindingProfile profile, bool left)
    {
        var page = Page("CONTROLLER DIAGRAM");
        var parts = new List<object>();
        foreach (var g in GameObject.All.Where(g => Within(g, page) && g.activeInHierarchy))
        {
            var b = Bounds(g, page);
            var rect = new[] { b.left, b.bottom, b.right - b.left, b.top - b.bottom };
            if (g.Has<RawImage>())
            {
                var image = g.GetComponent<RawImage>();
                var uv = image.uvRect;
                parts.Add(new
                {
                    kind = "art",
                    rect,
                    file = image.texture!.name,
                    uv = new[] { uv.x, uv.y, uv.width, uv.height }
                });
            }
            if (g.Has<Image>() && g.GetComponent<Image>().enabled)
            {
                var c = g.GetComponent<Image>().color;
                parts.Add(new
                {
                    kind = "box",
                    rect,
                    color = new[] { c.r, c.g, c.b, c.a }
                });
            }
            if (g.Has<ControllerDiagramActivityRing>() && g.GetComponent<ControllerDiagramActivityRing>().enabled)
            {
                var c = g.GetComponent<ControllerDiagramActivityRing>().color;
                parts.Add(new
                {
                    kind = "ring",
                    rect,
                    color = new[] { c.r, c.g, c.b, c.a }
                });
            }
            if (g.Has<Text>())
            {
                var t = g.GetComponent<Text>();
                parts.Add(new
                {
                    kind = "text",
                    rect,
                    text = t.text,
                    size = t.fontSize
                });
            }
            if (g.Has<ControllerDiagramLeaders>())
            {
                var segments = (List<(Vector2 from, Vector2 to)>)typeof(ControllerDiagramLeaders).GetField("_segments", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(g.GetComponent<ControllerDiagramLeaders>())!;
                foreach (var segment in segments)
                    parts.Add(new
                    {
                        kind = "line",
                        a = new[] { segment.from.x, segment.from.y },
                        b = new[] { segment.to.x, segment.to.y }
                    });
            }
        }
        return new
        {
            profile = profile.ToString(),
            left,
            parts
        };
    }
    bool Within(GameObject value, GameObject ancestor)
    {
        for (var t = value.transform; t != null; t = t.parent)
            if (t.gameObject == ancestor)
                return true;
        return false;
    }
    (float left, float right, float bottom, float top) Bounds(GameObject value, GameObject ancestor)
    {
        var x = 0f;
        var y = 0f;
        var size = ((RectTransform)value.transform).sizeDelta;
        for (var t = value.transform; t != ancestor.transform; t = t.parent)
        {
            x += ((RectTransform)t).anchoredPosition.x;
            y += ((RectTransform)t).anchoredPosition.y;
        }
        return (x - size.x * .5f, x + size.x * .5f, y - size.y * .5f, y + size.y * .5f);
    }
    void Check(bool pass, string message)
    {
        if (!pass)
            throw new Exception(message);
        checks++;
    }
}
finally { Directory.Delete(directory, true); }
