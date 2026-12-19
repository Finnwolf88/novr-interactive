using Mono.Cecil;
using Mono.Cecil.Cil;

// Opt-in local assembly contracts only. Read the installed URP metadata without
// loading Unity or running game code; portable boundary doubles cannot establish
// that these private reflection and Harmony entry points exist in the game.
internal static class FixedFoveationUrpContracts
{
    internal static void Run(Action<string, Action> check, string pluginPath, string gameManagedDirectory)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(Path.Combine(gameManagedDirectory,
            "Unity.RenderPipelines.Universal.Runtime.dll"));
        using var plugin = AssemblyDefinition.ReadAssembly(pluginPath);
        var code = plugin.MainModule;
        var module = assembly.MainModule;
        var runtime = code.GetType("NOVR.Rendering.FixedFoveationRuntime");
        if (module.GetType("UnityEngine.Rendering.Universal.UniversalCameraData") == null)
        {
            if (runtime != null) VerifyFoveation(check, module);
        }
        else
        {
            VerifyUnity6Draw(check, module, gameManagedDirectory);
            if (runtime != null)
            {
                VerifyUnity6Foveation(check, runtime);
                check("Cloud VRS brackets only the single-player volumetric raymarch triangle", () =>
                {
                    using var game = AssemblyDefinition.ReadAssembly(Path.Combine(gameManagedDirectory, "Assembly-CSharp.dll"));
                    var pass = game.MainModule.GetType("NuclearOption.Effects.VolumetricClouds.VolumetricCloudFeature")
                        .NestedTypes.Single(t => t.Name == "CloudPass");
                    var ray = pass.Methods.Single(m => m.Name == "ExecuteRaymarch");
                    var data = pass.NestedTypes.Single(t => t.Name == "RasterPassData");
                    Require(!ray.IsStatic && ray.Parameters.Count == 2 && ray.Parameters[0].ParameterType.FullName == data.FullName &&
                        ray.Parameters[1].ParameterType.Name == "RasterGraphContext" &&
                        data.Fields.Any(f => f.Name == "cloudTexture" && f.FieldType.Name == "TextureHandle"),
                        "Expected the cloud texture and raster context for the raymarch.");
                    var draw = ray.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>()
                        .Single(m => m.Name == "DrawProcedural" && m.DeclaringType.Name == "RasterCommandBuffer");
                    var wrapper = runtime.Methods.Single(m => m.Name == "DrawCloud");
                    Require(wrapper.Parameters.Skip(1).Take(7).Select(a => a.ParameterType.FullName)
                        .SequenceEqual(draw.Parameters.Select(a => a.ParameterType.FullName)),
                        "Cloud wrapper must preserve all arguments.");
                    var hook = runtime.Methods.Single(m => m.Name == "InstallCloudHook");
                    var symbols = hook.Body.Instructions.Select(i => i.Operand).OfType<string>().ToArray();
                    Require(symbols.Contains("ExecuteRaymarch") && symbols.Contains("RecordRenderGraph") &&
                        !symbols.Contains("ExecuteComposite") && !symbols.Contains("ExecuteCloudDepth"),
                        "Cloud hooks must leave composite and depth unchanged.");
                    var calls = wrapper.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToList();
                    int first = calls.FindIndex(m => m.Name == "IssuePluginEventAndData");
                    int last = calls.FindIndex(first + 1, m => m.Name == "IssuePluginEventAndData");
                    int triangle = calls.FindIndex(m => m.Name == "DrawProcedural");
                    Require(first > 0 && first < triangle && triangle < last &&
                        calls.Take(first).Any(m => m.Name == "AcquireCloudScope") &&
                        calls.Take(first).Any(m => m.Name == "get_antiAliasing") &&
                        calls.Take(first).Any(m => m.Name == "GetScaledSize") &&
                        wrapper.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally),
                        "Cloud VRS requires its own scope around a full-size single-sampled triangle draw.");
                });
            }
            check("Unity 6 avoids legacy render passes and keeps game cloud markers", () =>
            {
                Require(!code.GetTypeReferences().Any(t => t.Name == "ScriptableRenderPass") &&
                        !code.GetMemberReferences().Any(m => m.DeclaringType.Name == "DrawObjectsPass" && m.Name == "Execute"),
                    "Legacy URP injection remains in the preview.");
                Require(code.GetType("NOVR.GameplayPatches.DistantCloudBanks") == null &&
                        code.GetTypeReferences().Any(t => t.FullName == "NuclearOption.Effects.VolumetricClouds.VolumetricCloudCamera"),
                    "The 0.35 preview must mirror the native weather marker without suppressing cloud banks.");
            });
        }
        if (code.GetType("NOVR.Rendering.LinuxGazeShading") is { } linux)
        {
            check("Fixed shading and opt-in gaze use the Unity 6 multipass render graph", () =>
            {
                var attach = linux.Methods.Single(m => m.Name == "Attach");
                foreach (var variable in new[] { "NOVR_LINUX_VRS", "NOVR_LINUX_FOVEATION" })
                    Require(attach.Body.Instructions.Any(i => i.Operand as string == variable), "Missing explicit gate " + variable);
                var record = linux.Methods.Single(m => m.Name == "Record");
                var calls = record.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().Select(m => m.Name).ToArray();
                foreach (var name in new[] { "get_Requested", "get_forward", "TryGetDirection", "get_multipassId",
                    "get_singlePassEnabled", "get_supportsFoveatedRendering", "TryGetUnzoomedMainProjection", "Upload",
                    "ImportShadingRateImageTexture", "SetShadingRateImageAttachment", "SetShadingRateCombiner" })
                    Require(calls.Contains(name), "Missing required shading call " + name);
                Require(BypassesGazeWhenFixed(record, "TryGetDirection"), "A fixed center must not require an eye-gaze sample.");
            });
            check("Both gaze trials and gaze baselines take precedence over the saved fixed profile", () =>
            {
                var update = linux.Methods.Single(m => m.Name == "Update");
                var names = update.Body.Instructions.Select(i => i.Operand).OfType<MemberReference>().Select(m => m.Name).ToList();
                foreach (var name in new[] { "_gazeTrial", "_gazeBaseline", "get_RequestedLevel", "get_RequestedCenterScale",
                    "get_Requested", "Install" })
                    Require(names.Contains(name), "Missing fixed shading selection gate " + name);
                Require(names.IndexOf("_gazeTrial") < names.IndexOf("get_RequestedLevel") &&
                        names.IndexOf("_gazeBaseline") < names.IndexOf("get_RequestedLevel") &&
                        names.IndexOf("get_Requested") < names.IndexOf("Install"),
                    "Select the rendering mode before installing the opaque pass hooks.");
                Require(code.GetType("NOVR.Core").Methods.Single(m => m.Name == "Awake").Body.Instructions
                    .Any(i => i.Operand is MethodReference m && m.DeclaringType.FullName == linux.FullName && m.Name == "Attach"),
                    "The shading component must be attached at startup.");
            });
            check("Each eye caches fixed masks before upload and keeps gaze boundary history separate", () =>
            {
                var eye = linux.NestedTypes.Single(t => t.Name == "Eye");
                Require(eye.Fields.Any(f => !f.IsStatic && f.FieldType.Name == "FixedRateMask"), "Missing per-eye fixed mask cache.");
                var upload = eye.Methods.Single(m => m.Name == "Upload");
                Require(BypassesGazeWhenFixed(upload, "ProtectBoundary"), "Fixed masks must skip gaze history updates.");
                var instructions = upload.Body.Instructions.ToList();
                int Position(string type, string name) => instructions.FindIndex(i => i.Operand is MethodReference m &&
                    m.DeclaringType.Name == type && m.Name == name);
                int match = Position("FixedRateMask", "Matches"), fill = Position("FixedRateMask", "Fill");
                int write = Position("Texture2D", "SetPixelData"), copy = Position("Graphics", "CopyTexture");
                Require(match >= 0 && fill > match && write > fill && copy > write &&
                    Position("GazeRateMask", "TryFill") >= 0 &&
                    instructions.Skip(match + 1).Take(fill - match - 1).Any(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Ret ||
                        (i.Operand is Mono.Cecil.Cil.Instruction target && target.Offset > instructions[copy].Offset)),
                    "Unchanged fixed masks must be able to bypass regeneration and texture transfer.");
            });
            foreach (var name in new[] { "DrawObjectsPass", "DrawObjectsWithRenderingLayersPass", "GBufferPass" })
                check("Unity 6 raster builder and opaque pass signature for " + name, () =>
                {
                    var type = module.GetType("UnityEngine.Rendering.Universal.Internal." + name);
                    var render = type.Methods.Single(m => m.Name == "Render");
                    Require(!render.IsStatic && render.HasBody &&
                        render.Parameters.Take(3).Select(p => p.ParameterType.Name).SequenceEqual(
                            new[] { "RenderGraph", "ContextContainer", "TextureHandle" }), "Unexpected URP pass arguments.");
                    if (name == "DrawObjectsPass")
                        Require(render.Parameters.Count == 8 && render.Parameters[7].Name == "isMainOpaquePass" &&
                                render.Parameters[7].ParameterType.FullName == "System.Boolean", "No safe opaque pass discriminator.");
                    Require(render.Body.Instructions.Count(i => i.Operand is MethodReference m &&
                        m.Name == "AddRasterRenderPass" && m.DeclaringType.Name == "RenderGraph" &&
                        m.ReturnType.Name == "IRasterRenderGraphBuilder") == 1, "Unsupported builder layout in " + name);
                });
        }
        var shadows = code.GetType("NOVR.Rendering.SharedEyeShadows");
        if (shadows != null && shadows.Methods.Any(m => m.Name == "TryImport"))
        {
            var sun = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.Internal.MainLightShadowCasterPass");
            check("Unity 6 sun shadow pass has one replaceable depth target and the expected arguments", () =>
            {
                var render = sun.Methods.Single(m => m.Name == "Render");
                Require(render.HasBody && !render.IsStatic && render.ReturnType.Name == "TextureHandle" &&
                    render.Parameters.Select(p => p.ParameterType.Name).SequenceEqual(new[] { "RenderGraph", "ContextContainer" }) &&
                    render.Body.Instructions.Count(i => i.Operand is MethodReference m && m.Name == "CreateRenderGraphTexture" &&
                    m.DeclaringType.Name == "UniversalRenderer" && m.Parameters.Count == 6) == 1, "Unexpected main shadow recording pass");
                Require(sun.Fields.Any(f => f.Name == "m_CascadeSlices" && f.FieldType.Name == "ShadowSliceData[]") &&
                    sun.Fields.Any(f => f.Name == "m_ShadowCasterCascadesCount" && f.FieldType.Name == "Int32"), "Changed cascade metadata");
            });
            check("Unity 6 cascade loop is separate from main shadow receiver constants", () =>
            {
                var draw = sun.Methods.Single(m => m.Name == "RenderMainLightCascadeShadowmap");
                Require(draw.HasBody && !draw.IsStatic && draw.Parameters.Count == 3 && draw.Parameters[2].Name == "isRenderGraph" &&
                    draw.Parameters[2].ParameterType.Name == "Boolean", "Unexpected shadow execute signature");
                var body = draw.Body.Instructions.ToList();
                var draws = body.FindIndex(i => i.Operand is MethodReference m && m.Name == "RenderShadowSlice");
                var limit = body.FindIndex(i => i.Operand is FieldReference f && f.Name == "m_ShadowCasterCascadesCount");
                var receiver = body.FindIndex(i => i.Operand is MethodReference m && m.Name == "SetupMainLightShadowReceiverConstants");
                Require(draws >= 0 && limit > draws && receiver > limit &&
                    body.Count(i => i.Operand is FieldReference f && f.Name == "m_ShadowCasterCascadesCount") == 1,
                    "Shadow loop bounds no longer isolate caster draws");
            });
            check("Shared atlas is explicitly opted in and compares light-space transforms and split spheres", () =>
            {
                Require(shadows.Methods.Single(m => m.Name == "Attach").Body.Instructions.Any(i => i.Operand as string == "NOVR_SHARED_SHADOWS"),
                    "Shadow optimization must remain optional");
                var compare = shadows.Methods.Single(m => m.Name == "Identical");
                var members = compare.Body.Instructions.Select(i => i.Operand).OfType<MemberReference>().Select(m => m.Name).ToArray();
                foreach (var name in new[] { "viewMatrix", "projectionMatrix", "shadowTransform", "get_cullingSphere", "resolution", "offsetX", "offsetY" })
                    Require(members.Contains(name), "Missing shadow equivalence test: " + name);
            });
        }
        else if (shadows != null && shadows.HasNestedTypes)
            VerifyShadows(check, module);
        else
            check("Preview leaves both sun shadow passes under native control", () =>
            {
                Require(shadows != null && !shadows.HasFields && shadows.Methods.Count == 2 &&
                        shadows.Methods.All(m => m.Name is "get_Enabled" or "get_Active" && m.HasBody &&
                            m.Body.Instructions.Select(i => i.OpCode.Code).SequenceEqual(new[]
                            { Mono.Cecil.Cil.Code.Ldc_I4_0, Mono.Cecil.Cil.Code.Ret })),
                    "Shadow reporting must remain inactive when the hooks are absent.");
                Require(!code.GetTypeReferences().Any(t => t.Name is "MainLightShadowCasterPass" or "ShadowUtils"),
                    "The legacy shadow hooks must not be referenced by this build.");
            });
    }

    // A fixed frame takes the false branch around the gaze-only call. Inspect
    // the branch target, rather than assuming the presence of a flag is enough.
    private static bool BypassesGazeWhenFixed(MethodDefinition method, string name)
    {
        var body = method.Body.Instructions.ToList();
        var gate = body.FindIndex(i => i.Operand is FieldReference f && f.Name == "_gazeTrial");
        var call = body.FindIndex(i => i.Operand is MethodReference m && m.Name == name);
        return gate >= 0 && call > gate && body.Skip(gate + 1).Take(call - gate - 1).Any(i =>
            i.OpCode.Code is Mono.Cecil.Cil.Code.Brfalse or Mono.Cecil.Cil.Code.Brfalse_S &&
            i.Operand is Mono.Cecil.Cil.Instruction target && target.Offset > body[call].Offset);
    }

    private static void VerifyUnity6Draw(Action<string, Action> check, ModuleDefinition urp, string directory)
    {
        const string raster = "UnityEngine.Rendering.RasterCommandBuffer";
        const string list = "UnityEngine.Rendering.RendererList";
        const string passName = "UnityEngine.Rendering.Universal.Internal.DrawObjectsPass";
        check("Unity 6 opaque renderer-list site supplies camera, opaque flag and projection orientation", () =>
        {
            var pass = urp.GetType(passName);
            var data = pass.NestedTypes.Single(t => t.Name == "PassData");
            var method = pass.Methods.Single(m => m.Name == "ExecutePass");
            Require(method.IsStatic && method.HasBody && method.ReturnType.FullName == "System.Void" &&
                    method.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(
                        new[] { raster, data.FullName, list, list, "System.Boolean" }) && method.Parameters[4].Name == "yFlip",
                "ExecutePass no longer provides the expected renderer list, pass data and yFlip arguments.");
            var init = pass.Methods.Single(m => m.Name == "InitPassData");
            foreach (var (name, type) in new[] { ("cameraData", "UniversalCameraData"), ("isOpaque", "Boolean") })
            {
                var field = data.Fields.Single(f => f.Name == name);
                Require(!field.IsStatic && field.FieldType.Name == type &&
                        init.Body.Instructions.Any(i => i.OpCode == OpCodes.Stfld && i.Operand is FieldReference f &&
                            f.FullName == field.FullName), "PassData field missing or no longer initialized: " + name);
            }
            var draw = method.Body.Instructions.Single(i => i.Operand is MethodReference m &&
                m.DeclaringType.FullName == raster && m.Name == "DrawRendererList");
            Require(draw.OpCode == OpCodes.Callvirt && draw.Previous.OpCode == OpCodes.Ldarg_2 &&
                    draw.Previous.Previous.OpCode == OpCodes.Ldarg_0 &&
                    ((MethodReference)draw.Operand).Parameters.Single().ParameterType.FullName == list,
                "The ordinary draw must use cmd and rendererList, never the error-material list.");
            Require(pass.NestedTypes.SelectMany(t => t.Methods).Concat(pass.Methods).Any(m => m.HasBody &&
                    m.Body.Instructions.Any(i => i.Operand is MethodReference target && target.FullName == method.FullName) &&
                    m.Body.Instructions.Any(i => i.Operand is MethodReference flip && flip.Name == "IsHandleYFlipped")),
                "Render Graph no longer calls ExecutePass with the active render target orientation.");
        });
        check("Unity 6 raster command buffer forwards renderer lists and plugin callback data", () =>
        {
            using var core = AssemblyDefinition.ReadAssembly(Path.Combine(directory, "Unity.RenderPipelines.Core.Runtime.dll"));
            var commands = core.MainModule.GetType(raster);
            foreach (var name in new[] { "DrawRendererList", "IssuePluginEventAndData" })
            {
                var expected = name == "DrawRendererList" ? new[] { list } :
                    new[] { "System.IntPtr", "System.Int32", "System.IntPtr" };
                var method = commands.Methods.Single(m => m.Name == name &&
                    m.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(expected));
                Require(method.IsPublic && !method.IsStatic && method.HasBody &&
                    method.Body.Instructions.Count(i => i.Operand is MethodReference target &&
                        target.DeclaringType.Name == "CommandBuffer" && target.Name == name) == 1,
                    name + " no longer forwards to the wrapped Unity command buffer.");
            }
        });
    }

    private static void VerifyUnity6Foveation(Action<string, Action> check, TypeDefinition runtime)
    {
        check("Windows D3D11 hooks the Unity 6 opaque renderer list", () =>
        {
            var install = runtime.Methods.Single(m => m.Name == "InstallOpaqueHook");
            var constants = install.Body.Instructions.Select(i => i.Operand).OfType<string>().ToArray();
            Require(constants.Contains("ExecutePass") && constants.Contains("WrapOpaqueDraw") &&
                    install.Body.Instructions.Any(i => i.Operand is MethodReference m && m.Name == "Patch"),
                "Expected a Harmony transpiler for DrawObjectsPass.ExecutePass.");
            var wrap = runtime.Methods.Single(m => m.Name == "WrapOpaqueDraw");
            var il = new[] { wrap }.Concat(runtime.NestedTypes.Where(t => t.Name.StartsWith("<WrapOpaqueDraw>"))
                .SelectMany(t => t.Methods).Where(m => m.Name == "MoveNext"))
                .SelectMany(m => m.Body.Instructions).ToList();
            foreach (var name in new[] { "cameraData", "isOpaque", "DrawRendererList", "Draw" })
                Require(il.Any(i => i.Operand as string == name || i.Operand is MemberReference member && member.Name == name),
                    "Missing draw substitution input: " + name);
            Require(runtime.Module.GetType("NOVR.Rendering.FixedFoveationNative") != null,
                "Missing Windows native bridge.");
        });
        check("Windows scopes begin and restore around an opaque draw on the same command buffer", () =>
        {
            var draw = runtime.Methods.Single(m => m.Name == "Draw");
            Require(draw.IsStatic && draw.ReturnType.FullName == "System.Void" &&
                    draw.Parameters.Select(p => p.ParameterType.Name).SequenceEqual(
                        new[] { "RasterCommandBuffer", "RendererList", "UniversalCameraData", "Boolean", "Boolean" }),
                "The wrapper must consume the original draw arguments followed by camera, opacity and Y orientation.");
            var body = draw.Body.Instructions.ToList();
            var events = body.Where(i => i.Operand is MethodReference m && m.DeclaringType.Name == "RasterCommandBuffer" &&
                                        m.Name == "IssuePluginEventAndData").ToArray();
            Require(events.Length == 3, "Expected Begin, End, and an emergency Reset raster callback.");
            var begin = events[0];
            var end = events[1];
            var reset = events[2];
            Require(body.Any(i => i.Offset > end.Offset && i.Offset < reset.Offset &&
                    i.Operand is FieldReference f && f.Name == "ResetEvent") &&
                    draw.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Catch &&
                    h.TryStart.Offset <= end.Offset && end.Offset < h.TryEnd.Offset &&
                    h.HandlerStart.Offset <= reset.Offset && reset.Offset < h.HandlerEnd.Offset),
                "A failed End submission must issue a full-rate Reset in the original command buffer.");
            var guardedDraw = body.Single(i => i.Offset > begin.Offset && i.Offset < end.Offset &&
                i.Operand is MethodReference m && m.DeclaringType.Name == "RasterCommandBuffer" && m.Name == "DrawRendererList");
            Require(body.Any(i => i.Offset < begin.Offset && i.Operand is MethodReference m && m.Name == "PrepareScope") &&
                    body.Any(i => i.Offset < begin.Offset && i.Operand is FieldReference f && f.Name == "BeginEvent") &&
                    body.Any(i => i.Offset > guardedDraw.Offset && i.Offset < end.Offset &&
                        i.Operand is FieldReference f && f.Name == "EndEvent"),
                "The callbacks must bracket the actual draw with an acquired scope.");
            Require(draw.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Finally &&
                    h.TryStart.Offset <= guardedDraw.Offset && guardedDraw.Offset < h.TryEnd.Offset &&
                    h.HandlerStart.Offset <= end.Offset && (h.HandlerEnd == null || end.Offset < h.HandlerEnd.Offset)),
                "Restoration must be in a finally block even if DrawRendererList throws.");
        });
        check("Windows shading resolves a per-eye center and validates XR before acquiring a scope", () =>
        {
            var prepare = runtime.Methods.Single(m => m.Name == "PrepareScope");
            var members = prepare.Body.Instructions.Select(i => i.Operand).OfType<MemberReference>().Select(m => m.Name).ToList();
            int acquire = members.IndexOf("AcquireScope");
            foreach (var name in new[] { "get_multipassId", "get_singlePassEnabled", "get_viewCount", "get_supportsFoveatedRendering",
                                         "Reject", "TryGetUnzoomedMainProjection", "GetViewMatrix", "ResolveCenter",
                                         "RenderLevelForEye", "ScopeRadii" })
                Require(members.IndexOf(name) >= 0 && members.IndexOf(name) < acquire,
                    "Missing XR check or center resolution before AcquireScope: " + name);
            Require(runtime.Methods.Any(m => m.Name == "ResolveCenter" &&
                    m.Body.Instructions.Any(i => i.Operand is MethodReference target && target.Name == "ResolveGaze")),
                "The selected eye must be able to use tracked gaze.");
            Require(runtime.Methods.Single(m => m.Name == "ResolveGaze").Body.Instructions.Any(i =>
                    i.Operand is MethodReference m && m.DeclaringType.Name == "NovrEyeGaze" && m.Name == "Read"),
                "The Windows gaze path must use OpenXR eye input.");
        });
    }

    private static void VerifyFoveation(Action<string, Action> check, ModuleDefinition module)
    {
        check("Local URP metadata: fixed foveation Harmony entry point accepts ref RenderingData", () =>
        {
            var renderer = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.ScriptableRenderer");
            var candidates = renderer.Methods.Where(m => m.Name == "AddRenderPasses").ToArray();
            Require(candidates.Length == 1, "ScriptableRenderer.AddRenderPasses is missing or has ambiguous overloads.");
            var method = candidates[0];
            Require(!method.IsStatic && method.HasBody && !method.HasGenericParameters &&
                    method.ReturnType.FullName == "System.Void" && method.Parameters.Count == 1 &&
                    method.Parameters[0].ParameterType.FullName == "UnityEngine.Rendering.Universal.RenderingData&" &&
                    method.Parameters[0].Name == "renderingData",
                "ScriptableRenderer.AddRenderPasses no longer matches the fixed-foveation postfix signature.");
        });
        check("Local URP metadata: native render-pass control remains nonpublic readable and writable", () =>
        {
            var pass = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.ScriptableRenderPass");
            var property = pass.Properties.SingleOrDefault(p => p.Name == "useNativeRenderPass");
            Require(property?.PropertyType.FullName == "System.Boolean" && property.Parameters.Count == 0 &&
                    property.GetMethod is { IsPublic: false, IsStatic: false, HasBody: true } getter &&
                    getter.Parameters.Count == 0 && getter.ReturnType.FullName == "System.Boolean" &&
                    property.SetMethod is { IsPublic: false, IsStatic: false, HasBody: true } setter &&
                    setter.Parameters.Count == 1 && setter.Parameters[0].ParameterType.FullName == "System.Boolean" &&
                    setter.ReturnType.FullName == "System.Void",
                "ScriptableRenderPass.useNativeRenderPass cannot be read and disabled with the current reflection flags.");
        });
        check("Local URP metadata: renderer mode remains a nonpublic readable forward-mode enum", () =>
        {
            var renderer = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.UniversalRenderer");
            var property = renderer.Properties.SingleOrDefault(p => p.Name == "renderingModeRequested");
            Require(property != null && property.Parameters.Count == 0 &&
                    property.GetMethod is { IsPublic: false, IsStatic: false, HasBody: true } getter && getter.Parameters.Count == 0,
                "UniversalRenderer.renderingModeRequested cannot be read with the current reflection flags.");
            var mode = module.Types.SingleOrDefault(t => t.FullName == property!.PropertyType.FullName);
            Require(mode is { IsEnum: true } && mode.Fields.Any(f => f.Name == "Forward") && mode.Fields.Any(f => f.Name == "ForwardPlus"),
                "UniversalRenderer.renderingModeRequested no longer exposes the expected Forward/ForwardPlus enum names.");
        });
        check("Local URP metadata: full-rate foliage can split the forward opaque pass", () =>
        {
            var renderer = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.UniversalRenderer");
            var opaque = renderer.Fields.SingleOrDefault(f => f.Name == "m_RenderOpaqueForwardPass");
            Require(opaque is { IsStatic: false } && opaque.FieldType.FullName == "UnityEngine.Rendering.Universal.Internal.DrawObjectsPass",
                "UniversalRenderer.m_RenderOpaqueForwardPass is missing or no longer a DrawObjectsPass.");
            var pass = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.Internal.DrawObjectsPass");
            var filtering = pass.Fields.SingleOrDefault(f => f.Name == "m_FilteringSettings");
            Require(filtering is { IsStatic: false } && filtering.FieldType.FullName == "UnityEngine.Rendering.FilteringSettings",
                "DrawObjectsPass.m_FilteringSettings is missing or changed type.");
            var execute = pass.Methods.Where(m => m.Name == "Execute" && !m.IsStatic).ToArray();
            Require(execute.Length == 1 && execute[0].HasBody && execute[0].Parameters.Count == 2 &&
                    execute[0].Parameters[0].ParameterType.FullName == "UnityEngine.Rendering.ScriptableRenderContext" &&
                    execute[0].Parameters[0].Name == "context" &&
                    execute[0].Parameters[1].ParameterType.FullName == "UnityEngine.Rendering.Universal.RenderingData&" &&
                    execute[0].Parameters[1].Name == "renderingData",
                "DrawObjectsPass.Execute no longer matches the full-rate foliage prefix/postfix signature.");
            // The patch reads the filter on every call; Execute must copy it into its pass data.
            Require(execute[0].Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_FilteringSettings"),
                "DrawObjectsPass.Execute no longer reads m_FilteringSettings, so narrowing it would not split the pass.");
        });
    }

    private static void VerifyShadows(Action<string, Action> check, ModuleDefinition module)
    {
        check("Local URP metadata: the sun shadow pass can keep the first eye's map for the second eye", () =>
        {
            // SharedEyeShadows relies on this exact shape of the pass; any
            // difference must be reviewed before the option is trusted again.
            var pass = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.Internal.MainLightShadowCasterPass");
            MethodDefinition One(string name) => pass.Methods.Single(m => m.Name == name);
            bool Calls(MethodDefinition method, string type, string name) => method.Body.Instructions.Any(i =>
                i.Operand is MethodReference call && call.DeclaringType.Name == type && call.Name == name);
            int First(MethodDefinition method, Func<Mono.Cecil.Cil.Instruction, bool> match) =>
                method.Body.Instructions.Select((instruction, index) => (instruction, index)).Where(x => match(x.instruction)).Select(x => x.index).DefaultIfEmpty(-1).First();
            var empty = pass.Fields.SingleOrDefault(f => f.Name == "m_CreateEmptyShadowmap");
            Require(empty is { IsStatic: false } && empty.FieldType.FullName == "System.Boolean", "m_CreateEmptyShadowmap is missing or changed type.");
            var setup = One("Setup");
            Require(setup.ReturnType.FullName == "System.Boolean" && setup.Parameters.Count == 1 &&
                    setup.Parameters[0].ParameterType.FullName == "UnityEngine.Rendering.Universal.RenderingData&" && setup.Parameters[0].Name == "renderingData",
                "MainLightShadowCasterPass.Setup no longer matches the patch signature.");
            // A camera without shadow support must leave an earlier map's cascade data alone.
            var supports = First(setup, i => i.Operand is FieldReference f && f.Name == "supportsMainLightShadows");
            var clear = First(setup, i => i.Operand is MethodReference m && m.Name == "Clear" && m.DeclaringType.Name == "MainLightShadowCasterPass");
            Require(supports >= 0 && clear > supports, "Setup no longer checks supportsMainLightShadows before clearing its cascade data.");
            Require(setup.Body.Instructions.Any(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Stfld && i.Operand is FieldReference f && f.Name == "m_CreateEmptyShadowmap"),
                "Setup no longer decides m_CreateEmptyShadowmap.");
            var configure = One("Configure");
            Require(Calls(configure, "ScriptableRenderPass", "ConfigureTarget") && Calls(configure, "ScriptableRenderPass", "ConfigureClear") &&
                    configure.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name == "m_CreateEmptyShadowmap"),
                "Configure no longer selects and clears the shadow map target itself.");
            var execute = One("Execute");
            Require(execute.Parameters.Count == 2 && Calls(execute, "MainLightShadowCasterPass", "RenderMainLightCascadeShadowmap") &&
                    Calls(execute, "CommandBuffer", "SetGlobalTexture"), "Execute no longer draws the cascades and binds the map in one call.");
            var render = One("RenderMainLightCascadeShadowmap");
            var slice = First(render, i => i.Operand is MethodReference m && m.DeclaringType.Name == "ShadowUtils" && m.Name == "RenderShadowSlice" && m.Parameters.Count == 6);
            var constants = First(render, i => i.Operand is MethodReference m && m.Name == "SetupMainLightShadowReceiverConstants");
            Require(slice >= 0 && constants > slice, "The cascade draws are no longer separate from the receiver constants that follow them.");
            Require(render.Body.Instructions.Count(i => i.Operand is MethodReference m && m.DeclaringType.Name == "CommandBuffer" &&
                    (m.Name == "SetRenderTarget" || m.Name == "ClearRenderTarget")) == 0,
                "RenderMainLightCascadeShadowmap now clears or rebinds the map itself; skipping the slices would leave it empty.");
            var utils = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.ShadowUtils");
            var sliceMethod = utils.Methods.SingleOrDefault(m => m.Name == "RenderShadowSlice" && m.Parameters.Count == 6);
            Require(sliceMethod is { IsStatic: true, IsPublic: true } &&
                    sliceMethod.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(new[]
                    {
                        "UnityEngine.Rendering.CommandBuffer", "UnityEngine.Rendering.ScriptableRenderContext&",
                        "UnityEngine.Rendering.Universal.ShadowSliceData&", "UnityEngine.Rendering.ShadowDrawingSettings&",
                        "UnityEngine.Matrix4x4", "UnityEngine.Matrix4x4"
                    }), "ShadowUtils.RenderShadowSlice no longer has the six-argument overload the patch targets.");
            // URP resets the shadow keywords at the start of every camera, which is why the pass must still run.
            var renderer = module.Types.Single(t => t.FullName == "UnityEngine.Rendering.Universal.ScriptableRenderer");
            Require(renderer.Methods.Any(m => m.HasBody && m.Body.Instructions.Any(i => i.Operand is MethodReference call && call.Name == "DisableShaderKeyword")),
                "ScriptableRenderer no longer resets rendering keywords per camera; the reuse path needs review.");
        });
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
