using System.Reflection;
using NOVR;
using NOVR.MotionControls;
using NOVR.VrUi.HarmonyPatches;
using UnityEngine;

internal static class MapChecks
{
    internal static int Run()
    {
        var checks = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            checks++;
        }
        static MethodInfo Hook(string name, string method) =>
            typeof(ControllerMapPatch).GetNestedType(name, BindingFlags.NonPublic)!
                .GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!;
        var prefix = Hook("MapControls", "Prefix");
        var finish = Hook("MapControls", "Finalizer");
        var click = Hook("MapRightClickOrderPatch", "Postfix");
        var shift = Hook("MapShiftChainPatch", "Postfix");
        static bool Button(MethodInfo hook, object key, bool native = false)
        {
            object[] args = { key, native };
            hook.Invoke(null, args);
            return (bool)args[1];
        }

        var s = new CursorScene();
        s.Scene.EnableLeft();
        s.Scene.Slider.gameObject.activeSelf = false;
        s.Scene.Left.HasAxis = s.Scene.Right.HasAxis = true;
        var map = s.Scene.Background.gameObject.AddComponent<DynamicMap>();
        map.mapBackground = s.Scene.Background;
        map.mapImage = new GameObject("Terrain");
        map.mapImage.transform.position = s.Scene.Background.transform.position;
        SceneSingleton<DynamicMap>.i = map;
        DynamicMap.mapMaximized = true;
        GameManager.gameState = GameState.SinglePlayer;
        CursorManager.Flags = CursorFlags.Map;
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
        s.Frame();
        Check(s.Cursor.IsControllerPointer && s.Cursor.IsActive, "Full map retains its pointer through a locked desktop cursor transition");
        CursorManager.Flags |= CursorFlags.Loading;
        s.Frame();
        Check(!s.Cursor.IsActive, "A stale maximized flag cannot activate the map pointer over a loading screen");
        CursorManager.Flags = CursorFlags.Map;
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
        var friendly = new UnitMapIcon { unit = new Vehicle() };
        var hostile = new UnitMapIcon { unit = new Vehicle { NetworkHQ = FactionMode.Enemy } };
        map.selectedIcons.Add(hostile);
        Check(!ControllerMapPatch.CanCommand(map) && !ControllerMapPatch.HasCommandSelection(map), "A target is not a command selection");
        map.selectedIcons.Add(friendly);
        Check(!ControllerMapPatch.CanCommand(map) && ControllerMapPatch.HasCommandSelection(map), "A later friendly protects the selection but cannot lead a native command");
        map.selectedIcons.Reverse();
        Check(ControllerMapPatch.CanCommand(map), "A live commandable friendly at the head of the list accepts orders");
        friendly.unit.disabled = true;
        Check(!ControllerMapPatch.CanCommand(map) && !ControllerMapPatch.HasCommandSelection(map), "Disabled units are ineligible");
        friendly.unit.disabled = false;

        var pan = Vector2.zero;
        (bool order, bool append) Frame(float grip = 0, bool primary = false, float append = 0, float trigger = 0)
        {
            Time.frameCount++;
            s.Scene.Right.Grip = grip;
            s.Scene.Right.Primary = primary;
            s.Scene.Left.Grip = append;
            s.Frame(trigger);
            object?[] args = { map, pan, null };
            prefix.Invoke(null, args);
            pan = (Vector2)args[1]!;
            var order = Button(click, 1);
            Check(!Button(click, 1) && Button(click, 1, true), "One injected right-click maximum and native input always survives");
            var chaining = Button(shift, KeyCode.LeftShift);
            finish.Invoke(null, null);
            Check(!Button(shift, KeyCode.LeftShift), "Shift cannot escape native MapControls");
            return (order, chaining);
        }

        s.Scene.Aim(false, map.mapImage.transform.position);
        s.Scene.Aim(true, map.mapImage.transform.position);
        Check(Frame(1, true, 1) == (false, false), "Held entry inputs remain silent");
        Frame();
        Check(Frame(1, true, 1) == (true, true) && InteractionHaptics.Orders == 1, "Classic combined aliases deliver one chained order and one pulse");
        Frame();
        s.Scene.Slider.gameObject.activeSelf = true;
        Check(Frame(1, true, 1) == (false, false), "Overlay UI suppresses both order and modifier");
        s.Scene.Slider.gameObject.activeSelf = false;
        Check(!Frame(1).order, "Dragging off the panel cannot start an order");
        Frame();
        ModConfiguration.Instance.ControllerBindings.AllowPrimaryOrder = false;
        Check(!Frame(primary: true).order, "Compact disables the primary order alias");
        Frame();
        Check(Frame(1).order, "Compact keeps grip orders");
        Frame();
        map.mapImage.transform.position = new(2, 0, 3);
        Check(!Frame(1).order, "The map backing outside terrain cannot accept orders");
        map.mapImage.transform.position = s.Scene.Background.transform.position;
        Frame();
        CursorManager.Flags |= CursorFlags.Dialogue;
        Check(!Frame(1).order, "A modal shields the map");
        CursorManager.Flags = CursorFlags.Map;
        Frame();
        s.Scene.Right.Axis = new(0, 1);
        s.Scene.Left.Axis = new(1, 0);
        Frame();
        Check(map.GetZoomLevel() > 2 && pan.x > 0 && pan.y == 0, "Right laser zooms, opposite stick pans");
        var scale = map.GetZoomLevel();
        var previous = pan;
        s.Scene.Left.Trigger = 1;
        Frame();
        s.Scene.Left.Trigger = 0;
        Frame();
        Check(s.Cursor.PointerHandLeft && pan == previous && map.GetZoomLevel() == scale, "Changing lasers with both sticks deflected waits for neutral");
        s.Scene.Left.Axis = s.Scene.Right.Axis = default;
        Frame();
        s.Scene.Left.Axis = new(0, 1);
        s.Scene.Right.Axis = new(0, 1);
        Frame();
        Check(pan.y > 0 && map.GetZoomLevel() > scale, "Left laser zooms and the right hand pans after neutral");
        return checks;
    }
}
