using System.Reflection;
using NOVR.Rendering;
using NOVR.MotionControls;
using UnityEngine;
using UnityEngine.XR;
using Object = UnityEngine.Object;

internal static class WarmupChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var component = new GameObject("VR shader preparation").AddComponent<VrShaderWarmup>();
        void Tick() => typeof(VrShaderWarmup).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(component, null);
        void Release() => typeof(VrShaderWarmup).GetMethod("OnDisable", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(component, null);
        var before = Object.Created.Count;
        XRSettings.enabled = false;
        Tick();
        XRSettings.enabled = true;
        GameManager.gameState = GameState.Multiplayer;
        Tick();
        check(Object.Created.Count == before, "No desktop or in-flight shader preparation");
        GameManager.gameState = GameState.Menu;
        for (var i = 0; i < 6; i++) Tick();
        var variants = Object.Created.OfType<ShaderVariantCollection>().Single();
        check(variants.variantCount == 7 && variants.warmedUpVariantCount == 0 &&
            variants.Items.Any(x => x.Keywords.Contains("_NORMALMAP")) &&
            variants.Items.Any(x => x.Keywords.Contains("_RECEIVE_SHADOWS_OFF")), "Only the intended hand, control, label and UI variants are queued");
        Tick();
        check(variants.warmedUpVariantCount == 1, "Only one variant may be requested in a frame");
        GameManager.gameState = GameState.SinglePlayer;
        Tick();
        check(variants.warmedUpVariantCount == 1, "Entering a flight suspends the warmup");
        GameManager.gameState = GameState.Menu;
        for (var i = 0; i < 40; i++) Tick();
        check(variants.Dead && variants.warmedUpVariantCount == 7 && variants.Calls == 7, "Completed collection is immediately destroyed and never retried");
        Shader.Available = false;
        var a = CockpitMaterials.Opaque("one", new Color(1,0,0,1));
        var b = CockpitMaterials.Opaque("two", new Color(0,0,1,1));
        var d = PilotHandUiDepth.CreateDepthMaterial("hand")!;
        var e = PilotHandUiDepth.CreateDepthMaterial("handle")!;
        check(a != b && a.shader == b.shader && a.name == "one" && b.name == "two" && a.enableInstancing &&
            a.Colors["_BaseColor"] != b.Colors["_BaseColor"], "Opaque controls clone the prepared template and keep separate tints");
        d.SetFloat("_ZWrite", 0);
        check(d != e && d.shader == e.shader && e.GetFloat("_ZWrite") == 1 && e.GetFloat("_SrcBlend") == 0 &&
            e.Keywords.Contains("_RECEIVE_SHADOWS_OFF"), "Hand and control proxies keep private copies of the validated depth recipe");
        Release();
        Release();
        check(!a.Dead && !d.Dead && VrShaderWarmup.CopyDepth() == null && VrShaderWarmup.CopyControl() == null,
            "Destroying the cache never destroys a caller-owned material");
        Tick();
        Tick();
        check(Object.Created.OfType<ShaderVariantCollection>().Last().Dead, "A stripped shader set cannot strand a warmup collection");
        Release();
        Shader.Available = true;
        Tick();
        var stuck = Object.Created.OfType<ShaderVariantCollection>().Last();
        stuck.Stall = true;
        for (var i = 0; i < 64; i++) Tick();
        check(stuck.Dead && stuck.Calls <= 2 * stuck.variantCount + 2, "A backend returning no progress is bounded");
        Release();
        foreach (var material in new[] { a, b, d, e }) Object.Destroy(material);
    }
}
public enum GameState { Menu, SinglePlayer, Multiplayer }
public static class GameManager { public static GameState gameState; }
namespace NOVR.VrUi.SpecialBehavior
{
    internal static class CockpitWidgetDepthMaterial
    {
        internal static Shader? FontShader => Shader.Find("TextMeshPro/Mobile/Distance Field");
    }
}
namespace UnityEngine.Rendering
{
    public enum PassType { Normal, ScriptableRenderPipeline }
    public enum CullMode { Back = 2 }
}
namespace UnityEngine
{
    public sealed class ShaderVariantCollection : Object
    {
        public readonly record struct ShaderVariant(Shader Shader, Rendering.PassType Pass, string[] Keywords);
        public readonly List<ShaderVariant> Items = new();
        public bool Add(ShaderVariant variant) { Items.Add(variant); return true; }
        public bool Stall;
        public int Calls, warmedUpVariantCount;
        public int variantCount => Items.Count;
        public bool WarmUpProgressively(int budget)
        {
            if (budget != 1) throw new Exception("Unexpected warmup batch");
            Calls++;
            return !Stall && ++warmedUpVariantCount == variantCount;
        }
    }
}
