using System;
using UnityEngine;

namespace JuegoTI.Portal
{
    /// <summary>
    /// Presentation rig for the level portal's opening sequence and interior energy vortex.
    ///
    /// It is strictly additive: it observes <see cref="LevelPortal.StateChanged"/> the same way
    /// <c>PortalAudio</c> does, never unlocks, enters or transitions anything, and never writes a
    /// field on <see cref="LevelPortal"/>. The portal's wave gate stays the single authority.
    ///
    /// The hierarchy is split in two so the two animations cannot interfere:
    /// <list type="bullet">
    /// <item><c>PortalFrame</c> — the shutters that seal the opening. They are siblings authored
    /// closed and are animated by translation and width only, retracting into their jambs once.
    /// Nothing on the frame ever rotates or scales after the sequence ends.</item>
    /// <item><c>PortalInterior</c> — four quads whose motion lives entirely inside
    /// <c>JuegoTI/PortalVortex</c>. Their Transforms are never touched at runtime: the rotation,
    /// swirl and pulses are fragment-shader functions of <c>_Time</c>, so independent counter-
    /// rotating layers cost nothing per frame and cannot move the frame.</item>
    /// </list>
    ///
    /// The only per-frame work is a short one-shot ramp: one <c>_Reveal</c> float per interior layer
    /// and one light intensity. When the sequence finishes the rig stops writing entirely and the
    /// vortex keeps turning in the shader.
    /// </summary>
    [DefaultExecutionOrder(-35)]
    [DisallowMultipleComponent]
    public sealed class PortalVortexRig : MonoBehaviour
    {
        public enum Stage
        {
            /// <summary>Closed and dormant: the shutters seal the opening and every layer is hidden.</summary>
            Dormant,
            /// <summary>The one-shot opening sequence is running.</summary>
            Opening,
            /// <summary>Fully open. The interior rotates in the shader with no CPU cost.</summary>
            Open
        }

        [Serializable]
        public struct InteriorLayer
        {
            [Tooltip("The quad whose material is a JuegoTI/PortalVortex variant.")]
            public Renderer renderer;
            [Tooltip("Normalised progress of the whole sequence at which this layer starts to appear.")]
            [Range(0f, 1f)] public float appearFrom;
            [Tooltip("Normalised progress of the whole sequence at which this layer is fully visible.")]
            [Range(0f, 1f)] public float appearTo;
        }

        private static readonly int RevealId = Shader.PropertyToID("_Reveal");

        [Header("Owner (read-only)")]
        [Tooltip("The portal whose unlock drives the sequence. Its state is never written by this rig.")]
        [SerializeField] private LevelPortal portal;

        [Header("Opening Mechanism — frame only")]
        [Tooltip("Left shutter. Authored closed; it retracts towards -X, keeping its outer edge pinned.")]
        [SerializeField] private Transform shutterLeft;
        [Tooltip("Right shutter. Authored closed; it retracts towards +X, keeping its outer edge pinned.")]
        [SerializeField] private Transform shutterRight;

        [Header("Interior Vortex — isolated from the frame")]
        [Tooltip("Ordered back to front. Only their _Reveal property is animated; their Transforms never move.")]
        [SerializeField] private InteriorLayer[] layers = new InteriorLayer[0];

        [Header("Lighting")]
        [Tooltip("The portal's existing energy light. Ramped from 0 to its authored intensity.")]
        [SerializeField] private Light energyLight;

        [Header("Timing")]
        [Tooltip("Total length of the one-shot opening sequence in seconds.")]
        [SerializeField, Min(0f)] private float openingDuration = 2.3f;
        [Tooltip("Fraction of the sequence spent on the energy build-up behind the closed shutters.")]
        [SerializeField, Range(0f, 1f)] private float buildUpFraction = .18f;
        [Tooltip("Fraction of the sequence at which the shutters begin to retract.")]
        [SerializeField, Range(0f, 1f)] private float shutterOpenFrom = .10f;
        [Tooltip("Fraction of the sequence at which the shutters are fully retracted.")]
        [SerializeField, Range(0f, 1f)] private float shutterOpenTo = .80f;

        // Created on first use. A field initialiser is not reliably run for an instance Unity built while
        // loading the scene, and a null block makes Renderer.GetPropertyBlock throw ArgumentNullException("dest").
        private MaterialPropertyBlock block;

        private MaterialPropertyBlock Block => block != null ? block : (block = new MaterialPropertyBlock());

        private Vector3 leftBasePosition;
        private Vector3 leftBaseScale;
        private Vector3 rightBasePosition;
        private Vector3 rightBaseScale;

        private float authoredEnergyIntensity;
        private float elapsed;
        private bool subscribed;
        private bool started;

        public Stage CurrentStage { get; private set; } = Stage.Dormant;
        public float Progress { get; private set; }
        public int PlayCount { get; private set; }
        public float OpeningDuration => openingDuration;
        public LevelPortal Portal => portal;
        public Transform ShutterLeft => shutterLeft;
        public Transform ShutterRight => shutterRight;
        public Light EnergyLight => energyLight;
        public int LayerCount => layers != null ? layers.Length : 0;

        public Renderer LayerRenderer(int index) =>
            layers != null && index >= 0 && index < layers.Length ? layers[index].renderer : null;

        /// <summary>The current <c>_Reveal</c> value of one interior layer, for validation.</summary>
        public float LayerReveal(int index)
        {
            Renderer renderer = LayerRenderer(index);
            if (renderer == null) return 0f;
            renderer.GetPropertyBlock(Block);
            return Block.GetFloat(RevealId);
        }

        /// <summary>True once the sequence has finished and both shutters are fully retracted.</summary>
        public bool IsFullyOpen =>
            CurrentStage == Stage.Open &&
            shutterLeft != null && shutterLeft.localScale.x <= .005f &&
            shutterRight != null && shutterRight.localScale.x <= .005f;

        private void Awake()
        {
            if (portal == null) portal = GetComponent<LevelPortal>();

            if (shutterLeft != null) { leftBasePosition = shutterLeft.localPosition; leftBaseScale = shutterLeft.localScale; }
            if (shutterRight != null) { rightBasePosition = shutterRight.localPosition; rightBaseScale = shutterRight.localScale; }

            if (energyLight == null)
            {
                // The existing energy light lives under the inactive unlocked visual, so the search
                // has to include inactive objects.
                Light[] lights = GetComponentsInChildren<Light>(true);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (lights[i] != null) { energyLight = lights[i]; break; }
                }
            }

            authoredEnergyIntensity = energyLight != null ? energyLight.intensity : 0f;
        }

        // All Awake calls (including LevelPortal's own authored locked state) and every OnEnable have
        // finished by the time Start runs, so this is the first point where the portal's current
        // state is trustworthy.
        private void Start()
        {
            if (started) return;
            started = true;
            Subscribe();
            if (CurrentStage != Stage.Dormant) return;

            if (portal != null && portal.IsUnlocked) SnapOpen();   // never replay an existing unlock
            else { elapsed = 0f; Apply(0f); }
        }

        private void OnEnable()
        {
            if (started) Subscribe();   // re-enabling mid-play only needs the subscription back
        }

        private void OnDisable() { Unsubscribe(); }

        private void Subscribe()
        {
            if (subscribed || portal == null) return;
            portal.StateChanged += HandleStateChanged;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (portal != null) portal.StateChanged -= HandleStateChanged;
            subscribed = false;
        }

        private void HandleStateChanged()
        {
            if (portal == null || !portal.IsUnlocked) return;
            if (CurrentStage != Stage.Dormant) return;   // one sequence per portal lifetime
            BeginOpening();
        }

        private void Update()
        {
            if (CurrentStage != Stage.Opening) return;   // no per-frame work once fully open

            elapsed += Time.deltaTime;
            float t = openingDuration <= 0f ? 1f : Mathf.Clamp01(elapsed / openingDuration);
            Apply(t);

            if (t >= 1f)
            {
                CurrentStage = Stage.Open;
                Debug.Log("[PortalVortex] Opening sequence finished after one play; the interior vortex " +
                          "continues to animate in the shader with no per-frame cost.", this);
            }
        }

        private void BeginOpening()
        {
            CurrentStage = Stage.Opening;
            elapsed = 0f;
            PlayCount++;
            Apply(0f);
            Debug.Log($"[PortalVortex] Unlock observed: playing the opening sequence once " +
                      $"({openingDuration:F2}s, {LayerCount} interior layers).", this);
        }

        /// <summary>Jumps straight to the fully open state without playing the sequence.</summary>
        public void SnapOpen()
        {
            CurrentStage = Stage.Open;
            elapsed = openingDuration;
            Apply(1f);
        }

        private void Apply(float t)
        {
            Progress = t;

            float build = Smooth01(t / Mathf.Max(buildUpFraction, 1e-3f));
            float doors = Smooth01((t - shutterOpenFrom) / Mathf.Max(shutterOpenTo - shutterOpenFrom, 1e-3f));

            Retract(shutterLeft, leftBasePosition, leftBaseScale, doors);
            Retract(shutterRight, rightBasePosition, rightBaseScale, doors);

            if (layers != null)
            {
                for (int i = 0; i < layers.Length; i++)
                {
                    Renderer renderer = layers[i].renderer;
                    if (renderer == null) continue;
                    float span = Mathf.Max(layers[i].appearTo - layers[i].appearFrom, 1e-3f);
                    SetReveal(renderer, Smooth01((t - layers[i].appearFrom) / span));
                }
            }

            if (energyLight != null) energyLight.intensity = authoredEnergyIntensity * build;
        }

        /// <summary>
        /// Retracts one shutter towards its own side. The outer edge stays pinned where it was authored
        /// and only the width shrinks, so the panel can never travel outside the opening and collide
        /// with the surrounding ruin geometry on its way out.
        /// </summary>
        private static void Retract(Transform shutter, Vector3 basePosition, Vector3 baseScale, float t)
        {
            if (shutter == null) return;
            float width = Mathf.Max(baseScale.x * (1f - t), .001f);
            float direction = basePosition.x < 0f ? -1f : 1f;
            shutter.localScale = new Vector3(width, baseScale.y, baseScale.z);
            shutter.localPosition = new Vector3(
                basePosition.x + direction * baseScale.x * t * .5f,
                basePosition.y,
                basePosition.z);
        }

        private void SetReveal(Renderer renderer, float value)
        {
            renderer.GetPropertyBlock(Block);
            Block.SetFloat(RevealId, value);
            renderer.SetPropertyBlock(Block);
        }

        /// <summary>Smooth ease both in and out, so nothing starts or stops abruptly.</summary>
        private static float Smooth01(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));
    }
}
