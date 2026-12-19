using System;
using System.Collections.Generic;
using NOVR.MotionControls;

namespace NOVR.VrUi;

internal enum ViewMenuDestination
{
    Quick, FlightActions, FlightControls, Throttle, Bindings, Guide,
    Widgets, Seat, Profiles, Layout, Hud, Symbols, LookCue, Targeting,
    Hands, Image, Graphics, Performance, Feedback
}

// The rail stays visible throughout flight. A tab changes the active page in
// place. Only detailed editors and confirmation prompts add another Back step.
internal static class WristMenuNavigation
{
    internal const float PanelWidth = 884, PanelHeight = 724, ContentX = 106;
    internal readonly struct ButtonRect
    {
        internal readonly float X, Y, Width, Height;
        internal ButtonRect(float x, float y, float width, float height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }
    }

    internal static ButtonRect ButtonBounds(int column, int row, int columns = 2)
    {
        var width = columns == 3 ? 196f : 300f;
        return new ButtonRect((column - (columns - 1) * .5f) * (width + 16), 177 - row * 57, width, 49);
    }
    internal static ButtonRect Rail(int index) => new(-331, 254 - index * 70, 186, 56);
    internal static ButtonRect Tab(int index, int count)
    {
        var width = (620 - (count - 1) * 12f) / count;
        return new ButtonRect(ContentX + (index - (count - 1) * .5f) * (width + 12), 264, width, 46);
    }
    internal static readonly ButtonRect Recenter = new(-135, 173, 350, 90);
    internal static readonly ButtonRect EditLayout = new(182, 173, 256, 90);
    internal static readonly ButtonRect[] Footer =
    {
        new(-331, -311, 186, 54), new(-113, -311, 180, 49),
        new(88, -311, 198, 49), new(314, -311, 204, 60)
    };

    internal sealed class Section
    {
        internal readonly string Title;
        internal readonly (string label, ViewMenuDestination target)[] Tabs;
        internal Section(string title, params (string, ViewMenuDestination)[] tabs)
        {
            Title = title;
            Tabs = tabs;
        }
    }

    internal static readonly IReadOnlyList<Section> Sections = Array.AsReadOnly(new[]
    {
        new Section("Quick view", ("Quick view", ViewMenuDestination.Quick)),
        new Section("Aircraft", ("Flight actions", ViewMenuDestination.FlightActions)),
        new Section("Controls", ("Stick", ViewMenuDestination.FlightControls), ("Throttle", ViewMenuDestination.Throttle),
            ("Bindings", ViewMenuDestination.Bindings), ("Guide", ViewMenuDestination.Guide)),
        new Section("Cockpit", ("Panels", ViewMenuDestination.Widgets), ("Seat", ViewMenuDestination.Seat),
            ("Profiles", ViewMenuDestination.Profiles), ("Layout", ViewMenuDestination.Layout)),
        new Section("HUD & aim", ("HUD", ViewMenuDestination.Hud), ("Symbols", ViewMenuDestination.Symbols),
            ("Look cue", ViewMenuDestination.LookCue), ("Targeting", ViewMenuDestination.Targeting)),
        new Section("Hands", ("Hands & arms", ViewMenuDestination.Hands)),
        new Section("Display", ("Image quality", ViewMenuDestination.Image), ("Game graphics", ViewMenuDestination.Graphics),
            ("Performance", ViewMenuDestination.Performance)),
        new Section("Feedback", ("Sound & haptics", ViewMenuDestination.Feedback))
    });

    internal static bool RequiresCockpit(ViewMenuDestination target) =>
        target is ViewMenuDestination.FlightActions or ViewMenuDestination.Widgets or ViewMenuDestination.Layout
            or ViewMenuDestination.Seat or ViewMenuDestination.Profiles;

    internal static void Switch<T>(MenuHistory<T> history, T page) where T : class
    {
        history.Home();
        history.Push(page);
    }
}
