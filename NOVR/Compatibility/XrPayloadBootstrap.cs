using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
#if !NOVR_PORTABLE_TEST
using BepInEx;
using UnityEngine;
using Debug = UnityEngine.Debug;
#endif

namespace NOVR.Compatibility;

internal enum XrPayloadBootstrapStatus
{
    Ready,
    RestartRequired,
    MissingPayload,
    CopyFailed
}

internal readonly struct XrPayloadBootstrapResult
{
    internal readonly XrPayloadBootstrapStatus Status;
    internal readonly string? Message;
    internal readonly bool CopiedNative;
    internal readonly bool CopiedManaged;
    internal readonly bool SyncedPatcher;

    internal XrPayloadBootstrapResult(
        XrPayloadBootstrapStatus status,
        string? message,
        bool copiedNative,
        bool copiedManaged,
        bool syncedPatcher)
    {
        Status = status;
        Message = message;
        CopiedNative = copiedNative;
        CopiedManaged = copiedManaged;
        SyncedPatcher = syncedPatcher;
    }
}

// Self-bootstraps the OpenXR native and managed payload from a mod-manager
// folder (such as NOMM, which installs only BepInEx/plugins) into the game's
// Data folder before Mono loads any Unity.XR.* assembly.
// Keep this file free of Unity.XR.* type references.
internal static class XrPayloadBootstrap
{
    private static readonly HashSet<string> LegacyVrPluginNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "openvr_api.dll", "openxr_loader.dll", "UnityOpenXR.dll", "XRSDKOpenVR.dll"
    };

    private const string ManifestRelativePath = "Data/UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json";
    private const string ManagementRelativePath = "Data/Managed/Unity.XR.Management.dll";
    private const string OpenXrRelativePath = "Data/Managed/Unity.XR.OpenXR.dll";

    internal static string? BlockingMessage { get; private set; }

#if !NOVR_PORTABLE_TEST
    internal static bool Prepare()
    {
        BlockingMessage = null;
        var gameDataDir = ResolveGameDataDir(NOVRPlugin.ModFolderPath);
        if (gameDataDir == null || gameDataDir.Length == 0)
            return true;

        // The Linux payload is prepared in an isolated directory before
        // Vulkan pre-initialization. Never stage Windows DLLs or relaunch here.
        if (Application.platform == RuntimePlatform.LinuxPlayer)
        {
            foreach (var file in new[] { "Plugins/x86_64/libLinuxXR.so", "Plugins/x86_64/libopenxr_loader.so.1",
                "UnitySubsystems/LinuxXR/UnitySubsystemsManifest.json", "Managed/Unity.XR.Management.dll", "Managed/Unity.XR.OpenXR.dll" })
            {
                if (File.Exists(ToNativePath(gameDataDir, file)))
                    continue;
                BlockingMessage = "Missing native VR file " + file + ". Restore the Linux test build.";
                Debug.LogError("[NOVR] " + BlockingMessage);
                return false;
            }
            if (VerifyRuntimeAssemblies(gameDataDir, out var reason))
                return true;
            BlockingMessage = reason;
            Debug.LogError("[NOVR] " + reason);
            return false;
        }

        var bepInExDir = ResolveBepInExRoot(NOVRPlugin.ModFolderPath);
        var alreadyLoadedManaged = IsAnyOwnedAssemblyLoaded();
        var result = EnsureInstalled(NOVRPlugin.ModFolderPath, gameDataDir, bepInExDir, IntPtr.Size == 8, Debug.Log, alreadyLoadedManaged);
        switch (result.Status)
        {
            case XrPayloadBootstrapStatus.Ready:
                if (!VerifyRuntimeAssemblies(gameDataDir, out var verifyMessage))
                {
                    BlockingMessage = verifyMessage;
                    Debug.LogError("[NOVR] " + verifyMessage);
                    return false;
                }
                return true;
            case XrPayloadBootstrapStatus.RestartRequired:
                if (TryRestartOnce(D3D11Startup.WasRetried, TryRelaunchOnce))
                    return false;
                BlockingMessage = "NOVR installed its VR runtime files into NuclearOption_Data. Close and restart Nuclear Option once to enable VR.";
                Debug.LogWarning("[NOVR] " + BlockingMessage);
                return false;
            default:
                BlockingMessage = result.Message;
                Debug.LogError("[NOVR] " + result.Message);
                return false;
        }
    }

    private static string? ResolveGameDataDir(string modFolder)
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            var exePath = process.MainModule?.FileName;
            var fromExe = TryDataDirFromExecutable(exePath);
            if (fromExe != null)
                return fromExe;
        }
        catch (Exception error)
        {
            Debug.LogWarning("[NOVR] Could not inspect current process for XR payload check: " + error.Message);
        }

        try
        {
            var fromBepInExExe = TryDataDirFromExecutable(Paths.ExecutablePath);
            if (fromBepInExExe != null)
                return fromBepInExExe;

            if (!string.IsNullOrEmpty(Paths.GameRootPath))
            {
                var candidate = Path.Combine(Paths.GameRootPath, "NuclearOption_Data");
                if (Directory.Exists(candidate))
                    return candidate;
            }
        }
        catch
        {
        }

        var bepRoot = FindBepInExRootFromPath(modFolder);
        if (!string.IsNullOrEmpty(bepRoot))
        {
            var gameRoot = Path.GetDirectoryName(bepRoot);
            if (!string.IsNullOrEmpty(gameRoot))
            {
                var candidate = Path.Combine(gameRoot, "NuclearOption_Data");
                if (Directory.Exists(candidate))
                    return candidate;
            }
        }

        return null;
    }

    private static string? TryDataDirFromExecutable(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath))
            return null;
        var gameDir = Path.GetDirectoryName(exePath);
        var gameName = Path.GetFileNameWithoutExtension(exePath);
        if (string.IsNullOrEmpty(gameDir) || string.IsNullOrEmpty(gameName))
            return null;
        var dataDir = Path.Combine(gameDir, gameName + "_Data");
        return Directory.Exists(dataDir) ? dataDir : null;
    }

    private static bool IsAnyOwnedAssemblyLoaded()
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            var name = assembly.GetName().Name;
            if (string.Equals(name, "Unity.XR.OpenXR", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "Unity.XR.Management", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    private static bool VerifyRuntimeAssemblies(string gameDataDir, out string? failureMessage)
    {
        var managedDir = Path.Combine(gameDataDir, "Managed");
        var gameDir = Path.GetDirectoryName(gameDataDir) ?? gameDataDir;
        var checks = new (string AssemblyName, string[] RequiredTypes)[]
        {
            ("Unity.XR.Management", new[]
            {
                "UnityEngine.XR.Management.XRGeneralSettings",
                "UnityEngine.XR.Management.XRManagerSettings",
                "UnityEngine.XR.Management.XRLoader"
            }),
            ("Unity.XR.OpenXR", new[]
            {
                "UnityEngine.XR.OpenXR.OpenXRSettings",
                "UnityEngine.XR.OpenXR.OpenXRLoader",
                "UnityEngine.XR.OpenXR.OpenXRUtility",
                "UnityEngine.XR.OpenXR.Features.OpenXRInteractionFeature",
                "UnityEngine.XR.OpenXR.Input.PoseControl"
            })
        };

        foreach (var (assemblyName, requiredTypes) in checks)
        {
            Assembly? loaded = null;
            foreach (var existing in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (string.Equals(existing.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase))
                {
                    loaded = existing;
                    break;
                }
            }

            var expectedPath = Path.Combine(managedDir, assemblyName + ".dll");
            if (loaded == null)
            {
                try
                {
                    loaded = Assembly.Load(assemblyName);
                }
                catch (FileNotFoundException) when (File.Exists(expectedPath))
                {
                    loaded = Assembly.LoadFrom(expectedPath);
                }
                catch (Exception error)
                {
                    failureMessage = "NOVR could not load " + assemblyName + ".dll from " + managedDir + " (" +
                                     error.GetType().Name + ": " + error.Message + "). Close the game and run NOVR.Installer on " +
                                     gameDir + ", or extract both plugins/NOVR and patchers/NOVR into BepInEx.";
                    return false;
                }
            }

            foreach (var typeName in requiredTypes)
            {
                Type? resolved = null;
                try
                {
                    resolved = loaded.GetType(typeName, throwOnError: false);
                }
                catch
                {
                }

                if (resolved == null)
                {
                    var loadedFrom = string.IsNullOrEmpty(loaded.Location) ? expectedPath : loaded.Location;
                    failureMessage = "NOVR's OpenXR runtime assembly (" + loadedFrom + ") is missing expected type '" +
                                     typeName + "'. Close the game and run NOVR.Installer on " + gameDir +
                                     ", or extract both plugins/NOVR and patchers/NOVR into BepInEx.";
                    return false;
                }
            }
        }

        failureMessage = null;
        return true;
    }

    private static string? ResolveBepInExRoot(string modFolder)
    {
        try
        {
            if (!string.IsNullOrEmpty(Paths.BepInExRootPath))
                return Paths.BepInExRootPath;
        }
        catch
        {
        }
        return FindBepInExRootFromPath(modFolder);
    }

    private static bool TryRelaunchOnce()
    {
        try
        {
            var context = D3D11Startup.CurrentContext(false);
            if (!D3D11Startup.CanRelaunch(context))
                return false;
            var arguments = GraphicsStartupProtocol.BuildVrArguments(context.Arguments, context.ProtonVulkan);
            if (!D3D11Startup.StartReplacement(context, arguments))
                return false;
            Debug.LogWarning("[NOVR] Installed OpenXR runtime files; restarting once to load VR subsystems.");
            try
            {
                Application.Quit();
            }
            catch (Exception error)
            {
                Debug.LogWarning("[NOVR] Could not close initial process after installing VR runtime files (" + error.GetType().Name + ").");
            }
            return true;
        }
        catch (Exception error)
        {
            Debug.LogWarning("[NOVR] Automatic restart after XR payload install failed (" + error.GetType().Name + ").");
            return false;
        }
    }
#endif

    internal static string? FindBepInExRootFromPath(string? path)
    {
        if (path == null || string.IsNullOrWhiteSpace(path))
            return null;
        var current = Path.GetFullPath(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        for (var depth = 0; depth < 6 && !string.IsNullOrEmpty(current); depth++)
        {
            if (string.Equals(Path.GetFileName(current), "BepInEx", StringComparison.OrdinalIgnoreCase))
                return current;
            current = Path.GetDirectoryName(current);
        }
        return null;
    }

    internal static string? FindCopyToGameSource(string? modFolder, string? bepInExDir, bool is64Bit)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(modFolder))
        {
            var fullMod = Path.GetFullPath(modFolder);
            candidates.Add(Path.GetFullPath(Path.Combine(fullMod, "..", "..", "patchers", "NOVR", "CopyToGame")));
            candidates.Add(Path.Combine(fullMod, "CopyToGame"));
            candidates.Add(Path.Combine(fullMod, "patchers", "NOVR", "CopyToGame"));
        }
        if (!string.IsNullOrWhiteSpace(bepInExDir))
            candidates.Add(Path.Combine(Path.GetFullPath(bepInExDir), "patchers", "NOVR", "CopyToGame"));

        var arch = is64Bit ? "x64" : "x86";
        foreach (var candidate in candidates)
        {
            if (HasCompletePayloadSource(candidate, arch))
                return candidate;
        }
        return null;
    }

    // Share the single restart budget with renderer selection. A replacement
    // that still needs native files stops at the manual restart notice.
    internal static bool TryRestartOnce(bool wasRetried, Func<bool> start) => !wasRetried && start();

    internal static XrPayloadBootstrapResult EnsureInstalled(
        string? modFolder,
        string gameDataDir,
        string? bepInExDir,
        bool is64Bit,
        Action<string> log,
        bool managedAlreadyLoaded = false)
    {
        var arch = is64Bit ? "x64" : "x86";
        var copiedNative = PayloadFile.ConsumeNativeStaged();
        if (copiedNative)
            log("[NOVR] The preloader staged native OpenXR files after player startup. Restart required for subsystem discovery.");
        var sourceCopyToGame = FindCopyToGameSource(modFolder, bepInExDir, is64Bit);
        if (sourceCopyToGame == null)
        {
            var missing = FindMissingTargetFiles(gameDataDir);
            if (missing.Count == 0)
                return new XrPayloadBootstrapResult(copiedNative ? XrPayloadBootstrapStatus.RestartRequired : XrPayloadBootstrapStatus.Ready,
                    null, copiedNative, false, false);

            var message = "NOVR OpenXR runtime files are missing (" + string.Join(", ", missing) +
                          "). If you installed with NOMM, NOMM only copies plugins/NOVR; extract both plugins/NOVR and patchers/NOVR into your BepInEx folder or run NOVR.Installer.";
            return new XrPayloadBootstrapResult(XrPayloadBootstrapStatus.MissingPayload, message, false, false, false);
        }

        var copiedManaged = false;
        try
        {
            var sourceManifest = ToNativePath(sourceCopyToGame, ManifestRelativePath);
            var targetManifest = ToNativePath(gameDataDir, "UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json");
            Directory.CreateDirectory(Path.GetDirectoryName(targetManifest)!);
            copiedNative |= PayloadFile.CopyIfChanged(sourceManifest, targetManifest);

            var nativeSourceDir = Path.Combine(sourceCopyToGame, "Plugins", arch);
            var gamePluginsDir = Path.Combine(gameDataDir, "Plugins");
            Directory.CreateDirectory(gamePluginsDir);
            DeleteConflictingVrPlugins(gamePluginsDir, nativeSourceDir, log);

            foreach (var file in new[] { "openxr_loader.dll", "UnityOpenXR.dll" })
            {
                var target = Path.Combine(gamePluginsDir, file);
                copiedNative |= PayloadFile.CopyIfChanged(Path.Combine(nativeSourceDir, file), target);
            }

            foreach (var relative in new[] { "Managed/Unity.XR.Management.dll", "Managed/Unity.XR.OpenXR.dll" })
            {
                var source = ToNativePath(sourceCopyToGame, "Data/" + relative);
                var target = ToNativePath(gameDataDir, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                copiedManaged |= PayloadFile.CopyIfChanged(source, target);
            }
        }
        catch (Exception error)
        {
            var message = "NOVR could not install its OpenXR runtime files into " + gameDataDir + ": " + error.Message +
                          ". Close the game and extract both plugins/NOVR and patchers/NOVR into BepInEx.";
            return new XrPayloadBootstrapResult(XrPayloadBootstrapStatus.CopyFailed, message, copiedNative, copiedManaged, false);
        }

        if (copiedNative || copiedManaged)
            log($"[NOVR] Installed OpenXR runtime payload from {sourceCopyToGame} (nativeUpdated={copiedNative}, managedUpdated={copiedManaged}).");

        var syncedPatcher = SyncPatcherPayload(sourceCopyToGame, bepInExDir, log);
        if (copiedNative || (copiedManaged && managedAlreadyLoaded))
            return new XrPayloadBootstrapResult(XrPayloadBootstrapStatus.RestartRequired, null, copiedNative, copiedManaged, syncedPatcher);

        return new XrPayloadBootstrapResult(XrPayloadBootstrapStatus.Ready, null, copiedNative, copiedManaged, syncedPatcher);
    }

    private static bool HasCompletePayloadSource(string root, string arch)
    {
        if (!Directory.Exists(root))
            return false;
        return File.Exists(ToNativePath(root, ManifestRelativePath)) &&
               File.Exists(ToNativePath(root, ManagementRelativePath)) &&
               File.Exists(ToNativePath(root, OpenXrRelativePath)) &&
               File.Exists(Path.Combine(root, "Plugins", arch, "openxr_loader.dll")) &&
               File.Exists(Path.Combine(root, "Plugins", arch, "UnityOpenXR.dll"));
    }

    private static List<string> FindMissingTargetFiles(string gameDataDir)
    {
        var missing = new List<string>();
        foreach (var (relative, label) in new[]
        {
            ("UnitySubsystems/UnityOpenXR/UnitySubsystemsManifest.json", "UnitySubsystemsManifest.json"),
            ("Plugins/openxr_loader.dll", "openxr_loader.dll"),
            ("Plugins/UnityOpenXR.dll", "UnityOpenXR.dll"),
            ("Managed/Unity.XR.Management.dll", "Unity.XR.Management.dll"),
            ("Managed/Unity.XR.OpenXR.dll", "Unity.XR.OpenXR.dll")
        })
        {
            if (!File.Exists(ToNativePath(gameDataDir, relative)))
                missing.Add(label);
        }
        return missing;
    }

    private static void DeleteConflictingVrPlugins(string gamePluginsDir, string nativeSourceDir, Action<string> log)
    {
        var rootFull = Path.GetFullPath(gamePluginsDir);
        foreach (var pluginPath in Directory.GetFiles(gamePluginsDir, "*.dll", SearchOption.AllDirectories))
        {
            var fileName = Path.GetFileName(pluginPath);
            if (!LegacyVrPluginNames.Contains(fileName))
                continue;
            var dirFull = Path.GetFullPath(Path.GetDirectoryName(pluginPath)!);
            if (string.Equals(dirFull, rootFull, StringComparison.OrdinalIgnoreCase) &&
                File.Exists(Path.Combine(nativeSourceDir, fileName)))
                continue;
            try
            {
                log("[NOVR] Removing conflicting VR plugin " + pluginPath);
                File.Delete(pluginPath);
            }
            catch (Exception error)
            {
                log("[NOVR] Could not remove conflicting VR plugin " + pluginPath + ": " + error.Message);
            }
        }
    }

    private static bool SyncPatcherPayload(string sourceCopyToGame, string? bepInExDir, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(bepInExDir))
            return false;
        var sourcePatcherDir = Path.GetDirectoryName(Path.GetFullPath(sourceCopyToGame));
        if (string.IsNullOrEmpty(sourcePatcherDir))
            return false;
        var destPatcherDir = Path.GetFullPath(Path.Combine(bepInExDir, "patchers", "NOVR"));
        var comparison = Path.DirectorySeparatorChar == '\\' ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(sourcePatcherDir, destPatcherDir, comparison))
            return false;

        var changed = false;
        try
        {
            Directory.CreateDirectory(destPatcherDir);
            var patcherDll = Path.Combine(sourcePatcherDir, "NOVR.Patcher.dll");
            if (File.Exists(patcherDll))
                changed |= PayloadFile.CopyIfChanged(patcherDll, Path.Combine(destPatcherDir, "NOVR.Patcher.dll"));
            var destCopyToGame = Path.Combine(destPatcherDir, "CopyToGame");
            changed |= CopyDirectoryIfChanged(sourceCopyToGame, destCopyToGame);
            if (changed)
                log("[NOVR] Synced NOVR.Patcher files into " + destPatcherDir);
        }
        catch (Exception error)
        {
            log("[NOVR] Could not sync NOVR.Patcher into " + destPatcherDir + ": " + error.Message);
        }
        return changed;
    }

    private static bool CopyDirectoryIfChanged(string sourceDir, string destinationDir)
    {
        var changed = false;
        Directory.CreateDirectory(destinationDir);
        foreach (var file in Directory.GetFiles(sourceDir))
            changed |= PayloadFile.CopyIfChanged(file, Path.Combine(destinationDir, Path.GetFileName(file)));
        foreach (var subDir in Directory.GetDirectories(sourceDir))
            changed |= CopyDirectoryIfChanged(subDir, Path.Combine(destinationDir, Path.GetFileName(subDir)));
        return changed;
    }

    private static string ToNativePath(string root, string slashRelative) =>
        Path.Combine(root, slashRelative.Replace('/', Path.DirectorySeparatorChar));
}
