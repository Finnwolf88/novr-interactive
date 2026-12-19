using System.Runtime.InteropServices;
using System.Text;
using NOVR.Compatibility;

internal static class ProtonVulkanExtensionChecks
{
    // Independent Win64 XrExtensionProperties layout, including the alignment
    // before next and the trailing padding before the following record.
    private const int Stride = 152, Next = 8, Name = 16, Version = 144;
    private const int Type = 2, Insufficient = -11;
    private const string V1 = "XR_KHR_vulkan_enable", V2 = "XR_KHR_vulkan_enable2";

    internal static void Run(Action<bool, string> check)
    {
        const string first = "XR_EXT_eye_gaze_interaction", last = "XR_KHR_D3D11_enable";
        var longest = "XR_EXT_" + new string('a', 120);
        foreach (var names in new[]
        {
            Array.Empty<string>(), new[] { V1 }, new[] { V2 }, new[] { first, last },
            new[] { first, V1, last }, new[] { V2, V1 + "_suffix" },
            new[] { V1, V2 }, new[] { V2, first, V1, last },
            new[] { first, V2, longest, V1, V2 + "_suffix", last }, new[] { first, V1, last, V2 }
        })
        {
            var all = names.Select((name, index) => (name, version: 101 + 7 * index)).ToArray();
            var expected = all.Where(entry => IntPtr.Size != 8 || entry.name != V2 || !names.Contains(V1)).ToArray();
            var layer = Marshal.StringToHGlobalAnsi("XR_APILAYER_TEST_example");
            // Reserve guard records even around short-capacity requests. A bad
            // write will fail the check without corrupting the test process.
            int bytes = (all.Length + 5) * Stride;
            var storage = Marshal.AllocHGlobal(bytes);
            var buffer = storage + Stride;
            var layerCalls = 0;
            int Original(IntPtr requestedLayer, uint capacity, out uint count, IntPtr properties)
            {
                if (requestedLayer != IntPtr.Zero)
                {
                    check(requestedLayer == layer, "Layer pointer forwarded intact");
                    layerCalls++;
                }
                count = (uint)all.Length;
                if (capacity == 0) return 0;
                if (capacity < count) return Insufficient;
                for (int i = 0; i < all.Length; ++i)
                {
                    var slot = properties + i * Stride;
                    check(Marshal.ReadInt32(slot) == Type && Marshal.ReadIntPtr(slot, Next) == IntPtr.Zero,
                        "Each runtime output record has its input header initialized");
                    var encoded = Encoding.ASCII.GetBytes(all[i].name + "\0");
                    Marshal.Copy(encoded, 0, slot + Name, encoded.Length);
                    Marshal.WriteInt32(slot, Version, all[i].version);
                }
                return 0;
            }
            try
            {
                ProtonVulkanExtensions.Enumerate runtime = Original;
                var enumerate = ProtonVulkanExtensions.Select(runtime);
                if (expected.Length == all.Length)
                    check(ReferenceEquals(enumerate, runtime), "No complete binding pair leaves the runtime untouched");
                else
                {
                    check(enumerate(IntPtr.Zero, (uint)expected.Length, out var count, IntPtr.Zero) == -1 &&
                          count == expected.Length, "A nonzero capacity requires valid output storage");
                    // The caller owns the header and padding. Give the first
                    // record a non-null chain to catch whole-record copies.
                    Marshal.WriteInt32(buffer, Type);
                    Marshal.WriteIntPtr(buffer, Next, storage);
                    Marshal.WriteInt32(buffer, 4, 0x12345678);
                    Marshal.WriteInt32(buffer, 148, 0x76543210);
                    check(enumerate(IntPtr.Zero, (uint)expected.Length, out _, buffer) == 0 &&
                          Marshal.ReadIntPtr(buffer, Next) == storage && Marshal.ReadInt32(buffer, 4) == 0x12345678 &&
                          Marshal.ReadInt32(buffer, 148) == 0x76543210, "Filtered results preserve next and padding");
                }
                void Verify(IntPtr requestedLayer, (string name, int version)[] visible)
                {
                    check(enumerate(requestedLayer, 0, out var count, IntPtr.Zero) == 0 && count == visible.Length,
                        "Count-only query reports the exact number of visible extensions");
                    foreach (var capacity in new[] { 1, visible.Length - 1, visible.Length, all.Length + 2 }.Where(n => n > 0).Distinct())
                    {
                        var initial = Enumerable.Repeat((byte)0xcd, bytes).ToArray();
                        Marshal.Copy(initial, 0, storage, bytes);
                        for (int i = 0; i < capacity; ++i)
                        {
                            Marshal.WriteInt32(buffer + i * Stride, Type);
                            Marshal.WriteIntPtr(buffer + i * Stride, Next, IntPtr.Zero);
                        }
                        var result = enumerate(requestedLayer, (uint)capacity, out count, buffer);
                        check(count == visible.Length && result == (capacity < count ? Insufficient : 0),
                            "Short, exact and oversized arrays agree with the count-only query");
                        var actual = new byte[bytes];
                        Marshal.Copy(storage, actual, 0, bytes);
                        check(actual.Take(Stride).All(b => b == 0xcd) &&
                              actual.Skip((capacity + 1) * Stride).All(b => b == 0xcd),
                            "Enumeration never writes outside the caller's advertised capacity");
                        if (result != 0) continue;
                        for (int i = 0; i < visible.Length; ++i)
                        {
                            var slot = buffer + i * Stride;
                            var expectedName = visible[i].name;
                            check(Marshal.ReadInt32(slot) == Type && Marshal.ReadIntPtr(slot, Next) == IntPtr.Zero &&
                                  Marshal.PtrToStringAnsi(slot + Name, expectedName.Length) == expectedName &&
                                  Marshal.ReadByte(slot, Name + expectedName.Length) == 0 &&
                                  Marshal.ReadInt32(slot, Version) == visible[i].version,
                                "Retained extension order, header, null-terminated name and original version survive filtering");
                        }
                    }
                }
                Verify(IntPtr.Zero, expected);
                Verify(layer, all);
                check(layerCalls >= 2, "Layer-specific count and data requests reach the original function");
                Verify(IntPtr.Zero, expected);
            }
            finally
            {
                Marshal.FreeHGlobal(storage);
                Marshal.FreeHGlobal(layer);
            }
        }
        foreach (var failure in new[] { "count", "excessive", "data", "changed", "unterminated" })
        {
            int Probe(IntPtr layer, uint capacity, out uint count, IntPtr properties)
            {
                count = failure == "excessive" ? 4097u : 3u;
                if (capacity == 0) return failure == "count" ? -2 : 0;
                if (failure == "data") return -11;
                if (failure == "changed") count--;
                var names = Encoding.ASCII.GetBytes(V1 + "\0");
                Marshal.Copy(names, 0, properties + Name, names.Length);
                names = Encoding.ASCII.GetBytes(V2 + "\0");
                Marshal.Copy(names, 0, properties + Stride + Name, names.Length);
                if (failure == "unterminated")
                    Marshal.Copy(Enumerable.Repeat((byte)'X', 128).ToArray(), 0, properties + 2 * Stride + Name, 128);
                return 0;
            }
            ProtonVulkanExtensions.Enumerate runtime = Probe;
            check(ReferenceEquals(ProtonVulkanExtensions.Select(runtime), runtime),
                "An unreliable runtime snapshot cannot become a filtered list (" + failure + ")");
        }
    }
}
