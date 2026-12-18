#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using Limen;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace LimenEditorUnused { }

public static class LimenSceneBuilder
{
    private const string ScenePath = "Assets/Scenes/LimenMain.unity";
    private const string BaseScenePath = "Assets/Scenes/SampleScene.unity";
    private const string MeshDir = "Assets/Limen/Generated/Meshes";
    private const string HeroMeshDir = "Assets/Limen/Editor/HeroMeshes";
    private const string MatDir = "Assets/Limen/Generated/Materials";
    private const string TexDir = "Assets/Limen/Generated/Textures";
    private const string PbrTexDir = "Assets/Limen/Textures";
    private const string AppIconPath = "Assets/Limen/Generated/AppIcon_1024.png";
    private const string DefaultApkPath = "Builds/p2-limen-debug.apk";

    private static readonly string[] RequiredShaderNames =
    {
        "Limen/TriTone",
        "Limen/PortalMask",
        "Limen/PortalDepthClear",
        "Limen/SkyFog",
        "Limen/GridBackside",
        "Limen/WaterMirror",
        "Limen/Translucent",
        "Limen/StickyNote",
        "Limen/MissingShader",
        "Limen/SkyHand",
        "Limen/SkyHandDepth",
        "Limen/TowerWindowGrid",
        "Limen/TitleCard",
        "Limen/LighthouseBeam",
        "Limen/Blackout",
        "Limen/Door4Arch",
        "Limen/Door4AlcovePortal",
        "Limen/EchoGlow"
    };

    [MenuItem("LIMEN/1. Build Scene Only")]
    public static void BuildSceneOnly()
    {
        Debug.Log("[LIMEN] === BuildSceneOnly START (Director's Cut) ===");
        EnforceProjectAndUrpSettings();
        EnsureDirectories();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Scene scene = EditorSceneManager.OpenScene(BaseScenePath, OpenSceneMode.Single);

        DestroyRootIfExists(scene, "Directional Light");
        DestroyRootIfExists(scene, "Global Volume");
        DestroyRootIfExists(scene, "LimenRoot");

        RenderSettings.skybox = null;
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = LimenPalette.Hex("#364152");

        GameObject xrOriginObj = FindRootObject(scene, "XR Origin (VR)");
        if (xrOriginObj == null)
        {
            throw new InvalidOperationException("Missing 'XR Origin (VR)' in SampleScene.unity!");
        }
        xrOriginObj.transform.position = new Vector3(0f, 0f, -1.55f);
        xrOriginObj.transform.rotation = Quaternion.identity;

        Camera mainCam = xrOriginObj.GetComponentInChildren<Camera>(true);
        if (mainCam == null)
        {
            throw new InvalidOperationException("Missing Main Camera under XR Origin (VR)!");
        }
        mainCam.clearFlags = CameraClearFlags.SolidColor;
        Color bg = LimenPalette.Hex("#263047");
        bg.a = 0f;
        mainCam.backgroundColor = bg;
        mainCam.allowHDR = false;
        mainCam.allowMSAA = true;
        mainCam.nearClipPlane = 0.03f;
        mainCam.farClipPlane = 1000f;

        var camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
        if (camData == null) camData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = false;
        camData.antialiasing = AntialiasingMode.None;

        GameObject limenRoot = new GameObject("LimenRoot");
        var portalCtrl = limenRoot.AddComponent<LimenPortalController>();
        var worldMgr = limenRoot.AddComponent<LimenWorldManager>();
        var audioSynth = limenRoot.AddComponent<ProceduralAudioSynth>();
        var keepsakeMatrix = limenRoot.AddComponent<LimenKeepsakeMatrix>();
        var threeScaleHand = limenRoot.AddComponent<LimenThreeScaleHand>();
        var keepsakePlaque = limenRoot.AddComponent<LimenKeepsakePlaque>();
        var finaleChoreo = limenRoot.AddComponent<LimenFinaleChoreographer>();
        var relayClient = limenRoot.AddComponent<LimenEchoRelayClient>();
        var echoFourthDoor = limenRoot.AddComponent<LimenEchoAndFourthDoor>();
        var probeRig = limenRoot.AddComponent<LimenProbeAndFakeRig>();

        portalCtrl.hmdCamera = mainCam.transform;
        portalCtrl.audioSynth = audioSynth;

        worldMgr.portalController = portalCtrl;
        worldMgr.audioSynth = audioSynth;
        worldMgr.keepsakeMatrix = keepsakeMatrix;
        worldMgr.threeScaleHand = threeScaleHand;
        worldMgr.keepsakePlaque = keepsakePlaque;
        worldMgr.finaleChoreographer = finaleChoreo;
        worldMgr.echoAndFourthDoor = echoFourthDoor;
        worldMgr.xrOrigin = xrOriginObj.transform;
        worldMgr.hmdCamera = mainCam.transform;

        threeScaleHand.hmdCamera = mainCam.transform;
        keepsakePlaque.audioSynth = audioSynth;
        finaleChoreo.audioSynth = audioSynth;
        finaleChoreo.threeScaleHand = threeScaleHand;

        echoFourthDoor.portalController = portalCtrl;
        echoFourthDoor.worldManager = worldMgr;
        echoFourthDoor.audioSynth = audioSynth;
        echoFourthDoor.relayClient = relayClient;
        echoFourthDoor.hmdCamera = mainCam.transform;

        // 1-renderer stereo camera-attached Blackout Overlay (inactive except during exact 0.50s finale silence cut!)
        Transform oldBlackout = mainCam.transform.Find("FinaleBlackoutOverlay");
        if (oldBlackout != null) UnityEngine.Object.DestroyImmediate(oldBlackout.gameObject);
        Mesh blackoutMesh = SaveMesh(ProceduralGeometry.CreatePortalQuad(1.2f, 1.2f, "Mesh_PortalQuad_Blackout"), "Mesh_PortalQuad_Blackout");
        Material matBlackout = CreateBlackoutMat("Mat_FinaleBlackout");
        GameObject blackoutObj = CreateMeshObject("FinaleBlackoutOverlay", mainCam.transform, blackoutMesh, matBlackout, new Vector3(0f, -0.6f, 0.14f), Quaternion.identity);
        blackoutObj.SetActive(false);
        finaleChoreo.blackoutOverlayQuad = blackoutObj;
        finaleChoreo.blackoutMaterial = matBlackout;

        probeRig.portalController = portalCtrl;
        probeRig.worldManager = worldMgr;
        probeRig.threeScaleHand = threeScaleHand;
        probeRig.echoAndFourthDoor = echoFourthDoor;
        probeRig.relayClient = relayClient;
        probeRig.xrOrigin = xrOriginObj.transform;
        probeRig.cameraOffset = mainCam.transform.parent;
        probeRig.hmdCamera = mainCam.transform;

        Material maskMat1 = CreatePortalMaskMat("Mat_PortalMask_Ref1", 1, false);
        Material clearMat1 = CreatePortalMaskMat("Mat_PortalClear_Ref1", 1, true);
        Material maskMat2 = CreatePortalMaskMat("Mat_PortalMask_Ref2", 2, false);
        Material clearMat2 = CreatePortalMaskMat("Mat_PortalClear_Ref2", 2, true);
        Material maskMat3 = CreatePortalMaskMat("Mat_PortalMask_Ref3", 3, false);
        Material clearMat3 = CreatePortalMaskMat("Mat_PortalClear_Ref3", 3, true);
        Material maskMatReturn = CreatePortalMaskMat("Mat_PortalMask_ReturnRef4", 4, false);
        Material clearMatReturn = CreatePortalMaskMat("Mat_PortalClear_ReturnRef4", 4, true);

        // Door 1 is wider & closer (1.42m x 2.32m) so it occupies >=22% of Hub viewport width!
        Mesh door1QuadMesh = SaveMesh(ProceduralGeometry.CreatePortalQuad(1.42f, 2.32f, "Mesh_PortalQuad_Door1"), "Mesh_PortalQuad_Door1");
        Mesh portalQuadMesh = SaveMesh(ProceduralGeometry.CreatePortalQuad(1.16f, 2.20f, "Mesh_PortalQuad"), "Mesh_PortalQuad");
        Mesh skySphereMesh = SaveMesh(ProceduralGeometry.CreateSkySphere(440f, 18, 32, "Mesh_SkySphere"), "Mesh_SkySphere");

        Mesh skyHandMesh;
        Vector3 skyHandIndexTipLocal;
        string heroSkyHandPath = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), HeroMeshDir, "Hero_ColossusSkyHand.lmesh");
        if (File.Exists(heroSkyHandPath))
        {
            skyHandMesh = LoadHeroMeshFromBinary("Hero_ColossusSkyHand.lmesh", "Mesh_ColossusSkyHand", applySkyHandShading: true);
            skyHandIndexTipLocal = ProceduralGeometry.HeroSkyHandIndexTipLocal;
        }
        else
        {
            Debug.LogWarning("[LIMEN] Hero_ColossusSkyHand.lmesh not found; using high-res smooth procedural SkyHand fallback.");
            skyHandMesh = SaveMesh(ProceduralGeometry.CreateSculptedSkyHand("Mesh_ColossusSkyHand"), "Mesh_ColossusSkyHand");
            skyHandIndexTipLocal = ProceduralGeometry.FallbackSkyHandIndexTipLocal;
        }
        worldMgr.creatorHandIndexTipLocal = skyHandIndexTipLocal;
        finaleChoreo.creatorHandIndexTipLocal = skyHandIndexTipLocal;

        BuildAtticHub(
            limenRoot.transform, portalCtrl, worldMgr, audioSynth, threeScaleHand, keepsakePlaque, finaleChoreo, echoFourthDoor,
            door1QuadMesh, portalQuadMesh, skySphereMesh, skyHandMesh,
            maskMat1, clearMat1, maskMat2, clearMat2, maskMat3, clearMat3, maskMatReturn, clearMatReturn);

        BuildWorld1ColossusCity(limenRoot.transform, portalCtrl, worldMgr, audioSynth, keepsakeMatrix, threeScaleHand, skySphereMesh, skyHandMesh);
        BuildWorld2StillSea(limenRoot.transform, portalCtrl, worldMgr, audioSynth, keepsakeMatrix, probeRig, skySphereMesh);
        BuildWorld3Backside(limenRoot.transform, portalCtrl, worldMgr, audioSynth, keepsakeMatrix, probeRig, skySphereMesh);

        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
        {
            throw new InvalidOperationException("Failed to save scene to " + ScenePath);
        }

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ScenePath, true)
        };
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        Debug.Log("[LIMEN] === BuildSceneOnly COMPLETE: " + ScenePath + " ===");
    }

    [MenuItem("LIMEN/2. Validate Project")]
    public static void ValidateProject()
    {
        Debug.Log("[LIMEN] === ValidateProject START ===");
        var failures = new List<string>();

        foreach (string shaderName in RequiredShaderNames)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                failures.Add($"Missing shader: {shaderName}");
                continue;
            }
            if (ShaderUtil.ShaderHasError(shader))
            {
                int msgCount = ShaderUtil.GetShaderMessageCount(shader);
                failures.Add($"Shader compilation error in {shaderName} ({msgCount} messages)");
            }
        }

        ValidateUrpAsset("Assets/Settings/Mobile_RPAsset.asset", failures);
        ValidateUrpAsset("Assets/Settings/PC_RPAsset.asset", failures);

        string pkgId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        if (pkgId != "com.oliverluo.limen")
            failures.Add($"Expected Android applicationIdentifier 'com.oliverluo.limen', got '{pkgId}'");

        if (EditorBuildSettings.scenes.Length == 0 || EditorBuildSettings.scenes[0].path != ScenePath)
            failures.Add($"EditorBuildSettings scene 0 must be '{ScenePath}'");

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        var filters = UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int solidCount = 0;
        int bareCubeViolations = 0;
        foreach (MeshFilter mf in filters)
        {
            Mesh m = mf.sharedMesh;
            if (m == null)
            {
                failures.Add($"Null mesh on {mf.gameObject.name}");
                continue;
            }
            if (string.Equals(m.name, "Cube", StringComparison.OrdinalIgnoreCase) && m.vertexCount == 24)
            {
                bareCubeViolations++;
                failures.Add($"Bare Unity Cube detected on {mf.gameObject.name}");
            }
            bool isSpecialQuadOrDecal = m.name.Contains("PortalQuad") || m.name.Contains("ContactShadow") || m.name.Contains("TitleCardQuad") || m.name.Contains("DynamicPlaceholder");
            if (!isSpecialQuadOrDecal)
            {
                solidCount++;
                if (m.vertexCount <= 24)
                {
                    failures.Add($"Low-vert non-chamfered mesh '{m.name}' ({m.vertexCount} verts) on {mf.gameObject.name}");
                }
            }
        }

        var activeRenderers = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        if (activeRenderers.Length > 96)
        {
            failures.Add($"Too many active renderers: {activeRenderers.Length} (limit <= 96)");
        }

        if (RenderSettings.skybox != null)
        {
            failures.Add("RenderSettings.skybox must be null (no default Unity Skybox)");
        }

        Texture2D appIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
        if (appIcon == null || appIcon.width != 1024 || appIcon.height != 1024)
        {
            failures.Add($"Missing or invalid 1024x1024 app icon at {AppIconPath}");
        }
        Texture2D[] defaultIcons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
        if (defaultIcons == null || defaultIcons.Length == 0 || defaultIcons[0] == null)
        {
            failures.Add("Default PlayerSettings icon is not assigned!");
        }

        Debug.Log($"[LIMEN] Validation Metrics: Shaders={RequiredShaderNames.Length}, ChamferedSolids={solidCount}, ActiveRenderers={activeRenderers.Length}, BareCubes={bareCubeViolations}");

        if (failures.Count > 0)
        {
            foreach (string f in failures) Debug.LogError("[LIMEN VALIDATION FAIL] " + f);
            throw new InvalidOperationException($"LIMEN project validation failed with {failures.Count} error(s).");
        }

        Debug.Log("[LIMEN] === ValidateProject PASSED (0 errors) ===");
    }

    [MenuItem("LIMEN/3. Build Scene + Validate + Export Android APK")]
    public static void BuildAndExportApk()
    {
        BuildSceneOnly();
        ValidateProject();
        LimenV2Verifier.RunAll();

        string outputPath = ResolveOutputPath();
        string outDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outDir) && !Directory.Exists(outDir))
        {
            Directory.CreateDirectory(outDir);
        }

        Debug.Log("[LIMEN] Starting Android APK build -> " + outputPath);
        EditorUserBuildSettings.buildAppBundle = false;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = outputPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        Debug.Log($"[LIMEN] Build Result: {summary.result}, Size={summary.totalSize} bytes, Time={summary.totalTime.TotalSeconds:F1}s, Errors={summary.totalErrors}, Warnings={summary.totalWarnings}");

        if (summary.result != BuildResult.Succeeded)
        {
            throw new InvalidOperationException($"Android APK build failed: {summary.result} (errors={summary.totalErrors})");
        }

        if (!File.Exists(outputPath) || new FileInfo(outputPath).Length == 0)
        {
            throw new InvalidOperationException("APK output missing or empty at " + outputPath);
        }

        Debug.Log("[LIMEN] === BuildAndExportApk SUCCEEDED: " + outputPath + " ===");
    }

    public static void BuildScene() => BuildSceneOnly();

    public static void BuildSceneAndApk() => BuildAndExportApk();

    // =========================================================================
    // SETTINGS & VALIDATION HELPERS
    // =========================================================================
    private static void EnforceProjectAndUrpSettings()
    {
        PlayerSettings.companyName = "OliverLuo";
        PlayerSettings.productName = "LIMEN";
        PlayerSettings.bundleVersion = "6.0.0";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.oliverluo.limen");
        PlayerSettings.Android.bundleVersionCode = 6;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
        EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

        ConfigureUrpAsset("Assets/Settings/Mobile_RPAsset.asset", renderScale: 0.80f, msaa: 2);
        ConfigureUrpAsset("Assets/Settings/PC_RPAsset.asset", renderScale: 1.0f, msaa: 4);
        ConfigureRendererAsset("Assets/Settings/Mobile_Renderer.asset");
        ConfigureRendererAsset("Assets/Settings/PC_Renderer.asset");
        ConfigureAppIcon();
        AssetDatabase.SaveAssets();
    }

    private static void ConfigureAppIcon()
    {
        if (!File.Exists(AppIconPath))
        {
            Debug.LogWarning($"[LIMEN] App icon missing at {AppIconPath}");
            return;
        }

        AssetDatabase.ImportAsset(AppIconPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(AppIconPath) as TextureImporter;
        if (importer != null)
        {
            bool changed =
                importer.textureType != TextureImporterType.Default ||
                !importer.sRGBTexture ||
                importer.mipmapEnabled ||
                importer.maxTextureSize != 1024 ||
                importer.textureCompression != TextureImporterCompression.Uncompressed ||
                importer.npotScale != TextureImporterNPOTScale.None;

            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        Texture2D iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconPath);
        if (iconTex == null)
        {
            throw new InvalidOperationException($"Failed to load app icon Texture2D at {AppIconPath}");
        }

        // Default icon across all platforms (NamedBuildTarget.Unknown)
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { iconTex }, IconKind.Any);

        // Android IconKind.Any
        int[] anySizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Android, IconKind.Any);
        if (anySizes != null && anySizes.Length > 0)
        {
            var anyIcons = new Texture2D[anySizes.Length];
            for (int i = 0; i < anyIcons.Length; i++) anyIcons[i] = iconTex;
            PlayerSettings.SetIcons(NamedBuildTarget.Android, anyIcons, IconKind.Any);
        }

        // Android PlatformIcons: Adaptive + Round + Legacy so every Android/PICO launcher slot uses our original icon
#pragma warning disable CS0618
        SetAndroidPlatformIconKind(AndroidPlatformIconKind.Adaptive, iconTex);
        SetAndroidPlatformIconKind(AndroidPlatformIconKind.Round, iconTex);
        SetAndroidPlatformIconKind(AndroidPlatformIconKind.Legacy, iconTex);
#pragma warning restore CS0618

        Debug.Log($"[LIMEN] Configured original 1024x1024 app icon ({AppIconPath}) for Default + Android Adaptive/Round/Legacy.");
    }

    private static void SetAndroidPlatformIconKind(PlatformIconKind kind, Texture2D iconTex)
    {
        PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
        if (icons == null || icons.Length == 0) return;
        for (int i = 0; i < icons.Length; i++)
        {
            int layers = Mathf.Max(1, icons[i].maxLayerCount);
            for (int layer = 0; layer < layers; layer++)
            {
                icons[i].SetTexture(iconTex, layer);
            }
        }
        PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
    }

    private static void ConfigureUrpAsset(string assetPath, float renderScale, int msaa = 4)
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
        if (urp == null) return;
        urp.supportsHDR = false;
        urp.msaaSampleCount = msaa;
        urp.renderScale = renderScale;
        urp.supportsCameraDepthTexture = false;
        urp.supportsCameraOpaqueTexture = false;

        var so = new SerializedObject(urp);
        var hdrProp = so.FindProperty("m_SupportsHDR");
        if (hdrProp != null) hdrProp.boolValue = false;
        var msaaProp = so.FindProperty("m_MSAA");
        if (msaaProp != null) msaaProp.intValue = msaa;
        var mainShadowProp = so.FindProperty("m_MainLightShadowsSupported");
        if (mainShadowProp != null) mainShadowProp.boolValue = false;
        var anyShadowProp = so.FindProperty("m_AnyShadowsSupported");
        if (anyShadowProp != null) anyShadowProp.boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
    }

    private static void ConfigureRendererAsset(string assetPath)
    {
        var rendererAsset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(assetPath);
        if (rendererAsset == null) return;
        var so = new SerializedObject(rendererAsset);
        var depthPriming = so.FindProperty("m_DepthPrimingMode");
        if (depthPriming != null) depthPriming.intValue = 0;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(rendererAsset);
    }

    private static void ValidateUrpAsset(string assetPath, List<string> failures)
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
        if (urp == null)
        {
            failures.Add($"Missing URP asset: {assetPath}");
            return;
        }
        if (urp.supportsHDR) failures.Add($"HDR MUST be disabled in {assetPath}!");
        if (urp.msaaSampleCount != 2 && urp.msaaSampleCount != 4) failures.Add($"MSAA must be 2x or 4x in {assetPath}, got {urp.msaaSampleCount}x");
    }

    private static string ResolveOutputPath()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "-buildOutput", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(args[i], "-output", StringComparison.OrdinalIgnoreCase))
            {
                string val = args[i + 1];
                if (!string.IsNullOrEmpty(val)) return Path.GetFullPath(val);
            }
        }
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        return Path.Combine(projectRoot, DefaultApkPath);
    }

    // =========================================================================
    // CHAPTER 0 & FINALE: ATTIC HUB + 3 PORTAL DOORS + COLOSSAL 1:20 BOOKSHELF
    // =========================================================================
    private static void BuildAtticHub(
        Transform parent,
        LimenPortalController portalCtrl,
        LimenWorldManager worldMgr,
        ProceduralAudioSynth audioSynth,
        LimenThreeScaleHand threeScaleHand,
        LimenKeepsakePlaque keepsakePlaque,
        LimenFinaleChoreographer finaleChoreo,
        LimenEchoAndFourthDoor echoFourthDoor,
        Mesh door1QuadMesh,
        Mesh portalQuadMesh,
        Mesh skySphereMesh,
        Mesh skyHandMesh,
        Material mask1, Material clear1,
        Material mask2, Material clear2,
        Material mask3, Material clear3,
        Material maskReturn, Material clearReturn)
    {
        GameObject atticRoot = new GameObject("AtticHub");
        atticRoot.transform.SetParent(parent, false);

        // Load & configure seamless high-res PBR Albedo + Sobel Normal maps for Attic, Rug, Portal Doors & Museum Relics
        Texture2D texFloorAlbedo   = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticFloor_Albedo.png",    isNormalMap: false, maxSize: 1024);
        Texture2D texFloorNormal   = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticFloor_Normal.png",    isNormalMap: true,  maxSize: 512);
        Texture2D texPlasterAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticPlaster_Albedo.png",  isNormalMap: false, maxSize: 1024);
        Texture2D texPlasterNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticPlaster_Normal.png",  isNormalMap: true,  maxSize: 512);
        Texture2D texDoorAlbedo    = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_PortalDoor_Albedo.png",    isNormalMap: false, maxSize: 1024);
        Texture2D texDoorNormal    = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_PortalDoor_Normal.png",    isNormalMap: true,  maxSize: 512);
        Texture2D texRugAlbedo     = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticRug_Albedo.png",      isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texRugNormal     = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticRug_Normal.png",      isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texSandAlbedo    = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_CitySandstone_Albedo.png", isNormalMap: false, maxSize: 512);
        Texture2D texSandNormal    = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_CitySandstone_Normal.png", isNormalMap: true,  maxSize: 512);

        // Hero 3D Relics & Victorian Brass Oil Lantern 512x512 UV-mapped Stereo PBR textures (ASTC_6x6 Albedo+Smoothness, ASTC_5x5 Normal)
        Texture2D texRelic1Albedo  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic1_TowerLantern_Albedo.png", isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texRelic1Normal  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic1_TowerLantern_Normal.png", isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texRelic2Albedo  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic2_StarAstrolabe_Albedo.png", isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texRelic2Normal  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic2_StarAstrolabe_Normal.png", isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texRelic3Albedo  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic3_BronzeCube_Albedo.png",    isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texRelic3Normal  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic3_BronzeCube_Normal.png",    isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texLanternAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticOilLantern_Albedo.png",      isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texLanternNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticOilLantern_Normal.png",      isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texGiantLampAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_GiantBrassLamp_Albedo.png",     isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texGiantLampNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_GiantBrassLamp_Normal.png",     isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texRelicShelfAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_RelicShelfConsole_Albedo.png", isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texRelicShelfNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_RelicShelfConsole_Normal.png", isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texAtticBenchAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticStudyBench_Albedo.png",   isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texAtticBenchNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_AtticStudyBench_Normal.png",   isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texBooksLeftAlbedo  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_GiantBooksLeft_Albedo.png",    isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texBooksLeftNormal  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_GiantBooksLeft_Normal.png",    isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texBooksRightAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_GiantBooksRight_Albedo.png",   isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texBooksRightNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_GiantBooksRight_Normal.png",   isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texBooksFlatAlbedo  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_GiantBooksFlat_Albedo.png",    isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texBooksFlatNormal  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_GiantBooksFlat_Normal.png",    isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);

        Material matPlaster = CreateTriTonePbrMat(
            "Mat_AtticPlaster", LimenPalette.AtticPlaster, LimenPalette.AtticFinaleSky,
            texPlasterAlbedo, texPlasterNormal,
            bumpScale: 0.90f, smoothness: 0.28f,
            albedoGain: new Vector4(1.48f, 1.44f, 1.41f, 0.90f),
            tileScale: new Vector4(0.36f, 0.36f, 0.0f, 0.78f),
            atticLocalLights: 1.0f);
        Material matRug = CreateTriTonePbrMat(
            "Mat_AtticRug", LimenPalette.AtticRug, LimenPalette.AtticFinaleSky,
            texRugAlbedo, texRugNormal,
            bumpScale: 0.85f, smoothness: 0.16f,
            albedoGain: new Vector4(0.76f, 0.74f, 0.72f, 0.88f),
            tileScale: new Vector4(1.0f, 1.0f, 0.0f, 0.45f),
            usePbrMode: 2.0f, atticLocalLights: 1.0f);
        Material matCedar = CreateTriTonePbrMat(
            "Mat_AtticCedar", LimenPalette.AtticCedar, LimenPalette.AtticFinaleSky,
            texFloorAlbedo, texFloorNormal,
            bumpScale: 0.85f, smoothness: 0.24f,
            albedoGain: new Vector4(1.44f, 1.38f, 1.32f, 0.88f),
            tileScale: new Vector4(0.48f, 0.48f, 0.0f, 0.90f),
            atticLocalLights: 1.0f);
        Material matFloor = CreateTriTonePbrMat(
            "Mat_AtticFloor", LimenPalette.AtticFloor, LimenPalette.AtticFinaleSky,
            texFloorAlbedo, texFloorNormal,
            bumpScale: 1.15f, smoothness: 0.44f,
            albedoGain: new Vector4(1.55f, 1.50f, 1.44f, 0.90f),
            tileScale: new Vector4(0.365f, 0.365f, 1.0f, 1.08f),
            atticLocalLights: 1.0f);
        Material matPortalDoor = CreateTriTonePbrMat(
            "Mat_PortalDoorWood", LimenPalette.PlaqueWalnut, LimenPalette.AtticFinaleSky,
            texDoorAlbedo, texDoorNormal,
            bumpScale: 1.20f, smoothness: 0.50f,
            albedoGain: new Vector4(1.85f, 1.80f, 1.72f, 1.05f),
            tileScale: new Vector4(0.52f, 0.52f, 0.0f, 1.22f),
            atticLocalLights: 1.0f);
        Material matAccent = CreateTriToneMat("Mat_AtticAmberAccent", LimenPalette.AtticCedar, LimenPalette.AtticFinaleSky, LimenPalette.WarmAmberSafe, 0.52f, atticLocalLights: 1.0f);
        Material matBrass = CreateTriTonePbrMat(
            "Mat_AtticBrass", LimenPalette.PlaqueBrassLit, LimenPalette.AtticFinaleSky,
            texSandAlbedo, texSandNormal,
            bumpScale: 0.42f, smoothness: 0.64f,
            albedoGain: new Vector4(0.76f, 0.56f, 0.26f, 0.90f),
            tileScale: new Vector4(2.2f, 2.2f, 0.0f, 1.45f),
            emission: LimenPalette.SoftBrass, emissionStrength: 0.16f,
            atticLocalLights: 1.0f);
        Material matRelicPedestalStone = CreateTriTonePbrMat(
            "Mat_RelicPedestalStone", LimenPalette.CityPedestal, LimenPalette.AtticFinaleSky,
            texSandAlbedo, texSandNormal,
            bumpScale: 0.65f, smoothness: 0.44f,
            albedoGain: new Vector4(0.58f, 0.56f, 0.55f, 0.88f),
            tileScale: new Vector4(3.8f, 3.8f, 0.0f, 1.05f),
            atticLocalLights: 1.0f);
        Material matRelic1Sandstone = CreateTriTonePbrMat(
            "Mat_Relic1_Sandstone", LimenPalette.CityPedestal, LimenPalette.AtticFinaleSky,
            texRelic1Albedo, texRelic1Normal,
            bumpScale: 0.85f, smoothness: 0.72f,
            albedoGain: new Vector4(1.12f, 1.10f, 1.08f, 1.00f),
            tileScale: new Vector4(1.0f, 1.0f, 1.25f, 0.95f),
            emission: new Color(1.0f, 0.78f, 0.42f, 1.0f), emissionStrength: 0.22f,
            usePbrMode: 2.0f, atticLocalLights: 1.0f);
        Material matRelic2Obsidian = CreateTriTonePbrMat(
            "Mat_Relic2_Obsidian", LimenPalette.SeaBasalt, LimenPalette.AtticFinaleSky,
            texRelic2Albedo, texRelic2Normal,
            bumpScale: 0.80f, smoothness: 0.68f,
            albedoGain: new Vector4(1.18f, 1.16f, 1.14f, 1.02f),
            tileScale: new Vector4(1.0f, 1.0f, 1.65f, 0.90f),
            emission: new Color(1.0f, 0.88f, 0.58f, 1.0f), emissionStrength: 0.18f,
            usePbrMode: 2.0f, atticLocalLights: 1.0f);
        Material matRelic3BronzeCube = CreateTriTonePbrMat(
            "Mat_Relic3_BronzeCube", LimenPalette.PlaqueWalnut, LimenPalette.AtticFinaleSky,
            texRelic3Albedo, texRelic3Normal,
            bumpScale: 0.85f, smoothness: 0.64f,
            albedoGain: new Vector4(1.88f, 1.84f, 1.92f, 1.12f),
            tileScale: new Vector4(1.0f, 1.0f, 1.55f, 0.95f),
            emission: new Color(1.0f, 0.72f, 1.0f, 1.0f), emissionStrength: 0.26f,
            usePbrMode: 2.0f, atticLocalLights: 1.0f);
        Material matAtticOilLantern = CreateTriTonePbrMat(
            "Mat_AtticOilLantern", LimenPalette.PlaqueBrassLit, LimenPalette.AtticFinaleSky,
            texLanternAlbedo, texLanternNormal,
            bumpScale: 0.85f, smoothness: 0.66f,
            albedoGain: new Vector4(1.16f, 1.14f, 1.10f, 1.05f),
            tileScale: new Vector4(1.0f, 1.0f, 1.78f, 1.05f),
            emission: new Color(1.0f, 0.76f, 0.36f, 1.0f), emissionStrength: 0.32f,
            usePbrMode: 2.0f, atticLocalLights: 1.0f);
        Material matRelicShelfHero = CreateTriTonePbrMat(
            "Mat_RelicShelfConsoleHero", LimenPalette.AtticCedar, LimenPalette.AtticFinaleSky,
            texRelicShelfAlbedo, texRelicShelfNormal,
            bumpScale: 0.85f, smoothness: 0.42f,
            albedoGain: new Vector4(1.22f, 1.16f, 1.10f, 1.02f),
            tileScale: new Vector4(1.0f, 1.0f, 1.12f, 0.96f),
            usePbrMode: 2.0f, atticLocalLights: 1.0f);
        Material matAtticBenchHero = CreateTriTonePbrMat(
            "Mat_AtticStudyBenchHero", LimenPalette.AtticCedar, LimenPalette.AtticFinaleSky,
            texAtticBenchAlbedo, texAtticBenchNormal,
            bumpScale: 0.85f, smoothness: 0.40f,
            albedoGain: new Vector4(1.24f, 1.18f, 1.12f, 1.02f),
            tileScale: new Vector4(1.0f, 1.0f, 1.10f, 0.96f),
            usePbrMode: 2.0f, atticLocalLights: 1.0f);
        Material matSkyFinale = CreateSkyMat("Mat_AtticFinaleSky", LimenPalette.AtticFinaleSky, 0, CompareFunction.Equal);
        // Soft-edged sunbeam cone (_SoftEdgePower=1.75 eliminates any hard cylinder silhouette!)
        Material matSunbeam = CreateTranslucentMat("Mat_AtticSunbeam", LimenPalette.SunbeamColor, new Color(0.95f, 0.85f, 0.62f, 0.55f), 1.8f, 0.35f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, softEdgePower: 1.75f);
        Material matDust = CreateTranslucentMat("Mat_AtticDustMotes", LimenPalette.DustMoteColor, new Color(0.94f, 0.87f, 0.72f, 0.85f), 1.5f, 0.40f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One);
        Material matShadow = CreateTranslucentMat("Mat_AtticContactShadow", new Color(0.14f, 0.17f, 0.24f, 0.85f), Color.clear, 2f, 0f, CullMode.Back, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha);

        // Desaturated (-25% sat) + warm-haze Colossal 1:20 Bookshelf Finale Materials (PBR oak desk + 3 sculpted PBR book-stack heroes!)
        Material matGiantOak = CreateTriTonePbrMat(
            "Mat_GiantShelfOak", LimenPalette.GiantShelfOak, LimenPalette.GiantBackdropFog,
            texFloorAlbedo, texFloorNormal,
            bumpScale: 0.78f, smoothness: 0.38f,
            albedoGain: new Vector4(1.58f, 1.50f, 1.38f, 0.92f),
            tileScale: new Vector4(0.045f, 0.045f, 1.0f, 0.88f));
        Material matBookTeal = CreateTriTonePbrMat(
            "Mat_GiantBooksLeft", LimenPalette.GiantBookOchre, LimenPalette.GiantBackdropFog,
            texBooksLeftAlbedo, texBooksLeftNormal,
            bumpScale: 0.85f, smoothness: 0.36f,
            albedoGain: new Vector4(1.12f, 1.08f, 1.04f, 1.00f),
            tileScale: new Vector4(1.0f, 1.0f, 1.08f, 0.92f),
            usePbrMode: 2.0f);
        Material matBookTerra = CreateTriTonePbrMat(
            "Mat_GiantBooksRight", LimenPalette.GiantBookTeal, LimenPalette.GiantBackdropFog,
            texBooksRightAlbedo, texBooksRightNormal,
            bumpScale: 0.85f, smoothness: 0.36f,
            albedoGain: new Vector4(1.12f, 1.08f, 1.04f, 1.00f),
            tileScale: new Vector4(1.0f, 1.0f, 1.08f, 0.92f),
            usePbrMode: 2.0f);
        Material matBookNavy = CreateTriTonePbrMat(
            "Mat_GiantBooksFlat", LimenPalette.GiantBookTerracotta, LimenPalette.GiantBackdropFog,
            texBooksFlatAlbedo, texBooksFlatNormal,
            bumpScale: 0.85f, smoothness: 0.38f,
            albedoGain: new Vector4(1.14f, 1.10f, 1.06f, 1.00f),
            tileScale: new Vector4(1.0f, 1.0f, 1.08f, 0.94f),
            usePbrMode: 2.0f);
        Material matBookOchre = matBookTeal;
        Material matBookPages = matBookNavy;
        Material matGiantBrass = CreateTriTonePbrMat(
            "Mat_GiantBrassLamp", LimenPalette.PlaqueBrassLit, LimenPalette.GiantBackdropFog,
            texGiantLampAlbedo, texGiantLampNormal,
            bumpScale: 0.85f, smoothness: 0.68f,
            albedoGain: new Vector4(1.12f, 1.08f, 1.02f, 1.04f),
            tileScale: new Vector4(1.0f, 1.0f, 1.50f, 0.96f),
            emission: LimenPalette.SoftBrass, emissionStrength: 0.16f,
            usePbrMode: 2.0f);
        Material matPencilBody = CreateTriTonePbrMat(
            "Mat_GiantPencilBody", LimenPalette.GiantPencilBody, LimenPalette.GiantBackdropFog,
            texFloorAlbedo, texFloorNormal,
            bumpScale: 0.38f, smoothness: 0.56f,
            albedoGain: new Vector4(1.88f, 1.54f, 0.74f, 0.94f),
            tileScale: new Vector4(0.18f, 0.18f, 0.0f, 1.05f));
        Material matPencilWood = CreateTriTonePbrMat(
            "Mat_GiantPencilWood", LimenPalette.GiantPencilWood, LimenPalette.GiantBackdropFog,
            texFloorAlbedo, texFloorNormal,
            bumpScale: 0.62f, smoothness: 0.24f,
            albedoGain: new Vector4(1.78f, 1.56f, 1.24f, 0.92f),
            tileScale: new Vector4(0.28f, 0.28f, 0.0f, 0.78f));

        Texture2D rulerTex = SavePngTexture(ProceduralGeometry.CreateGiantRulerTexture(), "Tex_GiantRuler");
        Material matRuler = CreateTriTonePbrMat(
            "Mat_GiantWoodenRuler", LimenPalette.GiantPencilWood, LimenPalette.GiantBackdropFog,
            rulerTex, texFloorNormal,
            bumpScale: 0.42f, smoothness: 0.54f,
            albedoGain: new Vector4(1.06f, 1.02f, 0.96f, 0.96f),
            tileScale: new Vector4(1.0f, 1.0f, 0.0f, 0.96f),
            usePbrMode: 2.0f);

        // Soft feathered desk lamp cone (_SoftEdgePower=1.9 -> zero hard polygon edge!) + warm elliptical floor light pool
        Material matLampGlow = CreateTranslucentMat("Mat_GiantLampGlow", new Color(0.95f, 0.84f, 0.58f, 0.18f), new Color(0.96f, 0.86f, 0.62f, 0.50f), 1.6f, 0.30f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, softEdgePower: 1.90f);
        Material matLampPool = CreateTranslucentMat("Mat_GiantLampPool", new Color(0.96f, 0.86f, 0.62f, 0.88f), Color.clear, 2f, 0f, CullMode.Back, BlendMode.SrcAlpha, BlendMode.One);
        Material matGiantDust = CreateTranslucentMat("Mat_GiantTwilightDust", LimenPalette.GiantTwilightDust, new Color(0.98f, 0.88f, 0.68f, 0.90f), 1.4f, 0.45f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One);
        Material matGiantShadow = CreateTranslucentMat("Mat_GiantLampShadow", LimenPalette.GiantLampShadow, Color.clear, 2f, 0f, CullMode.Back, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha);

        // Unified 2-Pass Single-Renderer Alabaster Hands (Scale 1 Player Reach + Scale 3 Ceiling Creator Hand!)
        Material matSkyHandScale1 = CreateSkyHandMat("Mat_SkyHand_Scale1", 0, CompareFunction.Always);
        Material matSkyHandScale3 = CreateSkyHandMat("Mat_SkyHand_Scale3", 0, CompareFunction.Always);

        // Wordless 3x2 Carved Walnut & Brass Keepsake Wall Plaque materials (restrained gold emission keeps sculpted relief crisp!)
        Material matPlaqueWalnut = CreateTriTonePbrMat(
            "Mat_PlaqueWalnut", LimenPalette.PlaqueWalnut, LimenPalette.AtticFinaleSky,
            texDoorAlbedo, texDoorNormal,
            bumpScale: 0.90f, smoothness: 0.34f,
            albedoGain: new Vector4(1.72f, 1.66f, 1.58f, 0.95f),
            tileScale: new Vector4(0.80f, 0.80f, 0.0f, 1.10f),
            atticLocalLights: 1.0f);
        Material matPlaqueBronze = CreateTriToneMat("Mat_PlaqueBronzeDark", LimenPalette.PlaqueBronzeRecessed, LimenPalette.AtticFinaleSky, Color.black, 0f, atticLocalLights: 1.0f);
        Material matPlaqueGold = CreateTriToneMat("Mat_PlaqueGoldLit", LimenPalette.PlaqueBrassLit, LimenPalette.AtticFinaleSky, LimenPalette.WarmAmberSafe, 0.24f, atticLocalLights: 1.0f);

        // Fourth Door ("Echo Threshold") + Starlight Map Alcove + Dynamic Fireflies & Silk Echo Trails materials
        Material matDoor4Arch = CreateDoor4ArchMat("Mat_Door4Arch", LimenPalette.PlaqueWalnut, LimenPalette.AtticFinaleSky, texDoorAlbedo, texDoorNormal);
        Material matDoor4Portal = CreateDoor4PortalMat("Mat_Door4AlcovePortal", 5);
        Material matStarlightMap = CreateEchoGlowMat("Mat_Door4StarlightMap", 5, CompareFunction.Equal, 1.15f, 1.8f, 0.14f, 3005);
        Material matEchoFireflies = CreateEchoGlowMat("Mat_EchoFirefliesAndTrails", 0, CompareFunction.Always, 1.10f, 2.4f, 0.16f, 3010);

        Texture2D titleTex = SavePngTexture(ProceduralGeometry.CreateFinaleTitleTexture(), "Tex_FinaleTitle");
        Material matTitleCard = CreateTitleCardMat("Mat_FinaleTitleCard", titleTex);
        worldMgr.finaleTitleCardMaterial = matTitleCard;

        finaleChoreo.atticFinaleSkyMaterial = matSkyFinale;
        finaleChoreo.giantBrassLampMaterial = matGiantBrass;
        finaleChoreo.giantBackdropMaterials = new[]
        {
            matGiantOak, matBookTeal, matBookTerra, matBookNavy, matBookOchre, matBookPages,
            matGiantBrass, matRuler, matPencilBody, matPencilWood
        };
        finaleChoreo.atticDustMaterial = matDust;
        finaleChoreo.giantDustMaterial = matGiantDust;
        finaleChoreo.finaleCreatorHandMaterial = matSkyHandScale3;
        finaleChoreo.finaleTitleCardMaterial = matTitleCard;

        CreateMeshObject("AtticFinaleSkyDome", atticRoot.transform, skySphereMesh, matSkyFinale, Vector3.zero, Quaternion.identity);

        // Continuous chamfered antique walnut-oak floor deck (plank seams & grain driven cleanly by 1024 PBR Albedo + Sobel Normal @ ~0.196m/plank)
        var floorParts = new List<CombineInstance>();
        AddPart(floorParts, ProceduralGeometry.CreateChamferedBox(new Vector3(6.42f, 0.14f, 6.42f), 0.012f, 0.78f, 0.92f), new Vector3(0f, -0.07f, 0f), Quaternion.identity);
        Mesh floorMesh = SaveMesh(ProceduralGeometry.CombineMeshes(floorParts, "Mesh_AtticFloor"), "Mesh_AtticFloor");
        CreateMeshObject("AtticFloor", atticRoot.transform, floorMesh, matFloor, Vector3.zero, Quaternion.identity);

        // UV-mapped Vintage Persian Kilim center rug with subtle wool weave relief & warm dark selvedge edge
        Mesh rugMesh = SaveMesh(ProceduralGeometry.CreateAtticRugMesh(new Vector3(2.85f, 0.022f, 2.35f), 0.04f, 0.78f, 0.88f, "Mesh_AtticRug"), "Mesh_AtticRug");
        CreateMeshObject("AtticRug", atticRoot.transform, rugMesh, matRug, new Vector3(-0.1f, 0.011f, -0.25f), Quaternion.identity);

        // SINGLE MERGED CONTACT SHADOW DECAL grounding ALL Attic furniture, rug & standing portal doorframes (1 draw call!)
        var shadowParts = new List<CombineInstance>();
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(1.06f, 0.38f, 0.58f), new Vector3(0.0f, 0.008f, 1.65f), Quaternion.identity);                       // Door 1
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(0.92f, 0.34f, 0.58f), new Vector3(-2.15f, 0.008f, 0.85f), Quaternion.Euler(0f, -50f, 0f));          // Door 2
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(0.92f, 0.36f, 0.58f), new Vector3(1.75f, 0.008f, 0.85f), Quaternion.Euler(0f, -120f, 0f));          // Door 3
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(0.90f, 0.38f, 0.64f), new Vector3(-1.317f, 0.008f, 0.201f), Quaternion.Euler(0f, 38f, 0f));         // Relic Shelf (extended +0.08m for Oil Lantern)
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(0.085f, 0.085f, 0.46f), new Vector3(-0.905f, 0.9765f, -0.108f), Quaternion.identity);                 // Attic Hero Oil Lantern tabletop grounding shadow
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(0.072f, 0.072f, 0.40f), new Vector3(-1.648f, 1.0075f,  0.459f), Quaternion.identity);                 // Relic 1 pedestal contact shadow
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(0.072f, 0.072f, 0.40f), new Vector3(-1.380f, 1.0075f,  0.250f), Quaternion.identity);                 // Relic 2 pedestal contact shadow
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(0.068f, 0.068f, 0.40f), new Vector3(-1.112f, 1.0075f,  0.041f), Quaternion.identity);                 // Relic 3 pedestal contact shadow
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(0.68f, 0.34f, 0.60f), new Vector3(1.55f, 0.008f, -1.05f), Quaternion.Euler(0f, -25f, 0f));          // Study Bench
        AddPart(shadowParts, ProceduralGeometry.CreateContactShadowEllipse(1.66f, 1.40f, 0.32f), new Vector3(-0.10f, 0.005f, -0.25f), Quaternion.identity);                    // Rug edge
        CreateMeshObject("AtticAllContactShadows", atticRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(shadowParts, "Mesh_AtticContactShadows"), "Mesh_AtticContactShadows"), matShadow, Vector3.zero, Quaternion.identity);

        // 4 Hinged Walls
        worldMgr.wallNorthPivot = BuildHingedWall("WallNorthPivot", atticRoot.transform, new Vector3(0f, 0f, 3.20f), Quaternion.identity, 6.4f, 3.25f, false, matPlaster, matCedar);
        worldMgr.wallSouthPivot = BuildHingedWall("WallSouthPivot", atticRoot.transform, new Vector3(0f, 0f, -3.20f), Quaternion.Euler(0, 180f, 0), 6.4f, 3.25f, false, matPlaster, matCedar);
        worldMgr.wallEastPivot = BuildHingedWall("WallEastPivot", atticRoot.transform, new Vector3(3.20f, 0f, 0f), Quaternion.Euler(0, 90f, 0), 6.4f, 3.25f, false, matPlaster, matCedar);
        worldMgr.wallWestPivot = BuildHingedWall("WallWestPivot", atticRoot.transform, new Vector3(-3.20f, 0f, 0f), Quaternion.Euler(0, -90f, 0), 6.4f, 3.25f, true, matPlaster, matCedar);

        // Wordless 3x2 Carved Walnut & Brass Keepsake Wall Plaque mounted on WallNorthPivot (open sunlit plaster bay!)
        GameObject plaqueRoot = new GameObject("AtticKeepsakePlaque");
        plaqueRoot.transform.SetParent(worldMgr.wallNorthPivot, false);
        plaqueRoot.transform.localPosition = new Vector3(-2.18f, 1.68f, -0.09f);
        plaqueRoot.transform.localRotation = Quaternion.identity;

        Mesh plaqueBoardMesh = SaveMesh(ProceduralGeometry.CreateKeepsakePlaqueBoard("Mesh_KeepsakePlaqueBoard"), "Mesh_KeepsakePlaqueBoard");
        CreateMeshObject("KeepsakePlaqueBoard", plaqueRoot.transform, plaqueBoardMesh, matPlaqueWalnut, Vector3.zero, Quaternion.identity);

        float[] pCols = { -0.29f, 0.0f, 0.29f };
        float[] pRows = { 0.115f, -0.165f };
        keepsakePlaque.plaqueRoot = plaqueRoot;
        keepsakePlaque.darkBronzeMaterial = matPlaqueBronze;
        keepsakePlaque.burnishedGoldMaterial = matPlaqueGold;
        keepsakePlaque.medallionRenderers = new MeshRenderer[6];
        for (int idx = 0; idx < 6; idx++)
        {
            int col = idx / 2; // 0=City, 1=Sea, 2=Backside
            int row = idx % 2; // 0=Variant A, 1=Variant B
            Mesh medMesh = SaveMesh(ProceduralGeometry.CreateKeepsakeMedallionMesh(idx, $"Mesh_PlaqueMedallion_{idx}"), $"Mesh_PlaqueMedallion_{idx}");
            GameObject medObj = CreateMeshObject($"PlaqueMedallion_{idx}", plaqueRoot.transform, medMesh, matPlaqueBronze, new Vector3(pCols[col], pRows[row], -0.026f), Quaternion.identity);
            keepsakePlaque.medallionRenderers[idx] = medObj.GetComponent<MeshRenderer>();
        }

        // Pitched Timber Roof + Airtight North/South Plaster Gable Triangles
        GameObject roofRoot = new GameObject("AtticRoofRoot");
        roofRoot.transform.SetParent(atticRoot.transform, false);
        var roofCedar = new List<CombineInstance>();
        var roofPlaster = new List<CombineInstance>();
        AddPart(roofPlaster, ProceduralGeometry.CreateChamferedBox(new Vector3(3.75f, 0.12f, 6.6f), 0.03f, 0.80f, 0.90f), new Vector3(-1.62f, 3.68f, 0f), Quaternion.Euler(0, 0, 22f));
        AddPart(roofPlaster, ProceduralGeometry.CreateChamferedBox(new Vector3(3.75f, 0.12f, 6.6f), 0.03f, 0.80f, 0.90f), new Vector3(1.62f, 3.68f, 0f), Quaternion.Euler(0, 0, -22f));
        Mesh gableTri = ProceduralGeometry.CreateBeveledGableTriangle(6.35f, 1.15f, 0.18f);
        AddPart(roofPlaster, gableTri, new Vector3(0f, 3.16f, 3.22f), Quaternion.identity);
        AddPart(roofPlaster, gableTri, new Vector3(0f, 3.16f, -3.22f), Quaternion.identity);

        AddPart(roofCedar, ProceduralGeometry.CreateChamferedBox(new Vector3(0.20f, 0.22f, 6.55f), 0.04f), new Vector3(0f, 4.25f, 0f), Quaternion.identity);
        AddPart(roofCedar, ProceduralGeometry.CreateChamferedBox(new Vector3(0.14f, 1.08f, 0.12f), 0.04f), new Vector3(0f, 3.68f, 3.10f), Quaternion.identity);
        AddPart(roofCedar, ProceduralGeometry.CreateChamferedBox(new Vector3(0.14f, 1.08f, 0.12f), 0.04f), new Vector3(0f, 3.68f, -3.10f), Quaternion.identity);
        for (int r = -2; r <= 2; r++)
        {
            float rz = r * 1.45f;
            AddPart(roofCedar, ProceduralGeometry.CreateChamferedBox(new Vector3(6.2f, 0.14f, 0.14f), 0.04f), new Vector3(0f, 3.12f, rz), Quaternion.identity);
            AddPart(roofCedar, ProceduralGeometry.CreateChamferedBox(new Vector3(3.55f, 0.13f, 0.12f), 0.04f), new Vector3(-1.55f, 3.62f, rz), Quaternion.Euler(0, 0, 22f));
            AddPart(roofCedar, ProceduralGeometry.CreateChamferedBox(new Vector3(3.55f, 0.13f, 0.12f), 0.04f), new Vector3(1.55f, 3.62f, rz), Quaternion.Euler(0, 0, -22f));
        }
        CreateMeshObject("RoofPlasterSlopes", roofRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(roofPlaster, "Mesh_RoofPlaster"), "Mesh_RoofPlaster"), matPlaster, Vector3.zero, Quaternion.identity);
        CreateMeshObject("RoofTimberRafters", roofRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(roofCedar, "Mesh_RoofRafters"), "Mesh_RoofRafters"), matCedar, Vector3.zero, Quaternion.identity);
        worldMgr.atticRoofRoot = roofRoot.transform;

        BuildAtticShelfAndFurniture(
            atticRoot.transform, worldMgr, matRelicShelfHero, matRelicPedestalStone, matBrass,
            new[] { matRelic1Sandstone, matRelic2Obsidian, matRelic3BronzeCube },
            matAtticOilLantern, matAtticBenchHero);

        // Soft-edged volumetric Sunbeam Shaft aligned strictly with dust motes via FromToRotation(Vector3.down, dir)!
        Vector3 dustStart = new Vector3(-2.40f, 2.90f, 0.10f);
        Vector3 dustEnd = new Vector3(0.35f, 0.25f, 0.25f);
        Quaternion sunbeamRot = Quaternion.FromToRotation(Vector3.down, (dustEnd - dustStart).normalized);
        Mesh beamMesh = SaveMesh(ProceduralGeometry.CreateSunbeamShaft(0.85f, 2.25f, 4.75f, 18, "Mesh_AtticSunbeam"), "Mesh_AtticSunbeam");
        GameObject sunbeamObj = CreateMeshObject("AtticSunbeamShaft", atticRoot.transform, beamMesh, matSunbeam, new Vector3(-2.55f, 3.08f, 0.10f), sunbeamRot);
        worldMgr.atticSunbeamRoot = sunbeamObj;

        Mesh dustMesh = SaveMesh(ProceduralGeometry.CreateFocusedSunbeamDust(48, dustStart, dustEnd, 0.65f, 42, "Mesh_AtticDustMotes"), "Mesh_AtticDustMotes");
        GameObject dustObj = CreateMeshObject("AtticDustMotes", atticRoot.transform, dustMesh, matDust, Vector3.zero, Quaternion.identity);
        worldMgr.dustMotesTransform = dustObj.transform;
        finaleChoreo.atticDustMotes = dustObj.transform;

        // Shared Carried Keepsake Visual Anchor (1 renderer swapping between Tower Lantern / Star Astrolabe / Bronze Amethyst Cube!)
        // Uses dedicated unmasked material so the carried keepsake stays visible across ALL 4 worlds!
        Material matCarriedKeepsake = CreateTriTonePbrMat(
            "Mat_CarriedKeepsake", LimenPalette.CityPedestal, LimenPalette.AtticFinaleSky,
            texRelic1Albedo, texRelic1Normal,
            bumpScale: 0.85f, smoothness: 0.72f,
            albedoGain: new Vector4(1.14f, 1.12f, 1.10f, 1.02f),
            tileScale: new Vector4(1.0f, 1.0f, 1.25f, 0.95f),
            stencilRef: 0, stencilComp: CompareFunction.Always,
            emission: new Color(1.0f, 0.78f, 0.42f, 1.0f), emissionStrength: 0.28f,
            usePbrMode: 2.0f);
        Material matCarriedSeaShard = CreateTriTonePbrMat(
            "Mat_CarriedSeaShard", LimenPalette.SeaBasalt, LimenPalette.SeaSky,
            texRelic2Albedo, texRelic2Normal,
            bumpScale: 0.80f, smoothness: 0.68f,
            albedoGain: new Vector4(1.20f, 1.18f, 1.16f, 1.04f),
            tileScale: new Vector4(1.0f, 1.0f, 1.65f, 0.90f),
            stencilRef: 0, stencilComp: CompareFunction.Always,
            emission: new Color(1.0f, 0.88f, 0.58f, 1.0f), emissionStrength: 0.24f,
            usePbrMode: 2.0f);
        Material matCarriedMagenta = CreateTriTonePbrMat(
            "Mat_CarriedMagentaCube", LimenPalette.PlaqueWalnut, LimenPalette.BacksideSky,
            texRelic3Albedo, texRelic3Normal,
            bumpScale: 0.85f, smoothness: 0.64f,
            albedoGain: new Vector4(1.90f, 1.86f, 1.94f, 1.14f),
            tileScale: new Vector4(1.0f, 1.0f, 1.55f, 0.95f),
            stencilRef: 0, stencilComp: CompareFunction.Always,
            emission: new Color(1.0f, 0.72f, 1.0f, 1.0f), emissionStrength: 0.32f,
            usePbrMode: 2.0f);
        worldMgr.keepsakeMaterials = new[] { matCarriedKeepsake, matCarriedSeaShard, matCarriedMagenta };

        GameObject carriedObj = new GameObject("CarriedKeepsakeAnchor");
        carriedObj.transform.SetParent(atticRoot.transform, false);
        carriedObj.transform.localPosition = new Vector3(0.24f, 1.25f, -0.95f);
        carriedObj.transform.localScale = Vector3.one * 0.72f;
        var carriedFilter = carriedObj.AddComponent<MeshFilter>();
        carriedFilter.sharedMesh = worldMgr.keepsakeMeshes != null && worldMgr.keepsakeMeshes.Length > 0 ? worldMgr.keepsakeMeshes[0] : null;
        var carriedRenderer = carriedObj.AddComponent<MeshRenderer>();
        carriedRenderer.sharedMaterial = matCarriedKeepsake;
        carriedRenderer.shadowCastingMode = ShadowCastingMode.Off;
        carriedRenderer.receiveShadows = false;
        carriedObj.SetActive(false);
        worldMgr.carriedKeepsakeAnchor = carriedObj.transform;
        worldMgr.carriedKeepsakeFilter = carriedFilter;
        worldMgr.carriedKeepsakeRenderer = carriedRenderer;

        // Scale 1 of "It Was Your Hand" (1 single renderer reusing shared sculpted alabaster mesh over miniature Attic!)
        GameObject scale1HandObj = CreateMeshObject("FinalePlayerReachHand", atticRoot.transform, skyHandMesh, matSkyHandScale1, new Vector3(0.0f, 1.48f, 0.65f), Quaternion.Euler(22f, -8f, 4f));
        scale1HandObj.transform.localScale = Vector3.one * 0.0085f;
        scale1HandObj.SetActive(false);
        threeScaleHand.scale1MiniReachHand = scale1HandObj.transform;

        // ---- 3 STANDING THRESHOLD PORTAL DOORS (distinct architectural identity per world, exact same Stencil apertures!) ----
        // Door 1 is wider & closer (1.42m x 2.32m) with stepped golden ziggurat threshold; Door 2 obsidian astrolabe; Door 3 backstage theater flat!
        Mesh door1FrameMesh = SaveMesh(ProceduralGeometry.CreateThresholdDoorframe(1.42f, 2.32f, 0.14f, 0.26f, "Mesh_Doorframe_Wide", styleVariant: 1), "Mesh_Doorframe_Wide");
        Mesh door1TrimMesh = SaveMesh(ProceduralGeometry.CreateThresholdDoorTrim(1.39f, 2.30f, 0.028f, 0.04f, styleVariant: 1, "Mesh_DoorTrim_Wide"), "Mesh_DoorTrim_Wide");
        Mesh door2FrameMesh = SaveMesh(ProceduralGeometry.CreateThresholdDoorframe(1.16f, 2.20f, 0.13f, 0.24f, "Mesh_Doorframe_Sea", styleVariant: 2), "Mesh_Doorframe_Sea");
        Mesh door2TrimMesh = SaveMesh(ProceduralGeometry.CreateThresholdDoorTrim(1.13f, 2.18f, 0.025f, 0.04f, styleVariant: 2, "Mesh_DoorTrim_Sea"), "Mesh_DoorTrim_Sea");
        Mesh door3FrameMesh = SaveMesh(ProceduralGeometry.CreateThresholdDoorframe(1.16f, 2.20f, 0.13f, 0.24f, "Mesh_Doorframe_Backstage", styleVariant: 3), "Mesh_Doorframe_Backstage");
        Mesh door3TrimMesh = SaveMesh(ProceduralGeometry.CreateThresholdDoorTrim(1.13f, 2.18f, 0.025f, 0.04f, styleVariant: 3, "Mesh_DoorTrim_Backstage"), "Mesh_DoorTrim_Backstage");

        portalCtrl.door1City = BuildPortalDoor(
            "Door1_ColossusCity", atticRoot.transform,
            new Vector3(0.0f, 0f, 1.65f), Quaternion.identity,
            LimenWorldId.ColossusCity, false,
            door1FrameMesh, door1TrimMesh, door1QuadMesh,
            matPortalDoor, matAccent, mask1, clear1, maskReturn, clearReturn,
            halfWidth: 0.75f, height: 2.36f, out Renderer door1TrimRend);

        portalCtrl.door2Sea = BuildPortalDoor(
            "Door2_StillSea", atticRoot.transform,
            new Vector3(-2.15f, 0f, 0.85f), Quaternion.Euler(0f, -50f, 0f),
            LimenWorldId.StillSea, false,
            door2FrameMesh, door2TrimMesh, portalQuadMesh,
            matPortalDoor, matBrass, mask2, clear2, maskReturn, clearReturn,
            halfWidth: 0.62f, height: 2.25f, out Renderer door2TrimRend);

        portalCtrl.door3Backside = BuildPortalDoor(
            "Door3_Backside", atticRoot.transform,
            new Vector3(1.75f, 0f, 0.85f), Quaternion.Euler(0f, -120f, 0f),
            LimenWorldId.Backside, true,
            door3FrameMesh, door3TrimMesh, portalQuadMesh,
            matPortalDoor, matBrass, mask3, clear3, maskReturn, clearReturn,
            halfWidth: 0.62f, height: 2.25f, out Renderer door3TrimRend);

        worldMgr.doorChapterTransforms = new[]
        {
            portalCtrl.door1City.portalPlane,
            portalCtrl.door2Sea.portalPlane,
            portalCtrl.door3Backside.portalPlane
        };
        worldMgr.doorTrimRenderers = new[] { door1TrimRend, door2TrimRend, door3TrimRend };

        Mesh door3SlabMesh = SaveMesh(ProceduralGeometry.CreateDoor3StageFlatPanel("Mesh_Door3ClosedSlab"), "Mesh_Door3ClosedSlab");
        CreateMeshObject("Door3ClosedFrontPanel", portalCtrl.door3Backside.portalPlane, door3SlabMesh, matPortalDoor, Vector3.zero, Quaternion.identity);

        // ---- FOURTH DOOR ("ECHO THRESHOLD") ON SOUTH WALL (0, 0, -2.92) + STARLIGHT MAP ALCOVE + FIREFLIES ----
        GameObject door4Root = new GameObject("Door4_EchoThresholdRoot");
        door4Root.transform.SetParent(atticRoot.transform, false);
        echoFourthDoor.door4Root = door4Root;

        Mesh door4ArchMesh = SaveMesh(
            ProceduralGeometry.CreateDoor4ArchAndSockets(out int[] d4Starts, out int[] d4Counts, "Mesh_Door4ArchAndSockets"),
            "Mesh_Door4ArchAndSockets");
        GameObject door4ArchObj = CreateMeshObject("Door4_ArchAndSockets", door4Root.transform, door4ArchMesh, matDoor4Arch, LimenEchoProtocol.Door4WorldPosition, Quaternion.identity);
        echoFourthDoor.door4ArchFilter = door4ArchObj.GetComponent<MeshFilter>();
        echoFourthDoor.door4ArchRenderer = door4ArchObj.GetComponent<MeshRenderer>();
        echoFourthDoor.door4ArchMaterial = matDoor4Arch;
        echoFourthDoor.socketVertStarts = d4Starts;
        echoFourthDoor.socketVertCounts = d4Counts;

        GameObject door4LeafPivot = new GameObject("Door4_LeafHingePivot");
        door4LeafPivot.transform.SetParent(door4Root.transform, false);
        door4LeafPivot.transform.localPosition = LimenEchoProtocol.Door4WorldPosition + new Vector3(-0.62f, 0f, 0f);
        Mesh door4LeafMesh = SaveMesh(ProceduralGeometry.CreateDoor4Leaf("Mesh_Door4Leaf"), "Mesh_Door4Leaf");
        GameObject door4LeafObj = CreateMeshObject("Door4_CarvedLeaf", door4LeafPivot.transform, door4LeafMesh, matPortalDoor, Vector3.zero, Quaternion.identity);
        echoFourthDoor.door4LeafPivot = door4LeafPivot.transform;
        echoFourthDoor.door4LeafRenderer = door4LeafObj.GetComponent<MeshRenderer>();

        // 1-renderer 2-pass stereo Stencil Ref 5 deep-indigo Starlight Alcove Portal (active ONLY when Door 4 opens!)
        Mesh door4PortalQuad = SaveMesh(ProceduralGeometry.CreatePortalQuad(1.26f, 2.38f, "Mesh_PortalQuad_Door4Alcove"), "Mesh_PortalQuad_Door4Alcove");
        GameObject door4PortalObj = CreateMeshObject(
            "Door4_AlcovePortalWindow", atticRoot.transform, door4PortalQuad, matDoor4Portal,
            new Vector3(0f, 0f, -2.95f), Quaternion.Euler(0f, 180f, 0f));
        door4PortalObj.SetActive(false);
        echoFourthDoor.door4PortalRenderer = door4PortalObj.GetComponent<MeshRenderer>();

        // 1-renderer zero-GC dynamic Starlight Map constellation (active ONLY when Door 4 opens, Stencil Ref 5!)
        Mesh dynPlaceholder = SaveMesh(ProceduralGeometry.CreatePortalQuad(0.01f, 0.01f, "Mesh_DynamicPlaceholder"), "Mesh_DynamicPlaceholder");
        GameObject starMapObj = CreateMeshObject("Door4_StarlightMapConstellation", atticRoot.transform, dynPlaceholder, matStarlightMap, Vector3.zero, Quaternion.identity);
        starMapObj.SetActive(false);
        echoFourthDoor.starlightMapFilter = starMapObj.GetComponent<MeshFilter>();
        echoFourthDoor.starlightMapRenderer = starMapObj.GetComponent<MeshRenderer>();

        // 1-renderer zero-GC dynamic MeshRenderer for ALL <= 48 Fireflies + 5 Echo Silk Trails + Lamp Shimmer
        GameObject firefliesObj = CreateMeshObject("AtticEchoFirefliesAndTrails", atticRoot.transform, dynPlaceholder, matEchoFireflies, Vector3.zero, Quaternion.identity);
        echoFourthDoor.firefliesFilter = firefliesObj.GetComponent<MeshFilter>();
        echoFourthDoor.firefliesRenderer = firefliesObj.GetComponent<MeshRenderer>();

        // ---- FINALE: COLOSSAL 1:20 TWILIGHT BOOKSHELF + RULER + PENCIL + 3-SCALE CREATOR HAND + TITLE CARD ----
        GameObject shelfWorld = new GameObject("GiantBookshelfFinale");
        shelfWorld.transform.SetParent(atticRoot.transform, false);
        BuildGiantBookshelfDiorama(
            shelfWorld.transform, worldMgr, threeScaleHand, finaleChoreo, skyHandMesh,
            matGiantOak, matBookTeal, matBookTerra, matBookNavy, matBookOchre, matBookPages,
            matGiantBrass, matLampGlow, matLampPool, matGiantDust, matGiantShadow,
            matRuler, matPencilBody, matPencilWood, matSkyHandScale3, matTitleCard);
        worldMgr.giantBookshelfRoot = shelfWorld;

        audioSynth.atticBedA = CreateAudioAnchor("Audio_AtticBedA", atticRoot.transform, new Vector3(-2.4f, 2.2f, -0.5f));
        audioSynth.atticBedB = CreateAudioAnchor("Audio_AtticBedB", atticRoot.transform, new Vector3(2.2f, 2.4f, 1.8f));
        audioSynth.atticSfxSource = CreateAudioAnchor("Audio_AtticSfx", atticRoot.transform, new Vector3(0f, 1.5f, 1.6f));
        audioSynth.finaleSfxSource = CreateAudioAnchor("Audio_FinaleChord", atticRoot.transform, new Vector3(0f, 3.0f, 4.0f));

        portalCtrl.atticGroup = new WorldMaterialGroup
        {
            worldRoot = atticRoot,
            opaqueMaterials = new[]
            {
                matPlaster, matRug, matCedar, matFloor, matPortalDoor, matAccent, matBrass,
                matRelicPedestalStone, matRelic1Sandstone, matRelic2Obsidian, matRelic3BronzeCube, matAtticOilLantern,
                matPlaqueWalnut, matPlaqueBronze, matPlaqueGold, matDoor4Arch,
                matGiantOak, matBookTeal, matBookTerra, matBookNavy, matBookOchre, matBookPages,
                matGiantBrass, matRuler, matPencilBody, matPencilWood
            },
            skyMaterials = new[] { matSkyFinale },
            starfieldMaterials = Array.Empty<Material>(),
            depthPrepassMaterials = Array.Empty<Material>(),
            transparentMaterials = new[]
            {
                matSunbeam, matDust, matShadow, matLampGlow, matLampPool,
                matGiantDust, matGiantShadow, matSkyHandScale1, matSkyHandScale3, matTitleCard
            }
        };
    }

    private static Transform BuildHingedWall(
        string name, Transform parent, Vector3 pivotPos, Quaternion rot,
        float width, float height, bool hasClerestoryWindow,
        Material matPlaster, Material matCedar)
    {
        GameObject pivot = new GameObject(name);
        pivot.transform.SetParent(parent, false);
        pivot.transform.localPosition = pivotPos;
        pivot.transform.localRotation = rot;

        var plasterParts = new List<CombineInstance>();
        var cedarParts = new List<CombineInstance>();

        if (hasClerestoryWindow)
        {
            AddPart(plasterParts, ProceduralGeometry.CreateChamferedBox(new Vector3(width, 2.15f, 0.16f), 0.03f, 0.70f, 0.90f), new Vector3(0f, 1.075f, 0.08f), Quaternion.identity);
            AddPart(plasterParts, ProceduralGeometry.CreateChamferedBox(new Vector3(2.35f, 1.15f, 0.16f), 0.03f, 0.78f, 0.90f), new Vector3(-2.02f, 2.72f, 0.08f), Quaternion.identity);
            AddPart(plasterParts, ProceduralGeometry.CreateChamferedBox(new Vector3(2.35f, 1.15f, 0.16f), 0.03f, 0.78f, 0.90f), new Vector3(2.02f, 2.72f, 0.08f), Quaternion.identity);
            AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(1.85f, 0.11f, 0.24f), 0.04f), new Vector3(0f, 2.18f, 0.06f), Quaternion.identity);
            AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(1.85f, 0.11f, 0.24f), 0.04f), new Vector3(0f, 3.22f, 0.06f), Quaternion.identity);
            AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.08f, 1.05f, 0.14f), 0.04f), new Vector3(0f, 2.70f, 0.06f), Quaternion.identity);
        }
        else
        {
            AddPart(plasterParts, ProceduralGeometry.CreateChamferedBox(new Vector3(width, height, 0.16f), 0.025f, 0.70f, 0.90f), new Vector3(0f, height * 0.5f, 0.08f), Quaternion.identity);
        }

        AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(width + 0.04f, 0.72f, 0.07f), 0.035f, 0.56f, 0.84f), new Vector3(0f, 0.36f, -0.02f), Quaternion.identity);
        // Baseboard skirting molding + 26mm protruding wainscot cap lip
        AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(width + 0.06f, 0.11f, 0.11f), 0.05f, 0.50f, 0.80f), new Vector3(0f, 0.055f, -0.04f), Quaternion.identity);
        AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(width + 0.06f, 0.12f, 0.14f), 0.04f), new Vector3(0f, 0.74f, -0.03f), Quaternion.identity);
        AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(width + 0.08f, 0.026f, 0.18f), 0.08f, 0.78f, 0.92f), new Vector3(0f, 0.805f, -0.05f), Quaternion.identity);
        AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(width + 0.06f, 0.15f, 0.16f), 0.04f), new Vector3(0f, height - 0.08f, -0.03f), Quaternion.identity);
        for (int s = -2; s <= 2; s++)
        {
            float sx = s * 1.54f;
            AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.14f, height, 0.12f), 0.04f, 0.62f, 0.88f), new Vector3(sx, height * 0.5f, -0.02f), Quaternion.identity);
            // Post plinth base & top beam capital collar + short roof-beam diagonal knee-brace
            AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.20f, 0.16f, 0.16f), 0.06f, 0.56f, 0.84f), new Vector3(sx, 0.08f, -0.03f), Quaternion.identity);
            AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.20f, 0.10f, 0.16f), 0.06f, 0.76f, 0.90f), new Vector3(sx, height - 0.18f, -0.03f), Quaternion.identity);
            if (s == -1 || s == 1)
            {
                AddPart(cedarParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.08f, 0.42f, 0.09f), 0.08f, 0.68f, 0.88f), new Vector3(sx - s * 0.16f, height - 0.30f, -0.03f), Quaternion.Euler(0f, 0f, -s * 42f));
            }
        }

        Mesh mPlaster = SaveMesh(ProceduralGeometry.CombineMeshes(plasterParts, $"Mesh_{name}_Plaster"), $"Mesh_{name}_Plaster");
        Mesh mCedar = SaveMesh(ProceduralGeometry.CombineMeshes(cedarParts, $"Mesh_{name}_Cedar"), $"Mesh_{name}_Cedar");
        CreateMeshObject($"{name}_Plaster", pivot.transform, mPlaster, matPlaster, Vector3.zero, Quaternion.identity);
        CreateMeshObject($"{name}_Cedar", pivot.transform, mCedar, matCedar, Vector3.zero, Quaternion.identity);

        return pivot.transform;
    }

    private static void BuildAtticShelfAndFurniture(
        Transform atticRoot, LimenWorldManager worldMgr,
        Material matCedar, Material matPedestalStone, Material matBrassAccent,
        Material[] relicMaterials, Material matAtticOilLantern, Material matAtticBench)
    {
        GameObject shelfRoot = new GameObject("RelicShelfAltar");
        shelfRoot.transform.SetParent(atticRoot, false);
        shelfRoot.transform.localPosition = new Vector3(-1.38f, 0f, 0.25f);
        shelfRoot.transform.localRotation = Quaternion.Euler(0f, 38f, 0f);

        // Sculpted Victorian carved dark walnut & brass 2-tier console altar (1:1 hero replacement, 14,374 tris, flat top flush at exact y = 0.975m, lower shelf at y ≈ 0.261m)
        Mesh relicShelfMesh = LoadHeroMeshFromBinary("Hero_RelicShelfConsole.lmesh", "Mesh_RelicShelf");
        CreateMeshObject("RelicShelfConsole", shelfRoot.transform, relicShelfMesh, matCedar, new Vector3(0.08f, 0f, 0f), Quaternion.identity);

        // Stepped beveled carved travertine-marble museum pedestal bases + embossed silhouette lower-shelf reliefs (1 merged renderer!)
        // Upper slab top rests at exact y = 1.006m (0.998 + 0.008) for flush hero relic seating
        var plinthParts = new List<CombineInstance>();
        for (int i = 0; i < 3; i++)
        {
            float sx = (i - 1) * 0.34f;
            AddPart(plinthParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.220f, 0.016f, 0.220f), 0.14f, 0.74f, 0.88f), new Vector3(sx, 0.983f, 0f), Quaternion.identity);
            AddPart(plinthParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.180f, 0.016f, 0.180f), 0.14f, 0.80f, 0.92f), new Vector3(sx, 0.998f, 0f), Quaternion.identity);
            // Embossed museum silhouette relief plaque seated on sculpted lower shelf (y = 0.268m)
            AddPart(plinthParts, ProceduralGeometry.CreateShelfRelicReliefPlaque(i, $"ShelfRelief_{i}"), new Vector3(sx, 0.268f, 0.01f), Quaternion.Euler(-8f, 0f, 0f));
        }
        CreateMeshObject("RelicShelfSocketsAndArtifacts", shelfRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(plinthParts, "Mesh_ShelfSockets"), "Mesh_ShelfSockets"), matPedestalStone, Vector3.zero, Quaternion.identity);

        string[] heroRelicFiles =
        {
            "Hero_Relic1_TowerLantern.lmesh",
            "Hero_Relic2_StarAstrolabe.lmesh",
            "Hero_Relic3_BronzeCube.lmesh"
        };
        float[] relicDisplayYaws = { -15f, -18f, -24f };

        worldMgr.shelfRelicVisuals = new GameObject[3];
        worldMgr.keepsakeMeshes = new Mesh[3];
        worldMgr.keepsakeMaterials = new Material[3];
        for (int i = 0; i < 3; i++)
        {
            Mesh relicMesh = LoadHeroMeshFromBinary(heroRelicFiles[i], $"Mesh_Relic_{i + 1}");
            Material relicMat = (relicMaterials != null && i < relicMaterials.Length && relicMaterials[i] != null) ? relicMaterials[i] : matBrassAccent;
            GameObject rObj = CreateMeshObject(
                $"ShelfRelic_{i + 1}", shelfRoot.transform, relicMesh, relicMat,
                new Vector3((i - 1) * 0.34f, 1.006f, 0f),
                Quaternion.Euler(0f, relicDisplayYaws[i], 0f));
            rObj.SetActive(false);
            worldMgr.shelfRelicVisuals[i] = rObj;
            worldMgr.keepsakeMeshes[i] = relicMesh;
            worldMgr.keepsakeMaterials[i] = relicMat;
        }

        // Permanent cozy Attic Hero Centerpiece: Victorian Brass & Amber Oil Lantern flush on front-right console tabletop (y = 0.975m)
        Mesh oilLanternMesh = LoadHeroMeshFromBinary("Hero_Attic_OilLantern.lmesh", "Mesh_AtticOilLantern");
        CreateMeshObject(
            "AtticHeroOilLantern", shelfRoot.transform, oilLanternMesh, matAtticOilLantern,
            new Vector3(0.595f, 0.975f, 0.01f),
            Quaternion.Euler(0f, -52f, 0f));

        Mesh keepsakeMesh = SaveMesh(ProceduralGeometry.CreateChamferedBox(new Vector3(0.075f, 0.075f, 0.075f), 0.22f, 0.85f, 0.92f, "Mesh_VisitorKeepsake"), "Mesh_VisitorKeepsake");
        GameObject keepsakeObj = CreateMeshObject("CustomVisitorKeepsake", shelfRoot.transform, keepsakeMesh, matBrassAccent, new Vector3(0.45f, 0.31f, 0.06f), Quaternion.Euler(20f, 35f, 15f));
        keepsakeObj.SetActive(false);
        worldMgr.customVisitorKeepsake = keepsakeObj;

        // Sculpted Victorian carved walnut study bench with 2 stacked vintage hardcover books (1:1 hero replacement, 17,324 tris, seat y ≈ 0.535m)
        Mesh benchHeroMesh = LoadHeroMeshFromBinary("Hero_AtticStudyBench.lmesh", "Mesh_AtticBench");
        CreateMeshObject("AtticStudyBench", atticRoot, benchHeroMesh, matAtticBench, new Vector3(1.55f, 0f, -1.05f), Quaternion.Euler(0f, -25f, 0f));
    }

    private static PortalGate BuildPortalDoor(
        string name, Transform parent, Vector3 pos, Quaternion rot,
        LimenWorldId targetWorld, bool enterFromRear,
        Mesh frameMesh, Mesh trimMesh, Mesh portalQuadMesh,
        Material matFrame, Material matTrim,
        Material forwardMaskMat, Material forwardClearMat,
        Material returnMaskMat, Material returnClearMat,
        float halfWidth, float height, out Renderer trimRenderer)
    {
        GameObject doorRoot = new GameObject(name);
        doorRoot.transform.SetParent(parent, false);
        doorRoot.transform.localPosition = pos;
        doorRoot.transform.localRotation = rot;

        CreateMeshObject($"{name}_Frame", doorRoot.transform, frameMesh, matFrame, Vector3.zero, Quaternion.identity);
        GameObject trimObj = CreateMeshObject($"{name}_Trim", doorRoot.transform, trimMesh, matTrim, new Vector3(0f, 0f, enterFromRear ? -0.09f : -0.10f), Quaternion.identity);
        trimRenderer = trimObj.GetComponent<MeshRenderer>();

        float fwdZ = enterFromRear ? -0.09f : 0.0f;
        GameObject fwdRoot = new GameObject($"{name}_ForwardPortalMask");
        fwdRoot.transform.SetParent(doorRoot.transform, false);
        fwdRoot.transform.localPosition = new Vector3(0f, 0f, fwdZ);
        CreateMeshObject("MaskWrite", fwdRoot.transform, portalQuadMesh, forwardMaskMat, Vector3.zero, Quaternion.identity);
        CreateMeshObject("DepthClear", fwdRoot.transform, portalQuadMesh, forwardClearMat, Vector3.zero, Quaternion.identity);

        GameObject retRoot = new GameObject($"{name}_ReturnPortalMask");
        retRoot.transform.SetParent(doorRoot.transform, false);
        retRoot.transform.localPosition = new Vector3(0f, 0f, 0.04f);
        retRoot.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        CreateMeshObject("MaskWrite", retRoot.transform, portalQuadMesh, returnMaskMat, Vector3.zero, Quaternion.identity);
        CreateMeshObject("DepthClear", retRoot.transform, portalQuadMesh, returnClearMat, Vector3.zero, Quaternion.identity);
        retRoot.SetActive(false);

        return new PortalGate
        {
            gateName = name,
            targetWorld = targetWorld,
            portalPlane = doorRoot.transform,
            forwardMaskRoot = fwdRoot,
            returnMaskRoot = retRoot,
            halfWidth = halfWidth,
            height = height,
            enterFromRear = enterFromRear
        };
    }

    /// <summary>
    /// Director's Cut 1:20 Creator's Bookshelf Finale:
    /// Desaturated (-25%) oak shelf & 8 cloth-bound books receding into warm golden haze,
    /// colossal painted wooden ruler (0..30cm) & hexagonal drafting pencil beside the folded Attic,
    /// brass desk lamp with soft-feathered light cone + elliptical warm shelf light pool,
    /// PLUS the Creator's Hand callback reaching down to turn off the lamp + floating "LIMEN · 阈界" title!
    /// </summary>
    private static void BuildGiantBookshelfDiorama(
        Transform parent, LimenWorldManager worldMgr, LimenThreeScaleHand threeScaleHand,
        LimenFinaleChoreographer finaleChoreo, Mesh skyHandMesh,
        Material matOak, Material matTeal, Material matTerra, Material matNavy,
        Material matOchre, Material matPages, Material matBrass, Material matLampGlow,
        Material matLampPool, Material matGiantDust, Material matGiantShadow,
        Material matRuler, Material matPencilBody, Material matPencilWood,
        Material matSkyHandScale3, Material matTitleCard)
    {
        var oakParts = new List<CombineInstance>();
        AddPart(oakParts, ProceduralGeometry.CreateChamferedBox(new Vector3(110f, 2.8f, 36f), 0.025f, 0.76f, 0.88f), new Vector3(0f, -1.62f, 11.5f), Quaternion.identity);
        AddPart(oakParts, ProceduralGeometry.CreateChamferedBox(new Vector3(110f, 2.4f, 36f), 0.025f, 0.78f, 0.88f), new Vector3(0f, 28.8f, 13.5f), Quaternion.identity);
        AddPart(oakParts, ProceduralGeometry.CreateChamferedBox(new Vector3(112f, 34f, 2.4f), 0.02f, 0.74f, 0.88f), new Vector3(0f, 14.2f, 29.0f), Quaternion.identity);
        for (int p = -2; p <= 2; p++)
        {
            AddPart(oakParts, ProceduralGeometry.CreateChamferedBox(new Vector3(1.6f, 30f, 1.8f), 0.04f), new Vector3(p * 18f, 14.0f, 27.3f), Quaternion.identity);
        }
        AddPart(oakParts, ProceduralGeometry.CreateChamferedBox(new Vector3(2.6f, 34f, 34f), 0.025f), new Vector3(-34f, 14.2f, 12.5f), Quaternion.identity);
        AddPart(oakParts, ProceduralGeometry.CreateChamferedBox(new Vector3(2.6f, 34f, 34f), 0.025f), new Vector3(34f, 14.2f, 12.5f), Quaternion.identity);
        CreateMeshObject("ColossalBookshelfFrame", parent, SaveMesh(ProceduralGeometry.CombineMeshes(oakParts, "Mesh_GiantShelfOak"), "Mesh_GiantShelfOak"), matOak, Vector3.zero, Quaternion.identity);

        // 3 Sculpted Colossal Antique Hardcover Book-Stack Heroes (replaces 5 flat procedural book renderers -> -2 renderers!)
        // Left: 4 books (3 standing ochre/navy/terracotta + 1 leaning teal toward attic center, 16,950 tris)
        // Right: 2 standing books (teal + navy behind lamp, 18,164 tris)
        // Flat: 2 flat-stacked books (ochre + terracotta, exact top flush at y = -0.22 + 5.29 = 5.07m supporting GiantBrassDeskLamp, 18,256 tris)
        Mesh booksLeftMesh = LoadHeroMeshFromBinary("Hero_GiantBooksLeft.lmesh", "Mesh_GiantBooksLeft");
        Mesh booksRightMesh = LoadHeroMeshFromBinary("Hero_GiantBooksRight.lmesh", "Mesh_GiantBooksRight");
        Mesh booksFlatMesh = LoadHeroMeshFromBinary("Hero_GiantBooksFlat.lmesh", "Mesh_GiantBooksFlat");
        CreateMeshObject("GiantBooks_Left", parent, booksLeftMesh, matTeal, new Vector3(-14.6f, -0.22f, 18.0f), Quaternion.Euler(0f, 10f, 0f));
        CreateMeshObject("GiantBooks_Right", parent, booksRightMesh, matTerra, new Vector3(22.8f, -0.22f, 18.5f), Quaternion.Euler(0f, -12f, 0f));
        CreateMeshObject("GiantBooks_Flat", parent, booksFlatMesh, matNavy, new Vector3(11.6f, -0.22f, 17.0f), Quaternion.Euler(0f, -6f, 0f));

        // REAL-WORLD SCALE CLUE #1: Colossal Chamfered Wooden Ruler (0..30 CM!) resting flat right beside the unfolded Attic!
        Mesh rulerMesh = SaveMesh(ProceduralGeometry.CreateGiantRulerMesh(15.5f, 0.34f, 2.5f, "Mesh_GiantRuler"), "Mesh_GiantRuler");
        CreateMeshObject("GiantWoodenRuler", parent, rulerMesh, matRuler, new Vector3(-7.6f, -0.05f, 8.6f), Quaternion.Euler(0f, 22f, 0f));

        // REAL-WORLD SCALE CLUE #2: Colossal Hexagonal Yellow-Ochre Drafting Pencil resting beside right folded wall!
        Mesh pencilBodyMesh = SaveMesh(ProceduralGeometry.CreateGiantPencilBody(12.2f, 0.56f, "Mesh_GiantPencilBody"), "Mesh_GiantPencilBody");
        Mesh pencilTipMesh = SaveMesh(ProceduralGeometry.CreateGiantPencilTip(12.2f, 0.56f, "Mesh_GiantPencilTip"), "Mesh_GiantPencilTip");
        GameObject pencilRoot = new GameObject("GiantDraftingPencil");
        pencilRoot.transform.SetParent(parent, false);
        pencilRoot.transform.localPosition = new Vector3(8.2f, 0.34f, 8.4f);
        pencilRoot.transform.localRotation = Quaternion.Euler(0f, -150f, 0f);
        CreateMeshObject("PencilShaft", pencilRoot.transform, pencilBodyMesh, matPencilBody, Vector3.zero, Quaternion.identity);
        CreateMeshObject("PencilTip", pencilRoot.transform, pencilTipMesh, matPencilWood, Vector3.zero, Quaternion.identity);

        // Sculpted Colossal Vintage Brass Architect's Desk Lamp (1:1 hero replacement, base flush on top terracotta book at y = 5.07, centered at (10.8, 5.07, 16.8), leaning toward attic)
        Mesh giantLampMesh = LoadHeroMeshFromBinary("Hero_GiantBrassLamp.lmesh", "Mesh_GiantBrassLamp");
        CreateMeshObject("GiantBrassDeskLamp", parent, giantLampMesh, matBrass, new Vector3(10.22f, 5.07f, 16.32f), Quaternion.Euler(0f, 50.4f, 0f));

        // Soft-feathered Golden Lamp Cone + Warm Elliptical Light Pool Decal on the oak shelf around the Attic!
        Mesh lampConeMesh = SaveMesh(ProceduralGeometry.CreateSunbeamShaft(4.8f, 15.0f, 22.0f, 22, "Mesh_GiantLampCone"), "Mesh_GiantLampCone");
        GameObject coneObj = CreateMeshObject("GiantLampLightCone", parent, lampConeMesh, matLampGlow, new Vector3(9.1f, 14.2f, 15.4f), Quaternion.Euler(30f, 50.4f, 0f));
        worldMgr.giantLampLightCone = coneObj;
        finaleChoreo.giantLampLightCone = coneObj;

        Mesh lightPoolMesh = SaveMesh(ProceduralGeometry.CreateWarmLightPoolDisc(8.6f, 6.4f, 32, "Mesh_GiantLampPool"), "Mesh_GiantLampPool");
        GameObject poolObj = CreateMeshObject("GiantLampLightPool", parent, lightPoolMesh, matLampPool, new Vector3(0.4f, -0.18f, 1.6f), Quaternion.identity);
        worldMgr.giantLampLightPool = poolObj;
        finaleChoreo.giantLampLightPool = poolObj;

        // Giant-Scale Living Atmosphere: Slow-drifting twilight dust motes + subtle swaying desk lamp / Creator Hand shadow!
        Mesh giantDustMesh = SaveMesh(ProceduralGeometry.CreateGiantTwilightDustField(88, new Vector3(0f, 14.5f, 11.5f), new Vector3(22f, 10.5f, 11f), 808, "Mesh_GiantTwilightDust"), "Mesh_GiantTwilightDust");
        GameObject giantDustObj = CreateMeshObject("GiantTwilightDustMotes", parent, giantDustMesh, matGiantDust, Vector3.zero, Quaternion.identity);
        worldMgr.giantTwilightDustTransform = giantDustObj.transform;
        finaleChoreo.giantTwilightDust = giantDustObj.transform;

        Mesh giantShadowMesh = SaveMesh(ProceduralGeometry.CreateContactShadowEllipse(7.8f, 5.2f, 0.42f, 24, "Mesh_GiantLampShadow"), "Mesh_GiantLampShadow");
        GameObject giantShadowObj = CreateMeshObject("GiantLampSwayShadow", parent, giantShadowMesh, matGiantShadow, new Vector3(0.6f, -0.17f, 4.4f), Quaternion.identity);
        worldMgr.giantLampSwayShadow = giantShadowObj.transform;
        threeScaleHand.giantDeskShadow = giantShadowObj.transform;
        finaleChoreo.giantLampSwayShadow = giantShadowObj;

        // Scale 3 of "It Was Your Hand" (Ceiling-sized Creator Hand, 1 single renderer using unified 2-pass LIMEN_SkyHand!)
        GameObject creatorHandObj = CreateMeshObject("FinaleCreatorHand", parent, skyHandMesh, matSkyHandScale3, new Vector3(3.2f, 20.5f, 11.8f), Quaternion.Euler(10f, -12f, 18f));
        creatorHandObj.transform.localScale = Vector3.one * 0.32f;
        creatorHandObj.SetActive(false);
        worldMgr.finaleCreatorHand = creatorHandObj.transform;
        threeScaleHand.scale3CeilingCreatorHand = creatorHandObj.transform;
        finaleChoreo.finaleCreatorHand = creatorHandObj.transform;

        // Crisp Floating Spatial Title Plaque ("LIMEN · 阈界") poised cleanly in upper-left negative space opposite the Creator's Hand!
        Mesh titleQuadMesh = SaveMesh(ProceduralGeometry.CreatePortalQuad(4.8f, 1.80f, "Mesh_TitleCardQuad"), "Mesh_TitleCardQuad");
        GameObject titleObj = CreateMeshObject("FinaleTitleCard", parent, titleQuadMesh, matTitleCard, new Vector3(-2.4f, 9.8f, 8.6f), Quaternion.identity);
        titleObj.SetActive(false);
        worldMgr.finaleTitleCard = titleObj;
        finaleChoreo.finaleTitleCard = titleObj;
    }

    // =========================================================================
    // CHAPTER 1: WORLD 1 · COLOSSUS CITY (Stencil Ref 1)
    // =========================================================================
    private static void BuildWorld1ColossusCity(
        Transform parent, LimenPortalController portalCtrl, LimenWorldManager worldMgr,
        ProceduralAudioSynth audioSynth, LimenKeepsakeMatrix keepsakeMatrix, LimenThreeScaleHand threeScaleHand,
        Mesh skySphereMesh, Mesh skyHandMesh)
    {
        GameObject cityRoot = new GameObject("World1_ColossusCity");
        cityRoot.transform.SetParent(parent, false);

        Texture2D texSandAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_CitySandstone_Albedo.png", isNormalMap: false, maxSize: 512);
        Texture2D texSandNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_CitySandstone_Normal.png", isNormalMap: true,  maxSize: 512);
        Color citySunKey = new Color(1.18f, 1.04f, 0.86f, 1.0f);

        Material matSky = CreateSkyMat("Mat_CitySky", LimenPalette.CitySky, 1, CompareFunction.Equal);
        Material matPedestal = CreateTriTonePbrMat(
            "Mat_CityPedestal", LimenPalette.CityPedestal, LimenPalette.CitySky,
            texSandAlbedo, texSandNormal,
            bumpScale: 0.95f, smoothness: 0.28f,
            albedoGain: new Vector4(0.64f, 0.66f, 0.72f, 0.84f),
            tileScale: new Vector4(0.42f, 0.42f, 0.0f, 0.85f),
            stencilRef: 1, stencilComp: CompareFunction.Equal,
            keyLightColor: citySunKey);
        Material matNear = CreateTriTonePbrMat(
            "Mat_CityNear", LimenPalette.CityNear, LimenPalette.CitySky,
            texSandAlbedo, texSandNormal,
            bumpScale: 1.05f, smoothness: 0.26f,
            albedoGain: new Vector4(0.58f, 0.63f, 0.73f, 0.82f),
            tileScale: new Vector4(0.095f, 0.095f, 0.0f, 0.80f),
            stencilRef: 1, stencilComp: CompareFunction.Equal,
            keyLightColor: citySunKey);
        Material matMid = CreateTriTonePbrMat(
            "Mat_CityMid", LimenPalette.CityMid, LimenPalette.CitySky,
            texSandAlbedo, texSandNormal,
            bumpScale: 0.85f, smoothness: 0.22f,
            albedoGain: new Vector4(0.44f, 0.53f, 0.69f, 0.78f),
            tileScale: new Vector4(0.065f, 0.065f, 0.0f, 0.65f),
            stencilRef: 1, stencilComp: CompareFunction.Equal,
            keyLightColor: citySunKey);
        Material matFar = CreateTriTonePbrMat(
            "Mat_CityFar", LimenPalette.CityFar, LimenPalette.CitySky,
            texSandAlbedo, texSandNormal,
            bumpScale: 0.65f, smoothness: 0.18f,
            albedoGain: new Vector4(0.36f, 0.46f, 0.64f, 0.76f),
            tileScale: new Vector4(0.045f, 0.045f, 0.0f, 0.50f),
            stencilRef: 1, stencilComp: CompareFunction.Equal,
            keyLightColor: citySunKey);
        Material matAccent = CreateTriTonePbrMat(
            "Mat_CityAmberAccent", LimenPalette.CityPedestal, LimenPalette.CitySky,
            texSandAlbedo, texSandNormal,
            bumpScale: 0.85f, smoothness: 0.36f,
            albedoGain: new Vector4(0.72f, 0.64f, 0.52f, 0.88f),
            tileScale: new Vector4(3.8f, 3.8f, 0.0f, 1.05f),
            stencilRef: 1, stencilComp: CompareFunction.Equal,
            emission: LimenPalette.WarmAmberSafe, emissionStrength: 0.42f,
            keyLightColor: citySunKey);

        // Luminous Architectural Window-Grid Shader + Carved Travertine Masonry for the rising 百米巨塔 (~160m Hero Skyscraper)!
        Texture2D windowTex = SavePngTexture(ProceduralGeometry.CreateTowerWindowGridTexture(), "Tex_TowerWindows");
        Material matHeroTower = CreateTowerWindowGridMat("Mat_ColossusHeroWindowGrid", windowTex, LimenPalette.CityNear, LimenPalette.CitySky, 1, CompareFunction.Equal, texSandAlbedo, texSandNormal);
        worldMgr.heroTowerWindowMaterial = matHeroTower;
        keepsakeMatrix.heroTowerWindowMaterial = matHeroTower;

        // Unified 2-Pass Single-Renderer Alabaster Sky-Hand (Scale 2 — ZERO overlap seams, ZERO Z-fighting!)
        Material matSkyHand = CreateSkyHandMat("Mat_SkyHand_Scale2", 1, CompareFunction.Equal);

        Material matTether = CreateTranslucentMat("Mat_CityScaleTether", new Color(0.92f, 0.72f, 0.42f, 0.28f), LimenPalette.WarmAmberSafe, 1.4f, 0.85f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, 1, CompareFunction.Equal, softEdgePower: 1.4f);
        Material matHint = CreateTranslucentMat("Mat_CityHint", new Color(0.86f, 0.62f, 0.34f, 0.32f), LimenPalette.WarmAmberSafe, 1.8f, 0.7f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, 1, CompareFunction.Equal, softEdgePower: 1.5f);
        Material matVig1Mirror = CreateTranslucentMat("Mat_Vig1CloudMirror", LimenPalette.VignetteCloudMirror, new Color(0.96f, 0.88f, 0.74f, 0.65f), 2.0f, 0.45f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 1, CompareFunction.Equal);
        Material matVig2Blueprint = CreateTranslucentMat("Mat_Vig2BlueprintRibs", LimenPalette.VignetteBlueprintGlow, LimenPalette.BacksideMagentaAccent, 1.5f, 1.0f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, 1, CompareFunction.Equal);

        CreateMeshObject("CitySkyDome", cityRoot.transform, skySphereMesh, matSky, Vector3.zero, Quaternion.identity);

        // Open Canyon Overlook Terrace (center sightline X=0 completely open so Door 1 frames the misty skyscraper canyon!)
        var terraceParts = new List<CombineInstance>();
        AddPart(terraceParts, ProceduralGeometry.CreateChamferedBox(new Vector3(11.5f, 0.50f, 10.6f), 0.025f, 0.74f, 0.88f), new Vector3(0f, -0.25f, 6.95f), Quaternion.identity);
        // Low architectural canyon edge steps along front overlook
        AddPart(terraceParts, ProceduralGeometry.CreateChamferedBox(new Vector3(11.4f, 0.34f, 0.42f), 0.04f), new Vector3(0f, 0.17f, 12.1f), Quaternion.identity);
        AddPart(terraceParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.45f, 0.78f, 10.2f), 0.04f), new Vector3(-5.5f, 0.39f, 6.95f), Quaternion.identity);
        AddPart(terraceParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.45f, 0.78f, 10.2f), 0.04f), new Vector3(5.5f, 0.39f, 6.95f), Quaternion.identity);

        // Sculpted Stepped Pedestal offset cleanly to right-foreground (X=1.22, Z=4.45) so Attic Door 1 frames a pure canyon vista!
        Vector3 pedCenter = new Vector3(1.22f, 0f, 4.45f);
        AddPart(terraceParts, ProceduralGeometry.CreateChamferedBox(new Vector3(1.75f, 0.16f, 1.75f), 0.04f), pedCenter + new Vector3(0f, 0.08f, 0f), Quaternion.identity);
        AddPart(terraceParts, ProceduralGeometry.CreateChamferedBox(new Vector3(1.48f, 0.74f, 1.48f), 0.035f), pedCenter + new Vector3(0f, 0.53f, 0f), Quaternion.identity);
        AddPart(terraceParts, ProceduralGeometry.CreateChamferedBox(new Vector3(1.56f, 0.08f, 1.56f), 0.04f), pedCenter + new Vector3(0f, 0.92f, 0f), Quaternion.identity);

        // Miniature tabletop city: 4 landmark silhouettes mirroring the 4 near-city canyon landmarks + properly scaled miniature blocks!
        AddPart(terraceParts, ProceduralGeometry.CreateCityLandmark(0, 0.0052f), new Vector3(pedCenter.x - 0.44f, 0.96f, pedCenter.z - 0.34f), Quaternion.Euler(0f, 6f, 0f));
        AddPart(terraceParts, ProceduralGeometry.CreateCityLandmark(1, 0.0052f), new Vector3(pedCenter.x + 0.48f, 0.96f, pedCenter.z - 0.30f), Quaternion.Euler(0f, -8f, 0f));
        AddPart(terraceParts, ProceduralGeometry.CreateCityLandmark(2, 0.0052f), new Vector3(pedCenter.x - 0.36f, 0.96f, pedCenter.z + 0.38f), Quaternion.Euler(0f, 3f, 0f));
        AddPart(terraceParts, ProceduralGeometry.CreateCityLandmark(3, 0.0052f), new Vector3(pedCenter.x + 0.42f, 0.96f, pedCenter.z + 0.40f), Quaternion.Euler(0f, -5f, 0f));

        var miniRng = new System.Random(107);
        Vector2[] miniFillerOffsets =
        {
            new Vector2(-0.56f,  0.04f),
            new Vector2(-0.20f, -0.44f),
            new Vector2( 0.16f, -0.42f),
            new Vector2( 0.56f,  0.06f),
            new Vector2(-0.14f,  0.46f),
            new Vector2( 0.14f,  0.48f),
            new Vector2(-0.52f,  0.44f),
            new Vector2(-0.22f, -0.06f)
        };
        for (int m = 0; m < miniFillerOffsets.Length; m++)
        {
            float mx = pedCenter.x + miniFillerOffsets[m].x;
            float mz = pedCenter.z + miniFillerOffsets[m].y;
            float mh = Mathf.Lerp(0.09f, 0.22f, (float)miniRng.NextDouble());
            float mw = Mathf.Lerp(0.08f, 0.13f, (float)miniRng.NextDouble());
            AddPart(terraceParts, ProceduralGeometry.CreateSteppedMonolith(mw, mw, mh, 2, 200 + m, isMiniature: true), new Vector3(mx, 0.96f, mz), Quaternion.identity);
        }
        CreateMeshObject("CityTerraceAndPedestal", cityRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(terraceParts, "Mesh_CityTerrace"), "Mesh_CityTerrace"), matPedestal, Vector3.zero, Quaternion.identity);

        Texture2D texMiniTowerAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_MiniHeroTower_Albedo.png", isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texMiniTowerNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_MiniHeroTower_Normal.png", isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Material matMiniHeroTower = CreateTriTonePbrMat(
            "Mat_MiniHeroTower", LimenPalette.CityPedestal, LimenPalette.CitySky,
            texMiniTowerAlbedo, texMiniTowerNormal,
            bumpScale: 0.85f, smoothness: 0.44f,
            albedoGain: new Vector4(1.16f, 1.12f, 1.06f, 1.00f),
            tileScale: new Vector4(1.0f, 1.0f, 1.25f, 0.96f),
            stencilRef: 1, stencilComp: CompareFunction.Equal,
            emission: LimenPalette.WarmAmberSafe, emissionStrength: 0.24f,
            keyLightColor: citySunKey, usePbrMode: 2.0f);

        // Interactive Sculpted Art-Deco Sandstone & Brass Miniature Hero Tower (1:1 hero replacement, 17,128 tris, H = 0.31m)
        Vector3 miniHeroPos = new Vector3(pedCenter.x + 0.12f, 0.96f, pedCenter.z + 0.06f);
        Mesh miniHeroMesh = LoadHeroMeshFromBinary("Hero_MiniHeroTower.lmesh", "Mesh_MiniHeroTower");
        GameObject miniHeroObj = CreateMeshObject("MiniHeroTower", cityRoot.transform, miniHeroMesh, matMiniHeroTower, miniHeroPos, Quaternion.identity);
        worldMgr.miniHeroTower = miniHeroObj.transform;
        worldMgr.miniHeroTowerRenderer = miniHeroObj.GetComponent<MeshRenderer>();

        // Scale-Inversion Golden Light Tether Beam from raised miniature tower up toward the rising 百米巨塔 (~160m)!
        Vector3 tetherStart = miniHeroPos + new Vector3(0f, 0.52f, 0f);
        Vector3 tetherDir = (new Vector3(8f, 62f, 118f) - tetherStart).normalized;
        Mesh tetherMesh = SaveMesh(ProceduralGeometry.CreateSunbeamShaft(0.08f, 0.40f, 18.0f, 12, "Mesh_CityScaleTether"), "Mesh_CityScaleTether");
        GameObject tetherObj = CreateMeshObject("CityScaleTetherBeam", cityRoot.transform, tetherMesh, matTether, tetherStart, Quaternion.FromToRotation(Vector3.down, tetherDir));
        tetherObj.SetActive(false);
        worldMgr.cityScaleTetherBeam = tetherObj;

        // 3-Tier Misty Megalopolis — ALL neighboring towers lowered 30% so the pulled 百米巨塔 (~160m) truly dwarfs the skyline!
        Mesh cityNearMesh = BuildCityTierMesh("Mesh_CityNear", 14, 24f, 64f, 75f, 13f, 36f, 11, addCanyonPair: true);
        CreateMeshObject("CityNearTier", cityRoot.transform, cityNearMesh, matNear, Vector3.zero, Quaternion.identity);
        CreateMeshObject("CityMidTier", cityRoot.transform, BuildCityTierMesh("Mesh_CityMid", 18, 72f, 138f, 125f, 26f, 66f, 23, addCanyonPair: false), matMid, Vector3.zero, Quaternion.identity);
        CreateMeshObject("CityFarTier", cityRoot.transform, BuildCityTierMesh("Mesh_CityFar", 16, 148f, 235f, 180f, 42f, 102f, 37, addCanyonPair: false), matFar, Vector3.zero, Quaternion.identity);

        // Grounded 148m Hero Skyscraper (~160m total with spire) with Procedural Architectural Window-Grid Emission!
        // Starts at (8, -124, 118) -> rises +54m to (8, -70, 118): spire reaches Y=+90m towering far above every neighbor!
        Mesh heroTowerMesh = SaveMesh(ProceduralGeometry.CreateSteppedMonolith(18f, 18f, 148f, 4, 909, "Mesh_ColossusHeroTower"), "Mesh_ColossusHeroTower");
        GameObject heroTowerObj = CreateMeshObject("ColossusHeroTower", cityRoot.transform, heroTowerMesh, matHeroTower, new Vector3(8f, -124f, 118f), Quaternion.identity);
        worldMgr.colossusHeroTower = heroTowerObj.transform;

        // Scale 2 of "It Was Your Hand" (positioned at Y=44 so Attic Door 1 frames the FULL sculpted palm & all 5 fingers!)
        GameObject skyHandObj = CreateMeshObject("ColossusSkyHand", cityRoot.transform, skyHandMesh, matSkyHand, new Vector3(8f, 44f, 118f), Quaternion.Euler(4f, -12f, 2f));
        skyHandObj.transform.localScale = Vector3.one * 1.05f;
        worldMgr.colossusSkyHand = skyHandObj.transform;
        threeScaleHand.scale2CitySkyHand = skyHandObj.transform;

        // 3 sculpted debris clusters (lean renderer budget)
        Mesh debrisMesh = SaveMesh(ProceduralGeometry.CreateChamferedBox(new Vector3(3.2f, 1.8f, 2.4f), 0.12f, 0.80f, 0.90f, "Mesh_CityDebris"), "Mesh_CityDebris");
        worldMgr.cityDebrisChunks = new Transform[3];
        for (int d = 0; d < 3; d++)
        {
            GameObject dObj = CreateMeshObject($"CityDebris_{d}", cityRoot.transform, debrisMesh, matMid, new Vector3(8f + (d - 1.0f) * 14.0f, 18f, 108f), Quaternion.identity);
            dObj.SetActive(false);
            worldMgr.cityDebrisChunks[d] = dObj.transform;
        }

        // ---- VIGNETTE 1: Mirror Shard in Megacity (Inverted Reflections-City below clouds, 3 renderers) ----
        GameObject vig1Root = new GameObject("Vig1_MirrorShard_InvertedCity");
        vig1Root.transform.SetParent(cityRoot.transform, false);
        GameObject invTower = CreateMeshObject("Vig1_InvertedHeroTower", vig1Root.transform, heroTowerMesh, matHeroTower, new Vector3(8f, 28f, 118f), Quaternion.identity);
        invTower.transform.localScale = new Vector3(1f, -1f, 1f);
        GameObject invCity = CreateMeshObject("Vig1_InvertedCityCluster", vig1Root.transform, cityNearMesh, matMid, new Vector3(0f, -32f, 0f), Quaternion.identity);
        invCity.transform.localScale = new Vector3(1f, -1f, 1f);
        Mesh cloudMirrorMesh = SaveMesh(ProceduralGeometry.CreateWarmLightPoolDisc(130f, 130f, 28, "Mesh_Vig1CloudMirror"), "Mesh_Vig1CloudMirror");
        GameObject cloudMirror = CreateMeshObject("Vig1_CloudMirrorPlane", vig1Root.transform, cloudMirrorMesh, matVig1Mirror, new Vector3(8f, -18f, 92f), Quaternion.identity);
        vig1Root.SetActive(false);
        keepsakeMatrix.vignette1Root = vig1Root;
        keepsakeMatrix.vig1InvertedHeroTower = invTower.transform;
        keepsakeMatrix.vig1InvertedCityCluster = invCity.transform;
        keepsakeMatrix.vig1CloudMirrorPlane = cloudMirror.transform;

        // ---- VIGNETTE 2: Magenta Cube in Megacity (Blueprint Wireframe Ribs + Inner Golden Core, 4 renderers) ----
        GameObject vig2Root = new GameObject("Vig2_MagentaCube_BlueprintTower");
        vig2Root.transform.SetParent(cityRoot.transform, false);
        GameObject goldenCore = CreateMeshObject("Vig2_TowerGoldenCore", vig2Root.transform, miniHeroMesh, matAccent, new Vector3(8f, -66f, 118f), Quaternion.identity);
        goldenCore.transform.localScale = new Vector3(36f, 475f, 36f);
        Mesh ribLowerMesh = SaveMesh(ProceduralGeometry.CreateBlueprintRibCage(22f, 84f, 6, "Mesh_Vig2RibLower"), "Mesh_Vig2RibLower");
        Mesh ribUpperMesh = SaveMesh(ProceduralGeometry.CreateBlueprintRibCage(14f, 64f, 5, "Mesh_Vig2RibUpper"), "Mesh_Vig2RibUpper");
        Mesh scanRingMesh = SaveMesh(ProceduralGeometry.CreateOctagonalPrismRing(15.5f, 1.4f, 1.1f, "Mesh_Vig2ScanRing"), "Mesh_Vig2ScanRing");
        GameObject ribLowObj = CreateMeshObject("Vig2_BlueprintRibLower", vig2Root.transform, ribLowerMesh, matVig2Blueprint, new Vector3(8f, -48f, 118f), Quaternion.identity);
        GameObject ribUpObj = CreateMeshObject("Vig2_BlueprintRibUpper", vig2Root.transform, ribUpperMesh, matVig2Blueprint, new Vector3(8f, 24f, 118f), Quaternion.identity);
        GameObject scanObj = CreateMeshObject("Vig2_BlueprintScanRing", vig2Root.transform, scanRingMesh, matVig2Blueprint, new Vector3(8f, 10f, 118f), Quaternion.identity);
        vig2Root.SetActive(false);
        keepsakeMatrix.vignette2Root = vig2Root;
        keepsakeMatrix.vig2TowerGoldenCore = goldenCore.transform;
        keepsakeMatrix.vig2BlueprintRibLower = ribLowObj.transform;
        keepsakeMatrix.vig2BlueprintRibUpper = ribUpObj.transform;
        keepsakeMatrix.vig2ScanRing = scanObj.transform;

        Texture2D texCityRelic1Albedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic1_TowerLantern_Albedo.png", isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texCityRelic1Normal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic1_TowerLantern_Normal.png", isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Material matCityRelic1 = CreateTriTonePbrMat(
            "Mat_CityRelic1_Pickup", LimenPalette.CityPedestal, LimenPalette.CitySky,
            texCityRelic1Albedo, texCityRelic1Normal,
            bumpScale: 0.85f, smoothness: 0.72f,
            albedoGain: new Vector4(1.14f, 1.12f, 1.10f, 1.02f),
            tileScale: new Vector4(1.0f, 1.0f, 1.25f, 0.95f),
            stencilRef: 1, stencilComp: CompareFunction.Equal,
            emission: new Color(1.0f, 0.78f, 0.42f, 1.0f), emissionStrength: 0.28f,
            usePbrMode: 2.0f, keyLightColor: citySunKey);

        Mesh relic1Mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/Mesh_Relic_1.asset")
                          ?? LoadHeroMeshFromBinary("Hero_Relic1_TowerLantern.lmesh", "Mesh_Relic_1");
        GameObject relic1Obj = CreateMeshObject("CityRelicPickup", cityRoot.transform, relic1Mesh, matCityRelic1, miniHeroPos + new Vector3(0f, 0.66f, 0f), Quaternion.identity);
        relic1Obj.SetActive(false);
        worldMgr.cityRelicPickup = relic1Obj;

        Mesh hintBeamMesh = SaveMesh(ProceduralGeometry.CreateSunbeamShaft(0.18f, 0.34f, 2.2f, 10, "Mesh_HintBeam"), "Mesh_HintBeam");
        GameObject cityBeam = CreateMeshObject("CityHintBeam", cityRoot.transform, hintBeamMesh, matHint, miniHeroPos + new Vector3(0f, 2.20f, 0f), Quaternion.identity);
        cityBeam.SetActive(false);
        worldMgr.cityHintBeam = cityBeam;

        Mesh glyph1 = SaveMesh(ProceduralGeometry.CreateHintGlyphMesh(1, "Mesh_HintGlyph_1"), "Mesh_HintGlyph_1");
        GameObject cityGlyph = CreateMeshObject("CityHintGlyph", cityRoot.transform, glyph1, matAccent, miniHeroPos + new Vector3(0f, 0.72f, 0f), Quaternion.identity);
        cityGlyph.SetActive(false);
        worldMgr.cityHintGlyph = cityGlyph;

        audioSynth.cityBedSource = CreateAudioAnchor("Audio_CityBed", cityRoot.transform, new Vector3(0f, 6f, 18f));
        audioSynth.cityTowerSfxSource = CreateAudioAnchor("Audio_CityTower", cityRoot.transform, new Vector3(8f, 18f, 36f));
        audioSynth.cityPedestalSfxSource = CreateAudioAnchor("Audio_CityPedestal", cityRoot.transform, pedCenter + Vector3.up * 1.2f);

        portalCtrl.cityGroup = new WorldMaterialGroup
        {
            worldRoot = cityRoot,
            opaqueMaterials = new[] { matPedestal, matNear, matMid, matFar, matAccent, matHeroTower, matCityRelic1 },
            skyMaterials = new[] { matSky },
            starfieldMaterials = Array.Empty<Material>(),
            depthPrepassMaterials = Array.Empty<Material>(),
            transparentMaterials = new[] { matSkyHand, matTether, matHint, matVig1Mirror, matVig2Blueprint }
        };
    }

    private static Mesh BuildCityTierMesh(string meshName, int count, float minZ, float maxZ, float halfSpreadX, float minH, float maxH, int seed, bool addCanyonPair)
    {
        var rng = new System.Random(seed);
        var parts = new List<CombineInstance>();

        if (addCanyonPair)
        {
            // Four distinct sculptural landmark silhouettes flanking Door 1's canyon sightline (mirrored 1:1 on the miniature pedestal!):
            // 0 = Archway Monolith, 1 = Cantilevered Terrace Tower, 2 = Twin Towers with Skybridge, 3 = Fluted Stepped Spire
            AddPart(parts, ProceduralGeometry.CreateCityLandmark(0, 1.0f), new Vector3(-13.5f, -26f, 30f), Quaternion.Euler(0, 6f, 0));
            AddPart(parts, ProceduralGeometry.CreateCityLandmark(1, 1.0f), new Vector3( 14.5f, -26f, 34f), Quaternion.Euler(0, -8f, 0));
            AddPart(parts, ProceduralGeometry.CreateCityLandmark(2, 1.0f), new Vector3(-10.0f, -26f, 56f), Quaternion.Euler(0, 3f, 0));
            AddPart(parts, ProceduralGeometry.CreateCityLandmark(3, 1.0f), new Vector3( 12.0f, -26f, 62f), Quaternion.Euler(0, -5f, 0));
        }

        for (int i = 0; i < count; i++)
        {
            float frac = (float)i / Mathf.Max(1, count - 1);
            float baseX = Mathf.Lerp(-halfSpreadX, halfSpreadX, frac);
            float jitterX = (float)(rng.NextDouble() - 0.5) * (halfSpreadX * 0.28f);
            float x = baseX + jitterX;
            if (Mathf.Abs(x - 8f) < 18f) x += (x < 8f) ? -20f : 20f;

            float z = Mathf.Lerp(minZ, maxZ, (float)rng.NextDouble());
            float h = Mathf.Lerp(minH, maxH, (float)rng.NextDouble());
            float w = Mathf.Lerp(7.5f, 17.5f, (float)rng.NextDouble());
            float d = Mathf.Lerp(7.5f, 17.5f, (float)rng.NextDouble());

            Mesh bldg = ProceduralGeometry.CreateSteppedMonolith(w, d, h, 3, seed * 31 + i);
            AddPart(parts, bldg, new Vector3(x, -26f, z), Quaternion.Euler(0, (float)(rng.NextDouble() - 0.5) * 16f, 0));
        }
        return SaveMesh(ProceduralGeometry.CombineMeshes(parts, meshName), meshName);
    }

    // =========================================================================
    // CHAPTER 2: WORLD 2 · STILL SEA (Stencil Ref 2)
    // =========================================================================
    private static void BuildWorld2StillSea(
        Transform parent, LimenPortalController portalCtrl, LimenWorldManager worldMgr,
        ProceduralAudioSynth audioSynth, LimenKeepsakeMatrix keepsakeMatrix,
        LimenProbeAndFakeRig probeRig, Mesh skySphereMesh)
    {
        GameObject seaRoot = new GameObject("World2_StillSea");
        seaRoot.transform.SetParent(parent, false);
        seaRoot.transform.localPosition = new Vector3(-2.15f, 0f, 0.85f);
        seaRoot.transform.localRotation = Quaternion.Euler(0f, -50f, 0f);
        probeRig.world2SeaRoot = seaRoot.transform;

        Texture2D texBasaltAlbedo  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_SeaBasalt_Albedo.png",   isNormalMap: false, maxSize: 512);
        Texture2D texBasaltNormal  = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_SeaBasalt_Normal.png",   isNormalMap: true,  maxSize: 512);
        Texture2D texGraniteAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Vig3Granite_Albedo.png", isNormalMap: false, maxSize: 512);
        Texture2D texGraniteNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Vig3Granite_Normal.png", isNormalMap: true,  maxSize: 512);
        Texture2D texLighthouseAlbedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Vig3Lighthouse_Albedo.png", isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texLighthouseNormal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Vig3Lighthouse_Normal.png", isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Color seaMoonKey = new Color(0.82f, 0.90f, 1.12f, 1.0f);
        Color coastalMoonKey = new Color(0.84f, 0.90f, 1.08f, 1.0f);

        Material matSky = CreateSkyMat("Mat_SeaSky", LimenPalette.SeaSky, 2, CompareFunction.Equal);
        Material matBasalt = CreateTriTonePbrMat(
            "Mat_SeaBasalt", LimenPalette.SeaBasalt, LimenPalette.SeaSky,
            texBasaltAlbedo, texBasaltNormal,
            bumpScale: 1.15f, smoothness: 0.62f,
            albedoGain: new Vector4(1.15f, 1.25f, 1.40f, 1.02f),
            tileScale: new Vector4(0.58f, 0.58f, 0.0f, 0.85f),
            stencilRef: 2, stencilComp: CompareFunction.Equal,
            keyLightColor: seaMoonKey);
        Material matGoldStep = CreateTriTonePbrMat(
            "Mat_SeaGoldStep", LimenPalette.SeaBasalt, LimenPalette.SeaSky,
            texBasaltAlbedo, texBasaltNormal,
            bumpScale: 1.15f, smoothness: 0.66f,
            albedoGain: new Vector4(1.28f, 1.38f, 1.54f, 1.06f),
            tileScale: new Vector4(0.95f, 0.95f, 0.0f, 0.92f),
            stencilRef: 2, stencilComp: CompareFunction.Equal,
            emission: LimenPalette.SeaGoldPath, emissionStrength: 0.0f,
            keyLightColor: seaMoonKey);
        Material matSeaRelic = CreateTriTonePbrMat(
            "Mat_SeaRelic", LimenPalette.SeaBasalt, LimenPalette.SeaSky,
            texBasaltAlbedo, texBasaltNormal,
            bumpScale: 1.05f, smoothness: 0.58f,
            albedoGain: new Vector4(1.10f, 1.15f, 1.25f, 0.95f),
            tileScale: new Vector4(0.85f, 0.85f, 0.0f, 0.90f),
            stencilRef: 2, stencilComp: CompareFunction.Equal,
            emission: LimenPalette.SeaGoldPath, emissionStrength: 0.56f,
            keyLightColor: seaMoonKey);
        Material matSeaConstellationArch = CreateTriTonePbrMat(
            "Mat_SeaConstellationArch", LimenPalette.SeaBasalt, LimenPalette.SeaSky,
            texBasaltAlbedo, texBasaltNormal,
            bumpScale: 0.85f, smoothness: 0.62f,
            albedoGain: new Vector4(0.95f, 0.92f, 0.84f, 0.88f),
            tileScale: new Vector4(0.85f, 0.85f, 0.0f, 0.88f),
            stencilRef: 2, stencilComp: CompareFunction.Equal,
            emission: LimenPalette.SeaGoldPath, emissionStrength: 0.30f,
            keyLightColor: seaMoonKey);
        Material matLighthouseMasonry = CreateTriTonePbrMat(
            "Mat_Vig3LighthouseMasonry", LimenPalette.LighthouseMasonry, LimenPalette.SeaSky,
            texLighthouseAlbedo, texLighthouseNormal,
            bumpScale: 0.90f, smoothness: 0.42f,
            albedoGain: new Vector4(0.92f, 0.96f, 1.04f, 0.95f),
            tileScale: new Vector4(1.0f, 1.0f, 1.45f, 0.92f),
            stencilRef: 2, stencilComp: CompareFunction.Equal,
            usePbrMode: 2.0f, keyLightColor: coastalMoonKey);
        Material matVig3LanternGlass = CreateTriToneMat("Mat_Vig3LanternGlass", LimenPalette.SeaBasalt, LimenPalette.SeaSky, LimenPalette.LighthouseLanternAmber, 0.42f, 2, CompareFunction.Equal);
        Material matStars = CreateTranslucentMat("Mat_SeaStars", LimenPalette.SeaStarTint, LimenPalette.SeaStarTint, 1.1f, 0.35f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, 2, CompareFunction.Equal);
        matStars.renderQueue = 2035;

        Material matWater = CreateWaterMirrorMat("Mat_SeaWaterMirror", LimenPalette.SeaSky, 2, CompareFunction.Equal);
        Material matHint = CreateTranslucentMat("Mat_SeaHint", new Color(0.84f, 0.68f, 0.38f, 0.34f), LimenPalette.SeaGoldPath, 1.8f, 0.7f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, 2, CompareFunction.Equal, softEdgePower: 1.5f);
        Material matVig3Beam = CreateLighthouseBeamMat("Mat_Vig3LighthouseBeam", 2, CompareFunction.Equal);
        Material matVig4Crystal = CreateTranslucentMat("Mat_Vig4CrystalPrism", LimenPalette.VignetteCrystalPrism, new Color(0.88f, 0.68f, 0.98f, 1.0f), 1.7f, 0.95f, CullMode.Back, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 2, CompareFunction.Equal);

        worldMgr.waterMirrorMaterial = matWater;
        keepsakeMatrix.waterMirrorMaterial = matWater;

        CreateMeshObject("SeaSkyDome", seaRoot.transform, skySphereMesh, matSky, Vector3.zero, Quaternion.identity);
        // 540 delicate 1/4-size constellation stars (varied scale & 0.28..1.0 luminance) + exact Y-mirrored lower dome!
        Mesh upperStars = SaveMesh(ProceduralGeometry.CreateStarfieldDome(320f, 540, false, 303, "Mesh_SeaStarsUpper"), "Mesh_SeaStarsUpper");
        Mesh mirroredStars = SaveMesh(ProceduralGeometry.CreateStarfieldDome(320f, 540, true, 303, "Mesh_SeaStarsMirrored"), "Mesh_SeaStarsMirrored");
        CreateMeshObject("SeaUpperStarfield", seaRoot.transform, upperStars, matStars, Vector3.zero, Quaternion.identity);
        GameObject mirroredStarsObj = CreateMeshObject("SeaMirroredStarfield", seaRoot.transform, mirroredStars, matStars, Vector3.zero, Quaternion.identity);
        worldMgr.seaMirroredStarfieldRenderer = mirroredStarsObj.GetComponent<MeshRenderer>();

        Mesh waterMesh = SaveMesh(ProceduralGeometry.CreateSubdividedWaterPlane(320f, 320f, 64, 64, "Mesh_SeaWaterPlane"), "Mesh_SeaWaterPlane");
        CreateMeshObject("SeaWaterSurface", seaRoot.transform, waterMesh, matWater, new Vector3(0f, -0.18f, -8f), Quaternion.identity);

        var basaltParts = new List<CombineInstance>();
        AddPart(basaltParts, ProceduralGeometry.CreateChamferedBox(new Vector3(2.45f, 0.42f, 4.35f), 0.035f), new Vector3(0f, -0.21f, 2.15f), Quaternion.identity);
        AddPart(basaltParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.24f, 0.55f, 0.24f), 0.06f), new Vector3(-1.05f, 0.26f, 3.85f), Quaternion.identity);
        AddPart(basaltParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.24f, 0.55f, 0.24f), 0.06f), new Vector3(1.05f, 0.26f, 3.85f), Quaternion.identity);

        float[] gateXs = { -16f, 16f, -44f, 44f };
        float[] gateZs = { 48f, 48f, 92f, 92f };
        float[] gateHs = { 28f, 28f, 28f, 28f };
        for (int g = 0; g < gateXs.Length; g++)
        {
            AddPart(basaltParts, ProceduralGeometry.CreateChamferedBox(new Vector3(3.2f, gateHs[g], 3.2f), 0.04f), new Vector3(gateXs[g], gateHs[g] * 0.5f - 0.18f, gateZs[g]), Quaternion.identity);
            AddPart(basaltParts, ProceduralGeometry.CreateChamferedBox(new Vector3(3.2f, gateHs[g], 3.2f), 0.04f), new Vector3(gateXs[g], -gateHs[g] * 0.5f - 0.18f, gateZs[g]), Quaternion.identity);
        }
        AddPart(basaltParts, ProceduralGeometry.CreateChamferedBox(new Vector3(36f, 2.4f, 2.8f), 0.04f), new Vector3(0f, 27.5f, 48f), Quaternion.identity);
        AddPart(basaltParts, ProceduralGeometry.CreateChamferedBox(new Vector3(36f, 2.4f, 2.8f), 0.04f), new Vector3(0f, -27.86f, 48f), Quaternion.identity);

        CreateMeshObject("SeaBasaltPierAndHorizon", seaRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(basaltParts, "Mesh_SeaBasalt"), "Mesh_SeaBasalt"), matBasalt, Vector3.zero, Quaternion.identity);

        var stoneParts = new List<CombineInstance>();
        AddPart(stoneParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.96f, 0.14f, 0.72f), 0.07f, 0.82f, 0.92f), Vector3.zero, Quaternion.identity);
        AddPart(stoneParts, ProceduralGeometry.CreateChamferedBox(new Vector3(1.04f, 0.04f, 0.80f), 0.10f, 0.90f, 0.96f), new Vector3(0f, 0.06f, 0f), Quaternion.identity);
        Mesh stoneMesh = SaveMesh(ProceduralGeometry.CombineMeshes(stoneParts, "Mesh_SeaSteppingStone"), "Mesh_SeaSteppingStone");

        worldMgr.steppingStoneRenderers = new Renderer[7];
        for (int s = 0; s < 7; s++)
        {
            float sx = Mathf.Sin(s * 0.65f) * 0.35f;
            float sz = 5.15f + s * 1.15f;
            GameObject stObj = CreateMeshObject($"SeaSteppingStone_{s}", seaRoot.transform, stoneMesh, matGoldStep, new Vector3(sx, -0.10f, sz), Quaternion.identity);
            worldMgr.steppingStoneRenderers[s] = stObj.GetComponent<MeshRenderer>();
        }

        Mesh ringMesh = SaveMesh(ProceduralGeometry.CreateHintGlyphMesh(2, "Mesh_StillnessRing"), "Mesh_StillnessRing");
        GameObject ringObj = CreateMeshObject("SeaStillnessRing", seaRoot.transform, ringMesh, matSeaRelic, new Vector3(0f, 0.03f, 2.65f), Quaternion.Euler(90f, 0f, 0f));
        ringObj.transform.localScale = new Vector3(1.8f, 1.8f, 1.8f);
        worldMgr.stillnessProgressRing = ringObj.transform;

        Texture2D texSeaRelic2Albedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic2_StarAstrolabe_Albedo.png", isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texSeaRelic2Normal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic2_StarAstrolabe_Normal.png", isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Material matSeaRelic2 = CreateTriTonePbrMat(
            "Mat_SeaRelic2_Pickup", LimenPalette.SeaBasalt, LimenPalette.SeaSky,
            texSeaRelic2Albedo, texSeaRelic2Normal,
            bumpScale: 0.80f, smoothness: 0.68f,
            albedoGain: new Vector4(1.22f, 1.20f, 1.18f, 1.06f),
            tileScale: new Vector4(1.0f, 1.0f, 1.65f, 0.92f),
            stencilRef: 2, stencilComp: CompareFunction.Equal,
            emission: new Color(1.0f, 0.88f, 0.58f, 1.0f), emissionStrength: 0.28f,
            usePbrMode: 2.0f, keyLightColor: seaMoonKey);

        Mesh relic2Mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/Mesh_Relic_2.asset")
                          ?? LoadHeroMeshFromBinary("Hero_Relic2_StarAstrolabe.lmesh", "Mesh_Relic_2");
        GameObject relic2Obj = CreateMeshObject("SeaRelicPickup", seaRoot.transform, relic2Mesh, matSeaRelic2, new Vector3(0f, 0.72f, 12.1f), Quaternion.identity);
        relic2Obj.transform.localScale = Vector3.one * 1.45f;
        relic2Obj.SetActive(false);
        worldMgr.seaRelicPickup = relic2Obj;

        Mesh hintBeamMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/Mesh_HintBeam.asset")
                            ?? SaveMesh(ProceduralGeometry.CreateSunbeamShaft(0.18f, 0.34f, 2.2f, 10, "Mesh_HintBeam"), "Mesh_HintBeam");
        GameObject seaBeam = CreateMeshObject("SeaHintBeam", seaRoot.transform, hintBeamMesh, matHint, new Vector3(0f, 2.25f, 2.65f), Quaternion.identity);
        seaBeam.SetActive(false);
        worldMgr.seaHintBeam = seaBeam;

        GameObject seaGlyph = CreateMeshObject("SeaHintGlyph", seaRoot.transform, ringMesh, matSeaRelic, new Vector3(0f, 1.45f, 4.4f), Quaternion.identity);
        seaGlyph.SetActive(false);
        worldMgr.seaHintGlyph = seaGlyph;

        audioSynth.seaBedSource = CreateAudioAnchor("Audio_SeaBed", seaRoot.transform, new Vector3(0f, 1.2f, 10f));
        audioSynth.seaMirrorSfxSource = CreateAudioAnchor("Audio_SeaMirror", seaRoot.transform, new Vector3(0f, 1.5f, 7f));
        audioSynth.seaStepSfxSource = CreateAudioAnchor("Audio_SeaSteps", seaRoot.transform, new Vector3(0f, 0.6f, 11f));

        // ---- VIGNETTE 3: Coastal Spiral-Stone Lighthouse + Glowing Glass Cupola + 12s Sweeping Volumetric Beam + Constellation Arches (5 renderers <= 6) ----
        GameObject vig3Root = new GameObject("Vig3_TowerLamp_LighthouseArches");
        vig3Root.transform.SetParent(seaRoot.transform, false);
        Mesh spiralTowerMesh = LoadHeroMeshFromBinary("Hero_Vig3Lighthouse.lmesh", "Mesh_Vig3LighthouseTower");
        GameObject beaconObj = CreateMeshObject("Vig3_LighthouseBeaconCore", vig3Root.transform, spiralTowerMesh, matLighthouseMasonry, new Vector3(0f, -0.5f, 58f), Quaternion.identity);
        Mesh cupolaMesh = SaveMesh(ProceduralGeometry.CreateLighthouseLanternCupola("Mesh_Vig3LighthouseCupola", cupolaLocalY: 17.80f, waterY: -0.18f), "Mesh_Vig3LighthouseCupola");
        GameObject cupolaObj = CreateMeshObject("Vig3_LighthouseGlassCupola", vig3Root.transform, cupolaMesh, matVig3LanternGlass, new Vector3(0f, 17.80f, 58f), Quaternion.identity);
        cupolaObj.transform.localScale = new Vector3(0.001f, 0.001f, 0.001f); // Sculpted Hero_Vig3Lighthouse includes full lantern room & bronze cupola
        Mesh lighthouseBeamMesh = SaveMesh(ProceduralGeometry.CreateSunbeamShaft(1.25f, 8.8f, 54f, 20, "Mesh_Vig3LighthouseBeam"), "Mesh_Vig3LighthouseBeam");
        GameObject sweepObj = CreateMeshObject("Vig3_LighthouseSweepBeam", vig3Root.transform, lighthouseBeamMesh, matVig3Beam, new Vector3(0f, 18.90f, 58f), Quaternion.Euler(0f, 36f, 0f) * Quaternion.Euler(76f, 0f, 0f));
        Mesh archNearMesh = SaveMesh(ProceduralGeometry.CreateConstellationArchSet(2, 14f, 10f, 6.2f, 4.8f, "Mesh_Vig3ArchNear"), "Mesh_Vig3ArchNear");
        Mesh archFarMesh = SaveMesh(ProceduralGeometry.CreateConstellationArchSet(2, 30f, 10f, 11.0f, 7.6f, "Mesh_Vig3ArchFar"), "Mesh_Vig3ArchFar");
        GameObject archNearObj = CreateMeshObject("Vig3_ConstellationArchesNear", vig3Root.transform, archNearMesh, matSeaConstellationArch, Vector3.zero, Quaternion.identity);
        GameObject archFarObj = CreateMeshObject("Vig3_ConstellationArchesFar", vig3Root.transform, archFarMesh, matSeaConstellationArch, Vector3.zero, Quaternion.identity);
        vig3Root.SetActive(false);
        keepsakeMatrix.vignette3Root = vig3Root;
        keepsakeMatrix.vig3LighthouseBeacon = beaconObj.transform;
        keepsakeMatrix.vig3LighthouseCupola = cupolaObj.transform;
        keepsakeMatrix.vig3LighthouseSweepBeam = sweepObj.transform;
        keepsakeMatrix.vig3ConstellationArchesNear = archNearObj.transform;
        keepsakeMatrix.vig3ConstellationArchesFar = archFarObj.transform;

        // ---- VIGNETTE 4: Magenta Cube in Still Sea (Quantized Twilight Prism Ripples + Ascending Crystal Stair, 4 renderers) ----
        GameObject vig4Root = new GameObject("Vig4_MagentaCube_CrystalPrisms");
        vig4Root.transform.SetParent(seaRoot.transform, false);
        Mesh stairLowMesh = SaveMesh(ProceduralGeometry.CreateAscendingCrystalStair(8, -0.05f, 4.8f, 0.24f, 0.95f, 2.2f, "Mesh_Vig4StairLower"), "Mesh_Vig4StairLower");
        Mesh stairUpMesh = SaveMesh(ProceduralGeometry.CreateAscendingCrystalStair(10, 1.85f, 12.4f, 0.34f, 1.15f, 1.85f, "Mesh_Vig4StairUpper"), "Mesh_Vig4StairUpper");
        Mesh prismRingAMesh = SaveMesh(ProceduralGeometry.CreateOctagonalPrismRing(5.4f, 0.26f, 0.22f, "Mesh_Vig4PrismRingA"), "Mesh_Vig4PrismRingA");
        Mesh prismRingBMesh = SaveMesh(ProceduralGeometry.CreateOctagonalPrismRing(9.8f, 0.32f, 0.28f, "Mesh_Vig4PrismRingB"), "Mesh_Vig4PrismRingB");
        GameObject stairLowObj = CreateMeshObject("Vig4_CrystalStairLower", vig4Root.transform, stairLowMesh, matVig4Crystal, Vector3.zero, Quaternion.identity);
        GameObject stairUpObj = CreateMeshObject("Vig4_CrystalStairUpper", vig4Root.transform, stairUpMesh, matVig4Crystal, Vector3.zero, Quaternion.identity);
        GameObject ringAObj = CreateMeshObject("Vig4_PrismRippleRingA", vig4Root.transform, prismRingAMesh, matVig4Crystal, new Vector3(0f, 0.04f, 11.5f), Quaternion.identity);
        GameObject ringBObj = CreateMeshObject("Vig4_PrismRippleRingB", vig4Root.transform, prismRingBMesh, matVig4Crystal, new Vector3(0f, 0.14f, 16.5f), Quaternion.identity);
        vig4Root.SetActive(false);
        keepsakeMatrix.vignette4Root = vig4Root;
        keepsakeMatrix.vig4CrystalStairLower = stairLowObj.transform;
        keepsakeMatrix.vig4CrystalStairUpper = stairUpObj.transform;
        keepsakeMatrix.vig4PrismRingA = ringAObj.transform;
        keepsakeMatrix.vig4PrismRingB = ringBObj.transform;

        portalCtrl.seaGroup = new WorldMaterialGroup
        {
            worldRoot = seaRoot,
            opaqueMaterials = new[] { matBasalt, matGoldStep, matSeaRelic, matSeaConstellationArch, matSeaRelic2, matLighthouseMasonry, matVig3LanternGlass },
            skyMaterials = new[] { matSky },
            starfieldMaterials = new[] { matStars },
            depthPrepassMaterials = Array.Empty<Material>(),
            transparentMaterials = new[] { matWater, matHint, matVig3Beam, matVig4Crystal }
        };
    }

    // =========================================================================
    // CHAPTER 3: WORLD 3 · THE BACKSIDE (Stencil Ref 3 — Bilingual Notes, Gizmo, Stage Flats!)
    // =========================================================================
    private static void BuildWorld3Backside(
        Transform parent, LimenPortalController portalCtrl, LimenWorldManager worldMgr,
        ProceduralAudioSynth audioSynth, LimenKeepsakeMatrix keepsakeMatrix,
        LimenProbeAndFakeRig probeRig, Mesh skySphereMesh)
    {
        GameObject backRoot = new GameObject("World3_Backside");
        backRoot.transform.SetParent(parent, false);
        backRoot.transform.localPosition = new Vector3(1.75f, 0f, 0.85f);
        backRoot.transform.localRotation = Quaternion.Euler(0f, -120f, 0f);
        probeRig.world3BacksideRoot = backRoot.transform;

        Material matSky = CreateSkyMat("Mat_BacksideSky", LimenPalette.BacksideSky, 3, CompareFunction.Equal);
        Material matGrid = CreateGridBacksideMat("Mat_BacksideGrid", LimenPalette.BacksideSky, 3, CompareFunction.Equal);
        keepsakeMatrix.backsideSkyMaterial = matSky;
        keepsakeMatrix.backsideGridMaterial = matGrid;
        Material matWire = CreateTriToneMat("Mat_BacksideWire", new LimenPalette.TriToneSpec
        {
            Top = LimenPalette.Hex("#6B727D"),
            LitSide = LimenPalette.BacksideWireStrut,
            DarkSide = LimenPalette.Hex("#353B45"),
            BottomTint = LimenPalette.Hex("#2F343D"),
            LightDir = new Vector3(-0.4f, 0.7f, -0.58f).normalized,
            HeightMin = 0f, HeightMax = 6f, HeightStrength = 0.2f
        }, LimenPalette.BacksideSky, Color.black, 0f, 3, CompareFunction.Equal);

        Material matPlywood = CreateTriToneMat("Mat_BacksidePlywood", LimenPalette.BacksidePlywood, LimenPalette.BacksideSky, Color.black, 0f, 3, CompareFunction.Equal);
        Material matBracePine = CreateTriToneMat("Mat_BacksideBracePine", LimenPalette.BacksideBracePine, LimenPalette.BacksideSky, Color.black, 0f, 3, CompareFunction.Equal);

        Material matGizmoX = CreateTriToneMat("Mat_BacksideGizmoX", LimenPalette.BacksideNoteSlab, LimenPalette.BacksideSky, LimenPalette.GizmoRed, 0.65f, 3, CompareFunction.Equal);
        Material matGizmoY = CreateTriToneMat("Mat_BacksideGizmoY", LimenPalette.BacksideNoteSlab, LimenPalette.BacksideSky, LimenPalette.GizmoGreen, 0.65f, 3, CompareFunction.Equal);
        Material matGizmoZ = CreateTriToneMat("Mat_BacksideGizmoZ", LimenPalette.BacksideNoteSlab, LimenPalette.BacksideSky, LimenPalette.GizmoBlue, 0.65f, 3, CompareFunction.Equal);

        Material matMissingCube = CreateMissingShaderMat("Mat_BacksideMissingCube", LimenPalette.BacksideSky, 3, CompareFunction.Equal);
        Material matMagentaWire = CreateTriToneMat("Mat_BacksideMagentaWire", LimenPalette.BacksideNoteSlab, LimenPalette.BacksideSky, LimenPalette.BacksideMagentaAccent, 0.76f, 3, CompareFunction.Equal);
        Material matCompiled = CreateTriToneMat("Mat_BacksideCompiled", LimenPalette.AtticCedar, LimenPalette.BacksideSky, LimenPalette.WarmAmberSafe, 0.28f, 3, CompareFunction.Equal);
        Material matHint = CreateTranslucentMat("Mat_BacksideHint", new Color(0.85f, 0.28f, 0.94f, 0.30f), LimenPalette.BacksideMagentaAccent, 1.8f, 0.7f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, 3, CompareFunction.Equal, softEdgePower: 1.5f);

        // Bilingual Chinese + English 512x512 Sticky Notes with >=14% horizontal margins (ZERO clipping!)
        Texture2D noteTex0 = SavePngTexture(ProceduralGeometry.CreateBilingualStickyNoteTexture("TODO #01", "门3待完工", "[X] PORTAL", 0), "Tex_StickyNote_0");
        Texture2D noteTex1 = SavePngTexture(ProceduralGeometry.CreateBilingualStickyNoteTexture("WIP: 门背", "闲人免入", "BACKSTAGE", 1), "Tex_StickyNote_1");
        Texture2D noteTex2 = SavePngTexture(ProceduralGeometry.CreateBilingualStickyNoteTexture("MISSING", "缺着色器", "--> 拖入槽", 2), "Tex_StickyNote_2");
        Texture2D noteTexDyn = SavePngTexture(ProceduralGeometry.CreateBilingualStickyNoteTexture("RUN #01  0/6", "静海静止 0秒", "STILL 0S", 1), "Tex_StickyNote_Dynamic");

        Material matNote0 = CreateStickyNoteMat("Mat_BacksideNote_0", noteTex0, LimenPalette.BacksideSky, 3, CompareFunction.Equal, useTopFaceUV: false);
        Material matNote1 = CreateStickyNoteMat("Mat_BacksideNote_1", noteTex1, LimenPalette.BacksideSky, 3, CompareFunction.Equal, useTopFaceUV: false);
        Material matNote2 = CreateStickyNoteMat("Mat_BacksideNote_2", noteTex2, LimenPalette.BacksideSky, 3, CompareFunction.Equal, useTopFaceUV: false);
        Material matNoteDyn = CreateStickyNoteMat("Mat_BacksideNote_Dynamic", noteTexDyn, LimenPalette.BacksideSky, 3, CompareFunction.Equal, useTopFaceUV: false);

        Material matVig5Spot = CreateTranslucentMat("Mat_Vig5StageSpot", LimenPalette.VignetteStageGoldSpot, new Color(0.98f, 0.84f, 0.56f, 0.65f), 1.6f, 0.55f, CullMode.Off, BlendMode.SrcAlpha, BlendMode.One, 3, CompareFunction.Equal, softEdgePower: 1.85f);
        Material matVig5Pool = CreateTranslucentMat("Mat_Vig5StagePool", new Color(0.95f, 0.78f, 0.46f, 0.55f), Color.clear, 2f, 0f, CullMode.Back, BlendMode.SrcAlpha, BlendMode.One, 3, CompareFunction.Equal);
        Material matVig5Shadow = CreateTranslucentMat("Mat_Vig5StencilShadow", new Color(0.10f, 0.08f, 0.12f, 0.62f), Color.clear, 2f, 0f, CullMode.Back, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 3, CompareFunction.Equal);
        Material matVig6Glass = CreateTranslucentMat("Mat_Vig6MonitorGlass", LimenPalette.VignetteMonitorGlass, new Color(0.54f, 0.66f, 0.85f, 0.85f), 2.4f, 0.65f, CullMode.Back, BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, 3, CompareFunction.Equal);

        worldMgr.compiledTriToneMaterial = matCompiled;

        CreateMeshObject("BacksideSkyDome", backRoot.transform, skySphereMesh, matSky, Vector3.zero, Quaternion.identity);

        // Unfinished Greybox Developer Studio Room
        var gridParts = new List<CombineInstance>();
        AddPart(gridParts, ProceduralGeometry.CreateChamferedBox(new Vector3(14f, 0.36f, 16f), 0.02f), new Vector3(0f, -0.18f, 7.6f), Quaternion.identity);
        AddPart(gridParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.42f, 3.2f, 9.5f), 0.03f), new Vector3(-4.8f, 1.6f, 6.2f), Quaternion.identity);
        AddPart(gridParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.42f, 2.4f, 7.8f), 0.03f), new Vector3(4.8f, 1.2f, 5.4f), Quaternion.identity);
        AddPart(gridParts, ProceduralGeometry.CreateChamferedBox(new Vector3(10.2f, 3.8f, 0.48f), 0.03f), new Vector3(0f, 1.9f, 10.6f), Quaternion.identity);
        for (int st = 0; st < 5; st++)
        {
            AddPart(gridParts, ProceduralGeometry.CreateChamferedBox(new Vector3(1.6f, 0.24f * (st + 1), 0.45f), 0.04f), new Vector3(1.95f, 0.12f * (st + 1), 6.6f + st * 0.45f), Quaternion.identity);
        }
        CreateMeshObject("BacksideGreyboxGeometry", backRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(gridParts, "Mesh_BacksideGridRoom"), "Mesh_BacksideGridRoom"), matGrid, Vector3.zero, Quaternion.identity);

        // TWO ANGLED MOVIE-SET THEATRE FLATS WITH DIAGONAL REAR TIMBER BRACES (literal plywood backs of World 1 & World 2!)
        var flatPlywood = new List<CombineInstance>();
        var flatBraces = new List<CombineInstance>();
        void AddTheatreFlat(Vector3 pos, float rotY)
        {
            Quaternion r = Quaternion.Euler(0f, rotY, 0f);
            // Large angled plywood backdrop board
            AddPart(flatPlywood, ProceduralGeometry.CreateChamferedBox(new Vector3(3.2f, 2.95f, 0.08f), 0.03f, 0.72f), pos + r * new Vector3(0f, 1.48f, 0f), r);
            // Perimeter wooden batten frame on the exposed backstage rear (-Z local)
            AddPart(flatBraces, ProceduralGeometry.CreateChamferedBox(new Vector3(3.16f, 0.10f, 0.07f), 0.06f), pos + r * new Vector3(0f, 0.08f, -0.07f), r);
            AddPart(flatBraces, ProceduralGeometry.CreateChamferedBox(new Vector3(3.16f, 0.10f, 0.07f), 0.06f), pos + r * new Vector3(0f, 2.88f, -0.07f), r);
            AddPart(flatBraces, ProceduralGeometry.CreateChamferedBox(new Vector3(3.16f, 0.09f, 0.07f), 0.06f), pos + r * new Vector3(0f, 1.48f, -0.07f), r);
            AddPart(flatBraces, ProceduralGeometry.CreateChamferedBox(new Vector3(0.10f, 2.92f, 0.07f), 0.06f), pos + r * new Vector3(-1.52f, 1.48f, -0.07f), r);
            AddPart(flatBraces, ProceduralGeometry.CreateChamferedBox(new Vector3(0.10f, 2.92f, 0.07f), 0.06f), pos + r * new Vector3(1.52f, 1.48f, -0.07f), r);
            // Two diagonal rear A-frame stage braces propping the flat upright + weighted sandbag base blocks!
            for (int side = -1; side <= 1; side += 2)
            {
                float bx = side * 0.92f;
                AddPart(flatBraces, ProceduralGeometry.CreateChamferedBox(new Vector3(0.09f, 2.55f, 0.09f), 0.06f), pos + r * new Vector3(bx, 1.05f, -0.68f), r * Quaternion.Euler(-28f, 0f, 0f));
                AddPart(flatBraces, ProceduralGeometry.CreateChamferedBox(new Vector3(0.09f, 0.09f, 1.32f), 0.06f), pos + r * new Vector3(bx, 0.05f, -0.68f), r);
                AddPart(flatBraces, ProceduralGeometry.CreateChamferedBox(new Vector3(0.32f, 0.16f, 0.36f), 0.12f), pos + r * new Vector3(bx, 0.12f, -1.16f), r);
            }
        }
        AddTheatreFlat(new Vector3(-3.05f, 0f, 5.25f), -52f);
        AddTheatreFlat(new Vector3(3.05f, 0f, 5.15f), 52f);
        CreateMeshObject("BacksideStageFlats_Plywood", backRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(flatPlywood, "Mesh_BacksideFlatsPlywood"), "Mesh_BacksideFlatsPlywood"), matPlywood, Vector3.zero, Quaternion.identity);
        CreateMeshObject("BacksideStageFlats_Braces", backRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(flatBraces, "Mesh_BacksideFlatsBraces"), "Mesh_BacksideFlatsBraces"), matBracePine, Vector3.zero, Quaternion.identity);

        // Wireframe Scaffolding Arch + Pedestal Target Slot Cradle
        var wireParts = new List<CombineInstance>();
        AddPart(wireParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.06f, 4.2f, 0.06f), 0.08f), new Vector3(-2.1f, 2.1f, 3.4f), Quaternion.identity);
        AddPart(wireParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.06f, 4.2f, 0.06f), 0.08f), new Vector3(2.1f, 2.1f, 3.4f), Quaternion.identity);
        AddPart(wireParts, ProceduralGeometry.CreateChamferedBox(new Vector3(4.3f, 0.06f, 0.06f), 0.08f), new Vector3(0f, 4.2f, 3.4f), Quaternion.identity);
        AddPart(wireParts, ProceduralGeometry.CreateChamferedBox(new Vector3(4.3f, 0.05f, 0.05f), 0.08f), new Vector3(0f, 3.6f, 3.4f), Quaternion.identity);
        AddPart(wireParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.05f, 3.8f, 0.05f), 0.08f), new Vector3(-2.1f, 1.9f, 7.6f), Quaternion.identity);
        AddPart(wireParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.05f, 3.8f, 0.05f), 0.08f), new Vector3(2.1f, 1.9f, 7.6f), Quaternion.identity);
        AddPart(wireParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.05f, 0.05f, 4.2f), 0.08f), new Vector3(-2.1f, 3.8f, 5.5f), Quaternion.identity);
        AddPart(wireParts, ProceduralGeometry.CreateChamferedBox(new Vector3(0.05f, 0.05f, 4.2f), 0.08f), new Vector3(2.1f, 3.8f, 5.5f), Quaternion.identity);
        AddPart(wireParts, ProceduralGeometry.CreateWireframeCage(new Vector3(0.38f, 0.38f, 0.38f), 0.022f), new Vector3(0f, 1.12f, 3.45f), Quaternion.identity);
        CreateMeshObject("BacksideWireScaffolding", backRoot.transform, SaveMesh(ProceduralGeometry.CombineMeshes(wireParts, "Mesh_BacksideWire"), "Mesh_BacksideWire"), matWire, Vector3.zero, Quaternion.identity);

        // 3-Axis RGB Transform Gizmo hovering crisply over the Shader Slot Pedestal!
        Mesh gizmoArrowMesh = SaveMesh(ProceduralGeometry.CreateGizmoArrowMesh(0.46f, 0.018f, "Mesh_GizmoArrow"), "Mesh_GizmoArrow");
        Vector3 gizmoOrigin = new Vector3(0f, 1.12f, 3.45f);
        CreateMeshObject("BacksideGizmo_X", backRoot.transform, gizmoArrowMesh, matGizmoX, gizmoOrigin, Quaternion.Euler(0f, 0f, -90f));
        CreateMeshObject("BacksideGizmo_Y", backRoot.transform, gizmoArrowMesh, matGizmoY, gizmoOrigin, Quaternion.identity);
        CreateMeshObject("BacksideGizmo_Z", backRoot.transform, gizmoArrowMesh, matGizmoZ, gizmoOrigin, Quaternion.Euler(90f, 0f, 0f));

        // 3 Floating Bilingual Chinese+English Sticky-Note Monoliths
        Mesh noteMesh = SaveMesh(ProceduralGeometry.CreateStickyNoteSlab(0.88f, 0.88f, 0.048f, "Mesh_StickyNoteSlab"), "Mesh_StickyNoteSlab");
        Material[] noteMats = { matNote0, matNote1, matNote2 };
        worldMgr.stickyNoteMonoliths = new Transform[3];
        Vector3[] notePos = { new Vector3(-1.58f, 1.82f, 3.65f), new Vector3(1.56f, 1.98f, 3.95f), new Vector3(0.24f, 2.34f, 5.35f) };
        Vector3[] noteRot = { new Vector3(4f, -20f, -3f), new Vector3(-4f, 18f, 4f), new Vector3(3f, 5f, -2f) };
        for (int n = 0; n < 3; n++)
        {
            GameObject nObj = CreateMeshObject($"BacksideStickyNote_{n}", backRoot.transform, noteMesh, noteMats[n], notePos[n], Quaternion.Euler(noteRot[n]));
            worldMgr.stickyNoteMonoliths[n] = nObj.transform;
        }

        // Dynamic Run-Stats Sticky Note mounted on the left plywood flat (updates from real local persistent stats!)
        GameObject dynNoteObj = CreateMeshObject("BacksideStickyNote_DynamicStat", backRoot.transform, noteMesh, matNoteDyn, new Vector3(-2.32f, 1.62f, 4.58f), Quaternion.Euler(0f, -52f, 2f));
        worldMgr.dynamicStatNoteRenderer = dynNoteObj.GetComponent<MeshRenderer>();

        // Missing-Shader Pedestal
        Mesh pedMesh = SaveMesh(ProceduralGeometry.CreateChamferedBox(new Vector3(0.86f, 0.92f, 0.86f), 0.04f, 0.72f, 0.88f, "Mesh_ShaderSlotPedestal"), "Mesh_ShaderSlotPedestal");
        GameObject pedObj = CreateMeshObject("ShaderSlotPedestal", backRoot.transform, pedMesh, matGrid, new Vector3(0f, 0.46f, 3.45f), Quaternion.identity);
        worldMgr.shaderSlotPedestalRenderer = pedObj.GetComponent<MeshRenderer>();

        GameObject slotTarget = new GameObject("ShaderSlotTarget");
        slotTarget.transform.SetParent(backRoot.transform, false);
        slotTarget.transform.localPosition = new Vector3(0f, 1.12f, 3.45f);
        worldMgr.shaderSlotTarget = slotTarget.transform;

        // Signature Saturated Magenta/Obsidian Missing-Shader Cube + Crisp Glowing Selection Wireframe Cage
        Mesh magentaMesh = SaveMesh(ProceduralGeometry.CreateChamferedBox(new Vector3(0.32f, 0.32f, 0.32f), 0.07f, 0.86f, 0.94f, "Mesh_MagentaAccentCube"), "Mesh_MagentaAccentCube");
        GameObject magObj = CreateMeshObject("MagentaAccentCube", backRoot.transform, magentaMesh, matMissingCube, new Vector3(-0.88f, 1.18f, 2.85f), Quaternion.Euler(14f, 28f, 10f));
        Mesh magCageMesh = SaveMesh(ProceduralGeometry.CreateWireframeCage(new Vector3(0.40f, 0.40f, 0.40f), 0.015f, "Mesh_MagentaWireCage"), "Mesh_MagentaWireCage");
        CreateMeshObject("MagentaWireCage", magObj.transform, magCageMesh, matMagentaWire, Vector3.zero, Quaternion.identity);
        worldMgr.magentaAccentCube = magObj.transform;
        worldMgr.magentaCubeRenderer = magObj.GetComponent<MeshRenderer>();

        Texture2D texBackRelic3Albedo = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic3_BronzeCube_Albedo.png", isNormalMap: false, maxSize: 512, TextureWrapMode.Clamp);
        Texture2D texBackRelic3Normal = LoadAndConfigurePbrTexture($"{PbrTexDir}/Limen_Relic3_BronzeCube_Normal.png", isNormalMap: true,  maxSize: 512, TextureWrapMode.Clamp);
        Material matBacksideRelic3 = CreateTriTonePbrMat(
            "Mat_BacksideRelic3_Pickup", LimenPalette.PlaqueWalnut, LimenPalette.BacksideSky,
            texBackRelic3Albedo, texBackRelic3Normal,
            bumpScale: 0.85f, smoothness: 0.64f,
            albedoGain: new Vector4(1.90f, 1.86f, 1.94f, 1.14f),
            tileScale: new Vector4(1.0f, 1.0f, 1.55f, 0.95f),
            stencilRef: 3, stencilComp: CompareFunction.Equal,
            emission: new Color(1.0f, 0.72f, 1.0f, 1.0f), emissionStrength: 0.32f,
            usePbrMode: 2.0f);

        Mesh relic3Mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/Mesh_Relic_3.asset")
                          ?? LoadHeroMeshFromBinary("Hero_Relic3_BronzeCube.lmesh", "Mesh_Relic_3");
        GameObject relic3Obj = CreateMeshObject("BacksideRelicPickup", backRoot.transform, relic3Mesh, matBacksideRelic3, new Vector3(0f, 1.56f, 3.45f), Quaternion.identity);
        relic3Obj.SetActive(false);
        worldMgr.backsideRelicPickup = relic3Obj;

        Mesh hintBeamMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{MeshDir}/Mesh_HintBeam.asset")
                            ?? SaveMesh(ProceduralGeometry.CreateSunbeamShaft(0.18f, 0.34f, 2.2f, 10, "Mesh_HintBeam"), "Mesh_HintBeam");
        GameObject backBeam = CreateMeshObject("BacksideHintBeam", backRoot.transform, hintBeamMesh, matHint, new Vector3(-0.88f, 3.15f, 2.85f), Quaternion.identity);
        backBeam.SetActive(false);
        worldMgr.backsideHintBeam = backBeam;

        Mesh glyph3 = SaveMesh(ProceduralGeometry.CreateHintGlyphMesh(3, "Mesh_HintGlyph_3"), "Mesh_HintGlyph_3");
        GameObject backGlyph = CreateMeshObject("BacksideHintGlyph", backRoot.transform, glyph3, matMagentaWire, new Vector3(-0.42f, 1.55f, 3.15f), Quaternion.identity);
        backGlyph.SetActive(false);
        worldMgr.backsideHintGlyph = backGlyph;

        audioSynth.backsideBedSource = CreateAudioAnchor("Audio_BacksideBed", backRoot.transform, new Vector3(0f, 2.0f, 6.0f));
        audioSynth.backsideSlotSfxSource = CreateAudioAnchor("Audio_BacksideSlot", backRoot.transform, new Vector3(0f, 1.1f, 3.45f));
        audioSynth.backsideAmbientSfxSource = CreateAudioAnchor("Audio_BacksideNotes", backRoot.transform, new Vector3(-1.8f, 1.8f, 4.0f));

        // ---- VIGNETTE 5: Tower Lamp in Backside (Golden-Hour Theater Stage + Stencil Shadows, 4 renderers) ----
        GameObject vig5Root = new GameObject("Vig5_TowerLamp_GoldenStage");
        vig5Root.transform.SetParent(backRoot.transform, false);
        Mesh stageSpotMesh = SaveMesh(ProceduralGeometry.CreateSunbeamShaft(0.45f, 2.4f, 5.2f, 16, "Mesh_Vig5StageSpot"), "Mesh_Vig5StageSpot");
        Mesh stagePoolMesh = SaveMesh(ProceduralGeometry.CreateWarmLightPoolDisc(3.2f, 2.8f, 28, "Mesh_Vig5StagePool"), "Mesh_Vig5StagePool");
        Mesh goboShadowMesh = SaveMesh(ProceduralGeometry.CreateStencilShadowGobo(3.8f, 3.2f, "Mesh_Vig5StencilShadow"), "Mesh_Vig5StencilShadow");
        GameObject spotKey = CreateMeshObject("Vig5_StageKeySpotCone", vig5Root.transform, stageSpotMesh, matVig5Spot, new Vector3(-1.6f, 3.85f, 3.2f), Quaternion.Euler(-18f, -8f, 14f));
        GameObject spotRim = CreateMeshObject("Vig5_StageRimSpotCone", vig5Root.transform, stageSpotMesh, matVig5Spot, new Vector3(1.8f, 3.75f, 3.5f), Quaternion.Euler(-16f, 12f, -16f));
        GameObject floorPool = CreateMeshObject("Vig5_TheaterFloorPool", vig5Root.transform, stagePoolMesh, matVig5Pool, new Vector3(0f, 0.015f, 3.55f), Quaternion.identity);
        GameObject goboObj = CreateMeshObject("Vig5_StencilShadowGobo", vig5Root.transform, goboShadowMesh, matVig5Shadow, new Vector3(0f, 0.025f, 3.65f), Quaternion.identity);
        vig5Root.SetActive(false);
        keepsakeMatrix.vignette5Root = vig5Root;
        keepsakeMatrix.vig5StageKeySpot = spotKey.transform;
        keepsakeMatrix.vig5StageRimSpot = spotRim.transform;
        keepsakeMatrix.vig5TheaterFloorPool = floorPool.transform;
        keepsakeMatrix.vig5StencilShadowGobo = goboObj.transform;

        // ---- VIGNETTE 6: Mirror Shard in Backside (Director's Monitor + Floating Miniature Attic, 5 renderers) ----
        GameObject vig6Root = new GameObject("Vig6_MirrorShard_DirectorMonitor");
        vig6Root.transform.SetParent(backRoot.transform, false);
        Mesh monBezelMesh = SaveMesh(ProceduralGeometry.CreateDirectorMonitorFrame(3.1f, 1.95f, 0.18f, "Mesh_Vig6MonitorBezel"), "Mesh_Vig6MonitorBezel");
        Mesh monGlassMesh = SaveMesh(ProceduralGeometry.CreateChamferedBox(new Vector3(3.04f, 1.88f, 0.045f), 0.04f, 0.85f, 0.94f, "Mesh_Vig6MonitorGlass"), "Mesh_Vig6MonitorGlass");
        Mesh miniAtticMesh = SaveMesh(ProceduralGeometry.CreateMiniAtticDiorama(1.15f, "Mesh_Vig6MiniAttic"), "Mesh_Vig6MiniAttic");
        Mesh miniGlowMesh = SaveMesh(ProceduralGeometry.CreateSunbeamShaft(0.18f, 0.55f, 1.15f, 14, "Mesh_Vig6MiniGlow"), "Mesh_Vig6MiniGlow");
        Mesh miniRingMesh = SaveMesh(ProceduralGeometry.CreateOctagonalPrismRing(0.92f, 0.038f, 0.038f, "Mesh_Vig6MiniRing"), "Mesh_Vig6MiniRing");
        GameObject bezelObj = CreateMeshObject("Vig6_MonitorBezelFrame", vig6Root.transform, monBezelMesh, matWire, new Vector3(0f, 2.05f, 5.45f), Quaternion.identity);
        GameObject glassObj = CreateMeshObject("Vig6_MonitorMirrorGlass", vig6Root.transform, monGlassMesh, matVig6Glass, new Vector3(0f, 2.05f, 5.49f), Quaternion.identity);
        GameObject miniAtticObj = CreateMeshObject("Vig6_MiniAtticShell", vig6Root.transform, miniAtticMesh, matCompiled, new Vector3(0f, 1.72f, 4.92f), Quaternion.Euler(8f, -18f, 0f));
        GameObject miniGlowObj = CreateMeshObject("Vig6_MiniAtticWarmLight", vig6Root.transform, miniGlowMesh, matVig5Spot, new Vector3(0f, 2.28f, 4.92f), Quaternion.Euler(0f, 0f, -18f));
        GameObject miniRingObj = CreateMeshObject("Vig6_MiniAtticHoverRing", vig6Root.transform, miniRingMesh, matCompiled, new Vector3(0f, 1.96f, 4.92f), Quaternion.Euler(14f, 0f, 8f));
        vig6Root.SetActive(false);
        keepsakeMatrix.vignette6Root = vig6Root;
        keepsakeMatrix.vig6MonitorBezel = bezelObj.transform;
        keepsakeMatrix.vig6MonitorGlass = glassObj.transform;
        keepsakeMatrix.vig6MiniAtticShell = miniAtticObj.transform;
        keepsakeMatrix.vig6MiniAtticGlow = miniGlowObj.transform;
        keepsakeMatrix.vig6MiniAtticRing = miniRingObj.transform;

        portalCtrl.backsideGroup = new WorldMaterialGroup
        {
            worldRoot = backRoot,
            opaqueMaterials = new[]
            {
                matGrid, matWire, matPlywood, matBracePine,
                matGizmoX, matGizmoY, matGizmoZ,
                matNote0, matNote1, matNote2, matNoteDyn, matMissingCube, matMagentaWire, matCompiled, matBacksideRelic3
            },
            skyMaterials = new[] { matSky },
            starfieldMaterials = Array.Empty<Material>(),
            depthPrepassMaterials = Array.Empty<Material>(),
            transparentMaterials = new[] { matHint, matVig5Spot, matVig5Pool, matVig5Shadow, matVig6Glass }
        };
    }

    // =========================================================================
    // ASSET & OBJECT FACTORIES
    // =========================================================================
    private static void EnsureDirectories()
    {
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Limen/Generated/Meshes"));
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Limen/Generated/Materials"));
        Directory.CreateDirectory(Path.Combine(Application.dataPath, "Limen/Generated/Textures"));
    }

    private static Mesh LoadHeroMeshFromBinary(string lmeshFileName, string assetName, bool applySkyHandShading = false)
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string fullPath = Path.Combine(projectRoot, HeroMeshDir, lmeshFileName);
        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException($"Missing hero binary mesh at {HeroMeshDir}/{lmeshFileName}");
        }

        byte[] bytes = File.ReadAllBytes(fullPath);
        if (bytes.Length < 16 || bytes[0] != (byte)'L' || bytes[1] != (byte)'M' || bytes[2] != (byte)'E' || bytes[3] != (byte)'1')
        {
            throw new InvalidOperationException($"Invalid LME1 header in {fullPath}");
        }

        int vertCount = BitConverter.ToInt32(bytes, 4);
        int idxCount = BitConverter.ToInt32(bytes, 8);
        int expectedBytes = 16 + vertCount * (12 + 12 + 8) + idxCount * 4;
        if (bytes.Length < expectedBytes || vertCount <= 24 || idxCount < 3 || (idxCount % 3) != 0)
        {
            throw new InvalidOperationException($"Corrupt LME1 payload in {fullPath} (verts={vertCount}, idx={idxCount}, len={bytes.Length})");
        }

        var verts = new Vector3[vertCount];
        var norms = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color32[vertCount];
        var indices = new int[idxCount];

        int off = 16;
        for (int i = 0; i < vertCount; i++)
        {
            float x = BitConverter.ToSingle(bytes, off); off += 4;
            float y = BitConverter.ToSingle(bytes, off); off += 4;
            float z = BitConverter.ToSingle(bytes, off); off += 4;
            verts[i] = new Vector3(x, y, z);
            colors[i] = new Color32(255, 255, 255, 255);
        }
        for (int i = 0; i < vertCount; i++)
        {
            float x = BitConverter.ToSingle(bytes, off); off += 4;
            float y = BitConverter.ToSingle(bytes, off); off += 4;
            float z = BitConverter.ToSingle(bytes, off); off += 4;
            norms[i] = new Vector3(x, y, z).normalized;
        }
        for (int i = 0; i < vertCount; i++)
        {
            float u = BitConverter.ToSingle(bytes, off); off += 4;
            float v = BitConverter.ToSingle(bytes, off); off += 4;
            uvs[i] = new Vector2(u, v);
        }
        for (int i = 0; i < idxCount; i++)
        {
            indices[i] = (int)BitConverter.ToUInt32(bytes, off);
            off += 4;
        }

        var mesh = new Mesh
        {
            name = assetName,
            indexFormat = vertCount <= 65535 ? IndexFormat.UInt16 : IndexFormat.UInt32
        };
        mesh.vertices = verts;
        mesh.normals = norms;
        mesh.uv = uvs;
        mesh.colors32 = colors;
        mesh.triangles = indices;
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        mesh.Optimize();
        if (applySkyHandShading)
        {
            ProceduralGeometry.ApplySkyHandVertexShading(mesh);
        }
        Debug.Log($"[LIMEN] Loaded hero mesh '{assetName}' from {lmeshFileName}: verts={vertCount}, tris={idxCount / 3}, bounds={mesh.bounds.size:F3}, minY={mesh.bounds.min.y:F4}, skyHandShading={applySkyHandShading}");
        return SaveMesh(mesh, assetName);
    }

    private static Mesh SaveMesh(Mesh mesh, string assetName)
    {
        string path = $"{MeshDir}/{assetName}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return AssetDatabase.LoadAssetAtPath<Mesh>(path);
    }

    private static Material SaveMat(Material mat, string assetName)
    {
        string path = $"{MatDir}/{assetName}.mat";
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null) AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mat, path);
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    private static Texture2D SavePngTexture(Texture2D tex, string assetName)
    {
        string relPath = $"{TexDir}/{assetName}.png";
        string absPath = Path.Combine(Application.dataPath, $"Limen/Generated/Textures/{assetName}.png");
        File.WriteAllBytes(absPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(relPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(relPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            if (assetName == "Tex_GiantRuler")
            {
                importer.alphaSource = TextureImporterAlphaSource.FromInput;
                importer.alphaIsTransparency = false;
            }
            importer.mipmapEnabled = true;
            importer.anisoLevel = 4;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = assetName.Contains("TowerWindows") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(relPath);
    }

    private static Texture2D LoadAndConfigurePbrTexture(
        string assetPath, bool isNormalMap, int maxSize,
        TextureWrapMode wrapMode = TextureWrapMode.Repeat)
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string fullPath = Path.Combine(projectRoot, assetPath);
        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException($"Missing PBR texture file at {assetPath}");
        }

        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            TextureImporterType expectedType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            TextureImporterFormat androidFmt = isNormalMap ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6;
            TextureImporterPlatformSettings androidSettings = importer.GetPlatformTextureSettings("Android");

            bool changed =
                importer.textureType != expectedType ||
                importer.sRGBTexture != !isNormalMap ||
                importer.alphaSource != TextureImporterAlphaSource.FromInput ||
                importer.alphaIsTransparency ||
                !importer.mipmapEnabled ||
                importer.anisoLevel != 8 ||
                importer.filterMode != FilterMode.Trilinear ||
                importer.wrapMode != wrapMode ||
                importer.maxTextureSize != maxSize ||
                importer.textureCompression != TextureImporterCompression.Compressed ||
                !androidSettings.overridden ||
                androidSettings.maxTextureSize != maxSize ||
                androidSettings.format != androidFmt;

            importer.textureType = expectedType;
            importer.sRGBTexture = !isNormalMap;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.anisoLevel = 8;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapMode = wrapMode;
            importer.maxTextureSize = maxSize;
            importer.textureCompression = TextureImporterCompression.Compressed;

            androidSettings.name = "Android";
            androidSettings.overridden = true;
            androidSettings.maxTextureSize = maxSize;
            androidSettings.format = androidFmt;
            importer.SetPlatformTextureSettings(androidSettings);

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }

        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        if (tex == null)
        {
            throw new InvalidOperationException($"Failed to load PBR Texture2D at {assetPath}");
        }
        return tex;
    }

    private static Material CreateTriTonePbrMat(
        string name, LimenPalette.TriToneSpec tri, LimenPalette.SkyFogSpec sky,
        Texture2D albedoMap, Texture2D normalMap,
        float bumpScale, float smoothness, Vector4 albedoGain, Vector4 tileScale,
        int stencilRef = 0, CompareFunction stencilComp = CompareFunction.Always,
        Color? emission = null, float emissionStrength = 0f,
        float usePbrMode = 1.0f, Color? keyLightColor = null,
        float atticLocalLights = 0f)
    {
        Shader s = Shader.Find("Limen/TriTone") ?? throw new InvalidOperationException("Shader Limen/TriTone not found");
        Material m = new Material(s) { name = name };
        LimenPalette.ApplyTriToneToMaterial(m, tri, sky, emission ?? Color.black, emissionStrength);
        m.SetFloat("_AtticLocalLights", atticLocalLights);
        m.SetFloat("_UsePbrTex", usePbrMode);
        m.SetTexture("_BaseMap", albedoMap);
        m.SetTexture("_BumpMap", normalMap);
        m.SetFloat("_BumpScale", bumpScale);
        m.SetFloat("_Smoothness", smoothness);
        m.SetVector("_AlbedoGain", albedoGain);
        m.SetVector("_TexTileScale", tileScale);
        m.SetColor("_KeyLightColor", keyLightColor ?? new Color(1.18f, 1.02f, 0.84f, 1.0f));
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = (stencilComp == CompareFunction.Equal) ? 2020 : 2000;
        return SaveMat(m, name);
    }

    private static Material CreateTriToneMat(
        string name, LimenPalette.TriToneSpec tri, LimenPalette.SkyFogSpec sky,
        Color emission, float emissionStrength,
        int stencilRef = 0, CompareFunction stencilComp = CompareFunction.Always,
        float atticLocalLights = 0f)
    {
        Shader s = Shader.Find("Limen/TriTone") ?? throw new InvalidOperationException("Shader Limen/TriTone not found");
        Material m = new Material(s) { name = name };
        LimenPalette.ApplyTriToneToMaterial(m, tri, sky, emission, emissionStrength);
        m.SetFloat("_AtticLocalLights", atticLocalLights);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = (stencilComp == CompareFunction.Equal) ? 2020 : 2000;
        return SaveMat(m, name);
    }

    private static Material CreateTowerWindowGridMat(
        string name, Texture2D winTex, LimenPalette.TriToneSpec tri, LimenPalette.SkyFogSpec sky,
        int stencilRef, CompareFunction stencilComp,
        Texture2D albedoMap = null, Texture2D normalMap = null)
    {
        Shader s = Shader.Find("Limen/TowerWindowGrid") ?? throw new InvalidOperationException("Shader Limen/TowerWindowGrid not found");
        Material m = new Material(s) { name = name };
        LimenPalette.ApplyTriToneToMaterial(m, tri, sky, Color.black, 0f);
        if (albedoMap != null && normalMap != null)
        {
            m.SetFloat("_UsePbrTex", 1.0f);
            m.SetTexture("_BaseMap", albedoMap);
            m.SetTexture("_BumpMap", normalMap);
            m.SetFloat("_BumpScale", 0.95f);
            m.SetFloat("_Smoothness", 0.26f);
            m.SetVector("_AlbedoGain", new Vector4(0.60f, 0.64f, 0.72f, 0.84f));
            m.SetVector("_TexTileScale", new Vector4(0.075f, 0.075f, 0.0f, 0.85f));
            m.SetColor("_KeyLightColor", new Color(1.18f, 1.04f, 0.86f, 1.0f));
        }
        m.SetTexture("_WindowTex", winTex);
        m.SetColor("_WindowColor", LimenPalette.Hex("#F0B45A"));
        m.SetVector("_WindowTile", new Vector4(0.11f, 0.055f, 0f, 0f));
        m.SetFloat("_LitProgress", 0f);
        m.SetFloat("_TowerLocalMaxY", 160f);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 2020;
        return SaveMat(m, name);
    }

    private static Material CreateSkyHandMat(string name, int stencilRef, CompareFunction stencilComp)
    {
        Shader s = Shader.Find("Limen/SkyHand") ?? throw new InvalidOperationException("Shader Limen/SkyHand not found");
        Material m = new Material(s) { name = name };
        m.SetColor("_BaseColor", LimenPalette.SkyHandBase);
        m.SetColor("_RimColor", LimenPalette.SkyHandRim);
        m.SetColor("_ShadowTint", LimenPalette.SkyHandShadow);
        m.SetVector("_LightDir", new Vector4(0.42f, 0.74f, 0.52f, 0f));
        m.SetFloat("_RimPower", 3.4f);
        m.SetFloat("_RimStrength", 0.55f);
        m.SetFloat("_AlphaScale", 1.0f);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 3000;
        return SaveMat(m, name);
    }

    private static Material CreateSkyHandDepthMat(string name, int stencilRef, CompareFunction stencilComp)
    {
        Shader s = Shader.Find("Limen/SkyHandDepth") ?? throw new InvalidOperationException("Shader Limen/SkyHandDepth not found");
        Material m = new Material(s) { name = name };
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 2995;
        return SaveMat(m, name);
    }

    private static Material CreateLighthouseBeamMat(string name, int stencilRef, CompareFunction stencilComp)
    {
        Shader s = Shader.Find("Limen/LighthouseBeam") ?? throw new InvalidOperationException("Shader Limen/LighthouseBeam not found");
        Material m = new Material(s) { name = name };
        m.SetColor("_BeamColor", new Color(0.84f, 0.67f, 0.36f, 1.0f));
        m.SetFloat("_Intensity", 0.28f);
        m.SetFloat("_FresnelPower", 2.3f);
        m.SetFloat("_NoiseScale", 0.14f);
        m.SetFloat("_NoiseSpeed", 0.45f);
        m.SetFloat("_NoiseStrength", 0.28f);
        m.SetFloat("_BeamLength", 54.0f);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 3005;
        return SaveMat(m, name);
    }

    private static Material CreateBlackoutMat(string name)
    {
        Shader s = Shader.Find("Limen/Blackout") ?? throw new InvalidOperationException("Shader Limen/Blackout not found");
        Material m = new Material(s) { name = name };
        m.SetColor("_BlackoutColor", Color.black);
        m.SetFloat("_Alpha", 0.0f);
        m.renderQueue = 4000;
        return SaveMat(m, name);
    }

    private static Material CreateDoor4ArchMat(
        string name, LimenPalette.TriToneSpec tri, LimenPalette.SkyFogSpec sky,
        Texture2D albedoMap = null, Texture2D normalMap = null)
    {
        Shader s = Shader.Find("Limen/Door4Arch") ?? throw new InvalidOperationException("Shader Limen/Door4Arch not found");
        Material m = new Material(s) { name = name };
        LimenPalette.ApplyTriToneToMaterial(m, tri, sky, Color.black, 0f);
        if (albedoMap != null && normalMap != null)
        {
            m.SetFloat("_UsePbrTex", 1.0f);
            m.SetTexture("_BaseMap", albedoMap);
            m.SetTexture("_BumpMap", normalMap);
            m.SetFloat("_BumpScale", 1.05f);
            m.SetFloat("_Smoothness", 0.35f);
            m.SetVector("_AlbedoGain", new Vector4(1.85f, 1.80f, 1.72f, 1.05f));
            m.SetVector("_TexTileScale", new Vector4(0.52f, 0.52f, 0.0f, 1.15f));
        }
        m.SetColor("_SocketUnlitColor", LimenPalette.Hex("#2F2E3B"));
        m.SetColor("_SocketLitColor", LimenPalette.Hex("#F5D07E"));
        m.SetFloat("_AwakenGlow", 0.0f);
        m.SetFloat("_StencilRef", 0);
        m.SetFloat("_StencilComp", (float)CompareFunction.Always);
        m.renderQueue = 2000;
        return SaveMat(m, name);
    }

    private static Material CreateDoor4PortalMat(string name, int stencilRef)
    {
        Shader s = Shader.Find("Limen/Door4AlcovePortal") ?? throw new InvalidOperationException("Shader Limen/Door4AlcovePortal not found");
        Material m = new Material(s) { name = name };
        m.SetColor("_ZenithColor", LimenPalette.Hex("#060B1B"));
        m.SetColor("_MidColor", LimenPalette.Hex("#0E1837"));
        m.SetColor("_HorizonColor", LimenPalette.Hex("#1B284D"));
        m.SetColor("_NebulaTint", LimenPalette.Hex("#493D70"));
        m.SetFloat("_StencilRef", stencilRef);
        m.renderQueue = 2006;
        return SaveMat(m, name);
    }

    private static Material CreateEchoGlowMat(string name, int stencilRef, CompareFunction stencilComp, float intensity, float pulseSpeed, float pulseAmount, int renderQueue)
    {
        Shader s = Shader.Find("Limen/EchoGlow") ?? throw new InvalidOperationException("Shader Limen/EchoGlow not found");
        Material m = new Material(s) { name = name };
        m.SetFloat("_Intensity", intensity);
        m.SetFloat("_PulseSpeed", pulseSpeed);
        m.SetFloat("_PulseAmount", pulseAmount);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = renderQueue;
        return SaveMat(m, name);
    }

    private static Material CreateTitleCardMat(string name, Texture2D titleTex)
    {
        Shader s = Shader.Find("Limen/TitleCard") ?? throw new InvalidOperationException("Shader Limen/TitleCard not found");
        Material m = new Material(s) { name = name };
        m.SetTexture("_MainTex", titleTex);
        m.SetFloat("_Alpha", 0f);
        m.SetFloat("_StencilRef", 0);
        m.SetFloat("_StencilComp", (float)CompareFunction.Always);
        m.renderQueue = 3010;
        return SaveMat(m, name);
    }

    private static Material CreateStickyNoteMat(string name, Texture2D noteTex, LimenPalette.SkyFogSpec sky, int stencilRef, CompareFunction stencilComp, bool useTopFaceUV)
    {
        Shader s = Shader.Find("Limen/StickyNote") ?? throw new InvalidOperationException("Shader Limen/StickyNote not found");
        Material m = new Material(s) { name = name };
        m.SetTexture("_MainTex", noteTex);
        m.SetFloat("_UseTopFaceUV", useTopFaceUV ? 1.0f : 0.0f);
        if (useTopFaceUV)
        {
            m.SetColor("_Tint", Color.white);
            m.SetColor("_EdgeColor", LimenPalette.Hex("#A8987C"));
        }
        LimenPalette.ApplySkyFogToMaterial(m, sky);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = (stencilComp == CompareFunction.Equal) ? 2020 : 2000;
        return SaveMat(m, name);
    }

    private static Material CreateMissingShaderMat(string name, LimenPalette.SkyFogSpec sky, int stencilRef, CompareFunction stencilComp)
    {
        Shader s = Shader.Find("Limen/MissingShader") ?? throw new InvalidOperationException("Shader Limen/MissingShader not found");
        Material m = new Material(s) { name = name };
        m.SetColor("_MagentaColor", LimenPalette.BacksideMagentaAccent);
        m.SetColor("_DarkChecker", LimenPalette.Hex("#281730"));
        m.SetFloat("_CheckerCells", 6.0f);
        m.SetFloat("_EmissionStrength", 0.42f);
        LimenPalette.ApplySkyFogToMaterial(m, sky);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 2020;
        return SaveMat(m, name);
    }

    private static Material CreateSkyMat(string name, LimenPalette.SkyFogSpec sky, int stencilRef, CompareFunction stencilComp)
    {
        Shader s = Shader.Find("Limen/SkyFog") ?? throw new InvalidOperationException("Shader Limen/SkyFog not found");
        Material m = new Material(s) { name = name };
        LimenPalette.ApplySkyFogToMaterial(m, sky);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 2030;
        return SaveMat(m, name);
    }

    private static Material CreatePortalMaskMat(string name, int stencilRef, bool isDepthClear)
    {
        string shaderName = isDepthClear ? "Limen/PortalDepthClear" : "Limen/PortalMask";
        Shader s = Shader.Find(shaderName) ?? throw new InvalidOperationException($"Shader {shaderName} not found");
        Material m = new Material(s) { name = name };
        m.SetFloat("_StencilRef", stencilRef);
        m.renderQueue = isDepthClear ? 2010 : 2005;
        return SaveMat(m, name);
    }

    private static Material CreateGridBacksideMat(string name, LimenPalette.SkyFogSpec sky, int stencilRef, CompareFunction stencilComp)
    {
        Shader s = Shader.Find("Limen/GridBackside") ?? throw new InvalidOperationException("Shader Limen/GridBackside not found");
        Material m = new Material(s) { name = name };
        LimenPalette.ApplySkyFogToMaterial(m, sky);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 2020;
        return SaveMat(m, name);
    }

    private static Material CreateWaterMirrorMat(string name, LimenPalette.SkyFogSpec sky, int stencilRef, CompareFunction stencilComp)
    {
        Shader s = Shader.Find("Limen/WaterMirror") ?? throw new InvalidOperationException("Shader Limen/WaterMirror not found");
        Material m = new Material(s) { name = name };
        m.SetColor("_DeepColor", LimenPalette.SeaDeepWater);
        m.SetColor("_CrestColor", LimenPalette.SeaWaveCrest);
        m.SetColor("_MirrorTint", LimenPalette.SeaMirrorTint);
        m.SetFloat("_CalmFactor", 0f);
        m.SetVector("_LighthouseOriginWS", Vector4.zero);
        m.SetVector("_LighthouseBeamDirWS", new Vector4(0f, -0.35f, -0.93f, 0f));
        LimenPalette.ApplySkyFogToMaterial(m, sky);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 3000;
        return SaveMat(m, name);
    }

    private static Material CreateTranslucentMat(
        string name, Color baseCol, Color rimCol, float rimPow, float rimStrength,
        CullMode cull, BlendMode srcBlend, BlendMode dstBlend,
        int stencilRef = 0, CompareFunction stencilComp = CompareFunction.Always,
        float softEdgePower = 0f)
    {
        Shader s = Shader.Find("Limen/Translucent") ?? throw new InvalidOperationException("Shader Limen/Translucent not found");
        Material m = new Material(s) { name = name };
        m.SetColor("_BaseColor", baseCol);
        m.SetColor("_RimColor", rimCol);
        m.SetFloat("_RimPower", rimPow);
        m.SetFloat("_RimStrength", rimStrength);
        m.SetFloat("_SoftEdgePower", softEdgePower);
        m.SetFloat("_Cull", (float)cull);
        m.SetFloat("_SrcBlend", (float)srcBlend);
        m.SetFloat("_DstBlend", (float)dstBlend);
        m.SetFloat("_StencilRef", stencilRef);
        m.SetFloat("_StencilComp", (float)stencilComp);
        m.renderQueue = 3000;
        return SaveMat(m, name);
    }

    private static GameObject CreateMeshObject(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Quaternion localRot)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return go;
    }

    private static AudioSource CreateAudioAnchor(string name, Transform parent, Vector3 localPos)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var src = go.AddComponent<AudioSource>();
        src.playOnAwake = false;
        src.spatialBlend = 1.0f;
        src.rolloffMode = AudioRolloffMode.Logarithmic;
        src.minDistance = 1.5f;
        src.maxDistance = 42.0f;
        return src;
    }

    private static void AddPart(List<CombineInstance> list, Mesh mesh, Vector3 pos, Quaternion rot)
    {
        list.Add(new CombineInstance
        {
            mesh = mesh,
            transform = Matrix4x4.TRS(pos, rot, Vector3.one)
        });
    }

    private static GameObject FindRootObject(Scene scene, string name)
    {
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == name) return go;
        }
        return null;
    }

    private static void DestroyRootIfExists(Scene scene, string name)
    {
        GameObject go = FindRootObject(scene, name);
        if (go != null) UnityEngine.Object.DestroyImmediate(go);
    }
}

/// <summary>
/// Runs after PICO SDK's PXR_Manifest (callbackOrder=10000) to strip any stale SPATIAL_DATA or
/// FACE_TRACKING permissions left behind by PICO SDK's incremental manifest bug.
/// </summary>
public class LimenManifestSanitizer : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 10050;

    public void OnPostGenerateGradleAndroidProject(string path)
    {
        string manifestPath = Path.Combine(path, "src/main/AndroidManifest.xml");
        if (!File.Exists(manifestPath)) return;

        var doc = new XmlDocument();
        doc.Load(manifestPath);
        XmlNode manifestNode = doc.SelectSingleNode("/manifest");
        if (manifestNode == null) return;

        bool removedAny = false;
        var toRemove = new List<XmlNode>();
        foreach (XmlNode child in manifestNode.ChildNodes)
        {
            if (child.Name != "uses-permission" || child.Attributes == null) continue;
            XmlAttribute nameAttr = child.Attributes["android:name"] ?? child.Attributes["name"];
            if (nameAttr == null) continue;
            string perm = nameAttr.Value;
            if (perm == "com.picovr.permission.SPATIAL_DATA" ||
                perm == "com.picovr.permission.FACE_TRACKING" ||
                perm == "com.picovr.permission.EYE_TRACKING" ||
                perm == "com.picovr.permission.HAND_TRACKING")
            {
                toRemove.Add(child);
            }
        }

        foreach (XmlNode n in toRemove)
        {
            manifestNode.RemoveChild(n);
            removedAny = true;
        }

        if (removedAny)
        {
            doc.Save(manifestPath);
            Debug.Log($"[LIMEN] LimenManifestSanitizer removed {toRemove.Count} unused PICO modal permission(s) from {manifestPath}");
        }
    }
}
#endif
