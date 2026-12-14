using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Limen
{
    /// <summary>
    /// 100% In-House Pure C# PCM Reactive Procedural Score & Spatial SFX Engine for LIMEN v2.0.
    /// Zero external licensed audio:
    ///   - Each world owns a distinct harmonic root note + 3 synthesized stems (Drone, Shimmer, Pulse)
    ///     that smoothly respond to player headSpeed (standing still quiets turbulence & blooms shimmer).
    ///   - Attic Hub hums the live harmonic chord built from worlds visited/collected;
    ///     the Finale resolves the complete radiant Dmaj9 chord.
    /// </summary>
    public class ProceduralAudioSynth : MonoBehaviour
    {
        private const int SampleRate = 22050;

        [Header("Spatial Audio Anchors (3+ per world, spatialBlend = 1.0)")]
        public AudioSource atticBedA;
        public AudioSource atticBedB;
        public AudioSource atticSfxSource;

        public AudioSource cityBedSource;
        public AudioSource cityTowerSfxSource;
        public AudioSource cityPedestalSfxSource;

        public AudioSource seaBedSource;
        public AudioSource seaMirrorSfxSource;
        public AudioSource seaStepSfxSource;

        public AudioSource backsideBedSource;
        public AudioSource backsideSlotSfxSource;
        public AudioSource backsideAmbientSfxSource;

        public AudioSource finaleSfxSource;

        // Synthesized Clips (tracked for clean disposal)
        private readonly List<AudioClip> _ownedClips = new List<AudioClip>(32);

        // 4 Worlds (Attic=0, City=1, Sea=2, Backside=3) x 3 Stems (Drone, Shimmer, Pulse)
        private readonly AudioClip[] _worldDrones = new AudioClip[4];
        private readonly AudioClip[] _worldShimmers = new AudioClip[4];
        private readonly AudioClip[] _worldPulses = new AudioClip[4];

        // Attic Hub dynamic chord voices (City fifth, Sea crystalline sus, Backside warm 3rd/7th)
        private AudioClip _hubChordCityClip;
        private AudioClip _hubChordSeaClip;
        private AudioClip _hubChordBacksideClip;

        // Pre-allocated reactive AudioSources
        private readonly AudioSource[] _droneSources = new AudioSource[4];
        private readonly AudioSource[] _shimmerSources = new AudioSource[4];
        private readonly AudioSource[] _pulseSources = new AudioSource[4];
        private AudioSource _hubChordCitySrc;
        private AudioSource _hubChordSeaSrc;
        private AudioSource _hubChordBacksideSrc;

        // One-shot harmonic SFX
        private AudioClip _sfxPortalChime;
        private AudioClip _sfxTowerRumble;
        private AudioClip[] _sfxPentatonicChimes;
        private AudioClip _sfxSeaMirrorSwell;
        private AudioClip _sfxBacksideGlitch;
        private AudioClip _sfxFinaleChord;
        private AudioClip _sfxKeepsakeEquip;
        private AudioClip _sfxVignetteMotif;
        private AudioClip _sfxCreatorEcho;
        private AudioClip _sfxLampClick;
        private AudioClip _sfxMedallionChime;
        private AudioClip[] _sfxDoor4SocketChimes;
        private AudioClip _sfxDoor4OpenChord;
        private AudioClip _sfxLampPulseBell;
        private AudioClip _sfxSeaHorizonEasterEgg;

        private int _pentatonicIndex;
        private float _duckMultiplier = 1.0f;
        private float _smoothedHeadSpeed;
        private bool _masterSilenced;
        private Coroutine _duckRoutine;

        private const float StemMasterGain = 0.24f;
        private const float SfxBaseVolume = 0.90f;

        private void Start()
        {
            SynthesizeAllClips();
            CreateAndStartReactiveSources();
        }

        private void OnDestroy()
        {
            AudioListener.volume = 1.0f;
            for (int i = 0; i < _ownedClips.Count; i++)
            {
                if (_ownedClips[i] != null) Destroy(_ownedClips[i]);
            }
            _ownedClips.Clear();
        }

        private AudioClip Track(AudioClip clip)
        {
            if (clip != null) _ownedClips.Add(clip);
            return clip;
        }

        private void SynthesizeAllClips()
        {
            // World 0 · Attic Hub (Root D3 = 146.83 Hz — warm home tonic)
            _worldDrones[0]   = Track(CreateStemClip("LIMEN_Attic_Drone",   16.0f, new[] { 146.83f, 293.66f }, StemKind.Drone,   0.16f, 11));
            _worldShimmers[0] = Track(CreateStemClip("LIMEN_Attic_Shimmer", 19.0f, new[] { 587.33f, 739.99f, 880.00f }, StemKind.Shimmer, 0.10f, 13));
            _worldPulses[0]   = Track(CreateStemClip("LIMEN_Attic_Pulse",   12.0f, new[] { 220.00f, 293.66f }, StemKind.Pulse,   0.10f, 17));

            // World 1 · Colossus City (Root D2/D3 = 146.83 Hz — architectural open fifths)
            _worldDrones[1]   = Track(CreateStemClip("LIMEN_City_Drone",    17.0f, new[] { 73.42f, 146.83f, 220.00f }, StemKind.Drone,   0.18f, 23));
            _worldShimmers[1] = Track(CreateStemClip("LIMEN_City_Shimmer",  19.0f, new[] { 440.00f, 587.33f, 880.00f }, StemKind.Shimmer, 0.11f, 29));
            _worldPulses[1]   = Track(CreateStemClip("LIMEN_City_Pulse",    13.0f, new[] { 146.83f, 220.00f, 293.66f }, StemKind.Pulse,   0.12f, 31));

            // World 2 · Still Sea (Root A2 = 110.00 Hz — nocturnal crystalline harmonics)
            _worldDrones[2]   = Track(CreateStemClip("LIMEN_Sea_Drone",     19.0f, new[] { 110.00f, 164.81f, 220.00f }, StemKind.Drone,   0.17f, 37));
            _worldShimmers[2] = Track(CreateStemClip("LIMEN_Sea_Shimmer",   23.0f, new[] { 440.00f, 659.25f, 987.77f, 1174.66f }, StemKind.Shimmer, 0.13f, 41));
            _worldPulses[2]   = Track(CreateStemClip("LIMEN_Sea_Pulse",     11.0f, new[] { 164.81f, 246.94f }, StemKind.Pulse,   0.13f, 43));

            // World 3 · The Backside (Root F#3 = 185.00 Hz — analog studio hum & modular pulse)
            _worldDrones[3]   = Track(CreateStemClip("LIMEN_Back_Drone",    16.0f, new[] { 185.00f, 277.18f }, StemKind.Drone,   0.15f, 47));
            _worldShimmers[3] = Track(CreateStemClip("LIMEN_Back_Shimmer",  17.0f, new[] { 554.37f, 739.99f, 1108.73f }, StemKind.Shimmer, 0.10f, 53));
            _worldPulses[3]   = Track(CreateStemClip("LIMEN_Back_Pulse",    10.0f, new[] { 185.00f, 369.99f }, StemKind.Pulse,   0.11f, 59));

            // Attic Hub Dynamic Chord Voices (unlocked progressively as each door is visited/solved!)
            _hubChordCityClip     = Track(CreateStemClip("LIMEN_HubChord_City", 17.0f, new[] { 220.00f, 440.00f }, StemKind.Drone,   0.14f, 61)); // A (5th)
            _hubChordSeaClip      = Track(CreateStemClip("LIMEN_HubChord_Sea",  19.0f, new[] { 329.63f, 659.25f }, StemKind.Shimmer, 0.12f, 67)); // E (9th)
            _hubChordBacksideClip = Track(CreateStemClip("LIMEN_HubChord_Back", 21.0f, new[] { 369.99f, 554.37f }, StemKind.Drone,   0.12f, 71)); // F# + C# (maj7)

            // 3-layer harmonic one-shot SFX
            _sfxPortalChime = Track(CreateThreeLayerSfx("LIMEN_PortalChime", 2.4f, new[] { 293.66f, 440.00f, 587.33f, 739.99f }, 0.015f, 0.35f, false));
            _sfxTowerRumble = Track(CreateTowerRumbleSfx("LIMEN_TowerRumble", 5.8f));

            float[] penta = { 587.33f, 659.25f, 739.99f, 880.00f, 987.77f, 1174.66f };
            _sfxPentatonicChimes = new AudioClip[penta.Length];
            for (int i = 0; i < penta.Length; i++)
            {
                _sfxPentatonicChimes[i] = Track(CreateThreeLayerSfx(
                    $"LIMEN_Penta_{i}", 1.6f,
                    new[] { penta[i], penta[i] * 1.5f, penta[i] * 2.0f },
                    0.008f, 0.24f, false));
            }

            _sfxSeaMirrorSwell = Track(CreateThreeLayerSfx("LIMEN_SeaMirrorSwell", 3.8f, new[] { 220.00f, 329.63f, 440.00f, 659.25f, 880.00f }, 0.22f, 0.55f, false));
            _sfxBacksideGlitch = Track(CreateThreeLayerSfx("LIMEN_BacksideGlitch", 1.4f, new[] { 369.99f, 493.88f, 554.37f, 739.99f }, 0.004f, 0.18f, true));
            _sfxFinaleChord    = Track(CreateThreeLayerSfx("LIMEN_FinaleChord",    7.0f, new[] { 146.83f, 220.00f, 293.66f, 369.99f, 440.00f, 587.33f, 659.25f, 739.99f }, 0.35f, 0.72f, false));
            _sfxKeepsakeEquip  = Track(CreateThreeLayerSfx("LIMEN_KeepsakeEquip",  1.3f, new[] { 440.00f, 659.25f, 880.00f }, 0.006f, 0.25f, false));
            _sfxVignetteMotif  = Track(CreateThreeLayerSfx("LIMEN_VignetteMotif",  3.6f, new[] { 293.66f, 369.99f, 440.00f, 554.37f, 659.25f }, 0.12f, 0.50f, false));
            _sfxCreatorEcho    = Track(CreateThreeLayerSfx("LIMEN_CreatorEcho",    3.0f, new[] { 146.83f, 293.66f, 554.37f, 659.25f }, 0.16f, 0.58f, false));
            _sfxLampClick      = Track(CreateThreeLayerSfx("LIMEN_LampSwitchClick", 0.28f, new[] { 980.0f, 1840.0f }, 0.002f, 0.08f, true));
            _sfxMedallionChime = Track(CreateThreeLayerSfx("LIMEN_MedallionChime",  2.4f, new[] { 587.33f, 880.00f, 1174.66f, 1479.98f }, 0.005f, 0.42f, false));

            // Door 4 rising 7-note pentatonic socket ignition chimes (D4 -> E4 -> F#4 -> A4 -> B4 -> D5 -> F#5)
            float[] d4Notes = { 293.66f, 329.63f, 369.99f, 440.00f, 493.88f, 587.33f, 739.99f };
            _sfxDoor4SocketChimes = new AudioClip[d4Notes.Length];
            for (int i = 0; i < d4Notes.Length; i++)
            {
                _sfxDoor4SocketChimes[i] = Track(CreateThreeLayerSfx(
                    $"LIMEN_Door4Socket_{i}", 1.9f,
                    new[] { d4Notes[i], d4Notes[i] * 1.5f, d4Notes[i] * 2.0f },
                    0.006f, 0.36f, false));
            }
            _sfxDoor4OpenChord = Track(CreateThreeLayerSfx(
                "LIMEN_Door4OpenChord", 4.6f,
                new[] { 146.83f, 220.00f, 293.66f, 369.99f, 493.88f, 587.33f, 880.00f },
                0.18f, 0.65f, false));
            _sfxLampPulseBell = Track(CreateThreeLayerSfx(
                "LIMEN_LampPulseBell", 1.8f,
                new[] { 659.25f, 987.77f, 1318.51f },
                0.005f, 0.38f, false));

            // Still Sea horizon offline pentatonic echo motif (C4-D4-E4-G4-A4-C5)
            _sfxSeaHorizonEasterEgg = Track(CreatePentatonicArpeggioClip(
                "LIMEN_SeaHorizonMotif",
                new[] { 261.63f, 293.66f, 329.63f, 392.00f, 440.00f, 523.25f },
                stepSec: 0.42f, tailSec: 1.8f));
        }

        private void CreateAndStartReactiveSources()
        {
            AudioSource[] worldAnchors = { atticBedA, cityBedSource, seaBedSource, backsideBedSource };

            for (int w = 0; w < 4; w++)
            {
                Transform parent = worldAnchors[w] != null ? worldAnchors[w].transform : transform;
                _droneSources[w]   = CreateLoopSource($"Score_W{w}_Drone", parent, _worldDrones[w], w == 0 ? StemMasterGain : 0f, spatial: false);
                _shimmerSources[w] = CreateLoopSource($"Score_W{w}_Shimmer", parent, _worldShimmers[w], 0f, spatial: false);
                _pulseSources[w]   = CreateLoopSource($"Score_W{w}_Pulse", parent, _worldPulses[w], 0f, spatial: false);
            }

            Transform hubParent = atticBedB != null ? atticBedB.transform : transform;
            _hubChordCitySrc     = CreateLoopSource("Score_HubChord_City", hubParent, _hubChordCityClip, 0f, spatial: false);
            _hubChordSeaSrc      = CreateLoopSource("Score_HubChord_Sea", hubParent, _hubChordSeaClip, 0f, spatial: false);
            _hubChordBacksideSrc = CreateLoopSource("Score_HubChord_Back", hubParent, _hubChordBacksideClip, 0f, spatial: false);
        }

        private static AudioSource CreateLoopSource(string name, Transform parent, AudioClip clip, float initialVol, bool spatial)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = spatial ? 1.0f : 0.0f;
            src.volume = initialVol;
            if (clip != null)
            {
                src.Play();
                if (initialVol <= 0.0005f) src.Pause();
            }
            return src;
        }

        /// <summary>
        /// Drives the live reactive procedural score every frame with zero heap allocations.
        /// Standing still quiets Pulse turbulence and blooms crystalline Shimmer harmonics;
        /// Attic Hub builds a live chord from visited worlds; Finale resolves the full chord.
        /// </summary>
        public void SetMasterSilence(bool silent)
        {
            _masterSilenced = silent;
            AudioListener.volume = silent ? 0.0f : 1.0f;
            if (silent)
            {
                for (int w = 0; w < 4; w++)
                {
                    SilenceAndPause(_droneSources[w]);
                    SilenceAndPause(_shimmerSources[w]);
                    SilenceAndPause(_pulseSources[w]);
                }
                SilenceAndPause(_hubChordCitySrc);
                SilenceAndPause(_hubChordSeaSrc);
                SilenceAndPause(_hubChordBacksideSrc);
            }
        }

        public void UpdateReactiveScore(
            LimenWorldId activeWorld,
            float headSpeed,
            bool cityVisited,
            bool seaVisited,
            bool backsideVisited,
            bool finaleResolved,
            bool vignetteActive,
            float dt)
        {
            if (_masterSilenced) return;
            float safeDt = Mathf.Clamp(dt, 0.001f, 0.1f);
            _smoothedHeadSpeed = Mathf.Lerp(_smoothedHeadSpeed, Mathf.Clamp(headSpeed, 0f, 3.0f), safeDt * 3.5f);

            // Calmness = 1.0 when completely still, drops smoothly toward 0 when moving quickly
            float stillness = Mathf.Exp(-_smoothedHeadSpeed * 5.2f);
            float motionEnergy = 1.0f - stillness;

            int activeIdx = Mathf.Clamp((int)activeWorld, 0, 3);
            float fadeRate = safeDt * 2.4f;

            for (int w = 0; w < 4; w++)
            {
                bool isCurrent = (w == activeIdx);
                float targetDrone = 0f;
                float targetShimmer = 0f;
                float targetPulse = 0f;

                if (isCurrent)
                {
                    float vigBoost = vignetteActive ? 1.18f : 1.0f;
                    targetDrone = StemMasterGain * _duckMultiplier * vigBoost;

                    // Still Sea has heightened stillness-to-shimmer contrast: standing still blooms pure harmonics!
                    float shimmerCurve = (w == (int)LimenWorldId.StillSea) ? Mathf.Pow(stillness, 0.85f) : (0.32f + 0.68f * stillness);
                    float pulseCurve = (w == (int)LimenWorldId.StillSea) ? Mathf.Pow(motionEnergy, 0.8f) : (0.18f + 0.82f * motionEnergy);

                    if (finaleResolved && w == 0)
                    {
                        shimmerCurve = 1.0f;
                        pulseCurve = 0.25f;
                    }

                    targetShimmer = StemMasterGain * 0.92f * shimmerCurve * _duckMultiplier * vigBoost;
                    targetPulse = StemMasterGain * 0.78f * pulseCurve * _duckMultiplier;
                }

                LerpVolume(_droneSources[w], targetDrone, fadeRate);
                LerpVolume(_shimmerSources[w], targetShimmer, fadeRate);
                LerpVolume(_pulseSources[w], targetPulse, fadeRate);
            }

            // Attic Hub harmonic chord grows with visited worlds and resolves radiantly in Finale
            bool inAttic = (activeWorld == LimenWorldId.Attic);
            float chordGain = StemMasterGain * (finaleResolved ? 0.88f : 0.62f) * _duckMultiplier;
            LerpVolume(_hubChordCitySrc,     inAttic && (cityVisited || finaleResolved) ? chordGain : 0f, fadeRate);
            LerpVolume(_hubChordSeaSrc,      inAttic && (seaVisited || finaleResolved) ? chordGain * (0.55f + 0.45f * stillness) : 0f, fadeRate);
            LerpVolume(_hubChordBacksideSrc, inAttic && (backsideVisited || finaleResolved) ? chordGain : 0f, fadeRate);
        }

        private static void SilenceAndPause(AudioSource src)
        {
            if (src == null) return;
            src.volume = 0f;
            if (src.isPlaying) src.Pause();
        }

        private static void LerpVolume(AudioSource src, float target, float step)
        {
            if (src == null) return;
            if (target > 0.0005f)
            {
                if (!src.isPlaying && src.clip != null) src.UnPause();
                src.volume = Mathf.Lerp(src.volume, target, Mathf.Clamp01(step));
            }
            else
            {
                float next = Mathf.Lerp(src.volume, 0f, Mathf.Clamp01(step));
                if (next <= 0.0005f)
                {
                    src.volume = 0f;
                    if (src.isPlaying) src.Pause();
                }
                else
                {
                    src.volume = next;
                }
            }
        }

        /// <summary>Ducks reactive stems by -12dB over 0.6s before signature set-pieces, then smoothly restores.</summary>
        public void DuckBedsForSetPiece(float holdSeconds)
        {
            if (_duckRoutine != null) StopCoroutine(_duckRoutine);
            _duckRoutine = StartCoroutine(DuckRoutine(holdSeconds));
        }

        private IEnumerator DuckRoutine(float holdSeconds)
        {
            const float fadeOut = 0.6f;
            const float fadeIn = 1.6f;
            float t = 0f;
            while (t < fadeOut)
            {
                t += Time.deltaTime;
                _duckMultiplier = Mathf.Lerp(1.0f, 0.25f, Mathf.Clamp01(t / fadeOut));
                yield return null;
            }
            _duckMultiplier = 0.25f;
            yield return new WaitForSeconds(holdSeconds);

            t = 0f;
            while (t < fadeIn)
            {
                t += Time.deltaTime;
                _duckMultiplier = Mathf.Lerp(0.25f, 1.0f, Mathf.Clamp01(t / fadeIn));
                yield return null;
            }
            _duckMultiplier = 1.0f;
            _duckRoutine = null;
        }

        public void PlayPortalChime(Vector3 worldPos)
        {
            PlayAtSource(atticSfxSource, _sfxPortalChime, worldPos, SfxBaseVolume * 0.85f);
        }

        public void PlayKeepsakeEquip(Vector3 worldPos)
        {
            PlayAtSource(atticSfxSource, _sfxKeepsakeEquip, worldPos, SfxBaseVolume * 0.82f);
        }

        public void PlayVignetteMotif(LimenVignetteId id, Vector3 worldPos)
        {
            DuckBedsForSetPiece(3.0f);
            AudioSource target = atticSfxSource;
            if (id == LimenVignetteId.CityWithMirrorShard || id == LimenVignetteId.CityWithMagentaCube)
                target = cityPedestalSfxSource != null ? cityPedestalSfxSource : atticSfxSource;
            else if (id == LimenVignetteId.SeaWithTowerLamp || id == LimenVignetteId.SeaWithMagentaCube)
                target = seaMirrorSfxSource != null ? seaMirrorSfxSource : atticSfxSource;
            else if (id == LimenVignetteId.BacksideWithTowerLamp || id == LimenVignetteId.BacksideWithMirrorShard)
                target = backsideSlotSfxSource != null ? backsideSlotSfxSource : atticSfxSource;

            PlayAtSource(target, _sfxVignetteMotif, worldPos, SfxBaseVolume * 0.88f);
        }

        public void PlayCreatorEchoChime(Vector3 worldPos)
        {
            PlayAtSource(finaleSfxSource != null ? finaleSfxSource : atticSfxSource, _sfxCreatorEcho, worldPos, SfxBaseVolume * 0.86f);
        }

        public void PlayLampSwitchClick(Vector3 worldPos)
        {
            PlayAtSource(finaleSfxSource != null ? finaleSfxSource : atticSfxSource, _sfxLampClick, worldPos, SfxBaseVolume * 0.94f);
        }

        public void PlayMedallionChime(Vector3 worldPos)
        {
            PlayAtSource(atticSfxSource, _sfxMedallionChime, worldPos, SfxBaseVolume * 0.86f);
        }

        public void PlayDoor4SocketChime(int socketIndex, Vector3 worldPos)
        {
            if (_sfxDoor4SocketChimes == null || _sfxDoor4SocketChimes.Length == 0) return;
            int idx = Mathf.Clamp(socketIndex, 0, _sfxDoor4SocketChimes.Length - 1);
            PlayAtSource(atticSfxSource, _sfxDoor4SocketChimes[idx], worldPos, SfxBaseVolume * 0.84f);
        }

        public void PlayDoor4OpenChord(Vector3 worldPos)
        {
            DuckBedsForSetPiece(4.4f);
            PlayAtSource(atticSfxSource, _sfxDoor4OpenChord, worldPos, SfxBaseVolume * 0.92f);
        }

        public void PlayLampPulseBell(Vector3 worldPos)
        {
            PlayAtSource(atticSfxSource, _sfxLampPulseBell, worldPos, SfxBaseVolume * 0.78f);
        }

        public void PlaySeaHorizonPentatonicMotif(Vector3 worldPos)
        {
            PlayAtSource(seaMirrorSfxSource != null ? seaMirrorSfxSource : atticSfxSource, _sfxSeaHorizonEasterEgg, worldPos, SfxBaseVolume * 0.62f);
        }

        public void PlayFinaleStarlightChord(Vector3 worldPos)
        {
            PlayAtSource(finaleSfxSource != null ? finaleSfxSource : atticSfxSource, _sfxFinaleChord, worldPos, SfxBaseVolume * 0.95f);
        }

        public void PlayPentatonicAscent(Vector3 worldPos)
        {
            if (_sfxPentatonicChimes == null || _sfxPentatonicChimes.Length == 0) return;
            AudioClip clip = _sfxPentatonicChimes[_pentatonicIndex % _sfxPentatonicChimes.Length];
            _pentatonicIndex++;
            PlayAtSource(cityPedestalSfxSource != null ? cityPedestalSfxSource : atticSfxSource, clip, worldPos, SfxBaseVolume * 0.88f);
        }

        public void PlayTowerRiseSetPiece()
        {
            DuckBedsForSetPiece(6.8f);
            PlayAtSource(cityTowerSfxSource, _sfxTowerRumble, cityTowerSfxSource != null ? cityTowerSfxSource.transform.position : Vector3.zero, SfxBaseVolume);
        }

        public void PlaySeaMirrorBloom()
        {
            DuckBedsForSetPiece(4.2f);
            PlayAtSource(seaMirrorSfxSource, _sfxSeaMirrorSwell, seaMirrorSfxSource != null ? seaMirrorSfxSource.transform.position : Vector3.zero, SfxBaseVolume);
        }

        public void PlaySteppingStoneChime(Vector3 worldPos)
        {
            if (_sfxPentatonicChimes == null || _sfxPentatonicChimes.Length == 0) return;
            AudioClip clip = _sfxPentatonicChimes[_pentatonicIndex % _sfxPentatonicChimes.Length];
            _pentatonicIndex++;
            PlayAtSource(seaStepSfxSource != null ? seaStepSfxSource : seaMirrorSfxSource, clip, worldPos, SfxBaseVolume * 0.72f);
        }

        public void PlayBacksideCompile(Vector3 worldPos)
        {
            PlayAtSource(backsideSlotSfxSource, _sfxBacksideGlitch, worldPos, SfxBaseVolume * 0.90f);
        }

        public void PlayFinaleFoldOut()
        {
            DuckBedsForSetPiece(8.5f);
            PlayAtSource(finaleSfxSource, _sfxFinaleChord, finaleSfxSource != null ? finaleSfxSource.transform.position : Vector3.zero, SfxBaseVolume);
        }

        private static void PlayAtSource(AudioSource src, AudioClip clip, Vector3 pos, float vol)
        {
            if (src == null || clip == null) return;
            src.transform.position = pos;
            src.spatialBlend = 1.0f;
            src.PlayOneShot(clip, vol);
        }

        private enum StemKind { Drone, Shimmer, Pulse }

        private static AudioClip CreateStemClip(string name, float durationSec, float[] freqs, StemKind kind, float gain, int seed)
        {
            int count = Mathf.RoundToInt(SampleRate * durationSec);
            float[] data = new float[count];
            var rng = new System.Random(seed);
            float[] phases = new float[freqs.Length];
            float[] snapped = new float[freqs.Length];

            for (int f = 0; f < freqs.Length; f++)
            {
                phases[f] = (float)rng.NextDouble() * Mathf.PI * 2f;
                int cycles = Mathf.Max(1, Mathf.RoundToInt(freqs[f] * durationSec));
                snapped[f] = cycles / durationSec;
            }

            float slowLfo = 2f / durationSec;
            float shimmerLfo = 5f / durationSec;
            float pulseRate = Mathf.Max(1f, Mathf.Round(durationSec * 1.5f)) / durationSec; // Seamless integer pulses!

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float env = 1.0f;
                if (kind == StemKind.Drone)
                {
                    env = 0.78f + 0.22f * Mathf.Sin(2f * Mathf.PI * slowLfo * t);
                }
                else if (kind == StemKind.Shimmer)
                {
                    env = 0.60f + 0.40f * Mathf.Sin(2f * Mathf.PI * shimmerLfo * t + 0.8f);
                }
                else
                {
                    // Gentle rhythmic pulse envelope
                    float cyc = (t * pulseRate) % 1.0f;
                    env = Mathf.Pow(Mathf.Sin(cyc * Mathf.PI), 2.4f);
                }

                float sample = 0f;
                for (int f = 0; f < snapped.Length; f++)
                {
                    float w = 1.0f / (1.0f + f * 0.45f);
                    sample += Mathf.Sin(2f * Mathf.PI * snapped[f] * t + phases[f]) * w;
                }

                data[i] = Mathf.Clamp((sample / Mathf.Max(1f, freqs.Length * 0.7f)) * gain * env, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateThreeLayerSfx(string name, float durationSec, float[] harmonics, float attackSec, float tailMix, bool crispGlitch)
        {
            int count = Mathf.RoundToInt(SampleRate * durationSec);
            float[] dry = new float[count];

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float env = t < attackSec
                    ? (t / Mathf.Max(attackSec, 0.001f))
                    : Mathf.Exp(-(t - attackSec) * (crispGlitch ? 4.2f : 1.75f));

                float transient = Mathf.Exp(-t * (crispGlitch ? 140f : 75f))
                    * Mathf.Sin(2f * Mathf.PI * (crispGlitch ? 1680f : 1240f) * t)
                    * (crispGlitch ? 0.35f : 0.18f);

                float body = 0f;
                for (int h = 0; h < harmonics.Length; h++)
                {
                    float freq = harmonics[h];
                    float w = 1.0f / (1.0f + h * 0.55f);
                    float s = Mathf.Sin(2f * Mathf.PI * freq * t);
                    if (crispGlitch && h == 0) s = Mathf.Sign(s) * 0.4f + s * 0.6f;
                    body += s * w;
                }
                body = (body / Mathf.Max(1f, harmonics.Length * 0.65f)) * env;
                dry[i] = transient + body * 0.72f;
            }

            int[] tapDelays = { (int)(0.047f * SampleRate), (int)(0.089f * SampleRate), (int)(0.143f * SampleRate), (int)(0.211f * SampleRate) };
            float[] tapGains = { 0.42f, 0.31f, 0.22f, 0.14f };
            float[] wet = new float[count];

            for (int i = 0; i < count; i++)
            {
                float s = dry[i];
                float tail = 0f;
                for (int k = 0; k < tapDelays.Length; k++)
                {
                    int src = i - tapDelays[k];
                    if (src >= 0) tail += (dry[src] + wet[src] * 0.32f) * tapGains[k];
                }
                float endFade = Mathf.Clamp01((count - i) / (0.08f * SampleRate));
                wet[i] = Mathf.Clamp((s + tail * tailMix) * endFade, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(wet, 0);
            return clip;
        }

        private static AudioClip CreateTowerRumbleSfx(string name, float durationSec)
        {
            int count = Mathf.RoundToInt(SampleRate * durationSec);
            float[] data = new float[count];
            var rng = new System.Random(101);
            float lp = 0f;

            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float normT = t / durationSec;
                float env = Mathf.Sin(Mathf.PI * Mathf.Pow(normT, 0.72f));
                float subFreq = Mathf.Lerp(48f, 73.42f, normT);
                float sub = Mathf.Sin(2f * Mathf.PI * subFreq * t) * 0.48f
                          + Mathf.Sin(2f * Mathf.PI * subFreq * 1.5f * t) * 0.24f;

                float white = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = lp * 0.94f + white * 0.06f;

                float chimeEnv = Mathf.Clamp01((normT - 0.52f) / 0.25f) * Mathf.Exp(-Mathf.Max(0f, normT - 0.74f) * 6f);
                float chime = (Mathf.Sin(2f * Mathf.PI * 587.33f * t) + Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.6f) * 0.22f * chimeEnv;

                float endFade = Mathf.Clamp01((count - i) / (0.12f * SampleRate));
                data[i] = Mathf.Clamp((sub + lp * 0.65f + chime) * env * endFade, -0.95f, 0.95f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreatePentatonicArpeggioClip(string name, float[] notes, float stepSec, float tailSec)
        {
            float totalSec = notes.Length * stepSec + tailSec;
            int count = Mathf.RoundToInt(SampleRate * totalSec);
            float[] data = new float[count];

            for (int n = 0; n < notes.Length; n++)
            {
                float startT = n * stepSec;
                int startIdx = Mathf.RoundToInt(startT * SampleRate);
                float freq = notes[n];
                int noteSamples = Mathf.Min(count - startIdx, Mathf.RoundToInt((tailSec + 0.6f) * SampleRate));

                for (int j = 0; j < noteSamples; j++)
                {
                    float lt = (float)j / SampleRate;
                    float env = lt < 0.015f ? (lt / 0.015f) : Mathf.Exp(-(lt - 0.015f) * 2.1f);
                    float s = (Mathf.Sin(2f * Mathf.PI * freq * lt) * 0.65f
                             + Mathf.Sin(2f * Mathf.PI * freq * 2.0f * lt) * 0.25f
                             + Mathf.Sin(2f * Mathf.PI * freq * 3.0f * lt) * 0.10f) * env * 0.42f;
                    data[startIdx + j] = Mathf.Clamp(data[startIdx + j] + s, -0.92f, 0.92f);
                }
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
