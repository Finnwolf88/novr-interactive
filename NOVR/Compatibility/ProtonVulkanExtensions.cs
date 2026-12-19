using System;
using System.Runtime.InteropServices;

namespace NOVR.Compatibility;

// UnityOpenXR prefers enable2 when both bindings are present. In this player its
// device creation callback is incompatible with Wine's Vulkan device wrapper.
// Present the original Vulkan binding to this loader only, never to other apps.
internal static class ProtonVulkanExtensions
{
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate int Enumerate(IntPtr layer, uint capacity, out uint count, IntPtr properties);

    // XrExtensionProperties on x64. Keep caller-owned type, next and padding.
    private const int Stride = 152, NameOffset = 16, NameBytes = 128, Payload = NameBytes + sizeof(uint);
    internal static Enumerate Select(Enumerate original)
    {
        if (IntPtr.Size != 8 || original(IntPtr.Zero, 0, out uint n, IntPtr.Zero) != 0 || n < 2 || n > 4096)
            return original;
        var scratch = new byte[n * Stride];
        for (int i = 0; i < n; i++) scratch[i * Stride] = 2; // XR_TYPE_EXTENSION_PROPERTIES
        var pin = GCHandle.Alloc(scratch, GCHandleType.Pinned);
        try
        {
            var data = pin.AddrOfPinnedObject();
            if (original(IntPtr.Zero, n, out uint actual, data) != 0 || actual != n) return original;
            int omit = -1;
            bool first = false;
            for (int i = 0; i < n; i++)
            {
                int offset = Stride * i + NameOffset;
                int end = Array.IndexOf(scratch, (byte)0, offset, NameBytes);
                if (end < 0) return original;
                var name = Marshal.PtrToStringAnsi(IntPtr.Add(data, offset), end - offset);
                if (name == "XR_KHR_vulkan_enable") first = true;
                if (name == "XR_KHR_vulkan_enable2") omit = i;
            }
            if (!first || omit < 0) return original;
            return (IntPtr layer, uint capacity, out uint count, IntPtr properties) =>
            {
                if (layer != IntPtr.Zero) return original(layer, capacity, out count, properties);
                count = n - 1;
                if (capacity == 0) return 0;
                if (capacity < count) return -11; // XR_ERROR_SIZE_INSUFFICIENT
                if (properties == IntPtr.Zero) return -1;
                for (int i = 0; i < count; i++)
                {
                    int src = i >= omit ? i + 1 : i;
                    Marshal.Copy(scratch, src * Stride + NameOffset, IntPtr.Add(properties, i * Stride + NameOffset), Payload);
                }
                return 0;
            };
        }
        finally { pin.Free(); }
    }
}
