using System.Reflection;
using System.Text;
using NOVR;
using NOVR.VrUi.HarmonyPatches;
using NOVR.VrUi.SpecialBehavior;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;

internal static class KillFeedChecks
{
    internal static int Run()
    {
        var passed = 0;
        void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
            passed++;
        }
        TextMeshProUGUI Source(string text)
        {
            var label = new GameObject(text, typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            var builder = new StringBuilder(text);
            label.SetText(builder);
            NativeMessageFeedPatch.Postfix(label, builder, true);
            return label;
        }
        var alerts = new GameObject("VR presentation").AddComponent<CockpitAlerts>();
        void Invoke(string name) => typeof(CockpitAlerts).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(alerts, null);
        void Tick()
        {
            Invoke("LateUpdate");
            Application.Render();
            Canvas.Render();
        }
        var hud = SceneSingleton<FlightHud>.i = new GameObject("Flight HUD").AddComponent<FlightHud>();
        var threats = new GameObject("Native warnings", typeof(ThreatList), typeof(CanvasGroup));
        threats.transform.SetParent(hud.transform, false);
        threats.GetComponent<CanvasGroup>().alpha = .72f;
        var camera = SceneSingleton<CameraStateManager>.i = new();
        var chat = new GameObject("Chat").AddComponent<ChatBox>();
        chat.gameObject.SetActive(false);
        var native = Source("First kill");
        var mission = Source("Radio instructions");
        var messages = SceneSingleton<MessageUI>.i = new() { chat = chat, killFeedText = native, messageText = mission };
        var backing = messages.backgroundImage = new GameObject("Chat background").AddComponent<Image>();
        mission.transform.SetParent(backing.transform, false);
        chat.transform.SetParent(backing.transform, false);
        native.transform.SetParent(backing.transform, false);
        XRSettings.enabled = true;
        GameManager.gameState = GameState.Multiplayer;
        CameraStateManager.cameraMode = CameraMode.orbit;
        DynamicMap.mapMaximized = true;
        Invoke("OnEnable");
        Tick();
        Check(native.canvasRenderer.cull && !mission.canvasRenderer.cull && mission.Reads == 0,
            "Only the kill-feed drawing is claimed when joining as a spectator with the map open");
        DynamicMap.mapMaximized = false;
        Tick();
        var root = alerts.GetComponentsInChildren<Canvas>(true).Single();
        Check(root.isActiveAndEnabled && root.worldCamera == APIBus.CockpitHudCamera &&
            !root.GetComponent<CanvasGroup>().blocksRaycasts, "Spectator view displays one non-interactive feed");
        var plane = CockpitHudWidgets.CurrentAircraft = camera.followingUnit = GameManager.Local = new();
        CameraStateManager.cameraMode = CameraMode.cockpit;
        var content = CockpitHudWidgets.Slot = (RectTransform)new GameObject("Kill feed widget", typeof(RectTransform)).transform;
        content.sizeDelta = new Vector2(460, 110);
        Tick();
        var copies = content.GetComponentsInChildren<TextMeshProUGUI>(true);
        Check(CockpitHudWidgets.HasFeed && root.transform.parent == content && copies.Length == 3 &&
            copies[0].text == "First kill" && copies.Skip(1).All(x => x.text == ""), "The cockpit reuses the feed with only native kills");
        var rect = (RectTransform)root.transform;
        Check(rect.sizeDelta.x == 460 && rect.sizeDelta.y == 110 && rect.localScale.x == 1 && rect.localScale.y == 1,
            "The feed fills the catalog's slot without adding another scale factor");
        foreach (var scale in new[] { .65f, 1.5f, 1f })
        {
            HudWidgetProfiles.FactoryDefaults["feed"] = HudWidgetProfiles.FactoryDefaults["feed"] with { TextScale = scale };
            Tick();
            Check(copies.Count(c => c.enabled) == (scale > 1 ? 2 : 3) &&
                copies.Where(c => c.enabled).All(c => MathF.Abs(c.fontSize - 22 * scale) < .001f &&
                    c.rectTransform.sizeDelta.x <= content.sizeDelta.x &&
                    Math.Abs(c.rectTransform.anchoredPosition.y) + c.rectTransform.sizeDelta.y / 2 <= content.sizeDelta.y / 2),
                "The live text slider reflows the feed without spilling outside its cockpit slot");
        }
        Check(!mission.canvasRenderer.cull && mission.Reads == 0 && alerts.transform.childCount == 0 &&
            threats.activeInHierarchy && threats.GetComponent<CanvasGroup>().alpha == .72f,
            "Native warnings, mission messages and chat remain independent without floating alert panels");
        Check(CockpitHudWidgets.Queries.All(id => id == "feed"), "Only the feed slot is requested or marked as populated");
        Check(!backing.canvasRenderer.cull, "HQ text keeps its native backing alongside a mirrored kill");
        messages.messageFeed.NoText = true;
        Tick();
        Check(backing.canvasRenderer.cull && backing.isActiveAndEnabled && !mission.canvasRenderer.cull && mission.Reads == 0,
            "When HQ text expires, only the empty native image and original kills are culled");
        backing.canvasRenderer.cull = false;
        Canvas.Render();
        Check(backing.canvasRenderer.cull, "A layout rebuild cannot reveal the empty backing before draw");
        messages.messageFeed.NoText = false;
        Tick();
        Check(!backing.canvasRenderer.cull, "A new HQ message immediately recovers its backing");
        messages.messageFeed.NoText = true;
        foreach (var context in new[] { "map", "chat", "hidden", "setting" })
        {
            DynamicMap.mapMaximized = context == "map";
            chat.gameObject.SetActive(context == "chat");
            CockpitHudWidgets.Visible = context != "hidden";
            ModConfiguration.Instance.CockpitAlerts.Feed.ValueField = context != "setting";
            Tick();
            Check(!CockpitHudWidgets.HasFeed && copies.All(x => !x.enabled) && native.canvasRenderer.cull &&
                !mission.canvasRenderer.cull, "No duplicate kills or missing native messages during " + context);
            Check(backing.canvasRenderer.cull == (context != "chat"),
                "Only open chat needs the empty HQ backing during " + context);
        }
        ModConfiguration.Instance.CockpitAlerts.Feed.ValueField = true;
        var empty = new StringBuilder();
        native.SetText(empty);
        NativeMessageFeedPatch.Postfix(native, empty, true);
        Tick();
        Tick();
        Check(!root.gameObject.activeSelf && !CockpitHudWidgets.HasFeed && native.canvasRenderer.cull,
            "Empty kill feed sleeps without giving back native ownership");
        var resumed = new StringBuilder("New contact");
        native.SetText(resumed);
        NativeMessageFeedPatch.Postfix(native, resumed, true);
        content.sizeDelta = new Vector2(230, 55);
        Tick();
        Check(root.isActiveAndEnabled && copies[0].text == "New contact" && rect.localScale.x == .5f && native.canvasRenderer.cull,
            "A new line wakes the existing canvas and fits a resized slot on its first frame");
        content.sizeDelta = new Vector2(460, 110);
        var replaced = messages.killFeedText = Source("After respawn");
        var newBacking = messages.backgroundImage = new GameObject("Replacement background").AddComponent<Image>();
        Tick();
        Check(!backing.canvasRenderer.cull && newBacking.canvasRenderer.cull,
            "A replacement message background takes over suppression without leaking the previous lease");
        Check(!native.canvasRenderer.cull && replaced.canvasRenderer.cull && copies.All(c => c.gameObject.Destroyed) &&
            root.GetComponentsInChildren<TextMeshProUGUI>(true).First().text == "After respawn", "Swapping the native feed releases old geometry in one update");
        plane.disabled = true;
        CockpitAlerts.ReleaseWidgetParents();
        CockpitHudWidgets.Slot = null;
        Tick();
        Check(CockpitAlerts.InRecovery && root.transform.parent == alerts.transform && root.isActiveAndEnabled &&
            !CockpitHudWidgets.HasFeed && replaced.canvasRenderer.cull, "Recovery safely detaches and reuses the feed");
        SceneSingleton<FlightHud>.i = null;
        DynamicMap.mapMaximized = true;
        Tick();
        Check(!root.gameObject.activeSelf && replaced.canvasRenderer.cull && CockpitAlerts.InRecovery,
            "Losing the flight canvas during respawn does not leak native or mirrored text over the map");
        DynamicMap.mapMaximized = false;
        NOVR.VrUi.WristMenu.IsOpen = true;
        Tick();
        Check(!root.gameObject.activeSelf && replaced.canvasRenderer.cull, "Recovery feed yields to the View menu");
        NOVR.VrUi.WristMenu.IsOpen = false;
        Tick();
        Check(root.gameObject.activeSelf && replaced.canvasRenderer.cull, "A covered recovery feed resumes without recreating the source");
        var expired = new StringBuilder("<color=red>  </color>");
        replaced.SetText(expired);
        NativeMessageFeedPatch.Postfix(replaced, expired, true);
        Tick();
        Check(!root.gameObject.activeSelf && replaced.canvasRenderer.cull, "Empty rich-text wrappers cannot strand a backing rectangle");
        SceneSingleton<FlightHud>.i = new GameObject("Replacement HUD").AddComponent<FlightHud>();
        CockpitHudWidgets.CurrentAircraft = camera.followingUnit = GameManager.Local = new();
        CockpitHudWidgets.Slot = content;
        replaced.SetText(resumed);
        NativeMessageFeedPatch.Postfix(replaced, resumed, true);
        Tick();
        Check(!CockpitAlerts.InRecovery && root.transform.parent == content && root.gameObject.activeSelf &&
            root.GetComponentsInChildren<TextMeshProUGUI>(true).Length == 3 && replaced.canvasRenderer.cull,
            "Respawn restores exactly one cockpit feed with the same surviving native source");
        XRSettings.enabled = false;
        Tick();
        Check(!root.isActiveAndEnabled && !replaced.canvasRenderer.cull && !CockpitAlerts.InRecovery,
            "Leaving XR restores the game's feed without touching its text or lifecycle");
        Check(!newBacking.canvasRenderer.cull, "Leaving XR restores the native kill-only background");
        Invoke("OnDisable");
        Invoke("OnDestroy");
        Canvas.Render();
        Check(!mission.canvasRenderer.cull && !replaced.canvasRenderer.cull && root.gameObject.Destroyed,
            "Teardown releases ownership and removes the single NOVR panel");
        return passed;
    }
}
