using System.Reflection;
using NOVR.VrCamera;
using UnityEngine;
using UnityEngine.XR;

internal static class PostProcessingChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var hidden = new Mesh();
        var eye = new XRDisplaySubsystem.XRRenderParameter { occlusionMesh = hidden };
        XrPostProcessing.PrepareEye(ref eye);
        check(eye.visibleMesh == null && eye.occlusionMesh == hidden && Shader.Queries == 0 && Debug.Messages == 0,
            "An eye without a visibility mesh leaves occlusion alone and skips shader probing");

        void Test(Shader? uber, Shader? final, bool fullscreen)
        {
            typeof(XrPostProcessing).GetField("_requiresFullscreenBlit", BindingFlags.NonPublic | BindingFlags.Static)!
                .SetValue(null, null);
            Shader.Uber = uber;
            Shader.Final = final;
            Shader.Queries = Debug.Messages = 0;
            var queries = 0;
            for (var i = 0; i < 2; i++)
            {
                var visible = new Mesh();
                var occlusion = new Mesh();
                var view = new XRDisplaySubsystem.XRRenderParameter { visibleMesh = visible, occlusionMesh = occlusion };
                XrPostProcessing.PrepareEye(ref view);
                check(view.visibleMesh == (fullscreen ? null : visible), $"Eye {i} selects the supported post-process pass");
                check(view.occlusionMesh == occlusion, $"Eye {i} keeps the original occlusion mesh");
                if (i == 0) queries = Shader.Queries;
            }
            check(queries > 0 && queries == Shader.Queries, "Both eyes share the cached shader decision");
            check(Debug.Messages == (fullscreen ? 1 : 0), "Announce a fallback once and stay quiet on compatible builds");
        }

        Test(new Shader(1), new Shader(1), true);  // 0.35 ships only pass 0
        Test(new Shader(1), new Shader(2), true);
        Test(new Shader(2), new Shader(1), true);
        Test(null, new Shader(2), true);
        Test(new Shader(2), new Shader(2, false), true);
        Test(new Shader(2), new Shader(2), false);
    }
}

namespace UnityEngine
{
    public sealed class Mesh { }
    public static class Debug
    {
        public static int Messages;
        public static void Log(string message) => Messages++;
    }
    public sealed record Shader(int passCount, bool isSupported = true)
    {
        public static Shader? Uber, Final;
        public static int Queries;
        public static Shader? Find(string name)
        {
            Queries++;
            return name switch
            {
                "Hidden/Universal Render Pipeline/UberPost" => Uber,
                "Hidden/Universal Render Pipeline/FinalPost" => Final,
                _ => throw new ArgumentException(name)
            };
        }
    }
}

namespace UnityEngine.XR
{
    public sealed class XRDisplaySubsystem
    {
        public struct XRRenderParameter { public Mesh? visibleMesh, occlusionMesh; }
    }
}
