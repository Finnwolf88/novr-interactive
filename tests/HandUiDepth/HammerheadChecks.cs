using NOVR;
using NOVR.MotionControls;
using UnityEngine;

internal static class HammerheadChecks
{
    internal static void Run(Action<bool, string> check)
    {
        using var f = new Fixture();
        var drone = new Aircraft { definition = new() { jsonKey = "UCAV1" } };
        check(HammerheadView.IsActive(drone) && HammerheadView.TrackingRoot(drone, f.Game) == f.Ui,
            "The Hammerhead renders in the HUD's tracking space above the airplane");
        foreach (var other in new Aircraft?[] { null, new(), AircraftWith("SmallFighter1"), AircraftWith("UFO"),
                     AircraftWith("UCAV1_Custom"), AircraftWith("Hammerhead") })
            check(!HammerheadView.IsActive(other) && HammerheadView.TrackingRoot(other, f.Game) == f.Game,
                "Only the exact UCAV1 aircraft key changes the render pass");
        var camera = APIBus.CockpitHudCamera;
        APIBus.CockpitHudCamera = null;
        check(HammerheadView.TrackingRoot(drone, f.Game) == f.Game, "A missing HUD rig cannot interrupt flight input");
        APIBus.CockpitHudCamera = camera;
        f.ReplaceUi();
        check(HammerheadView.TrackingRoot(drone, f.Game) == f.Ui, "A replacement HUD rig becomes the Hammerhead tracking space");

        var shaft = new Renderer();
        var grip = new Renderer();
        var marker = new Renderer();
        var fallback = new List<Renderer> { new() { enabled = false }, new() { enabled = false } };
        NativeControlModel? model = new(shaft, grip);
        using var handle = new WireframeHandle();
        handle.Bind(ref model, fallback, marker);
        check(shaft.Wire && grip.Wire && marker.Wire && fallback.All(r => !r.enabled && !r.Wire),
            "The whole visible fitted model and its fallback tracking marker switch to lines only");
        foreach (var state in new[] { 1, 2, 0 })
        {
            handle.Refresh(state);
            check(shaft.State == state && grip.State == state && marker.State == state,
                "Hover, grab and release select the matching wireframe state");
        }
        handle.Clear();
        check(!shaft.Wire && !grip.Wire && !marker.Wire, "Mirroring releases every wire before swapping the source geometry");
        handle.Bind(ref model, fallback, marker);
        check(shaft.Wire && grip.Wire && marker.Wire, "All mesh bindings are recreated after a handedness change");
        handle.Clear();
        var previous = model!;
        grip.Unreadable = true;
        handle.Bind(ref model, fallback, marker);
        check(previous.Disposed && model == null && !shaft.Wire && marker.Wire && fallback.All(r => r.enabled && r.Wire),
            "An unreadable part releases the entire fitted assembly and activates the wireframe fallback");
        handle.Clear();
        marker.Unreadable = true;
        handle.Bind(ref model, fallback, marker);
        check(!marker.enabled && fallback.All(r => r.enabled && r.Wire), "A failed marker never leaves a solid sphere in the view");
        handle.Dispose();
        check(!marker.Wire && fallback.All(r => !r.Wire), "All owned wireframe parts are released on leaving the aircraft");
    }

    private static Aircraft AircraftWith(string key) => new() { definition = new() { jsonKey = key } };
}

internal sealed class Aircraft : UnityEngine.Object
{
    public sealed class Definition { public string jsonKey = ""; }
    public Definition? definition;
}

namespace UnityEngine
{
    public sealed class Renderer
    {
        public bool enabled = true, Wire, Unreadable;
        public int State;
    }
}

namespace NOVR.MotionControls
{
    internal sealed class NativeControlModel(params Renderer[] renderers)
    {
        internal bool Disposed;
        internal IReadOnlyList<Renderer> Renderers => renderers;
        internal void Dispose() => Disposed = true;
    }

    internal sealed class CockpitWireframe(Renderer source)
    {
        internal static CockpitWireframe? TryCreate(Renderer renderer)
        {
            if (renderer.Unreadable)
                return null;
            if (renderer.Wire)
                throw new InvalidOperationException("Attempted to convert the same mesh twice");
            renderer.Wire = true;
            return new CockpitWireframe(renderer);
        }
        internal void Refresh(int state = 0) => source.State = state;
        internal void Dispose() => source.Wire = false;
    }
}
