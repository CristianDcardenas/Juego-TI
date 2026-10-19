using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>Logical mixing group. The library holds one gain per group plus a master gain.</summary>
    public enum AudioGroup { Master, Weapons, Enemies, PlayerFeedback, Interactions, Ambience }

    /// <summary>
    /// Which clip the procedural factory should synthesise when a cue has no authored clip assigned.
    /// Every cue keeps an authored-clip slot, so a real .wav can replace a synthesised fallback at any
    /// time without touching code or wiring: the factory is only consulted while the slot is empty.
    /// </summary>
    public enum AudioSynth
    {
        None, Gunshot, ReloadStart, ReloadComplete, EnemyAttack, EnemyFootstep,
        EnemyHurt, EnemyDeath, PlayerHurt, PlayerDeath, AmmoPickup, PortalUnlock,
        AmbienceDay, AmbienceNight
    }

    /// <summary>
    /// One authored sound: clip variants, per-cue loudness, pitch spread and the full 3D placement
    /// configuration. Values are tweaked in the Inspector on the GameAudioLibrary asset.
    /// </summary>
    [System.Serializable]
    public sealed class AudioCue
    {
        [Tooltip("Stable identifier used by the validation harness and the log.")]
        [SerializeField] private string id = "cue";

        [Tooltip("Optional authored clips. One is picked at random per playback; leave empty to use the procedural fallback.")]
        [SerializeField] private AudioClip[] clips;

        [SerializeField] private AudioSynth synth = AudioSynth.None;
        [Tooltip("How many distinct synthesised variants to build for this cue (reduces repetition).")]
        [SerializeField, Range(1, 4)] private int synthVariants = 1;

        [Header("Mixing")]
        [SerializeField, Range(0f, 1f)] private float volume = 1f;
        [Tooltip("Per-play random pitch, e.g. 0.96 - 1.04. Applied to authored and synthesised clips alike.")]
        [SerializeField] private Vector2 pitchRange = Vector2.one;

        [Header("3D placement")]
        [SerializeField, Min(0f)] private float minDistance = 3f;
        [SerializeField, Min(.02f)] private float maxDistance = 45f;
        [SerializeField] private AudioRolloffMode rolloff = AudioRolloffMode.Logarithmic;
        [Tooltip("1 = fully positional world sound, 0 = flat stereo (own weapon / HUD feedback).")]
        [SerializeField, Range(0f, 1f)] private float spatialBlend = 1f;
        [SerializeField] private bool loop;

        public string Id => id;
        public AudioClip[] Clips => clips;
        public AudioSynth Synth => synth;
        public int SynthVariants => Mathf.Clamp(synthVariants, 1, 4);
        public float Volume => Mathf.Clamp01(volume);
        public Vector2 PitchRange => pitchRange;
        public float MinDistance => Mathf.Max(0f, minDistance);
        public float MaxDistance => Mathf.Max(MinDistance + .01f, maxDistance);
        public AudioRolloffMode Rolloff => rolloff;
        public float SpatialBlend => Mathf.Clamp01(spatialBlend);
        public bool Loop => loop;

        public bool HasAuthoredClips => clips != null && clips.Length > 0;
        public bool IsConfigured => HasAuthoredClips || synth != AudioSynth.None;

        /// <summary>Authoring entry point used by the installer and by tests; not called at runtime.</summary>
        public void Configure(string cueId, float cueVolume, Vector2 pitch, float near, float far,
            AudioRolloffMode mode, float blend, AudioSynth fallback, int variants, bool looping = false)
        {
            id = cueId;
            volume = cueVolume;
            pitchRange = pitch;
            minDistance = near;
            maxDistance = far;
            rolloff = mode;
            spatialBlend = blend;
            synth = fallback;
            synthVariants = Mathf.Clamp(variants, 1, 4);
            loop = looping;
        }

        public float NextPitch()
        {
            float low = Mathf.Min(pitchRange.x, pitchRange.y);
            float high = Mathf.Max(pitchRange.x, pitchRange.y);
            if (Mathf.Approximately(low, high)) return Mathf.Max(.01f, low);
            return Mathf.Max(.01f, Random.Range(low, high));
        }
    }
}
