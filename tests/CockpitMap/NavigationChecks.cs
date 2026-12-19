using NOVR.VrUi.SpecialBehavior;
using UnityEngine;

internal static class NavigationChecks
{
    internal static int Run()
    {
        var count = 0;
        void Check(bool condition, string why)
        {
            if (!condition)
                throw new Exception(why);
            count++;
        }
        void Near(float a, float b, string why) => Check(Math.Abs(a - b) < .002f, why);
        void Near3(Vector3 a, Vector3 b, string why) => Check((a - b).sqrMagnitude < .00001f, why);
        using (var f = new Fixture())
        {
            var image = f.Map.mapImage.transform;
            image.localRotation = Quaternion.Euler(0, 0, 57);
            image.localPosition = new(20, -40, 0);
            var originalPosition = image.localPosition;
            var originalRotation = image.localRotation;
            var originalScale = image.localScale;
            f.Slot.localPosition = new(17, -9, 2);
            f.Slot.localRotation = Quaternion.Euler(20, 35, 17);
            f.Slot.localScale = Vector3.one * .003f;
            f.Tick();
            Check(CockpitHudWidgets.Content["map"] && f.Map.transform.parent == f.Slot, "Live map occupies the current viewport");
            var center = image.InverseTransformPoint(f.Slot.TransformPoint(f.Slot.rect.center));
            Check(CockpitMapNavigation.TryCenter(f.Map), "Ownship centering consumes the owned map callback");
            Check(!CockpitMapNavigation.TryCenter(new GameObject("other map").AddComponent<DynamicMap>()), "Unowned map is never intercepted");
            f.Map.NativeZoom(2.6f);
            Near(f.Map.GetZoomLevel(), 2.6f, "Borrowed map accepts native zoom updates");
            Near3(center, image.InverseTransformPoint(f.Slot.TransformPoint(f.Slot.rect.center)), "Zoom keeps ownship centered");
            Check(f.Map.Changes == 1, "Zoom keeps native change-event path");
            f.Slot.sizeDelta = new(440, 220);
            f.Tick();
            Near3(center, image.InverseTransformPoint(f.Slot.TransformPoint(f.Slot.rect.center)), "Live rectangular resize keeps ownship centered");
            Near(f.Map.transform.localScale.x, f.Map.transform.localScale.y, "Rectangular crop does not stretch terrain or icons");
            Near(((RectTransform)f.Map.transform).rect.width * f.Map.transform.localScale.x, 440, "Rectangular crop fills entire width");
            Near(((RectTransform)f.Map.transform).rect.height * f.Map.transform.localScale.y, 220, "Rectangular crop fills entire height");
            var before = image.localPosition;
            CockpitMapNavigation.TrySetZoom(f.Map, float.NaN);
            CockpitMapNavigation.TrySetZoom(f.Map, float.PositiveInfinity);
            Near3(before, image.localPosition, "Invalid zoom cannot corrupt map position");
            Near(f.Map.GetZoomLevel(), 2.6f, "Invalid zoom cannot corrupt map scale");
            f.Map.NativeZoom(40);
            Near(f.Map.GetZoomLevel(), 12, "Cockpit zoom respects upper native-safe bound");
            f.Map.NativeZoom(0);
            Near(f.Map.GetZoomLevel(), 1, "Cockpit zoom respects lower bound");
            CockpitMapWidget.ReleaseAll();
            Check(!CockpitMapNavigation.TryCenter(f.Map) && !CockpitMapNavigation.TrySetZoom(f.Map, 5) &&
                f.Map.transform.parent == f.Parent, "Release clears navigation and viewport ownership");
            Near3(image.localPosition, originalPosition, "Release restores native image position");
            Check(image.localRotation == originalRotation, "Release restores native image heading");
            Near3(image.localScale, originalScale, "Release restores native image zoom scale");
            Near(f.Map.GetZoomLevel(), 2, "Release restores native zoom state before full map opens");
            Check(((RectTransform)f.Map.mapBackground.transform).sizeDelta == new Vector2(320, 320), "Release restores original clipping/background dimensions");
        }
        using (var f = new Fixture())
        {
            var aircraft = GameManager.Aircraft!;
            aircraft.transform.position = new(235, 80, -420);
            aircraft.transform.rotation = Quaternion.Euler(22, 63, -31);
            GlobalPositions.Origin = new(23000, 0, -17000);
            f.Map.mapDisplayFactor = .012f;
            var camera = new GameObject("world camera").AddComponent<CameraStateManager>();
            camera.transform.position = new(800, 150, 950);
            SceneSingleton<CameraStateManager>.i = camera;
            var head = new GameObject("VR head").AddComponent<Camera>();
            head.transform.rotation = Quaternion.Euler(0, -78, 0);
            NOVR.APIBus.MainCamera = head;
            f.Map.viewIndicator = new GameObject("view indicator");
            f.Map.viewIndicator.transform.SetParent(f.Map.mapImage.transform, false);
            f.Slot.localPosition = new(17, -9, 2);
            f.Slot.localRotation = Quaternion.Euler(20, 35, 17);
            f.Slot.localScale = Vector3.one * .003f;
            f.Slot.sizeDelta = new(440, 220);
            f.Slot.pivot = new(.2f, .6f);
            f.Map.mapBackground.transform.localRotation = Quaternion.Euler(0, 0, -31);
            f.Map.mapBackground.transform.localScale = Vector3.one * 1.4f;
            var image = f.Map.mapImage.transform;
            Vector3 OwnshipMapPoint()
            {
                var position = aircraft.GlobalPosition().AsVector3() * f.Map.mapDisplayFactor;
                return new(position.x, position.z, 0);
            }
            Vector3 OwnshipPanelPoint() => f.Slot.InverseTransformPoint(image.TransformPoint(OwnshipMapPoint()));
            void Centered(string why) => Near3(OwnshipPanelPoint(), f.Slot.rect.center, why);
            void HeadingUp(string why)
            {
                var forward = aircraft.transform.forward;
                var panelForward = f.Slot.InverseTransformVector(image.TransformVector(new(forward.x, forward.z, 0)));
                Near(panelForward.x, 0, why + " horizontal component");
                Check(panelForward.y > 0, why + " forward points up");
                Near(panelForward.z, 0, why + " stays in panel plane");
            }
            f.Tick();
            Centered("Fresh borrowed map centers exact global ownship, not camera or 4 km ahead");
            HeadingUp("Follow heading respects tilted panel and rotated native ancestors");
            aircraft.transform.position += new Vector3(120, 5, 80);
            f.Map.NativeZoom(3.5f);
            Centered("Zoom centers on the latest ownship position immediately");
            HeadingUp("Zoom preserves aircraft heading");
            var zoom = f.Map.GetZoomLevel();
            var scale = image.localScale;
            var events = f.Map.Changes;
            f.Tick();
            Near(zoom, f.Map.GetZoomLevel(), "Follow retains chosen map zoom");
            Near3(scale, image.localScale, "Follow preserves map scale");
            Check(events == f.Map.Changes, "Following does not issue a zoom change event");
            var heading = image.rotation;
            var position = image.position;
            head.transform.rotation = Quaternion.Euler(11, 152, 20);
            camera.transform.position += new Vector3(300, 50, -400);
            Check(CockpitMapNavigation.TryCenter(f.Map), "Owned native center callback maintains ownship-follow");
            Centered("Head and camera motion do not move map center away from aircraft");
            Near3(position, image.position, "Head motion does not introduce lookahead or offset");
            Near3(heading * Vector3.up, image.rotation * Vector3.up, "Head motion cannot rotate the map");
            var cameraGlobal = camera.transform.position.ToGlobalPosition().AsVector3() * f.Map.mapDisplayFactor;
            Near3(f.Map.viewIndicator.transform.localPosition, new(cameraGlobal.x, cameraGlobal.z, 0), "View indicator remains at its native global camera position");
            aircraft.transform.position += new Vector3(120, 30, 240);
            aircraft.transform.rotation = Quaternion.Euler(-15, -122, 27);
            Check(CockpitMapNavigation.TryCenter(f.Map), "Moving aircraft remains owned by follow callback");
            Centered("Map follows moving aircraft");
            HeadingUp("Aircraft heading updates in panel space");
            position = image.position;
            heading = image.rotation;
            var shift = new Vector3(10000, 0, -8000);
            GlobalPositions.Origin += shift;
            aircraft.transform.position -= shift;
            camera.transform.position -= shift;
            f.Tick();
            Centered("Floating-origin shift preserves global ownship centering");
            Near3(position, image.position, "Floating-origin shift leaves visible map position continuous");
            Near3(heading * Vector3.up, image.rotation * Vector3.up, "Floating-origin shift leaves map heading continuous");
            f.Slot.sizeDelta = new(220, 400);
            f.Slot.localRotation = Quaternion.Euler(-15, 10, -24);
            f.Tick();
            Centered("Follow remains centered after live rectangular resize and panel move");
            HeadingUp("Follow tracks the new panel plane");
            f.Slot.localPosition += new Vector3(.18f, -.07f, .08f);
            aircraft.transform.position += new Vector3(350, 0, 170);
            aircraft.transform.rotation = Quaternion.Euler(0, 40, 0);
            CockpitMapNavigation.TryCenter(f.Map);
            Centered("Layout editing keeps the moving aircraft centered");
            HeadingUp("Layout editing keeps current heading");
            position = image.position;
            heading = image.rotation;
            DynamicMap.mapMaximized = true;
            aircraft.transform.position += new Vector3(250, 0, 50);
            Check(!CockpitMapNavigation.TryCenter(f.Map), "Fullscreen native map is never intercepted by ownship-follow");
            Check(!CockpitMapNavigation.TrySetZoom(f.Map, 5) && f.Map.GetZoomLevel() == zoom, "Fullscreen map keeps native zoom ownership");
            Near3(position, image.position, "Inactive fullscreen ownership cannot mutate native position");
            Near3(heading * Vector3.up, image.rotation * Vector3.up, "Inactive fullscreen ownership cannot mutate native heading");
            DynamicMap.mapMaximized = false;
            CockpitMapWidget.ReleaseAll();
            Check(!CockpitMapNavigation.TryCenter(f.Map), "Disposed map is no longer intercepted");
            UnityEngine.Object.Destroy(camera.gameObject);
            UnityEngine.Object.Destroy(head.gameObject);
        }
        return count;
    }
}
