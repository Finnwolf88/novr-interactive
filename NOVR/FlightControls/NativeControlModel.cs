using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace NOVR.MotionControls;

// Render-only copies of installed control meshes/materials. Every aircraft shares
// the fitted FS-20 stick; helicopters replace its throttle with the full utility
// collective. No game
// assets are exported, no native scripts/colliders are cloned or destroyed.
internal sealed class NativeControlModel : IDisposable
{
    private readonly Transform _root;
    private readonly List<(Renderer renderer, bool hidden)> _originals = new();
    private readonly List<MeshRenderer> _copies = new();
    internal IReadOnlyList<Renderer> Renderers => _copies;
    private ControlHoverOutline? _outline;
    private bool _visible;
    private NativeHandleFade? _fade;
    private MirroredControlGeometry? _mirror;
    internal bool UsesFittedPose
    {
        get; private set;
    }
    internal bool UsesCollectivePose
    {
        get; private set;
    }

    private NativeControlModel(Transform parent)
    {
        _root = new GameObject("Native aircraft control").transform;
        _root.SetParent(parent, false);
    }

    internal static NativeControlModel? TryCreate(Aircraft aircraft, bool stick, Transform parent)
    {
        NativeControlModel? model = null;
        try
        {
            var sources = new List<Transform>();
            if (aircraft.cockpit != null)
                foreach (var cockpit in aircraft.cockpit.GetComponentsInChildren<Cockpit>(true))
                    foreach (var source in Sources(cockpit, stick))
                        if (!sources.Contains(source))
                            sources.Add(source);
            NativeControlSelection.LimitToPilotStick(sources, stick, aircraft.pilots?.Length ?? 0, aircraft.cockpitViewPoint);
            var collective = MotionFlightController.UsesLiftCollective(aircraft);
            var standardKey = NativeControlSelection.Source(stick, collective);
            var standard = StandardSource(standardKey, stick);
            // A live canonical aircraft can supply the same installed geometry
            // during loading. Other aircraft fall back safely if it is absent.
            if (standard == null && aircraft.definition?.jsonKey == standardKey && sources.Count > 0)
                standard = sources[0];
            var selected = standard != null ? standard : sources.Count > 0 ? sources[0] : null;
            if (selected == null)
                return null;
            model = new NativeControlModel(parent)
            {
                UsesFittedPose = NativeControlSelection.FittedFs20(stick, collective, standard != null),
                UsesCollectivePose = standard != null && collective && !stick
            };
            var geometry = new GameObject("Aircraft handle geometry").transform;
            geometry.SetParent(model._root, false);
            geometry.localScale = selected.lossyScale;
            foreach (var renderer in selected.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mesh = renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null)
                    continue;
                var go = new GameObject(renderer.name, typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(geometry, false);
                go.transform.localPosition = selected.InverseTransformPoint(renderer.transform.position);
                go.transform.localRotation = Quaternion.Inverse(selected.rotation) * renderer.transform.rotation;
                var scale = renderer.transform.lossyScale;
                var sourceScale = selected.lossyScale;
                go.transform.localScale = new Vector3(scale.x / sourceScale.x, scale.y / sourceScale.y, scale.z / sourceScale.z);
                go.GetComponent<MeshFilter>().sharedMesh = mesh;
                var copy = go.GetComponent<MeshRenderer>();
                copy.sharedMaterials = renderer.sharedMaterials;
                copy.shadowCastingMode = ShadowCastingMode.Off;
                copy.receiveShadows = renderer.receiveShadows;
                copy.lightProbeUsage = renderer.lightProbeUsage;
                copy.reflectionProbeUsage = renderer.reflectionProbeUsage;
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                copy.SetPropertyBlock(block);
                model._copies.Add(copy);
            }
            if (model._copies.Count == 0)
            {
                model.Dispose();
                return null;
            }
            var bounds = model.Bounds();
            // Seat the palm below the stick button head. A sliding throttle
            // supports the palm on its upper grip, not through the lever body.
            // The common collective pose uses the sleeve/neck grip socket,
            // never the whole long assembly's bounds center.
            var grip = bounds.center;
            if (model.UsesCollectivePose)
                grip = new Vector3(0, FlightControlMath.CollectiveGripHeight, FlightControlMath.CollectiveGripForward);
            else if (stick)
                grip.y = bounds.max.y - Mathf.Min(.080f, bounds.size.y * .36f);
            else if (!collective)
                grip.y = bounds.max.y - Mathf.Min(.028f, bounds.size.y * .22f);
            geometry.localPosition = -grip;
            if (!stick && model.UsesFittedPose)
            {
                // This native assembly includes a very broad throttle housing.
                // Fit the VR copy to the glove (about 16 cm across), retaining
                // the acquired palm socket and the installed mesh/materials.
                geometry.localScale *= .68f;
                geometry.localPosition *= .68f;
                geometry.localPosition += Vector3.up * .005f;
            }
            if (stick)
                model._root.localPosition = Vector3.up * .12f;
            // Wireframe handles use one intact mesh. The faded shaft and
            // inverted hover hull are solid-model effects only.
            var wireframe = HammerheadView.IsActive(aircraft);
            if (!wireframe && model.UsesFittedPose)
            {
                try
                {
                    model._fade = new NativeHandleFade(model._root, model._copies);
                }
                catch (Exception e) { Debug.LogWarning("[NOVR] Shaft fade unavailable; opaque native handle retained: " + e.Message); }
            }
            // Only solid copies get an outline; the faded shaft remains transparent.
            if (!wireframe)
                model._outline = ControlHoverOutline.TryCreate(model._root, model._copies);
            // Include the ghost shaft and outline meshes as well as the opaque grip. Their
            // positions, winding and tangent handedness must reflect together.
            model._mirror = new MirroredControlGeometry(model._root, model._root.GetComponentsInChildren<MeshFilter>(true));
            foreach (var source in sources)
                foreach (var renderer in source.GetComponentsInChildren<MeshRenderer>(true))
                    if (renderer.GetComponent<MeshFilter>()?.sharedMesh != null)
                        model._originals.Add((renderer, renderer.forceRenderingOff));
            LayerHelper.SetLayerRecursive(model._root, LayerHelper.Layers.Cockpit);
            Debug.Log($"[NOVR] Reused {(model.UsesCollectivePose ? "standard utility-helicopter" : model.UsesFittedPose ? "standard FS-20" : "aircraft-native")} {(stick ? "stick" : collective ? "collective" : "throttle")} model from {selected.name}; {model._copies.Count} mesh renderers, {model._originals.Count} stationary renderers managed.");
            return model;
        }
        catch (Exception exception)
        {
            model?.Dispose();
            Debug.LogWarning($"[NOVR] Native {(stick ? "stick" : "throttle")} model unavailable; retaining the fallback and original cockpit geometry. {exception.Message}");
            return null;
        }
    }

    private static Transform? StandardSource(string aircraftKey, bool stick)
    {
        // Use the game's loaded definition; never instantiate a live aircraft or
        // copy scripts, collision shapes, animations or gameplay state.
        if (Encyclopedia.Lookup == null || !Encyclopedia.Lookup.TryGetValue(aircraftKey, out var definition) ||
            definition == null || definition.unitPrefab == null)
            return null;
        foreach (var cockpit in definition.unitPrefab.GetComponentsInChildren<Cockpit>(true))
        {
            var sources = Sources(cockpit, stick);
            if (sources.Count > 0)
                return sources[0];
        }
        return null;
    }

    private static List<Transform> Sources(Cockpit? cockpit, bool stick)
    {
        var sources = new List<Transform>();
        if (cockpit == null)
            return sources;
        var controls = AccessTools.Field(typeof(Cockpit), stick ? "joysticks" : "throttles")?.GetValue(cockpit) as IEnumerable;
        if (controls == null)
            return sources;
        foreach (var control in controls)
        {
            if (control == null)
                continue;
            var source = AccessTools.Field(control.GetType(), "transform")?.GetValue(control) as Transform;
            if (source != null && SeparateMesh(source) && !sources.Contains(source))
                sources.Add(source);
        }
        return sources;
    }

    private static bool SeparateMesh(Transform source)
    {
        var renderers = source.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
            return false;
        var bounds = new Bounds();
        var found = false;
        foreach (var renderer in renderers)
        {
            // Do not partially hide a skinned/combined cockpit that cannot be
            // reproduced as an isolated control with ordinary mesh renderers.
            if (renderer is not MeshRenderer || renderer.GetComponent<MeshFilter>()?.sharedMesh == null)
                return false;
            // Prefab Renderer.bounds may not have been updated by the scene.
            // Evaluate the actual mesh corners through its authored transform.
            var meshBounds = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            for (var x = -1; x <= 1; x += 2)
                for (var y = -1; y <= 1; y += 2)
                    for (var z = -1; z <= 1; z += 2)
                    {
                        var point = renderer.transform.TransformPoint(meshBounds.center + Vector3.Scale(meshBounds.extents, new Vector3(x, y, z)));
                        if (!found)
                        {
                            bounds = new Bounds(point, Vector3.zero);
                            found = true;
                        }
                        else
                            bounds.Encapsulate(point);
                    }
        }
        return found && bounds.size.magnitude > .01f && bounds.size.magnitude < 1.5f &&
            Mathf.Abs(source.lossyScale.x) > .001f && Mathf.Abs(source.lossyScale.y) > .001f && Mathf.Abs(source.lossyScale.z) > .001f;
    }
    private Bounds Bounds()
    {
        var result = new Bounds();
        var found = false;
        foreach (var renderer in _copies)
        {
            var bounds = renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
            for (var x = -1; x <= 1; x += 2)
                for (var y = -1; y <= 1; y += 2)
                    for (var z = -1; z <= 1; z += 2)
                    {
                        var corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z));
                        var point = _root.InverseTransformPoint(renderer.transform.TransformPoint(corner));
                        if (!found)
                        {
                            result = new Bounds(point, Vector3.zero);
                            found = true;
                        }
                        else
                            result.Encapsulate(point);
                    }
        }
        return result;
    }
    internal void SetVisible(bool visible)
    {
        _visible = visible;
        if (!visible)
            _outline?.SetVisible(false);
        foreach (var original in _originals)
            if (original.renderer != null)
                original.renderer.forceRenderingOff = visible || original.hidden;
    }
    internal void SetMirrored(bool mirrored) => _mirror?.SetMirrored(mirrored);
    internal void Highlight(int state) => _outline?.SetVisible(_visible && state == 1);
    public void Dispose()
    {
        if (_visible)
            SetVisible(false);
        _mirror?.Dispose();
        _mirror = null;
        _outline?.Dispose();
        _outline = null;
        _fade?.Dispose();
        _fade = null;
        if (_root != null)
        {
            _root.gameObject.SetActive(false);
            Object.Destroy(_root.gameObject);
        }
    }
}
