using System;
using System.Collections;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;
using XRInputDevice = UnityEngine.XR.InputDevice;
using XRInputDevices = UnityEngine.XR.InputDevices;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace Limen
{
    /// <summary>
    /// Deterministic telemetry emitter (logcat tag: SpatialProbe), automated emulator playtest harness,
    /// and hidden 90-second Roadshow showcase driver (triggered via intent extra roadshow=true,
    /// limen_mode=roadshow, keyboard F9, or holding both controller Grips + Primary buttons for 1.8s).
    /// </summary>
    public class LimenProbeAndFakeRig : MonoBehaviour
    {
        public LimenPortalController portalController;
        public LimenWorldManager worldManager;
        public LimenThreeScaleHand threeScaleHand;
        public LimenEchoAndFourthDoor echoAndFourthDoor;
        public LimenEchoRelayClient relayClient;
        public Transform xrOrigin;
        public Transform cameraOffset;
        public Transform hmdCamera;
        public Transform world2SeaRoot;
        public Transform world3BacksideRoot;

        private string _activeMode = "";
        private bool _poseLocked;
        private Vector3 _targetCamPos;
        private Quaternion _targetCamRot = Quaternion.identity;
        private Coroutine _modeRoutine;

        private float _heartbeatTimer;
        private float _fpsAccum;
        private int _fpsFrames;
        private float _bootTime;
        private float _roadshowGestureHoldSec;

        private void Awake()
        {
            _bootTime = Time.realtimeSinceStartup;
            Application.onBeforeRender += ApplyLockedRigPose;
        }

        private void OnDestroy()
        {
            Application.onBeforeRender -= ApplyLockedRigPose;
        }

        private void Start()
        {
            if (hmdCamera == null && Camera.main != null) hmdCamera = Camera.main.transform;
            if (cameraOffset == null && hmdCamera != null) cameraOffset = hmdCamera.parent;
            if (xrOrigin == null && cameraOffset != null) xrOrigin = cameraOffset.parent;

            EmitBootAndGate3Telemetry();

            string relayOverride = ReadIntentExtra("limen_relay_ws");
            if (!string.IsNullOrEmpty(relayOverride) && relayClient != null && echoAndFourthDoor != null && echoAndFourthDoor.echoLayerEnabled)
            {
                relayClient.StartBridge(true, relayOverride);
            }

            string mode = ReadLaunchMode();
            ActivateMode(mode);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) return;
            string mode = ReadLaunchMode();
            if (!string.IsNullOrEmpty(mode) && mode != _activeMode)
            {
                ActivateMode(mode);
            }
        }

        private void Update()
        {
            _fpsAccum += Time.unscaledDeltaTime;
            _fpsFrames++;
            _heartbeatTimer += Time.unscaledDeltaTime;

            if (_heartbeatTimer >= 15.0f)
            {
                EmitSoakHeartbeat();
                _heartbeatTimer = 0f;
                _fpsAccum = 0f;
                _fpsFrames = 0;
            }

            CheckHiddenRoadshowTriggers(Time.unscaledDeltaTime);

            if (_poseLocked)
            {
                ApplyLockedRigPose();
            }
        }

        private void LateUpdate()
        {
            if (_poseLocked)
            {
                ApplyLockedRigPose();
            }
        }

        private void CheckHiddenRoadshowTriggers(float dt)
        {
            // Debug keyboard hotkey: F9 launches the rehearsed 90s Roadshow path
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f9Key.wasPressedThisFrame)
            {
                ActivateMode("roadshow");
                return;
            }

            // Hidden XR booth gesture: hold BOTH Left & Right Grip + Primary buttons simultaneously for 1.8s
            XRInputDevice left = XRInputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            XRInputDevice right = XRInputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            bool bothHeld = false;
            if (left.isValid && right.isValid &&
                left.TryGetFeatureValue(XRCommonUsages.gripButton, out bool lg) && lg &&
                right.TryGetFeatureValue(XRCommonUsages.gripButton, out bool rg) && rg &&
                left.TryGetFeatureValue(XRCommonUsages.primaryButton, out bool lp) && lp &&
                right.TryGetFeatureValue(XRCommonUsages.primaryButton, out bool rp) && rp)
            {
                bothHeld = true;
            }

            if (bothHeld)
            {
                _roadshowGestureHoldSec += dt;
                if (_roadshowGestureHoldSec >= 1.8f)
                {
                    _roadshowGestureHoldSec = 0f;
                    ActivateMode("roadshow");
                }
            }
            else
            {
                _roadshowGestureHoldSec = 0f;
            }
        }

        private void EmitBootAndGate3Telemetry()
        {
            bool hdr = false;
            int msaa = 1;
            float renderScale = 1f;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                hdr = urp.supportsHDR;
                msaa = urp.msaaSampleCount;
                renderScale = urp.renderScale;
            }

            string stereoMode = XRSettings.enabled ? XRSettings.stereoRenderingMode.ToString() : "EditorFallback";
            int activeRenderers = CountActiveRenderers();
            string mode = ReadLaunchMode();

            Emit("LIMEN_BOOT",
                $"\"mode\":\"{EscapeJson(mode)}\",\"pkg\":\"{EscapeJson(Application.identifier)}\",\"unity\":\"{EscapeJson(Application.unityVersion)}\",\"version\":\"{EscapeJson(Application.version)}\"");

            Emit("GATE3_STEREO_READY",
                string.Format(CultureInfo.InvariantCulture,
                    "\"hdr\":{0},\"msaa\":{1},\"renderScale\":{2:F2},\"stereoMode\":\"{3}\",\"xrActive\":{4},\"activeRenderers\":{5}",
                    hdr ? "true" : "false",
                    msaa,
                    renderScale,
                    EscapeJson(stereoMode),
                    XRSettings.isDeviceActive ? "true" : "false",
                    activeRenderers));
        }

        private void EmitSoakHeartbeat()
        {
            float fps = (_fpsAccum > 0.001f) ? (_fpsFrames / _fpsAccum) : 0f;
            float managedMb = GC.GetTotalMemory(false) / (1024f * 1024f);
            int activeRenderers = CountActiveRenderers();
            string worldName = portalController != null ? portalController.ActiveWorld.ToString() : "Unknown";
            float elapsed = Time.realtimeSinceStartup - _bootTime;

            int adaptiveTier = echoAndFourthDoor != null ? echoAndFourthDoor.AdaptiveQualityTier : 0;
            int fireflyCap = echoAndFourthDoor != null ? echoAndFourthDoor.CurrentFireflyCap : 48;
            float emaFrameMs = echoAndFourthDoor != null ? echoAndFourthDoor.EmaFrameTimeMs : 0f;

            Emit("SOAK_HEARTBEAT",
                string.Format(CultureInfo.InvariantCulture,
                    "\"fps\":{0:F1},\"activeRenderers\":{1},\"managedMB\":{2:F1},\"world\":\"{3}\",\"elapsedSec\":{4:F1},\"adaptiveTier\":{5},\"fireflyCap\":{6},\"emaFrameMs\":{7:F2}",
                    fps, activeRenderers, managedMb, worldName, elapsed, adaptiveTier, fireflyCap, emaFrameMs));
        }

        public static int CountActiveRenderers()
        {
            var renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            int count = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i].enabled) count++;
            }
            return count;
        }

        public void ActivateMode(string rawMode)
        {
            _activeMode = (rawMode ?? "").Trim().ToLowerInvariant();
            if (_modeRoutine != null)
            {
                StopCoroutine(_modeRoutine);
                _modeRoutine = null;
            }
            if (echoAndFourthDoor != null)
            {
                echoAndFourthDoor.SetSyntheticFrameTimeMs(0f);
            }

            if (string.IsNullOrEmpty(_activeMode))
            {
                _poseLocked = false;
                if (worldManager != null) worldManager.ExternalRigOverride = false;
                if (threeScaleHand != null) threeScaleHand.ClearScriptedGesture();
                if (xrOrigin != null)
                {
                    xrOrigin.position = new Vector3(0f, 0f, -1.55f);
                    xrOrigin.rotation = Quaternion.identity;
                }
                return;
            }

            if (worldManager != null) worldManager.ExternalRigOverride = true;

            switch (_activeMode)
            {
                case "roadshow":
                    _modeRoutine = StartCoroutine(Roadshow90sRoutine());
                    break;
                case "auto_tour":
                    _modeRoutine = StartCoroutine(AutoTourRoutine(loopForever: false));
                    break;
                case "soak":
                    _modeRoutine = StartCoroutine(AutoTourRoutine(loopForever: true));
                    break;
                case "snap_attic":
                    ApplySnapAttic();
                    break;
                case "snap_cover":
                    ApplySnapCover();
                    break;
                case "snap_attic_relics":
                    ApplySnapAtticRelics();
                    break;
                case "snap_relics":
                    ApplySnapRelics();
                    break;
                case "snap_plaque":
                    ApplySnapPlaque();
                    break;
                case "door4_demo":
                    ApplyDoor4Demo();
                    break;
                case "snap_door4_closed":
                    ApplySnapDoor4Closed();
                    break;
                case "snap_door4_open":
                    ApplySnapDoor4Open();
                    break;
                case "snap_door4_live48":
                    ApplySnapDoor4Live48();
                    break;
                case "snap_door4_adaptive_stress":
                    _modeRoutine = StartCoroutine(SnapDoor4AdaptiveStressRoutine());
                    break;
                case "snap_city":
                    ApplySnapCity(lifted: false);
                    break;
                case "snap_tower":
                    ApplySnapCity(lifted: true);
                    break;
                case "snap_sea":
                    ApplySnapSea();
                    break;
                case "snap_backside":
                    ApplySnapBackside();
                    break;
                case "snap_backside_detail":
                    ApplySnapBacksideDetail();
                    break;
                case "snap_finale":
                    ApplySnapFinale(showCreatorHand: false, showStarlight: false);
                    break;
                case "snap_finale_hand":
                    ApplySnapFinale(showCreatorHand: true, showStarlight: false);
                    break;
                case "snap_finale_stars":
                    ApplySnapFinale(showCreatorHand: true, showStarlight: true);
                    break;
                case "snap_vig1":
                    ApplySnapVignette(LimenWorldId.ColossusCity, LimenVignetteId.CityWithMirrorShard);
                    break;
                case "snap_vig2":
                    ApplySnapVignette(LimenWorldId.ColossusCity, LimenVignetteId.CityWithMagentaCube);
                    break;
                case "snap_vig3":
                    ApplySnapVignette(LimenWorldId.StillSea, LimenVignetteId.SeaWithTowerLamp);
                    break;
                case "snap_vig4":
                    ApplySnapVignette(LimenWorldId.StillSea, LimenVignetteId.SeaWithMagentaCube);
                    break;
                case "snap_vig5":
                    ApplySnapVignette(LimenWorldId.Backside, LimenVignetteId.BacksideWithTowerLamp);
                    break;
                case "snap_vig6":
                    ApplySnapVignette(LimenWorldId.Backside, LimenVignetteId.BacksideWithMirrorShard);
                    break;
                default:
                    _poseLocked = false;
                    if (worldManager != null) worldManager.ExternalRigOverride = false;
                    break;
            }
        }

        // ---- HERO FIXED-CAMERA SNAP POSES ----
        private void ApplySnapAttic()
        {
            if (worldManager != null)
            {
                worldManager.ResetAllWorldsForSoak();
                // Show 3 discovered brass medallions gleaming naturally on the warm attic wall plaque
                worldManager.SetPlaquePreviewMask(0b010101);
            }
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            SetCameraPose(new Vector3(0.0f, 1.50f, -1.55f), new Vector3(0.0f, 1.24f, 1.65f));
            Emit("SNAP_READY", $"\"snap\":\"attic\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        private void ApplySnapCover()
        {
            if (worldManager != null)
            {
                worldManager.ResetAllWorldsForSoak();
                worldManager.SetShelfRelicsPreview(true);
                worldManager.SetPlaquePreviewMask(0b111111);
            }
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            // Dedicated v5.0 Store Cover framing: Door 1 shows full sculpted palm + >=3 fingers, warm sunlight on floor/rug,
            // oil lantern & shelf relics + Door 2 cool blue glow on left, Door 3 backstage truss + magenta crack (~20% right)!
            SetCameraPose(new Vector3(-0.24f, 1.22f, -0.98f), new Vector3(-0.05f, 1.36f, 1.65f));
            Emit("SNAP_READY", $"\"snap\":\"cover\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        private void ApplySnapAtticRelics()
        {
            if (worldManager != null)
            {
                worldManager.ResetAllWorldsForSoak();
                worldManager.SetShelfRelicsPreview(true);
                worldManager.SetPlaquePreviewMask(0b111111);
            }
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            SetCameraPose(new Vector3(-0.24f, 1.22f, -0.98f), new Vector3(-0.05f, 1.36f, 1.65f));
            Emit("SNAP_READY", $"\"snap\":\"attic_relics\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        private void ApplySnapRelics()
        {
            if (worldManager != null)
            {
                worldManager.ResetAllWorldsForSoak();
                worldManager.SetShelfRelicsPreview(true);
                worldManager.SetPlaquePreviewMask(0b111111);
            }
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            // Close-up museum inspection framing all 3 sculpted hero relics + Attic Victorian Brass Oil Lantern side-by-side
            SetCameraPose(new Vector3(-1.757f, 1.240f, -0.623f), new Vector3(-1.285f, 1.110f, 0.176f));
            Emit("SNAP_READY", $"\"snap\":\"relics\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        private void ApplySnapPlaque()
        {
            if (worldManager != null)
            {
                worldManager.ResetAllWorldsForSoak();
                // 4 burnished-gold lit medallions + 2 recessed dark-bronze silhouettes for clear wordless 3x2 contrast
                worldManager.SetPlaquePreviewMask(0b011101);
            }
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            // Unobstructed close-up framing right in front of the carved walnut & brass 3x2 plaque on WallNorthPivot
            SetCameraPose(new Vector3(-2.18f, 1.68f, 1.95f), new Vector3(-2.18f, 1.68f, 3.11f));
            Emit("SNAP_READY", $"\"snap\":\"plaque\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        private void ApplyDoor4Demo()
        {
            _poseLocked = false;
            if (worldManager != null)
            {
                worldManager.ExternalRigOverride = false;
                worldManager.ResetAllWorldsForSoak();
            }
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            if (echoAndFourthDoor != null) echoAndFourthDoor.TriggerDoor4Demo();
            if (xrOrigin != null)
            {
                xrOrigin.position = new Vector3(0.0f, 0.0f, -0.55f);
                xrOrigin.rotation = Quaternion.Euler(0f, 180f, 0f);
            }
            Emit("SNAP_READY", $"\"snap\":\"door4_demo\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        private void ApplySnapDoor4Closed()
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            if (echoAndFourthDoor != null) echoAndFourthDoor.ApplySnapDoor4Closed();
            SetCameraPose(new Vector3(0.0f, 1.50f, -0.35f), new Vector3(0.0f, 1.42f, -2.92f));
            Emit("SNAP_READY", $"\"snap\":\"door4_closed\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        private void ApplySnapDoor4Open()
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            if (echoAndFourthDoor != null) echoAndFourthDoor.ApplySnapDoor4Open();
            SetCameraPose(new Vector3(0.0f, 1.50f, -0.25f), new Vector3(0.0f, 1.48f, -3.90f));
            Emit("SNAP_READY", $"\"snap\":\"door4_open\",\"activeRenderers\":{CountActiveRenderers()},\"stars\":{(echoAndFourthDoor != null ? echoAndFourthDoor.StarlightStarCount : 0)}");
        }

        private void ApplySnapDoor4Live48()
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            if (echoAndFourthDoor != null) echoAndFourthDoor.ApplySnapDoor4Live48();
            SetCameraPose(new Vector3(0.32f, 1.62f, 0.45f), new Vector3(0.0f, 1.45f, -2.92f));
            Emit("SNAP_READY", $"\"snap\":\"door4_live48\",\"activeRenderers\":{CountActiveRenderers()},\"fireflies\":{(echoAndFourthDoor != null ? echoAndFourthDoor.ActiveFireflyRenderCount : 0)}");
        }

        private IEnumerator SnapDoor4AdaptiveStressRoutine()
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            if (echoAndFourthDoor != null) echoAndFourthDoor.ApplySnapDoor4Live48();
            SetCameraPose(new Vector3(0.32f, 1.62f, 0.45f), new Vector3(0.0f, 1.45f, -2.92f));

            Emit("SNAP_READY",
                $"\"snap\":\"door4_adaptive_stress\",\"phase\":\"start\",\"tier\":{(echoAndFourthDoor != null ? echoAndFourthDoor.AdaptiveQualityTier : 0)},\"fireflyCap\":{(echoAndFourthDoor != null ? echoAndFourthDoor.CurrentFireflyCap : 0)},\"activeRenderers\":{CountActiveRenderers()}");

            if (echoAndFourthDoor == null)
            {
                Emit("ADAPTIVE_STRESS_COMPLETE", "\"passed\":false,\"reason\":\"missing_echo_component\"");
                _modeRoutine = null;
                yield break;
            }

            // Phase 1: Inject synthetic 24 ms frame-time spike -> verify progressive step-down 48 -> 32 -> 20 -> 12
            bool sawTier1 = false;
            bool sawTier2 = false;
            bool sawTier3 = false;
            echoAndFourthDoor.SetSyntheticFrameTimeMs(24.0f);
            float elapsed = 0f;
            while (elapsed < 9.0f)
            {
                int tier = echoAndFourthDoor.AdaptiveQualityTier;
                if (tier == 1) sawTier1 = true;
                else if (tier == 2) sawTier2 = true;
                else if (tier == 3) { sawTier3 = true; break; }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            // Hold briefly at Tier 3 Safe (12 fireflies) to confirm steady state & Door-4 preservation
            float hold = 0f;
            while (hold < 0.4f)
            {
                hold += Time.unscaledDeltaTime;
                yield return null;
            }

            Emit("ADAPTIVE_STRESS_DEGRADED",
                string.Format(CultureInfo.InvariantCulture,
                    "\"tier\":{0},\"fireflyCap\":{1},\"renderedFireflies\":{2},\"door4Lights\":{3},\"door4Open\":{4},\"emaFrameMs\":{5:F2}",
                    echoAndFourthDoor.AdaptiveQualityTier,
                    echoAndFourthDoor.CurrentFireflyCap,
                    echoAndFourthDoor.ActiveFireflyRenderCount,
                    echoAndFourthDoor.Door4LightCount,
                    echoAndFourthDoor.IsDoor4Open ? "true" : "false",
                    echoAndFourthDoor.EmaFrameTimeMs));

            // Phase 2: Inject synthetic 9 ms healthy frame time -> verify hysteresis recovery 12 -> 20 -> 32 -> 48
            bool recTier2 = false;
            bool recTier1 = false;
            bool recTier0 = false;
            echoAndFourthDoor.SetSyntheticFrameTimeMs(9.0f);
            elapsed = 0f;
            while (elapsed < 15.0f)
            {
                int tier = echoAndFourthDoor.AdaptiveQualityTier;
                if (tier == 2) recTier2 = true;
                else if (tier == 1) recTier1 = true;
                else if (tier == 0 && recTier1) { recTier0 = true; break; }
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            echoAndFourthDoor.SetSyntheticFrameTimeMs(0f);

            bool passed = sawTier1 && sawTier2 && sawTier3 && recTier2 && recTier1 && recTier0 &&
                          echoAndFourthDoor.CurrentFireflyCap == 48 &&
                          echoAndFourthDoor.ActiveFireflyRenderCount == 48 &&
                          echoAndFourthDoor.Door4LightCount == 7 &&
                          echoAndFourthDoor.IsDoor4Open;

            Emit("ADAPTIVE_STRESS_COMPLETE",
                string.Format(CultureInfo.InvariantCulture,
                    "\"passed\":{0},\"stepDown\":\"48->32->20->12\",\"recovered\":\"12->20->32->48\",\"finalTier\":{1},\"fireflyCap\":{2},\"renderedFireflies\":{3},\"door4Lights\":{4},\"door4Open\":{5},\"emaFrameMs\":{6:F2}",
                    passed ? "true" : "false",
                    echoAndFourthDoor.AdaptiveQualityTier,
                    echoAndFourthDoor.CurrentFireflyCap,
                    echoAndFourthDoor.ActiveFireflyRenderCount,
                    echoAndFourthDoor.Door4LightCount,
                    echoAndFourthDoor.IsDoor4Open ? "true" : "false",
                    echoAndFourthDoor.EmaFrameTimeMs));

            _modeRoutine = null;
        }

        private void ApplySnapCity(bool lifted)
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.ColossusCity, false);
            if (lifted && worldManager != null)
            {
                worldManager.TriggerTowerPull(instant: true);
                SetCameraPose(new Vector3(-0.35f, 1.85f, 1.45f), new Vector3(6.5f, 42.0f, 118.0f));
                Emit("TOWER_PULLED", "\"heightMeters\":160,\"relic\":1,\"snap\":true");
                Emit("SNAP_READY", "\"snap\":\"tower\"");
            }
            else
            {
                SetCameraPose(new Vector3(-0.35f, 1.58f, 2.75f), new Vector3(4.0f, 12.0f, 118.0f));
                Emit("SNAP_READY", "\"snap\":\"city\"");
            }
        }

        private void ApplySnapSea()
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.StillSea, false);
            if (worldManager != null) worldManager.SetStillSeaCalm(1.0f, triggerSolved: true);

            Transform root = world2SeaRoot != null ? world2SeaRoot : transform;
            Vector3 pos = root.TransformPoint(new Vector3(0.0f, 1.55f, 1.55f));
            Vector3 look = root.TransformPoint(new Vector3(0.0f, -0.45f, 18.0f));
            SetCameraPose(pos, look);
            Emit("SNAP_READY", "\"snap\":\"sea\"");
        }

        private void ApplySnapBackside()
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Backside, false);

            Transform root = world3BacksideRoot != null ? world3BacksideRoot : transform;
            Vector3 pos = root.TransformPoint(new Vector3(0.0f, 1.52f, 0.55f));
            Vector3 look = root.TransformPoint(new Vector3(0.0f, 1.28f, 3.85f));
            SetCameraPose(pos, look);
            Emit("SNAP_READY", "\"snap\":\"backside\"");
        }

        private void ApplySnapBacksideDetail()
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Backside, false);

            // Editorial detail shot framing Door 3's backstage plywood flats, magenta missing-shader cube, RGB gizmo & sticky notes
            Transform root = world3BacksideRoot != null ? world3BacksideRoot : transform;
            Vector3 pos = root.TransformPoint(new Vector3(0.55f, 1.58f, 0.50f));
            Vector3 look = root.TransformPoint(new Vector3(-0.28f, 1.38f, 3.65f));
            SetCameraPose(pos, look);
            Emit("SNAP_READY", $"\"snap\":\"backside_detail\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        private void ApplySnapFinale(bool showCreatorHand, bool showStarlight)
        {
            if (worldManager != null)
            {
                worldManager.ResetAllWorldsForSoak();
                worldManager.SetPlaquePreviewMask(0b111111);
            }
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);
            if (worldManager != null) worldManager.TriggerAtticFinale(instant: true, showCreatorHandInstant: showCreatorHand, showStarlightInstant: showStarlight);
            if (showStarlight)
            {
                SetCameraPose(new Vector3(-1.4f, 4.2f, -9.6f), new Vector3(1.6f, 12.6f, 13.0f));
                Emit("SNAP_READY", $"\"snap\":\"finale_stars\",\"activeRenderers\":{CountActiveRenderers()}");
            }
            else if (showCreatorHand)
            {
                SetCameraPose(new Vector3(-1.4f, 4.2f, -9.6f), new Vector3(1.8f, 10.2f, 13.0f));
                Emit("SNAP_READY", "\"snap\":\"finale_hand\"");
            }
            else
            {
                SetCameraPose(new Vector3(0.0f, 3.65f, -7.20f), new Vector3(0.0f, 5.2f, 14.5f));
                Emit("SNAP_READY", "\"snap\":\"finale\"");
            }
        }

        private void ApplySnapVignette(LimenWorldId world, LimenVignetteId vignette)
        {
            if (worldManager != null) worldManager.ResetAllWorldsForSoak();
            if (portalController != null) portalController.SetActiveWorld(world, false);
            if (worldManager != null) worldManager.TriggerCrossVignette(vignette, instant: true);

            if (world == LimenWorldId.ColossusCity)
            {
                SetCameraPose(new Vector3(-1.1f, 2.2f, 2.4f), new Vector3(8.0f, 12.0f, 118.0f));
            }
            else if (world == LimenWorldId.StillSea)
            {
                Transform root = world2SeaRoot != null ? world2SeaRoot : transform;
                if (vignette == LimenVignetteId.SeaWithTowerLamp)
                {
                    // Off-axis heroic Vig3 framing: lighthouse + full water reflection + sweeping beam + slender golden arches + moon
                    SetCameraPose(
                        root.TransformPoint(new Vector3(-1.0f, 1.65f, 3.0f)),
                        root.TransformPoint(new Vector3(0.8f, 5.8f, 42.0f)));
                }
                else
                {
                    SetCameraPose(
                        root.TransformPoint(new Vector3(0.0f, 2.4f, 1.4f)),
                        root.TransformPoint(new Vector3(0.0f, 1.2f, 18.0f)));
                }
            }
            else if (world == LimenWorldId.Backside)
            {
                Transform root = world3BacksideRoot != null ? world3BacksideRoot : transform;
                SetCameraPose(root.TransformPoint(new Vector3(0.0f, 1.62f, 0.45f)), root.TransformPoint(new Vector3(0.0f, 1.45f, 4.4f)));
            }

            Emit("SNAP_READY", $"\"snap\":\"{vignette}\",\"activeRenderers\":{CountActiveRenderers()}");
        }

        // ---- HIDDEN 90-SECOND REHEARSED ROADSHOW PATH ----
        // Attic -> Door 1 Megacity + Mirror Shard Inverted-City Vignette -> Wall Fold Finale + "It Was Your Hand" 3-Scale Mirror
        private IEnumerator Roadshow90sRoutine()
        {
            Emit("ROADSHOW_STARTED", "\"durationSec\":90");

            if (worldManager != null)
            {
                worldManager.ResetAllWorldsForSoak();
                worldManager.SetPlaquePreviewMask(0b001010);
            }
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);

            // [0..14s] Act I: Sunlit Attic Hub framing Door 1 & Door 2, equip Mirror Shard keepsake
            yield return GlideCamera(
                new Vector3(-0.6f, 1.52f, -1.85f), new Vector3(-0.3f, 1.22f, 1.65f),
                new Vector3(0.0f, 1.52f, -0.45f), new Vector3(0.0f, 1.26f, 1.65f),
                10.0f);

            if (worldManager != null) worldManager.EquipKeepsake(LimenKeepsakeId.MirrorShard, playAudio: true);
            yield return GlideCamera(
                new Vector3(0.0f, 1.52f, -0.45f), new Vector3(0.0f, 1.26f, 1.65f),
                new Vector3(0.0f, 1.56f, 2.25f), new Vector3(4.0f, 12.0f, 118.0f),
                4.0f);

            // [14..48s] Act II: Door 1 Megacity -> 百米巨塔 (~160m) Tower Pull + Mirror Shard Inverted-City Vignette
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.ColossusCity, true);
            if (worldManager != null) worldManager.TriggerTowerPull(false);

            yield return GlideCamera(
                new Vector3(0.0f, 1.56f, 2.25f), new Vector3(4.0f, 12.0f, 118.0f),
                new Vector3(-0.35f, 1.85f, 1.45f), new Vector3(6.5f, 42.0f, 118.0f),
                9.0f);

            // Showcase Inverted Reflections-City below the clouds
            yield return GlideCamera(
                new Vector3(-0.35f, 1.85f, 1.45f), new Vector3(6.5f, 42.0f, 118.0f),
                new Vector3(-1.35f, 2.25f, 3.15f), new Vector3(8.0f, -6.0f, 118.0f),
                12.0f);

            yield return GlideCamera(
                new Vector3(-1.35f, 2.25f, 3.15f), new Vector3(8.0f, -6.0f, 118.0f),
                new Vector3(0.0f, 1.75f, 2.55f), new Vector3(8.0f, 16.0f, 118.0f),
                13.0f);

            // [48..56s] Act III: Return seamlessly into Attic with all 3 Keepsakes on the shelf
            if (worldManager != null) worldManager.EquipKeepsake(LimenKeepsakeId.None, playAudio: false);
            if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, true);

            yield return GlideCamera(
                new Vector3(0.0f, 1.58f, 0.85f), new Vector3(0.0f, 1.32f, -1.65f),
                new Vector3(0.0f, 1.75f, -2.25f), new Vector3(0.0f, 2.4f, 8.0f),
                8.0f);

            // [56..90s] Act IV: 4-Wall Fold-Out Finale + "It Was Your Hand" (3-Scale Mirror with 200ms Ceiling Delay!)
            if (worldManager != null) worldManager.TriggerAtticFinale(false, false);

            yield return GlideCamera(
                new Vector3(0.0f, 1.75f, -2.25f), new Vector3(0.0f, 2.4f, 8.0f),
                new Vector3(0.0f, 3.65f, -7.20f), new Vector3(0.0f, 5.2f, 14.5f),
                7.0f);

            // Scripted graceful reach gesture demonstrating Scale 1 + Scale 2 (0ms) and Scale 3 Ceiling Hand (200ms late!)
            float gestureT = 0f;
            const float gestureDur = 14.0f;
            while (gestureT < gestureDur)
            {
                gestureT += Time.deltaTime;
                float u = Mathf.Clamp01(gestureT / gestureDur);
                Vector3 gOffset = new Vector3(
                    Mathf.Sin(gestureT * 1.15f) * 0.65f,
                    Mathf.Sin(gestureT * 0.75f) * 0.38f,
                    Mathf.Cos(gestureT * 0.85f) * 0.35f);
                Quaternion gRot = Quaternion.Euler(
                    Mathf.Sin(gestureT * 0.9f) * 12f,
                    Mathf.Sin(gestureT * 1.15f) * 20f,
                    Mathf.Cos(gestureT * 0.8f) * 10f);

                if (threeScaleHand != null) threeScaleHand.SetScriptedGesture(gOffset, gRot);

                Vector3 camPos = Vector3.Lerp(new Vector3(0.0f, 3.65f, -7.20f), new Vector3(-1.4f, 4.2f, -9.6f), u);
                Vector3 camLook = Vector3.Lerp(new Vector3(0.0f, 5.2f, 14.5f), new Vector3(1.8f, 10.2f, 13.0f), u);
                SetCameraPose(camPos, camLook);
                yield return null;
            }

            if (threeScaleHand != null) threeScaleHand.ClearScriptedGesture();

            // Hold serene cadence across Lamp-Click -> 200ms Hold -> 0.50s Blackout & Silence -> Starlight Dust & Ascending Hand!
            yield return GlideCamera(
                new Vector3(-1.4f, 4.2f, -9.6f), new Vector3(1.8f, 10.2f, 13.0f),
                new Vector3(-1.4f, 4.2f, -9.6f), new Vector3(1.8f, 11.6f, 13.0f),
                13.0f);

            Emit("ROADSHOW_COMPLETE", $"\"activeRenderers\":{CountActiveRenderers()}");
            _modeRoutine = null;
        }

        // ---- 48-SECOND CHOREOGRAPHED AUTO TOUR & 30-MIN SOAK LOOP ----
        private IEnumerator AutoTourRoutine(bool loopForever)
        {
            int cycle = 0;
            do
            {
                cycle++;
                if (worldManager != null) worldManager.ResetAllWorldsForSoak();
                if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, false);

                yield return GlideCamera(
                    new Vector3(-0.35f, 1.52f, -1.85f), new Vector3(0.0f, 1.24f, 2.35f),
                    new Vector3(0.0f, 1.52f, -0.35f), new Vector3(0.0f, 1.28f, 2.35f),
                    4.0f);

                yield return GlideCamera(
                    new Vector3(0.0f, 1.52f, -0.35f), new Vector3(0.0f, 1.28f, 2.35f),
                    new Vector3(0.0f, 1.56f, 2.35f), new Vector3(2.0f, 4.5f, 118.0f),
                    1.6f);

                if (portalController != null) portalController.SetActiveWorld(LimenWorldId.ColossusCity, true);
                if (worldManager != null) worldManager.TriggerTowerPull(false);

                yield return GlideCamera(
                    new Vector3(0.0f, 1.56f, 2.35f), new Vector3(2.0f, 4.5f, 118.0f),
                    new Vector3(-0.35f, 1.85f, 1.45f), new Vector3(6.5f, 42.0f, 118.0f),
                    8.4f);

                if (portalController != null) portalController.SetActiveWorld(LimenWorldId.StillSea, true);
                Transform seaRoot = world2SeaRoot != null ? world2SeaRoot : transform;
                Vector3 seaPos = seaRoot.TransformPoint(new Vector3(0.0f, 1.55f, 1.55f));
                Vector3 seaLook = seaRoot.TransformPoint(new Vector3(0.0f, -0.45f, 18.0f));
                SetCameraPose(seaPos, seaLook);

                float seaT = 0f;
                while (seaT < 8.4f)
                {
                    seaT += Time.deltaTime;
                    if (worldManager != null)
                        worldManager.SetStillSeaCalm(Mathf.Clamp01(seaT / 8.0f), triggerSolved: seaT >= 8.0f);
                    yield return null;
                }

                if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Backside, true);
                Transform backRoot = world3BacksideRoot != null ? world3BacksideRoot : transform;
                yield return GlideCamera(
                    backRoot.TransformPoint(new Vector3(0.0f, 1.52f, 0.55f)), backRoot.TransformPoint(new Vector3(0.0f, 1.24f, 3.85f)),
                    backRoot.TransformPoint(new Vector3(0.0f, 1.52f, 1.25f)), backRoot.TransformPoint(new Vector3(0.0f, 1.15f, 3.45f)),
                    2.5f);

                if (worldManager != null) worldManager.TriggerBacksideSlot(false);
                yield return new WaitForSeconds(3.0f);

                if (portalController != null) portalController.SetActiveWorld(LimenWorldId.Attic, true);
                SetCameraPose(new Vector3(0.0f, 1.65f, -1.95f), new Vector3(0.0f, 2.2f, 8.0f));
                if (worldManager != null) worldManager.TriggerAtticFinale(false, false);

                yield return GlideCamera(
                    new Vector3(0.0f, 1.65f, -1.95f), new Vector3(0.0f, 2.2f, 8.0f),
                    new Vector3(0.0f, 3.65f, -7.20f), new Vector3(0.0f, 5.2f, 14.5f),
                    6.8f);

                yield return GlideCamera(
                    new Vector3(0.0f, 3.65f, -7.20f), new Vector3(0.0f, 5.2f, 14.5f),
                    new Vector3(-1.4f, 4.2f, -9.6f), new Vector3(1.8f, 10.2f, 13.0f),
                    11.0f);

                Emit("AUTO_TOUR_CYCLE_COMPLETE", $"\"cycle\":{cycle}");
                EmitSoakHeartbeat();

                if (loopForever) yield return new WaitForSeconds(2.0f);
            }
            while (loopForever);
        }

        private IEnumerator GlideCamera(Vector3 startPos, Vector3 startLook, Vector3 endPos, Vector3 endLook, float duration)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / Mathf.Max(duration, 0.001f));
                float ease = u * u * (3f - 2f * u);
                SetCameraPose(Vector3.Lerp(startPos, endPos, ease), Vector3.Lerp(startLook, endLook, ease));
                yield return null;
            }
            SetCameraPose(endPos, endLook);
        }

        private void SetCameraPose(Vector3 worldPos, Vector3 lookAtWorldPos)
        {
            _targetCamPos = worldPos;
            Vector3 dir = lookAtWorldPos - worldPos;
            _targetCamRot = dir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(dir.normalized, Vector3.up) : Quaternion.identity;
            _poseLocked = true;
            ApplyLockedRigPose();
        }

        private void ApplyLockedRigPose()
        {
            if (!_poseLocked || xrOrigin == null || hmdCamera == null) return;

            Vector3 camOffsetLocal = cameraOffset != null ? cameraOffset.localPosition : Vector3.zero;
            Vector3 hmdLocalPos = hmdCamera.localPosition;
            Quaternion hmdLocalRot = hmdCamera.localRotation;

            Quaternion originRot = _targetCamRot * Quaternion.Inverse(hmdLocalRot);
            xrOrigin.rotation = originRot;
            Vector3 camRelative = originRot * (camOffsetLocal + hmdLocalPos);
            xrOrigin.position = _targetCamPos - camRelative;
        }

        private static string ReadIntentExtra(string key)
        {
            #if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity != null ? activity.Call<AndroidJavaObject>("getIntent") : null)
                {
                    if (intent != null)
                    {
                        string val = intent.Call<string>("getStringExtra", key);
                        if (!string.IsNullOrEmpty(val)) return val;
                    }
                }
            }
            catch { }
            #endif
            return "";
        }

        private static string ReadLaunchMode()
        {
            #if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var intent = activity != null ? activity.Call<AndroidJavaObject>("getIntent") : null)
                {
                    if (intent != null)
                    {
                        bool roadshowBool = intent.Call<bool>("getBooleanExtra", "roadshow", false);
                        if (roadshowBool) return "roadshow";
                        string roadshowStr = intent.Call<string>("getStringExtra", "roadshow");
                        if (string.Equals(roadshowStr, "true", StringComparison.OrdinalIgnoreCase)) return "roadshow";

                        string extra = intent.Call<string>("getStringExtra", "limen_mode");
                        if (!string.IsNullOrEmpty(extra)) return extra;
                    }
                }
            }
            catch
            {
                // Fallback safely if intent unavailable
            }
            #endif

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "-roadshow", StringComparison.OrdinalIgnoreCase))
                    return "roadshow";
                if (i < args.Length - 1 && string.Equals(args[i], "-limen_mode", StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return "";
        }

        public static void Emit(string eventName, string extraJsonFields = null)
        {
            string json = string.IsNullOrEmpty(extraJsonFields)
                ? $"{{\"app\":\"limen\",\"event\":\"{EscapeJson(eventName)}\"}}"
                : $"{{\"app\":\"limen\",\"event\":\"{EscapeJson(eventName)}\",{extraJsonFields}}}";

            #if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var logClass = new AndroidJavaClass("android.util.Log"))
                {
                    logClass.CallStatic<int>("i", "SpatialProbe", json);
                }
            }
            catch
            {
                Debug.Log("[SpatialProbe] " + json);
            }
            #else
            Debug.Log("[SpatialProbe] " + json);
            #endif
        }

        private static string EscapeJson(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
