using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Limen
{
    public enum LimenWorldId
    {
        Attic = 0,
        ColossusCity = 1,
        StillSea = 2,
        Backside = 3
    }

    [Serializable]
    public class WorldMaterialGroup
    {
        public GameObject worldRoot;
        public Material[] opaqueMaterials;
        public Material[] skyMaterials;
        public Material[] starfieldMaterials;
        public Material[] depthPrepassMaterials;
        public Material[] transparentMaterials;
    }

    [Serializable]
    public class PortalGate
    {
        public string gateName;
        public LimenWorldId targetWorld;
        public Transform portalPlane;        // Forward (+Z) points INTO targetWorld from Attic
        public GameObject forwardMaskRoot;   // Active when in Attic (writes targetWorld Stencil Ref)
        public GameObject returnMaskRoot;    // Active when in targetWorld (writes Stencil Ref 4 for Attic)
        public float halfWidth = 0.62f;
        public float height = 2.25f;
        public bool enterFromRear;           // True for Door 3 (walk behind Door 3 to enter Backside!)
    }

    /// <summary>
    /// Orchestrates Single-Pass Instanced Stereo Stencil Portals across Attic and 3 micro-worlds.
    /// Switches active world seamlessly on HMD threshold plane crossing and flips the doorway
    /// behind the player into a Return Portal (Stencil Ref 4) looking back into the Attic.
    /// </summary>
    public class LimenPortalController : MonoBehaviour
    {
        private const int ReturnAtticStencilRef = 4;
        private static readonly int StencilRefProp = Shader.PropertyToID("_StencilRef");
        private static readonly int StencilCompProp = Shader.PropertyToID("_StencilComp");

        [Header("Camera & Worlds")]
        public Transform hmdCamera;
        public WorldMaterialGroup atticGroup;
        public WorldMaterialGroup cityGroup;
        public WorldMaterialGroup seaGroup;
        public WorldMaterialGroup backsideGroup;

        [Header("Portal Gates")]
        public PortalGate door1City;
        public PortalGate door2Sea;
        public PortalGate door3Backside;

        [Header("Audio Hook")]
        public ProceduralAudioSynth audioSynth;

        public LimenWorldId ActiveWorld { get; private set; } = LimenWorldId.Attic;
        public event Action<LimenWorldId, LimenWorldId> OnWorldChanged;

        private float _lastTransitionTime = -10f;
        private Vector3 _prevHmdPos;
        private bool _hasPrevPos;

        private void Awake()
        {
            ApplyWorldStencilState(LimenWorldId.Attic);
        }

        private void Start()
        {
            if (hmdCamera == null && Camera.main != null)
            {
                hmdCamera = Camera.main.transform;
            }
            if (hmdCamera != null)
            {
                _prevHmdPos = hmdCamera.position;
                _hasPrevPos = true;
            }
        }

        private void LateUpdate()
        {
            if (hmdCamera == null) return;
            Vector3 curPos = hmdCamera.position;

            if (!_hasPrevPos)
            {
                _prevHmdPos = curPos;
                _hasPrevPos = true;
                return;
            }

            if (Time.time - _lastTransitionTime > 0.65f)
            {
                CheckPortalCrossings(_prevHmdPos, curPos);
            }

            _prevHmdPos = curPos;
        }

        private void CheckPortalCrossings(Vector3 prevWorldPos, Vector3 curWorldPos)
        {
            if (ActiveWorld == LimenWorldId.Attic)
            {
                if (TryCheckGateCrossing(door1City, prevWorldPos, curWorldPos, enteringTarget: true))
                    SetActiveWorld(LimenWorldId.ColossusCity, true);
                else if (TryCheckGateCrossing(door2Sea, prevWorldPos, curWorldPos, enteringTarget: true))
                    SetActiveWorld(LimenWorldId.StillSea, true);
                else if (TryCheckGateCrossing(door3Backside, prevWorldPos, curWorldPos, enteringTarget: true))
                    SetActiveWorld(LimenWorldId.Backside, true);
            }
            else
            {
                PortalGate activeGate = GetGateForWorld(ActiveWorld);
                if (activeGate != null && TryCheckGateCrossing(activeGate, prevWorldPos, curWorldPos, enteringTarget: false))
                {
                    SetActiveWorld(LimenWorldId.Attic, true);
                }
            }
        }

        private static bool TryCheckGateCrossing(PortalGate gate, Vector3 prevWorldPos, Vector3 curWorldPos, bool enteringTarget)
        {
            if (gate == null || gate.portalPlane == null) return false;

            Vector3 prevLocal = gate.portalPlane.InverseTransformPoint(prevWorldPos);
            Vector3 curLocal = gate.portalPlane.InverseTransformPoint(curWorldPos);

            // Must stay within doorframe aperture bounds
            if (Mathf.Abs(curLocal.x) > gate.halfWidth || curLocal.y < -0.1f || curLocal.y > gate.height + 0.15f)
                return false;

            // Near-plane margin prevents clipping into the flat stencil quad before transition
            const float margin = 0.06f;
            if (enteringTarget)
            {
                // Crossing from negative Z (outside/Attic) to positive Z (into world)
                return prevLocal.z < -margin && curLocal.z >= -margin;
            }
            else
            {
                // Returning from positive Z (inside world) back to negative Z (Attic)
                return prevLocal.z > margin && curLocal.z <= margin;
            }
        }

        public PortalGate GetGateForWorld(LimenWorldId world)
        {
            switch (world)
            {
                case LimenWorldId.ColossusCity: return door1City;
                case LimenWorldId.StillSea: return door2Sea;
                case LimenWorldId.Backside: return door3Backside;
                default: return null;
            }
        }

        /// <summary>Switches active world immediately, updates all stencil refs/renderQueues, and fires telemetry.</summary>
        public void SetActiveWorld(LimenWorldId nextWorld, bool playSfx = false)
        {
            LimenWorldId prev = ActiveWorld;
            if (prev == nextWorld && Time.frameCount > 2) return;

            ActiveWorld = nextWorld;
            _lastTransitionTime = Time.time;
            ApplyWorldStencilState(nextWorld);

            if (playSfx && audioSynth != null && hmdCamera != null)
            {
                audioSynth.PlayPortalChime(hmdCamera.position);
            }

            if (nextWorld == LimenWorldId.ColossusCity)
                LimenProbeAndFakeRig.Emit("DOOR1_ENTERED", "\"world\":\"colossus_city\"");
            else if (nextWorld == LimenWorldId.Backside)
                LimenProbeAndFakeRig.Emit("BACKSIDE_ENTERED", "\"world\":\"backside\"");

            OnWorldChanged?.Invoke(prev, nextWorld);
        }

        /// <summary>Deterministic state switcher for Editor verification tests (bypasses Time.frameCount guard).</summary>
        public void ForceWorldStateForVerification(LimenWorldId world)
        {
            ActiveWorld = world;
            ApplyWorldStencilState(world);
        }

        private void ApplyWorldStencilState(LimenWorldId active)
        {
            bool inAttic = (active == LimenWorldId.Attic);

            // Enable/disable world roots so inactive worlds cost zero draw calls
            SetGroupActive(atticGroup, true);
            SetGroupActive(cityGroup, inAttic || active == LimenWorldId.ColossusCity);
            SetGroupActive(seaGroup, inAttic || active == LimenWorldId.StillSea);
            SetGroupActive(backsideGroup, inAttic || active == LimenWorldId.Backside);

            // Configure portal masks (forward masks in Attic; return mask inside active world)
            ConfigureGateMasks(door1City, inAttic, active == LimenWorldId.ColossusCity);
            ConfigureGateMasks(door2Sea, inAttic, active == LimenWorldId.StillSea);
            ConfigureGateMasks(door3Backside, inAttic, active == LimenWorldId.Backside);

            if (inAttic)
            {
                ConfigureGroupFullScreen(atticGroup, keepTransparentsAlways: true);
                ConfigureGroupPortalMasked(cityGroup, 1);
                ConfigureGroupPortalMasked(seaGroup, 2);
                ConfigureGroupPortalMasked(backsideGroup, 3);
            }
            else
            {
                // Attic renders behind the Return Portal (Stencil Ref 4)
                ConfigureGroupPortalMasked(atticGroup, ReturnAtticStencilRef);

                if (active == LimenWorldId.ColossusCity) ConfigureGroupFullScreen(cityGroup, keepTransparentsAlways: false);
                else if (active == LimenWorldId.StillSea) ConfigureGroupFullScreen(seaGroup, keepTransparentsAlways: false);
                else if (active == LimenWorldId.Backside) ConfigureGroupFullScreen(backsideGroup, keepTransparentsAlways: false);
            }
        }

        private static void SetGroupActive(WorldMaterialGroup g, bool active)
        {
            if (g != null && g.worldRoot != null)
            {
                g.worldRoot.SetActive(active);
            }
        }

        private static void ConfigureGateMasks(PortalGate gate, bool enableForward, bool enableReturn)
        {
            if (gate == null) return;
            if (gate.forwardMaskRoot != null) gate.forwardMaskRoot.SetActive(enableForward);
            if (gate.returnMaskRoot != null) gate.returnMaskRoot.SetActive(enableReturn);
        }

        private static void ConfigureGroupFullScreen(WorldMaterialGroup g, bool keepTransparentsAlways)
        {
            if (g == null) return;
            SetMaterialGroupState(g.opaqueMaterials, 0, CompareFunction.Always, 2000);
            SetMaterialGroupState(g.skyMaterials, 0, CompareFunction.Equal, 2030);
            SetMaterialGroupState(g.starfieldMaterials, 0, CompareFunction.Equal, 2035);
            SetMaterialGroupState(g.depthPrepassMaterials, 0, CompareFunction.Equal, 2995);
            SetMaterialGroupState(
                g.transparentMaterials,
                0,
                keepTransparentsAlways ? CompareFunction.Always : CompareFunction.Equal,
                3000);
        }

        private static void ConfigureGroupPortalMasked(WorldMaterialGroup g, int stencilRef)
        {
            if (g == null) return;
            SetMaterialGroupState(g.opaqueMaterials, stencilRef, CompareFunction.Equal, 2020);
            SetMaterialGroupState(g.skyMaterials, stencilRef, CompareFunction.Equal, 2030);
            SetMaterialGroupState(g.starfieldMaterials, stencilRef, CompareFunction.Equal, 2035);
            SetMaterialGroupState(g.depthPrepassMaterials, stencilRef, CompareFunction.Equal, 2995);
            SetMaterialGroupState(g.transparentMaterials, stencilRef, CompareFunction.Equal, 3000);
        }

        private static void SetMaterialGroupState(Material[] mats, int stencilRef, CompareFunction comp, int renderQueue)
        {
            if (mats == null) return;
            float compVal = (float)comp;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null) continue;
                if (m.HasProperty(StencilRefProp)) m.SetFloat(StencilRefProp, stencilRef);
                if (m.HasProperty(StencilCompProp)) m.SetFloat(StencilCompProp, compVal);
                m.renderQueue = renderQueue;
            }
        }
    }
}
