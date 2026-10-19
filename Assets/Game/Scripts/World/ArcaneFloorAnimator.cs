using System;
using UnityEngine;

namespace JuegoTI.World
{
    /// <summary>
    /// Drives the small set of floating rune quads that hover above the arcane floor.
    ///
    /// Everything else on the floor (rings, glyph bands, travelling pulses, energy lanes, motes) is
    /// animated inside the shaders from _Time, so this is the only per-frame CPU cost the floor
    /// enhancement adds: a handful of transforms, no allocations, no material instances.
    ///
    /// Elements keep their authored base height and base yaw and oscillate around them, so the
    /// choreography is stable if the scene is re-saved or the component is re-enabled.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ArcaneFloorAnimator : MonoBehaviour
    {
        [Serializable]
        public struct HoverElement
        {
            public Transform target;
            [Tooltip("Vertical travel in metres, around the authored height.")]
            public float bobAmplitude;
            [Tooltip("Bobs per second. Values between 0.15 and 0.45 keep the motion calm.")]
            public float bobSpeed;
            [Tooltip("Yaw degrees per second.")]
            public float spinSpeed;
            [Tooltip("Offsets this element's bob and spin so nothing moves in unison.")]
            public float phase;
        }

        [SerializeField] private HoverElement[] elements = Array.Empty<HoverElement>();

        private Vector3[] basePositions;
        private Vector3[] baseEuler;
        private float clock;

        public int ElementCount => elements != null ? elements.Length : 0;

        private void Awake() { CacheBase(); }

        private void OnEnable()
        {
            CacheBase();
            clock = 0f;
        }

        private void CacheBase()
        {
            int count = elements != null ? elements.Length : 0;
            if (basePositions == null || basePositions.Length != count)
            {
                basePositions = new Vector3[count];
                baseEuler = new Vector3[count];
            }

            for (int i = 0; i < count; i++)
            {
                Transform target = elements[i].target;
                if (target == null) continue;
                basePositions[i] = target.localPosition;
                // The authored tilt is part of the look: only the yaw axis is animated.
                baseEuler[i] = target.localEulerAngles;
            }
        }

        private void Update()
        {
            if (elements == null || elements.Length == 0 || basePositions == null) return;

            clock += Time.deltaTime;

            for (int i = 0; i < elements.Length; i++)
            {
                HoverElement element = elements[i];
                Transform target = element.target;
                if (target == null) continue;

                // Time.time rather than the shared clock: the rune shaders advance on Unity's own
                // _Time, so using the same clock keeps a paused or slowed game visually consistent.
                float t = Time.time * element.bobSpeed + element.phase;
                Vector3 position = basePositions[i];
                position.y += Mathf.Sin(t * 6.2831853f) * element.bobAmplitude;
                target.localPosition = position;

                float yaw = baseEuler[i].y + Time.time * element.spinSpeed;
                target.localRotation = Quaternion.Euler(baseEuler[i].x, yaw, baseEuler[i].z);
            }
        }
    }
}
