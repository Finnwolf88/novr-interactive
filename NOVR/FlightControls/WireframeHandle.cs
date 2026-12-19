using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOVR.MotionControls;

// Only NOVR's render copies are passed here. All parts of a fitted handle
// must convert successfully, or we draw its simpler wireframe substitute.
internal sealed class WireframeHandle : IDisposable
{
    private readonly List<CockpitWireframe> _parts = new();

    internal void Bind(ref NativeControlModel? model, List<Renderer> fallback, Renderer trackedHand)
    {
        if (model != null)
        {
            foreach (var part in model.Renderers)
            {
                if (Add(part))
                    continue;
                Clear();
                model.Dispose();
                model = null;
                break;
            }
        }
        if (model == null)
            foreach (var part in fallback)
                Add(part);
        // When gloves are disabled, the tracking markers are part of the
        // same presentation, including after a handedness change.
        Add(trackedHand);
    }

    private bool Add(Renderer renderer)
    {
        var wire = CockpitWireframe.TryCreate(renderer);
        renderer.enabled = wire != null;
        if (wire == null)
            return false;
        _parts.Add(wire);
        return true;
    }

    internal void Refresh(int state)
    {
        foreach (var part in _parts)
            part.Refresh(state);
    }

    internal void Clear()
    {
        foreach (var part in _parts)
            part.Dispose();
        _parts.Clear();
    }

    public void Dispose() => Clear();
}
