using System;
using NuclearOption.UIStyleSystem;
using UnityEngine;
using UnityEngine.Rendering;
using N = System.Numerics;
using Object = UnityEngine.Object;

namespace NOVR.MotionControls;

// Hammerhead uses the HUD tracking space. Replace the render copies in place:
// no hidden solid/depth fill, extra skeleton, per-eye rebuild or model overlay.
internal sealed class CockpitWireframe : IDisposable
{
    private readonly Renderer _renderer;
    private readonly SkinnedMeshRenderer? _skin;
    private readonly MeshFilter? _filter;
    private readonly Mesh _source;
    private readonly Material[] _materials;
    private readonly MaterialPropertyBlock _block = new();
    private readonly Bounds _bounds;
    private readonly bool _occlusion;
    private Mesh? _mesh;
    private Texture2D? _glow;
    private Material? _material;
    private Color _applied;
    private static int _colorFrame = -1;
    private static Color _primary;

    private CockpitWireframe(Renderer renderer)
    {
        _renderer = renderer;
        _skin = renderer as SkinnedMeshRenderer;
        _filter = _skin != null ? null : renderer.GetComponent<MeshFilter>();
        _source = _skin != null ? _skin.sharedMesh : _filter != null ? _filter.sharedMesh : null!;
        _materials = renderer.sharedMaterials;
        renderer.GetPropertyBlock(_block);
        _bounds = renderer.localBounds;
        _occlusion = renderer.allowOcclusionWhenDynamic;
    }

    internal static CockpitWireframe? TryCreate(Renderer renderer)
    {
        CockpitWireframe? wire = null;
        try
        {
            wire = new CockpitWireframe(renderer);
            if (wire._source == null)
                throw new InvalidOperationException("Missing source mesh.");
            wire.BuildMesh();
            wire.BuildMaterial();
            wire.Refresh();
            wire.Assign(wire._mesh!);
            renderer.sharedMaterials = new[] { wire._material! };
            renderer.SetPropertyBlock(null);
            renderer.allowOcclusionWhenDynamic = false;
            return wire;
        }
        catch (Exception e)
        {
            wire?.Dispose();
            Debug.LogWarning("[NOVR] Hammerhead wireframe unavailable: " + e.Message);
            return null;
        }
    }

    private void Assign(Mesh mesh)
    {
        if (_skin != null)
        {
            _skin.sharedMesh = mesh;
            _skin.localBounds = _bounds;
        }
        else if (_filter != null)
            _filter.sharedMesh = mesh;
    }

    private void BuildMesh()
    {
        // Read back GPU-only native controls once. Glove data is CPU-readable.
        var source = _source.isReadable ? _source : NativeCockpitMesh.ReadableCopy(_source);
        try
        {
            for (var i = 0; i < source.subMeshCount; i++)
                if (source.GetTopology(i) != MeshTopology.Triangles)
                    throw new InvalidOperationException("Expected a triangulated mesh.");
            var positions = source.vertices;
            var points = new N.Vector3[positions.Length];
            for (var i = 0; i < points.Length; i++)
                points[i] = new N.Vector3(positions[i].x, positions[i].y, positions[i].z);
            var scale = _renderer.transform.lossyScale;
            var segments = CockpitWireGeometry.Build(points, source.triangles,
                new N.Vector3(scale.x, scale.y, scale.z), _skin != null);
            if (segments.Length == 0)
                throw new InvalidOperationException("Mesh has no usable wire segments.");

            var vertices = new Vector3[segments.Length * 8];
            var uv = new Vector2[vertices.Length];
            var colors = new Color32[vertices.Length];
            var triangles = new int[segments.Length * 12];
            var weights = _skin != null ? source.boneWeights : null;
            var skin = weights != null ? new BoneWeight[vertices.Length] : null;
            int vertex = 0, index = 0;
            void Ribbon(int a, int b, N.Vector3 width)
            {
                var side = new Vector3(width.X, width.Y, width.Z);
                vertices[vertex] = positions[a] - side;
                vertices[vertex + 1] = positions[a] + side;
                vertices[vertex + 2] = positions[b] - side;
                vertices[vertex + 3] = positions[b] + side;
                for (var k = 0; k < 4; k++)
                {
                    uv[vertex + k] = new Vector2(k & 1, .5f);
                    colors[vertex + k] = new Color32(255, 255, 255, 255);
                    if (skin != null)
                        skin[vertex + k] = weights![k < 2 ? a : b];
                }
                triangles[index++] = vertex;
                triangles[index++] = vertex + 1;
                triangles[index++] = vertex + 2;
                triangles[index++] = vertex + 2;
                triangles[index++] = vertex + 1;
                triangles[index++] = vertex + 3;
                vertex += 4;
            }
            foreach (var line in segments)
            {
                Ribbon(line.A, line.B, line.Across);
                Ribbon(line.A, line.B, line.Up);
            }
            _mesh = new Mesh();
            _mesh.name = "NOVR wireframe " + source.name;
            _mesh.indexFormat = vertices.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _mesh.vertices = vertices;
            _mesh.uv = uv;
            _mesh.colors32 = colors;
            if (skin != null)
            {
                _mesh.bindposes = source.bindposes;
                _mesh.boneWeights = skin;
            }
            _mesh.triangles = triangles;
        }
        finally
        {
            if (source != _source)
                Object.Destroy(source);
        }
    }

    private void BuildMaterial()
    {
        // The shipped stereo UI shader is unlit, two-sided and writes no depth.
        // Bake a bright core and soft falloff in one mipmapped strip rather
        // than relying on headset MSAA, postprocessing or driver line width.
        var shader = Shader.Find("UI/Default");
        if (shader == null || !shader.isSupported)
            throw new InvalidOperationException("Missing stereo UI shader.");
        var pixels = new Color32[32];
        for (var i = 0; i < pixels.Length; i++)
        {
            var t = (2f * i + 1f) / pixels.Length - 1;
            var alpha = .74f * Mathf.Exp(-32 * t * t) + .26f * Mathf.Exp(-5 * t * t);
            pixels[i] = new Color32(255, 255, 255, (byte)(255 * alpha));
        }
        _glow = new Texture2D(pixels.Length, 1, TextureFormat.RGBA32, true);
        _glow.name = "NOVR wire glow";
        _glow.wrapMode = TextureWrapMode.Clamp;
        _glow.filterMode = FilterMode.Trilinear;
        _glow.SetPixels32(pixels);
        _glow.Apply(true, true);
        _material = new Material(shader);
        _material.name = "NOVR Hammerhead HUD wire";
        _material.SetTexture("_MainTex", _glow);
        _material.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
        _material.renderQueue = (int)RenderQueue.Overlay - 1;
    }

    private static Color PrimaryColor()
    {
        // "HUD Primary Color" in 0.35 is the static image style (pitch and
        // compass). Dynamic AllClear and primary text have separate settings.
        var theme = ThemeManager.Active;
        if (theme != null && theme.HudTheme != null && theme.HudTheme.ImageStyles != null &&
            ThemeManager.StyleLabels.TryGetValue(ThemeManager.ThemeContext.HUD, out var labels) &&
            labels.TryGetValue("HUD_ImageMainColor", out var label))
            foreach (var item in theme.HudTheme.ImageStyles)
                if (item.Label == label && item.Style != null && item.Style.Color.maxColorComponent > 0)
                    return item.Style.Color;
        // Match the vanilla initialization values while the theme is loading.
        return new Color(PlayerSettings.hudColorR / 255f, PlayerSettings.hudColorG / 255f, PlayerSettings.hudColorB / 255f);
    }

    internal void Refresh(int state = 0)
    {
        if (_material == null)
            return;
        if (_colorFrame != Time.frameCount)
        {
            _primary = PrimaryColor();
            _colorFrame = Time.frameCount;
        }
        // Keep the selected RGB hue. Style alpha zero means inherit opacity.
        var color = _primary * (state == 1 ? 1.35f : state == 2 ? 1.17f : 1f);
        color.a = state == 1 ? 1f : state == 2 ? .88f : .72f;
        if (color != _applied)
        {
            _material.SetColor("_Color", color);
            _applied = color;
        }
    }

    public void Dispose()
    {
        if (_renderer != null && _mesh != null &&
            (_skin != null ? _skin.sharedMesh == _mesh : _filter != null && _filter.sharedMesh == _mesh))
        {
            Assign(_source);
            _renderer.sharedMaterials = _materials;
            _renderer.SetPropertyBlock(_block.isEmpty ? null : _block);
            _renderer.allowOcclusionWhenDynamic = _occlusion;
        }
        Object.Destroy(_mesh);
        Object.Destroy(_material);
        Object.Destroy(_glow);
        _mesh = null;
        _material = null;
        _glow = null;
    }
}
