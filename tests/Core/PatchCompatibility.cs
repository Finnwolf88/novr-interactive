using Mono.Cecil;

internal static class PatchCompatibility
{
    public static void VerifyInputBackend(string gameManagedDirectory)
    {
        using var assembly = AssemblyDefinition.ReadAssembly(Path.Combine(gameManagedDirectory, "Rewired_Core.dll"));
        var input = assembly.MainModule.Types.Single(t => t.FullName == "Rewired.ReInput");
        var ready = input.Properties.Single(p => p.Name == "isReady");
        var manager = assembly.MainModule.Types.Single(t => t.FullName == "Rewired.InputManager_Base");
        var userData = manager.Properties.Single(p => p.Name == "userData");
        var userType = assembly.MainModule.Types.Single(t => t.FullName == "Rewired.Data.UserData");
        var vars = userType.Properties.Single(p => p.Name == "ConfigVars");
        var config = assembly.MainModule.Types.Single(t => t.FullName == "Rewired.Data.ConfigVars");
        var xinput = config.Fields.Single(f => f.Name == "useXInput");
        var primary = config.Fields.Single(f => f.Name == "windowsStandalonePrimaryInputSource");
        var backend = assembly.MainModule.Types.Single(t => t.FullName == "Rewired.Platforms.WindowsStandalonePrimaryInputSource");
        var hooks = new[] { "Awake", "OnEnable" }.Select(name => manager.Methods.Single(m => m.Name == name)).ToArray();
        if (ready.PropertyType.FullName != "System.Boolean" || !ready.GetMethod.IsPublic || !ready.GetMethod.IsStatic ||
            userData.GetMethod?.IsPublic != true || userData.PropertyType.FullName != userType.FullName ||
            vars.GetMethod?.IsPublic != true || vars.PropertyType.FullName != config.FullName ||
            xinput.FieldType.FullName != "System.Boolean" || !xinput.IsPublic || xinput.IsInitOnly || xinput.IsStatic ||
            primary.FieldType.FullName != backend.FullName || !primary.IsPublic || primary.IsInitOnly || primary.IsStatic ||
            !backend.IsEnum || !backend.Fields.Any(f => f.Name == "XInput") || !backend.Fields.Any(f => f.Name == "RawInput") ||
            hooks.Any(m => m.IsStatic || !m.HasBody || m.Parameters.Count != 0 || m.ReturnType.FullName != "System.Void"))
            throw new Exception("Rewired pre-initialization configuration API changed; Proton compatibility needs review.");
        // Confirm the manager still supplies this public configuration object
        // directly to ReInput's platform initialization path. No game code runs.
        var initializer = input.Methods.Single(m => m.IsStatic && m.Parameters.Count == 8 &&
            m.Parameters[0].ParameterType.FullName == manager.FullName &&
            m.Parameters[2].ParameterType.FullName == config.FullName &&
            m.Parameters[4].ParameterType.FullName == userType.FullName);
        if (!manager.Methods.Any(m => m.HasBody &&
            m.Body.Instructions.Any(i => i.Operand is MethodReference call && call.FullName == vars.GetMethod!.FullName) &&
            m.Body.Instructions.Any(i => i.Operand is MethodReference call && call.FullName == initializer.FullName)))
            throw new Exception("Rewired no longer consumes public startup configuration before platform creation.");
    }

    public static void Verify(string modPath, string gameManagedDirectory)
    {
        var resolver = new DefaultAssemblyResolver();
        resolver.AddSearchDirectory(gameManagedDirectory);
        resolver.AddSearchDirectory(Path.GetFullPath(Path.Combine(gameManagedDirectory, "..", "..", "BepInEx", "core")));
        resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(modPath))!);
        using var mod = AssemblyDefinition.ReadAssembly(modPath, new ReaderParameters { AssemblyResolver = resolver });
        var failures = new List<string>();
        var verified = 0;
        foreach (var type in AllTypes(mod.MainModule.Types))
            foreach (var patch in type.CustomAttributes.Where(a => a.AttributeType.FullName == "HarmonyLib.HarmonyPatch"))
            {
                var target = patch.ConstructorArguments.Select(a => a.Value).OfType<TypeReference>().FirstOrDefault();
                var method = patch.ConstructorArguments.Select(a => a.Value).OfType<string>().FirstOrDefault();
                if (target == null || method == null)
                    continue;
                var definition = target.Resolve();
                var signature = patch.ConstructorArguments.FirstOrDefault(a => a.Type.FullName == "System.Type[]").Value as CustomAttributeArgument[];
                var candidates = definition.Methods.Where(m => m.Name == method);
                if (signature != null)
                    candidates = candidates.Where(m => m.Parameters.Select(p => p.ParameterType.FullName)
                        .SequenceEqual(signature.Select(a => ((TypeReference)a.Value).FullName)));
                if (!candidates.Any())
                {
                    failures.Add($"Missing method or overload {target.FullName}.{method}");
                    continue;
                }
                foreach (var parameter in type.Methods.SelectMany(m => m.Parameters).Where(p => p.Name.StartsWith("___")))
                {
                    var fieldName = parameter.Name[3..];
                    var owner = definition;
                    while (owner != null && !owner.Fields.Any(f => f.Name == fieldName))
                        owner = owner.BaseType?.Resolve();
                    if (owner == null)
                        failures.Add($"Missing injected field {target.FullName}.{fieldName}");
                }
                verified++;
            }
        // Read-only native guidance, mission previews, engine limits and lobby ownership use
        // private fields in addition to the Harmony-injected fields above.
        using var game = AssemblyDefinition.ReadAssembly(Path.Combine(gameManagedDirectory, "Assembly-CSharp.dll"));
        foreach (var contract in new[] {
            (owner: "CameraOrbitState", field: "panView", type: "System.Single"),
            (owner: "CameraOrbitState", field: "tiltView", type: "System.Single"),
            (owner: "CameraOrbitState", field: "viewDistAdjust", type: "System.Single"),
            (owner: "CameraFreeState", field: "panView", type: "System.Single"),
            (owner: "CameraFreeState", field: "tiltView", type: "System.Single"),
            (owner: "CameraFreeState", field: "trackTarget", type: "System.Boolean"),
            (owner: "CameraSelectionState", field: "target", type: "UnityEngine.Transform"),
            (owner: "RadialMenuMain", field: "actionObjectsMain", type: "System.Collections.Generic.List`1<UnityEngine.GameObject>"),
            (owner: "RadialMenuMain", field: "sectorObject", type: "UnityEngine.GameObject"),
            (owner: "MissionPicker", field: "previewImage", type: "UnityEngine.UI.Image"),
            (owner: "MissionPicker", field: "defaultMissionImage", type: "UnityEngine.Sprite"),
            (owner: "NuclearOption.Networking.Lobbies.SteamLobby", field: "_hostedLobby", type: "NuclearOption.Networking.Lobbies.HostedLobbyInstance"),
            (owner: "NuclearOption.Networking.Lobbies.SteamLobby", field: "_joinedLobby", type: "NuclearOption.Networking.Lobbies.LobbyInstance"),
            (owner: "NuclearOption.Networking.Lobbies.SteamLobby", field: "joinPendingLobby", type: "NuclearOption.Networking.Lobbies.LobbyInstance"),
            (owner: "NuclearOption.Networking.Lobbies.SteamLobby", field: "_initialized", type: "System.Boolean"),
            (owner: "NuclearOption.Networking.Lobbies.SteamLobby", field: "HostLobbyCompletion", type: "Cysharp.Threading.Tasks.UniTaskCompletionSource`1<Steamworks.LobbyCreated_t>"),
            (owner: "Turbojet", field: "nozzles", type: "JetNozzle[]"),
            (owner: "Turbofan", field: "nozzles", type: "JetNozzle[]"),
            (owner: "JetNozzle", field: "afterburners", type: "JetNozzle/Afterburner[]"),
            (owner: "JetNozzle/Afterburner", field: "throttleStart", type: "System.Single"),
            (owner: "JetNozzle/Afterburner", field: "throttleEnd", type: "System.Single"),
            (owner: "JetNozzle/Afterburner", field: "thrust", type: "System.Single"),
            (owner: "TiltWingController", field: "autoTilt", type: "System.Boolean"),
            (owner: "ThrottleGauge", field: "afterburner", type: "System.Boolean"),
            (owner: "ThrottleGauge", field: "throttleRegions", type: "ThrottleGauge/ThrottleRegion[]"),
            (owner: "ThrottleGauge/ThrottleRegion", field: "start", type: "System.Single"),
            (owner: "CombatHUD", field: "weaponState", type: "HUDWeaponState"),
            (owner: "CombatHUD", field: "markers", type: "System.Collections.Generic.List`1<HUDUnitMarker>"),
            (owner: "CombatHUD", field: "targetText", type: "TMPro.TextMeshProUGUI"),
            (owner: "CombatHUD", field: "targetInfo", type: "TMPro.TextMeshProUGUI"),
            (owner: "CombatHUD", field: "targetArrow", type: "UnityEngine.UI.Image"),
            (owner: "AllyInfo", field: "hoveredAllyInfo", type: "TMPro.TextMeshProUGUI"),
            (owner: "AllyInfo", field: "hoveredAlly", type: "Aircraft"),
            (owner: "TacScreen", field: "displaySize", type: "System.Single"),
            (owner: "TacScreen", field: "metersPerPixel", type: "System.Single"),
            (owner: "TacScreen", field: "iconLayer", type: "UnityEngine.Transform"),
            (owner: "TacScreen", field: "cam", type: "UnityEngine.Camera"),
            (owner: "TacScreen", field: "canvas", type: "UnityEngine.Canvas"),
            (owner: "TacScreen", field: "screenMaterial", type: "UnityEngine.Material"),
            (owner: "TargetCam", field: "cam", type: "UnityEngine.Camera"),
            (owner: "TargetCam", field: "currentMode", type: "TargetCam/CamMode"),
            (owner: "TargetCam", field: "canvasObjectTarget", type: "UnityEngine.GameObject"),
            (owner: "TargetCam", field: "canvasObjectLanding", type: "UnityEngine.GameObject"),
            (owner: "HUDMissileState", field: "hint", type: "TMPro.TextMeshProUGUI"),
            (owner: "NuclearOption.PhysicalHUD.PhysicalLoadingScreen", field: "initialDelaySeconds", type: "System.Single"),
            (owner: "NuclearOption.PhysicalHUD.PhysicalLoadingScreen", field: "ladderUnfoldDuration", type: "System.Single"),
            (owner: "NuclearOption.PhysicalHUD.PhysicalLoadingScreen", field: "tapeUnfoldDuration", type: "System.Single"),
            (owner: "NuclearOption.PhysicalHUD.PhysicalLoadingScreen", field: "indexPopDuration", type: "System.Single"),
            (owner: "NuclearOption.PhysicalHUD.PhysicalLoadingScreen", field: "screenZoomDuration", type: "System.Single"),
            (owner: "NuclearOption.PhysicalHUD.PhysicalLoadingScreen", field: "appAnimDuration", type: "System.Single"),
            (owner: "NuclearOption.PhysicalHUD.PhysicalLoadingScreen", field: "endHoldSeconds", type: "System.Single"),
            (owner: "NuclearOption.PhysicalHUD.PhysicalLoadingScreen", field: "appsToShowFirst", type: "System.Collections.Generic.List`1<NuclearOption.PhysicalHUD.PhysicalHUDApp>"),
            (owner: "HUDAppManager", field: "aircraft", type: "Aircraft"),
            (owner: "HUDAppManager", field: "apps", type: "HUDApp[]"),
            (owner: "NozzleGauge", field: "system", type: "INozzleGauge"),
            (owner: "NozzleGauge", field: "fade", type: "System.Boolean"),
            (owner: "NozzleGauge", field: "fadeImages", type: "UnityEngine.UI.Image[]"),
            (owner: "NozzleGauge", field: "imageAlphas", type: "System.Single[]"),
            (owner: "NozzleGauge", field: "label", type: "TMPro.TextMeshProUGUI"),
            (owner: "NozzleGauge", field: "nozzleIcon", type: "UnityEngine.Transform"),
            (owner: "NozzleGauge", field: "inputPivot", type: "UnityEngine.Transform"),
            (owner: "NozzleGauge", field: "inputRange", type: "System.Single"),
            (owner: "NozzleGauge", field: "inputs", type: "ControlInputs"),
            (owner: "WingAngleGauge", field: "fade", type: "System.Boolean"),
            (owner: "WingAngleGauge", field: "fadeImages", type: "UnityEngine.UI.Image[]"),
            (owner: "WingAngleGauge", field: "imageAlphas", type: "System.Single[]"),
            (owner: "WingAngleGauge", field: "label", type: "TMPro.TextMeshProUGUI"),
            (owner: "ThreatList", field: "itemLookup", type: "System.Collections.Generic.Dictionary`2<PersistentID,ThreatItem>"),
            (owner: "ThreatItem", field: "missile", type: "Missile"),
            (owner: "ThreatItem", field: "notchLine", type: "UnityEngine.GameObject"),
            (owner: "ThreatItem", field: "notchIndicator", type: "UnityEngine.GameObject"),
            (owner: "ThreatItem", field: "notchIndicatorBox", type: "UnityEngine.UI.Image"),
            (owner: "ThreatItem", field: "notchIndicatorLabel", type: "UnityEngine.UI.Text"),
            (owner: "ThreatItem", field: "playerAircraftIconTransform", type: "UnityEngine.Transform"),
            (owner: "MessageUI", field: "killFeedText", type: "TMPro.TextMeshProUGUI"),
            (owner: "MessageUI", field: "messageFeed", type: "MessageFeed"),
            (owner: "MessageUI", field: "chat", type: "ChatBox"),
            (owner: "MessageUI", field: "backgroundImage", type: "UnityEngine.UI.Image"),
            (owner: "MessageFeed", field: "_display", type: "TMPro.TMP_Text"),
            (owner: "MessageFeed", field: "_sb", type: "System.Text.StringBuilder"),
            (owner: "MessageFeed", field: "_hasContent", type: "System.Boolean"),
            (owner: "KillDisplay", field: "killText", type: "TMPro.TextMeshProUGUI"),
            (owner: "KillDisplay", field: "rankText", type: "TMPro.TextMeshProUGUI"),
            (owner: "KillDisplay", field: "rankBackground", type: "UnityEngine.UI.Image"),
            (owner: "HUDLaserGuidedState", field: "hint", type: "TMPro.TextMeshProUGUI") })
        {
            var field = AllTypes(game.MainModule.Types).Single(t => t.FullName == contract.owner).Fields.SingleOrDefault(f => f.Name == contract.field);
            if (field?.FieldType.FullName != contract.type)
                failures.Add($"Native readout field mismatch {contract.owner}.{contract.field}");
            else if (contract.owner == "MissionPicker" && (field.IsStatic || field.IsPublic))
                failures.Add($"Native mission-preview field is no longer a non-public instance field: {contract.field}");
        }
        // Head clearance scopes discovery to the pilot used by the native
        // cockpit view. All crew inherit the same aircraft player identity.
        var cockpitState = game.MainModule.Types.Single(t => t.FullName == "CameraCockpitState");
        var enterCockpit = cockpitState.Methods.Single(m => m.Name == "EnterState");
        var pilotAssignments = enterCockpit.Body.Instructions.Where(i =>
            i.OpCode == Mono.Cecil.Cil.OpCodes.Stfld && i.Operand is FieldReference field &&
            field.DeclaringType.FullName == cockpitState.FullName && field.Name == "pilot" &&
            field.FieldType.FullName == "Pilot").ToArray();
        if (pilotAssignments.Length != 1 ||
            pilotAssignments[0].Previous?.OpCode != Mono.Cecil.Cil.OpCodes.Ldelem_Ref ||
            pilotAssignments[0].Previous?.Previous?.OpCode != Mono.Cecil.Cil.OpCodes.Ldc_I4_0 ||
            pilotAssignments[0].Previous?.Previous?.Previous?.OpCode != Mono.Cecil.Cil.OpCodes.Ldfld ||
            pilotAssignments[0].Previous?.Previous?.Previous?.Operand is not FieldReference pilots ||
            pilots.DeclaringType.FullName != "Aircraft" || pilots.Name != "pilots" || pilots.FieldType.FullName != "Pilot[]")
            failures.Add("Native cockpit view no longer selects aircraft.pilots[0]; seat-clearance ownership needs review.");
        var gameplayUi = game.MainModule.Types.Single(t => t.FullName == "GameplayUI");
        var hurt = gameplayUi.Fields.SingleOrDefault(f => f.Name == "hurt");
        if (hurt?.FieldType.FullName != "UnityEngine.UI.Image" || !hurt.IsPublic || hurt.IsStatic)
            failures.Add("Native damage-overlay image ownership changed.");
        if (!gameplayUi.Methods.Any(m => m.Name == "PauseGame" && m.IsPublic && !m.IsStatic &&
            m.ReturnType.FullName == "System.Void" && m.Parameters.Count == 0))
            failures.Add("Native game-menu PauseGame entry point changed.");
        foreach (var name in new[] { "AllowPauseKeybind", "GameIsPaused" })
        {
            var property = gameplayUi.Properties.SingleOrDefault(p => p.Name == name);
            if (property?.PropertyType.FullName != "System.Boolean" || property.GetMethod?.IsPublic != true || property.GetMethod.IsStatic != true)
                failures.Add("Native game-menu availability property changed: " + name);
        }
        using var urp = AssemblyDefinition.ReadAssembly(Path.Combine(gameManagedDirectory, "Unity.RenderPipelines.Universal.Runtime.dll"));
        if (urp.MainModule.Types.Single(t => t.Name == "UniversalAdditionalCameraData").Fields.SingleOrDefault(f => f.Name == "m_ClearDepth")?.FieldType.FullName != "System.Boolean")
            failures.Add("Foreground overlay depth-clear contract changed.");
        if (verified < 20)
            throw new Exception($"Only {verified} patch targets were checked; wrong build?");
        var selector = game.MainModule.Types.Single(t => t.Name == "CombatHUD").Methods.Single(m => m.Name == "TargetSelect").Body.Instructions;
        var acquisitionSites = selector.Count(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_R4 && i.Operand is float f && f == 100 &&
            i.Next?.Operand is MethodReference call && call.DeclaringType.Name == "FastMath" && call.Name == "InRange");
        // Legacy canvas, physical markers, and the physical tracking fallback
        // each have a 100-unit gate. Only the first uses NOVR's marker images.
        if (acquisitionSites != 3 ||
            !selector.Any(i => i.Operand is MethodReference m && m.Name == "get_drawUnitMarkers") ||
            !selector.Any(i => i.Operand is MethodReference m && m.DeclaringType.Name == "PhysicalHUDMarkerManager" &&
                m.Name == "get_ActiveMarkers"))
            failures.Add("Native canvas/physical acquisition branches or radius changed.");
        var hudMode = game.MainModule.GetType("NuclearOption.PhysicalHUD.HUDModeManager");
        var setMode = hudMode?.Methods.SingleOrDefault(m => m.Name == "SetMode" && m.IsPublic && !m.IsStatic &&
            m.Parameters.Count == 1 && m.Parameters[0].ParameterType.FullName == "NuclearOption.PhysicalHUD.HUDMode");
        if (hudMode == null || setMode == null ||
            !setMode.Body.Instructions.Any(i => i.Operand is MethodReference call && call.Name == "ApplyModeState") ||
            !hudMode.Methods.Any(m => m.Name == "ApplyModeState" && m.Body.Instructions.Any(i =>
                i.Operand is MethodReference call && call.DeclaringType.Name == "FlightHud" && call.Name == "SetLegacyHUDVisible")))
            failures.Add("Game HUD mode switching no longer controls the legacy flight canvas.");
        // HudModeNotice relies on the immediate notification preceding any HUD callbacks.
        var beforeApply = setMode?.Body.Instructions.TakeWhile(i => i.Operand is not MethodReference { Name: "ApplyModeState" }).ToArray();
        if (beforeApply == null || !beforeApply.Any(i => i.Operand is "HUD Mode: {0}") ||
            !beforeApply.Any(i => i.Operand is MethodReference { FullName: "System.Void GameplayUI::GameMessage(System.String)" }) ||
            !gameplayUi.Fields.Any(f => f.Name == "MessageUI" && f.IsPublic && !f.IsStatic && f.FieldType.FullName == "MessageUI") ||
            !gameplayUi.Methods.Any(m => m.FullName == "System.Void GameplayUI::GameMessage(System.String)" &&
                m.Body.Instructions.Any(i => i.Operand is MethodReference { FullName: "System.Void MessageUI::GameMessage(System.String)" })))
            failures.Add("Native HUD mode notification format or delivery has changed.");
        var combatHud = game.MainModule.Types.Single(t => t.Name == "CombatHUD");
        var selectTarget = combatHud.Methods.Single(m => m.Name == "TargetSelect");
        var selectUnit = combatHud.Methods.Single(m => m.Name == "SelectUnit");
        if (selectTarget.ReturnType.FullName != "System.Void" || selectTarget.Parameters.Count != 1 ||
            selectTarget.Parameters[0].ParameterType.FullName != "System.Boolean" || selectTarget.Parameters[0].Name != "paint" ||
            !selectUnit.IsPublic || selectUnit.Parameters.Count != 1 || selectUnit.Parameters[0].ParameterType.FullName != "Unit")
            failures.Add("Native gaze-selection method contract changed.");
        foreach (var method in new[] { selectTarget, selectUnit })
            if (!method.Body.Instructions.Any(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Ldsfld &&
                i.Operand is FieldReference f && f.DeclaringType.Name == "BootHandler" && f.Name == "IsBooting"))
                failures.Add($"Native {method.Name} boot gate changed.");
        var selectCalls = selectUnit.Body.Instructions.Select(i => i.Operand).OfType<MethodReference>().ToArray();
        if (!selectCalls.Any(m => m.DeclaringType.Name == "HUDUnitMarker" && m.Name == "SelectMarker") ||
            !selectCalls.Any(m => m.DeclaringType.Name == "WeaponManager" && m.Name == "AddTargetList") ||
            !selectCalls.Any(m => m.DeclaringType.Name == "SoundManager" && m.Name == "PlayInterfaceOneShot"))
            failures.Add("Native SelectUnit no longer applies marker, weapon-target and sound updates together.");
        // The weapon-switch styling postfix reads weaponState after the native
        // method returns, so every widget the game creates must be stored there
        // by ShowWeaponStation itself, after an Instantiate in the same method.
        // RemoveAircraft also writes the field in 0.35, but only to clear it.
        var widgetStores = combatHud.Methods.Where(m => m.HasBody)
            .SelectMany(m => m.Body.Instructions.Where(i => i.OpCode == Mono.Cecil.Cil.OpCodes.Stfld &&
                i.Operand is FieldReference f && f.Name == "weaponState" && f.DeclaringType.Name == "CombatHUD")
                .Select(i => (Method: m, Store: i))).ToArray();
        var showStation = combatHud.Methods.SingleOrDefault(m => m.Name == "ShowWeaponStation");
        if (showStation == null || !showStation.IsPublic || showStation.IsStatic || showStation.Parameters.Count != 1 ||
            showStation.Parameters[0].ParameterType.FullName != "WeaponStation" ||
            widgetStores.Any(s => s.Method != showStation &&
                (s.Method.Name != "RemoveAircraft" || s.Store.Previous?.OpCode != Mono.Cecil.Cil.OpCodes.Ldnull)) ||
            !widgetStores.Any(s => s.Method == showStation && showStation.Body.Instructions.Any(i =>
                i.Offset < s.Store.Offset && i.Operand is MethodReference m && m.Name == "Instantiate")))
            failures.Add("Native weapon widgets are no longer created only in CombatHUD.ShowWeaponStation; the switch styling patch needs review.");
        var addTarget = game.MainModule.Types.Single(t => t.Name == "WeaponManager").Methods.Single(m => m.Name == "AddTargetList");
        if (!addTarget.Body.Instructions.Any(i => i.Operand is MethodReference m &&
            m.DeclaringType.Name == "WeaponManager" && m.Name == "TargetListChanged"))
            failures.Add("Native AddTargetList no longer notifies weapon/network target state.");
        VerifyAuxiliaryAxis(game, failures);
        VerifyAuxiliaryPresentation(game, failures);
        VerifyMessageFeed(game, failures);
        VerifyDynamicMapContracts(game, failures);
        if (failures.Count != 0)
            throw new Exception(string.Join(Environment.NewLine, failures));
        Console.WriteLine($"Verified {verified} declared patch targets (metadata only; no game code executed).");
    }

    private static void VerifyAuxiliaryPresentation(AssemblyDefinition game, List<string> failures)
    {
        var manager = game.MainModule.Types.Single(t => t.FullName == "HUDAppManager");
        var update = manager.Methods.Single(m => m.Name == "Update");
        if (!update.Body.Instructions.Any(i => i.Operand is FieldReference field &&
            field.DeclaringType.FullName == "HUDAppManager" && field.Name == "apps" && field.FieldType.FullName == "HUDApp[]") ||
            !update.Body.Instructions.Any(i => i.Operand is MethodReference call &&
                call.DeclaringType.FullName == "HUDApp" && call.Name == "Refresh") ||
            update.Body.Instructions.Any(i => i.Operand is MethodReference call && call.Name.StartsWith("GetComponent")))
            failures.Add("Native HUD app refresh no longer uses its retained app references after widget reparenting.");
        foreach (var name in new[] { "NozzleGauge", "WingAngleGauge", "CustomAxis1Gauge" })
        {
            var gauge = game.MainModule.Types.Single(t => t.FullName == name);
            if (gauge.BaseType.FullName != "HUDApp" || !gauge.Methods.Any(m => m.Name == "Refresh" && m.IsPublic &&
                !m.IsStatic && m.Parameters.Count == 0 && m.ReturnType.FullName == "System.Void"))
                failures.Add("Native auxiliary gauge presentation contract changed: " + name);
        }
    }

    private static void VerifyAuxiliaryAxis(AssemblyDefinition game, List<string> failures)
    {
        MethodDefinition Method(string owner, string name) => game.MainModule.Types.Single(t => t.FullName == owner)
            .Methods.Single(m => m.Name == name);
        bool ReadsAxis(MethodDefinition method, string getter) => method.Body.Instructions.Any(i =>
            i.OpCode == Mono.Cecil.Cil.OpCodes.Ldstr && Equals(i.Operand, "Custom Axis 1") &&
            i.Next?.Operand is MethodReference call && call.DeclaringType.FullName == "Rewired.Player" &&
            call.Name == getter && call.Parameters.Count == 1 && call.Parameters[0].ParameterType.FullName == "System.String");
        bool UsesInput(MethodDefinition method, Mono.Cecil.Cil.OpCode operation) => method.Body.Instructions.Any(i =>
            i.OpCode == operation && i.Operand is FieldReference field && field.DeclaringType.FullName == "ControlInputs" &&
            field.Name == "customAxis1" && field.FieldType.FullName == "System.Single");

        var pilot = Method("PilotPlayerState", "PlayerThrottleAxis1Controls");
        if (!ReadsAxis(pilot, "GetAxisRaw") || !ReadsAxis(pilot, "GetAxisRawPrev") ||
            !UsesInput(pilot, Mono.Cecil.Cil.OpCodes.Stfld))
            failures.Add("Native pilot no longer routes Custom Axis 1 to the shared aircraft command.");
        if (!ReadsAxis(Method("SwingWingController", "CheckForManualInput"), "GetAxisRaw") ||
            !UsesInput(Method("SwingWingController", "FixedUpdate"), Mono.Cecil.Cil.OpCodes.Ldfld))
            failures.Add("Native wing-sweep manual input/command contract changed.");
        if (!UsesInput(Method("DuctedFan", "FixedUpdate"), Mono.Cecil.Cil.OpCodes.Ldfld))
            failures.Add("Native pusher-fan auxiliary command contract changed.");

        var compound = Method("CompoundHeloController", "FixedUpdate");
        var assist = Method("CompoundHeloController", "CompoundHeloController_OnFlightAssist");
        if (!UsesInput(compound, Mono.Cecil.Cil.OpCodes.Stfld) || !assist.Body.Instructions.Any(i =>
            i.Operand is MethodReference call && call.DeclaringType.FullName == "UnityEngine.Behaviour" && call.Name == "set_enabled"))
            failures.Add("Native compound-helicopter flight-assist ownership of the auxiliary command changed.");
    }

    private static void VerifyMessageFeed(AssemblyDefinition game, List<string> failures)
    {
        var feed = game.MainModule.Types.Single(t => t.FullName == "MessageFeed");
        var refresh = feed.Methods.SingleOrDefault(m => m.Name == "RefreshUI");
        if (refresh == null || !refresh.IsPrivate || refresh.IsStatic || refresh.Parameters.Count != 0 ||
            refresh.ReturnType.FullName != "System.Void" || !refresh.HasBody)
        {
            failures.Add("Native MessageFeed.RefreshUI hook changed.");
            return;
        }
        if (!refresh.Body.Instructions.Any(i => i.Operand is MethodReference call &&
            call.DeclaringType.FullName == "TMPro.TMP_Text" && call.Name == "SetText" && call.Parameters.Count == 1 &&
            call.Parameters[0].ParameterType.FullName == "System.Text.StringBuilder"))
            failures.Add("Native message feed no longer writes its StringBuilder directly to TMP_Text.");
        foreach (var name in new[] { "Update", "Clear" })
        {
            var method = feed.Methods.SingleOrDefault(m => m.Name == name);
            if (method?.HasBody != true || !method.Body.Instructions.Any(i =>
                i.Operand is MethodReference call && call.FullName == refresh.FullName))
                failures.Add($"Native MessageFeed.{name} no longer refreshes display/content state.");
        }
    }

    private static void VerifyDynamicMapContracts(AssemblyDefinition game, List<string> failures)
    {
        var dynamicMap = game.MainModule.Types.Single(t => t.FullName == "DynamicMap");
        var spawnIcon = dynamicMap.Methods.SingleOrDefault(m => m.Name == "TrySpawnIcon");
        if (spawnIcon == null || spawnIcon.IsStatic || spawnIcon.ReturnType.FullName != "System.Boolean" ||
            spawnIcon.Parameters.Count != 2 || spawnIcon.Parameters[0].ParameterType.FullName != "Unit" ||
            !spawnIcon.Parameters[1].IsOut || spawnIcon.Parameters[1].ParameterType.FullName != "UnitMapIcon&")
            failures.Add("Native DynamicMap.TrySpawnIcon(Unit, out UnitMapIcon) contract changed.");

        var mapChanged = dynamicMap.Fields.SingleOrDefault(f => f.Name == "onMapChanged");
        if (mapChanged == null || mapChanged.IsStatic || mapChanged.FieldType.FullName != "System.Action")
            failures.Add("Native VR zoom requires an instance onMapChanged event on DynamicMap.");

        var mapControls = dynamicMap.Methods.SingleOrDefault(m => m.Name == "MapControls");
        if (mapControls?.HasBody != true ||
            !mapControls.Body.Instructions.Any(i =>
                i.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4_1 &&
                i.Next?.Operand is MethodReference call &&
                call.DeclaringType.FullName == "UnityEngine.Input" &&
                call.Name == "GetMouseButtonDown") ||
            !mapControls.Body.Instructions.Any(i =>
                i.OpCode == Mono.Cecil.Cil.OpCodes.Ldc_I4 && Equals(i.Operand, 304) &&
                i.Next?.Operand is MethodReference shiftCall &&
                shiftCall.DeclaringType.FullName == "UnityEngine.Input" &&
                shiftCall.Name == "GetKey"))
            failures.Add("Native DynamicMap.MapControls no longer uses Input.GetMouseButtonDown(1) / LeftShift for unit waypoint orders.");
    }

    private static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> roots)
    {
        foreach (var type in roots)
        {
            yield return type;
            foreach (var nested in AllTypes(type.NestedTypes))
                yield return nested;
        }
    }
}
