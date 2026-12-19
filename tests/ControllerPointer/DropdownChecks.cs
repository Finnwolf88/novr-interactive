using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TMPro
{
    internal sealed class TMP_Dropdown : Selectable { }
}

namespace UnityEngine.UI
{
    internal sealed class Toggle : Selectable, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        internal int Clicks;
        public void OnPointerDown(PointerEventData data) { }
        public void OnPointerUp(PointerEventData data) { }
        public void OnPointerClick(PointerEventData data) => Clicks++;
    }

    internal sealed class ScrollRect : MonoBehaviour, IDragHandler, IBeginDragHandler, IEndDragHandler
    {
        internal int Begins, Ends;
        public void OnBeginDrag(PointerEventData data) => Begins++;
        public void OnDrag(PointerEventData data) { }
        public void OnEndDrag(PointerEventData data) => Ends++;
    }
}

internal static class DropdownChecks
{
    internal static int Run()
    {
        int checks = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            checks++;
        }

        // In 0.35, the FS-20's loadout menu has ~43 projected pixels per
        // row with a 10-pixel drag threshold on a 2504 x 2504 eye target.
        foreach (var left in new[] { false, true })
        foreach (var direction in new[] { -1, 1 })
        foreach (var mode in new[] { "label", "background", "cross", "return", "disabled", "cancel", "ordinary" })
        {
            var s = new Scene();
            EventSystem.current!.pixelDragThreshold = 10;
            s.Slider.Destroyed = true;
            var dropdown = s.Slider.gameObject;
            if (mode != "ordinary") dropdown.AddComponent<TMPro.TMP_Dropdown>();
            var list = new GameObject("Dropdown List");
            list.transform.parent = dropdown.transform;
            list.transform.position = new(0, 0, 1);
            var scroll = list.AddComponent<ScrollRect>();
            var graphics = GraphicRegistry.All.Single().Value;
            Toggle MakeItem(float y)
            {
                var row = new GameObject("Item");
                row.transform.parent = list.transform;
                row.transform.position = new(0, y, 1);
                ((RectTransform)row.transform).rect = new(-.25f, -.0215f, .5f, .043f);
                var toggle = row.AddComponent<Toggle>();
                var background = row.AddComponent<Image>();
                background.depth = 3;
                graphics.Add(background);
                var label = new GameObject("Item Label");
                label.transform.parent = row.transform;
                label.transform.position = row.transform.position;
                ((RectTransform)label.transform).rect = new(-.22f, -.016f, .44f, .032f);
                var text = label.AddComponent<Image>();
                text.depth = 4;
                graphics.Add(text);
                return toggle;
            }
            var first = MakeItem(0);
            var second = MakeItem(direction * .043f);
            void Frame(float amount, float offset = 0)
            {
                s.Aim(left, new(0, direction * offset, 1));
                s.Left.Trigger = left ? amount : 0;
                s.Frame(left ? 0 : amount);
            }
            if (left) s.EnableLeft();
            Frame(0);
            if (left) { Frame(1); Frame(0); }
            Frame(1);
            Frame(1, mode == "label" ? .013f : .0195f);
            if (mode != "ordinary")
                Check(scroll.Begins == 0 && first.Clicks == 0, "Holding on the same dropdown row keeps the click pending.");
            if (mode == "disabled") first.interactable = false;
            if (mode == "cancel") s.Pointer.Cancel();
            if (mode is "cross" or "return") Frame(1, .043f);
            if (mode == "return") Frame(1);
            Frame(0, mode switch { "label" => .013f, "cross" => .043f, "return" => 0, _ => .0195f });
            Frame(0);
            var clicks = mode is "label" or "background" ? 1 : 0;
            var drags = mode is "cross" or "return" or "ordinary" ? 1 : 0;
            Check(first.Clicks == clicks && second.Clicks == 0, $"Exactly the intended dropdown click fires on release ({mode}).");
            Check(scroll.Begins == drags && scroll.Ends == drags, $"Only real list drags transfer to the parent ({mode}).");
        }
        return checks;
    }
}
