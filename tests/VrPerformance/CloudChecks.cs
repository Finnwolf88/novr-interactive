using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NOVR;
using NOVR.Rendering;
using NuclearOption.Effects.VolumetricClouds;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

internal static class CloudChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var type = typeof(CloudRenderScale);
        var patch = AccessTools.Method(type, "Transpiler");
        var read = new CodeInstruction(OpCodes.Ldfld, typeof(VolumetricCloudQualitySettings).GetField("renderScale"));
        CodeInstruction[] Apply(params CodeInstruction[] ops) =>
            ((IEnumerable<CodeInstruction>)patch.Invoke(null, new object[] { ops })!).ToArray();
        var result = Apply(read);
        check(result.Length == 3 && result[0] == read && result[1].opcode == OpCodes.Ldarg_2 &&
              result[2].opcode == OpCodes.Call, "Cloud patch adjusts only the loaded scale and reads the current camera");
        foreach (var count in new[] { 0, 2 })
        {
            var rejected = false;
            try { Apply(Enumerable.Repeat(read, count).ToArray()); }
            catch (NotSupportedException) { rejected = true; }
            check(rejected, "Fail closed if the cloud scale access changes");
        }
        var adjust = ((MethodInfo)result[2].operand!).CreateDelegate<Func<float, ContextContainer, float>>();
        var main = APIBus.MainCamera;
        var camera = new UniversalCameraData { camera = main };
        var frame = new ContextContainer(camera);
        GameManager.gameState = GameState.SinglePlayer;
        check(adjust(.25f, frame) == .1875f && adjust(.15f, frame) == .125f && adjust(.1f, frame) == .1f,
            "Only reduce transient color resolution and never raise a low preset");
        foreach (var state in new[] { GameState.Multiplayer, GameState.Menu })
        {
            GameManager.gameState = state;
            check(adjust(.25f, frame) == .25f, "Session change immediately restores full cloud rendering");
        }
        GameManager.gameState = GameState.SinglePlayer;
        camera.camera = new Camera();
        check(adjust(.25f, frame) == .25f, "Secondary camera untouched");
        camera.camera = main;
        camera.xr.enabled = false;
        check(adjust(.25f, frame) == .25f, "Flat camera untouched");
        camera.xr.enabled = true;
        camera.targetTexture = new RenderTexture();
        check(adjust(.25f, frame) == .25f, "Render texture untouched");
        camera.targetTexture = null;
        camera.renderType = CameraRenderType.Overlay;
        check(adjust(.25f, frame) == .25f && CloudRenderScale.ReducedPasses == 2, "Overlay untouched and counts only real reductions");
        camera.renderType = CameraRenderType.Base;
        check(adjust(.25f, null!) == .25f && adjust(.25f, frame) == .25f, "Cloud hook fails safely for the rest of the session");
    }
}

public enum GameState { SinglePlayer, Multiplayer, Menu }
public static class GameManager { public static GameState gameState; }
namespace NOVR { public static class APIBus { public static Camera MainCamera { get; } = new(); } }
namespace UnityEngine.Rendering
{
    public sealed class ContextContainer(UniversalCameraData data)
    {
        public T Get<T>() => (T)(object)data;
    }
}
namespace UnityEngine.Rendering.RenderGraphModule { public sealed class RenderGraph { } }
namespace UnityEngine.Rendering.Universal
{
    public enum CameraRenderType { Base, Overlay }
    public sealed class UniversalCameraData
    {
        public Camera? camera;
        public RenderTexture? targetTexture;
        public CameraRenderType renderType;
        public XrPass xr = new();
    }
}
namespace NuclearOption.Effects.VolumetricClouds
{
    public sealed class VolumetricCloudFeature { }
    public sealed class VolumetricCloudQualitySettings { public float renderScale = .25f; }
}
