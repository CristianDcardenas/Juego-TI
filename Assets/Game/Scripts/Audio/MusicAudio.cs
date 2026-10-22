using UnityEngine;
using UnityEngine.SceneManagement;

namespace JuegoTI.Audio
{
    /// <summary>
    /// The one and only owner of the background soundtrack, and the reason it survives a level change.
    ///
    /// The component sits on a child of the player's AudioRig, so every gameplay level brings one. On the
    /// first level it promotes itself to the root, becomes <see cref="Instance"/> and calls
    /// <see cref="Object.DontDestroyOnLoad"/>, plus it builds one looping, fully 2D <see cref="AudioSource"/>.
    /// When the next level loads — through the portal or through a death/retry reload — the fresh copy
    /// arrives, sees the instance it must not duplicate, and destroys only its own small GameObject before
    /// touching an AudioSource. The bed therefore keeps playing, untouched and from its current position.
    ///
    /// Two separate numbers drive its loudness, and they are never allowed to collapse into one:
    /// <c>volume</c> is the *user's* music level (what a future Pause/Audio Settings slider will edit) and
    /// <c>transitionGain</c> is a temporary multiplier the level transitions move. The source is written as
    /// <c>userVolume × transitionGain</c>, so fading to silence after Level01's last wave and fading back in
    /// on Level02 can never overwrite — or "restore" — the wrong value. A user setting of 40% therefore fades
    /// 40% → 0% and back to 40%, never to some hardcoded level.
    ///
    /// It owns nothing else: it never reads the clock, never reads or writes GameSession, never moves, and
    /// never touches Time.timeScale. A clock accelerated with T or the gamepad changes which ambience bed is
    /// audible, never the soundtrack's pitch or position, because pitch is pinned to 1 and doppler is off.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-950)]
    public sealed class MusicAudio : MonoBehaviour
    {
        [Tooltip("The one soundtrack clip. Loops for the whole session.")]
        [SerializeField] private AudioClip soundtrack;

        [Tooltip("The user's music level. The transition multiplier below is applied on top of it; this value " +
            "is never modified by a fade, so it is the correct thing for a future Audio Settings slider to own.")]
        [SerializeField, Range(0f, 1f)] private float volume = .35f;

        [Tooltip("Seconds the level-exit fade takes to reach silence after the final wave of a level clears.")]
        [SerializeField, Min(0f)] private float levelExitFadeSeconds = 2.5f;

        [Tooltip("Seconds the bed takes to come back after the portal's destination level has loaded.")]
        [SerializeField, Min(0f)] private float portalRestoreFadeSeconds = 2.5f;

        [Tooltip("Silence deliberately kept after the destination loads, so the portal's own cue leads the return.")]
        [SerializeField, Min(0f)] private float portalRestoreGraceSeconds = .5f;

        private static MusicAudio instance;

        private AudioSource source;
        private bool rejected;

        // The transition multiplier. 1 in normal play, 1 -> 0 after a level is cleared, 0 -> 1 in the level
        // the portal leads to. Held in unscaled seconds so a paused game still fades at the authored rate.
        private float transitionGain = 1f;
        private bool fading;
        private float fadeFrom = 1f;
        private float fadeTo = 1f;
        private float fadeElapsed;
        private float fadeDuration;
        private float fadeDelayRemaining;
        private bool portalTransitionPending;

        /// <summary>The single live owner, or null before the first level has started.</summary>
        public static MusicAudio Instance => instance;

        /// <summary>How many MusicAudio components went on to actually own the bed.</summary>
        public static int AcceptedCount { get; private set; }

        /// <summary>How many copies destroyed themselves because the bed was already owned.</summary>
        public static int RejectedCount { get; private set; }

        public bool IsOwner => ReferenceEquals(instance, this) && !rejected;
        public AudioClip Soundtrack => soundtrack;

        /// <summary>The user's music level alone. A transition fade never changes it.</summary>
        public float Volume => volume;
        public float UserVolume => volume;

        /// <summary>The temporary multiplier. 1 = normal play, 0 = silent for the transition.</summary>
        public float TransitionGain => transitionGain;

        public AudioSource Source => source;
        public bool IsPlaying => source != null && source.isPlaying;
        public bool IsLooping => source != null && source.loop;
        public float SpatialBlend => source != null ? source.spatialBlend : -1f;
        public float Pitch => source != null ? source.pitch : -1f;
        public float PlaybackPosition => source != null && source.clip != null ? source.time : -1f;
        public string ClipName => source != null && source.clip != null ? source.clip.name : string.Empty;
        public float ClipLength => source != null && source.clip != null ? source.clip.length : 0f;

        /// <summary>What the AudioSource is actually at: <c>userVolume × transitionGain</c>.</summary>
        public float EffectiveVolume => source != null ? source.volume : 0f;

        public bool FadeActive => fading;
        public float LevelExitFadeSeconds => levelExitFadeSeconds;
        public float PortalRestoreFadeSeconds => portalRestoreFadeSeconds;
        public float PortalRestoreGraceSeconds => portalRestoreGraceSeconds;

        /// <summary>How many times a level completion started the fade down. Must stay at 1 per completion.</summary>
        public int LevelExitFadeCount { get; private set; }

        /// <summary>How many times the bed faded back up after a portal transition reached its destination.</summary>
        public int PortalRestoreCount { get; private set; }

        /// <summary>How many times a non-portal scene load forced the multiplier back to 1 (retry, cold start).</summary>
        public int SceneResetCount { get; private set; }

        /// <summary>True between an accepted portal entry and the destination level finishing its load.</summary>
        public bool PortalTransitionPending => portalTransitionPending;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            AcceptedCount = 0;
            RejectedCount = 0;
        }

        private void Awake()
        {
            if (instance != null && !ReferenceEquals(instance, this))
            {
                // A reload of the same level, or the level the portal just entered. The bed is already
                // playing and must not be restarted, so this copy removes itself before it can build a
                // second source. Only this small child goes; the persistent owner and its source stay.
                rejected = true;
                RejectedCount++;
                Destroy(gameObject);
                return;
            }

            instance = this;
            AcceptedCount++;
            transform.SetParent(null, true);
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void Start()
        {
            Build();
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            if (ReferenceEquals(instance, this)) instance = null;
        }

        private void Update()
        {
            if (!fading || source == null) return;

            // Unscaled, so a paused game still fades at the authored rate, but clamped so an editor hitch or a
            // long stall (a two-second frame) cannot collapse the whole fade into a single step.
            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);

            if (fadeDelayRemaining > 0f)
            {
                fadeDelayRemaining -= dt;
                if (fadeDelayRemaining > 0f) return;
                dt = -fadeDelayRemaining;   // keep the overshoot so the fade itself is frame-rate honest
            }

            fadeElapsed += dt;
            float t = fadeDuration <= 0f ? 1f : Mathf.Clamp01(fadeElapsed / fadeDuration);
            transitionGain = Mathf.SmoothStep(fadeFrom, fadeTo, t);
            ApplyGain();

            if (t < 1f) return;
            transitionGain = fadeTo;
            fading = false;
            ApplyGain();
        }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(AudioClip clip, float level)
        {
            soundtrack = clip;
            volume = Mathf.Clamp01(level);
            ApplyGain();
        }

        /// <summary>The future Pause/Audio Settings slider writes here. Fades are untouched by it.</summary>
        public void SetUserVolume(float level)
        {
            volume = Mathf.Clamp01(level);
            ApplyGain();
        }

        /// <summary>
        /// Starts the level-exit fade: current transition gain → silence, over the authored (or given)
        /// duration. The clip keeps playing underneath; only the multiplier moves.
        /// </summary>
        public bool FadeOutForLevelCompletion(float seconds)
        {
            LevelExitFadeCount++;
            FadeTransitionTo(0f, seconds, 0f);
            return fading;
        }

        public bool FadeOutForLevelCompletion()
        {
            return FadeOutForLevelCompletion(levelExitFadeSeconds);
        }

        /// <summary>Moves the transition multiplier smoothly to <paramref name="target"/> from wherever it is.</summary>
        public void FadeTransitionTo(float target, float seconds, float delaySeconds = 0f)
        {
            fadeFrom = transitionGain;
            fadeTo = Mathf.Clamp01(target);
            fadeDuration = Mathf.Max(0f, seconds);
            fadeElapsed = 0f;
            fadeDelayRemaining = Mathf.Max(0f, delaySeconds);
            fading = fadeDuration > 0f;

            if (fading) return;
            transitionGain = fadeTo;
            ApplyGain();
        }

        /// <summary>
        /// Called once when the portal accepts the player. It does not touch the gain: if the exit fade is
        /// still running it simply finishes. It only records that the next scene load is the portal's
        /// destination, so that load restores the bed instead of being treated as a retry.
        /// </summary>
        public void BeginPortalTransition()
        {
            portalTransitionPending = true;
        }

        /// <summary>Drops the multiplier straight back to 1 — normal gameplay loudness, no fade.</summary>
        public void RestoreNormalGain()
        {
            fading = false;
            transitionGain = 1f;
            ApplyGain();
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (rejected || !ReferenceEquals(instance, this)) return;

            if (portalTransitionPending)
            {
                portalTransitionPending = false;
                PortalRestoreCount++;

                // Hold the bed at silence across the load and bring it back slowly, so the portal cue keeps
                // the foreground for its own duration instead of being buried under an instant soundtrack.
                fading = false;
                transitionGain = 0f;
                ApplyGain();
                FadeTransitionTo(1f, portalRestoreFadeSeconds, portalRestoreGraceSeconds);
                Debug.Log($"[Audio] '{scene.name}' loaded through the portal; the soundtrack returns over " +
                    $"{portalRestoreFadeSeconds:F1}s after a {portalRestoreGraceSeconds:F1}s grace, from position " +
                    $"{PlaybackPosition:F3}s.", this);
                return;
            }

            if (!fading && Mathf.Approximately(transitionGain, 1f)) return;

            // A retry, a death reload or a level started directly from the editor: the game is in normal
            // play again, so the multiplier returns to 1 rather than staying wherever the last run left it.
            SceneResetCount++;
            RestoreNormalGain();
        }

        private void ApplyGain()
        {
            if (source == null) return;
            source.volume = Mathf.Clamp01(volume * Mathf.Clamp01(transitionGain));
        }

        private void Build()
        {
            if (rejected || source != null) return;

            if (soundtrack == null)
            {
                Debug.LogError("[Audio] MusicAudio has no soundtrack clip assigned; the bed stays silent.", this);
                return;
            }

            var host = new GameObject("MusicSource");
            host.transform.SetParent(transform, false);

            source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = soundtrack;
            source.loop = true;
            source.volume = Mathf.Clamp01(volume * Mathf.Clamp01(transitionGain));
            source.spatialBlend = 0f;      // 2D: position and listener movement cannot change it
            source.dopplerLevel = 0f;      // nothing can bend its pitch
            source.spatialize = false;
            source.pitch = 1f;
            source.priority = 0;           // the bed is never the first voice Unity throws away
            source.mute = false;
            source.bypassEffects = true;
            source.bypassListenerEffects = true;
            source.bypassReverbZones = true;
            source.Play();
        }
    }
}
