using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.XR.Management;

namespace NOVR.VrTogglers;

// The Linux player uses LinuxXR v0.3.3's OpenXR/Vulkan subsystems. Register
// the manifest and preload the native plugin before Unity creates its device.
internal sealed class LinuxPlayerLoader : XRLoaderHelper
{
    [DllImport("LinuxXR", EntryPoint = "LinuxXR_SetSettings", CallingConvention = CallingConvention.Cdecl)]
    private static extern void Configure(string runtime, int originFloor, int singlePass, int mirrorMode, float renderScale, int verbose);
    [DllImport("LinuxXR", EntryPoint = "LinuxXR_GetVersion", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr GetVersion();
    private XRDisplaySubsystem Display => GetLoadedSubsystem<XRDisplaySubsystem>();
    private XRInputSubsystem Input => GetLoadedSubsystem<XRInputSubsystem>();

    public override bool Initialize()
    {
        if (Application.platform != RuntimePlatform.LinuxPlayer || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Vulkan)
            throw new InvalidOperationException("The native Linux VR player requires Vulkan. Use the NOVR native launcher.");
        var version = Marshal.PtrToStringAnsi(GetVersion());
        var singlePass = Environment.GetEnvironmentVariable("NOVR_LINUX_SINGLE_PASS") == "1" &&
            Environment.GetEnvironmentVariable("NOVR_LINUX_VRS") != "1";
        Debug.Log($"[NOVR] Native LinuxXR {version}, Vulkan {(singlePass ? "single-pass instanced" : "multipass")}, runtime {Environment.GetEnvironmentVariable("XR_RUNTIME_JSON")}");
        var displays = new List<XRDisplaySubsystemDescriptor>();
        var inputs = new List<XRInputSubsystemDescriptor>();
        SubsystemManager.GetSubsystemDescriptors(displays);
        SubsystemManager.GetSubsystemDescriptors(inputs);
        if (!displays.Exists(x => x.id == "LinuxXR Display") || !inputs.Exists(x => x.id == "LinuxXR Input"))
            throw new InvalidOperationException("LinuxXR display/input descriptors missing. Check the native provider and startup manifest.");
        // NOVR blits only separate eye textures. For instanced rendering the
        // provider can select slice zero of the texture array itself.
        var requested = Environment.GetEnvironmentVariable("NOVR_DESKTOP_MIRROR");
        var mirror = requested == "0" || requested == "1" && !singlePass ? 3 : 0;
        Configure(Environment.GetEnvironmentVariable("XR_RUNTIME_JSON") ?? "auto", 0, singlePass ? 1 : 0, mirror, 1f, 0);
        try
        {
            CreateSubsystem<XRDisplaySubsystemDescriptor, XRDisplaySubsystem>(displays, "LinuxXR Display");
            CreateSubsystem<XRInputSubsystemDescriptor, XRInputSubsystem>(inputs, "LinuxXR Input");
            if (Display == null || Input == null)
                throw new InvalidOperationException("LinuxXR could not initialize display and input. Check the SteamVR session and Vulkan extensions.");
            return true;
        }
        catch
        {
            Deinitialize();
            throw;
        }
    }

    public override bool Start()
    {
        StartSubsystem<XRDisplaySubsystem>();
        StartSubsystem<XRInputSubsystem>();
        var active = Display != null && Display.running && Input != null && Input.running;
        Debug.Log($"[NOVR] LinuxXR display={Display?.running} input={Input?.running} XRSettings={XRSettings.enabled}");
        return active;
    }
    public override bool Stop()
    {
        StopSubsystem<XRInputSubsystem>();
        StopSubsystem<XRDisplaySubsystem>();
        return true;
    }
    public override bool Deinitialize()
    {
        DestroySubsystem<XRInputSubsystem>();
        DestroySubsystem<XRDisplaySubsystem>();
        return base.Deinitialize();
    }
}
