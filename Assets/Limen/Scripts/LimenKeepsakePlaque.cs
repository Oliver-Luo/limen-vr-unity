using UnityEngine;

namespace Limen
{
    /// <summary>
    /// Wordless 3x2 Carved Walnut & Brass Keepsake Wall Plaque mounted on the Attic North wall.
    /// Displays 6 sculpted brass medallions (3 Worlds x 2 Cross-Vignette Variants) with ZERO text:
    /// each starts as dark recessed bronze and lights up into warm burnished gold with a chime on discovery.
    /// </summary>
    public class LimenKeepsakePlaque : MonoBehaviour
    {
        public GameObject plaqueRoot;
        public MeshRenderer[] medallionRenderers; // Length 6: indices 0..5 -> LimenVignetteId 1..6
        public Material darkBronzeMaterial;
        public Material burnishedGoldMaterial;
        public ProceduralAudioSynth audioSynth;

        private int _currentMask;
        private int _pulsingIndex = -1;
        private float _pulseTimer;

        public int CurrentMask => _currentMask;

        public void ApplyCompletedMask(int completedVignettesMask, int newlyLitIndex = -1, bool playChime = false)
        {
            _currentMask = completedVignettesMask & 0x3F;
            if (medallionRenderers == null) return;

            for (int i = 0; i < medallionRenderers.Length && i < 6; i++)
            {
                MeshRenderer mr = medallionRenderers[i];
                if (mr == null) continue;
                bool lit = (_currentMask & (1 << i)) != 0;
                mr.sharedMaterial = lit ? burnishedGoldMaterial : darkBronzeMaterial;
                mr.transform.localScale = lit ? Vector3.one * 1.04f : Vector3.one;
            }

            if (newlyLitIndex >= 0 && newlyLitIndex < 6 && medallionRenderers.Length > newlyLitIndex && medallionRenderers[newlyLitIndex] != null)
            {
                _pulsingIndex = newlyLitIndex;
                _pulseTimer = 1.4f;
                if (playChime && audioSynth != null)
                {
                    audioSynth.PlayMedallionChime(medallionRenderers[newlyLitIndex].transform.position);
                }
                LimenProbeAndFakeRig.Emit("PLAQUE_MEDALLION_LIT",
                    $"\"medallionIndex\":{newlyLitIndex},\"completedMask\":{_currentMask}");
            }
        }

        private void Update()
        {
            if (_pulsingIndex < 0 || _pulseTimer <= 0f || medallionRenderers == null || _pulsingIndex >= medallionRenderers.Length)
                return;

            _pulseTimer -= Time.deltaTime;
            MeshRenderer mr = medallionRenderers[_pulsingIndex];
            if (mr == null) return;

            if (_pulseTimer <= 0f)
            {
                mr.transform.localScale = Vector3.one * 1.04f;
                _pulsingIndex = -1;
            }
            else
            {
                float wave = Mathf.Sin((1.4f - _pulseTimer) / 1.4f * Mathf.PI);
                mr.transform.localScale = Vector3.one * (1.04f + wave * 0.16f);
            }
        }

        public bool VerifyWordlessSixGrid(out string error)
        {
            if (plaqueRoot == null)
            {
                error = "plaqueRoot is null";
                return false;
            }
            if (medallionRenderers == null || medallionRenderers.Length != 6)
            {
                error = $"Expected 6 medallions on Keepsake Plaque, found {(medallionRenderers == null ? 0 : medallionRenderers.Length)}";
                return false;
            }
            for (int i = 0; i < 6; i++)
            {
                if (medallionRenderers[i] == null)
                {
                    error = $"Plaque medallion #{i} renderer is null";
                    return false;
                }
            }
            // Enforce ZERO text components anywhere on the wordless plaque
            if (plaqueRoot.GetComponentsInChildren<TextMesh>(true).Length > 0)
            {
                error = "Wordless Keepsake Plaque must NOT contain any TextMesh components";
                return false;
            }
            var allBehaviors = plaqueRoot.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < allBehaviors.Length; i++)
            {
                if (allBehaviors[i] == null) continue;
                string typeName = allBehaviors[i].GetType().Name;
                if (typeName.IndexOf("Text", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    error = $"Wordless Keepsake Plaque contains forbidden text component '{typeName}'";
                    return false;
                }
            }

            error = null;
            return true;
        }
    }
}
