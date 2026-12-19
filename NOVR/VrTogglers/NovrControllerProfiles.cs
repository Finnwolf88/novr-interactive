using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Features.Interactions;

namespace UnityEngine.XR.OpenXR;

public static class NovrControllerProfiles
{
    private static readonly FieldInfo FeaturesField = RequireField(typeof(OpenXRSettings), "features");
    private static readonly FieldInfo NameUiField = RequireField(typeof(OpenXRFeature), "nameUi");
    private static readonly FieldInfo FeatureIdField = RequireField(typeof(OpenXRFeature), "featureIdInternal");
    private static readonly FieldInfo CompanyField = RequireField(typeof(OpenXRFeature), "company");
    private static readonly FieldInfo ExtensionsField = RequireField(typeof(OpenXRFeature), "openxrExtensionStrings");
    private static readonly FieldInfo RequiredField = RequireField(typeof(OpenXRFeature), "required");
    private static readonly MethodInfo? RegisterDeviceLayoutMethod =
        typeof(OpenXRInteractionFeature).GetMethod("RegisterDeviceLayout", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    // NOVR creates its loader at runtime, without Unity's serialized XR settings asset.
    // Register input profiles before loader initialization, or only the HMD is exposed.
    public static void EnableNovrControllerProfiles(this OpenXRSettings settings)
    {
        if (settings == null)
            throw new ArgumentNullException(nameof(settings));
        var existing = (OpenXRFeature[]?)FeaturesField.GetValue(settings);
        var profiles = existing != null ? new List<OpenXRFeature>(existing) : new List<OpenXRFeature>();

#if NOVR_UNITY6
        if (NOVR.Compatibility.D3D11Startup.ProtonVulkan &&
            !profiles.Exists(profile => profile is NOVR.VrTogglers.ProtonVulkanFeature))
        {
            var binding = ScriptableObject.CreateInstance<NOVR.VrTogglers.ProtonVulkanFeature>();
            NameUiField.SetValue(binding, "Proton Vulkan");
            FeatureIdField.SetValue(binding, "novr.proton.vulkan");
            CompanyField.SetValue(binding, "NOVR");
            binding.enabled = true;
            profiles.Add(binding);
        }
#endif
        TryAddOptional(() => AddOculusTouch(profiles));
        // Standard Touch remains available on SteamVR. These optional profiles
        // use their existing OnInstanceCreate extension guards, so a runtime
        // without Plus/Pro support simply keeps the standard Touch bindings.
        TryAddOptional(() => AddQuestPlus(profiles));
        TryAddOptional(() => AddQuestPro(profiles));
        TryAddOptional(() => AddValveIndex(profiles));
        TryAddOptional(() => AddHpReverbG2(profiles));
        TryAddOptional(() => AddHtcVive(profiles));
        TryAddOptional(() => AddMicrosoftMotion(profiles));
        TryAddOptional(() => AddSteamFrame(profiles));
        // Gaze is optional input, independent of the rendering backend. The
        // feature's extension guard leaves unsupported headsets fully usable.
        TryAddOptional(() => AddEyeGaze(profiles));

        FeaturesField.SetValue(settings, profiles.ToArray());
        EnsureInputSystemLayouts(profiles);
    }

    // Upstream Unity.XR.OpenXR builds without ENABLE_INPUT_SYSTEM skip
    // OpenXRInput.RegisterLayouts(), leaving Haptic/Pose and interaction device
    // layouts unregistered. Register them explicitly before initializing the loader.
    private static void EnsureInputSystemLayouts(List<OpenXRFeature> profiles)
    {
        TryAddOptional(RegisterHapticLayout);
        TryAddOptional(RegisterPoseLayout);
        TryAddOptional(RegisterHmdLayout);
        if (RegisterDeviceLayoutMethod == null)
            return;
        for (var i = 0; i < profiles.Count; i++)
        {
            if (profiles[i] is OpenXRInteractionFeature interaction)
                TryAddOptional(() => RegisterDeviceLayoutMethod.Invoke(interaction, null));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegisterHapticLayout()
    {
        UnityEngine.InputSystem.InputSystem.RegisterLayout(typeof(UnityEngine.XR.OpenXR.Input.HapticControl), "Haptic");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegisterPoseLayout()
    {
#pragma warning disable CS0618
        UnityEngine.InputSystem.InputSystem.RegisterLayout(typeof(UnityEngine.XR.OpenXR.Input.PoseControl), "Pose");
#pragma warning restore CS0618
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RegisterHmdLayout()
    {
        var hmdType = typeof(OpenXRSettings).Assembly.GetType("UnityEngine.XR.OpenXR.Input.OpenXRHmd", throwOnError: false);
        if (hmdType == null)
            return;
        UnityEngine.InputSystem.InputSystem.RegisterLayout(hmdType,
            matches: new InputDeviceMatcher()
                .WithInterface(XRUtilities.InterfaceMatchAnyVersion)
                .WithProduct("Head Tracking - OpenXR")
                .WithManufacturer("OpenXR"));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddOculusTouch(List<OpenXRFeature> profiles)
    {
        AddProfile<OculusTouchControllerProfile>(profiles, OculusTouchControllerProfile.featureId);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddQuestPlus(List<OpenXRFeature> profiles)
    {
        var feature = AddProfile<MetaQuestTouchPlusControllerProfile>(profiles, MetaQuestTouchPlusControllerProfile.featureId);
        ExtensionsField.SetValue(feature, "XR_META_touch_controller_plus");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddQuestPro(List<OpenXRFeature> profiles)
    {
        var feature = AddProfile<MetaQuestTouchProControllerProfile>(profiles, MetaQuestTouchProControllerProfile.featureId);
        ExtensionsField.SetValue(feature, "XR_FB_touch_controller_pro");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddValveIndex(List<OpenXRFeature> profiles)
    {
        AddProfile<ValveIndexControllerProfile>(profiles, ValveIndexControllerProfile.featureId);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddHpReverbG2(List<OpenXRFeature> profiles)
    {
        var feature = AddProfile<HPReverbG2ControllerProfile>(profiles, HPReverbG2ControllerProfile.featureId);
        ExtensionsField.SetValue(feature, "XR_EXT_hp_mixed_reality_controller");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddHtcVive(List<OpenXRFeature> profiles)
    {
        AddProfile<HTCViveControllerProfile>(profiles, HTCViveControllerProfile.featureId);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddMicrosoftMotion(List<OpenXRFeature> profiles)
    {
        AddProfile<MicrosoftMotionControllerProfile>(profiles, MicrosoftMotionControllerProfile.featureId);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddSteamFrame(List<OpenXRFeature> profiles)
    {
        var feature = AddProfile<Valve.OpenXR.Utils.SteamFrameControllerProfile>(
            profiles, Valve.OpenXR.Utils.SteamFrameControllerProfile.featureId);
        CompanyField.SetValue(feature, "Valve");
        ExtensionsField.SetValue(feature, "XR_VALVE_frame_controller_interaction");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void AddEyeGaze(List<OpenXRFeature> profiles)
    {
        var feature = AddProfile<EyeGazeInteraction>(profiles, EyeGazeInteraction.featureId);
        ExtensionsField.SetValue(feature, EyeGazeInteraction.extensionString);
        RequiredField.SetValue(feature, false);
    }

    private static void TryAddOptional(Action add)
    {
        try
        {
            add();
        }
        catch (Exception error) when (error is TypeLoadException or MissingMemberException or TargetInvocationException)
        {
        }
    }

    private static T AddProfile<T>(List<OpenXRFeature> profiles, string id) where T : OpenXRInteractionFeature
    {
        T? feature = null;
        for (var i = 0; i < profiles.Count; i++)
        {
            if (profiles[i] is T existing)
            {
                feature = existing;
                break;
            }
        }
        if (feature == null)
        {
            feature = (T)(object)ScriptableObject.CreateInstance(typeof(T));
            NameUiField.SetValue(feature, typeof(T).Name);
            FeatureIdField.SetValue(feature, id);
            CompanyField.SetValue(feature, "Unity");
            profiles.Add(feature);
        }
        feature.enabled = true;
        return feature;
    }

    private static FieldInfo RequireField(Type type, string name)
    {
        for (var current = type; current != null; current = current.BaseType)
        {
            var field = current.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null)
                return field;
        }
        throw new MissingFieldException(type.FullName, name);
    }
}
