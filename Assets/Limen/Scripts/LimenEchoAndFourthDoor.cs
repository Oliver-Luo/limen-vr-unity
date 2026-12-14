using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.XR;
using XRInputDevice = UnityEngine.XR.InputDevice;
using XRInputDevices = UnityEngine.XR.InputDevices;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace Limen
{
    /// <summary>
    /// Track J (Offline-First Fourth Door + L0 Baked/Self Echo Trails + Starlight Map)
    /// seamlessly bridged with L1/L3 Fail-Open Live Web Fireflies (<= 48).
    ///
    /// Strict Guarantees:
    ///   - Master toggle EchoLayerEnabled=false restores byte-for-byte v3.0.0 Attic parity.
    ///   - ALL <= 48 fireflies + 5 echo silk-trails + lamp shimmer render in 1 single dynamic MeshRenderer (0 B GC/frame).
    ///   - Door 4 arch + 7 sockets render in 1 single MeshRenderer (vertex-color ignition).
    ///   - Starlight Map constellation behind Door 4 renders in 1 single dynamic MeshRenderer (0 B GC/frame).
    ///   - Strictly warm starlight orbs & silk light trails (never humanoid ghosts).
    /// </summary>
    public class LimenEchoAndFourthDoor : MonoBehaviour
    {
        private const int MaxFireflies = LimenEchoProtocol.MaxFirefliesForVr; // 48
        private const int FireflyTrailPoints = 6;
        private const int MaxActiveEchoTrails = 5;
        private const int EchoRibbonPoints = 24;
        private const int MaxStarMapStars = 32;
        private const int MaxStarMapLinks = 40;
        private const string SelfEchoFileName = "limen_self_echo.bin";

        // Adaptive Firefly Performance Governor tiers (zero-GC progressive degradation + hysteresis recovery).
        // Keeps all 7 Door-4 sockets, Giant pose broadcast, network protocol, and audio 100% untouched.
        public const int AdaptiveTierCount = 4;
        private static readonly int[] TierFireflyCaps = { 48, 32, 20, 12 };
        private static readonly int[] TierTrailPoints = { FireflyTrailPoints, 5, 4, 3 }; // 6, 5, 4, 3
        private static readonly float[] TierDegradeThresholdMs = { 14.5f, 17.5f, 21.0f };
        private static readonly float[] TierRecoverThresholdMs = { 0.0f, 11.5f, 13.5f, 16.0f };
        private const float AdaptiveDegradeSustainSec = 1.5f;
        private const float AdaptiveRecoverSustainSec = 3.0f;
        private const float AdaptiveEmaTauSec = 0.25f;
        private const float AdaptiveInitialEmaMs = 11.1f;

        // Dynamic firefly/echo buffer capacities (pre-allocated ONCE -> 0 B GC/frame)
        private const int FireflyVertsPerUnit = 4 + (FireflyTrailPoints * 2); // 16 verts
        private const int FireflyTrisPerUnit = 6 + ((FireflyTrailPoints - 1) * 6); // 36 indices
        private const int EchoVertsPerUnit = 12 + (EchoRibbonPoints * 2); // 60 verts (head + 2 hand sparks + ribbon)
        private const int EchoTrisPerUnit = 18 + ((EchoRibbonPoints - 1) * 6); // 156 indices
        private const int LampRingSegs = 16;
        private const int ExtraVerts = (LampRingSegs + 1) * 2 + 4; // Lamp shimmer ring + subtle opt-in orb
        private const int ExtraTris = LampRingSegs * 6 + 6;
        private const int TotalDynamicVerts = MaxFireflies * FireflyVertsPerUnit + MaxActiveEchoTrails * EchoVertsPerUnit + ExtraVerts;
        private const int TotalDynamicTris = MaxFireflies * FireflyTrisPerUnit + MaxActiveEchoTrails * EchoTrisPerUnit + ExtraTris;

        // Starlight Map capacities (pre-allocated ONCE -> 0 B GC/frame)
        private const int StarVertsPerUnit = 12; // 2 crossed rays + 1 soft core halo
        private const int StarTrisPerUnit = 18;
        private const int StarMapTotalVerts = MaxStarMapStars * StarVertsPerUnit + MaxStarMapLinks * 4;
        private const int StarMapTotalTris = MaxStarMapStars * StarTrisPerUnit + MaxStarMapLinks * 6;

        private static readonly int AwakenGlowProp = Shader.PropertyToID("_AwakenGlow");

        [Header("Master Toggle (False = Byte-for-Byte v3.0.0 Parity)")]
        public bool echoLayerEnabled = true;

        [Header("Adaptive Firefly Performance Governor")]
        [Tooltip("Debug/test override (>0 injects synthetic frame time in ms; 0 uses live Time.unscaledDeltaTime * 1000).")]
        public float syntheticFrameTimeMs;

        [Header("Core References")]
        public LimenPortalController portalController;
        public LimenWorldManager worldManager;
        public ProceduralAudioSynth audioSynth;
        public LimenEchoRelayClient relayClient;
        public Transform hmdCamera;

        [Header("Door 4 & Starlight Map Scene Objects")]
        public GameObject door4Root;
        public MeshFilter door4ArchFilter;
        public MeshRenderer door4ArchRenderer;
        public Material door4ArchMaterial;
        public Transform door4LeafPivot;
        public MeshRenderer door4LeafRenderer;
        public MeshRenderer door4PortalRenderer;
        public MeshFilter starlightMapFilter;
        public MeshRenderer starlightMapRenderer;
        public MeshFilter firefliesFilter;
        public MeshRenderer firefliesRenderer;

        // Vertex range metadata for the 7 sockets baked into Door4Arch mesh
        [HideInInspector] public int[] socketVertStarts = new int[7];
        [HideInInspector] public int[] socketVertCounts = new int[7];

        // Public Read-Only State (for telemetry, protocol & automated verification)
        public bool IsDoor4Awakened { get; private set; }
        public bool IsDoor4Open { get; private set; }
        public int Door4LightCount { get; private set; }
        public float Door4Progress01 { get; private set; }
        public int StarlightStarCount => _echoCatalog.Count;
        public int ActiveFireflyRenderCount => Mathf.Min(_activeFireflyCount, TierFireflyCaps[_adaptiveTier]);
        public int AvailableFireflyCount => _activeFireflyCount;
        public int AdaptiveQualityTier => _adaptiveTier;
        public int CurrentFireflyCap => TierFireflyCaps[_adaptiveTier];
        public int CurrentFireflyTrailPoints => TierTrailPoints[_adaptiveTier];
        public float EmaFrameTimeMs => _emaFrameMs;
        public bool HasPendingEchoUploadPrompt { get; private set; }
        public bool EchoUploadAccepted { get; private set; }
        public int ReplayedStarIndex => _replayedStarIdx;

        public static int GetFireflyCapForTier(int tier) => TierFireflyCaps[Mathf.Clamp(tier, 0, AdaptiveTierCount - 1)];
        public static int GetTrailPointsForTier(int tier) => TierTrailPoints[Mathf.Clamp(tier, 0, AdaptiveTierCount - 1)];

        // Catalog of all real/curated Echoes (5 baked L0 + optional local self + fetched L1 visitors)
        private readonly List<LimenDecodedEchoRecord> _echoCatalog = new List<LimenDecodedEchoRecord>(MaxStarMapStars);
        private readonly Vector3[] _starWorldPositions = new Vector3[MaxStarMapStars];
        private readonly Color32[] _starColors = new Color32[MaxStarMapStars];
        private int _hoveredStarIdx = -1;
        private int _replayedStarIdx = -1;
        private float _replayElapsedSec;

        // 7-Socket ignition state
        private readonly float[] _socketLit = new float[7];
        private readonly bool[] _socketChimePlayed = new bool[7];
        private Color[] _archBaseColors;
        private Color[] _archWorkingColors;
        private Mesh _archRuntimeMesh;
        private bool _archColorsDirty;
        private int _playerHandsNearDoor4;
        private int _offlineCoopLitCount;
        private float _offlineCoopTimer;
        private bool _forceDoor4DemoMode;
        private bool _stressLive48Mode;
        private bool _finaleSuppressed;

        // Live/stress fireflies + smoothing trails (0 GC)
        private readonly LimenFireflyState[] _incomingFireflies = new LimenFireflyState[MaxFireflies];
        private readonly Vector3[] _fireflySmoothedPos = new Vector3[MaxFireflies];
        private readonly Color32[] _fireflyColor = new Color32[MaxFireflies];
        private readonly float[] _fireflyPulse = new float[MaxFireflies];
        private readonly bool[] _fireflyDocked = new bool[MaxFireflies];
        private readonly Vector3[] _fireflyTrailRing = new Vector3[MaxFireflies * FireflyTrailPoints];
        private int _activeFireflyCount;
        private float _trailRecordAccum;
        private byte _lastLampPulseSeq;
        private float _lampPulseTimer;

        // Zero-GC Adaptive Firefly Performance Governor state
        private int _adaptiveTier;
        private float _emaFrameMs = AdaptiveInitialEmaMs;
        private float _degradeSustainSec;
        private float _recoverSustainSec;

        // Active echo ribbon playback cursors (5 concurrent L0/self/replayed trails)
        private readonly int[] _activeTrailCatalogIdx = new int[MaxActiveEchoTrails];
        private readonly float[] _activeTrailTime = new float[MaxActiveEchoTrails];

        // Self-Echo 10 Hz recorder (pre-allocated 60s = 600 frames * 36B = 21,600B)
        private readonly byte[] _selfRecordBytes = new byte[LimenEchoProtocol.MaxEchoFrames * LimenEchoProtocol.GiantPoseBytes];
        private int _selfRecordFrames;
        private float _selfRecordAccum;
        private bool _selfEchoSavedThisSession;

        // VR Pose uplink sequence
        private ushort _vrPoseSeq;
        private float _vrPosePublishAccum;
        private float _echoClock;

        // Pre-allocated dynamic meshes & buffers (ZERO GC per frame!)
        private Mesh _dynamicMesh;
        private Vector3[] _dynVerts;
        private Vector2[] _dynUvs;
        private Color32[] _dynCols;
        private int[] _dynTris;

        private Mesh _starMapMesh;
        private Vector3[] _starVerts;
        private Vector2[] _starUvs;
        private Color32[] _starCols;
        private int[] _starTris;

        private bool _initialized;

        private void Awake()
        {
            EnsureInitialized();
        }

        private void Start()
        {
            EnsureInitialized();
            ApplyMasterToggleState();

            if (echoLayerEnabled && relayClient != null)
            {
                relayClient.OnRemoteEchoesFetched += HandleRemoteEchoesFetched;
                relayClient.StartBridge(enabled: true);
            }
        }

        private void OnDestroy()
        {
            if (relayClient != null)
            {
                relayClient.OnRemoteEchoesFetched -= HandleRemoteEchoesFetched;
            }
            SaveSelfEchoIfReady();
            if (_dynamicMesh != null) Destroy(_dynamicMesh);
            if (_starMapMesh != null) Destroy(_starMapMesh);
            if (_archRuntimeMesh != null) Destroy(_archRuntimeMesh);
        }

        public void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            AllocateDynamicMeshBuffers();
            InitializeArchRuntimeColors();
            SeedBakedAndLocalEchoCatalog();
            AssignDefaultActiveTrails();
            ComputeStarlightMapLayout();
            RebuildStarlightMapMesh(0f);
        }

        public void SetEchoLayerEnabled(bool enabled)
        {
            EnsureInitialized();
            echoLayerEnabled = enabled;
            if (!enabled)
            {
                _stressLive48Mode = false;
                _forceDoor4DemoMode = false;
                IsDoor4Open = false;
                Door4Progress01 = 0f;
                Door4LightCount = 0;
                if (relayClient != null) relayClient.StopBridge();
            }
            ApplyMasterToggleState();
        }

        public void SetFinaleSuppressed(bool suppressed)
        {
            _finaleSuppressed = suppressed;
            ApplyMasterToggleState();
        }

        public void ResetToInitialClosedState()
        {
            EnsureInitialized();
            _forceDoor4DemoMode = false;
            _stressLive48Mode = false;
            _finaleSuppressed = false;
            IsDoor4Awakened = false;
            IsDoor4Open = false;
            Door4LightCount = 0;
            Door4Progress01 = 0f;
            _playerHandsNearDoor4 = 0;
            _offlineCoopLitCount = 0;
            _offlineCoopTimer = 0f;
            _activeFireflyCount = 0;
            _lampPulseTimer = 0f;
            _replayedStarIdx = -1;
            HasPendingEchoUploadPrompt = false;
            ResetAdaptiveGovernor();

            for (int i = 0; i < 7; i++)
            {
                _socketLit[i] = 0f;
                _socketChimePlayed[i] = false;
            }
            _archColorsDirty = true;

            if (door4LeafPivot != null) door4LeafPivot.localRotation = Quaternion.identity;
            if (door4ArchMaterial != null) door4ArchMaterial.SetFloat(AwakenGlowProp, 0f);
            FlushArchSocketColors();
            ApplyMasterToggleState();
        }

        // =========================================================================
        // PROBE & VERIFIER DETERMINISTIC SNAPSHOT ENTRY POINTS
        // =========================================================================
        public void ApplySnapDoor4Closed()
        {
            ResetToInitialClosedState();
            echoLayerEnabled = true;
            _forceDoor4DemoMode = true;
            IsDoor4Awakened = true;
            Door4LightCount = 4;
            for (int i = 0; i < 4; i++) _socketLit[i] = 1.0f;
            _archColorsDirty = true;

            SeedShowcaseFireflies(count: 14, dockedCount: 4);
            ApplyMasterToggleState();
            FlushArchSocketColors();
            if (door4ArchMaterial != null) door4ArchMaterial.SetFloat(AwakenGlowProp, 0.85f);
            UpdateFirefliesAndTrailsMesh(0.016f, new Vector3(0f, 1.55f, -0.55f));
        }

        public void ApplySnapDoor4Open()
        {
            ResetToInitialClosedState();
            echoLayerEnabled = true;
            _forceDoor4DemoMode = true;
            IsDoor4Awakened = true;
            IsDoor4Open = true;
            Door4LightCount = 7;
            Door4Progress01 = 1.0f;
            for (int i = 0; i < 7; i++) _socketLit[i] = 1.0f;
            _archColorsDirty = true;
            _replayedStarIdx = 0;
            _replayElapsedSec = 6.5f;

            if (door4LeafPivot != null) door4LeafPivot.localRotation = Quaternion.Euler(0f, -110f, 0f);
            if (door4ArchMaterial != null) door4ArchMaterial.SetFloat(AwakenGlowProp, 1.0f);

            SeedShowcaseFireflies(count: 18, dockedCount: 7);
            ApplyMasterToggleState();
            FlushArchSocketColors();
            RebuildStarlightMapMesh(2.0f);
            UpdateFirefliesAndTrailsMesh(0.016f, new Vector3(0f, 1.55f, -0.35f));
        }

        public void ApplySnapDoor4Live48()
        {
            ResetToInitialClosedState();
            echoLayerEnabled = true;
            _forceDoor4DemoMode = true;
            _stressLive48Mode = true;
            IsDoor4Awakened = true;
            IsDoor4Open = true;
            Door4LightCount = 7;
            Door4Progress01 = 1.0f;
            for (int i = 0; i < 7; i++) _socketLit[i] = 1.0f;
            _archColorsDirty = true;
            _replayedStarIdx = 1;
            _replayElapsedSec = 9.0f;
            _lampPulseTimer = 0.85f;

            if (door4LeafPivot != null) door4LeafPivot.localRotation = Quaternion.Euler(0f, -110f, 0f);
            if (door4ArchMaterial != null) door4ArchMaterial.SetFloat(AwakenGlowProp, 1.0f);

            SeedShowcaseFireflies(count: MaxFireflies, dockedCount: 7);
            ApplyMasterToggleState();
            FlushArchSocketColors();
            RebuildStarlightMapMesh(4.0f);
            UpdateFirefliesAndTrailsMesh(0.016f, new Vector3(0f, 1.62f, 0.25f));
        }

        /// <summary>
        /// Deterministic pure-offline step used by automated verification gates (V4_OFFLINE_DOOR4_OPENS,
        /// V4_FIREFLIES_48_ZERO_GC, and V4_ADAPTIVE_DEGRADATION).
        /// Performs zero managed heap allocations during steady-state updates (and 0 B across tier transitions when emitAdaptiveTelemetry=false).
        /// </summary>
        public void StepDeterministicForVerification(float dt, int simulatedPlayerHandsAtDoor4, bool stress48Fireflies, bool emitAdaptiveTelemetry = true)
        {
            EnsureInitialized();
            _echoClock += dt;

            if (stress48Fireflies && _activeFireflyCount < MaxFireflies)
            {
                SeedShowcaseFireflies(count: MaxFireflies, dockedCount: 5);
            }

            IsDoor4Awakened = true;
            _playerHandsNearDoor4 = Mathf.Clamp(simulatedPlayerHandsAtDoor4, 0, 2);

            if (_playerHandsNearDoor4 > 0 && _offlineCoopLitCount < 5)
            {
                _offlineCoopTimer += dt;
                while (_offlineCoopTimer >= 0.45f && _offlineCoopLitCount < 5)
                {
                    _offlineCoopTimer -= 0.45f;
                    _offlineCoopLitCount++;
                }
            }

            int totalLights = Mathf.Min(7, _playerHandsNearDoor4 + _offlineCoopLitCount);
            Door4LightCount = totalLights;
            for (int i = 0; i < 7; i++)
            {
                float target = (i < totalLights) ? 1.0f : 0.0f;
                if (Mathf.Abs(_socketLit[i] - target) > 0.001f)
                {
                    _socketLit[i] = Mathf.MoveTowards(_socketLit[i], target, dt * 3.5f);
                    _archColorsDirty = true;
                }
            }

            if (Door4LightCount >= 7)
            {
                IsDoor4Open = true;
                Door4Progress01 = Mathf.MoveTowards(Door4Progress01, 1.0f, dt * 0.55f);
                if (door4LeafPivot != null)
                {
                    float ease = Door4Progress01 * Door4Progress01 * (3f - 2f * Door4Progress01);
                    door4LeafPivot.localRotation = Quaternion.Euler(0f, -110f * ease, 0f);
                }
            }

            UpdateAdaptiveGovernor(dt, emitAdaptiveTelemetry);

            if (stress48Fireflies)
            {
                AnimateStressFireflies(dt);
            }

            AdvanceEchoTrails(dt);
            FlushArchSocketColors();
            Vector3 camPos = hmdCamera != null ? hmdCamera.position : new Vector3(0f, 1.55f, -0.55f);
            UpdateFirefliesAndTrailsMesh(dt, camPos);
            if (Door4Progress01 > 0.02f)
            {
                RebuildStarlightMapMesh(_echoClock);
            }
        }

        // =========================================================================
        // ZERO-GC ADAPTIVE FIREFLY PERFORMANCE GOVERNOR
        // =========================================================================
        public void ResetAdaptiveGovernor()
        {
            _adaptiveTier = 0;
            _emaFrameMs = AdaptiveInitialEmaMs;
            _degradeSustainSec = 0f;
            _recoverSustainSec = 0f;
            syntheticFrameTimeMs = 0f;
        }

        public void SetSyntheticFrameTimeMs(float ms)
        {
            syntheticFrameTimeMs = Mathf.Max(0f, ms);
        }

        public bool StepAdaptiveGovernorForVerification(float dt, bool emitTelemetry = true)
        {
            EnsureInitialized();
            return UpdateAdaptiveGovernor(dt, emitTelemetry);
        }

        /// <summary>
        /// Counts active non-degenerate triangles in the batched firefly + echo trail mesh (editor/audit helper).
        /// </summary>
        public int CountNonDegenerateDynamicTriangles(out int fireflyActiveTris, out int echoAndExtraActiveTris)
        {
            fireflyActiveTris = 0;
            echoAndExtraActiveTris = 0;
            if (_dynVerts == null || _dynTris == null) return 0;

            int fireflyTriIndexLimit = MaxFireflies * FireflyTrisPerUnit;
            int total = 0;
            for (int t = 0; t + 2 < _dynTris.Length; t += 3)
            {
                Vector3 v0 = _dynVerts[_dynTris[t]];
                Vector3 v1 = _dynVerts[_dynTris[t + 1]];
                Vector3 v2 = _dynVerts[_dynTris[t + 2]];
                Vector3 cross = Vector3.Cross(v1 - v0, v2 - v0);
                if (cross.sqrMagnitude > 1e-12f)
                {
                    total++;
                    if (t < fireflyTriIndexLimit) fireflyActiveTris++;
                    else echoAndExtraActiveTris++;
                }
            }
            return total;
        }

        private bool UpdateAdaptiveGovernor(float unscaledDt, bool emitTelemetry)
        {
            float dt = Mathf.Clamp(unscaledDt, 0.0001f, 0.10f);
            float sampleMs = (syntheticFrameTimeMs > 0f)
                ? Mathf.Clamp(syntheticFrameTimeMs, 0.5f, 200.0f)
                : Mathf.Clamp(unscaledDt * 1000.0f, 1.0f, 100.0f);

            // Time-constant EMA (dt-independent across 60/72/90Hz, 0 B GC)
            float alpha = 1.0f - Mathf.Exp(-dt / AdaptiveEmaTauSec);
            _emaFrameMs += (sampleMs - _emaFrameMs) * alpha;

            bool changed = false;

            // Step-down check: one tier at a time after >= 1.5s sustained spike
            if (_adaptiveTier < AdaptiveTierCount - 1 && _emaFrameMs > TierDegradeThresholdMs[_adaptiveTier])
            {
                _recoverSustainSec = 0f;
                _degradeSustainSec += dt;
                if (_degradeSustainSec >= AdaptiveDegradeSustainSec)
                {
                    int fromTier = _adaptiveTier;
                    _adaptiveTier = fromTier + 1;
                    _degradeSustainSec = 0f;
                    _recoverSustainSec = 0f;
                    changed = true;
                    if (emitTelemetry) EmitAdaptiveTierChanged(fromTier, _adaptiveTier);
                }
            }
            // Hysteresis recovery check: one tier up after >= 3.0s sustained headroom
            else if (_adaptiveTier > 0 && _emaFrameMs < TierRecoverThresholdMs[_adaptiveTier])
            {
                _degradeSustainSec = 0f;
                _recoverSustainSec += dt;
                if (_recoverSustainSec >= AdaptiveRecoverSustainSec)
                {
                    int fromTier = _adaptiveTier;
                    _adaptiveTier = fromTier - 1;
                    _degradeSustainSec = 0f;
                    _recoverSustainSec = 0f;
                    changed = true;
                    if (emitTelemetry) EmitAdaptiveTierChanged(fromTier, _adaptiveTier);
                }
            }
            else
            {
                // Inside hysteresis deadband or at tier boundary: reset sustain counters cleanly
                _degradeSustainSec = 0f;
                _recoverSustainSec = 0f;
            }

            return changed;
        }

        private void EmitAdaptiveTierChanged(int fromTier, int toTier)
        {
            LimenProbeAndFakeRig.Emit("ECHO_ADAPTIVE_TIER",
                string.Format(CultureInfo.InvariantCulture,
                    "\"fromTier\":{0},\"toTier\":{1},\"fireflyCap\":{2},\"emaFrameMs\":{3:F2}",
                    fromTier, toTier, TierFireflyCaps[toTier], _emaFrameMs));
        }

        public void TriggerDoor4Demo()
        {
            EnsureInitialized();
            _forceDoor4DemoMode = true;
            IsDoor4Awakened = true;
            LimenProbeAndFakeRig.Emit("DOOR4_AWAKENED", "\"reason\":\"demo\"");
        }

        public void AcceptEchoUploadOptIn()
        {
            if (EchoUploadAccepted || relayClient == null || !relayClient.UploadEnabled) return;
            if (_selfRecordFrames < 20) return;

            EchoUploadAccepted = true;
            HasPendingEchoUploadPrompt = false;
            int len = _selfRecordFrames * LimenEchoProtocol.GiantPoseBytes;
            byte[] slice = new byte[len];
            Buffer.BlockCopy(_selfRecordBytes, 0, slice, 0, len);
            relayClient.TryUploadSelfEcho(hue: 42, durationSec: _selfRecordFrames * 0.1f, rawGiantPoseFrames: slice);
            LimenProbeAndFakeRig.Emit("ECHO_UPLOAD_ACCEPTED", $"\"frames\":{_selfRecordFrames}");
        }

        // =========================================================================
        // RUNTIME UPDATE LOOP (ZERO ALLOCATIONS IN STEADY STATE)
        // =========================================================================
        private void Update()
        {
            if (!Application.isPlaying) return;
            EnsureInitialized();

            if (!echoLayerEnabled)
            {
                ApplyMasterToggleState();
                return;
            }

            bool inAttic = (portalController == null || portalController.ActiveWorld == LimenWorldId.Attic);
            bool inFinale = (worldManager != null && worldManager.FinaleTriggered);
            _finaleSuppressed = inFinale;
            ApplyMasterToggleState();

            float dt = Mathf.Clamp(Time.deltaTime, 0.0001f, 0.05f);
            _echoClock += dt;

            // Sample player poses once (0 GC)
            LimenGiantPose currentPose = SampleCurrentGiantPose(out bool leftValid, out bool rightValid);

            // Record self-echo at 10 Hz while exploring Attic (outside Finale)
            if (inAttic && !inFinale && !_stressLive48Mode)
            {
                RecordSelfEchoFrame(dt, in currentPose);
            }

            // Read live Web fireflies from fail-open relay client (lock-free, 0 GC)
            int webDoor4Lights = 0;
            bool lampTouchedNow = false;
            if (!_stressLive48Mode && relayClient != null && relayClient.IsConnected && relayClient.HasFreshSnapshot)
            {
                int liveCount = relayClient.ReadLatestSnapshot(out LimenSnapForVrHeader hdr, _incomingFireflies);
                webDoor4Lights = Mathf.Clamp(hdr.Door4WebLights, 0, 7);
                if (hdr.LampPulseSeq != _lastLampPulseSeq)
                {
                    _lastLampPulseSeq = hdr.LampPulseSeq;
                    _lampPulseTimer = 1.6f;
                    lampTouchedNow = true;
                    if (inAttic && audioSynth != null)
                    {
                        audioSynth.PlayLampPulseBell(LimenEchoProtocol.DeskLampWorldPosition);
                    }
                    LimenProbeAndFakeRig.Emit("ECHO_LAMP_PULSE", $"\"seq\":{hdr.LampPulseSeq},\"online\":{hdr.TotalWebCount}");
                }
                SyncLiveFireflies(liveCount, dt);
            }
            else if (_stressLive48Mode)
            {
                AnimateStressFireflies(dt);
                webDoor4Lights = 7;
            }
            else if (inAttic && !inFinale)
            {
                // Offline ambient warm echo fireflies gently accompanying L0 trails (only after awakening)
                int targetAmbient = IsDoor4Awakened ? 5 : 0;
                SyncOfflineEchoMotes(targetAmbient, dt);
            }

            if (_lampPulseTimer > 0f) _lampPulseTimer = Mathf.Max(0f, _lampPulseTimer - dt);

            // Check Door 4 awakening criteria (quiet at first launch so it never competes with Doors 1-3!)
            if (inAttic && !inFinale && !IsDoor4Awakened)
            {
                Vector3 archCenter = new Vector3(0f, 1.48f, -2.86f);
                bool hasKeepsake = worldManager != null && (worldManager.CitySolved || worldManager.SeaSolved || worldManager.BacksideSolved);
                bool nearSouthWall = hmdCamera != null && hmdCamera.position.z < -1.85f;
                bool lookingAtDoor4 = hmdCamera != null &&
                                      Vector3.Distance(hmdCamera.position, archCenter) < 2.25f &&
                                      Vector3.Dot(hmdCamera.forward, (archCenter - hmdCamera.position).normalized) > 0.78f;
                bool hasLiveWeb = relayClient != null && relayClient.IsConnected && _activeFireflyCount > 0;
                if (_forceDoor4DemoMode || hasKeepsake || nearSouthWall || lookingAtDoor4 || hasLiveWeb)
                {
                    IsDoor4Awakened = true;
                    LimenProbeAndFakeRig.Emit("DOOR4_AWAKENED", $"\"keepsake\":{(hasKeepsake ? "true" : "false")},\"live\":{(hasLiveWeb ? "true" : "false")},\"gaze\":{(lookingAtDoor4 ? "true" : "false")}");
                }
            }

            if (inAttic && !inFinale)
            {
                UpdateAdaptiveGovernor(Time.unscaledDeltaTime, emitTelemetry: true);
                UpdateDoor4IgnitionAndOpening(dt, in currentPose, leftValid, rightValid, webDoor4Lights);
                AdvanceEchoTrails(dt);
                UpdateStarlightMapInteraction(dt);

                FlushArchSocketColors();
                Vector3 camPos = hmdCamera != null ? hmdCamera.position : new Vector3(0f, 1.55f, -1.55f);
                UpdateFirefliesAndTrailsMesh(dt, camPos);
                if (Door4Progress01 > 0.02f)
                {
                    RebuildStarlightMapMesh(_echoClock);
                }
            }

            // Publish 0x01 VR_POSE at 20 Hz to fail-open relay client
            if (relayClient != null && relayClient.networkEnabled)
            {
                _vrPosePublishAccum += dt;
                if (_vrPosePublishAccum >= 0.05f)
                {
                    _vrPosePublishAccum = 0f;
                    var pkt = new LimenVrPosePacket
                    {
                        Flags = LimenEchoProtocol.PackVrFlags(inAttic, IsDoor4Open, inFinale, _playerHandsNearDoor4, lampTouchedNow),
                        WorldId = portalController != null ? (byte)portalController.ActiveWorld : (byte)0,
                        Door4LightCount = (byte)Mathf.Clamp(Door4LightCount, 0, 7),
                        Door4Progress = (ushort)Mathf.RoundToInt(Mathf.Clamp01(Door4Progress01) * 1000f),
                        Seq = ++_vrPoseSeq,
                        GiantPose = currentPose
                    };
                    relayClient.PublishVrPose(in pkt);
                }
            }
        }

        private void UpdateDoor4IgnitionAndOpening(float dt, in LimenGiantPose pose, bool leftValid, bool rightValid, int webDoor4Lights)
        {
            if (door4ArchMaterial != null)
            {
                float targetAwaken = IsDoor4Awakened ? (IsDoor4Open ? 1.0f : 0.72f) : 0.0f;
                door4ArchMaterial.SetFloat(AwakenGlowProp, targetAwaken);
            }

            if (!IsDoor4Awakened) return;

            // Count player hands reaching near Door 4 (up to 2 lights)
            Vector3 archCenter = new Vector3(0f, 1.48f, -2.86f);
            int hands = 0;
            if (leftValid && Vector3.Distance(pose.LeftHand.Position, archCenter) < 1.65f) hands++;
            if (rightValid && Vector3.Distance(pose.RightHand.Position, archCenter) < 1.65f) hands++;
            // Accessible fallback for gaze / single-hand users standing close & looking at Door 4
            // (prevents single-hand / one-controller users from stalling at 6/7 lights)
            if (hands < 2 && hmdCamera != null && Vector3.Distance(hmdCamera.position, archCenter) < 1.95f &&
                Vector3.Dot(hmdCamera.forward, (archCenter - hmdCamera.position).normalized) > 0.72f)
            {
                hands = 2;
            }
            if (_forceDoor4DemoMode && hands < 2) hands = 2;
            _playerHandsNearDoor4 = Mathf.Clamp(hands, 0, 2);

            // Cooperative remaining 5 lights: live Web fireflies docked at Door 4 OR offline L0 echo convergence
            int coopLights = Mathf.Min(5, webDoor4Lights);
            if (coopLights < 5 && _playerHandsNearDoor4 > 0 && !IsDoor4Open)
            {
                _offlineCoopTimer += dt;
                if (_offlineCoopTimer >= 0.75f && _offlineCoopLitCount < 5)
                {
                    _offlineCoopTimer = 0f;
                    _offlineCoopLitCount++;
                }
                if (_offlineCoopLitCount > coopLights) coopLights = _offlineCoopLitCount;
            }

            int total = IsDoor4Open ? 7 : Mathf.Min(7, _playerHandsNearDoor4 + coopLights);
            Door4LightCount = total;

            for (int i = 0; i < 7; i++)
            {
                float target = (i < total) ? 1.0f : 0.0f;
                if (i < total && !_socketChimePlayed[i])
                {
                    _socketChimePlayed[i] = true;
                    if (audioSynth != null)
                    {
                        audioSynth.PlayDoor4SocketChime(i, LimenEchoProtocol.Door4SocketWorldPositions[i]);
                    }
                    LimenProbeAndFakeRig.Emit("DOOR4_SOCKET_LIT", $"\"socket\":{i},\"total\":{total}");
                }
                if (Mathf.Abs(_socketLit[i] - target) > 0.001f)
                {
                    _socketLit[i] = Mathf.MoveTowards(_socketLit[i], target, dt * 2.8f);
                    _archColorsDirty = true;
                }
            }

            if (Door4LightCount >= 7 && !IsDoor4Open)
            {
                IsDoor4Open = true;
                SaveSelfEchoIfReady();
                if (audioSynth != null)
                {
                    audioSynth.PlayDoor4OpenChord(LimenEchoProtocol.Door4WorldPosition + Vector3.up * 1.4f);
                }
                if (relayClient != null && relayClient.UploadEnabled && _selfRecordFrames >= 20 && !EchoUploadAccepted)
                {
                    HasPendingEchoUploadPrompt = true;
                }
                LimenProbeAndFakeRig.Emit("DOOR4_OPENED", $"\"stars\":{_echoCatalog.Count}");
            }

            if (IsDoor4Open && Door4Progress01 < 1.0f)
            {
                Door4Progress01 = Mathf.MoveTowards(Door4Progress01, 1.0f, dt / 2.4f);
                float ease = Door4Progress01 * Door4Progress01 * (3f - 2f * Door4Progress01);
                if (door4LeafPivot != null)
                {
                    door4LeafPivot.localRotation = Quaternion.Euler(0f, -110f * ease, 0f);
                }
                ApplyMasterToggleState();
            }
        }

        private void UpdateStarlightMapInteraction(float dt)
        {
            if (!IsDoor4Open || Door4Progress01 < 0.45f || hmdCamera == null) return;

            _hoveredStarIdx = -1;
            float bestDot = 0.965f;
            Vector3 camPos = hmdCamera.position;
            Vector3 camFwd = hmdCamera.forward;
            int count = Mathf.Min(_echoCatalog.Count, MaxStarMapStars);

            for (int i = 0; i < count; i++)
            {
                Vector3 toStar = (_starWorldPositions[i] - camPos).normalized;
                float d = Vector3.Dot(camFwd, toStar);
                if (d > bestDot)
                {
                    bestDot = d;
                    _hoveredStarIdx = i;
                }
            }

            bool triggerPressed = SampleAnyTriggerDown();
            if (triggerPressed && _hoveredStarIdx >= 0)
            {
                _replayedStarIdx = _hoveredStarIdx;
                _replayElapsedSec = 0f;
                _activeTrailCatalogIdx[0] = _hoveredStarIdx;
                _activeTrailTime[0] = 0f;
                if (audioSynth != null)
                {
                    audioSynth.PlayDoor4SocketChime(_hoveredStarIdx % 7, _starWorldPositions[_hoveredStarIdx]);
                }
                LimenProbeAndFakeRig.Emit("STARLIGHT_STAR_REPLAY",
                    $"\"starIdx\":{_hoveredStarIdx},\"source\":\"{_echoCatalog[_hoveredStarIdx].Source}\"");
            }
            else if (triggerPressed && HasPendingEchoUploadPrompt)
            {
                Vector3 promptPos = new Vector3(0.92f, 1.38f, -2.72f);
                if (Vector3.Dot(camFwd, (promptPos - camPos).normalized) > 0.94f)
                {
                    AcceptEchoUploadOptIn();
                }
            }

            if (_replayedStarIdx >= 0)
            {
                _replayElapsedSec += dt;
            }
        }

        private bool _prevTrigger;
        private bool SampleAnyTriggerDown()
        {
            bool down = false;
            XRInputDevice right = XRInputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (right.isValid && right.TryGetFeatureValue(XRCommonUsages.triggerButton, out bool rt) && rt) down = true;
            XRInputDevice left = XRInputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (left.isValid && left.TryGetFeatureValue(XRCommonUsages.triggerButton, out bool lt) && lt) down = true;
            bool rising = down && !_prevTrigger;
            _prevTrigger = down;
            return rising;
        }

        private void ApplyMasterToggleState()
        {
            bool inAttic = (portalController == null || portalController.ActiveWorld == LimenWorldId.Attic);
            bool activeBase = echoLayerEnabled && inAttic;
            bool activeArch = activeBase && !_finaleSuppressed;
            bool activePortal = activeBase && !_finaleSuppressed && (Door4Progress01 > 0.02f);
            bool activeFireflies = activeBase && !_finaleSuppressed;

            if (door4Root != null) door4Root.SetActive(activeArch);
            if (door4ArchRenderer != null) door4ArchRenderer.enabled = activeArch;
            if (door4LeafRenderer != null) door4LeafRenderer.enabled = activeArch;
            if (door4PortalRenderer != null) door4PortalRenderer.gameObject.SetActive(activePortal);
            if (starlightMapRenderer != null) starlightMapRenderer.gameObject.SetActive(activePortal);
            if (firefliesRenderer != null) firefliesRenderer.gameObject.SetActive(activeFireflies);
        }

        // =========================================================================
        // ZERO-GC DYNAMIC MESH BUILDERS (FIREFLIES + SILK TRAILS + STARLIGHT MAP)
        // =========================================================================
        private void AllocateDynamicMeshBuffers()
        {
            _dynVerts = new Vector3[TotalDynamicVerts];
            _dynUvs = new Vector2[TotalDynamicVerts];
            _dynCols = new Color32[TotalDynamicVerts];
            _dynTris = new int[TotalDynamicTris];

            int vCursor = 0;
            int tCursor = 0;

            // Pre-wire fixed triangle indices ONCE (unused quads collapse to zero-area at origin -> 0 GC forever!)
            for (int f = 0; f < MaxFireflies; f++)
            {
                AddQuadIndices(_dynTris, ref tCursor, vCursor);
                vCursor += 4;
                for (int s = 0; s < FireflyTrailPoints - 1; s++)
                {
                    int r0 = vCursor + s * 2;
                    int r1 = r0 + 2;
                    _dynTris[tCursor++] = r0; _dynTris[tCursor++] = r1; _dynTris[tCursor++] = r0 + 1;
                    _dynTris[tCursor++] = r0 + 1; _dynTris[tCursor++] = r1; _dynTris[tCursor++] = r1 + 1;
                }
                vCursor += FireflyTrailPoints * 2;
            }

            for (int e = 0; e < MaxActiveEchoTrails; e++)
            {
                // Head orb + 2 subtle hand spark quads
                for (int q = 0; q < 3; q++)
                {
                    AddQuadIndices(_dynTris, ref tCursor, vCursor);
                    vCursor += 4;
                }
                for (int s = 0; s < EchoRibbonPoints - 1; s++)
                {
                    int r0 = vCursor + s * 2;
                    int r1 = r0 + 2;
                    _dynTris[tCursor++] = r0; _dynTris[tCursor++] = r1; _dynTris[tCursor++] = r0 + 1;
                    _dynTris[tCursor++] = r0 + 1; _dynTris[tCursor++] = r1; _dynTris[tCursor++] = r1 + 1;
                }
                vCursor += EchoRibbonPoints * 2;
            }

            // Lamp shimmer ring strip + opt-in orb quad
            int ringBase = vCursor;
            for (int s = 0; s < LampRingSegs; s++)
            {
                int r0 = ringBase + s * 2;
                int r1 = r0 + 2;
                _dynTris[tCursor++] = r0; _dynTris[tCursor++] = r1; _dynTris[tCursor++] = r0 + 1;
                _dynTris[tCursor++] = r0 + 1; _dynTris[tCursor++] = r1; _dynTris[tCursor++] = r1 + 1;
            }
            vCursor += (LampRingSegs + 1) * 2;
            AddQuadIndices(_dynTris, ref tCursor, vCursor);

            _dynamicMesh = new Mesh { name = "Runtime_EchoFirefliesAndTrails" };
            _dynamicMesh.MarkDynamic();
            _dynamicMesh.SetVertices(_dynVerts);
            _dynamicMesh.SetUVs(0, _dynUvs);
            _dynamicMesh.SetColors(_dynCols);
            _dynamicMesh.SetIndices(_dynTris, MeshTopology.Triangles, 0, calculateBounds: false);
            _dynamicMesh.bounds = new Bounds(new Vector3(0f, 1.8f, -1.0f), new Vector3(10f, 6f, 12f));
            if (firefliesFilter != null) firefliesFilter.sharedMesh = _dynamicMesh;

            // Starlight Map fixed buffers
            _starVerts = new Vector3[StarMapTotalVerts];
            _starUvs = new Vector2[StarMapTotalVerts];
            _starCols = new Color32[StarMapTotalVerts];
            _starTris = new int[StarMapTotalTris];
            int sv = 0, st = 0;
            for (int i = 0; i < MaxStarMapStars; i++)
            {
                AddQuadIndices(_starTris, ref st, sv); sv += 4;
                AddQuadIndices(_starTris, ref st, sv); sv += 4;
                AddQuadIndices(_starTris, ref st, sv); sv += 4;
            }
            for (int l = 0; l < MaxStarMapLinks; l++)
            {
                AddQuadIndices(_starTris, ref st, sv); sv += 4;
            }

            _starMapMesh = new Mesh { name = "Runtime_Door4StarlightMap" };
            _starMapMesh.MarkDynamic();
            _starMapMesh.SetVertices(_starVerts);
            _starMapMesh.SetUVs(0, _starUvs);
            _starMapMesh.SetColors(_starCols);
            _starMapMesh.SetIndices(_starTris, MeshTopology.Triangles, 0, calculateBounds: false);
            _starMapMesh.bounds = new Bounds(new Vector3(0f, 1.6f, -4.5f), new Vector3(6f, 4f, 4f));
            if (starlightMapFilter != null) starlightMapFilter.sharedMesh = _starMapMesh;
        }

        private static void AddQuadIndices(int[] tris, ref int cursor, int baseVert)
        {
            tris[cursor++] = baseVert;
            tris[cursor++] = baseVert + 1;
            tris[cursor++] = baseVert + 2;
            tris[cursor++] = baseVert;
            tris[cursor++] = baseVert + 2;
            tris[cursor++] = baseVert + 3;
        }

        private void UpdateFirefliesAndTrailsMesh(float dt, Vector3 camPos)
        {
            if (_dynamicMesh == null || _dynVerts == null) return;

            int vCursor = 0;
            Color32 zeroCol = new Color32(0, 0, 0, 0);

            // 1. Up to CurrentFireflyCap (48/32/20/12) live/ambient Fireflies + adaptive comet silk trails (0 B GC)
            int renderedFireflies = Mathf.Min(_activeFireflyCount, TierFireflyCaps[_adaptiveTier]);
            int activeTrailPts = TierTrailPoints[_adaptiveTier];
            for (int f = 0; f < MaxFireflies; f++)
            {
                if (f < renderedFireflies)
                {
                    Vector3 pos = _fireflySmoothedPos[f];
                    Color32 col = _fireflyColor[f];
                    float sz = (_fireflyDocked[f] ? 0.085f : 0.068f) * (1.0f + _fireflyPulse[f] * 0.35f);
                    WriteBillboardQuad(_dynVerts, _dynUvs, _dynCols, vCursor, pos, camPos, sz, col);
                    vCursor += 4;

                    int ringBase = f * FireflyTrailPoints;
                    WriteSilkRibbon(_dynVerts, _dynUvs, _dynCols, vCursor, _fireflyTrailRing, ringBase, activeTrailPts, FireflyTrailPoints, camPos, 0.015f, col, zeroCol);
                    vCursor += FireflyTrailPoints * 2;
                }
                else
                {
                    CollapseVerts(_dynVerts, _dynCols, vCursor, FireflyVertsPerUnit, zeroCol);
                    vCursor += FireflyVertsPerUnit;
                }
            }

            // 2. Up to 5 Echo Trails (warm starlight head orb + 2 subtle hand sparks + 24-point silk ribbon)
            int showEchoCount = (IsDoor4Awakened || IsDoor4Open || _echoCatalog.Count > 0) ? Mathf.Min(MaxActiveEchoTrails, _echoCatalog.Count) : 0;
            for (int e = 0; e < MaxActiveEchoTrails; e++)
            {
                int catIdx = _activeTrailCatalogIdx[e];
                bool valid = e < showEchoCount && catIdx >= 0 && catIdx < _echoCatalog.Count && _echoCatalog[catIdx].Frames != null && _echoCatalog[catIdx].Frames.Length >= 2;
                if (!valid)
                {
                    CollapseVerts(_dynVerts, _dynCols, vCursor, EchoVertsPerUnit, zeroCol);
                    vCursor += EchoVertsPerUnit;
                    continue;
                }

                LimenDecodedEchoRecord rec = _echoCatalog[catIdx];
                float dur = Mathf.Max(2.0f, rec.DurationSec);
                float tNorm = Mathf.Repeat(_activeTrailTime[e] / dur, 1.0f);
                LimenGiantPose cur = SampleEchoFrame(rec.Frames, tNorm);

                Color c = LimenEchoProtocol.HueToStarlightColor(rec.Hue);
                float alphaScale = (e == 0 && _replayedStarIdx == catIdx) ? 0.96f : (IsDoor4Awakened ? 0.72f : 0.38f);
                Color32 headCol = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(alphaScale * 255f));
                Color32 handCol = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), (byte)(alphaScale * 170f));

                WriteBillboardQuad(_dynVerts, _dynUvs, _dynCols, vCursor, cur.Head.Position, camPos, 0.095f, headCol);
                vCursor += 4;
                WriteBillboardQuad(_dynVerts, _dynUvs, _dynCols, vCursor, cur.LeftHand.Position, camPos, 0.048f, handCol);
                vCursor += 4;
                WriteBillboardQuad(_dynVerts, _dynUvs, _dynCols, vCursor, cur.RightHand.Position, camPos, 0.048f, handCol);
                vCursor += 4;

                // 24-segment silk ribbon trailing smoothly behind head position
                float spanNorm = 0.24f;
                for (int s = 0; s < EchoRibbonPoints; s++)
                {
                    float frac = (float)s / (EchoRibbonPoints - 1);
                    float sampleT = Mathf.Repeat(tNorm - frac * spanNorm + 1.0f, 1.0f);
                    Vector3 p = SampleEchoFrame(rec.Frames, sampleT).Head.Position;
                    float nextT = Mathf.Repeat(sampleT + 0.015f, 1.0f);
                    Vector3 pNext = SampleEchoFrame(rec.Frames, nextT).Head.Position;

                    Vector3 tangent = pNext - p;
                    if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.forward;
                    else tangent.Normalize();

                    Vector3 toCam = (camPos - p);
                    if (toCam.sqrMagnitude < 1e-6f) toCam = Vector3.up;
                    else toCam.Normalize();

                    Vector3 side = Vector3.Cross(tangent, toCam);
                    if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
                    else side.Normalize();

                    float width = Mathf.Lerp(0.024f, 0.002f, frac);
                    byte a = (byte)(Mathf.Clamp01((1.0f - frac) * (1.0f - frac) * alphaScale * 0.85f) * 255f);
                    Color32 rc = new Color32(headCol.r, headCol.g, headCol.b, a);

                    int idx0 = vCursor + s * 2;
                    _dynVerts[idx0] = p - side * width;
                    _dynVerts[idx0 + 1] = p + side * width;
                    _dynUvs[idx0] = new Vector2(2.0f, -1.0f);
                    _dynUvs[idx0 + 1] = new Vector2(2.0f, 1.0f);
                    _dynCols[idx0] = rc;
                    _dynCols[idx0 + 1] = rc;
                }
                vCursor += EchoRibbonPoints * 2;
            }

            // 3. Lamp Pulse Golden Shimmer Ring (expands around Attic Study Bench Desk Lamp when touched!)
            if (_lampPulseTimer > 0.001f)
            {
                float progress = 1.0f - (_lampPulseTimer / 1.6f);
                float radius = Mathf.Lerp(0.14f, 0.82f, progress);
                float thick = Mathf.Lerp(0.055f, 0.014f, progress);
                byte alpha = (byte)(Mathf.Sin(progress * Mathf.PI) * 215f);
                Color32 ringCol = new Color32(248, 214, 134, alpha);
                Vector3 lampPos = LimenEchoProtocol.DeskLampWorldPosition;

                for (int s = 0; s <= LampRingSegs; s++)
                {
                    float ang = (float)s / LampRingSegs * Mathf.PI * 2f;
                    float ca = Mathf.Cos(ang);
                    float sa = Mathf.Sin(ang);
                    int idx = vCursor + s * 2;
                    _dynVerts[idx] = lampPos + new Vector3(ca * (radius - thick), 0.06f * Mathf.Sin(ang * 2f), sa * (radius - thick));
                    _dynVerts[idx + 1] = lampPos + new Vector3(ca * (radius + thick), 0.06f * Mathf.Sin(ang * 2f), sa * (radius + thick));
                    _dynUvs[idx] = new Vector2(2.0f, -1.0f);
                    _dynUvs[idx + 1] = new Vector2(2.0f, 1.0f);
                    _dynCols[idx] = ringCol;
                    _dynCols[idx + 1] = ringCol;
                }
            }
            else
            {
                CollapseVerts(_dynVerts, _dynCols, vCursor, (LampRingSegs + 1) * 2, zeroCol);
            }
            vCursor += (LampRingSegs + 1) * 2;

            // 4. Subtle Opt-In Echo Leave Orb beside Door 4 (only when relay uploadEnabled & Door 4 open)
            if (HasPendingEchoUploadPrompt && !EchoUploadAccepted)
            {
                float bob = Mathf.Sin(_echoClock * 2.4f) * 0.035f;
                Vector3 promptPos = new Vector3(0.92f, 1.38f + bob, -2.72f);
                WriteBillboardQuad(_dynVerts, _dynUvs, _dynCols, vCursor, promptPos, camPos, 0.11f, new Color32(248, 224, 152, 220));
            }
            else
            {
                CollapseVerts(_dynVerts, _dynCols, vCursor, 4, zeroCol);
            }

            _dynamicMesh.SetVertices(_dynVerts);
            _dynamicMesh.SetUVs(0, _dynUvs);
            _dynamicMesh.SetColors(_dynCols);
        }

        private void RebuildStarlightMapMesh(float timeSec)
        {
            if (_starMapMesh == null || _starVerts == null) return;

            int vCursor = 0;
            Color32 zeroCol = new Color32(0, 0, 0, 0);
            int starCount = Mathf.Min(_echoCatalog.Count, MaxStarMapStars);

            for (int i = 0; i < MaxStarMapStars; i++)
            {
                if (i >= starCount)
                {
                    CollapseVerts(_starVerts, _starCols, vCursor, StarVertsPerUnit, zeroCol);
                    vCursor += StarVertsPerUnit;
                    continue;
                }

                Vector3 basePos = _starWorldPositions[i];
                float floatY = Mathf.Sin(timeSec * 1.15f + i * 1.37f) * 0.032f;
                Vector3 p = new Vector3(basePos.x, basePos.y + floatY, basePos.z);

                bool isSelected = (i == _replayedStarIdx || i == _hoveredStarIdx);
                float sz = isSelected ? 0.16f : 0.105f;
                Color32 col = _starColors[i];
                if (isSelected) col = new Color32(255, 244, 206, 255);

                // Soft glowing halo quad facing +Z into the Attic
                WriteFixedZQuad(_starVerts, _starUvs, _starCols, vCursor, p, sz, sz, col);
                vCursor += 4;
                // Delicate horizontal & vertical starlight flare spikes
                WriteFixedZQuad(_starVerts, _starUvs, _starCols, vCursor, p, sz * 1.65f, sz * 0.24f, col);
                vCursor += 4;
                WriteFixedZQuad(_starVerts, _starUvs, _starCols, vCursor, p, sz * 0.24f, sz * 1.65f, col);
                vCursor += 4;
            }

            // Constellation filaments softly linking adjacent visitor stars in the alcove
            int linkIdx = 0;
            Color32 linkCol = new Color32(190, 206, 240, 88);
            for (int i = 0; i < starCount - 1 && linkIdx < MaxStarMapLinks; i++)
            {
                Vector3 a = _starWorldPositions[i];
                Vector3 b = _starWorldPositions[i + 1];
                WriteSegmentQuad(_starVerts, _starUvs, _starCols, vCursor, a, b, 0.008f, linkCol);
                vCursor += 4;
                linkIdx++;

                if (i + 2 < starCount && (i % 2 == 0) && linkIdx < MaxStarMapLinks)
                {
                    WriteSegmentQuad(_starVerts, _starUvs, _starCols, vCursor, a, _starWorldPositions[i + 2], 0.006f, new Color32(170, 188, 228, 56));
                    vCursor += 4;
                    linkIdx++;
                }
            }
            for (; linkIdx < MaxStarMapLinks; linkIdx++)
            {
                CollapseVerts(_starVerts, _starCols, vCursor, 4, zeroCol);
                vCursor += 4;
            }

            _starMapMesh.SetVertices(_starVerts);
            _starMapMesh.SetUVs(0, _starUvs);
            _starMapMesh.SetColors(_starCols);
        }

        private static void WriteBillboardQuad(Vector3[] verts, Vector2[] uvs, Color32[] cols, int start, Vector3 center, Vector3 camPos, float halfSize, Color32 col)
        {
            Vector3 fwd = camPos - center;
            if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.forward;
            else fwd.Normalize();

            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            else right.Normalize();
            Vector3 up = Vector3.Cross(fwd, right);

            Vector3 r = right * halfSize;
            Vector3 u = up * halfSize;

            verts[start + 0] = center - r - u;
            verts[start + 1] = center - r + u;
            verts[start + 2] = center + r + u;
            verts[start + 3] = center + r - u;

            uvs[start + 0] = new Vector2(-1f, -1f);
            uvs[start + 1] = new Vector2(-1f, 1f);
            uvs[start + 2] = new Vector2(1f, 1f);
            uvs[start + 3] = new Vector2(1f, -1f);

            cols[start + 0] = col;
            cols[start + 1] = col;
            cols[start + 2] = col;
            cols[start + 3] = col;
        }

        private static void WriteFixedZQuad(Vector3[] verts, Vector2[] uvs, Color32[] cols, int start, Vector3 center, float halfW, float halfH, Color32 col)
        {
            verts[start + 0] = new Vector3(center.x - halfW, center.y - halfH, center.z);
            verts[start + 1] = new Vector3(center.x - halfW, center.y + halfH, center.z);
            verts[start + 2] = new Vector3(center.x + halfW, center.y + halfH, center.z);
            verts[start + 3] = new Vector3(center.x + halfW, center.y - halfH, center.z);

            uvs[start + 0] = new Vector2(-1f, -1f);
            uvs[start + 1] = new Vector2(-1f, 1f);
            uvs[start + 2] = new Vector2(1f, 1f);
            uvs[start + 3] = new Vector2(1f, -1f);

            cols[start + 0] = col;
            cols[start + 1] = col;
            cols[start + 2] = col;
            cols[start + 3] = col;
        }

        private static void WriteSegmentQuad(Vector3[] verts, Vector2[] uvs, Color32[] cols, int start, Vector3 a, Vector3 b, float halfWidth, Color32 col)
        {
            Vector3 dir = b - a;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.right;
            else dir.Normalize();
            Vector3 perp = Vector3.Cross(dir, Vector3.forward);
            if (perp.sqrMagnitude < 1e-6f) perp = Vector3.up;
            else perp.Normalize();
            perp *= halfWidth;

            verts[start + 0] = a - perp;
            verts[start + 1] = a + perp;
            verts[start + 2] = b + perp;
            verts[start + 3] = b - perp;

            uvs[start + 0] = new Vector2(2.0f, -1.0f);
            uvs[start + 1] = new Vector2(2.0f, 1.0f);
            uvs[start + 2] = new Vector2(2.0f, 1.0f);
            uvs[start + 3] = new Vector2(2.0f, -1.0f);

            cols[start + 0] = col;
            cols[start + 1] = col;
            cols[start + 2] = col;
            cols[start + 3] = col;
        }

        private static void WriteSilkRibbon(
            Vector3[] verts, Vector2[] uvs, Color32[] cols,
            int start, Vector3[] ring, int ringBase,
            int activeCount, int totalSlots,
            Vector3 camPos, float maxWidth, Color32 baseCol, Color32 zeroCol)
        {
            int count = Mathf.Clamp(activeCount, 2, totalSlots);
            Vector3 lastPos = ring[ringBase];
            for (int s = 0; s < count; s++)
            {
                Vector3 p = ring[ringBase + s];
                lastPos = p;
                Vector3 pRef = (s + 1 < count) ? ring[ringBase + s + 1] : ring[ringBase + s - 1];
                Vector3 tangent = (s + 1 < count) ? (p - pRef) : (pRef - p);
                if (tangent.sqrMagnitude < 1e-6f) tangent = Vector3.up;
                else tangent.Normalize();

                Vector3 toCam = camPos - p;
                if (toCam.sqrMagnitude < 1e-6f) toCam = Vector3.forward;
                else toCam.Normalize();

                Vector3 side = Vector3.Cross(tangent, toCam);
                if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
                else side.Normalize();

                float frac = (float)s / (count - 1);
                float w = (s == count - 1 && count < totalSlots) ? 0f : Mathf.Lerp(maxWidth, 0.002f, frac);
                byte a = (byte)(Mathf.Clamp01((1.0f - frac) * (1.0f - frac)) * (baseCol.a * 0.72f));
                Color32 rc = new Color32(baseCol.r, baseCol.g, baseCol.b, a);

                int idx = start + s * 2;
                verts[idx] = p - side * w;
                verts[idx + 1] = p + side * w;
                uvs[idx] = new Vector2(2.0f, -1.0f);
                uvs[idx + 1] = new Vector2(2.0f, 1.0f);
                cols[idx] = rc;
                cols[idx + 1] = rc;
            }

            // Collapse unused tail ribbon segments to lastPos (zero-area degenerate tris, 0 GC!)
            for (int s = count; s < totalSlots; s++)
            {
                int idx = start + s * 2;
                verts[idx] = lastPos;
                verts[idx + 1] = lastPos;
                cols[idx] = zeroCol;
                cols[idx + 1] = zeroCol;
            }
        }

        private static void CollapseVerts(Vector3[] verts, Color32[] cols, int start, int count, Color32 zeroCol)
        {
            for (int i = 0; i < count; i++)
            {
                verts[start + i] = Vector3.zero;
                cols[start + i] = zeroCol;
            }
        }

        // =========================================================================
        // DOOR 4 SOCKET VERTEX COLOR UPDATER (1 RENDERER, 0 B GC)
        // =========================================================================
        private void InitializeArchRuntimeColors()
        {
            if (door4ArchFilter == null || door4ArchFilter.sharedMesh == null) return;
            _archRuntimeMesh = Instantiate(door4ArchFilter.sharedMesh);
            _archRuntimeMesh.name = "Runtime_Door4ArchAndSockets";
            door4ArchFilter.sharedMesh = _archRuntimeMesh;
            _archBaseColors = _archRuntimeMesh.colors;
            if (_archBaseColors == null || _archBaseColors.Length != _archRuntimeMesh.vertexCount)
            {
                _archBaseColors = new Color[_archRuntimeMesh.vertexCount];
                for (int i = 0; i < _archBaseColors.Length; i++) _archBaseColors[i] = new Color(0.85f, 0f, 0f, 0f);
            }
            _archWorkingColors = new Color[_archBaseColors.Length];
            Array.Copy(_archBaseColors, _archWorkingColors, _archBaseColors.Length);
        }

        private void FlushArchSocketColors()
        {
            if (!_archColorsDirty || _archRuntimeMesh == null || _archWorkingColors == null) return;
            _archColorsDirty = false;

            for (int s = 0; s < 7; s++)
            {
                int start = (socketVertStarts != null && s < socketVertStarts.Length) ? socketVertStarts[s] : 0;
                int count = (socketVertCounts != null && s < socketVertCounts.Length) ? socketVertCounts[s] : 0;
                if (count <= 0 || start < 0 || start + count > _archWorkingColors.Length) continue;

                float lit = Mathf.Clamp01(_socketLit[s]);
                for (int i = 0; i < count; i++)
                {
                    Color c = _archBaseColors[start + i];
                    c.a = lit;
                    _archWorkingColors[start + i] = c;
                }
            }

            _archRuntimeMesh.SetColors(_archWorkingColors);
        }

        // =========================================================================
        // L0 CURATED REALISTIC BAKED ECHOES + SELF-ECHO PERSISTENCE
        // =========================================================================
        private void SeedBakedAndLocalEchoCatalog()
        {
            _echoCatalog.Clear();

            // 5 curated warm Attic visitor echoes (source="baked", never faking online count!)
            _echoCatalog.Add(CreateCuratedBakedEcho("baked_01", hue: 28, durationSec: 22f, seed: 101, targetSocketIdx: 2));
            _echoCatalog.Add(CreateCuratedBakedEcho("baked_02", hue: 72, durationSec: 26f, seed: 202, targetSocketIdx: 3));
            _echoCatalog.Add(CreateCuratedBakedEcho("baked_03", hue: 145, durationSec: 24f, seed: 303, targetSocketIdx: 4));
            _echoCatalog.Add(CreateCuratedBakedEcho("baked_04", hue: 210, durationSec: 28f, seed: 404, targetSocketIdx: 5));
            _echoCatalog.Add(CreateCuratedBakedEcho("baked_05", hue: 46, durationSec: 25f, seed: 505, targetSocketIdx: 6));

            // Load previous visit's local self-echo so player literally meets their own past golden light trail!
            TryLoadSelfEchoIntoCatalog();
        }

        private static LimenDecodedEchoRecord CreateCuratedBakedEcho(string id, byte hue, float durationSec, int seed, int targetSocketIdx)
        {
            int frameCount = 120; // 12s at 10 Hz
            var frames = new LimenGiantPose[frameCount];
            Vector3 socketPos = LimenEchoProtocol.Door4SocketWorldPositions[Mathf.Clamp(targetSocketIdx, 0, 6)];

            // Gentle, organic Attic exploration path sweeping between Door 1, Shelf, Lamp, and converging toward Door 4
            Vector3 p0, p1, p2, p3;
            switch (seed)
            {
                case 101:
                    p0 = new Vector3(-0.35f, 1.52f, -1.40f);
                    p1 = new Vector3(-1.15f, 1.58f,  0.15f);
                    p2 = new Vector3(-0.20f, 1.66f,  1.05f);
                    p3 = socketPos + new Vector3(0.08f, -0.04f, 0.35f);
                    break;
                case 202:
                    p0 = new Vector3( 0.45f, 1.56f, -1.30f);
                    p1 = new Vector3( 1.35f, 1.48f, -0.85f);
                    p2 = new Vector3( 1.10f, 1.62f,  0.55f);
                    p3 = socketPos + new Vector3(-0.08f, 0.02f, 0.35f);
                    break;
                case 303:
                    p0 = new Vector3(-1.45f, 1.60f,  0.60f);
                    p1 = new Vector3(-1.90f, 1.72f,  2.15f);
                    p2 = new Vector3(-0.75f, 1.85f, -0.60f);
                    p3 = socketPos + new Vector3(0.05f, 0.04f, 0.32f);
                    break;
                case 404:
                    p0 = new Vector3( 0.15f, 1.55f,  1.25f);
                    p1 = new Vector3( 1.45f, 1.64f,  0.65f);
                    p2 = new Vector3( 0.85f, 1.78f, -1.55f);
                    p3 = socketPos + new Vector3(-0.05f, 0.04f, 0.32f);
                    break;
                default:
                    p0 = new Vector3( 0.00f, 1.52f, -1.65f);
                    p1 = new Vector3(-0.90f, 1.74f,  0.30f);
                    p2 = new Vector3( 0.90f, 1.88f, -0.25f);
                    p3 = socketPos + new Vector3(0.00f, -0.02f, 0.36f);
                    break;
            }

            for (int i = 0; i < frameCount; i++)
            {
                float u = (float)i / (frameCount - 1);
                // Closed Catmull-like cubic Bezier loop with gentle floating arc
                float loopU = u < 0.78f ? (u / 0.78f) : (1.0f - (u - 0.78f) / 0.22f);
                Vector3 head = EvalCubicBezier(p0, p1, p2, p3, loopU);
                head.y += Mathf.Sin(u * Mathf.PI * 4f + seed) * 0.09f;

                Vector3 leftHand = head + new Vector3(-0.28f, -0.26f + Mathf.Sin(u * 6.28f) * 0.06f, 0.18f);
                Vector3 rightHand = head + new Vector3(0.28f, -0.22f + Mathf.Cos(u * 6.28f) * 0.06f, 0.22f);

                frames[i] = new LimenGiantPose
                {
                    Head = new LimenSinglePose { Position = LimenEchoProtocol.ClampAtticFireflyPosition(head), Rotation = Quaternion.identity },
                    LeftHand = new LimenSinglePose { Position = LimenEchoProtocol.ClampAtticFireflyPosition(leftHand), Rotation = Quaternion.identity },
                    RightHand = new LimenSinglePose { Position = LimenEchoProtocol.ClampAtticFireflyPosition(rightHand), Rotation = Quaternion.identity }
                };
            }

            return new LimenDecodedEchoRecord
            {
                Id = id,
                Source = "baked",
                Hue = hue,
                DurationSec = durationSec,
                Frames = frames
            };
        }

        private static Vector3 EvalCubicBezier(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float u = 1f - t;
            return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
        }

        private void RecordSelfEchoFrame(float dt, in LimenGiantPose pose)
        {
            if (_selfRecordFrames >= LimenEchoProtocol.MaxEchoFrames) return;
            _selfRecordAccum += dt;
            if (_selfRecordAccum < 0.10f) return; // 10 Hz
            _selfRecordAccum -= 0.10f;

            LimenEchoProtocol.WriteGiantPose(_selfRecordBytes, _selfRecordFrames * LimenEchoProtocol.GiantPoseBytes, in pose);
            _selfRecordFrames++;
        }

        private void SaveSelfEchoIfReady()
        {
            if (_selfEchoSavedThisSession || _selfRecordFrames < 20) return;
            try
            {
                string path = Path.Combine(Application.persistentDataPath, SelfEchoFileName);
                string tmp = path + ".tmp";
                int len = _selfRecordFrames * LimenEchoProtocol.GiantPoseBytes;
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    fs.Write(_selfRecordBytes, 0, len);
                    fs.Flush(true);
                }
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                _selfEchoSavedThisSession = true;
            }
            catch
            {
                // Fail-open if storage unavailable
            }
        }

        private void TryLoadSelfEchoIntoCatalog()
        {
            try
            {
                string path = Path.Combine(Application.persistentDataPath, SelfEchoFileName);
                if (!File.Exists(path)) return;
                byte[] raw = File.ReadAllBytes(path);
                if (raw.Length < LimenEchoProtocol.GiantPoseBytes * 10 || raw.Length % LimenEchoProtocol.GiantPoseBytes != 0) return;

                int count = Mathf.Min(raw.Length / LimenEchoProtocol.GiantPoseBytes, LimenEchoProtocol.MaxEchoFrames);
                var frames = new LimenGiantPose[count];
                for (int i = 0; i < count; i++)
                {
                    LimenGiantPose gp = LimenEchoProtocol.ReadGiantPose(raw, i * LimenEchoProtocol.GiantPoseBytes);
                    gp.Head.Position = LimenEchoProtocol.ClampAtticFireflyPosition(gp.Head.Position);
                    gp.LeftHand.Position = LimenEchoProtocol.ClampAtticFireflyPosition(gp.LeftHand.Position);
                    gp.RightHand.Position = LimenEchoProtocol.ClampAtticFireflyPosition(gp.RightHand.Position);
                    frames[i] = gp;
                }

                // Place player's own past self-echo at index 0 so they immediately meet their past light trail!
                _echoCatalog.Insert(0, new LimenDecodedEchoRecord
                {
                    Id = "self_prev",
                    Source = "self",
                    Hue = 36,
                    DurationSec = Mathf.Clamp(count * 0.1f, 6f, 60f),
                    Frames = frames
                });
            }
            catch
            {
                // Fail-open cleanly on corrupt local file
            }
        }

        private void HandleRemoteEchoesFetched(List<LimenDecodedEchoRecord> remoteEchoes)
        {
            if (remoteEchoes == null || remoteEchoes.Count == 0) return;
            for (int i = 0; i < remoteEchoes.Count && _echoCatalog.Count < MaxStarMapStars; i++)
            {
                _echoCatalog.Add(remoteEchoes[i]);
            }
            ComputeStarlightMapLayout();
            RebuildStarlightMapMesh(_echoClock);
        }

        private void AssignDefaultActiveTrails()
        {
            for (int i = 0; i < MaxActiveEchoTrails; i++)
            {
                _activeTrailCatalogIdx[i] = i < _echoCatalog.Count ? i : -1;
                _activeTrailTime[i] = i * 4.3f;
            }
        }

        private void AdvanceEchoTrails(float dt)
        {
            for (int i = 0; i < MaxActiveEchoTrails; i++)
            {
                _activeTrailTime[i] += dt;
            }
        }

        private void ComputeStarlightMapLayout()
        {
            int count = Mathf.Min(_echoCatalog.Count, MaxStarMapStars);
            for (int i = 0; i < count; i++)
            {
                // Arrange visitor stars in a balanced 3D constellation inside the Starlight Map Alcove:
                // x in [-1.8, +1.8], y in [0.85, 2.35], z in [-3.6, -5.5]
                float goldenAngle = i * 2.3999632f;
                float r = Mathf.Sqrt((i + 0.5f) / Mathf.Max(count, 5));
                float x = Mathf.Clamp(Mathf.Cos(goldenAngle) * r * 1.35f, -1.85f, 1.85f);
                float y = Mathf.Clamp(1.58f + Mathf.Sin(goldenAngle) * r * 0.68f, 0.85f, 2.35f);
                float z = Mathf.Lerp(-3.75f, -5.45f, ((i * 7) % 11) / 10.0f);
                _starWorldPositions[i] = new Vector3(x, y, z);

                Color c = LimenEchoProtocol.HueToStarlightColor(_echoCatalog[i].Hue);
                _starColors[i] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), 240);
            }
        }

        private static LimenGiantPose SampleEchoFrame(LimenGiantPose[] frames, float normT)
        {
            int n = frames.Length;
            if (n == 1) return frames[0];
            float fIdx = Mathf.Clamp01(normT) * (n - 1);
            int i0 = Mathf.Clamp((int)fIdx, 0, n - 1);
            int i1 = Mathf.Min(i0 + 1, n - 1);
            float frac = fIdx - i0;
            return new LimenGiantPose
            {
                Head = new LimenSinglePose { Position = Vector3.Lerp(frames[i0].Head.Position, frames[i1].Head.Position, frac), Rotation = Quaternion.identity },
                LeftHand = new LimenSinglePose { Position = Vector3.Lerp(frames[i0].LeftHand.Position, frames[i1].LeftHand.Position, frac), Rotation = Quaternion.identity },
                RightHand = new LimenSinglePose { Position = Vector3.Lerp(frames[i0].RightHand.Position, frames[i1].RightHand.Position, frac), Rotation = Quaternion.identity }
            };
        }

        // =========================================================================
        // FIREFLY SMOOTHING & SHOWCASE SEEDERS (0 B GC)
        // =========================================================================
        private void SyncLiveFireflies(int count, float dt)
        {
            int prevCount = _activeFireflyCount;
            _activeFireflyCount = Mathf.Clamp(count, 0, MaxFireflies);
            float lerpStep = Mathf.Clamp01(dt * 12f);

            _trailRecordAccum += dt;
            bool shiftTrails = _trailRecordAccum >= 0.045f;
            if (shiftTrails) _trailRecordAccum = 0f;

            for (int i = 0; i < _activeFireflyCount; i++)
            {
                Vector3 target = _incomingFireflies[i].Position;
                if (i >= prevCount)
                {
                    _fireflySmoothedPos[i] = target;
                    int rBase = i * FireflyTrailPoints;
                    for (int s = 0; s < FireflyTrailPoints; s++) _fireflyTrailRing[rBase + s] = target;
                }
                else
                {
                    _fireflySmoothedPos[i] = Vector3.Lerp(_fireflySmoothedPos[i], target, lerpStep);
                }

                if (shiftTrails) PushFireflyTrailPoint(i, _fireflySmoothedPos[i]);

                Color c = LimenEchoProtocol.HueToStarlightColor(_incomingFireflies[i].Hue);
                _fireflyColor[i] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), 235);
                _fireflyPulse[i] = _incomingFireflies[i].PulseGlow ? 1.0f : 0.2f;
                _fireflyDocked[i] = _incomingFireflies[i].DockedAtDoor4;
            }
        }

        private void SyncOfflineEchoMotes(int targetCount, float dt)
        {
            int prev = _activeFireflyCount;
            _activeFireflyCount = Mathf.Clamp(targetCount, 0, MaxFireflies);
            _trailRecordAccum += dt;
            bool shiftTrails = _trailRecordAccum >= 0.05f;
            if (shiftTrails) _trailRecordAccum = 0f;

            for (int i = 0; i < _activeFireflyCount; i++)
            {
                Vector3 socket = LimenEchoProtocol.Door4SocketWorldPositions[(i + 2) % 7];
                float ang = _echoClock * (0.75f + i * 0.14f) + i * 1.25f;
                float radius = (i < _offlineCoopLitCount) ? 0.04f : 0.42f;
                Vector3 pos = socket + new Vector3(Mathf.Cos(ang) * radius, Mathf.Sin(ang * 1.3f) * (radius * 0.55f), 0.14f + Mathf.Abs(Mathf.Sin(ang)) * radius);
                pos = LimenEchoProtocol.ClampAtticFireflyPosition(pos);

                if (i >= prev)
                {
                    _fireflySmoothedPos[i] = pos;
                    int rBase = i * FireflyTrailPoints;
                    for (int s = 0; s < FireflyTrailPoints; s++) _fireflyTrailRing[rBase + s] = pos;
                }
                else
                {
                    _fireflySmoothedPos[i] = Vector3.Lerp(_fireflySmoothedPos[i], pos, Mathf.Clamp01(dt * 8f));
                }
                if (shiftTrails) PushFireflyTrailPoint(i, _fireflySmoothedPos[i]);

                Color c = LimenEchoProtocol.HueToStarlightColor((byte)(30 + i * 44));
                _fireflyColor[i] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), 228);
                _fireflyPulse[i] = (i < _offlineCoopLitCount) ? 0.9f : 0.35f;
                _fireflyDocked[i] = (i < _offlineCoopLitCount);
            }
        }

        private void SeedShowcaseFireflies(int count, int dockedCount)
        {
            _activeFireflyCount = Mathf.Clamp(count, 0, MaxFireflies);
            for (int i = 0; i < _activeFireflyCount; i++)
            {
                Vector3 pos;
                bool docked = i < dockedCount && i < 7;
                if (docked)
                {
                    pos = LimenEchoProtocol.Door4SocketWorldPositions[i] + new Vector3(0f, 0f, 0.12f);
                }
                else
                {
                    float frac = (float)i / Mathf.Max(1, _activeFireflyCount);
                    float ang = i * 2.39996f;
                    float rad = 0.65f + (i % 7) * 0.28f;
                    float x = Mathf.Clamp(Mathf.Cos(ang) * rad, -2.55f, 2.55f);
                    float y = Mathf.Clamp(0.85f + frac * 1.95f + Mathf.Sin(ang * 2f) * 0.25f, 0.55f, 2.85f);
                    float z = Mathf.Clamp(-2.55f + (i % 9) * 0.34f, -2.75f, 0.85f);
                    pos = new Vector3(x, y, z);
                }

                _fireflySmoothedPos[i] = pos;
                Color c = LimenEchoProtocol.HueToStarlightColor((byte)((i * 37) % 255));
                _fireflyColor[i] = new Color32((byte)(c.r * 255f), (byte)(c.g * 255f), (byte)(c.b * 255f), 240);
                _fireflyPulse[i] = docked ? 1.0f : 0.55f;
                _fireflyDocked[i] = docked;

                // Seed graceful curved trail behind each firefly for instant still beauty
                int rBase = i * FireflyTrailPoints;
                for (int s = 0; s < FireflyTrailPoints; s++)
                {
                    float back = s * 0.075f;
                    float sway = Mathf.Sin(i + s * 0.65f) * 0.05f;
                    _fireflyTrailRing[rBase + s] = pos + new Vector3(sway, -back * 0.35f, back * 0.85f);
                }
            }
        }

        private void AnimateStressFireflies(float dt)
        {
            _trailRecordAccum += dt;
            bool shift = _trailRecordAccum >= 0.04f;
            if (shift) _trailRecordAccum = 0f;

            for (int i = 7; i < _activeFireflyCount; i++)
            {
                float speed = 0.55f + (i % 5) * 0.14f;
                float a = _echoClock * speed + i * 0.77f;
                Vector3 p = _fireflySmoothedPos[i];
                p.x = Mathf.Clamp(p.x + Mathf.Cos(a) * dt * 0.38f, -2.75f, 2.75f);
                p.y = Mathf.Clamp(p.y + Mathf.Sin(a * 1.4f) * dt * 0.22f, 0.55f, 2.95f);
                p.z = Mathf.Clamp(p.z + Mathf.Sin(a * 0.8f) * dt * 0.32f, -2.75f, 1.45f);
                _fireflySmoothedPos[i] = p;
                if (shift) PushFireflyTrailPoint(i, p);
            }
        }

        private void PushFireflyTrailPoint(int idx, Vector3 newHead)
        {
            int rBase = idx * FireflyTrailPoints;
            for (int s = FireflyTrailPoints - 1; s > 0; s--)
            {
                _fireflyTrailRing[rBase + s] = _fireflyTrailRing[rBase + s - 1];
            }
            _fireflyTrailRing[rBase] = newHead;
        }

        private LimenGiantPose SampleCurrentGiantPose(out bool leftValid, out bool rightValid)
        {
            Vector3 headPos = hmdCamera != null ? hmdCamera.position : new Vector3(0f, 1.55f, -1.55f);
            Quaternion headRot = hmdCamera != null ? hmdCamera.rotation : Quaternion.identity;

            leftValid = false;
            rightValid = false;
            Vector3 leftPos = headPos + headRot * new Vector3(-0.24f, -0.28f, 0.28f);
            Quaternion leftRot = headRot;
            Vector3 rightPos = headPos + headRot * new Vector3(0.24f, -0.28f, 0.28f);
            Quaternion rightRot = headRot;

            Transform xrOrigin = (worldManager != null && worldManager.xrOrigin != null) ? worldManager.xrOrigin : null;

            XRInputDevice leftDev = XRInputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (leftDev.isValid && leftDev.TryGetFeatureValue(XRCommonUsages.devicePosition, out Vector3 lp))
            {
                leftPos = xrOrigin != null ? xrOrigin.TransformPoint(lp) : lp;
                if (leftDev.TryGetFeatureValue(XRCommonUsages.deviceRotation, out Quaternion lr))
                    leftRot = xrOrigin != null ? xrOrigin.rotation * lr : lr;
                leftValid = true;
            }

            XRInputDevice rightDev = XRInputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightDev.isValid && rightDev.TryGetFeatureValue(XRCommonUsages.devicePosition, out Vector3 rp))
            {
                rightPos = xrOrigin != null ? xrOrigin.TransformPoint(rp) : rp;
                if (rightDev.TryGetFeatureValue(XRCommonUsages.deviceRotation, out Quaternion rr))
                    rightRot = xrOrigin != null ? xrOrigin.rotation * rr : rr;
                rightValid = true;
            }

            return new LimenGiantPose
            {
                Head = new LimenSinglePose { Position = headPos, Rotation = headRot },
                LeftHand = new LimenSinglePose { Position = leftPos, Rotation = leftRot },
                RightHand = new LimenSinglePose { Position = rightPos, Rotation = rightRot }
            };
        }
    }
}
