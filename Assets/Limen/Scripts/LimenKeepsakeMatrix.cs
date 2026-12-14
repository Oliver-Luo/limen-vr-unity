using System;
using System.Collections;
using UnityEngine;

namespace Limen
{
    /// <summary>
    /// Orchestrates the 6 Keepsake Cross-Vignettes (3 Keepsakes x 2 Other Doors, 20-40s each).
    /// Each vignette reuses procedural meshes and adds at most 5 renderers (budget <= 6).
    /// </summary>
    public class LimenKeepsakeMatrix : MonoBehaviour
    {
        private static readonly int BlueprintMixProp = Shader.PropertyToID("_BlueprintMix");
        private static readonly int PrismQuantizeProp = Shader.PropertyToID("_PrismQuantize");
        private static readonly int LitProgressProp = Shader.PropertyToID("_LitProgress");
        private static readonly int LighthouseOriginWSProp = Shader.PropertyToID("_LighthouseOriginWS");
        private static readonly int LighthouseBeamDirWSProp = Shader.PropertyToID("_LighthouseBeamDirWS");

        [Header("Shared Shader Materials")]
        public Material heroTowerWindowMaterial;
        public Material waterMirrorMaterial;
        public Material backsideSkyMaterial;
        public Material backsideGridMaterial;

        [Header("Vignette 1: Mirror Shard in Megacity (Inverted City, 3 renderers)")]
        public GameObject vignette1Root;
        public Transform vig1InvertedHeroTower;
        public Transform vig1InvertedCityCluster;
        public Transform vig1CloudMirrorPlane;

        [Header("Vignette 2: Magenta Cube in Megacity (Blueprint Ribs + Core, 4 renderers)")]
        public GameObject vignette2Root;
        public Transform vig2TowerGoldenCore;
        public Transform vig2BlueprintRibLower;
        public Transform vig2BlueprintRibUpper;
        public Transform vig2ScanRing;

        [Header("Vignette 3: Tower Lamp in Still Sea (Coastal Lighthouse + 12s Beam + Arches, 5 renderers)")]
        public GameObject vignette3Root;
        public Transform vig3LighthouseBeacon;
        public Transform vig3LighthouseCupola;
        public Transform vig3LighthouseSweepBeam;
        public Transform vig3ConstellationArchesNear;
        public Transform vig3ConstellationArchesFar;

        [Header("Vignette 4: Magenta Cube in Still Sea (Prism Ripples + Stair, 4 renderers)")]
        public GameObject vignette4Root;
        public Transform vig4CrystalStairLower;
        public Transform vig4CrystalStairUpper;
        public Transform vig4PrismRingA;
        public Transform vig4PrismRingB;

        [Header("Vignette 5: Tower Lamp in Backside (Golden-Hour Stage, 4 renderers)")]
        public GameObject vignette5Root;
        public Transform vig5StageKeySpot;
        public Transform vig5StageRimSpot;
        public Transform vig5TheaterFloorPool;
        public Transform vig5StencilShadowGobo;

        [Header("Vignette 6: Mirror Shard in Backside (Director Monitor + Mini Attic, 5 renderers)")]
        public GameObject vignette6Root;
        public Transform vig6MonitorBezel;
        public Transform vig6MonitorGlass;
        public Transform vig6MiniAtticShell;
        public Transform vig6MiniAtticGlow;
        public Transform vig6MiniAtticRing;

        public LimenVignetteId ActiveVignette { get; private set; } = LimenVignetteId.None;
        public bool IsPlaying { get; private set; }

        private Coroutine _vignetteRoutine;
        private Action<LimenVignetteId> _onCompleted;
        private float _vig3ContinuousYawDeg = 36f;

        // Cached base poses so replays and soak loops always restore cleanly
        private bool _cached;
        private Vector3 _v1InvTowerBase;
        private Vector3 _v1InvCityBase;
        private Vector3 _v2ScanBase;
        private Vector3 _v3ArchNearBase;
        private Vector3 _v3ArchFarBase;
        private Vector3 _v4StairLowerBase;
        private Vector3 _v4StairUpperBase;
        private Vector3 _v6MonitorBase;
        private Vector3 _v6MiniAtticBase;

        private void Awake()
        {
            CacheBasePoses();
            DeactivateAllVignettes();
        }

        private void CacheBasePoses()
        {
            if (_cached) return;
            _cached = true;
            if (vig1InvertedHeroTower != null) _v1InvTowerBase = vig1InvertedHeroTower.localPosition;
            if (vig1InvertedCityCluster != null) _v1InvCityBase = vig1InvertedCityCluster.localPosition;
            if (vig2ScanRing != null) _v2ScanBase = vig2ScanRing.localPosition;
            if (vig3ConstellationArchesNear != null) _v3ArchNearBase = vig3ConstellationArchesNear.localPosition;
            if (vig3ConstellationArchesFar != null) _v3ArchFarBase = vig3ConstellationArchesFar.localPosition;
            if (vig4CrystalStairLower != null) _v4StairLowerBase = vig4CrystalStairLower.localPosition;
            if (vig4CrystalStairUpper != null) _v4StairUpperBase = vig4CrystalStairUpper.localPosition;
            if (vig6MonitorBezel != null) _v6MonitorBase = vig6MonitorBezel.localPosition;
            if (vig6MiniAtticShell != null) _v6MiniAtticBase = vig6MiniAtticShell.localPosition;
        }

        public GameObject GetVignetteRoot(LimenVignetteId id)
        {
            switch (id)
            {
                case LimenVignetteId.CityWithMirrorShard: return vignette1Root;
                case LimenVignetteId.CityWithMagentaCube: return vignette2Root;
                case LimenVignetteId.SeaWithTowerLamp: return vignette3Root;
                case LimenVignetteId.SeaWithMagentaCube: return vignette4Root;
                case LimenVignetteId.BacksideWithTowerLamp: return vignette5Root;
                case LimenVignetteId.BacksideWithMirrorShard: return vignette6Root;
                default: return null;
            }
        }

        public int GetVignetteRendererCount(LimenVignetteId id)
        {
            GameObject root = GetVignetteRoot(id);
            if (root == null) return 0;
            return root.GetComponentsInChildren<Renderer>(true).Length;
        }

        public void DeactivateAllVignettes()
        {
            if (_vignetteRoutine != null)
            {
                StopCoroutine(_vignetteRoutine);
                _vignetteRoutine = null;
            }

            IsPlaying = false;
            ActiveVignette = LimenVignetteId.None;

            SetRootActive(vignette1Root, false);
            SetRootActive(vignette2Root, false);
            SetRootActive(vignette3Root, false);
            SetRootActive(vignette4Root, false);
            SetRootActive(vignette5Root, false);
            SetRootActive(vignette6Root, false);

            if (heroTowerWindowMaterial != null) heroTowerWindowMaterial.SetFloat(BlueprintMixProp, 0f);
            if (waterMirrorMaterial != null) waterMirrorMaterial.SetFloat(PrismQuantizeProp, 0f);
            SyncLighthouseSweepToWater(false);
            if (backsideSkyMaterial != null) LimenPalette.ApplySkyFogToMaterial(backsideSkyMaterial, LimenPalette.BacksideSky);
            if (backsideGridMaterial != null) LimenPalette.ApplySkyFogToMaterial(backsideGridMaterial, LimenPalette.BacksideSky);
        }

        private void SyncLighthouseSweepToWater(bool active)
        {
            if (waterMirrorMaterial == null) return;
            if (!active || vig3LighthouseSweepBeam == null)
            {
                waterMirrorMaterial.SetVector(LighthouseOriginWSProp, Vector4.zero);
                waterMirrorMaterial.SetVector(LighthouseBeamDirWSProp, new Vector4(0f, -0.35f, -0.93f, 0f));
                return;
            }
            Vector3 originWS = vig3LighthouseSweepBeam.position;
            Vector3 beamDirWS = (-vig3LighthouseSweepBeam.up).normalized;
            waterMirrorMaterial.SetVector(LighthouseOriginWSProp, new Vector4(originWS.x, originWS.y, originWS.z, 1.0f));
            waterMirrorMaterial.SetVector(LighthouseBeamDirWSProp, new Vector4(beamDirWS.x, beamDirWS.y, beamDirWS.z, 0.085f));
        }

        public void ActivateVignette(LimenVignetteId id, bool instant = false, Action<LimenVignetteId> onCompleted = null)
        {
            CacheBasePoses();
            DeactivateAllVignettes();

            if (id == LimenVignetteId.None) return;

            ActiveVignette = id;
            _onCompleted = onCompleted;

            GameObject root = GetVignetteRoot(id);
            SetRootActive(root, true);

            LimenProbeAndFakeRig.Emit("VIGNETTE_TRIGGERED", $"\"vignette\":\"{id}\",\"instant\":{(instant ? "true" : "false")}");

            if (instant)
            {
                ApplyVignettePose(id, 1.0f, snapMode: true);
                IsPlaying = false;
                _onCompleted?.Invoke(id);
                return;
            }

            if (Application.isPlaying)
            {
                _vignetteRoutine = StartCoroutine(PlayVignetteRoutine(id));
            }
            else
            {
                ApplyVignettePose(id, 1.0f, snapMode: true);
            }
        }

        private IEnumerator PlayVignetteRoutine(LimenVignetteId id)
        {
            IsPlaying = true;
            float duration = GetVignetteDuration(id);
            float t = 0f;
            bool completionFired = false;

            while (t < duration)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / duration);
                ApplyVignettePose(id, u, snapMode: false);

                if (!completionFired && u >= 0.72f)
                {
                    completionFired = true;
                    LimenProbeAndFakeRig.Emit("VIGNETTE_COMPLETED", $"\"vignette\":\"{id}\"");
                    _onCompleted?.Invoke(id);
                }
                yield return null;
            }

            ApplyVignettePose(id, 1.0f, snapMode: false);
            if (!completionFired)
            {
                LimenProbeAndFakeRig.Emit("VIGNETTE_COMPLETED", $"\"vignette\":\"{id}\"");
                _onCompleted?.Invoke(id);
            }

            // Keep the transformed vignette gently alive while the player stays inside the world
            float holdTime = 0f;
            while (ActiveVignette == id)
            {
                holdTime += Time.deltaTime;
                UpdateVignetteIdleMotion(id, holdTime);
                yield return null;
            }

            IsPlaying = false;
            _vignetteRoutine = null;
        }

        private static float GetVignetteDuration(LimenVignetteId id)
        {
            switch (id)
            {
                case LimenVignetteId.CityWithMirrorShard: return 26f;
                case LimenVignetteId.CityWithMagentaCube: return 24f;
                case LimenVignetteId.SeaWithTowerLamp: return 28f;
                case LimenVignetteId.SeaWithMagentaCube: return 25f;
                case LimenVignetteId.BacksideWithTowerLamp: return 22f;
                case LimenVignetteId.BacksideWithMirrorShard: return 26f;
                default: return 24f;
            }
        }

        public void ApplyVignettePose(LimenVignetteId id, float progress01, bool snapMode = false)
        {
            float p = Mathf.Clamp01(progress01);
            float ease = 1f - Mathf.Pow(1f - p, 3f);

            switch (id)
            {
                case LimenVignetteId.CityWithMirrorShard:
                {
                    // Cloud mirror spreads wide beneath the terrace; inverted glowing skyscraper descends below the clouds
                    if (heroTowerWindowMaterial != null) heroTowerWindowMaterial.SetFloat(LitProgressProp, Mathf.Max(0.85f, ease));
                    if (vig1CloudMirrorPlane != null)
                    {
                        float s = Mathf.Lerp(0.15f, 1.0f, ease);
                        vig1CloudMirrorPlane.localScale = new Vector3(s, 1f, s);
                    }
                    if (vig1InvertedHeroTower != null)
                    {
                        vig1InvertedHeroTower.localPosition = _v1InvTowerBase + new Vector3(0f, Mathf.Lerp(42f, 0f, ease), 0f);
                    }
                    if (vig1InvertedCityCluster != null)
                    {
                        vig1InvertedCityCluster.localPosition = _v1InvCityBase + new Vector3(0f, Mathf.Lerp(28f, 0f, ease), 0f);
                    }
                    break;
                }

                case LimenVignetteId.CityWithMagentaCube:
                {
                    // Strips hero megatower into luminous wireframe blueprint ribs + golden inner core
                    if (heroTowerWindowMaterial != null)
                    {
                        heroTowerWindowMaterial.SetFloat(BlueprintMixProp, ease);
                        heroTowerWindowMaterial.SetFloat(LitProgressProp, 1.0f);
                    }
                    if (vig2ScanRing != null)
                    {
                        vig2ScanRing.localPosition = _v2ScanBase + new Vector3(0f, Mathf.Lerp(-36f, 78f, p), 0f);
                    }
                    if (vig2TowerGoldenCore != null)
                    {
                        float coreScale = Mathf.Lerp(0.25f, 1.0f, ease);
                        vig2TowerGoldenCore.localScale = new Vector3(coreScale, Mathf.Lerp(0.35f, 1.0f, ease), coreScale);
                    }
                    if (vig2BlueprintRibUpper != null)
                    {
                        vig2BlueprintRibUpper.localRotation = Quaternion.Euler(0f, p * 90f, 0f);
                    }
                    break;
                }

                case LimenVignetteId.SeaWithTowerLamp:
                {
                    // Sweeping 12s-period volumetric beam originates from glass lantern cupola & sweeps cleanly across arches + water
                    if (vig3LighthouseSweepBeam != null)
                    {
                        // Fixed +36 deg reserved strictly for instant snap capture; continuous runtime never jumps at p >= 0.999!
                        float yawDeg = snapMode ? 36f : (p * (28.0f / 12.0f) * 360f - 48f);
                        _vig3ContinuousYawDeg = yawDeg;
                        vig3LighthouseSweepBeam.localRotation = Quaternion.Euler(0f, yawDeg, 0f) * Quaternion.Euler(68f, 0f, 0f);
                        SyncLighthouseSweepToWater(true);
                    }
                    if (vig3ConstellationArchesNear != null)
                    {
                        float a1 = Mathf.Clamp01(p * 1.4f);
                        vig3ConstellationArchesNear.localPosition = _v3ArchNearBase + new Vector3(0f, Mathf.Lerp(-8.5f, 0f, 1f - Mathf.Pow(1f - a1, 3f)), 0f);
                    }
                    if (vig3ConstellationArchesFar != null)
                    {
                        float a2 = Mathf.Clamp01((p - 0.25f) * 1.35f);
                        vig3ConstellationArchesFar.localPosition = _v3ArchFarBase + new Vector3(0f, Mathf.Lerp(-12.0f, 0f, 1f - Mathf.Pow(1f - a2, 3f)), 0f);
                    }
                    break;
                }

                case LimenVignetteId.SeaWithMagentaCube:
                {
                    // Quantizes ripples into stepped geometric twilight prisms + ascending crystal stair
                    if (waterMirrorMaterial != null) waterMirrorMaterial.SetFloat(PrismQuantizeProp, ease);
                    if (vig4CrystalStairLower != null)
                    {
                        float s1 = Mathf.Clamp01(p * 1.5f);
                        vig4CrystalStairLower.localPosition = _v4StairLowerBase + new Vector3(0f, Mathf.Lerp(-2.6f, 0f, 1f - Mathf.Pow(1f - s1, 3f)), 0f);
                    }
                    if (vig4CrystalStairUpper != null)
                    {
                        float s2 = Mathf.Clamp01((p - 0.30f) * 1.45f);
                        vig4CrystalStairUpper.localPosition = _v4StairUpperBase + new Vector3(0f, Mathf.Lerp(-4.8f, 0f, 1f - Mathf.Pow(1f - s2, 3f)), 0f);
                    }
                    if (vig4PrismRingA != null) vig4PrismRingA.localRotation = Quaternion.Euler(0f, p * 45f, 0f);
                    if (vig4PrismRingB != null) vig4PrismRingB.localRotation = Quaternion.Euler(0f, -p * 45f, 0f);
                    break;
                }

                case LimenVignetteId.BacksideWithTowerLamp:
                {
                    // Shifts raw graybox plywood film set into golden-hour theater lighting + stencil shadows
                    LimenPalette.SkyFogSpec blended = LerpSkySpec(LimenPalette.BacksideSky, LimenPalette.BacksideGoldenStageSky, ease);
                    if (backsideSkyMaterial != null) LimenPalette.ApplySkyFogToMaterial(backsideSkyMaterial, blended);
                    if (backsideGridMaterial != null) LimenPalette.ApplySkyFogToMaterial(backsideGridMaterial, blended);

                    if (vig5StageKeySpot != null)
                        vig5StageKeySpot.localRotation = Quaternion.Euler(Mathf.Lerp(-32f, -18f, ease), Mathf.Lerp(-24f, -8f, ease), 14f);
                    if (vig5StageRimSpot != null)
                        vig5StageRimSpot.localRotation = Quaternion.Euler(Mathf.Lerp(-26f, -16f, ease), Mathf.Lerp(26f, 12f, ease), -16f);
                    if (vig5TheaterFloorPool != null)
                        vig5TheaterFloorPool.localScale = Vector3.one * Mathf.Lerp(0.35f, 1.0f, ease);
                    if (vig5StencilShadowGobo != null)
                        vig5StencilShadowGobo.localRotation = Quaternion.Euler(0f, Mathf.Lerp(-12f, 4f, ease), 0f);
                    break;
                }

                case LimenVignetteId.BacksideWithMirrorShard:
                {
                    // Opens reflective director's monitor showing floating miniature attic behind the set wall
                    float rise = Mathf.Lerp(-2.6f, 0f, ease);
                    if (vig6MonitorBezel != null) vig6MonitorBezel.localPosition = _v6MonitorBase + new Vector3(0f, rise, 0f);
                    if (vig6MonitorGlass != null) vig6MonitorGlass.localPosition = _v6MonitorBase + new Vector3(0f, rise, 0.04f);
                    if (vig6MiniAtticShell != null)
                    {
                        vig6MiniAtticShell.localPosition = _v6MiniAtticBase + new Vector3(0f, rise * 0.7f, 0f);
                        vig6MiniAtticShell.localRotation = Quaternion.Euler(8f, p * 55f - 18f, 0f);
                    }
                    if (vig6MiniAtticGlow != null) vig6MiniAtticGlow.localPosition = _v6MiniAtticBase + new Vector3(0f, rise * 0.7f + 0.55f, 0f);
                    if (vig6MiniAtticRing != null)
                    {
                        vig6MiniAtticRing.localPosition = _v6MiniAtticBase + new Vector3(0f, rise * 0.7f + 0.25f, 0f);
                        vig6MiniAtticRing.localRotation = Quaternion.Euler(14f, -p * 120f, 8f);
                    }
                    break;
                }
            }
        }

        private void UpdateVignetteIdleMotion(LimenVignetteId id, float holdTime)
        {
            switch (id)
            {
                case LimenVignetteId.CityWithMagentaCube:
                    if (vig2BlueprintRibUpper != null) vig2BlueprintRibUpper.Rotate(Vector3.up, 8f * Time.deltaTime, Space.Self);
                    if (vig2ScanRing != null)
                        vig2ScanRing.localPosition = _v2ScanBase + new Vector3(0f, 22f + Mathf.Sin(holdTime * 0.7f) * 34f, 0f);
                    break;
                case LimenVignetteId.SeaWithTowerLamp:
                    // Smooth 12.0-second revolution (30 deg/sec) continuing seamlessly from _vig3ContinuousYawDeg (ZERO angle jump!)
                    if (vig3LighthouseSweepBeam != null)
                    {
                        vig3LighthouseSweepBeam.localRotation = Quaternion.Euler(0f, _vig3ContinuousYawDeg + holdTime * 30.0f, 0f) * Quaternion.Euler(68f, 0f, 0f);
                        SyncLighthouseSweepToWater(true);
                    }
                    break;
                case LimenVignetteId.SeaWithMagentaCube:
                    if (vig4PrismRingA != null) vig4PrismRingA.Rotate(Vector3.up, 7f * Time.deltaTime, Space.Self);
                    if (vig4PrismRingB != null) vig4PrismRingB.Rotate(Vector3.up, -5f * Time.deltaTime, Space.Self);
                    break;
                case LimenVignetteId.BacksideWithMirrorShard:
                    if (vig6MiniAtticShell != null) vig6MiniAtticShell.Rotate(Vector3.up, 12f * Time.deltaTime, Space.World);
                    if (vig6MiniAtticRing != null) vig6MiniAtticRing.Rotate(Vector3.up, -18f * Time.deltaTime, Space.Self);
                    break;
            }
        }

        private static LimenPalette.SkyFogSpec LerpSkySpec(LimenPalette.SkyFogSpec a, LimenPalette.SkyFogSpec b, float t)
        {
            return new LimenPalette.SkyFogSpec
            {
                Zenith = Color.Lerp(a.Zenith, b.Zenith, t),
                MidSky = Color.Lerp(a.MidSky, b.MidSky, t),
                Horizon = Color.Lerp(a.Horizon, b.Horizon, t),
                GroundFog = Color.Lerp(a.GroundFog, b.GroundFog, t),
                SunColor = Color.Lerp(a.SunColor, b.SunColor, t),
                SunDir = Vector3.Slerp(a.SunDir, b.SunDir, t),
                SunSize = Mathf.Lerp(a.SunSize, b.SunSize, t),
                HorizonGlow = Mathf.Lerp(a.HorizonGlow, b.HorizonGlow, t),
                FogStart = Mathf.Lerp(a.FogStart, b.FogStart, t),
                FogDensity = Mathf.Lerp(a.FogDensity, b.FogDensity, t)
            };
        }

        private static void SetRootActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
            {
                go.SetActive(active);
            }
        }
    }
}
