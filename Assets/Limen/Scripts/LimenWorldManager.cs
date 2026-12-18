using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using XRInputDevice = UnityEngine.XR.InputDevice;
using XRInputDevices = UnityEngine.XR.InputDevices;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace Limen
{
    /// <summary>
    /// Core gameplay manager for LIMEN v2.0:
    ///   - Persistent Attic Hub (keepsakes, run counter, local stats, miniature chapter select)
    ///   - 3 Doors (Colossus City, Still Sea, The Backside) + Dynamic Stats Sticky Note
    ///   - 6 Keepsake Cross-Vignettes (LimenKeepsakeMatrix)
    ///   - Reactive 3-Stem Procedural Score (ProceduralAudioSynth)
    ///   - Attic 4-Wall Fold-Out Finale + "It Was Your Hand" 3-Scale Mirror (LimenThreeScaleHand)
    /// </summary>
    public class LimenWorldManager : MonoBehaviour
    {
        [Header("Core References")]
        public LimenPortalController portalController;
        public ProceduralAudioSynth audioSynth;
        public LimenKeepsakeMatrix keepsakeMatrix;
        public LimenThreeScaleHand threeScaleHand;
        public LimenKeepsakePlaque keepsakePlaque;
        public LimenFinaleChoreographer finaleChoreographer;
        public LimenEchoAndFourthDoor echoAndFourthDoor;
        public Transform xrOrigin;
        public Transform hmdCamera;

        [Header("Attic Hub & Finale")]
        public Transform wallNorthPivot;
        public Transform wallSouthPivot;
        public Transform wallEastPivot;
        public Transform wallWestPivot;
        public Transform atticRoofRoot;
        public GameObject atticSunbeamRoot;
        public Transform dustMotesTransform;
        public GameObject giantBookshelfRoot;
        public Transform giantTwilightDustTransform;
        public Transform giantLampSwayShadow;
        public Transform finaleCreatorHand;
        public Vector3 creatorHandIndexTipLocal = new Vector3(-6.18f, -24.22f, -4.36f);
        public Vector3 lampSwitchContactLocalPos = new Vector3(9.38f, 17.25f, 15.63f);
        public GameObject giantLampLightCone;
        public GameObject giantLampLightPool;
        public GameObject finaleTitleCard;
        public Material finaleTitleCardMaterial;
        public GameObject[] shelfRelicVisuals;    // [0]=TowerLamp, [1]=MirrorShard, [2]=MagentaCube
        public GameObject customVisitorKeepsake;

        [Header("Carried Keepsake & Miniature Chapter Select")]
        public Transform carriedKeepsakeAnchor;
        public MeshFilter carriedKeepsakeFilter;
        public MeshRenderer carriedKeepsakeRenderer;
        public Mesh[] keepsakeMeshes;             // [0]=TowerLamp, [1]=MirrorShard, [2]=MagentaCube
        public Material[] keepsakeMaterials;      // [0]=TowerLamp, [1]=MirrorShard, [2]=MagentaCube
        public Transform[] doorChapterTransforms; // [0]=Door1, [1]=Door2, [2]=Door3
        public Renderer[] doorTrimRenderers;      // [0]=Door1, [1]=Door2, [2]=Door3

        [Header("World 1 · Colossus City")]
        public Transform miniHeroTower;
        public Renderer miniHeroTowerRenderer;
        public Transform colossusHeroTower;
        public Material heroTowerWindowMaterial;
        public Transform colossusSkyHand;
        public GameObject cityScaleTetherBeam;
        public Transform[] cityDebrisChunks;
        public GameObject cityRelicPickup;
        public GameObject cityHintBeam;
        public GameObject cityHintGlyph;

        [Header("World 2 · Still Sea")]
        public Material waterMirrorMaterial;
        public Renderer seaMirroredStarfieldRenderer;
        public Renderer[] steppingStoneRenderers;
        public Transform stillnessProgressRing;
        public GameObject seaRelicPickup;
        public GameObject seaHintBeam;
        public GameObject seaHintGlyph;

        [Header("World 3 · The Backside")]
        public Transform magentaAccentCube;
        public Renderer magentaCubeRenderer;
        public Transform shaderSlotTarget;
        public Renderer shaderSlotPedestalRenderer;
        public Material compiledTriToneMaterial;
        public Transform[] stickyNoteMonoliths;
        public MeshRenderer dynamicStatNoteRenderer;
        public GameObject backsideRelicPickup;
        public GameObject backsideHintBeam;
        public GameObject backsideHintGlyph;

        // Public gameplay state
        public bool CitySolved { get; private set; }
        public bool SeaSolved { get; private set; }
        public bool BacksideSolved { get; private set; }
        public bool FinaleTriggered { get; private set; }
        public float SeaCalmFactor { get; private set; }
        public bool ExternalRigOverride { get; set; }
        public LimenKeepsakeId EquippedKeepsake { get; private set; } = LimenKeepsakeId.None;
        public LimenSaveState SaveState => _saveData;

        private bool _cityAnimating;
        private bool _backsideAnimating;
        private bool _finaleAnimating;
        private float _worldIdleTime;
        private float _stillnessSeconds;
        private bool _seaHorizonMotifPlayed;
        private float _seaPostSolveStillSec;
        private float _stillStatPersistAccum;
        private float _currentHeadSpeed;
        private Vector3 _lastHmdPos;
        private Quaternion _lastHmdRot;
        private bool _hmdTrackedOnce;
        private bool _triggerWasPressed;
        private int _hoveredChapterIdx = -1;
        private int _hoveredShelfRelicIdx = -1;
        private float _miniTowerPreLift;
        private bool _miniTowerGazed;
        private Renderer[] _shelfRelicRenderers;
        private float[] _shelfRelicBaseEmissions;

        // Cached initial poses for clean reset & soak loops
        private Vector3 _miniTowerStartLocalPos;
        private Vector3 _colossusTowerStartLocalPos;
        private Vector3 _skyHandStartLocalPos;
        private Vector3 _finaleHandStartLocalPos;
        private Quaternion _finaleHandStartLocalRot;
        private Vector3 _magentaCubeStartLocalPos;
        private Vector3 _roofStartLocalPos;
        private Quaternion _lampConeBaseRot;
        private Quaternion _wallNorthBaseRot;
        private Quaternion _wallSouthBaseRot;
        private Quaternion _wallEastBaseRot;
        private Quaternion _wallWestBaseRot;
        private Material _pedestalOriginalMaterial;
        private MaterialPropertyBlock _mpb;

        private LimenSaveState _saveData = LimenSaveStore.CreateFresh();
        private Texture2D _dynamicNoteRuntimeTex;
        private bool _baseInitialized;

        private static readonly int CalmFactorProp = Shader.PropertyToID("_CalmFactor");
        private static readonly int EmissionStrengthProp = Shader.PropertyToID("_EmissionStrength");
        private static readonly int LitProgressProp = Shader.PropertyToID("_LitProgress");
        private static readonly int TitleAlphaProp = Shader.PropertyToID("_Alpha");
        private static readonly int MainTexProp = Shader.PropertyToID("_MainTex");
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int AtticFinaleFadeProp = Shader.PropertyToID("_LimenAtticFinaleFade");

        private void Awake()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (_baseInitialized) return;
            _baseInitialized = true;

            _mpb = new MaterialPropertyBlock();
            if (miniHeroTower != null) _miniTowerStartLocalPos = miniHeroTower.localPosition;
            if (colossusHeroTower != null) _colossusTowerStartLocalPos = colossusHeroTower.localPosition;
            if (colossusSkyHand != null) _skyHandStartLocalPos = colossusSkyHand.localPosition;
            if (finaleCreatorHand != null)
            {
                _finaleHandStartLocalPos = finaleCreatorHand.localPosition;
                _finaleHandStartLocalRot = finaleCreatorHand.localRotation;
            }
            if (magentaAccentCube != null) _magentaCubeStartLocalPos = magentaAccentCube.localPosition;
            if (atticRoofRoot != null) _roofStartLocalPos = atticRoofRoot.localPosition;
            if (giantLampLightCone != null) _lampConeBaseRot = giantLampLightCone.transform.localRotation;
            if (wallNorthPivot != null) _wallNorthBaseRot = wallNorthPivot.localRotation;
            if (wallSouthPivot != null) _wallSouthBaseRot = wallSouthPivot.localRotation;
            if (wallEastPivot != null) _wallEastBaseRot = wallEastPivot.localRotation;
            if (wallWestPivot != null) _wallWestBaseRot = wallWestPivot.localRotation;
            if (shaderSlotPedestalRenderer != null) _pedestalOriginalMaterial = shaderSlotPedestalRenderer.sharedMaterial;

            CacheShelfRelicRenderers();
            LoadPersistence();

            // Attic remembers collected keepsakes across launches!
            CitySolved = _saveData.keepsakeTowerLamp;
            SeaSolved = _saveData.keepsakeMirrorShard;
            BacksideSolved = _saveData.keepsakeMagentaCube;
            EquippedKeepsake = (LimenKeepsakeId)_saveData.equippedKeepsake;
            if (EquippedKeepsake != LimenKeepsakeId.None && !_saveData.HasKeepsake(EquippedKeepsake))
            {
                EquippedKeepsake = LimenKeepsakeId.None;
            }

            Shader.SetGlobalFloat(AtticFinaleFadeProp, 0f);
            RefreshShelfVisuals();
            RefreshCarriedKeepsakeVisual();
            RefreshDynamicStatStickyNote();
            if (keepsakePlaque != null) keepsakePlaque.ApplyCompletedMask(_saveData.completedVignettesMask);
            if (finaleChoreographer != null) finaleChoreographer.ResetVisualsToTwilightDefault();
            ResetHints();

            if (giantBookshelfRoot != null) giantBookshelfRoot.SetActive(false);
            if (finaleTitleCard != null) finaleTitleCard.SetActive(false);
            if (cityScaleTetherBeam != null) cityScaleTetherBeam.SetActive(false);
            if (keepsakeMatrix != null) keepsakeMatrix.DeactivateAllVignettes();
            if (echoAndFourthDoor != null) echoAndFourthDoor.ResetToInitialClosedState();
            if (threeScaleHand != null) threeScaleHand.SetThreeScaleActive(false);

            // Restore solved visual state across all 3 worlds (fixes saved SeaSolved losing Star Mirror!)
            RestoreSolvedWorldVisualsFromState();
        }

        private void CacheShelfRelicRenderers()
        {
            if (shelfRelicVisuals == null) return;
            _shelfRelicRenderers = new Renderer[shelfRelicVisuals.Length];
            _shelfRelicBaseEmissions = new float[shelfRelicVisuals.Length];
            for (int i = 0; i < shelfRelicVisuals.Length; i++)
            {
                if (shelfRelicVisuals[i] == null) continue;
                Renderer r = shelfRelicVisuals[i].GetComponent<Renderer>();
                _shelfRelicRenderers[i] = r;
                if (r != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty(EmissionStrengthProp))
                {
                    _shelfRelicBaseEmissions[i] = r.sharedMaterial.GetFloat(EmissionStrengthProp);
                }
            }
        }

        /// <summary>Restores solved visual state for City, Still Sea (Star Mirror), and Backside without spawning transient VFX.</summary>
        public void RestoreSolvedWorldVisualsFromState()
        {
            if (CitySolved)
            {
                if (miniHeroTower != null)
                    miniHeroTower.localPosition = _miniTowerStartLocalPos + new Vector3(0f, 0.36f, 0f);
                if (colossusHeroTower != null)
                    colossusHeroTower.localPosition = _colossusTowerStartLocalPos + new Vector3(0f, 54f, 0f);
                if (colossusSkyHand != null)
                    colossusSkyHand.localPosition = _skyHandStartLocalPos + new Vector3(0f, 44f, 0f);
                if (heroTowerWindowMaterial != null)
                    heroTowerWindowMaterial.SetFloat(LitProgressProp, 1.0f);
                if (cityScaleTetherBeam != null) cityScaleTetherBeam.SetActive(false);
                if (cityDebrisChunks != null)
                {
                    for (int i = 0; i < cityDebrisChunks.Length; i++)
                    {
                        if (cityDebrisChunks[i] != null) cityDebrisChunks[i].gameObject.SetActive(false);
                    }
                }
            }
            else
            {
                ApplyCityFinalPose(0f);
                if (heroTowerWindowMaterial != null) heroTowerWindowMaterial.SetFloat(LitProgressProp, 0f);
            }

            SetWaterCalmVisuals(SeaSolved ? 1.0f : 0.0f);

            if (BacksideSolved)
            {
                if (magentaAccentCube != null && shaderSlotTarget != null)
                {
                    magentaAccentCube.position = shaderSlotTarget.position;
                    magentaAccentCube.localRotation = Quaternion.identity;
                }
                if (shaderSlotPedestalRenderer != null && compiledTriToneMaterial != null)
                    shaderSlotPedestalRenderer.sharedMaterial = compiledTriToneMaterial;
            }
            else
            {
                if (magentaAccentCube != null) magentaAccentCube.localPosition = _magentaCubeStartLocalPos;
                if (shaderSlotPedestalRenderer != null && _pedestalOriginalMaterial != null)
                    shaderSlotPedestalRenderer.sharedMaterial = _pedestalOriginalMaterial;
            }
        }

        /// <summary>Deterministic verification helper to test restoring persisted solved states without modifying disk saves.</summary>
        public void ApplyLoadedSaveStateForVerification(LimenSaveState state)
        {
            EnsureInitialized();
            _saveData = state ?? LimenSaveStore.CreateFresh();
            CitySolved = _saveData.keepsakeTowerLamp;
            SeaSolved = _saveData.keepsakeMirrorShard;
            BacksideSolved = _saveData.keepsakeMagentaCube;
            EquippedKeepsake = (LimenKeepsakeId)_saveData.equippedKeepsake;
            if (EquippedKeepsake != LimenKeepsakeId.None && !_saveData.HasKeepsake(EquippedKeepsake))
                EquippedKeepsake = LimenKeepsakeId.None;

            RefreshShelfVisuals();
            RefreshCarriedKeepsakeVisual();
            RestoreSolvedWorldVisualsFromState();
        }

        private void SetRendererEmission(Renderer r, float strength)
        {
            if (r == null) return;
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(_mpb);
            _mpb.SetFloat(EmissionStrengthProp, strength);
            r.SetPropertyBlock(_mpb);
        }

        private void Start()
        {
            EnsureInitialized();
            if (hmdCamera == null && Camera.main != null) hmdCamera = Camera.main.transform;
            if (threeScaleHand != null && threeScaleHand.hmdCamera == null) threeScaleHand.hmdCamera = hmdCamera;
            if (portalController != null) portalController.OnWorldChanged += HandleWorldChanged;
        }

        private void OnDestroy()
        {
            if (portalController != null) portalController.OnWorldChanged -= HandleWorldChanged;
            if (_dynamicNoteRuntimeTex != null)
            {
                Destroy(_dynamicNoteRuntimeTex);
                _dynamicNoteRuntimeTex = null;
            }
        }

        private void HandleWorldChanged(LimenWorldId prev, LimenWorldId next)
        {
            _worldIdleTime = 0f;
            _stillnessSeconds = 0f;
            ResetHints();

            if (next == LimenWorldId.Attic)
            {
                if (keepsakeMatrix != null) keepsakeMatrix.DeactivateAllVignettes();
                RefreshShelfVisuals();

                if (CitySolved && SeaSolved && BacksideSolved && !FinaleTriggered && !ExternalRigOverride)
                {
                    StartCoroutine(DelayedFinaleStart());
                }
            }
            else
            {
                // Entering a Door: if carrying a keepsake from ANOTHER door, trigger its Cross-Vignette!
                if (next == LimenWorldId.Backside)
                {
                    RefreshDynamicStatStickyNote();
                }

                LimenVignetteId crossVig = LimenSaveState.ResolveCrossVignette(next, EquippedKeepsake);
                if (crossVig != LimenVignetteId.None && keepsakeMatrix != null)
                {
                    TriggerCrossVignette(crossVig, instant: false);
                }
                else if (keepsakeMatrix != null)
                {
                    keepsakeMatrix.DeactivateAllVignettes();
                }
            }
        }

        private IEnumerator DelayedFinaleStart()
        {
            yield return new WaitForSeconds(1.8f);
            if (portalController != null && portalController.ActiveWorld == LimenWorldId.Attic && !FinaleTriggered)
            {
                TriggerAtticFinale(false);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateHeadSpeed(dt);
            AnimateAmbientProps(dt);
            UpdateCarriedKeepsakePose(dt);

            if (threeScaleHand != null && threeScaleHand.IsThreeScaleActive)
            {
                threeScaleHand.UpdateThreeScaleHands(dt, CitySolved);
            }

            if (!ExternalRigOverride)
            {
                UpdatePlayerLocomotion(dt);
                UpdateMiniatureChapterHover();
                UpdateShelfRelicHover();
                UpdateMiniTowerPreResponse(dt);
                UpdateInteractions();
                UpdateStillSeaRule(dt);
                UpdateLiveSkyHandMirror(dt);
            }

            if (audioSynth != null && portalController != null)
            {
                bool vigActive = keepsakeMatrix != null && keepsakeMatrix.ActiveVignette != LimenVignetteId.None;
                audioSynth.UpdateReactiveScore(
                    portalController.ActiveWorld,
                    _currentHeadSpeed,
                    CitySolved,
                    SeaSolved,
                    BacksideSolved,
                    FinaleTriggered,
                    vigActive,
                    dt);
            }

            UpdateThreeTierHints(dt);
        }

        private void UpdateHeadSpeed(float dt)
        {
            if (hmdCamera == null) return;
            if (!_hmdTrackedOnce)
            {
                _lastHmdPos = hmdCamera.position;
                _lastHmdRot = hmdCamera.rotation;
                _hmdTrackedOnce = true;
                _currentHeadSpeed = 0f;
                return;
            }

            float safeDt = Mathf.Max(dt, 0.0001f);
            float lin = Vector3.Distance(hmdCamera.position, _lastHmdPos) / safeDt;
            float ang = Quaternion.Angle(hmdCamera.rotation, _lastHmdRot) / safeDt;
            _currentHeadSpeed = lin + ang * 0.012f;

            // Track stillness for Still Sea rule + persistent local stats
            if (portalController != null && portalController.ActiveWorld == LimenWorldId.StillSea && lin < 0.04f && ang < 5.0f)
            {
                _saveData.totalStillSeaSeconds += dt;
                _stillStatPersistAccum += dt;
                if (_stillStatPersistAccum >= 5.0f)
                {
                    _stillStatPersistAccum = 0f;
                    SavePersistence();
                }
            }

            _lastHmdPos = hmdCamera.position;
            _lastHmdRot = hmdCamera.rotation;
        }

        private void AnimateAmbientProps(float dt)
        {
            float t = Time.time;
            bool starlightOwnsDust = finaleChoreographer != null &&
                (finaleChoreographer.Timeline.Phase == LimenFinaleBeatPhase.StarlightAscent ||
                 finaleChoreographer.Timeline.Phase == LimenFinaleBeatPhase.Complete);

            if (!starlightOwnsDust && dustMotesTransform != null && dustMotesTransform.gameObject.activeInHierarchy)
            {
                dustMotesTransform.localPosition = new Vector3(
                    Mathf.Sin(t * 0.27f) * 0.09f,
                    Mathf.Sin(t * 0.41f) * 0.06f,
                    Mathf.Cos(t * 0.23f) * 0.08f);
            }

            // Giant-scale twilight sky life: drifting colossal dust motes & subtle desk lamp breeze sway
            if (giantBookshelfRoot != null && giantBookshelfRoot.activeInHierarchy)
            {
                if (!starlightOwnsDust && giantTwilightDustTransform != null)
                {
                    giantTwilightDustTransform.localPosition = new Vector3(
                        Mathf.Sin(t * 0.14f) * 1.15f,
                        Mathf.Sin(t * 0.21f) * 0.65f,
                        Mathf.Cos(t * 0.11f) * 0.85f);
                }

                float sway = Mathf.Sin(t * 0.52f) * 1.6f;
                if (giantLampLightCone != null && giantLampLightCone.activeSelf)
                {
                    giantLampLightCone.transform.localRotation = _lampConeBaseRot * Quaternion.Euler(0f, 0f, sway);
                }
                if (giantLampSwayShadow != null && giantLampSwayShadow.gameObject.activeSelf && (threeScaleHand == null || !threeScaleHand.IsThreeScaleActive))
                {
                    Vector3 sp = giantLampSwayShadow.localPosition;
                    sp.x = 0.6f + Mathf.Sin(t * 0.52f) * 0.55f;
                    giantLampSwayShadow.localPosition = sp;
                }
            }

            RotateFloat(cityRelicPickup, t, 0f);
            RotateFloat(seaRelicPickup, t, 1.3f);
            RotateFloat(backsideRelicPickup, t, 2.7f);

            if (stickyNoteMonoliths != null)
            {
                for (int i = 0; i < stickyNoteMonoliths.Length; i++)
                {
                    Transform note = stickyNoteMonoliths[i];
                    if (note == null) continue;
                    Vector3 p = note.localPosition;
                    p.y = 1.65f + (i % 2) * 0.38f + Mathf.Sin(t * 0.85f + i * 1.9f) * 0.06f;
                    note.localPosition = p;
                }
            }

            if (magentaAccentCube != null && !BacksideSolved && !_backsideAnimating)
            {
                magentaAccentCube.Rotate(Vector3.up, 22f * dt, Space.Self);
            }
        }

        private static void RotateFloat(GameObject obj, float t, float phase)
        {
            if (obj == null || !obj.activeInHierarchy) return;
            obj.transform.Rotate(Vector3.up, 32f * Time.deltaTime, Space.World);
            Vector3 p = obj.transform.localPosition;
            p.y += Mathf.Sin(t * 2.1f + phase) * 0.00035f;
            obj.transform.localPosition = p;
        }

        private void UpdateCarriedKeepsakePose(float dt)
        {
            if (carriedKeepsakeAnchor == null || !carriedKeepsakeAnchor.gameObject.activeSelf || hmdCamera == null) return;

            Vector3 targetPos;
            XRInputDevice rightHand = XRInputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightHand.isValid && rightHand.TryGetFeatureValue(XRCommonUsages.devicePosition, out Vector3 handLocal) && xrOrigin != null)
            {
                targetPos = xrOrigin.TransformPoint(handLocal) + Vector3.up * 0.09f;
            }
            else
            {
                targetPos = hmdCamera.position + hmdCamera.forward * 0.52f + hmdCamera.right * 0.24f - Vector3.up * 0.16f;
            }

            carriedKeepsakeAnchor.position = Vector3.Lerp(carriedKeepsakeAnchor.position, targetPos, Mathf.Clamp01(dt * 10f));
            carriedKeepsakeAnchor.Rotate(Vector3.up, 42f * dt, Space.World);
        }

        private void UpdateLiveSkyHandMirror(float dt)
        {
            if (portalController == null || portalController.ActiveWorld != LimenWorldId.ColossusCity) return;
            if (_cityAnimating || colossusSkyHand == null) return;

            XRInputDevice rightHand = XRInputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightHand.isValid && rightHand.TryGetFeatureValue(XRCommonUsages.devicePosition, out Vector3 handPos))
            {
                float baseY = _skyHandStartLocalPos.y + (CitySolved ? 44f : 0f);
                float mirroredOffset = Mathf.Clamp((handPos.y - 1.05f) * 8.5f, -3.5f, 3.5f);
                Vector3 cur = colossusSkyHand.localPosition;
                cur.y = Mathf.Lerp(cur.y, baseY + mirroredOffset, Mathf.Clamp01(dt * 4.5f));
                colossusSkyHand.localPosition = cur;
            }
        }

        // =========================================================================
        // KEEPSAKE EQUIP, CROSS-VIGNETTES & MINIATURE CHAPTER SELECT
        // =========================================================================
        public void EquipKeepsake(LimenKeepsakeId id, bool playAudio = true)
        {
            EnsureInitialized();
            if (id != LimenKeepsakeId.None && !_saveData.HasKeepsake(id))
            {
                _saveData.GrantKeepsake(id);
            }

            EquippedKeepsake = id;
            _saveData.equippedKeepsake = (int)id;
            SavePersistence();
            RefreshCarriedKeepsakeVisual();

            if (playAudio && audioSynth != null && hmdCamera != null)
            {
                audioSynth.PlayKeepsakeEquip(hmdCamera.position);
            }

            LimenProbeAndFakeRig.Emit("KEEPSAKE_EQUIPPED", $"\"keepsake\":\"{id}\"");
        }

        public void TriggerCrossVignette(LimenVignetteId vignette, bool instant = false)
        {
            EnsureInitialized();
            if (keepsakeMatrix == null || vignette == LimenVignetteId.None) return;

            // Ensure prerequisites visually align (e.g., lifted hero tower for City vignettes, calm mirror for Sea)
            if (vignette == LimenVignetteId.CityWithMirrorShard || vignette == LimenVignetteId.CityWithMagentaCube)
            {
                if (!CitySolved) ApplyCityFinalPose(1.0f);
            }
            else if (vignette == LimenVignetteId.SeaWithTowerLamp || vignette == LimenVignetteId.SeaWithMagentaCube)
            {
                SetWaterCalmVisuals(1.0f);
            }

            keepsakeMatrix.ActivateVignette(vignette, instant, OnCrossVignetteCompleted);
            if (!instant && audioSynth != null && hmdCamera != null)
            {
                audioSynth.PlayVignetteMotif(vignette, hmdCamera.position);
            }
        }

        private void OnCrossVignetteCompleted(LimenVignetteId vignette)
        {
            bool newlyDiscovered = _saveData.MarkVignetteCompleted(vignette);
            SavePersistence();
            if (keepsakePlaque != null)
            {
                int idx = (int)vignette - 1;
                keepsakePlaque.ApplyCompletedMask(_saveData.completedVignettesMask, newlyDiscovered ? idx : -1, playChime: newlyDiscovered);
            }
            RefreshDynamicStatStickyNote();
        }

        public void SetPlaquePreviewMask(int mask)
        {
            EnsureInitialized();
            if (keepsakePlaque != null)
            {
                keepsakePlaque.ApplyCompletedMask(mask & 0x3F);
            }
        }

        public void SetShelfRelicsPreview(bool showAll)
        {
            EnsureInitialized();
            if (shelfRelicVisuals == null) return;
            for (int i = 0; i < shelfRelicVisuals.Length; i++)
            {
                if (shelfRelicVisuals[i] != null) shelfRelicVisuals[i].SetActive(showAll);
            }
        }

        private void RefreshCarriedKeepsakeVisual()
        {
            if (carriedKeepsakeAnchor == null) return;
            bool show = EquippedKeepsake != LimenKeepsakeId.None;
            carriedKeepsakeAnchor.gameObject.SetActive(show);
            if (!show) return;

            int idx = (int)EquippedKeepsake - 1;
            if (carriedKeepsakeFilter != null && keepsakeMeshes != null && idx >= 0 && idx < keepsakeMeshes.Length && keepsakeMeshes[idx] != null)
            {
                carriedKeepsakeFilter.sharedMesh = keepsakeMeshes[idx];
            }
            if (carriedKeepsakeRenderer != null && keepsakeMaterials != null && idx >= 0 && idx < keepsakeMaterials.Length && keepsakeMaterials[idx] != null)
            {
                carriedKeepsakeRenderer.sharedMaterial = keepsakeMaterials[idx];
            }
        }

        private void UpdateMiniatureChapterHover()
        {
            _hoveredChapterIdx = -1;
            bool canSelect = (FinaleTriggered || _saveData.finaleCompleted) &&
                             portalController != null &&
                             portalController.ActiveWorld == LimenWorldId.Attic &&
                             hmdCamera != null &&
                             doorChapterTransforms != null;

            if (!canSelect)
            {
                ResetDoorTrimHighlights();
                return;
            }

            float bestDot = 0.86f;
            for (int i = 0; i < doorChapterTransforms.Length; i++)
            {
                Transform dt = doorChapterTransforms[i];
                if (dt == null) continue;
                Vector3 toDoor = (dt.position + Vector3.up * 0.9f - hmdCamera.position).normalized;
                float d = Vector3.Dot(hmdCamera.forward, toDoor);
                if (d > bestDot)
                {
                    bestDot = d;
                    _hoveredChapterIdx = i;
                }
            }

            if (doorTrimRenderers != null)
            {
                for (int i = 0; i < doorTrimRenderers.Length; i++)
                {
                    float glow = (i == _hoveredChapterIdx) ? 0.92f : 0.28f;
                    SetRendererEmission(doorTrimRenderers[i], glow);
                }
            }
        }

        private void ResetDoorTrimHighlights()
        {
            if (doorTrimRenderers == null) return;
            for (int i = 0; i < doorTrimRenderers.Length; i++)
            {
                SetRendererEmission(doorTrimRenderers[i], i == 0 ? 0.45f : 0.08f);
            }
        }

        public void JumpToChapterFromMiniature(LimenWorldId targetWorld)
        {
            if (targetWorld == LimenWorldId.Attic || portalController == null) return;

            // Fold Attic walls smoothly back upright before stepping into the selected chapter
            FinaleTriggered = false;
            if (threeScaleHand != null) threeScaleHand.SetThreeScaleActive(false);
            if (finaleChoreographer != null) finaleChoreographer.ResetVisualsToTwilightDefault();
            ApplyAtticFoldAngle(0f, 0f);
            Shader.SetGlobalFloat(AtticFinaleFadeProp, 0f);
            if (atticRoofRoot != null) atticRoofRoot.gameObject.SetActive(true);
            if (atticSunbeamRoot != null) atticSunbeamRoot.SetActive(true);
            if (dustMotesTransform != null) dustMotesTransform.gameObject.SetActive(true);
            if (giantBookshelfRoot != null) giantBookshelfRoot.SetActive(false);
            if (finaleTitleCard != null) finaleTitleCard.SetActive(false);

            RefreshShelfVisuals();
            RefreshCarriedKeepsakeVisual();
            RestoreSolvedWorldVisualsFromState();

            LimenProbeAndFakeRig.Emit("MINIATURE_CHAPTER_SELECTED",
                $"\"world\":\"{targetWorld}\",\"keepsake\":\"{EquippedKeepsake}\"");

            portalController.SetActiveWorld(targetWorld, playSfx: true);
        }

        private void UpdatePlayerLocomotion(float dt)
        {
            if (xrOrigin == null || hmdCamera == null) return;

            Vector2 move = Vector2.zero;
            XRInputDevice leftHand = XRInputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (leftHand.isValid && leftHand.TryGetFeatureValue(XRCommonUsages.primary2DAxis, out Vector2 stick))
            {
                if (stick.sqrMagnitude > 0.04f) move += stick;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move.x -= 1f;

                // Keyboard keepsake quick-equip & stow (New Input System)
                if (kb.digit0Key.wasPressedThisFrame) EquipKeepsake(LimenKeepsakeId.None);
                else if (kb.digit1Key.wasPressedThisFrame && CitySolved) EquipKeepsake(LimenKeepsakeId.TowerLamp);
                else if (kb.digit2Key.wasPressedThisFrame && SeaSolved) EquipKeepsake(LimenKeepsakeId.MirrorShard);
                else if (kb.digit3Key.wasPressedThisFrame && BacksideSolved) EquipKeepsake(LimenKeepsakeId.MagentaCube);
            }

            if (move.sqrMagnitude > 0.001f)
            {
                Vector3 fwd = hmdCamera.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                fwd.Normalize();
                Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized;
                Vector3 delta = (fwd * move.y + right * move.x).normalized * (2.1f * dt);
                xrOrigin.position += delta;
            }
        }

        private void UpdateInteractions()
        {
            bool pressed = IsActionTriggeredThisFrame();
            if (!pressed || hmdCamera == null || portalController == null) return;

            LimenWorldId world = portalController.ActiveWorld;
            if (world == LimenWorldId.ColossusCity && !CitySolved && !_cityAnimating)
            {
                if (miniHeroTower == null || Vector3.Distance(hmdCamera.position, miniHeroTower.position) < 3.4f)
                {
                    TriggerTowerPull(false);
                }
            }
            else if (world == LimenWorldId.Backside && !BacksideSolved && !_backsideAnimating)
            {
                if (magentaAccentCube == null || Vector3.Distance(hmdCamera.position, magentaAccentCube.position) < 3.6f)
                {
                    TriggerBacksideSlot(false);
                }
            }
            else if (world == LimenWorldId.Attic)
            {
                // 1. Miniature Chapter Select when gazing at a tiny door post-finale
                if (_hoveredChapterIdx >= 0 && _hoveredChapterIdx < 3 && (FinaleTriggered || _saveData.finaleCompleted))
                {
                    JumpToChapterFromMiniature((LimenWorldId)(_hoveredChapterIdx + 1));
                    return;
                }

                // 2. Equipping a collected keepsake directly from the Attic Relic Shelf
                if (TryEquipNearbyShelfKeepsake())
                {
                    return;
                }

                // 3. Triggering Finale when all 3 keepsakes are collected
                if (CitySolved && SeaSolved && BacksideSolved && !FinaleTriggered)
                {
                    TriggerAtticFinale(false);
                }
                else
                {
                    PlaceVisitorKeepsake();
                }
            }
        }

        private int FindBestShelfRelicIndex()
        {
            if (shelfRelicVisuals == null || hmdCamera == null) return -1;
            const float maxDist = 1.65f;
            float bestScore = float.NegativeInfinity;
            int bestGazeIdx = -1;
            float closestDist = maxDist;
            int closestIdx = -1;

            for (int i = 0; i < shelfRelicVisuals.Length; i++)
            {
                GameObject go = shelfRelicVisuals[i];
                if (go == null || !go.activeInHierarchy) continue;
                Vector3 relicCenter = go.transform.position + Vector3.up * 0.10f;
                Vector3 toRelic = relicCenter - hmdCamera.position;
                float d = toRelic.magnitude;
                if (d >= maxDist) continue;

                if (d < closestDist)
                {
                    closestDist = d;
                    closestIdx = i;
                }

                float gazeDot = Vector3.Dot(hmdCamera.forward, toRelic / Mathf.Max(d, 0.001f));
                if (gazeDot > 0.65f)
                {
                    float score = gazeDot * 1.45f - d * 0.35f;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestGazeIdx = i;
                    }
                }
            }

            return bestGazeIdx >= 0 ? bestGazeIdx : closestIdx;
        }

        private void UpdateShelfRelicHover()
        {
            int nextHover = -1;
            if (!FinaleTriggered && portalController != null && portalController.ActiveWorld == LimenWorldId.Attic &&
                shelfRelicVisuals != null && hmdCamera != null)
            {
                // Highlight only when actively gazing near a relic within reach
                const float maxDist = 1.65f;
                float bestScore = float.NegativeInfinity;
                for (int i = 0; i < shelfRelicVisuals.Length; i++)
                {
                    GameObject go = shelfRelicVisuals[i];
                    if (go == null || !go.activeInHierarchy) continue;
                    Vector3 toRelic = (go.transform.position + Vector3.up * 0.10f) - hmdCamera.position;
                    float d = toRelic.magnitude;
                    if (d >= maxDist) continue;
                    float gazeDot = Vector3.Dot(hmdCamera.forward, toRelic / Mathf.Max(d, 0.001f));
                    if (gazeDot > 0.72f)
                    {
                        float score = gazeDot * 1.45f - d * 0.35f;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            nextHover = i;
                        }
                    }
                }
            }

            if (nextHover == _hoveredShelfRelicIdx) return;
            _hoveredShelfRelicIdx = nextHover;

            if (_shelfRelicRenderers == null || _shelfRelicBaseEmissions == null) return;
            for (int i = 0; i < _shelfRelicRenderers.Length; i++)
            {
                Renderer r = _shelfRelicRenderers[i];
                if (r == null) continue;
                float baseEm = i < _shelfRelicBaseEmissions.Length ? _shelfRelicBaseEmissions[i] : 0.22f;
                SetRendererEmission(r, (i == _hoveredShelfRelicIdx) ? (baseEm + 0.16f) : baseEm);
            }
        }

        private void UpdateMiniTowerPreResponse(float dt)
        {
            if (miniHeroTower == null || hmdCamera == null || portalController == null)
            {
                _miniTowerGazed = false;
                return;
            }
            bool eligible = portalController.ActiveWorld == LimenWorldId.ColossusCity && !CitySolved && !_cityAnimating;
            if (!eligible)
            {
                _miniTowerPreLift = 0f;
                _miniTowerGazed = false;
                return;
            }

            Vector3 toTower = (miniHeroTower.position + Vector3.up * 0.14f) - hmdCamera.position;
            float dist = toTower.magnitude;
            _miniTowerGazed = dist < 3.4f && Vector3.Dot(hmdCamera.forward, toTower / Mathf.Max(dist, 0.001f)) > 0.78f;

            float targetLift = _miniTowerGazed ? 0.008f : 0.0f; // Subtle 8mm tactile pre-response lift on gaze
            _miniTowerPreLift = Mathf.Lerp(_miniTowerPreLift, targetLift, Mathf.Clamp01(dt * 8.0f));
            miniHeroTower.localPosition = _miniTowerStartLocalPos + new Vector3(0f, _miniTowerPreLift, 0f);
        }

        private bool TryEquipNearbyShelfKeepsake()
        {
            int bestIdx = FindBestShelfRelicIndex();
            if (bestIdx >= 0)
            {
                LimenKeepsakeId target = (LimenKeepsakeId)(bestIdx + 1);
                EquipKeepsake(EquippedKeepsake == target ? LimenKeepsakeId.None : target, playAudio: true);
                return true;
            }
            return false;
        }

        private bool IsActionTriggeredThisFrame()
        {
            bool down = false;

            XRInputDevice rightHand = XRInputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightHand.isValid)
            {
                if (rightHand.TryGetFeatureValue(XRCommonUsages.triggerButton, out bool trig) && trig) down = true;
                if (rightHand.TryGetFeatureValue(XRCommonUsages.gripButton, out bool grip) && grip) down = true;
            }
            XRInputDevice leftHand = XRInputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            if (leftHand.isValid)
            {
                if (leftHand.TryGetFeatureValue(XRCommonUsages.triggerButton, out bool trig) && trig) down = true;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.isPressed || kb.eKey.isPressed))
            {
                down = true;
            }

            bool risingEdge = down && !_triggerWasPressed;
            _triggerWasPressed = down;
            return risingEdge;
        }

        private void UpdateStillSeaRule(float dt)
        {
            if (portalController == null || portalController.ActiveWorld != LimenWorldId.StillSea || hmdCamera == null)
            {
                _seaHorizonMotifPlayed = false;
                _seaPostSolveStillSec = 0f;
                return;
            }

            if (SeaSolved)
            {
                // Subtle cross-portfolio offline pentatonic echo motif (C4-D4-E4-G4-A4-C5) when pausing peacefully by the horizon starlight
                if (!_seaHorizonMotifPlayed && _currentHeadSpeed < 0.08f)
                {
                    _seaPostSolveStillSec += dt;
                    if (_seaPostSolveStillSec >= 3.5f)
                    {
                        _seaHorizonMotifPlayed = true;
                        if (audioSynth != null)
                        {
                            audioSynth.PlaySeaHorizonPentatonicMotif(hmdCamera.position + hmdCamera.forward * 6.0f);
                        }
                        LimenProbeAndFakeRig.Emit("SEA_HORIZON_PENTATONIC_ECHO", "\"notes\":\"C4-D4-E4-G4-A4-C5\"");
                    }
                }
                return;
            }

            if (_currentHeadSpeed < 0.10f)
            {
                _stillnessSeconds = Mathf.Min(8.0f, _stillnessSeconds + dt);
                if (!_seaHorizonMotifPlayed && _stillnessSeconds >= 5.2f)
                {
                    _seaHorizonMotifPlayed = true;
                    if (audioSynth != null)
                    {
                        audioSynth.PlaySeaHorizonPentatonicMotif(hmdCamera.position + hmdCamera.forward * 6.0f);
                    }
                    LimenProbeAndFakeRig.Emit("SEA_HORIZON_PENTATONIC_ECHO", "\"notes\":\"C4-D4-E4-G4-A4-C5\"");
                }
            }
            else
            {
                _stillnessSeconds = Mathf.Max(0f, _stillnessSeconds - dt * 1.4f);
            }

            float calm = Mathf.Clamp01(_stillnessSeconds / 8.0f);
            SetWaterCalmVisuals(calm);

            if (_stillnessSeconds >= 8.0f && !SeaSolved)
            {
                CompleteStillSea(playAudio: true);
            }
        }

        private void UpdateThreeTierHints(float dt)
        {
            if (portalController == null) return;
            LimenWorldId w = portalController.ActiveWorld;

            bool needsHint =
                (w == LimenWorldId.ColossusCity && !CitySolved && !_cityAnimating) ||
                (w == LimenWorldId.StillSea && !SeaSolved) ||
                (w == LimenWorldId.Backside && !BacksideSolved && !_backsideAnimating);

            if (!needsHint)
            {
                _worldIdleTime = 0f;
                ResetHints();
                return;
            }

            _worldIdleTime += dt;
            bool tier1 = _worldIdleTime >= 15.0f;
            bool tier2 = _worldIdleTime >= 30.0f;
            bool tier3 = _worldIdleTime >= 45.0f;

            float pulse = tier1 ? (0.45f + 0.35f * Mathf.Sin(Time.time * 3.4f)) : 0.22f;

            if (w == LimenWorldId.ColossusCity)
            {
                float cityGlow = tier1 ? pulse : (_miniTowerGazed ? 0.58f : 0.22f);
                SetRendererEmission(miniHeroTowerRenderer, cityGlow);
                if (cityHintBeam != null) cityHintBeam.SetActive(tier2);
                if (cityHintGlyph != null) cityHintGlyph.SetActive(tier3);
            }
            else if (w == LimenWorldId.StillSea)
            {
                if (seaHintBeam != null) seaHintBeam.SetActive(tier2);
                if (seaHintGlyph != null) seaHintGlyph.SetActive(tier3);
            }
            else if (w == LimenWorldId.Backside)
            {
                SetRendererEmission(magentaCubeRenderer, pulse);
                if (backsideHintBeam != null) backsideHintBeam.SetActive(tier2);
                if (backsideHintGlyph != null) backsideHintGlyph.SetActive(tier3);
            }
        }

        private void ResetHints()
        {
            if (cityHintBeam != null) cityHintBeam.SetActive(false);
            if (cityHintGlyph != null) cityHintGlyph.SetActive(false);
            if (seaHintBeam != null) seaHintBeam.SetActive(false);
            if (seaHintGlyph != null) seaHintGlyph.SetActive(false);
            if (backsideHintBeam != null) backsideHintBeam.SetActive(false);
            if (backsideHintGlyph != null) backsideHintGlyph.SetActive(false);
        }

        // =========================================================================
        // CHAPTER 1: COLOSSUS CITY (Miniature Tower Pull -> 百米巨塔 ~160m + Sky-Hand)
        // =========================================================================
        public void TriggerTowerPull(bool instant = false)
        {
            EnsureInitialized();
            if (CitySolved && !instant) return;
            if (_cityAnimating) return;

            if (instant)
            {
                ApplyCityFinalPose(1.0f);
                CompleteColossusCity(emitEvent: false, playAudio: false);
                return;
            }

            StartCoroutine(ColossusTowerSetPieceRoutine());
        }

        private IEnumerator ColossusTowerSetPieceRoutine()
        {
            _cityAnimating = true;
            ResetHints();

            if (audioSynth != null)
            {
                audioSynth.PlayPentatonicAscent(miniHeroTower != null ? miniHeroTower.position : Vector3.zero);
                audioSynth.PlayTowerRiseSetPiece();
            }

            float t = 0f;
            if (cityScaleTetherBeam != null) cityScaleTetherBeam.SetActive(true);
            while (t < 0.65f)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / 0.65f);
                float ease = u * u * (3f - 2f * u);
                if (miniHeroTower != null)
                    miniHeroTower.localPosition = _miniTowerStartLocalPos + new Vector3(0f, -0.025f * ease, 0f);
                if (colossusSkyHand != null)
                    colossusSkyHand.localPosition = _skyHandStartLocalPos + new Vector3(0f, -10f * ease, 0f);
                yield return null;
            }

            float riseDur = 5.0f;
            t = 0f;
            int chimeCount = 0;

            while (t < riseDur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / riseDur);
                float eased = 1f - Mathf.Pow(1f - u, 3f);
                float overshoot = Mathf.Sin(Mathf.Clamp01((u - 0.68f) / 0.32f) * Mathf.PI) * 0.042f;
                float lift = Mathf.Clamp(eased + overshoot, 0f, 1.045f);

                ApplyCityFinalPose(lift);

                int targetChimes = Mathf.FloorToInt(u * 6.5f);
                while (chimeCount < targetChimes && chimeCount < 6)
                {
                    if (audioSynth != null && miniHeroTower != null)
                        audioSynth.PlayPentatonicAscent(miniHeroTower.position);
                    chimeCount++;
                }
                yield return null;
            }

            ApplyCityFinalPose(1.0f);
            yield return new WaitForSeconds(1.5f);

            CompleteColossusCity(emitEvent: true, playAudio: true);
            _cityAnimating = false;
        }

        private void ApplyCityFinalPose(float lift01)
        {
            if (miniHeroTower != null)
                miniHeroTower.localPosition = _miniTowerStartLocalPos + new Vector3(0f, 0.36f * lift01, 0f);
            if (colossusHeroTower != null)
                colossusHeroTower.localPosition = _colossusTowerStartLocalPos + new Vector3(0f, 54f * lift01, 0f);
            if (colossusSkyHand != null)
                colossusSkyHand.localPosition = _skyHandStartLocalPos + new Vector3(0f, -10f + 54f * lift01, 0f);
            if (heroTowerWindowMaterial != null)
                heroTowerWindowMaterial.SetFloat(LitProgressProp, Mathf.Clamp01(lift01 * 1.04f));
            if (cityScaleTetherBeam != null)
                cityScaleTetherBeam.SetActive(lift01 > 0.05f);

            if (cityDebrisChunks != null)
            {
                for (int i = 0; i < cityDebrisChunks.Length; i++)
                {
                    Transform d = cityDebrisChunks[i];
                    if (d == null) continue;
                    float stagger = Mathf.Clamp01((lift01 - i * 0.12f) / 0.65f);
                    d.gameObject.SetActive(stagger > 0.02f);
                    Vector3 basePos = new Vector3(8f + (i - 1.0f) * 14.0f, 18f + stagger * 36f, 108f + (i % 2) * 8f);
                    d.localPosition = basePos;
                    d.localRotation = Quaternion.Euler(stagger * 55f * (i + 1), stagger * 40f, stagger * 28f);
                }
            }
        }

        private void CompleteColossusCity(bool emitEvent, bool playAudio)
        {
            CitySolved = true;
            _saveData.keepsakeTowerLamp = true;
            _saveData.towersRaisedCount++;
            SavePersistence();
            if (cityRelicPickup != null) cityRelicPickup.SetActive(true);
            RefreshShelfVisuals();
            RefreshDynamicStatStickyNote();

            if (playAudio && audioSynth != null && cityRelicPickup != null)
                audioSynth.PlayPentatonicAscent(cityRelicPickup.transform.position);

            if (emitEvent)
                LimenProbeAndFakeRig.Emit("TOWER_PULLED", "\"heightMeters\":160,\"relic\":1,\"keepsake\":\"TowerLamp\"");
        }

        // =========================================================================
        // CHAPTER 2: STILL SEA (8s Stillness -> Obsidian Star-Mirror)
        // =========================================================================
        public void SetStillSeaCalm(float calm01, bool triggerSolved = false, bool playAudio = true)
        {
            EnsureInitialized();
            SetWaterCalmVisuals(calm01);
            if (triggerSolved && !SeaSolved)
            {
                CompleteStillSea(playAudio: playAudio);
            }
        }

        private void SetWaterCalmVisuals(float calm01)
        {
            SeaCalmFactor = Mathf.Clamp01(calm01);
            if (waterMirrorMaterial != null)
                waterMirrorMaterial.SetFloat(CalmFactorProp, SeaCalmFactor);

            // Final-second Star Mirror seal boosts reflected starfield brightness cleanly (+15%) without affecting upper sky
            if (seaMirroredStarfieldRenderer != null)
            {
                float seal = Mathf.SmoothStep(0.82f, 1.0f, SeaCalmFactor);
                Color starCol = LimenPalette.SeaStarTint;
                float boost = 1.0f + 0.15f * seal;
                Color boosted = new Color(
                    Mathf.Min(1.0f, starCol.r * boost),
                    Mathf.Min(1.0f, starCol.g * boost),
                    Mathf.Min(1.0f, starCol.b * boost),
                    starCol.a);
                if (_mpb == null) _mpb = new MaterialPropertyBlock();
                seaMirroredStarfieldRenderer.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorProp, boosted);
                seaMirroredStarfieldRenderer.SetPropertyBlock(_mpb);
            }

            if (stillnessProgressRing != null)
            {
                float s = Mathf.Lerp(0.35f, 1.0f, SeaCalmFactor);
                stillnessProgressRing.localScale = new Vector3(s, 1f, s);
            }

            if (steppingStoneRenderers != null)
            {
                for (int i = 0; i < steppingStoneRenderers.Length; i++)
                {
                    Renderer r = steppingStoneRenderers[i];
                    if (r == null) continue;
                    float threshold = (float)i / Mathf.Max(1, steppingStoneRenderers.Length);
                    float glow = Mathf.Clamp01((SeaCalmFactor - threshold * 0.72f) * 3.2f) * 0.85f;
                    SetRendererEmission(r, glow);
                }
                if (steppingStoneRenderers.Length > 0 && steppingStoneRenderers[0] != null && steppingStoneRenderers[0].sharedMaterial != null)
                {
                    steppingStoneRenderers[0].sharedMaterial.SetFloat(EmissionStrengthProp, SeaCalmFactor * 0.78f);
                }
            }
        }

        private void CompleteStillSea(bool playAudio)
        {
            SeaSolved = true;
            SetWaterCalmVisuals(1.0f);
            _saveData.keepsakeMirrorShard = true;
            if (_saveData.totalStillSeaSeconds < 8f) _saveData.totalStillSeaSeconds = 8f;
            SavePersistence();
            if (seaRelicPickup != null) seaRelicPickup.SetActive(true);
            RefreshShelfVisuals();
            RefreshDynamicStatStickyNote();

            if (playAudio && Application.isPlaying && audioSynth != null)
            {
                audioSynth.PlaySeaMirrorBloom();
                if (seaRelicPickup != null) audioSynth.PlaySteppingStoneChime(seaRelicPickup.transform.position);
            }

            LimenProbeAndFakeRig.Emit("SEA_MIRRORED", "\"calmFactor\":1.0,\"relic\":2,\"keepsake\":\"MirrorShard\"");
        }

        // =========================================================================
        // CHAPTER 3: THE BACKSIDE (Magenta Missing-Shader Cube -> Pedestal Compile)
        // =========================================================================
        public void TriggerBacksideSlot(bool instant = false)
        {
            EnsureInitialized();
            if (BacksideSolved && !instant) return;
            if (_backsideAnimating) return;

            if (instant)
            {
                if (magentaAccentCube != null && shaderSlotTarget != null)
                {
                    magentaAccentCube.position = shaderSlotTarget.position;
                    magentaAccentCube.localRotation = Quaternion.identity;
                }
                if (shaderSlotPedestalRenderer != null && compiledTriToneMaterial != null)
                    shaderSlotPedestalRenderer.sharedMaterial = compiledTriToneMaterial;
                CompleteBackside(playAudio: false);
                return;
            }

            StartCoroutine(BacksideSlotRoutine());
        }

        private IEnumerator BacksideSlotRoutine()
        {
            _backsideAnimating = true;
            ResetHints();

            Vector3 startPos = magentaAccentCube != null ? magentaAccentCube.position : Vector3.zero;
            Vector3 endPos = shaderSlotTarget != null ? shaderSlotTarget.position : startPos;

            float t = 0f;
            while (t < 0.85f)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / 0.85f);
                float ease = 1f - Mathf.Pow(1f - u, 3f);
                if (magentaAccentCube != null)
                {
                    Vector3 arc = Vector3.up * (Mathf.Sin(u * Mathf.PI) * 0.25f);
                    magentaAccentCube.position = Vector3.Lerp(startPos, endPos, ease) + arc;
                    magentaAccentCube.localRotation = Quaternion.Slerp(magentaAccentCube.localRotation, Quaternion.identity, ease);
                }
                yield return null;
            }

            if (shaderSlotPedestalRenderer != null && compiledTriToneMaterial != null)
                shaderSlotPedestalRenderer.sharedMaterial = compiledTriToneMaterial;

            CompleteBackside(playAudio: true);
            _backsideAnimating = false;
        }

        private void CompleteBackside(bool playAudio)
        {
            BacksideSolved = true;
            _saveData.keepsakeMagentaCube = true;
            _saveData.bugsFixedCount++;
            SavePersistence();
            if (backsideRelicPickup != null) backsideRelicPickup.SetActive(true);
            RefreshShelfVisuals();
            RefreshDynamicStatStickyNote();

            if (playAudio && audioSynth != null && shaderSlotTarget != null)
                audioSynth.PlayBacksideCompile(shaderSlotTarget.position);
        }

        // =========================================================================
        // FINALE: ATTIC 4-WALL FOLD-OUT + "IT WAS YOUR HAND" (3-SCALE MIRROR)
        // =========================================================================
        private void HideTransientWorldObjectsForFinale()
        {
            // Reclaim 7-9 persistent world-reward / set-piece renderers during Finale WITHOUT resetting chapter progress or equipped data!
            if (cityScaleTetherBeam != null) cityScaleTetherBeam.SetActive(false);
            if (cityDebrisChunks != null)
            {
                for (int i = 0; i < cityDebrisChunks.Length; i++)
                {
                    if (cityDebrisChunks[i] != null) cityDebrisChunks[i].gameObject.SetActive(false);
                }
            }
            if (cityRelicPickup != null) cityRelicPickup.SetActive(false);
            if (seaRelicPickup != null) seaRelicPickup.SetActive(false);
            if (backsideRelicPickup != null) backsideRelicPickup.SetActive(false);
            if (carriedKeepsakeAnchor != null) carriedKeepsakeAnchor.gameObject.SetActive(false);
            if (customVisitorKeepsake != null) customVisitorKeepsake.SetActive(false);
            ResetHints();
        }

        public void TriggerAtticFinale(bool instant = false, bool showCreatorHandInstant = false, bool showStarlightInstant = false)
        {
            EnsureInitialized();
            if (FinaleTriggered && !instant) return;
            if (_finaleAnimating) return;

            CitySolved = SeaSolved = BacksideSolved = true;
            _saveData.keepsakeTowerLamp = true;
            _saveData.keepsakeMirrorShard = true;
            _saveData.keepsakeMagentaCube = true;
            RefreshShelfVisuals();
            HideTransientWorldObjectsForFinale();

            if (giantBookshelfRoot != null) giantBookshelfRoot.SetActive(true);
            if (echoAndFourthDoor != null) echoAndFourthDoor.SetFinaleSuppressed(true);
            if (giantLampLightCone != null) giantLampLightCone.SetActive(true);
            if (giantLampLightPool != null) giantLampLightPool.SetActive(true);
            if (atticSunbeamRoot != null) atticSunbeamRoot.SetActive(false);
            if (dustMotesTransform != null) dustMotesTransform.gameObject.SetActive(false);

            if (instant)
            {
                ApplyAtticFoldAngle(90f, 1.0f);
                FinaleTriggered = true;
                _saveData.finaleCompleted = true;

                if (showStarlightInstant)
                {
                    if (threeScaleHand != null) threeScaleHand.SetThreeScaleActive(true, instantShowcasePose: true);
                    if (finaleChoreographer != null) finaleChoreographer.ApplyStarlightSnapshotInstant();
                    LimenProbeAndFakeRig.Emit("FINALE_STARLIGHT_IGNITE", "\"instant\":true");
                }
                else if (showCreatorHandInstant)
                {
                    if (finaleChoreographer != null) finaleChoreographer.ResetVisualsToTwilightDefault();
                    if (threeScaleHand != null) threeScaleHand.SetThreeScaleActive(true, instantShowcasePose: true);
                    if (finaleCreatorHand != null)
                    {
                        finaleCreatorHand.gameObject.SetActive(true);
                        LimenFinaleChoreographer.ComputeLampSwitchContactPose(
                            creatorHandIndexTipLocal,
                            finaleCreatorHand.localScale,
                            lampSwitchContactLocalPos,
                            out Vector3 contactPos,
                            out Quaternion contactRot);
                        finaleCreatorHand.localPosition = contactPos;
                        finaleCreatorHand.localRotation = contactRot;
                    }
                    if (giantLampLightCone != null) giantLampLightCone.SetActive(false);
                    if (giantLampLightPool != null) giantLampLightPool.SetActive(false);
                    if (finaleTitleCard != null) finaleTitleCard.SetActive(true);
                    if (finaleTitleCardMaterial != null) finaleTitleCardMaterial.SetFloat(TitleAlphaProp, 0.96f);
                    LimenProbeAndFakeRig.Emit("CREATOR_HAND_LAMP", "\"instant\":true");
                }
                else
                {
                    if (finaleChoreographer != null) finaleChoreographer.ResetVisualsToTwilightDefault();
                    if (threeScaleHand != null) threeScaleHand.SetThreeScaleActive(false);
                    if (finaleCreatorHand != null) finaleCreatorHand.gameObject.SetActive(false);
                    if (finaleTitleCard != null) finaleTitleCard.SetActive(false);
                }

                LimenProbeAndFakeRig.Emit("ATTIC_FOLDED", "\"foldDegrees\":90,\"instant\":true");
                return;
            }

            StartCoroutine(AtticFoldOutFinaleRoutine());
        }

        private IEnumerator AtticFoldOutFinaleRoutine()
        {
            _finaleAnimating = true;
            FinaleTriggered = true;

            if (audioSynth != null) audioSynth.PlayFinaleFoldOut();
            yield return new WaitForSeconds(0.6f);

            // Step 1: 4.8s smooth 4-wall outward fold revealing the twilight 1:20 bookshelf, ruler & pencil
            float dur = 4.8f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float ease = u < 0.5f ? 2f * u * u : 1f - Mathf.Pow(-2f * u + 2f, 2f) * 0.5f;
                ApplyAtticFoldAngle(ease * 90f, ease);
                yield return null;
            }

            ApplyAtticFoldAngle(90f, 1.0f);
            LimenProbeAndFakeRig.Emit("ATTIC_FOLDED", "\"foldDegrees\":90,\"instant\":false");

            // Step 2: Signature Moment — "It Was Your Hand" (3-Scale Hand: Scale 1 + Scale 2 live, Scale 3 200ms late!)
            yield return new WaitForSeconds(1.2f);
            if (threeScaleHand != null)
            {
                threeScaleHand.SetThreeScaleActive(true, instantShowcasePose: false);
            }
            if (audioSynth != null && finaleCreatorHand != null)
            {
                audioSynth.PlayCreatorEchoChime(finaleCreatorHand.position);
            }

            // Hold 6.5s so the player moves their hand & feels the eerie 200ms ceiling Creator Hand echo + desk shadow
            yield return new WaitForSeconds(6.5f);

            // Step 3: Emotional Cadence — Ceiling Creator Hand aligns index fingertip onto the brass lamp rotary switch knob
            if (threeScaleHand != null) threeScaleHand.OverrideCreatorForLampClick = true;
            if (finaleCreatorHand != null)
            {
                finaleCreatorHand.gameObject.SetActive(true);
                Vector3 handStartPos = finaleCreatorHand.localPosition;
                Quaternion handStartRot = finaleCreatorHand.localRotation;
                LimenFinaleChoreographer.ComputeLampSwitchContactPose(
                    creatorHandIndexTipLocal,
                    finaleCreatorHand.localScale,
                    lampSwitchContactLocalPos,
                    out Vector3 handSwitchPos,
                    out Quaternion handSwitchRot);

                Vector3 hoverPos = handSwitchPos + Vector3.up * 0.10f;
                Vector3 pressedPos = handSwitchPos - Vector3.up * 0.08f;

                const float reachDur = 2.40f;
                const float pressDur = 0.12f;
                const float approachDur = reachDur - pressDur; // 2.28s smooth approach + 0.12s tactile switch depress
                float rt = 0f;
                while (rt < reachDur)
                {
                    rt += Time.deltaTime;
                    if (rt <= approachDur)
                    {
                        float u = Mathf.Clamp01(rt / approachDur);
                        float ease = 1f - Mathf.Pow(1f - u, 3f);
                        finaleCreatorHand.localPosition = Vector3.Lerp(handStartPos, hoverPos, ease);
                        finaleCreatorHand.localRotation = Quaternion.Slerp(handStartRot, handSwitchRot, ease);
                    }
                    else
                    {
                        float pu = Mathf.Clamp01((rt - approachDur) / pressDur);
                        float pressEase = pu * pu; // Crisp downward switch depress into exact 0.000s click SFX
                        finaleCreatorHand.localPosition = Vector3.Lerp(hoverPos, pressedPos, pressEase);
                        finaleCreatorHand.localRotation = handSwitchRot;
                    }
                    yield return null;
                }
                finaleCreatorHand.localPosition = handSwitchPos;
                finaleCreatorHand.localRotation = handSwitchRot;
            }

            // Step 3: Frame-accurate v3.0.0 Finale Beat:
            // Lamp-Click -> 200ms Hold -> 0.50s Total Black & Silence -> Starlight Dust & Ascending Alabaster Hand!
            LimenProbeAndFakeRig.Emit("CREATOR_HAND_LAMP", "\"instant\":false");
            if (finaleChoreographer != null)
            {
                bool beatDone = false;
                finaleChoreographer.BeginLampClickClimax(() => beatDone = true);
                while (!beatDone && finaleChoreographer.IsRunning)
                {
                    yield return null;
                }
            }
            else
            {
                if (giantLampLightCone != null) giantLampLightCone.SetActive(false);
                if (giantLampLightPool != null) giantLampLightPool.SetActive(false);
                if (finaleTitleCard != null) finaleTitleCard.SetActive(true);
            }

            _saveData.finaleCompleted = true;
            _saveData.runCount++;
            SavePersistence();
            RefreshDynamicStatStickyNote();

            _finaleAnimating = false;
        }

        private void ApplyAtticFoldAngle(float degrees, float roofLift01)
        {
            Quaternion fold = Quaternion.Euler(degrees, 0f, 0f);
            if (wallNorthPivot != null) wallNorthPivot.localRotation = _wallNorthBaseRot * fold;
            if (wallSouthPivot != null) wallSouthPivot.localRotation = _wallSouthBaseRot * fold;
            if (wallEastPivot != null) wallEastPivot.localRotation = _wallEastBaseRot * fold;
            if (wallWestPivot != null) wallWestPivot.localRotation = _wallWestBaseRot * fold;

            if (atticRoofRoot != null)
            {
                atticRoofRoot.localPosition = _roofStartLocalPos + new Vector3(0f, roofLift01 * 18f, 0f);
                atticRoofRoot.gameObject.SetActive(roofLift01 < 0.88f);
            }

            // Smoothly extinguish Attic analytical local lights as walls fold open into the giant bookshelf
            Shader.SetGlobalFloat(AtticFinaleFadeProp, Mathf.Clamp01(roofLift01 * 1.25f));
        }

        // =========================================================================
        // DYNAMIC DOOR 3 STICKY NOTE, PERSISTENCE & SOAK RESET
        // =========================================================================
        public void RefreshDynamicStatStickyNote()
        {
            if (dynamicStatNoteRenderer == null) return;
            if (!Application.isPlaying) return;

            int stillSec = Mathf.Max(0, Mathf.RoundToInt(_saveData.totalStillSeaSeconds));
            int towers = Mathf.Max(0, _saveData.towersRaisedCount);
            int bugs = Mathf.Max(0, _saveData.bugsFixedCount);
            int vigDone = _saveData.GetCompletedVignetteCount();

            string line1 = $"RUN #{_saveData.runCount:D2}  {vigDone}/6";
            string line2;
            string line3;
            int mod = (_saveData.runCount - 1) % 3;
            if (mod == 0)
            {
                line2 = $"静海静止 {stillSec}秒";
                line3 = $"STILL {stillSec}S";
            }
            else if (mod == 1)
            {
                line2 = $"塔升记录 {towers}次";
                line3 = $"TOWERS: {towers}";
            }
            else
            {
                line2 = $"修补着色器 {bugs}次";
                line3 = $"FIXED: {bugs}";
            }

            if (_dynamicNoteRuntimeTex != null)
            {
                Destroy(_dynamicNoteRuntimeTex);
            }
            _dynamicNoteRuntimeTex = ProceduralGeometry.CreateBilingualStickyNoteTexture(line1, line2, line3, mod);
            if (_mpb == null) _mpb = new MaterialPropertyBlock();
            dynamicStatNoteRenderer.GetPropertyBlock(_mpb);
            _mpb.SetTexture(MainTexProp, _dynamicNoteRuntimeTex);
            dynamicStatNoteRenderer.SetPropertyBlock(_mpb);
        }

        public void PlaceVisitorKeepsake()
        {
            _saveData.hasVisitorKeepsake = true;
            SavePersistence();
            RefreshShelfVisuals();
            if (Application.isPlaying && audioSynth != null && customVisitorKeepsake != null)
                audioSynth.PlayPentatonicAscent(customVisitorKeepsake.transform.position);
        }

        private void RefreshShelfVisuals()
        {
            if (shelfRelicVisuals != null)
            {
                if (shelfRelicVisuals.Length > 0 && shelfRelicVisuals[0] != null) shelfRelicVisuals[0].SetActive(CitySolved);
                if (shelfRelicVisuals.Length > 1 && shelfRelicVisuals[1] != null) shelfRelicVisuals[1].SetActive(SeaSolved);
                if (shelfRelicVisuals.Length > 2 && shelfRelicVisuals[2] != null) shelfRelicVisuals[2].SetActive(BacksideSolved);
            }
            if (customVisitorKeepsake != null)
            {
                customVisitorKeepsake.SetActive(_saveData.hasVisitorKeepsake);
            }
        }

        private void LoadPersistence()
        {
            _saveData = LimenSaveStore.LoadFromPath(LimenSaveStore.DefaultPath, out _);
        }

        private void SavePersistence()
        {
            LimenSaveStore.SaveToPath(LimenSaveStore.DefaultPath, _saveData);
        }

        public void ResetAllWorldsForSoak()
        {
            EnsureInitialized();
            StopAllCoroutines();
            _cityAnimating = _backsideAnimating = _finaleAnimating = false;
            CitySolved = SeaSolved = BacksideSolved = FinaleTriggered = false;
            EquippedKeepsake = LimenKeepsakeId.None;
            _stillnessSeconds = 0f;
            _worldIdleTime = 0f;

            if (keepsakeMatrix != null) keepsakeMatrix.DeactivateAllVignettes();
            if (finaleChoreographer != null) finaleChoreographer.ResetVisualsToTwilightDefault();
            if (echoAndFourthDoor != null) echoAndFourthDoor.ResetToInitialClosedState();
            if (keepsakePlaque != null) keepsakePlaque.ApplyCompletedMask(_saveData.completedVignettesMask);
            if (threeScaleHand != null)
            {
                threeScaleHand.ClearScriptedGesture();
                threeScaleHand.SetThreeScaleActive(false);
            }

            ApplyCityFinalPose(0f);
            if (heroTowerWindowMaterial != null) heroTowerWindowMaterial.SetFloat(LitProgressProp, 0f);
            if (cityRelicPickup != null) cityRelicPickup.SetActive(false);

            SetWaterCalmVisuals(0f);
            if (seaRelicPickup != null) seaRelicPickup.SetActive(false);

            if (magentaAccentCube != null) magentaAccentCube.localPosition = _magentaCubeStartLocalPos;
            if (shaderSlotPedestalRenderer != null && _pedestalOriginalMaterial != null)
                shaderSlotPedestalRenderer.sharedMaterial = _pedestalOriginalMaterial;
            if (backsideRelicPickup != null) backsideRelicPickup.SetActive(false);

            ApplyAtticFoldAngle(0f, 0f);
            Shader.SetGlobalFloat(AtticFinaleFadeProp, 0f);
            _miniTowerPreLift = 0f;
            _miniTowerGazed = false;
            _hoveredShelfRelicIdx = -1;
            if (atticRoofRoot != null) atticRoofRoot.gameObject.SetActive(true);
            if (atticSunbeamRoot != null) atticSunbeamRoot.SetActive(true);
            if (dustMotesTransform != null) dustMotesTransform.gameObject.SetActive(true);
            if (giantBookshelfRoot != null) giantBookshelfRoot.SetActive(false);
            if (finaleCreatorHand != null)
            {
                finaleCreatorHand.localPosition = _finaleHandStartLocalPos;
                finaleCreatorHand.localRotation = _finaleHandStartLocalRot;
                finaleCreatorHand.gameObject.SetActive(false);
            }
            if (giantLampLightCone != null) giantLampLightCone.SetActive(true);
            if (giantLampLightPool != null) giantLampLightPool.SetActive(true);
            if (finaleTitleCard != null) finaleTitleCard.SetActive(false);

            RefreshShelfVisuals();
            RefreshCarriedKeepsakeVisual();
            ResetDoorTrimHighlights();
            ResetHints();
        }
    }
}
