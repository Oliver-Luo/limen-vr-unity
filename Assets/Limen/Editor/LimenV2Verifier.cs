#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Limen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Deterministic Editor/CLI verification suite for LIMEN v5.0.0 (v2/v3/v4 regression + v5 continuous playthrough & hero SkyHand gates).
/// Invoke via Unity CLI:
///   -executeMethod LimenV2Verifier.RunAll
///   -executeMethod LimenV2Verifier.RunAllChecks
///   -executeMethod LimenV2Verifier.BuildAndVerifyAll
/// </summary>
public static class LimenV2Verifier
{
    private const string ScenePath = "Assets/Scenes/LimenMain.unity";
    private const int MaxActiveRenderersBudget = 96;
    private const int MaxRenderersPerVignette = 6;
    private const int ExpectedThreeScaleHandRenderers = 3;
    private const int ExpectedStereoShaderCount = 18;
    private const int FinaleDeterminismRuns = 10;

    private static readonly string[] RequiredStereoMacros =
    {
        "UNITY_VERTEX_INPUT_INSTANCE_ID",
        "UNITY_VERTEX_OUTPUT_STEREO",
        "UNITY_SETUP_INSTANCE_ID",
        "UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO",
        "UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX"
    };

    private static readonly string[] DisallowedOpenXrFeatures =
    {
        "PICOSpatialAnchor",
        "PassthroughFeature",
        "BodyTrackingFeature",
        "FacialSimulationFeature",
        "EyeTracking",
        "HandTracking"
    };

    [MenuItem("LIMEN/4. Run v5.0.0 Automated Verifier")]
    public static void RunAll()
    {
        Debug.Log("[LIMEN_V5_VERIFIER] === START ===");
        var failures = new List<string>();
        var stateMetrics = new List<string>();
        var gpuStateAudits = new List<string>();

        int peakRenderers = VerifyRendererBudgets(
            failures, stateMetrics, gpuStateAudits, out bool plaqueWordlessOk,
            out bool v4OfflineDoor4Ok, out int v4StarlightStars,
            out bool v4Fireflies48ZeroGcOk, out long v4FirefliesAllocBytes,
            out bool v4ToggleOffParityOk,
            out bool v4AdaptiveDegradationOk, out long v4AdaptiveAllocBytes,
            out string adaptiveTierAuditJson);
        bool v4ProtoOk = VerifyV4ProtocolRoundTrip(failures, out float maxPosErrMm, out float maxQuatErr);
        bool v4FailoverOk = VerifyV4MultiOriginFailoverAndCodecGuards(failures);
        int verifiedShaders = VerifyStereoShadersAndUrp(failures);
        int saveCasesPassed = VerifyCorruptSaveFallbackAndRoundTrip(failures);
        bool vig3GuardOk = VerifyVig3LuminanceAndBeamGuards(failures);
        float maxFinaleDriftFrames = VerifyFinaleBeatDeterminism(failures);
        int manifestsChecked = VerifyManifestAndPermissions(failures);

        WriteJsonReport(
            failures, stateMetrics, peakRenderers, verifiedShaders, saveCasesPassed,
            manifestsChecked, plaqueWordlessOk, vig3GuardOk, maxFinaleDriftFrames,
            v4ProtoOk, maxPosErrMm, maxQuatErr, v4OfflineDoor4Ok, v4StarlightStars,
            v4Fireflies48ZeroGcOk, v4FirefliesAllocBytes, v4ToggleOffParityOk, v4FailoverOk,
            v4AdaptiveDegradationOk, v4AdaptiveAllocBytes);
        WriteGpuBudgetAuditReport(gpuStateAudits, adaptiveTierAuditJson, verifiedShaders);

        if (failures.Count > 0)
        {
            foreach (string f in failures)
            {
                Debug.LogError("[LIMEN_V5_VERIFIER FAIL] " + f);
            }
            throw new InvalidOperationException($"LIMEN v5.0.0 verifier failed with {failures.Count} error(s).");
        }

        Debug.Log($"[LIMEN_V5_VERIFIER] ALL GATES PASSED | peakRenderers={peakRenderers}/{MaxActiveRenderersBudget}, stereoShaders={verifiedShaders}, V4_PROTOCOL_ROUNDTRIP={v4ProtoOk}(posErr={maxPosErrMm:F3}mm,quatErr={maxQuatErr:F5}), V4_MULTI_ORIGIN_FAILOVER={v4FailoverOk}, V4_OFFLINE_DOOR4_OPENS={v4OfflineDoor4Ok}(stars={v4StarlightStars}), V4_FIREFLIES_48_ZERO_GC={v4Fireflies48ZeroGcOk}(allocB={v4FirefliesAllocBytes}), V4_ADAPTIVE_DEGRADATION={v4AdaptiveDegradationOk}(allocB={v4AdaptiveAllocBytes}), V4_TOGGLE_OFF_PARITY={v4ToggleOffParityOk}, finaleMaxDriftFrames={maxFinaleDriftFrames:F3}, saveTests={saveCasesPassed}, manifestsChecked={manifestsChecked}");
    }

    public static void RunAllChecks() => RunAll();

    [MenuItem("LIMEN/5. Build Scene + Validate + Run v5.0.0 Verifier")]
    public static void BuildAndVerifyAll()
    {
        LimenSceneBuilder.BuildSceneOnly();
        LimenSceneBuilder.ValidateProject();
        RunAll();
    }

    // =========================================================================
    // GATE 1 + V4 SCENE GATES: ACTIVE RENDERER BUDGET (<= 96) + DOOR4 OFFLINE + 48 FIREFLIES ZERO-GC + TOGGLE-OFF PARITY
    // =========================================================================
    private static int VerifyRendererBudgets(
        List<string> failures, List<string> stateMetrics, List<string> gpuStateAudits,
        out bool plaqueWordlessOk,
        out bool v4OfflineDoor4Ok, out int v4StarlightStars,
        out bool v4Fireflies48ZeroGcOk, out long v4FirefliesAllocBytes,
        out bool v4ToggleOffParityOk,
        out bool v4AdaptiveDegradationOk, out long v4AdaptiveAllocBytes,
        out string adaptiveTierAuditJson)
    {
        plaqueWordlessOk = false;
        v4OfflineDoor4Ok = false;
        v4StarlightStars = 0;
        v4Fireflies48ZeroGcOk = false;
        v4FirefliesAllocBytes = -1;
        v4ToggleOffParityOk = false;
        v4AdaptiveDegradationOk = false;
        v4AdaptiveAllocBytes = -1;
        adaptiveTierAuditJson = "{}";
        if (!File.Exists(ScenePath))
        {
            failures.Add($"Scene missing at {ScenePath}; run LimenSceneBuilder.BuildSceneOnly first.");
            return 0;
        }

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var portalCtrl = UnityEngine.Object.FindFirstObjectByType<LimenPortalController>(FindObjectsInactive.Include);
        var worldMgr = UnityEngine.Object.FindFirstObjectByType<LimenWorldManager>(FindObjectsInactive.Include);
        var matrix = UnityEngine.Object.FindFirstObjectByType<LimenKeepsakeMatrix>(FindObjectsInactive.Include);
        var handCtrl = UnityEngine.Object.FindFirstObjectByType<LimenThreeScaleHand>(FindObjectsInactive.Include);
        var plaque = UnityEngine.Object.FindFirstObjectByType<LimenKeepsakePlaque>(FindObjectsInactive.Include);
        var choreo = UnityEngine.Object.FindFirstObjectByType<LimenFinaleChoreographer>(FindObjectsInactive.Include);
        var echoDoor = UnityEngine.Object.FindFirstObjectByType<LimenEchoAndFourthDoor>(FindObjectsInactive.Include);
        var relayClient = UnityEngine.Object.FindFirstObjectByType<LimenEchoRelayClient>(FindObjectsInactive.Include);

        if (portalCtrl == null || worldMgr == null || matrix == null || handCtrl == null || plaque == null || choreo == null || echoDoor == null || relayClient == null)
        {
            failures.Add("Missing core v4.0 components in LimenMain.unity (PortalController / WorldManager / KeepsakeMatrix / ThreeScaleHand / KeepsakePlaque / FinaleChoreographer / EchoAndFourthDoor / EchoRelayClient).");
            return 0;
        }

        // Verify wordless 3x2 Brass Keepsake Wall Plaque (6 sculpted medallions, ZERO text)
        if (!plaque.VerifyWordlessSixGrid(out string plaqueErr))
        {
            failures.Add("Keepsake Plaque verification failed: " + plaqueErr);
        }
        else
        {
            plaqueWordlessOk = true;
        }

        // Verify gravity threads are strictly absent
        var allTransforms = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < allTransforms.Length; i++)
        {
            if (allTransforms[i].name.IndexOf("GravityThread", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                failures.Add($"Forbidden GravityThread object found in scene: {allTransforms[i].name}");
            }
        }

        int peak = 0;

        void RecordState(string label)
        {
            int active = CountActiveEnabledRenderers();
            if (active > peak) peak = active;
            stateMetrics.Add($"{{\"state\":\"{label}\",\"activeRenderers\":{active}}}");
            gpuStateAudits.Add(CaptureGpuStateAuditJson(label, echoDoor));
            Debug.Log($"[LIMEN_V3_VERIFIER] State '{label}': activeRenderers={active} (budget <= {MaxActiveRenderersBudget})");
            if (active > MaxActiveRenderersBudget)
            {
                failures.Add($"Renderer budget exceeded in state '{label}': {active} > {MaxActiveRenderersBudget}");
            }
        }

        void ResetBaseSceneState()
        {
            matrix.DeactivateAllVignettes();
            handCtrl.SetThreeScaleActive(false);
            plaque.ApplyCompletedMask(0);
            choreo.ResetVisualsToTwilightDefault();
            echoDoor.SetEchoLayerEnabled(true);
            echoDoor.ResetToInitialClosedState();
            if (worldMgr.giantBookshelfRoot != null) worldMgr.giantBookshelfRoot.SetActive(false);
            if (worldMgr.atticRoofRoot != null) worldMgr.atticRoofRoot.gameObject.SetActive(true);
            if (worldMgr.atticSunbeamRoot != null) worldMgr.atticSunbeamRoot.SetActive(true);
            if (worldMgr.dustMotesTransform != null) worldMgr.dustMotesTransform.gameObject.SetActive(true);
            if (worldMgr.finaleTitleCard != null) worldMgr.finaleTitleCard.SetActive(false);
            if (worldMgr.carriedKeepsakeAnchor != null) worldMgr.carriedKeepsakeAnchor.gameObject.SetActive(false);
            if (worldMgr.customVisitorKeepsake != null) worldMgr.customVisitorKeepsake.SetActive(false);
            if (worldMgr.cityScaleTetherBeam != null) worldMgr.cityScaleTetherBeam.SetActive(false);
            if (worldMgr.cityDebrisChunks != null)
            {
                for (int i = 0; i < worldMgr.cityDebrisChunks.Length; i++)
                {
                    if (worldMgr.cityDebrisChunks[i] != null) worldMgr.cityDebrisChunks[i].gameObject.SetActive(false);
                }
            }
            if (worldMgr.cityRelicPickup != null) worldMgr.cityRelicPickup.SetActive(false);
            if (worldMgr.seaRelicPickup != null) worldMgr.seaRelicPickup.SetActive(false);
            if (worldMgr.backsideRelicPickup != null) worldMgr.backsideRelicPickup.SetActive(false);
            if (worldMgr.shelfRelicVisuals != null)
            {
                for (int i = 0; i < worldMgr.shelfRelicVisuals.Length; i++)
                {
                    if (worldMgr.shelfRelicVisuals[i] != null) worldMgr.shelfRelicVisuals[i].SetActive(true);
                }
            }
        }

        // 1. Attic Hub & Wordless 3x2 Plaque Lit State
        ResetBaseSceneState();
        portalCtrl.ForceWorldStateForVerification(LimenWorldId.Attic);
        int hubAtticWithEchoCount = CountActiveEnabledRenderers();
        RecordState("Hub_Attic");

        // Verify hero 3D props: AtticHeroOilLantern + all 3 sculpted ShelfRelic meshes use custom Limen/ stereo shaders
        GameObject oilLanternObj = GameObject.Find("AtticHeroOilLantern");
        if (oilLanternObj == null || !oilLanternObj.TryGetComponent(out MeshFilter lanternMf) || lanternMf.sharedMesh == null || lanternMf.sharedMesh.vertexCount < 1000)
        {
            failures.Add("Missing or low-detail AtticHeroOilLantern hero prop in Hub_Attic.");
        }
        else if (!oilLanternObj.TryGetComponent(out MeshRenderer lanternMr) || lanternMr.sharedMaterial == null || lanternMr.sharedMaterial.shader == null || !lanternMr.sharedMaterial.shader.name.StartsWith("Limen/", StringComparison.Ordinal))
        {
            failures.Add("AtticHeroOilLantern must use a custom Limen/ SinglePassMultiview stereo shader.");
        }
        if (worldMgr.shelfRelicVisuals == null || worldMgr.shelfRelicVisuals.Length != 3)
        {
            failures.Add("Expected exactly 3 sculpted shelfRelicVisuals in Hub_Attic.");
        }
        else
        {
            for (int rIdx = 0; rIdx < 3; rIdx++)
            {
                GameObject rGo = worldMgr.shelfRelicVisuals[rIdx];
                if (rGo == null || !rGo.TryGetComponent(out MeshFilter rMf) || rMf.sharedMesh == null || rMf.sharedMesh.vertexCount < 1000)
                {
                    failures.Add($"ShelfRelic_{rIdx + 1} missing sculpted hero mesh (expected > 1000 verts).");
                }
                else if (!rGo.TryGetComponent(out MeshRenderer rMr) || rMr.sharedMaterial == null || rMr.sharedMaterial.shader == null || !rMr.sharedMaterial.shader.name.StartsWith("Limen/", StringComparison.Ordinal))
                {
                    failures.Add($"ShelfRelic_{rIdx + 1} must use a custom Limen/ SinglePassMultiview stereo shader.");
                }
            }
        }

        plaque.ApplyCompletedMask(0x3F);
        int litCount = 0;
        for (int i = 0; i < 6; i++)
        {
            if (plaque.medallionRenderers[i] != null && plaque.medallionRenderers[i].sharedMaterial == plaque.burnishedGoldMaterial)
                litCount++;
        }
        if (litCount != 6)
        {
            failures.Add($"Keepsake Plaque failed to switch all 6 medallions to burnished gold material (lit={litCount}).");
        }
        RecordState("Plaque_All6Lit");

        // 2. Three Doors (base)
        portalCtrl.ForceWorldStateForVerification(LimenWorldId.ColossusCity);
        RecordState("Door1_ColossusCity");

        portalCtrl.ForceWorldStateForVerification(LimenWorldId.StillSea);
        RecordState("Door2_StillSea");

        portalCtrl.ForceWorldStateForVerification(LimenWorldId.Backside);
        RecordState("Door3_Backside");

        // 3. All 6 Cross-Vignettes (verify <= 6 vignette renderers AND <= 96 total active renderers!)
        var vignetteChecks = new (LimenWorldId world, LimenVignetteId vig, string name)[]
        {
            (LimenWorldId.ColossusCity, LimenVignetteId.CityWithMirrorShard, "Vig1_City_MirrorShard"),
            (LimenWorldId.ColossusCity, LimenVignetteId.CityWithMagentaCube, "Vig2_City_MagentaCube"),
            (LimenWorldId.StillSea,     LimenVignetteId.SeaWithTowerLamp,    "Vig3_Sea_TowerLamp"),
            (LimenWorldId.StillSea,     LimenVignetteId.SeaWithMagentaCube,  "Vig4_Sea_MagentaCube"),
            (LimenWorldId.Backside,     LimenVignetteId.BacksideWithTowerLamp, "Vig5_Backside_TowerLamp"),
            (LimenWorldId.Backside,     LimenVignetteId.BacksideWithMirrorShard, "Vig6_Backside_MirrorShard")
        };

        foreach (var vc in vignetteChecks)
        {
            int vigRenderers = matrix.GetVignetteRendererCount(vc.vig);
            if (vigRenderers == 0 || vigRenderers > MaxRenderersPerVignette)
            {
                failures.Add($"Vignette '{vc.name}' renderer count {vigRenderers} outside allowed range [1..{MaxRenderersPerVignette}].");
            }

            ResetBaseSceneState();
            if (worldMgr.carriedKeepsakeAnchor != null) worldMgr.carriedKeepsakeAnchor.gameObject.SetActive(true);
            portalCtrl.ForceWorldStateForVerification(vc.world);
            matrix.ActivateVignette(vc.vig, instant: true);
            RecordState(vc.name);
        }

        // Verify Vig3 upgraded coastal lighthouse components (spiral tower + glass cupola + 1-renderer sweeping beam)
        if (matrix.vig3LighthouseBeacon == null || matrix.vig3LighthouseCupola == null || matrix.vig3LighthouseSweepBeam == null)
        {
            failures.Add("Vig3 coastal lighthouse is missing spiral tower, glass cupola, or sweeping beam transform.");
        }

        // 4. Finale + "It Was Your Hand" (3-Scale Hand: 1 shared mesh, strictly 3 renderers!)
        ResetBaseSceneState();
        portalCtrl.ForceWorldStateForVerification(LimenWorldId.Attic);
        echoDoor.SetFinaleSuppressed(true);
        if (worldMgr.giantBookshelfRoot != null) worldMgr.giantBookshelfRoot.SetActive(true);
        if (worldMgr.atticRoofRoot != null) worldMgr.atticRoofRoot.gameObject.SetActive(false);
        if (worldMgr.atticSunbeamRoot != null) worldMgr.atticSunbeamRoot.SetActive(false);
        if (worldMgr.dustMotesTransform != null) worldMgr.dustMotesTransform.gameObject.SetActive(false);
        if (worldMgr.finaleTitleCard != null) worldMgr.finaleTitleCard.SetActive(true);
        handCtrl.SetThreeScaleActive(true, instantShowcasePose: true);

        int handRenderers = handCtrl.CountHandRenderers();
        if (handRenderers != ExpectedThreeScaleHandRenderers)
        {
            failures.Add($"3-Scale Hand must use exactly {ExpectedThreeScaleHandRenderers} renderers, found {handRenderers}.");
        }
        if (!handCtrl.VerifySharedHandMesh())
        {
            failures.Add("3-Scale Hand must reuse the exact same shared sculpted mesh across all 3 scales.");
        }
        else if (handCtrl.scale2CitySkyHand != null && handCtrl.scale2CitySkyHand.TryGetComponent(out MeshFilter handMf) && handMf.sharedMesh != null)
        {
            int handTris = (int)(handMf.sharedMesh.GetIndexCount(0) / 3);
            if (handTris < 3000)
            {
                failures.Add($"Shared SkyHand mesh triangle count {handTris} is too low (expected >= 3000 sculpted tris).");
            }
            if (handMf.sharedMesh.colors32 == null || handMf.sharedMesh.colors32.Length != handMf.sharedMesh.vertexCount)
            {
                failures.Add("Shared SkyHand mesh must bake vertex colors (R=AO, G=thinness) for alabaster SSS shading.");
            }
        }
        RecordState("Finale_3ScaleHand");

        // 5. Finale 0.50s Blackout Cut & Starlight Ascent Peak States
        if (choreo.blackoutOverlayQuad != null) choreo.blackoutOverlayQuad.SetActive(true);
        RecordState("Finale_BlackoutCut");

        choreo.ApplyStarlightSnapshotInstant();
        if (choreo.giantBackdropMaterials == null || choreo.giantBackdropMaterials.Length < 8)
        {
            failures.Add("FinaleChoreographer.giantBackdropMaterials must reference all giant bookshelf backdrop materials to extinguish lamp-wall halo in starlight phase.");
        }
        if (choreo.finaleCreatorHand != null && choreo.finaleCreatorHand.localPosition.y > 25.0f)
        {
            failures.Add($"Finale_StarlightStars Creator Hand Y={choreo.finaleCreatorHand.localPosition.y:F2} is too high and would clip into bookshelf ceiling.");
        }
        RecordState("Finale_StarlightStars");

        // 5B. V5_CONTINUOUS_PLAYTHROUGH_PEAK & SAVED_STATE_RELOAD:
        // Simulates a real sequential 3-door manual playthrough (tether + debris + 3 world pickups + carried keepsake + visitor keepsake)
        // followed by Finale wall-fold, 3-Scale Hand, Blackout, and Starlight Ascent without calling ResetAllWorldsForSoak!
        string saveBackupPath = LimenSaveStore.DefaultPath;
        bool hadSaveFile = File.Exists(saveBackupPath);
        string saveBackupText = hadSaveFile ? File.ReadAllText(saveBackupPath) : null;
        try
        {
            ResetBaseSceneState();
            worldMgr.ResetAllWorldsForSoak();

            // Sequential 3-door completion (turns on tether beam, 3 debris chunks, and 3 world relic pickups)
            portalCtrl.ForceWorldStateForVerification(LimenWorldId.ColossusCity);
            worldMgr.TriggerTowerPull(instant: true);

            portalCtrl.ForceWorldStateForVerification(LimenWorldId.StillSea);
            worldMgr.SetStillSeaCalm(1.0f, triggerSolved: true, playAudio: false);

            portalCtrl.ForceWorldStateForVerification(LimenWorldId.Backside);
            worldMgr.TriggerBacksideSlot(instant: true);

            // Return to Attic carrying a keepsake + visitor keepsake placed on shelf
            portalCtrl.ForceWorldStateForVerification(LimenWorldId.Attic);
            worldMgr.EquipKeepsake(LimenKeepsakeId.TowerLamp, playAudio: false);
            worldMgr.PlaceVisitorKeepsake();
            RecordState("Continuous_AtticPreFinale");

            // Trigger Finale cleanly without ResetAllWorldsForSoak()
            worldMgr.TriggerAtticFinale(instant: true, showCreatorHandInstant: true, showStarlightInstant: false);
            if (!worldMgr.CitySolved || !worldMgr.SeaSolved || !worldMgr.BacksideSolved || worldMgr.EquippedKeepsake != LimenKeepsakeId.TowerLamp)
            {
                failures.Add("V5_CONTINUOUS_PLAYTHROUGH failed: TriggerAtticFinale must preserve solved progress and equipped keepsake data.");
            }
            RecordState("Continuous_Finale_3ScaleHand");

            // Peak live pre-lamp-click state (3-Scale Hand active while giant lamp cone + pool + shadow are still lit!)
            if (worldMgr.giantLampLightCone != null) worldMgr.giantLampLightCone.SetActive(true);
            if (worldMgr.giantLampLightPool != null) worldMgr.giantLampLightPool.SetActive(true);
            if (worldMgr.finaleTitleCard != null) worldMgr.finaleTitleCard.SetActive(false);
            RecordState("Continuous_Finale_PreLampClick");

            // Mid-fold transition check (roof still active while bookshelf is visible, before 3-scale hand/title appear)
            if (worldMgr.atticRoofRoot != null) worldMgr.atticRoofRoot.gameObject.SetActive(true);
            handCtrl.SetThreeScaleActive(false);
            RecordState("Continuous_Finale_MidFold");

            // Blackout cut & Starlight ascent on continuous playthrough
            worldMgr.TriggerAtticFinale(instant: true, showCreatorHandInstant: true, showStarlightInstant: false);
            if (choreo.blackoutOverlayQuad != null) choreo.blackoutOverlayQuad.SetActive(true);
            RecordState("Continuous_Finale_BlackoutCut");

            worldMgr.TriggerAtticFinale(instant: true, showCreatorHandInstant: true, showStarlightInstant: true);
            RecordState("Continuous_Finale_StarlightStars");

            // Saved-state reload regression check: saved SeaSolved=true & CitySolved=true must restore Star Mirror & lit tower!
            worldMgr.ResetAllWorldsForSoak();
            var savedSolved = LimenSaveStore.CreateFresh();
            savedSolved.keepsakeTowerLamp = true;
            savedSolved.keepsakeMirrorShard = true;
            savedSolved.keepsakeMagentaCube = true;
            worldMgr.ApplyLoadedSaveStateForVerification(savedSolved);
            if (!worldMgr.SeaSolved || worldMgr.SeaCalmFactor < 0.99f ||
                (worldMgr.waterMirrorMaterial != null && worldMgr.waterMirrorMaterial.GetFloat("_CalmFactor") < 0.99f))
            {
                failures.Add($"V5_SAVE_RELOAD failed: saved SeaSolved=true did not restore calm Star Mirror visuals (SeaCalmFactor={worldMgr.SeaCalmFactor:F2}).");
            }
            if (!worldMgr.CitySolved ||
                (worldMgr.heroTowerWindowMaterial != null && worldMgr.heroTowerWindowMaterial.GetFloat("_LitProgress") < 0.99f))
            {
                failures.Add("V5_SAVE_RELOAD failed: saved CitySolved=true did not restore unlocked lit city hero tower visuals.");
            }
            worldMgr.ResetAllWorldsForSoak();
        }
        finally
        {
            if (hadSaveFile)
            {
                File.WriteAllText(saveBackupPath, saveBackupText);
            }
            else if (File.Exists(saveBackupPath))
            {
                File.Delete(saveBackupPath);
            }
        }

        // 6. V4_OFFLINE_DOOR4_OPENS: pure offline mode (relay disabled), 2 player hands + 5 L0 echoes ignite 7/7 & open Door 4
        ResetBaseSceneState();
        relayClient.networkEnabled = false;
        portalCtrl.ForceWorldStateForVerification(LimenWorldId.Attic);
        echoDoor.ApplySnapDoor4Closed();
        RecordState("Door4_Closed");

        echoDoor.ResetToInitialClosedState();
        for (int f = 0; f < 300; f++)
        {
            echoDoor.StepDeterministicForVerification(1.0f / 60.0f, simulatedPlayerHandsAtDoor4: 2, stress48Fireflies: false);
        }
        v4StarlightStars = echoDoor.StarlightStarCount;
        bool offlineOpened = echoDoor.Door4LightCount == 7 &&
                             echoDoor.IsDoor4Open &&
                             echoDoor.Door4Progress01 >= 0.99f &&
                             v4StarlightStars >= 5;
        if (!offlineOpened)
        {
            failures.Add($"V4_OFFLINE_DOOR4_OPENS failed: lights={echoDoor.Door4LightCount}/7, open={echoDoor.IsDoor4Open}, progress={echoDoor.Door4Progress01:F2}, stars={v4StarlightStars}.");
        }
        else
        {
            v4OfflineDoor4Ok = true;
        }
        echoDoor.ApplySnapDoor4Open();
        RecordState("Door4_Open");

        // 7. V4_FIREFLIES_48_ZERO_GC: 48 active fireflies + 5 echo trails for 60 frames with 0 B heap allocation & <= 96 renderers
        ResetBaseSceneState();
        portalCtrl.ForceWorldStateForVerification(LimenWorldId.Attic);
        echoDoor.ApplySnapDoor4Live48();
        for (int w = 0; w < 5; w++)
        {
            echoDoor.StepDeterministicForVerification(1.0f / 72.0f, 2, stress48Fireflies: true);
        }
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int f = 0; f < 60; f++)
        {
            echoDoor.StepDeterministicForVerification(1.0f / 72.0f, 2, stress48Fireflies: true);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        v4FirefliesAllocBytes = Math.Max(0L, allocAfter - allocBefore);
        int live48Renderers = CountActiveEnabledRenderers();
        if (echoDoor.ActiveFireflyRenderCount != 48)
        {
            failures.Add($"V4_FIREFLIES_48_ZERO_GC expected 48 active fireflies, got {echoDoor.ActiveFireflyRenderCount}.");
        }
        else if (v4FirefliesAllocBytes > 0)
        {
            failures.Add($"V4_FIREFLIES_48_ZERO_GC detected {v4FirefliesAllocBytes} B managed allocation across 60 frames (budget = 0 B).");
        }
        else if (live48Renderers > MaxActiveRenderersBudget)
        {
            failures.Add($"V4_FIREFLIES_48_ZERO_GC renderer count {live48Renderers} exceeds budget {MaxActiveRenderersBudget}.");
        }
        else
        {
            v4Fireflies48ZeroGcOk = true;
        }
        RecordState("Door4_Live48");

        // 7B. V4_ADAPTIVE_DEGRADATION: 24ms spike -> 48->32->20->12, deadband hold, 9ms recovery -> 12->20->32->48, 0 B GC
        ResetBaseSceneState();
        portalCtrl.ForceWorldStateForVerification(LimenWorldId.Attic);
        v4AdaptiveDegradationOk = VerifyV4AdaptiveDegradation(
            echoDoor, failures, out v4AdaptiveAllocBytes, out adaptiveTierAuditJson);

        // 8. V4_TOGGLE_OFF_PARITY: EchoLayerEnabled=false hides Door 4 & fireflies (exact -3 Echo delta -> 79 = v3.0.0 78 + AtticHeroOilLantern)
        ResetBaseSceneState();
        portalCtrl.ForceWorldStateForVerification(LimenWorldId.Attic);
        echoDoor.SetEchoLayerEnabled(false);
        bool allEchoHidden = (echoDoor.door4Root == null || !echoDoor.door4Root.activeSelf) &&
                             (echoDoor.door4PortalRenderer == null || !echoDoor.door4PortalRenderer.gameObject.activeSelf) &&
                             (echoDoor.starlightMapRenderer == null || !echoDoor.starlightMapRenderer.gameObject.activeSelf) &&
                             (echoDoor.firefliesRenderer == null || !echoDoor.firefliesRenderer.gameObject.activeSelf);
        int parityHubCount = CountActiveEnabledRenderers();
        int expectedToggleOffParity = 79; // v3.0.0 baseline (78) + permanent AtticHeroOilLantern (+1)
        if (!allEchoHidden || parityHubCount != expectedToggleOffParity || parityHubCount != hubAtticWithEchoCount - 3)
        {
            failures.Add($"V4_TOGGLE_OFF_PARITY failed: allEchoHidden={allEchoHidden}, Hub_Attic renderers={parityHubCount} (expected {expectedToggleOffParity} = {hubAtticWithEchoCount} - 3 Echo renderers).");
        }
        else
        {
            v4ToggleOffParityOk = true;
        }
        RecordState("Hub_Attic_ToggleOffParity");

        // Reload scene clean so verification never leaves modified objects in the editor
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        _ = scene;
        return peak;
    }

    private static int CountActiveEnabledRenderers()
    {
        var all = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i].enabled) count++;
        }
        return count;
    }

    // =========================================================================
    // GATE 2: SINGLE-PASS INSTANCED STEREO SHADERS + URP (HDR OFF, MSAA 4X) + OPENXR
    // =========================================================================
    private static int VerifyStereoShadersAndUrp(List<string> failures)
    {
        string shaderDir = Path.Combine(Application.dataPath, "Limen/Shaders");
        if (!Directory.Exists(shaderDir))
        {
            failures.Add("Shader directory missing: Assets/Limen/Shaders");
            return 0;
        }

        string[] shaderFiles = Directory.GetFiles(shaderDir, "*.shader", SearchOption.AllDirectories);
        if (shaderFiles.Length == 0)
        {
            failures.Add("No .shader files found under Assets/Limen/Shaders");
            return 0;
        }

        int verified = 0;
        foreach (string filePath in shaderFiles)
        {
            string source = File.ReadAllText(filePath);
            string fileName = Path.GetFileName(filePath);

            bool allMacrosPresent = true;
            foreach (string macro in RequiredStereoMacros)
            {
                if (!source.Contains(macro))
                {
                    failures.Add($"Shader '{fileName}' missing Single-Pass Instanced Stereo macro: {macro}");
                    allMacrosPresent = false;
                }
            }

            Match m = Regex.Match(source, @"Shader\s+""([^""]+)""");
            if (m.Success)
            {
                string shaderName = m.Groups[1].Value;
                Shader shader = Shader.Find(shaderName);
                if (shader == null)
                {
                    failures.Add($"Shader '{shaderName}' ({fileName}) could not be found by Shader.Find.");
                    allMacrosPresent = false;
                }
                else if (ShaderUtil.ShaderHasError(shader))
                {
                    failures.Add($"Shader '{shaderName}' ({fileName}) has compilation error(s).");
                    allMacrosPresent = false;
                }
            }

            if (allMacrosPresent) verified++;
        }

        CheckUrp("Assets/Settings/Mobile_RPAsset.asset", failures);
        CheckUrp("Assets/Settings/PC_RPAsset.asset", failures);

        string openXrPath = Path.Combine(Application.dataPath, "XR/Settings/OpenXR Package Settings.asset");
        if (File.Exists(openXrPath))
        {
            string xrText = File.ReadAllText(openXrPath);
            if (!xrText.Contains("m_renderMode: 1"))
            {
                failures.Add("OpenXR Package Settings.asset must configure m_renderMode: 1 (SinglePassMultiview).");
            }
        }
        else
        {
            failures.Add("Missing Assets/XR/Settings/OpenXR Package Settings.asset.");
        }

        if (verified < ExpectedStereoShaderCount)
        {
            failures.Add($"Expected at least {ExpectedStereoShaderCount} verified stereo shaders (including LighthouseBeam & Blackout), found {verified}.");
        }

        if (PlayerSettings.bundleVersion != "6.0.0")
        {
            failures.Add($"Expected bundleVersion '6.0.0', got '{PlayerSettings.bundleVersion}'.");
        }
        if (PlayerSettings.Android.bundleVersionCode != 6)
        {
            failures.Add($"Expected Android bundleVersionCode 6, got {PlayerSettings.Android.bundleVersionCode}.");
        }
        if (EditorUserBuildSettings.exportAsGoogleAndroidProject)
        {
            failures.Add("EditorUserBuildSettings.exportAsGoogleAndroidProject must be false for APK export.");
        }

        return verified;
    }

    private static void CheckUrp(string assetPath, List<string> failures)
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
        if (urp == null)
        {
            failures.Add($"Missing URP asset: {assetPath}");
            return;
        }
        if (urp.supportsHDR) failures.Add($"HDR must be disabled in {assetPath}.");
        if (urp.msaaSampleCount != 2 && urp.msaaSampleCount != 4) failures.Add($"MSAA must be 2x or 4x in {assetPath}, found {urp.msaaSampleCount}x.");
    }

    // =========================================================================
    // GATE 3: CORRUPT SAVE JSON FALLBACK & ROUND-TRIP PERSISTENCE TESTS
    // =========================================================================
    private static int VerifyCorruptSaveFallbackAndRoundTrip(List<string> failures)
    {
        int passed = 0;
        string[] corruptPayloads =
        {
            "",
            "   \n\t  ",
            "null",
            "{ \"schemaVersion\": 2, \"runCount\": 4, \"keepsakeTowerLamp\": tru",
            "<<<BINARY_CORRUPTION_!@#$%>>>",
            "{\"schemaVersion\":999,\"runCount\":-7,\"totalStillSeaSeconds\":-50,\"completedVignettesMask\":255}",
            "[]"
        };

        for (int i = 0; i < corruptPayloads.Length; i++)
        {
            try
            {
                LimenSaveState state = LimenSaveStore.LoadFromString(corruptPayloads[i], out bool fellBack);
                if (!fellBack || state == null || state.schemaVersion != LimenSaveState.CurrentSchemaVersion || state.runCount != 1 || state.completedVignettesMask != 0)
                {
                    failures.Add($"Corrupt save payload #{i} did not cleanly fall back to a valid fresh state.");
                }
                else
                {
                    passed++;
                }
            }
            catch (Exception ex)
            {
                failures.Add($"Corrupt save payload #{i} threw unexpected exception: {ex.Message}");
            }
        }

        // File-level corrupt fallback + clean round-trip test in OS temp folder
        string tempFile = Path.Combine(Path.GetTempPath(), $"limen_v2_verifier_{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(tempFile, "{ truncated_corrupt_json");
            LimenSaveState recovered = LimenSaveStore.LoadFromPath(tempFile, out bool fellBackFile);
            if (!fellBackFile || recovered == null || recovered.runCount != 1)
            {
                failures.Add("Corrupt file on disk failed to fall back cleanly to fresh state.");
            }
            else
            {
                passed++;
            }

            // Full valid round-trip verification
            var rich = LimenSaveStore.CreateFresh();
            rich.runCount = 4;
            rich.keepsakeTowerLamp = true;
            rich.keepsakeMirrorShard = true;
            rich.keepsakeMagentaCube = true;
            rich.finaleCompleted = true;
            rich.totalStillSeaSeconds = 43.5f;
            rich.towersRaisedCount = 3;
            rich.bugsFixedCount = 2;
            rich.equippedKeepsake = (int)LimenKeepsakeId.MirrorShard;
            for (int v = 1; v <= 6; v++) rich.MarkVignetteCompleted((LimenVignetteId)v);

            if (!LimenSaveStore.SaveToPath(tempFile, rich))
            {
                failures.Add("LimenSaveStore.SaveToPath failed on temp path.");
            }
            else
            {
                LimenSaveState loaded = LimenSaveStore.LoadFromPath(tempFile, out bool fellBackValid);
                bool ok = !fellBackValid &&
                          loaded.runCount == 4 &&
                          loaded.keepsakeTowerLamp &&
                          loaded.keepsakeMirrorShard &&
                          loaded.keepsakeMagentaCube &&
                          loaded.finaleCompleted &&
                          loaded.GetCompletedVignetteCount() == 6 &&
                          Mathf.Abs(loaded.totalStillSeaSeconds - 43.5f) < 0.01f &&
                          loaded.towersRaisedCount == 3 &&
                          loaded.bugsFixedCount == 2 &&
                          loaded.equippedKeepsake == (int)LimenKeepsakeId.MirrorShard;

                if (!ok)
                {
                    failures.Add("Valid save JSON round-trip did not preserve all v2.0 fields.");
                }
                else
                {
                    passed++;
                }
            }
        }
        catch (Exception ex)
        {
            failures.Add($"Persistence file test threw exception: {ex.Message}");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }

        return passed;
    }

    // =========================================================================
    // GATE 4A: VIG3 ZERO-CLIPPED-WHITE SHADER & BEAM LUMINANCE GUARD
    // =========================================================================
    private static bool VerifyVig3LuminanceAndBeamGuards(List<string> failures)
    {
        bool ok = true;

        Material beamMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Limen/Generated/Materials/Mat_Vig3LighthouseBeam.mat");
        if (beamMat == null || beamMat.shader == null || beamMat.shader.name != "Limen/LighthouseBeam")
        {
            failures.Add("Mat_Vig3LighthouseBeam must exist and use shader 'Limen/LighthouseBeam'.");
            ok = false;
        }
        else
        {
            float intensity = beamMat.GetFloat("_Intensity");
            if (intensity <= 0.05f || intensity > 0.36f)
            {
                failures.Add($"Mat_Vig3LighthouseBeam _Intensity {intensity:F2} must stay clamped in (0.05..0.36] to prevent clipped white hotspots.");
                ok = false;
            }
        }

        Material lanternMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Limen/Generated/Materials/Mat_Vig3LanternGlass.mat");
        if (lanternMat == null)
        {
            failures.Add("Missing Mat_Vig3LanternGlass material for Vig3 glass cupola.");
            ok = false;
        }
        else if (lanternMat.GetFloat("_EmissionStrength") > 0.55f)
        {
            failures.Add("Mat_Vig3LanternGlass emission strength exceeds safe non-clipping ceiling (0.55).");
            ok = false;
        }

        string waterShaderPath = Path.Combine(Application.dataPath, "Limen/Shaders/LIMEN_WaterMirror.shader");
        string waterSrc = File.Exists(waterShaderPath) ? File.ReadAllText(waterShaderPath) : "";
        if (!waterSrc.Contains("min(spec + moonColumn"))
        {
            failures.Add("LIMEN_WaterMirror.shader missing specular+moonColumn highlight clamp guard.");
            ok = false;
        }

        string commonPath = Path.Combine(Application.dataPath, "Limen/Shaders/LimenCommon.hlsl");
        string commonSrc = File.Exists(commonPath) ? File.ReadAllText(commonPath) : "";
        if (!commonSrc.Contains("min(saturate(sky), half3(0.88h"))
        {
            failures.Add("LimenCommon.hlsl missing soft pearl sky ceiling clamp (<0.90) to prevent clipped white hotspots.");
            ok = false;
        }

        return ok;
    }

    // =========================================================================
    // GATE 4B: FINALE BEAT DETERMINISM (10 RUNS AT 72HZ, <= 1 FRAME DRIFT, 0 DROPPED FRAMES)
    // =========================================================================
    private static float VerifyFinaleBeatDeterminism(List<string> failures)
    {
        const float hz = 72.0f;
        const float frameSec = 1.0f / hz;
        float maxDriftFrames = 0f;
        var rng = new System.Random(20260300);

        for (int run = 0; run < FinaleDeterminismRuns; run++)
        {
            var tl = new LimenFinaleTimeline();
            tl.Begin();
            bool sawHold = tl.Phase == LimenFinaleBeatPhase.HoldAfterClick;
            bool sawBlackout = false;
            bool sawStarlight = false;
            bool sawComplete = false;

            int maxSteps = 800;
            for (int step = 0; step < maxSteps && tl.Phase != LimenFinaleBeatPhase.Complete; step++)
            {
                // First 5 runs exact 72Hz; next 5 runs include +/- 0.4ms headset frame cadence jitter
                float jitter = (run >= 5) ? ((float)(rng.NextDouble() * 2.0 - 1.0) * 0.0004f) : 0f;
                tl.Step(frameSec + jitter);
                if (tl.JustEnteredBlackout) sawBlackout = true;
                if (tl.JustEnteredStarlight) sawStarlight = true;
                if (tl.JustCompleted) sawComplete = true;
            }

            if (!sawHold || !sawBlackout || !sawStarlight || !sawComplete)
            {
                failures.Add($"Finale determinism run #{run} dropped a beat phase (hold={sawHold}, blackout={sawBlackout}, starlight={sawStarlight}, complete={sawComplete}).");
                continue;
            }

            float onsetDriftFrames = Mathf.Abs(tl.BlackoutEnterTime - LimenFinaleTimeline.BlackoutStartTarget) / frameSec;
            float blackoutDurDriftFrames = Mathf.Abs(tl.ActualBlackoutDuration - LimenFinaleTimeline.BlackoutSilenceSec) / frameSec;
            float runMaxDrift = Mathf.Max(onsetDriftFrames, blackoutDurDriftFrames);
            if (runMaxDrift > maxDriftFrames) maxDriftFrames = runMaxDrift;

            if (runMaxDrift > 1.05f)
            {
                failures.Add($"Finale determinism run #{run} exceeded +-1 frame tolerance at 72Hz: onsetDrift={onsetDriftFrames:F3}f, blackoutDurDrift={blackoutDurDriftFrames:F3}f.");
            }
        }

        Debug.Log($"[LIMEN_V3_VERIFIER] Finale Beat Determinism ({FinaleDeterminismRuns} runs @ 72Hz): maxDriftFrames={maxDriftFrames:F3} (budget <= 1.000)");
        return maxDriftFrames;
    }

    // =========================================================================
    // GATE 5: MANIFEST & OPENXR PERMISSIONS (INTERNET ONLY — ZERO LAUNCH POPUPS!)
    // =========================================================================
    private static int VerifyManifestAndPermissions(List<string> failures)
    {
        // 4A: Verify no modal-permission OpenXR feature (SpatialAnchor, Passthrough, Body, Face, Eye, HandTracking) is enabled
        string openXrPath = Path.Combine(Application.dataPath, "XR/Settings/OpenXR Package Settings.asset");
        if (File.Exists(openXrPath))
        {
            string[] lines = File.ReadAllLines(openXrPath);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (!line.Contains("m_Name:")) continue;
                foreach (string disallowed in DisallowedOpenXrFeatures)
                {
                    if (line.IndexOf(disallowed, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        for (int j = i + 1; j < Mathf.Min(lines.Length, i + 8); j++)
                        {
                            if (lines[j].Contains("m_enabled: 1"))
                            {
                                failures.Add($"Disallowed OpenXR feature '{line.Trim()}' is enabled (would trigger OS permission popup)!");
                            }
                            if (lines[j].Contains("m_Name:")) break;
                        }
                    }
                }
            }
        }

        // 4B: Check any AndroidManifest.xml in Assets/Plugins/Android or generated Gradle output
        var manifestPaths = new List<string>();
        string pluginsAndroid = Path.Combine(Application.dataPath, "Plugins/Android");
        if (Directory.Exists(pluginsAndroid))
        {
            manifestPaths.AddRange(Directory.GetFiles(pluginsAndroid, "AndroidManifest.xml", SearchOption.AllDirectories));
        }

        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string gradleManifest = Path.Combine(projectRoot, "Library/Bee/Android/Prj/IL2CPP/Gradle/unityLibrary/src/main/AndroidManifest.xml");
        if (File.Exists(gradleManifest))
        {
            manifestPaths.Add(gradleManifest);
        }

        int checkedCount = 0;
        foreach (string mp in manifestPaths)
        {
            checkedCount++;
            try
            {
                var doc = new XmlDocument();
                doc.Load(mp);
                XmlNodeList perms = doc.SelectNodes("/manifest/uses-permission");
                if (perms == null) continue;
                foreach (XmlNode node in perms)
                {
                    if (node.Attributes == null) continue;
                    XmlAttribute attr = node.Attributes["android:name"] ?? node.Attributes["name"];
                    if (attr == null) continue;
                    if (!string.Equals(attr.Value, "android.permission.INTERNET", StringComparison.Ordinal))
                    {
                        failures.Add($"Disallowed Android permission '{attr.Value}' found in {mp} (ONLY android.permission.INTERNET is allowed).");
                    }
                }
            }
            catch (Exception ex)
            {
                failures.Add($"Failed to parse AndroidManifest.xml at {mp}: {ex.Message}");
            }
        }

        return checkedCount;
    }

    // =========================================================================
    // GATE V4_PROTOCOL_ROUNDTRIP: BINARY WIRE CODEC ACCURACY (< 1.5mm POS, < 0.002 QUAT)
    // =========================================================================
    private static bool VerifyV4ProtocolRoundTrip(List<string> failures, out float maxPosErrMm, out float maxQuatErr)
    {
        maxPosErrMm = 0f;
        maxQuatErr = 0f;
        bool ok = true;

        byte[] buf = new byte[512];

        // 1. 0x01 VR_POSE (44 bytes)
        var vrIn = new LimenVrPosePacket
        {
            Flags = LimenEchoProtocol.PackVrFlags(inAttic: true, door4Open: true, inFinale: false, vrHandsAtDoor4Count: 2, lampTouched: true),
            WorldId = 0,
            Door4LightCount = 7,
            Door4Progress = 875,
            Seq = 4213,
            GiantPose = new LimenGiantPose
            {
                Head = new LimenSinglePose { Position = new Vector3(-1.234f, 1.678f, -2.345f), Rotation = Quaternion.Euler(17f, -142f, 9f) },
                LeftHand = new LimenSinglePose { Position = new Vector3(-0.562f, 1.104f, -2.859f), Rotation = Quaternion.Euler(-45f, 88f, -121f) },
                RightHand = new LimenSinglePose { Position = new Vector3(0.558f, 1.098f, -2.861f), Rotation = Quaternion.Euler(112f, 24f, 67f) }
            }
        };
        int vrLen = LimenEchoProtocol.EncodeVrPose(buf, 0, in vrIn);
        if (vrLen != 44 || !LimenEchoProtocol.TryDecodeVrPose(buf, 0, vrLen, out LimenVrPosePacket vrOut))
        {
            failures.Add($"V4_PROTOCOL_ROUNDTRIP 0x01 VR_POSE encode/decode failed (len={vrLen}).");
            return false;
        }
        if (vrOut.Flags != vrIn.Flags || vrOut.WorldId != vrIn.WorldId || vrOut.Door4LightCount != vrIn.Door4LightCount ||
            vrOut.Door4Progress != vrIn.Door4Progress || vrOut.Seq != vrIn.Seq || LimenEchoProtocol.UnpackVrHandsCount(vrOut.Flags) != 2)
        {
            failures.Add("V4_PROTOCOL_ROUNDTRIP 0x01 VR_POSE header fields mismatch.");
            ok = false;
        }
        CheckPoseErr(vrIn.GiantPose.Head, vrOut.GiantPose.Head, ref maxPosErrMm, ref maxQuatErr);
        CheckPoseErr(vrIn.GiantPose.LeftHand, vrOut.GiantPose.LeftHand, ref maxPosErrMm, ref maxQuatErr);
        CheckPoseErr(vrIn.GiantPose.RightHand, vrOut.GiantPose.RightHand, ref maxPosErrMm, ref maxQuatErr);

        // 2. 0x02 WEB_FLY (12 bytes)
        var flyIn = new LimenWebFlyPacket
        {
            Flags = LimenEchoProtocol.FireflyFlagPulseGlow | LimenEchoProtocol.FireflyFlagDockAtDoor4,
            Position = new Vector3(1.547f, 2.213f, -2.858f),
            Hue = 137,
            SocketPref = 6,
            Seq = 918
        };
        int flyLen = LimenEchoProtocol.EncodeWebFly(buf, 0, in flyIn);
        if (flyLen != 12 || !LimenEchoProtocol.TryDecodeWebFly(buf, 0, flyLen, out LimenWebFlyPacket flyOut) ||
            flyOut.Flags != flyIn.Flags || flyOut.Hue != flyIn.Hue || flyOut.SocketPref != flyIn.SocketPref || flyOut.Seq != flyIn.Seq)
        {
            failures.Add($"V4_PROTOCOL_ROUNDTRIP 0x02 WEB_FLY roundtrip failed (len={flyLen}).");
            ok = false;
        }
        else
        {
            float errMm = Vector3.Distance(flyIn.Position, flyOut.Position) * 1000f;
            if (errMm > maxPosErrMm) maxPosErrMm = errMm;
        }

        // 3. 0x10 SNAP_FOR_WEB (20 fireflies = 208 bytes) & 0x11 SNAP_FOR_VR (48 fireflies = 392 bytes)
        var ffIn = new LimenFireflyState[48];
        var ffOut = new LimenFireflyState[48];
        for (int i = 0; i < 48; i++)
        {
            ffIn[i] = new LimenFireflyState
            {
                Position = new Vector3(-2.4f + (i % 12) * 0.42f, 0.55f + (i / 12) * 0.62f, -2.5f + (i % 8) * 0.65f),
                Flags = (byte)((i % 3 == 0) ? LimenEchoProtocol.FireflyFlagDockAtDoor4 : LimenEchoProtocol.FireflyFlagPulseGlow),
                Hue = (byte)((i * 5) & 0xFF)
            };
        }

        var webHdrIn = new LimenSnapForWebPacket
        {
            Mode = 1, OnlineCount = 63, Door4LightCount = 7, Flags = vrIn.Flags,
            Door4Progress = 1000, WorldId = 0, FireflyCount = 20, EchoTotal = 42, GiantPose = vrIn.GiantPose
        };
        int webLen = LimenEchoProtocol.EncodeSnapForWeb(buf, 0, in webHdrIn, ffIn, 20);
        int webCnt = 0;
        if (webLen != 208 || !LimenEchoProtocol.TryDecodeSnapForWeb(buf, 0, webLen, out LimenSnapForWebPacket webHdrOut, ffOut, out webCnt) ||
            webCnt != 20 || webHdrOut.OnlineCount != 63 || webHdrOut.EchoTotal != 42)
        {
            failures.Add($"V4_PROTOCOL_ROUNDTRIP 0x10 SNAP_FOR_WEB failed (len={webLen}, cnt={webCnt}).");
            ok = false;
        }

        var vrHdrIn = new LimenSnapForVrHeader
        {
            FireflyCount = 48, TotalWebCount = 128, SwarmDensity = 740, Door4WebLights = 5, LampPulseSeq = 19
        };
        int snapVrLen = LimenEchoProtocol.EncodeSnapForVr(buf, 0, in vrHdrIn, ffIn, 48);
        int vrCnt = 0;
        if (snapVrLen != 392 || !LimenEchoProtocol.TryDecodeSnapForVr(buf, 0, snapVrLen, out LimenSnapForVrHeader vrHdrOut, ffOut, out vrCnt) ||
            vrCnt != 48 || vrHdrOut.TotalWebCount != 128 || vrHdrOut.SwarmDensity != 740 || vrHdrOut.Door4WebLights != 5 || vrHdrOut.LampPulseSeq != 19)
        {
            failures.Add($"V4_PROTOCOL_ROUNDTRIP 0x11 SNAP_FOR_VR failed (len={snapVrLen}, cnt={vrCnt}).");
            ok = false;
        }
        else
        {
            for (int i = 0; i < 48; i++)
            {
                float eMm = Vector3.Distance(ffIn[i].Position, ffOut[i].Position) * 1000f;
                if (eMm > maxPosErrMm) maxPosErrMm = eMm;
                if (ffOut[i].Flags != ffIn[i].Flags || ffOut[i].Hue != ffIn[i].Hue)
                {
                    failures.Add($"V4_PROTOCOL_ROUNDTRIP firefly #{i} flags/hue mismatch.");
                    ok = false;
                    break;
                }
            }
        }

        if (maxPosErrMm >= 1.5f)
        {
            failures.Add($"V4_PROTOCOL_ROUNDTRIP position error {maxPosErrMm:F3}mm >= 1.5mm tolerance.");
            ok = false;
        }
        if (maxQuatErr >= 0.002f)
        {
            failures.Add($"V4_PROTOCOL_ROUNDTRIP quaternion error {maxQuatErr:F5} >= 0.002 tolerance.");
            ok = false;
        }

        Debug.Log($"[LIMEN_V4_VERIFIER] V4_PROTOCOL_ROUNDTRIP: passed={ok}, maxPosErr={maxPosErrMm:F3}mm (<1.5mm), maxQuatErr={maxQuatErr:F5} (<0.002)");
        return ok;
    }

    // =========================================================================
    // GATE V4_MULTI_ORIGIN_FAILOVER: ORDERED RELAY.JSON FAILOVER & ADVERSARIAL CODEC GUARDS
    // =========================================================================
    private static bool VerifyV4MultiOriginFailoverAndCodecGuards(List<string> failures)
    {
        bool ok = true;

        // 1. Canonical ordered failover URLs (even if legacy github.io string was passed as relayConfigUrl)
        string[] ordered = LimenEchoRelayClient.BuildOrderedConfigUrls(
            "https://oliver-luo.github.io/limen-vr/relay.json",
            null);
        if (ordered.Length != 3 ||
            ordered[0] != "https://limen.lyc.zone/relay.json" ||
            ordered[1] != "https://limen-vr.pages.dev/relay.json" ||
            ordered[2] != "https://oliver-luo.github.io/limen-vr/relay.json")
        {
            failures.Add($"V4_MULTI_ORIGIN_FAILOVER unexpected canonical order: [{string.Join(", ", ordered)}].");
            ok = false;
        }

        if (LimenEchoProtocol.RelayConfigTimeoutSec > 1.85f || LimenEchoProtocol.RelayConfigTimeoutSec < 1.0f)
        {
            failures.Add($"V4_MULTI_ORIGIN_FAILOVER per-origin timeout {LimenEchoProtocol.RelayConfigTimeoutSec:F2}s must be strict ~1.8s.");
            ok = false;
        }

        // 2. Reject invalid configs (disabled, example.invalid, http wsUrl, malformed JSON)
        string[] invalidJsons =
        {
            "",
            "{truncated",
            "{\"version\":1,\"enabled\":false,\"wsUrl\":\"wss://limen.lyc.zone/ws\"}",
            "{\"version\":1,\"enabled\":true,\"wsUrl\":\"wss://example.invalid/ws\"}",
            "{\"version\":1,\"enabled\":true,\"wsUrl\":\"https://limen.lyc.zone/ws\"}"
        };
        for (int i = 0; i < invalidJsons.Length; i++)
        {
            if (LimenEchoRelayClient.TryValidateRemoteConfigJson(invalidJsons[i], out _, out _))
            {
                failures.Add($"V4_MULTI_ORIGIN_FAILOVER accepted invalid config case #{i}.");
                ok = false;
            }
        }

        // 3. Failover sequence: Primary timeout + Secondary enabled:false -> Tertiary valid succeeds
        var probesA = new List<LimenConfigProbeOutcome>
        {
            new LimenConfigProbeOutcome { Url = ordered[0], TimedOut = true, HttpStatus = 0, Body = "" },
            new LimenConfigProbeOutcome { Url = ordered[1], HttpStatus = 200, Body = "{\"version\":1,\"enabled\":false,\"wsUrl\":\"wss://relay-b.example.org/ws\"}" },
            new LimenConfigProbeOutcome { Url = ordered[2], HttpStatus = 200, Body = "{\"version\":1,\"enabled\":true,\"wsUrl\":\"wss://relay-c.lyc.zone/ws\",\"uploadEnabled\":true}" }
        };
        if (!LimenEchoRelayClient.TrySelectConfigFromProbes(probesA, out string selUrlA, out LimenRelayRemoteConfig selCfgA, out int attemptsA) ||
            selUrlA != ordered[2] || attemptsA != 3 || selCfgA == null || selCfgA.apiBase != "https://relay-c.lyc.zone")
        {
            failures.Add($"V4_MULTI_ORIGIN_FAILOVER fallback-to-tertiary failed (url={selUrlA}, attempts={attemptsA}).");
            ok = false;
        }

        // 4. All 3 fail (malformed, 502, disabled) -> clean offline fallback (returns false)
        var probesAllFail = new List<LimenConfigProbeOutcome>
        {
            new LimenConfigProbeOutcome { Url = ordered[0], HttpStatus = 200, Body = "<html>blocked</html>" },
            new LimenConfigProbeOutcome { Url = ordered[1], HttpStatus = 502, Body = "bad gateway" },
            new LimenConfigProbeOutcome { Url = ordered[2], HttpStatus = 200, Body = "{\"version\":1,\"enabled\":false}" }
        };
        if (LimenEchoRelayClient.TrySelectConfigFromProbes(probesAllFail, out _, out _, out int attemptsFail) || attemptsFail != 3)
        {
            failures.Add($"V4_MULTI_ORIGIN_FAILOVER all-fail scenario must cleanly return false after 3 attempts (got attempts={attemptsFail}).");
            ok = false;
        }

        // 5. Defensive binary codec guards (NaN/Inf quantization & truncated/invalid opcode frames)
        if (LimenEchoProtocol.QuantizeMm(float.NaN) != 0 || LimenEchoProtocol.QuantizeMm(float.PositiveInfinity) != 0)
        {
            failures.Add("V4_MULTI_ORIGIN_FAILOVER QuantizeMm failed to sanitize NaN/Inf to 0.");
            ok = false;
        }
        LimenEchoProtocol.QuantizeQuat(new Quaternion(float.NaN, float.PositiveInfinity, 0f, 1f), out short qx, out short qy, out short qz);
        if (qx != 0 || qy != 0 || qz != 0)
        {
            failures.Add("V4_MULTI_ORIGIN_FAILOVER QuantizeQuat failed to sanitize NaN/Inf to identity.");
            ok = false;
        }
        byte[] badSnap = { LimenEchoProtocol.MsgSnapForVr, 48, 0, 0, 0, 0, 0, 0 }; // claims 48 fireflies but truncated at 8B!
        if (LimenEchoProtocol.TryDecodeSnapForVr(badSnap, 0, badSnap.Length, out _, null, out _))
        {
            failures.Add("V4_MULTI_ORIGIN_FAILOVER TryDecodeSnapForVr must reject truncated firefly count frame.");
            ok = false;
        }
        byte[] badOpcode = { 0xFF, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        if (LimenEchoProtocol.TryDecodeWebFly(badOpcode, 0, badOpcode.Length, out _))
        {
            failures.Add("V4_MULTI_ORIGIN_FAILOVER TryDecodeWebFly must reject unknown opcode.");
            ok = false;
        }

        Debug.Log($"[LIMEN_V4_VERIFIER] V4_MULTI_ORIGIN_FAILOVER: passed={ok} (3-origin order + 1.8s timeout + offline fallback + NaN/truncation guards)");
        return ok;
    }

    private static void CheckPoseErr(LimenSinglePose a, LimenSinglePose b, ref float maxPosErrMm, ref float maxQuatErr)
    {
        float posMm = Vector3.Distance(a.Position, b.Position) * 1000f;
        if (posMm > maxPosErrMm) maxPosErrMm = posMm;
        float dot = Mathf.Clamp01(Mathf.Abs(Quaternion.Dot(a.Rotation.normalized, b.Rotation.normalized)));
        float qErr = Mathf.Acos(dot) * 2.0f; // Angular error in radians (< 0.002 rad ~ 0.11 deg)
        if (qErr > maxQuatErr) maxQuatErr = qErr;
    }

    // =========================================================================
    // GATE V4_ADAPTIVE_DEGRADATION: EMA STEP-DOWN (48->32->20->12) + HYSTERESIS RECOVERY (12->20->32->48) + 0 B GC
    // =========================================================================
    private static bool VerifyV4AdaptiveDegradation(
        LimenEchoAndFourthDoor echoDoor, List<string> failures,
        out long totalCycleAllocBytes, out string tierAuditJson)
    {
        totalCycleAllocBytes = -1;
        tierAuditJson = "{}";
        bool ok = true;
        const float dt = 1.0f / 60.0f;

        // 1. Brief spike immunity (< 1.5s sustain must NOT prematurely drop Tier 0)
        echoDoor.ApplySnapDoor4Live48();
        echoDoor.SetSyntheticFrameTimeMs(24.0f);
        for (int f = 0; f < 60; f++) // 1.0s < 1.5s
        {
            echoDoor.StepDeterministicForVerification(dt, 2, stress48Fireflies: true, emitAdaptiveTelemetry: true);
        }
        if (echoDoor.AdaptiveQualityTier != 0 || echoDoor.ActiveFireflyRenderCount != 48)
        {
            failures.Add($"V4_ADAPTIVE_DEGRADATION dropped prematurely during 1.0s spike: tier={echoDoor.AdaptiveQualityTier}, rendered={echoDoor.ActiveFireflyRenderCount}.");
            ok = false;
        }

        // 2. Full progressive step-down under sustained 24.0 ms frame time: 48 -> 32 -> 20 -> 12
        echoDoor.ApplySnapDoor4Live48();
        echoDoor.CountNonDegenerateDynamicTriangles(out int t0FireflyTris, out int t0EchoTris);
        var tierFireflyTris = new int[LimenEchoAndFourthDoor.AdaptiveTierCount];
        var tierTotalActiveTris = new int[LimenEchoAndFourthDoor.AdaptiveTierCount];
        tierFireflyTris[0] = t0FireflyTris;
        tierTotalActiveTris[0] = t0FireflyTris + t0EchoTris;

        var stepDownCaps = new List<int> { echoDoor.ActiveFireflyRenderCount };
        var stepDownTimes = new List<float>();
        echoDoor.SetSyntheticFrameTimeMs(24.0f);
        int prevTier = echoDoor.AdaptiveQualityTier;
        float lastTransitionTime = 0f;
        float simTime = 0f;
        for (int f = 0; f < 360; f++) // up to 6.0s
        {
            simTime += dt;
            echoDoor.StepDeterministicForVerification(dt, 2, stress48Fireflies: true, emitAdaptiveTelemetry: true);
            if (echoDoor.AdaptiveQualityTier != prevTier)
            {
                int curTier = echoDoor.AdaptiveQualityTier;
                float dwell = simTime - lastTransitionTime;
                stepDownTimes.Add(simTime);
                stepDownCaps.Add(echoDoor.ActiveFireflyRenderCount);
                if (dwell < 1.48f)
                {
                    failures.Add($"V4_ADAPTIVE_DEGRADATION step-down {prevTier}->{curTier} happened too early ({dwell:F2}s < 1.50s).");
                    ok = false;
                }
                int tot = echoDoor.CountNonDegenerateDynamicTriangles(out int ffTris, out _);
                tierFireflyTris[curTier] = ffTris;
                tierTotalActiveTris[curTier] = tot;
                prevTier = curTier;
                lastTransitionTime = simTime;
                if (curTier == 3) break;
            }
        }

        string stepDownSeq = string.Join("->", stepDownCaps);
        if (stepDownSeq != "48->32->20->12" || echoDoor.AdaptiveQualityTier != 3 || echoDoor.CurrentFireflyCap != 12)
        {
            failures.Add($"V4_ADAPTIVE_DEGRADATION step-down sequence mismatch: got '{stepDownSeq}' (tier={echoDoor.AdaptiveQualityTier}, cap={echoDoor.CurrentFireflyCap}), expected '48->32->20->12'.");
            ok = false;
        }
        if (echoDoor.Door4LightCount != 7 || !echoDoor.IsDoor4Open || echoDoor.Door4Progress01 < 0.99f)
        {
            failures.Add($"V4_ADAPTIVE_DEGRADATION disturbed Door 4 state at Tier 3: lights={echoDoor.Door4LightCount}/7, open={echoDoor.IsDoor4Open}, progress={echoDoor.Door4Progress01:F2}.");
            ok = false;
        }
        if (!(tierFireflyTris[0] > tierFireflyTris[1] && tierFireflyTris[1] > tierFireflyTris[2] && tierFireflyTris[2] > tierFireflyTris[3] && tierFireflyTris[3] > 0))
        {
            failures.Add($"V4_ADAPTIVE_DEGRADATION non-degenerate firefly tris did not strictly decrease across tiers: [{string.Join(", ", tierFireflyTris)}].");
            ok = false;
        }

        // 3. Hysteresis deadband hold: 18.0 ms (> 16.0 ms Tier 3 recover ceiling) for 4.0s must NOT bounce to Tier 2
        echoDoor.SetSyntheticFrameTimeMs(18.0f);
        for (int f = 0; f < 240; f++) // 4.0s
        {
            echoDoor.StepDeterministicForVerification(dt, 2, stress48Fireflies: true, emitAdaptiveTelemetry: true);
        }
        if (echoDoor.AdaptiveQualityTier != 3 || echoDoor.ActiveFireflyRenderCount != 12)
        {
            failures.Add($"V4_ADAPTIVE_DEGRADATION failed hysteresis deadband at 18.0ms: tier={echoDoor.AdaptiveQualityTier}, rendered={echoDoor.ActiveFireflyRenderCount}.");
            ok = false;
        }

        // 4. Full hysteresis recovery under sustained 9.0 ms frame time: 12 -> 20 -> 32 -> 48
        var recoverCaps = new List<int> { echoDoor.ActiveFireflyRenderCount };
        var recoverTimes = new List<float>();
        echoDoor.SetSyntheticFrameTimeMs(9.0f);
        prevTier = echoDoor.AdaptiveQualityTier;
        lastTransitionTime = 0f;
        simTime = 0f;
        for (int f = 0; f < 720; f++) // up to 12.0s
        {
            simTime += dt;
            echoDoor.StepDeterministicForVerification(dt, 2, stress48Fireflies: true, emitAdaptiveTelemetry: true);
            if (echoDoor.AdaptiveQualityTier != prevTier)
            {
                int curTier = echoDoor.AdaptiveQualityTier;
                float dwell = simTime - lastTransitionTime;
                recoverTimes.Add(simTime);
                recoverCaps.Add(echoDoor.ActiveFireflyRenderCount);
                if (dwell < 2.98f)
                {
                    failures.Add($"V4_ADAPTIVE_DEGRADATION recovery {prevTier}->{curTier} happened too early ({dwell:F2}s < 3.00s).");
                    ok = false;
                }
                prevTier = curTier;
                lastTransitionTime = simTime;
                if (curTier == 0) break;
            }
        }

        string recoverSeq = string.Join("->", recoverCaps);
        if (recoverSeq != "12->20->32->48" || echoDoor.AdaptiveQualityTier != 0 || echoDoor.CurrentFireflyCap != 48 || echoDoor.ActiveFireflyRenderCount != 48)
        {
            failures.Add($"V4_ADAPTIVE_DEGRADATION recovery sequence mismatch: got '{recoverSeq}' (tier={echoDoor.AdaptiveQualityTier}, rendered={echoDoor.ActiveFireflyRenderCount}), expected '12->20->32->48'.");
            ok = false;
        }

        // 5. Strict 0 B GC verification across ENTIRE 48->32->20->12->20->32->48 cycle (governor + mesh collapse)
        echoDoor.ApplySnapDoor4Live48();
        for (int w = 0; w < 5; w++)
        {
            echoDoor.StepDeterministicForVerification(dt, 2, stress48Fireflies: true, emitAdaptiveTelemetry: false);
        }

        bool reachedTier3ZeroGc = false;
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        echoDoor.SetSyntheticFrameTimeMs(24.0f);
        for (int f = 0; f < 320; f++) // 5.33s -> steps 48->32->20->12
        {
            echoDoor.StepDeterministicForVerification(dt, 2, stress48Fireflies: true, emitAdaptiveTelemetry: false);
            if (echoDoor.AdaptiveQualityTier == 3) reachedTier3ZeroGc = true;
        }
        echoDoor.SetSyntheticFrameTimeMs(9.0f);
        for (int f = 0; f < 640; f++) // 10.67s -> recovers 12->20->32->48
        {
            echoDoor.StepDeterministicForVerification(dt, 2, stress48Fireflies: true, emitAdaptiveTelemetry: false);
        }
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        totalCycleAllocBytes = Math.Max(0L, allocAfter - allocBefore);
        echoDoor.SetSyntheticFrameTimeMs(0f);

        if (!reachedTier3ZeroGc || echoDoor.AdaptiveQualityTier != 0 || echoDoor.ActiveFireflyRenderCount != 48)
        {
            failures.Add($"V4_ADAPTIVE_DEGRADATION zero-GC cycle failed state check: reachedTier3={reachedTier3ZeroGc}, finalTier={echoDoor.AdaptiveQualityTier}, rendered={echoDoor.ActiveFireflyRenderCount}.");
            ok = false;
        }
        if (totalCycleAllocBytes > 0)
        {
            failures.Add($"V4_ADAPTIVE_DEGRADATION detected {totalCycleAllocBytes} B managed allocation across full 960-frame degrade+recover cycle (budget = 0 B).");
            ok = false;
        }

        var tSb = new StringBuilder();
        tSb.Append("{");
        tSb.Append($"\"passed\":{(ok ? "true" : "false")},");
        tSb.Append($"\"stepDownSequence\":\"{stepDownSeq}\",");
        tSb.Append($"\"recoverySequence\":\"{recoverSeq}\",");
        tSb.Append($"\"zeroGcCycleFrames\":960,");
        tSb.Append($"\"zeroGcCycleAllocBytes\":{totalCycleAllocBytes},");
        tSb.Append("\"stepDownTimesSec\":[");
        for (int i = 0; i < stepDownTimes.Count; i++)
        {
            if (i > 0) tSb.Append(",");
            tSb.Append(stepDownTimes[i].ToString("F2", CultureInfo.InvariantCulture));
        }
        tSb.Append("],\"recoveryTimesSec\":[");
        for (int i = 0; i < recoverTimes.Count; i++)
        {
            if (i > 0) tSb.Append(",");
            tSb.Append(recoverTimes[i].ToString("F2", CultureInfo.InvariantCulture));
        }
        tSb.Append("],\"tiers\":[");
        string[] tierNames = { "Tier0_Full", "Tier1_High", "Tier2_Balanced", "Tier3_Safe" };
        for (int t = 0; t < LimenEchoAndFourthDoor.AdaptiveTierCount; t++)
        {
            if (t > 0) tSb.Append(",");
            float savingsPct = tierFireflyTris[0] > 0 ? (1.0f - (float)tierFireflyTris[t] / tierFireflyTris[0]) * 100.0f : 0f;
            tSb.Append(string.Format(CultureInfo.InvariantCulture,
                "{{\"tier\":{0},\"name\":\"{1}\",\"fireflyCap\":{2},\"trailPoints\":{3},\"activeFireflyTris\":{4},\"activeDynamicMeshTris\":{5},\"fireflyTriReductionPct\":{6:F1}",
                t, tierNames[t],
                LimenEchoAndFourthDoor.GetFireflyCapForTier(t),
                LimenEchoAndFourthDoor.GetTrailPointsForTier(t),
                tierFireflyTris[t],
                tierTotalActiveTris[t],
                savingsPct));
            tSb.Append("}");
        }
        tSb.Append("]}");
        tierAuditJson = tSb.ToString();

        Debug.Log($"[LIMEN_V4_VERIFIER] V4_ADAPTIVE_DEGRADATION: passed={ok}, stepDown={stepDownSeq}, recover={recoverSeq}, fireflyTris=[{string.Join("/", tierFireflyTris)}], cycleAllocB={totalCycleAllocBytes}");
        return ok;
    }

    // =========================================================================
    // STATIC MOBILE GPU HEADROOM AUDITOR (EXPORTS Logs/limen-gpu-budget-audit.json)
    // =========================================================================
    private static string CaptureGpuStateAuditJson(string stateLabel, LimenEchoAndFourthDoor echoDoor)
    {
        var renderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        int activeRenderers = 0;
        int estimatedDrawCalls = 0;
        int totalVerts = 0;
        int totalTris = 0;
        int opaqueCount = 0;
        int portalStencilCount = 0;
        int alphaTransparentCount = 0;
        int additiveCount = 0;
        int alphaTransparentTris = 0;
        int additiveTris = 0;
        int nonStereoRendererCount = 0;

        var uniqueMaterials = new HashSet<Material>();
        var uniqueShaders = new HashSet<string>();
        var srpBatchGroups = new HashSet<string>();
        var uniqueTextures = new HashSet<Texture>();
        var transparentDetails = new List<string>();

        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (!r.enabled) continue;
            activeRenderers++;

            int rVerts = 0;
            int rTris = 0;
            int subMeshes = 1;
            if (r is MeshRenderer && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
            {
                Mesh m = mf.sharedMesh;
                rVerts = m.vertexCount;
                subMeshes = Mathf.Max(1, m.subMeshCount);
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    rTris += (int)(m.GetIndexCount(sm) / 3);
                }
            }
            totalVerts += rVerts;
            totalTris += rTris;

            Material[] mats = r.sharedMaterials;
            if (mats == null || mats.Length == 0)
            {
                estimatedDrawCalls += subMeshes;
                continue;
            }

            bool classifiedTransparent = false;
            bool classifiedAdditive = false;
            bool classifiedPortal = false;
            int matCount = Mathf.Min(mats.Length, subMeshes);
            for (int mIdx = 0; mIdx < matCount; mIdx++)
            {
                Material mat = mats[mIdx];
                if (mat == null) { estimatedDrawCalls++; continue; }
                uniqueMaterials.Add(mat);

                int passCount = Mathf.Max(1, mat.passCount);
                estimatedDrawCalls += passCount;

                string shaderName = mat.shader != null ? mat.shader.name : "Missing";
                uniqueShaders.Add(shaderName);
                srpBatchGroups.Add($"{shaderName}@{mat.renderQueue}");

                if (!shaderName.StartsWith("Limen/", StringComparison.Ordinal))
                {
                    nonStereoRendererCount++;
                }

                string[] texProps = mat.GetTexturePropertyNames();
                for (int tp = 0; tp < texProps.Length; tp++)
                {
                    Texture tex = mat.GetTexture(texProps[tp]);
                    if (tex != null) uniqueTextures.Add(tex);
                }

                bool isPortal = shaderName == "Limen/PortalMask" ||
                                shaderName == "Limen/PortalDepthClear" ||
                                shaderName == "Limen/Door4AlcovePortal";
                bool isAdditive = shaderName == "Limen/EchoGlow" ||
                                  shaderName == "Limen/LighthouseBeam" ||
                                  (shaderName == "Limen/Translucent" && mat.HasProperty("_DstBlend") && Mathf.RoundToInt(mat.GetFloat("_DstBlend")) == (int)BlendMode.One);
                bool isTransparent = !isPortal && !isAdditive &&
                                     (mat.renderQueue >= 3000 ||
                                      string.Equals(mat.GetTag("RenderType", false, ""), "Transparent", StringComparison.OrdinalIgnoreCase));

                if (isPortal) classifiedPortal = true;
                else if (isAdditive) classifiedAdditive = true;
                else if (isTransparent) classifiedTransparent = true;

                if (isAdditive || isTransparent)
                {
                    string mode = isAdditive ? "Additive" : "Alpha";
                    int activeTrisForEntry = rTris;
                    if (echoDoor != null && echoDoor.firefliesRenderer == r)
                    {
                        activeTrisForEntry = echoDoor.CountNonDegenerateDynamicTriangles(out _, out _);
                    }
                    transparentDetails.Add(string.Format(CultureInfo.InvariantCulture,
                        "{{\"obj\":\"{0}\",\"shader\":\"{1}\",\"blend\":\"{2}\",\"queue\":{3},\"tris\":{4},\"activeTris\":{5}}}",
                        EscapeJsonString(r.gameObject.name),
                        EscapeJsonString(shaderName),
                        mode,
                        mat.renderQueue,
                        rTris,
                        activeTrisForEntry));
                }
            }

            if (classifiedAdditive) { additiveCount++; additiveTris += rTris; }
            else if (classifiedTransparent) { alphaTransparentCount++; alphaTransparentTris += rTris; }
            else if (classifiedPortal) { portalStencilCount++; }
            else { opaqueCount++; }
        }

        long texVramBytes = 0;
        foreach (Texture tex in uniqueTextures)
        {
            texVramBytes += EstimateTextureVramBytes(tex);
        }
        double texVramMb = texVramBytes / (1024.0 * 1024.0);

        return string.Format(CultureInfo.InvariantCulture,
            "{{\"state\":\"{0}\",\"activeRenderers\":{1},\"estimatedDrawCalls\":{2},\"uniqueMaterials\":{3},\"uniqueShaders\":{4},\"srpBatchGroups\":{5},\"totalVertices\":{6},\"totalTriangles\":{7},\"opaqueRenderers\":{8},\"portalStencilRenderers\":{9},\"alphaTransparentRenderers\":{10},\"additiveRenderers\":{11},\"totalTransparentOrAdditiveRenderers\":{12},\"alphaTransparentTriangles\":{13},\"additiveTriangles\":{14},\"activeTextureCount\":{15},\"activeTextureVramBytes\":{16},\"activeTextureVramMB\":{17:F3},\"allShadersCustomSinglePassMultiview\":{18},\"transparentList\":[{19}]}}",
            EscapeJsonString(stateLabel),
            activeRenderers,
            estimatedDrawCalls,
            uniqueMaterials.Count,
            uniqueShaders.Count,
            srpBatchGroups.Count,
            totalVerts,
            totalTris,
            opaqueCount,
            portalStencilCount,
            alphaTransparentCount,
            additiveCount,
            alphaTransparentCount + additiveCount,
            alphaTransparentTris,
            additiveTris,
            uniqueTextures.Count,
            texVramBytes,
            texVramMb,
            nonStereoRendererCount == 0 ? "true" : "false",
            string.Join(",", transparentDetails));
    }

    private static long EstimateTextureVramBytes(Texture tex)
    {
        if (tex == null) return 0;
        long profiled = Profiler.GetRuntimeMemorySizeLong(tex);
        if (profiled > 0) return profiled;
        long pixels = (long)tex.width * (long)tex.height;
        double mipFactor = (tex is Texture2D t2 && t2.mipmapCount > 1) ? 1.3333 : 1.0;
        return (long)Math.Ceiling(pixels * 4.0 * mipFactor);
    }

    private static void WriteGpuBudgetAuditReport(List<string> gpuStateAudits, string adaptiveTierAuditJson, int verifiedShaders)
    {
        try
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string logsDir = Path.Combine(projectRoot, "Logs");
            Directory.CreateDirectory(logsDir);
            string auditPath = Path.Combine(logsDir, "limen-gpu-budget-audit.json");

            // Inventory all Texture2D assets under Assets/Limen
            string[] texGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Limen" });
            var texEntries = new List<string>();
            long totalProjectTexRuntimeBytes = 0;
            long totalProjectTexUncompressedRgbaBytes = 0;
            for (int i = 0; i < texGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(texGuids[i]);
                Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (t == null) continue;
                long runtimeBytes = EstimateTextureVramBytes(t);
                double mipFactor = t.mipmapCount > 1 ? 1.3333 : 1.0;
                long rgbaBytes = (long)Math.Ceiling((long)t.width * (long)t.height * 4.0 * mipFactor);
                totalProjectTexRuntimeBytes += runtimeBytes;
                totalProjectTexUncompressedRgbaBytes += rgbaBytes;
                texEntries.Add(string.Format(CultureInfo.InvariantCulture,
                    "{{\"path\":\"{0}\",\"width\":{1},\"height\":{2},\"format\":\"{3}\",\"mipmaps\":{4},\"runtimeVramBytes\":{5},\"rgba32UpperBytes\":{6}}}",
                    EscapeJsonString(path), t.width, t.height, EscapeJsonString(t.format.ToString()), t.mipmapCount, runtimeBytes, rgbaBytes));
            }

            // Inventory URP pipeline config
            var mobileUrp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
            bool hdr = mobileUrp != null && mobileUrp.supportsHDR;
            int msaa = mobileUrp != null ? mobileUrp.msaaSampleCount : 0;
            float renderScale = mobileUrp != null ? mobileUrp.renderScale : 1f;
            bool srpBatcher = mobileUrp != null && mobileUrp.useSRPBatcher;
            bool depthTex = mobileUrp != null && mobileUrp.supportsCameraDepthTexture;
            bool opaqueTex = mobileUrp != null && mobileUrp.supportsCameraOpaqueTexture;

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"version\": \"6.0.0\",");
            sb.AppendLine($"  \"targetDevice\": \"PICO Space Pro (SM8850P / Adreno 830 class, 90Hz = 11.1ms)\",");
            sb.AppendLine($"  \"verifiedSinglePassMultiviewShaders\": {verifiedShaders},");
            sb.AppendLine("  \"pipeline\": {");
            sb.AppendLine($"    \"stereoRenderMode\": \"SinglePassMultiview\",");
            sb.AppendLine($"    \"hdr\": {(hdr ? "true" : "false")},");
            sb.AppendLine($"    \"msaa\": {msaa},");
            sb.AppendLine($"    \"renderScale\": {renderScale.ToString("F2", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"    \"srpBatcher\": {(srpBatcher ? "true" : "false")},");
            sb.AppendLine($"    \"cameraDepthTexture\": {(depthTex ? "true" : "false")},");
            sb.AppendLine($"    \"cameraOpaqueTexture\": {(opaqueTex ? "true" : "false")},");
            sb.AppendLine("    \"realtimeShadows\": false,");
            sb.AppendLine("    \"postProcessing\": false");
            sb.AppendLine("  },");
            sb.AppendLine("  \"projectTextures\": {");
            sb.AppendLine($"    \"count\": {texEntries.Count},");
            sb.AppendLine($"    \"totalRuntimeVramBytes\": {totalProjectTexRuntimeBytes},");
            sb.AppendLine($"    \"totalRuntimeVramMB\": {(totalProjectTexRuntimeBytes / (1024.0 * 1024.0)).ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"    \"totalRgba32UpperBytes\": {totalProjectTexUncompressedRgbaBytes},");
            sb.AppendLine($"    \"totalRgba32UpperMB\": {(totalProjectTexUncompressedRgbaBytes / (1024.0 * 1024.0)).ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"    \"items\": [{string.Join(", ", texEntries)}]");
            sb.AppendLine("  },");
            sb.AppendLine($"  \"adaptiveGovernor\": {adaptiveTierAuditJson},");
            sb.AppendLine("  \"states\": [");
            for (int i = 0; i < gpuStateAudits.Count; i++)
            {
                string comma = (i + 1 < gpuStateAudits.Count) ? "," : "";
                sb.AppendLine("    " + gpuStateAudits[i] + comma);
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            File.WriteAllText(auditPath, sb.ToString());
            Debug.Log($"[LIMEN_V4_VERIFIER] Wrote static Mobile GPU budget audit -> {auditPath} ({gpuStateAudits.Count} states, {texEntries.Count} project textures)");
        }
        catch (Exception ex)
        {
            Debug.LogWarning("[LIMEN_V4_VERIFIER] Failed to write GPU budget audit JSON: " + ex.Message);
        }
    }

    private static string EscapeJsonString(string s)
    {
        return string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
    }

    private static void WriteJsonReport(
        List<string> failures, List<string> stateMetrics,
        int peakRenderers, int verifiedShaders, int saveCasesPassed, int manifestsChecked,
        bool plaqueWordlessOk, bool vig3GuardOk, float maxFinaleDriftFrames,
        bool v4ProtoOk, float maxPosErrMm, float maxQuatErr,
        bool v4OfflineDoor4Ok, int v4StarlightStars,
        bool v4Fireflies48ZeroGcOk, long v4FirefliesAllocBytes,
        bool v4ToggleOffParityOk, bool v4FailoverOk,
        bool v4AdaptiveDegradationOk, long v4AdaptiveAllocBytes)
    {
        try
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string logsDir = Path.Combine(projectRoot, "Logs");
            Directory.CreateDirectory(logsDir);
            string reportPath = Path.Combine(logsDir, "limen-v2-verifier-report.json");

            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine($"  \"version\": \"6.0.0\",");
            sb.AppendLine($"  \"passed\": {(failures.Count == 0 ? "true" : "false")},");
            sb.AppendLine($"  \"peakActiveRenderers\": {peakRenderers},");
            sb.AppendLine($"  \"rendererBudget\": {MaxActiveRenderersBudget},");
            sb.AppendLine($"  \"verifiedStereoShaders\": {verifiedShaders},");
            sb.AppendLine($"  \"plaqueWordlessVerified\": {(plaqueWordlessOk ? "true" : "false")},");
            sb.AppendLine($"  \"vig3ClippedWhiteGuardPassed\": {(vig3GuardOk ? "true" : "false")},");
            sb.AppendLine($"  \"finaleDeterminismRuns\": {FinaleDeterminismRuns},");
            sb.AppendLine($"  \"finaleTimingMaxDriftFrames\": {maxFinaleDriftFrames.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"v4ProtocolRoundtripPassed\": {(v4ProtoOk ? "true" : "false")},");
            sb.AppendLine($"  \"v4ProtocolMaxPosErrMm\": {maxPosErrMm.ToString("F3", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"v4ProtocolMaxQuatErr\": {maxQuatErr.ToString("F5", CultureInfo.InvariantCulture)},");
            sb.AppendLine($"  \"v4OfflineDoor4OpensPassed\": {(v4OfflineDoor4Ok ? "true" : "false")},");
            sb.AppendLine($"  \"v4StarlightStarsCount\": {v4StarlightStars},");
            sb.AppendLine($"  \"v4Fireflies48ZeroGcPassed\": {(v4Fireflies48ZeroGcOk ? "true" : "false")},");
            sb.AppendLine($"  \"v4Fireflies48AllocBytes\": {v4FirefliesAllocBytes},");
            sb.AppendLine($"  \"v4ToggleOffParityPassed\": {(v4ToggleOffParityOk ? "true" : "false")},");
            sb.AppendLine($"  \"v4MultiOriginFailoverPassed\": {(v4FailoverOk ? "true" : "false")},");
            sb.AppendLine($"  \"v4AdaptiveDegradationPassed\": {(v4AdaptiveDegradationOk ? "true" : "false")},");
            sb.AppendLine($"  \"v4AdaptiveDegradationAllocBytes\": {v4AdaptiveAllocBytes},");
            sb.AppendLine($"  \"saveTestsPassed\": {saveCasesPassed},");
            sb.AppendLine($"  \"manifestsChecked\": {manifestsChecked},");
            sb.AppendLine($"  \"states\": [{string.Join(", ", stateMetrics)}],");
            sb.AppendLine($"  \"failureCount\": {failures.Count}");
            sb.AppendLine("}");
            File.WriteAllText(reportPath, sb.ToString());
        }
        catch
        {
            // Non-fatal if Logs directory is read-only
        }
    }
}
#endif
