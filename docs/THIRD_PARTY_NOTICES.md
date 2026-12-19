# Third-party notices

The native Linux kit includes a game-local Vulkan layer based on Stridemann's 2026 MIT-licensed `force_timeline_sem.c`. The source and license are in `provider/NOVR-Timeline/` in the kit and `native/linux-timeline/` in the source tree.

Some bundled controller diagrams and XR runtime components carry separate third-party
licenses; original mod source code and project-authored assets remain under the
repository's [GPL-3.0-or-later](../LICENSE) license. This independent community mod is
not affiliated with or endorsed by Shockfront Studios, Valve, Meta, Unity, Khronos, or NVIDIA.

## Upstream projects

The Windows clean-install bundle includes [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5) and its unmodified dependencies. The bundle includes notices for BepInEx, HarmonyX, Harmony, Mono.Cecil, MonoMod and [UnityDoorstop 4.5.0](https://github.com/NeighTools/UnityDoorstop/tree/v4.5.0) in `Documentation/Loader`, including the source archive for UnityDoorstop. The mod-only package omits the loader.

The native Linux preview downloads [BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) and [LinuxXR 0.3.3](https://github.com/Tyroonis/UnityXR-Linux/releases/tag/v0.3.3) separately. The latter is GPL-3.0-or-later with the upstream Unity linking permission. The LinuxXR archive contains the OpenXR loader and its license. The Linux kit uses the loader and license from this archive. Its modified LinuxXR provider and corresponding source, license, build instructions and third-party notices are under `provider/`. Both ordinary VR and opt-in gaze use this build.

NOVR Interactive is forked from [NOVR](https://github.com/InfernoSuperNova/novr) by
InfernoSuperNova (DeltaWing), Copyright (C) 2026 InfernoSuperNova (DeltaWing), based on
[UUVR](https://github.com/Raicuparta/uuvr) by Raicuparta, Copyright (C) 2024 Raicuparta,
licensed under GPL-3.0-or-later.

## Steam Frame controller diagram

`NOVR/Assets/Controllers/frame-views.png` is Valve Corporation's
[Steam Frame controller diagram](https://gitlab.steamos.cloud/SteamHardware/SteamFrame/-/blob/bdbb41ba63fcadae6ff5c547a92de2d837f708a9/image/Steam_Frame_Controller_LED_Locations.png),
© 2026 Valve Corporation, licensed under
[CC BY-NC-SA 4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/).
The source image is unchanged; the UI crops its views and adds separate binding
labels. The diagram and adapted diagram portions retain attribution,
noncommercial, and share-alike terms. Full license:
`plugins/NOVR/ThirdParty/Valve-Frame-Diagrams-LICENSE.txt` in the binary package.

## Touch controller diagram

`NOVR/Assets/Controllers/touch-diagram.png` is original project-authored geometric
line artwork created specifically for NOVR Interactive and licensed under the
repository's [GPL-3.0-or-later](../LICENSE) license (also dual-offered under
[CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/)).

## Controller 3D models

NOVR does not include or redistribute any 3D controller model. The controllers
shown in the VR menus are read at run time from the SteamVR installation on the
player's own PC (`SteamVR/resources/rendermodels` and
`SteamVR/drivers/*/resources/rendermodels`) and are never copied or modified.

## Valve OpenXR controller profile and pilot gloves

`NOVR/Input/SteamFrameControllerProfile.cs` is adapted from
[ValveSoftware/Unity](https://github.com/ValveSoftware/Unity/tree/7e842352310fc2cb458ac6b127ce1afc233173a1),
package `com.valvesoftware.openxr.utils`. NOVR adds an extension-availability guard
and a source notice. Copyright (c) 2025 Valve Software; BSD 3-Clause License.
Full license: `plugins/NOVR/ThirdParty/Valve-SteamFrame-LICENSE.txt`.

Pilot glove mesh/texture credits and modification details are included in
`plugins/NOVR/ThirdParty/Valve-Gloves-NOTICE.txt`, with their BSD 3-Clause license
in `plugins/NOVR/ThirdParty/Valve-Gloves-LICENSE.txt`.

## Khronos OpenXR loader and Unity XR runtime components

- `patchers/NOVR/CopyToGame/Plugins/x64/openxr_loader.dll`: OpenXR Loader from
  [The Khronos Group OpenXR-SDK-Source](https://github.com/KhronosGroup/OpenXR-SDK-Source),
  Copyright (c) 2017–2024 The Khronos Group Inc., licensed under the
  [Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0).
- `patchers/NOVR/CopyToGame/Plugins/x64/UnityOpenXR.dll`,
  `patchers/NOVR/CopyToGame/Data/Managed/Unity.XR.Management.dll`, and
  `patchers/NOVR/CopyToGame/Data/Managed/Unity.XR.OpenXR.dll`: Unity XR Management
  and Unity OpenXR Plugin runtime components (with full C# package sources and compatibility
  adaptations maintained in `NOVR.XR.Management/` and `NOVR.XR.OpenXR/`), Copyright (c)
  Unity Technologies, distributed for Unity runtime interoperability under the
  [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license).

## Optional fixed-foveation component

The optional `plugins/NOVR/Native/NovrFoveation.dll` (built from full C++ source in
`native/foveation/`) uses NVIDIA NVAPI declarations and Unity's native render-callback
declarations. Pinned sources and licenses are in `native/foveation/vendor`; the binary
package includes `NVIDIA-NVAPI-LICENSE.txt`, `Unity-NativePlugin-LICENSE.txt`, and
`THIRD-PARTY-NOTICES.txt` beside the DLL. NVIDIA's driver DLL is loaded from Windows
and is not redistributed.
