using UnityEngine;
using UnityEngine.XR;
using XRInputDevice = UnityEngine.XR.InputDevice;
using XRInputDevices = UnityEngine.XR.InputDevices;
using XRCommonUsages = UnityEngine.XR.CommonUsages;

namespace Limen
{
    /// <summary>
    /// Signature Moment: "It Was Your Hand" (3-Scale Sculpted Alabaster Hand).
    /// Reuses ONE single sculpted alabaster mesh at 3 scales (exactly 3 renderers total):
    ///   Scale 1: Player reach hand over the unfolded miniature Attic & tiny Door 1 (0ms)
    ///   Scale 2: Colossus City Sky-Hand visible through tiny Door 1 (0ms live mirror)
    ///   Scale 3: Ceiling-sized Creator Hand overhead across the giant desk (200ms eerie delay)
    /// Driven strictly from OpenXR controller pose or head-relative pose (ZERO Hand-Tracking permission!).
    /// </summary>
    public class LimenThreeScaleHand : MonoBehaviour
    {
        public const float CreatorDelaySeconds = 0.20f;
        private const int RingCapacity = 96;

        private struct PoseSample
        {
            public float time;
            public Vector3 normalizedOffset;
            public Quaternion gestureRot;
        }

        [Header("3-Scale Shared Mesh Hands (EXACTLY 3 Renderers Total)")]
        public Transform scale1MiniReachHand;      // Inside Attic reaching over miniature Door 1
        public Transform scale2CitySkyHand;        // Above Door 1 Megacity (live 0ms mirror)
        public Transform scale3CeilingCreatorHand; // Ceiling-sized Creator Hand overhead (200ms delay)

        [Header("Giant Desk Shadow Callback (Reuses Giant Lamp Shadow — 0 Extra Renderers)")]
        public Transform giantDeskShadow;
        public Transform hmdCamera;

        public bool IsThreeScaleActive { get; private set; }
        public bool OverrideCreatorForLampClick { get; set; }

        private readonly PoseSample[] _ring = new PoseSample[RingCapacity];
        private int _ringHead;
        private int _ringCount;

        private bool _cached;
        private Vector3 _s1BasePos;
        private Quaternion _s1BaseRot;
        private Vector3 _s2BasePos;
        private Quaternion _s2BaseRot;
        private Vector3 _s3BasePos;
        private Quaternion _s3BaseRot;
        private Vector3 _shadowBasePos;

        private bool _hasScriptedGesture;
        private Vector3 _scriptedOffset;
        private Quaternion _scriptedRot = Quaternion.identity;

        private void Awake()
        {
            CacheBasePoses();
        }

        public void CacheBasePoses()
        {
            if (_cached) return;
            _cached = true;
            if (scale1MiniReachHand != null)
            {
                _s1BasePos = scale1MiniReachHand.localPosition;
                _s1BaseRot = scale1MiniReachHand.localRotation;
            }
            if (scale2CitySkyHand != null)
            {
                _s2BasePos = scale2CitySkyHand.localPosition;
                _s2BaseRot = scale2CitySkyHand.localRotation;
            }
            if (scale3CeilingCreatorHand != null)
            {
                _s3BasePos = scale3CeilingCreatorHand.localPosition;
                _s3BaseRot = scale3CeilingCreatorHand.localRotation;
            }
            if (giantDeskShadow != null)
            {
                _shadowBasePos = giantDeskShadow.localPosition;
            }
        }

        public void SetThreeScaleActive(bool active, bool instantShowcasePose = false)
        {
            CacheBasePoses();
            IsThreeScaleActive = active;
            OverrideCreatorForLampClick = false;
            _ringHead = 0;
            _ringCount = 0;

            if (scale1MiniReachHand != null) scale1MiniReachHand.gameObject.SetActive(active);
            if (scale3CeilingCreatorHand != null) scale3CeilingCreatorHand.gameObject.SetActive(active);

            if (active)
            {
                LimenProbeAndFakeRig.Emit("THREE_SCALE_HAND_ACTIVE",
                    $"\"delayMs\":200,\"scales\":3,\"handRenderers\":{CountHandRenderers()}");

                if (instantShowcasePose)
                {
                    Vector3 showcaseOffset = new Vector3(0.22f, 0.14f, 0.18f);
                    Quaternion showcaseRot = Quaternion.Euler(8f, -14f, 10f);
                    ApplyImmediateScale1And2(showcaseOffset, showcaseRot, cityLiftedOffsetY: 44f);
                    ApplyDelayedScale3(showcaseOffset * 0.92f, showcaseRot);
                }
            }
        }

        public void SetScriptedGesture(Vector3 normalizedOffset, Quaternion gestureRot)
        {
            _hasScriptedGesture = true;
            _scriptedOffset = normalizedOffset;
            _scriptedRot = gestureRot;
        }

        public void ClearScriptedGesture()
        {
            _hasScriptedGesture = false;
        }

        public void UpdateThreeScaleHands(float dt, bool citySolved)
        {
            if (!IsThreeScaleActive) return;
            CacheBasePoses();

            Vector3 normOffset;
            Quaternion gestureRot;
            SampleCurrentGesture(out normOffset, out gestureRot);

            float now = Time.time;
            PushSample(now, normOffset, gestureRot);

            float cityLiftY = citySolved ? 44f : 0f;
            ApplyImmediateScale1And2(normOffset, gestureRot, cityLiftY);

            if (!OverrideCreatorForLampClick)
            {
                SampleDelayed(now - CreatorDelaySeconds, out Vector3 delayedOffset, out Quaternion delayedRot);
                ApplyDelayedScale3(delayedOffset, delayedRot);
            }
        }

        private void SampleCurrentGesture(out Vector3 normOffset, out Quaternion gestureRot)
        {
            if (_hasScriptedGesture)
            {
                normOffset = _scriptedOffset;
                gestureRot = _scriptedRot;
                return;
            }

            // Priority 1: OpenXR Right Controller pose (zero Hand-Tracking permission!)
            XRInputDevice rightHand = XRInputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            if (rightHand.isValid &&
                rightHand.TryGetFeatureValue(XRCommonUsages.devicePosition, out Vector3 handPos))
            {
                Vector3 headLocal = (hmdCamera != null) ? hmdCamera.localPosition : new Vector3(0f, 1.55f, 0f);
                Vector3 rel = handPos - headLocal;
                normOffset = new Vector3(
                    Mathf.Clamp(rel.x * 1.8f, -1f, 1f),
                    Mathf.Clamp((rel.y + 0.30f) * 2.1f, -1f, 1f),
                    Mathf.Clamp((rel.z - 0.35f) * 1.8f, -1f, 1f));

                if (rightHand.TryGetFeatureValue(XRCommonUsages.deviceRotation, out Quaternion handRot))
                {
                    Vector3 e = handRot.eulerAngles;
                    gestureRot = Quaternion.Euler(
                        Mathf.Clamp(Mathf.DeltaAngle(0f, e.x) * 0.45f, -24f, 24f),
                        Mathf.Clamp(Mathf.DeltaAngle(0f, e.y) * 0.45f, -28f, 28f),
                        Mathf.Clamp(Mathf.DeltaAngle(0f, e.z) * 0.45f, -24f, 24f));
                }
                else
                {
                    gestureRot = Quaternion.identity;
                }
                return;
            }

            // Priority 2: Smooth head-relative fallback (works seamlessly on 3DoF / emulator gaze!)
            float t = Time.time;
            float headYaw = (hmdCamera != null) ? Mathf.DeltaAngle(0f, hmdCamera.eulerAngles.y) : 0f;
            float headPitch = (hmdCamera != null) ? Mathf.DeltaAngle(0f, hmdCamera.eulerAngles.x) : 0f;
            normOffset = new Vector3(
                Mathf.Clamp(headYaw / 45f, -0.8f, 0.8f) + Mathf.Sin(t * 0.85f) * 0.16f,
                Mathf.Clamp(-headPitch / 40f, -0.6f, 0.6f) + Mathf.Sin(t * 1.15f) * 0.12f,
                Mathf.Cos(t * 0.72f) * 0.18f);
            gestureRot = Quaternion.Euler(
                Mathf.Clamp(headPitch * 0.3f, -14f, 14f),
                Mathf.Clamp(headYaw * 0.35f, -20f, 20f),
                Mathf.Sin(t * 0.9f) * 8f);
        }

        private void ApplyImmediateScale1And2(Vector3 normOffset, Quaternion gestureRot, float cityLiftedOffsetY)
        {
            if (scale1MiniReachHand != null)
            {
                scale1MiniReachHand.localPosition = _s1BasePos + new Vector3(
                    normOffset.x * 0.48f,
                    normOffset.y * 0.34f,
                    normOffset.z * 0.45f);
                scale1MiniReachHand.localRotation = _s1BaseRot * gestureRot;
            }

            if (scale2CitySkyHand != null)
            {
                // Real-time 0ms mirror above Colossus City visible right through tiny Door 1!
                scale2CitySkyHand.localPosition = _s2BasePos + new Vector3(
                    normOffset.x * 16.0f,
                    cityLiftedOffsetY + normOffset.y * 12.0f,
                    normOffset.z * 14.0f);
                scale2CitySkyHand.localRotation = _s2BaseRot * gestureRot;
            }
        }

        private void ApplyDelayedScale3(Vector3 delayedOffset, Quaternion delayedRot)
        {
            if (scale3CeilingCreatorHand != null)
            {
                scale3CeilingCreatorHand.localPosition = _s3BasePos + new Vector3(
                    delayedOffset.x * 4.8f,
                    delayedOffset.y * 3.4f,
                    delayedOffset.z * 3.6f);
                scale3CeilingCreatorHand.localRotation = _s3BaseRot * delayedRot;
            }

            if (giantDeskShadow != null)
            {
                // Giant hand shadow sweeps across the oak bookshelf desk 200ms behind your hand!
                giantDeskShadow.localPosition = _shadowBasePos + new Vector3(
                    delayedOffset.x * 4.2f,
                    0f,
                    delayedOffset.z * 3.2f);
            }
        }

        private void PushSample(float time, Vector3 offset, Quaternion rot)
        {
            _ring[_ringHead] = new PoseSample
            {
                time = time,
                normalizedOffset = offset,
                gestureRot = rot
            };
            _ringHead = (_ringHead + 1) % RingCapacity;
            if (_ringCount < RingCapacity) _ringCount++;
        }

        private void SampleDelayed(float targetTime, out Vector3 offset, out Quaternion rot)
        {
            if (_ringCount == 0)
            {
                offset = Vector3.zero;
                rot = Quaternion.identity;
                return;
            }

            int oldestIdx = (_ringHead - _ringCount + RingCapacity) % RingCapacity;
            PoseSample prev = _ring[oldestIdx];
            if (targetTime <= prev.time)
            {
                offset = prev.normalizedOffset;
                rot = prev.gestureRot;
                return;
            }

            for (int i = 1; i < _ringCount; i++)
            {
                int idx = (oldestIdx + i) % RingCapacity;
                PoseSample cur = _ring[idx];
                if (cur.time >= targetTime)
                {
                    float span = Mathf.Max(0.0001f, cur.time - prev.time);
                    float u = Mathf.Clamp01((targetTime - prev.time) / span);
                    offset = Vector3.Lerp(prev.normalizedOffset, cur.normalizedOffset, u);
                    rot = Quaternion.Slerp(prev.gestureRot, cur.gestureRot, u);
                    return;
                }
                prev = cur;
            }

            offset = prev.normalizedOffset;
            rot = prev.gestureRot;
        }

        public int CountHandRenderers()
        {
            int count = 0;
            if (scale1MiniReachHand != null) count += scale1MiniReachHand.GetComponentsInChildren<Renderer>(true).Length;
            if (scale2CitySkyHand != null) count += scale2CitySkyHand.GetComponentsInChildren<Renderer>(true).Length;
            if (scale3CeilingCreatorHand != null) count += scale3CeilingCreatorHand.GetComponentsInChildren<Renderer>(true).Length;
            return count;
        }

        public bool VerifySharedHandMesh()
        {
            MeshFilter m1 = scale1MiniReachHand != null ? scale1MiniReachHand.GetComponentInChildren<MeshFilter>(true) : null;
            MeshFilter m2 = scale2CitySkyHand != null ? scale2CitySkyHand.GetComponentInChildren<MeshFilter>(true) : null;
            MeshFilter m3 = scale3CeilingCreatorHand != null ? scale3CeilingCreatorHand.GetComponentInChildren<MeshFilter>(true) : null;
            if (m1 == null || m2 == null || m3 == null) return false;
            return m1.sharedMesh != null && m1.sharedMesh == m2.sharedMesh && m2.sharedMesh == m3.sharedMesh;
        }
    }
}
