using System;
using UnityEngine;

namespace Limen
{
    public enum LimenFinaleBeatPhase
    {
        Idle = 0,
        HoldAfterClick = 1,
        TotalBlackSilence = 2,
        StarlightAscent = 3,
        Complete = 4
    }

    /// <summary>
    /// Pure zero-allocation deterministic state machine for the v3.0.0 Finale Beat:
    ///   0.000s         : Lamp-click (switch click SFX + desk lamp off)
    ///   0.000s -> 0.200s : 200ms suspended hold
    ///   0.200s -> 0.700s : 0.500s total black & complete silence
    ///   0.700s -> 6.700s : Starlight dust relights as twinkling stars + Dmaj9 bloom + Creator Hand ascends skyward
    /// Steppable both in live Update() and deterministically across 10 verification runs (<= 1 frame drift).
    /// </summary>
    public sealed class LimenFinaleTimeline
    {
        public const float HoldAfterClickSec = 0.200f;
        public const float BlackoutSilenceSec = 0.500f;
        public const float StarlightAscentSec = 6.000f;

        public const float BlackoutStartTarget = HoldAfterClickSec;                       // 0.200s
        public const float StarlightStartTarget = HoldAfterClickSec + BlackoutSilenceSec; // 0.700s
        public const float TotalDurationTarget = StarlightStartTarget + StarlightAscentSec;

        public LimenFinaleBeatPhase Phase { get; private set; } = LimenFinaleBeatPhase.Idle;
        public float Elapsed { get; private set; }
        public float BlackoutEnterTime { get; private set; } = -1f;
        public float BlackoutExitTime { get; private set; } = -1f;
        public float ActualBlackoutDuration => (BlackoutEnterTime >= 0f && BlackoutExitTime >= 0f) ? (BlackoutExitTime - BlackoutEnterTime) : 0f;
        public float StarlightProgress01 => (Phase == LimenFinaleBeatPhase.StarlightAscent || Phase == LimenFinaleBeatPhase.Complete)
            ? Mathf.Clamp01((Elapsed - StarlightStartTarget) / StarlightAscentSec)
            : 0f;

        public bool JustEnteredHold { get; private set; }
        public bool JustEnteredBlackout { get; private set; }
        public bool JustEnteredStarlight { get; private set; }
        public bool JustCompleted { get; private set; }

        public void Reset()
        {
            Phase = LimenFinaleBeatPhase.Idle;
            Elapsed = 0f;
            BlackoutEnterTime = -1f;
            BlackoutExitTime = -1f;
            ClearEdgeFlags();
        }

        public void Begin()
        {
            Reset();
            Phase = LimenFinaleBeatPhase.HoldAfterClick;
            JustEnteredHold = true;
        }

        public void Step(float dt)
        {
            ClearEdgeFlags();
            if (Phase == LimenFinaleBeatPhase.Idle || Phase == LimenFinaleBeatPhase.Complete) return;
            if (dt < 0f) dt = 0f;

            Elapsed += dt;

            if (Phase == LimenFinaleBeatPhase.HoldAfterClick && Elapsed >= BlackoutStartTarget)
            {
                Phase = LimenFinaleBeatPhase.TotalBlackSilence;
                BlackoutEnterTime = Elapsed;
                JustEnteredBlackout = true;
            }

            if (Phase == LimenFinaleBeatPhase.TotalBlackSilence && Elapsed >= StarlightStartTarget)
            {
                Phase = LimenFinaleBeatPhase.StarlightAscent;
                BlackoutExitTime = Elapsed;
                JustEnteredStarlight = true;
            }

            if (Phase == LimenFinaleBeatPhase.StarlightAscent && Elapsed >= TotalDurationTarget)
            {
                Phase = LimenFinaleBeatPhase.Complete;
                JustCompleted = true;
            }
        }

        private void ClearEdgeFlags()
        {
            JustEnteredHold = false;
            JustEnteredBlackout = false;
            JustEnteredStarlight = false;
            JustCompleted = false;
        }
    }

    /// <summary>
    /// Runtime driver for the v3.0.0 Finale Climax Beat:
    /// Lamp-Click -> 200ms Hold -> 0.50s Total Black & Silence -> Starlight Dust & Ascending Alabaster Hand.
    /// Uses unscaled frame-accurate stepping (zero coroutine jitter, zero GC allocations).
    /// </summary>
    public class LimenFinaleChoreographer : MonoBehaviour
    {
        private static readonly int AlphaProp = Shader.PropertyToID("_Alpha");
        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int PulseSpeedProp = Shader.PropertyToID("_PulseSpeed");
        private static readonly int PulseAmountProp = Shader.PropertyToID("_PulseAmount");
        private static readonly int EmissionStrengthProp = Shader.PropertyToID("_EmissionStrength");
        private static readonly int HandAlphaScaleProp = Shader.PropertyToID("_AlphaScale");

        [Header("Core References")]
        public ProceduralAudioSynth audioSynth;
        public LimenThreeScaleHand threeScaleHand;
        public GameObject blackoutOverlayQuad;
        public Material blackoutMaterial;

        [Header("Scene Elements Transformed Across the Beat")]
        public Material atticFinaleSkyMaterial;
        public Material giantBrassLampMaterial;
        public Material[] giantBackdropMaterials;
        public GameObject giantLampLightCone;
        public GameObject giantLampLightPool;
        public GameObject giantLampSwayShadow;
        public Transform atticDustMotes;
        public Material atticDustMaterial;
        public Transform giantTwilightDust;
        public Material giantDustMaterial;
        public Transform finaleCreatorHand;
        public Material finaleCreatorHandMaterial;
        public GameObject finaleTitleCard;
        public Material finaleTitleCardMaterial;

        [Header("Creator Hand Lamp-Switch Alignment")]
        public Vector3 creatorHandIndexTipLocal = new Vector3(-6.18f, -24.22f, -4.36f);
        public Vector3 lampSwitchContactLocalPos = new Vector3(9.38f, 17.25f, 15.63f);

        public static void ComputeLampSwitchContactPose(
            Vector3 indexTipLocal, Vector3 handScale, Vector3 switchTargetPos,
            out Vector3 rootPos, out Quaternion rootRot)
        {
            // Poised reach angle from upper-left: index fingertip lands cleanly on the brass rotary switch knob
            // while middle/ring/pinky/thumb clear above the lamp shade (Y > 20.3m) and wrist stays below ceiling.
            rootRot = Quaternion.Euler(50f, -14f, 24f);
            Vector3 scaledTip = Vector3.Scale(indexTipLocal, handScale);
            rootPos = switchTargetPos - (rootRot * scaledTip);
        }

        public readonly LimenFinaleTimeline Timeline = new LimenFinaleTimeline();
        public bool IsRunning => Timeline.Phase != LimenFinaleBeatPhase.Idle && Timeline.Phase != LimenFinaleBeatPhase.Complete;

        private Action _onBeatCompleted;
        private Vector3 _handAscentStartPos;
        private Quaternion _handAscentStartRot;
        private Vector3 _atticDustBasePos;
        private Vector3 _giantDustBasePos;
        private bool _cachedBases;

        private void Awake()
        {
            CacheBases();
            ResetVisualsToTwilightDefault();
        }

        private void CacheBases()
        {
            if (_cachedBases) return;
            _cachedBases = true;
            if (atticDustMotes != null) _atticDustBasePos = atticDustMotes.localPosition;
            if (giantTwilightDust != null) _giantDustBasePos = giantTwilightDust.localPosition;
        }

        public void BeginLampClickClimax(Action onCompleted = null)
        {
            CacheBases();
            _onBeatCompleted = onCompleted;

            if (threeScaleHand != null) threeScaleHand.OverrideCreatorForLampClick = true;
            if (finaleCreatorHand != null)
            {
                _handAscentStartPos = finaleCreatorHand.localPosition;
                _handAscentStartRot = finaleCreatorHand.localRotation;
            }

            // Phase 0: Immediate Lamp-Click at t = 0.000s
            if (giantLampLightCone != null) giantLampLightCone.SetActive(false);
            if (giantLampLightPool != null) giantLampLightPool.SetActive(false);
            if (giantLampSwayShadow != null) giantLampSwayShadow.SetActive(false);
            if (giantBrassLampMaterial != null) giantBrassLampMaterial.SetFloat(EmissionStrengthProp, 0.0f);
            if (audioSynth != null && finaleCreatorHand != null)
            {
                audioSynth.PlayLampSwitchClick(finaleCreatorHand.position);
            }
            LimenProbeAndFakeRig.Emit("FINALE_LAMP_CLICKED", "\"holdMs\":200,\"blackoutMs\":500");

            Timeline.Begin();
        }

        private void Update()
        {
            if (!IsRunning) return;

            Timeline.Step(Time.unscaledDeltaTime);

            if (Timeline.JustEnteredBlackout)
            {
                EnterTotalBlackAndSilence();
            }

            if (Timeline.JustEnteredStarlight)
            {
                ExitBlackoutAndIgniteStarlight();
            }

            if (Timeline.Phase == LimenFinaleBeatPhase.StarlightAscent || Timeline.Phase == LimenFinaleBeatPhase.Complete)
            {
                ApplyStarlightAscentFrame(Timeline.StarlightProgress01);
            }

            if (Timeline.JustCompleted)
            {
                LimenProbeAndFakeRig.Emit("FINALE_STARLIGHT_COMPLETE",
                    $"\"blackoutMs\":{Mathf.RoundToInt(Timeline.ActualBlackoutDuration * 1000f)}");
                _onBeatCompleted?.Invoke();
                _onBeatCompleted = null;
            }
        }

        private void EnterTotalBlackAndSilence()
        {
            // 0.500s of total black & complete silence
            if (blackoutOverlayQuad != null) blackoutOverlayQuad.SetActive(true);
            if (blackoutMaterial != null) blackoutMaterial.SetFloat(AlphaProp, 1.0f);
            if (audioSynth != null) audioSynth.SetMasterSilence(true);

            // Silently swap sky, giant bookshelf fog & dust motes into deep midnight-indigo starlight night behind the blackout curtain
            ApplyBackdropAtmosphere(starlight: true);

            PrepareStarlightDust(active: true);
            LimenProbeAndFakeRig.Emit("FINALE_BLACKOUT_START", "\"silence\":true");
        }

        private void ApplyBackdropAtmosphere(bool starlight)
        {
            if (atticFinaleSkyMaterial != null)
            {
                LimenPalette.ApplySkyFogToMaterial(
                    atticFinaleSkyMaterial,
                    starlight ? LimenPalette.AtticStarlightSky : LimenPalette.AtticFinaleSky);
            }

            if (giantBackdropMaterials != null)
            {
                LimenPalette.SkyFogSpec backdropSpec = starlight
                    ? LimenPalette.GiantStarlightBackdropFog
                    : LimenPalette.GiantBackdropFog;
                for (int i = 0; i < giantBackdropMaterials.Length; i++)
                {
                    if (giantBackdropMaterials[i] != null)
                    {
                        LimenPalette.ApplySkyFogToMaterial(giantBackdropMaterials[i], backdropSpec);
                    }
                }
            }
        }

        private void ExitBlackoutAndIgniteStarlight()
        {
            if (blackoutMaterial != null) blackoutMaterial.SetFloat(AlphaProp, 0.0f);
            if (blackoutOverlayQuad != null) blackoutOverlayQuad.SetActive(false);

            if (audioSynth != null)
            {
                audioSynth.SetMasterSilence(false);
                Vector3 pos = finaleCreatorHand != null ? finaleCreatorHand.position : Vector3.zero;
                audioSynth.PlayFinaleStarlightChord(pos);
            }

            if (finaleTitleCard != null) finaleTitleCard.SetActive(true);
            LimenProbeAndFakeRig.Emit("FINALE_STARLIGHT_IGNITE",
                $"\"actualBlackoutMs\":{Mathf.RoundToInt(Timeline.ActualBlackoutDuration * 1000f)}");
        }

        private void PrepareStarlightDust(bool active)
        {
            if (atticDustMotes != null) atticDustMotes.gameObject.SetActive(active);
            if (giantTwilightDust != null) giantTwilightDust.gameObject.SetActive(active);

            if (atticDustMaterial != null)
            {
                atticDustMaterial.SetColor(BaseColorProp, active ? LimenPalette.FinaleStarDustColor : LimenPalette.DustMoteColor);
                atticDustMaterial.SetFloat(PulseSpeedProp, active ? 2.8f : 0.0f);
                atticDustMaterial.SetFloat(PulseAmountProp, active ? 0.36f : 0.0f);
            }
            if (giantDustMaterial != null)
            {
                giantDustMaterial.SetColor(BaseColorProp, active ? LimenPalette.FinaleStarDustColor : LimenPalette.GiantTwilightDust);
                giantDustMaterial.SetFloat(PulseSpeedProp, active ? 2.2f : 0.0f);
                giantDustMaterial.SetFloat(PulseAmountProp, active ? 0.34f : 0.0f);
            }
        }

        private void ApplyStarlightAscentFrame(float p01)
        {
            float p = Mathf.Clamp01(p01);
            float ease = 1f - Mathf.Pow(1f - p, 2.6f);

            // Attic & twilight suspended dust motes drift gently upward as sparkling constellations/stars
            if (atticDustMotes != null)
                atticDustMotes.localPosition = _atticDustBasePos + new Vector3(0f, ease * 1.8f, 0f);
            if (giantTwilightDust != null)
                giantTwilightDust.localPosition = _giantDustBasePos + new Vector3(0f, ease * 2.4f, 0f);

            // Warm-ivory alabaster hand withdraws gracefully upward above the turned-off brass lamp,
            // rotating gently open so the sculpted palm + all 5 separated fingers float cleanly below the high ceiling!
            if (finaleCreatorHand != null)
            {
                Vector3 ascentPos = _handAscentStartPos + new Vector3(-ease * 0.80f, ease * 2.05f, -ease * 1.80f);
                ascentPos.y = Mathf.Min(ascentPos.y, 24.90f);
                finaleCreatorHand.localPosition = ascentPos;
                Quaternion targetAscentRot = Quaternion.Euler(34f, -18f, 18f);
                finaleCreatorHand.localRotation = Quaternion.Slerp(_handAscentStartRot, targetAscentRot, ease);
            }
            if (finaleCreatorHandMaterial != null)
            {
                float alphaFade = Mathf.Lerp(1.0f, 0.86f, Mathf.Clamp01((p - 0.72f) / 0.28f));
                finaleCreatorHandMaterial.SetFloat(HandAlphaScaleProp, alphaFade);
            }

            if (finaleTitleCardMaterial != null)
            {
                finaleTitleCardMaterial.SetFloat(AlphaProp, Mathf.Clamp01(p * 2.8f) * 0.96f);
            }
        }

        /// <summary>Instant hero composition for snap_finale_stars: deep midnight indigo + starlight dust + full ascending alabaster hand + title.</summary>
        public void ApplyStarlightSnapshotInstant()
        {
            CacheBases();
            Timeline.Reset();

            if (threeScaleHand != null) threeScaleHand.OverrideCreatorForLampClick = true;
            if (blackoutMaterial != null) blackoutMaterial.SetFloat(AlphaProp, 0.0f);
            if (blackoutOverlayQuad != null) blackoutOverlayQuad.SetActive(false);
            if (audioSynth != null) audioSynth.SetMasterSilence(false);

            if (giantLampLightCone != null) giantLampLightCone.SetActive(false);
            if (giantLampLightPool != null) giantLampLightPool.SetActive(false);
            if (giantLampSwayShadow != null) giantLampSwayShadow.SetActive(false);
            if (giantBrassLampMaterial != null) giantBrassLampMaterial.SetFloat(EmissionStrengthProp, 0.0f);

            ApplyBackdropAtmosphere(starlight: true);
            PrepareStarlightDust(active: true);

            if (finaleCreatorHand != null)
            {
                finaleCreatorHand.gameObject.SetActive(true);
                ComputeLampSwitchContactPose(
                    creatorHandIndexTipLocal,
                    finaleCreatorHand.localScale,
                    lampSwitchContactLocalPos,
                    out _handAscentStartPos,
                    out _handAscentStartRot);
            }

            if (finaleTitleCard != null) finaleTitleCard.SetActive(true);
            ApplyStarlightAscentFrame(0.55f); // Full sculpted palm + 5 spread fingers gracefully ascending above turned-off lamp!
        }

        public void ResetVisualsToTwilightDefault()
        {
            CacheBases();
            Timeline.Reset();
            _onBeatCompleted = null;

            if (blackoutMaterial != null) blackoutMaterial.SetFloat(AlphaProp, 0.0f);
            if (blackoutOverlayQuad != null) blackoutOverlayQuad.SetActive(false);
            if (audioSynth != null) audioSynth.SetMasterSilence(false);

            ApplyBackdropAtmosphere(starlight: false);
            if (giantLampSwayShadow != null) giantLampSwayShadow.SetActive(true);
            if (giantBrassLampMaterial != null)
                giantBrassLampMaterial.SetFloat(EmissionStrengthProp, 0.16f);

            if (atticDustMotes != null) atticDustMotes.localPosition = _atticDustBasePos;
            if (giantTwilightDust != null) giantTwilightDust.localPosition = _giantDustBasePos;
            if (atticDustMaterial != null)
            {
                atticDustMaterial.SetColor(BaseColorProp, LimenPalette.DustMoteColor);
                atticDustMaterial.SetFloat(PulseSpeedProp, 0.0f);
                atticDustMaterial.SetFloat(PulseAmountProp, 0.0f);
            }
            if (giantDustMaterial != null)
            {
                giantDustMaterial.SetColor(BaseColorProp, LimenPalette.GiantTwilightDust);
                giantDustMaterial.SetFloat(PulseSpeedProp, 0.0f);
                giantDustMaterial.SetFloat(PulseAmountProp, 0.0f);
            }
            if (finaleCreatorHandMaterial != null)
            {
                finaleCreatorHandMaterial.SetFloat(HandAlphaScaleProp, 1.0f);
            }
        }
    }
}
