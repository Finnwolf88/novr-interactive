using System;
using System.IO;

internal static class PayloadFile
{
    // The preloader and plugin compile this helper into separate assemblies.
    // Share only the current Mono domain's discovery state. A restarted player
    // gets a new domain, even when it inherits its parent's environment.
    private const string NativeStagedKey = "deltawing.novr.NativePayloadStaged";

    internal static void MarkNativeStaged() => AppDomain.CurrentDomain.SetData(NativeStagedKey, true);

    internal static bool ConsumeNativeStaged()
    {
        var domain = AppDomain.CurrentDomain;
        if (domain.GetData(NativeStagedKey) is not true)
            return false;
        domain.SetData(NativeStagedKey, null);
        return true;
    }

    // Unity/BepInEx can map managed assemblies before patcher initialization.
    // Do not attempt to overwrite a mapped DLL when the payload is already installed.
    internal static bool CopyIfChanged(string source, string destination)
    {
        if (File.Exists(destination) && SameContents(source, destination))
            return false;
        File.Copy(source, destination, true);
        return true;
    }

    internal static bool SameContents(string first, string second)
    {
        using var a = File.OpenRead(first);
        using var b = File.OpenRead(second);
        if (a.Length != b.Length)
            return false;
        var bufferA = new byte[8192];
        var bufferB = new byte[8192];
        int count;
        while ((count = a.Read(bufferA, 0, bufferA.Length)) != 0)
        {
            var read = 0;
            while (read < count)
            {
                var next = b.Read(bufferB, read, count - read);
                if (next == 0)
                    return false;
                read += next;
            }
            for (var i = 0; i < count; i++)
                if (bufferA[i] != bufferB[i])
                    return false;
        }
        return b.ReadByte() == -1;
    }
}
