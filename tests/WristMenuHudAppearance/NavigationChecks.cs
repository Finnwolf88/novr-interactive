using NOVR.MotionControls;
using NOVR.VrUi;
using Rect = NOVR.VrUi.WristMenuNavigation.ButtonRect;

internal static class NavigationChecks
{
    internal static void Run(Action<bool, string> check)
    {
        const string home = "Quick";
        var history = new MenuHistory<string>(home);
        var sections = WristMenuNavigation.Sections;
        var routes = sections.SelectMany(s => s.Tabs).Select(t => t.target).ToArray();
        check(routes.Distinct().Count() == routes.Length && routes.Length == Enum.GetValues<ViewMenuDestination>().Length,
            "Every settings destination has one visible rail or tab route");
        var persistent = WristMenuNavigation.Footer.ToList();
        for (int i = 0; i < sections.Count; i++)
        {
            var entry = WristMenuNavigation.Rail(i);
            check(entry.Width >= 180 && entry.Height >= 50, "Rail rows support pointing at arm's length");
            persistent.Add(entry);
        }
        CheckGeometry(persistent);
        foreach (var section in sections)
        {
            var controls = persistent.ToList();
            check(section.Tabs.Length is >= 1 and <= 4, "All peer pages fit a single tab row");
            for (int j = 0; j < section.Tabs.Length; j++)
            {
                var route = section.Tabs[j].target;
                if (section.Tabs.Length > 1)
                {
                    var tab = WristMenuNavigation.Tab(j, section.Tabs.Length);
                    check(tab.Width >= 140 && tab.Height >= 44 && tab.Y - tab.Height * .5f >= 240, "Tab row clears the page body");
                    controls.Add(tab);
                }
                history.Push("Confirmation");
                WristMenuNavigation.Switch(history, route.ToString());
                check(history.Current == route.ToString() && history.Trail.Count <= 2, "Switching sections or tabs drops obsolete details");
                history.Back();
                check(history.Current == home && !history.CanBack, "One Back step returns to Quick view");
            }
            CheckGeometry(controls);
        }
        var quick = persistent.ToList();
        foreach (var b in new[] { WristMenuNavigation.Recenter, WristMenuNavigation.EditLayout })
            quick.Add(new Rect(b.X + WristMenuNavigation.ContentX, b.Y, b.Width, b.Height));
        CheckGeometry(quick);
        check(WristMenuNavigation.Recenter.Width > WristMenuNavigation.EditLayout.Width &&
            WristMenuNavigation.Recenter.Height > WristMenuNavigation.Rail(0).Height,
            "Recenter and layout are direct, visually differentiated commands");
        foreach (var route in new[] { ViewMenuDestination.FlightActions, ViewMenuDestination.Layout,
            ViewMenuDestination.Seat, ViewMenuDestination.Widgets, ViewMenuDestination.Profiles })
            check(WristMenuNavigation.RequiresCockpit(route), "Cockpit-only route unavailable in spectator view");
        check(!WristMenuNavigation.RequiresCockpit(ViewMenuDestination.Bindings), "Bindings still available outside cockpit");
        WristMenuNavigation.Switch(history, "HUD");
        history.Push("Symbols");
        history.Push("Look cue");
        history.Push("Targeting");
        history.Push("Look cue");
        history.Back();
        check(history.Current == "Symbols", "Reciprocal detail links collapse a loop and return to the invoking page");
        history.Back();
        check(history.Current == "HUD", "A link from HUD preserves the return path");

        void CheckGeometry(IReadOnlyList<Rect> areas)
        {
            for (int i = 0; i < areas.Count; i++)
            {
                var a = areas[i];
                check(Math.Abs(a.X) + a.Width * .5125f + 2 < WristMenuNavigation.PanelWidth * .5f &&
                    Math.Abs(a.Y) + a.Height * .5125f + 2 < WristMenuNavigation.PanelHeight * .5f, "Hover outline stays inside menu");
                for (int j = i + 1; j < areas.Count; j++)
                {
                    var b = areas[j];
                    check(Math.Abs(a.X - b.X) >= (a.Width + b.Width) * .5f + 8 ||
                        Math.Abs(a.Y - b.Y) >= (a.Height + b.Height) * .5f + 8, "Independent actions have separated click areas");
                }
            }
        }
    }
}
