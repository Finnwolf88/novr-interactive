using System;
using System.Runtime.InteropServices;
using NOVR.Compatibility;
using UnityEngine;
using UnityEngine.XR.OpenXR.Features;

namespace NOVR.VrTogglers;

// Only installed for an explicit Proton Vulkan launch. Let Unity negotiate
// the session with the existing Vulkan device through XR_KHR_vulkan_enable.
internal sealed class ProtonVulkanFeature : OpenXRFeature
{
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate int Lookup(ulong instance, IntPtr name, out IntPtr function);

    // Unity holds unmanaged pointers to these delegates through XR shutdown.
    private static readonly Lookup Hook = Resolve;
    private static Lookup? _lookup;
    private static ProtonVulkanExtensions.Enumerate? _enumerate;

    protected override IntPtr HookGetInstanceProcAddr(IntPtr func)
    {
        if (func == IntPtr.Zero || !D3D11Startup.ProtonVulkan) return func;
        _lookup = Marshal.GetDelegateForFunctionPointer<Lookup>(func);
        _enumerate = null;
        return Marshal.GetFunctionPointerForDelegate(Hook);
    }

    private static int Resolve(ulong instance, IntPtr name, out IntPtr function)
    {
        function = IntPtr.Zero;
        try
        {
            int result = _lookup!(instance, name, out function);
            if (result == 0 && function != IntPtr.Zero &&
                Marshal.PtrToStringAnsi(name) == "xrEnumerateInstanceExtensionProperties")
            {
                if (_enumerate == null)
                {
                    var original = Marshal.GetDelegateForFunctionPointer<ProtonVulkanExtensions.Enumerate>(function);
                    _enumerate = ProtonVulkanExtensions.Select(original);
                    if (_enumerate != original)
                        Debug.Log("[NOVR] Using the OpenXR Vulkan 1 binding for Proton.");
                }
                function = Marshal.GetFunctionPointerForDelegate(_enumerate);
            }
            return result;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NOVR] Could not select a Proton Vulkan binding. " + e.Message);
            function = IntPtr.Zero;
            return -6;
        }
    }
}
