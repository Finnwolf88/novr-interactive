using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;

namespace NOVR.Rendering;

// Opt-in, 0.35 URP only. Use one persistent depth atlas across the two
// independent eye graphs. Never retain a TextureHandle outside its graph.
// Both passes still set all of URP's receiver constants and keywords.
internal sealed class SharedEyeShadows : MonoBehaviour
{
    private static SharedEyeShadows? _instance;
    internal static int ReusedFrames { get; private set; }
    private Harmony? _patches;
    private RTHandle? _atlas;
    private MainLightShadowCasterPass? _recording, _leftPass;
    private int _frame = -1, _lastReuse = -100, _light, _count;
    private bool _reuse, _leftDrawn, _reported, _fault;
    private readonly ShadowSliceData[] _slices = new ShadowSliceData[4];
    private AccessTools.FieldRef<MainLightShadowCasterPass, ShadowSliceData[]> _cascades = null!;
    private AccessTools.FieldRef<MainLightShadowCasterPass, int> _cascadeCount = null!;
    internal static bool Enabled => _instance != null && !_instance._fault;
    internal static bool Active => Enabled && Time.frameCount - _instance!._lastReuse < 5;
    internal static void Attach(GameObject root)
    {
        if (Environment.GetEnvironmentVariable("NOVR_SHARED_SHADOWS") == "1")
            root.AddComponent<SharedEyeShadows>();
    }

    private void Start()
    {
        try
        {
            _cascades = AccessTools.FieldRefAccess<MainLightShadowCasterPass, ShadowSliceData[]>("m_CascadeSlices");
            _cascadeCount = AccessTools.FieldRefAccess<MainLightShadowCasterPass, int>("m_ShadowCasterCascadesCount");
            _patches = new Harmony("silentheron.novr.unity6-shadow-atlas");
            var type = typeof(MainLightShadowCasterPass);
            _patches.Patch(AccessTools.DeclaredMethod(type, "Render"),
                prefix: new HarmonyMethod(typeof(SharedEyeShadows), nameof(Begin)),
                transpiler: new HarmonyMethod(typeof(SharedEyeShadows), nameof(ImportAtlas)));
            _patches.Patch(AccessTools.DeclaredMethod(type, "RenderMainLightCascadeShadowmap"),
                postfix: new HarmonyMethod(typeof(SharedEyeShadows), nameof(Completed)),
                transpiler: new HarmonyMethod(typeof(SharedEyeShadows), nameof(FilterDraws)));
            _instance = this;
            Debug.Log("[NOVR] Unity 6 shadow sharing armed for identical cockpit cascades.");
        }
        catch (Exception e) { Fault(e); }
    }

    private static void Begin()
    {
        if (_instance == null) return;
        _instance._recording = null;
        _instance._reuse = false;
    }

    private static IEnumerable<CodeInstruction> ImportAtlas(IEnumerable<CodeInstruction> code)
    {
        int sites = 0;
        foreach (var op in code)
        {
            if (op.operand is MethodInfo m && m.DeclaringType == typeof(UniversalRenderer) &&
                m.Name == "CreateRenderGraphTexture" && m.GetParameters().Length == 6)
            {
                sites++;
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                yield return new CodeInstruction(OpCodes.Ldarg_2);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SharedEyeShadows), nameof(Atlas)));
            }
            else yield return op;
        }
        if (sites != 1) throw new NotSupportedException("Unexpected main shadow texture creation.");
    }

    // Only suppress the drawing loop, never the subsequent shader setup.
    private static IEnumerable<CodeInstruction> FilterDraws(IEnumerable<CodeInstruction> code)
    {
        int sites = 0;
        foreach (var op in code)
        {
            yield return op;
            if (op.opcode != OpCodes.Ldfld || op.operand is not FieldInfo field ||
                field.Name != "m_ShadowCasterCascadesCount") continue;
            sites++;
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Ldarg_3);
            yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(SharedEyeShadows), nameof(DrawCount)));
        }
        if (sites != 1) throw new NotSupportedException("Unexpected main shadow rendering loop.");
    }

    private static int DrawCount(int count, MainLightShadowCasterPass pass, bool graph)
    {
        var self = _instance;
        if (!graph || self == null || !self._reuse || self._recording != pass ||
            self._frame != Time.frameCount || !self._leftDrawn || count != self._count) return count;
        if (self._lastReuse != Time.frameCount) ReusedFrames++;
        self._lastReuse = Time.frameCount;
        if (!self._reported)
        {
            self._reported = true;
            Debug.Log("[NOVR] Reused matching sun shadow cascades for the second eye.");
        }
        return 0;
    }

    private static void Completed(MainLightShadowCasterPass __instance, bool isRenderGraph)
    {
        var self = _instance;
        if (isRenderGraph && self != null && self._recording == __instance && !self._reuse)
            self._leftDrawn = true;
    }

    private static TextureHandle Atlas(RenderGraph graph, RenderTextureDescriptor desc, string name, bool clear,
        FilterMode filter, TextureWrapMode wrap, MainLightShadowCasterPass pass, ContextContainer context)
    {
        var self = _instance;
        if (self != null && !self._fault && clear && graph.nativeRenderPassesEnabled)
        {
            try
            {
                var result = self.TryImport(graph, desc, pass, context);
                if (result.IsValid()) return result;
            }
            catch (Exception e) { self.Fault(e); }
        }
        return UniversalRenderer.CreateRenderGraphTexture(graph, desc, name, clear, filter, wrap);
    }

    private TextureHandle TryImport(RenderGraph graph, RenderTextureDescriptor desc,
        MainLightShadowCasterPass pass, ContextContainer context)
    {
        var data = context.Get<UniversalCameraData>();
        if (data.camera == null || data.camera != APIBus.MainCamera || CameraStateManager.cameraMode != CameraMode.cockpit ||
            data.renderType != CameraRenderType.Base || !data.xr.enabled || data.xr.singlePassEnabled ||
            data.xr.viewCount != 1 || desc.width <= 0 || desc.height <= 0 || desc.depthBufferBits != 16 ||
            desc.colorFormat != RenderTextureFormat.Shadowmap || desc.msaaSamples != 1)
            return default;
        var count = _cascadeCount(pass);
        var slices = _cascades(pass);
        var main = context.Get<UniversalLightData>().mainLightIndex;
        if (main < 0 || count < 1 || count > 4 || slices.Length < count) return default;
        bool right = data.xr.multipassId == 1;
        if (data.xr.multipassId == 0)
        {
            _leftDrawn = false;
            if (_atlas == null || _atlas.rt == null || !_atlas.rt.IsCreated() ||
                _atlas.rt.width != desc.width || _atlas.rt.height != desc.height)
            {
                _atlas?.Release();
                _atlas = ShadowUtils.AllocShadowRT(desc.width, desc.height, 16, 1, 0, "NOVR stereo sun shadow atlas");
            }
            _frame = Time.frameCount;
            _light = main;
            _leftPass = pass;
            _count = count;
            Array.Copy(slices, _slices, count);
        }
        else if (right && _leftDrawn && _leftPass == pass && _frame == Time.frameCount &&
            _light == main && _count == count && _atlas != null && _atlas.rt != null &&
            _atlas.rt.width == desc.width && _atlas.rt.height == desc.height && _atlas.rt.IsCreated())
        {
            for (int i = 0; i < count; i++)
                if (!Identical(in _slices[i], in slices[i])) return default;
        }
        else return default;
        var atlas = graph.ImportTexture(_atlas!, new ImportResourceParams
        {
            clearOnFirstUse = !right, discardOnLastUse = false, clearColor = Color.black
        });
        if (atlas.IsValid())
        {
            _recording = pass;
            _reuse = right;
        }
        return atlas;
    }

    private static bool Identical(in ShadowSliceData a, in ShadowSliceData b) =>
        a.offsetX == b.offsetX && a.offsetY == b.offsetY && a.resolution == b.resolution &&
        a.viewMatrix.Equals(b.viewMatrix) && a.projectionMatrix.Equals(b.projectionMatrix) &&
        a.shadowTransform.Equals(b.shadowTransform) && a.splitData.cullingSphere.Equals(b.splitData.cullingSphere);

    private void Fault(Exception error)
    {
        _fault = true;
        _recording = null;
        _leftDrawn = _reuse = false;
        Debug.LogWarning("[NOVR] Sun shadow sharing disabled. " + error);
    }
    private void OnDestroy()
    {
        if (_instance == this) _instance = null;
        _patches?.UnpatchSelf();
        _atlas?.Release();
    }
}
