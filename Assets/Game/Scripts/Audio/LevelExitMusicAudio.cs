using JuegoTI.Waves;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// Level01's own exit cue: when this level's WaveManager reports that every configured wave has spawned
    /// and been cleared, it starts the soundtrack's fade to silence.
    ///
    /// It exists as a scene-local component on purpose. <see cref="WaveManager.OnAllWavesCompleted"/> fires in
    /// every level that has waves — Level02 included — so a subscription inside the persistent music owner
    /// would mute the bed at the end of the wrong level. This component is authored in Level01 only, which
    /// makes "the final wave of Level01" a property of the scene rather than a name test at runtime.
    ///
    /// It changes no gameplay: it does not touch the WaveManager, the portal, the waves, the enemies or the
    /// clock. It reads one event that already fires once, and it only moves the music transition multiplier,
    /// never the user's music volume.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-30)]
    public sealed class LevelExitMusicAudio : MonoBehaviour
    {
        [SerializeField] private WaveManager waves;

        [Tooltip("Seconds the soundtrack takes to reach silence once the final wave is cleared.")]
        [SerializeField, Min(0f)] private float fadeSeconds = 2.5f;

        private bool subscribed;

        /// <summary>True once the fade has been started; the fade itself starts exactly once per completion.</summary>
        public bool FadeStarted { get; private set; }
        public int FadeStartCount { get; private set; }

        /// <summary>The transition gain the fade started from, or -1 before it starts.</summary>
        public float StartGain { get; private set; } = -1f;

        public float FadeSeconds => fadeSeconds;
        public WaveManager Waves => waves;
        public bool Bound => waves != null;

        private void Awake() { Resolve(); }
        private void OnEnable() { Resolve(); Subscribe(); }
        private void OnDisable() { Unsubscribe(); }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(WaveManager waveManager, float seconds)
        {
            Unsubscribe();
            waves = waveManager;
            fadeSeconds = Mathf.Max(0f, seconds);
            if (isActiveAndEnabled) { Resolve(); Subscribe(); }
        }

        private void Resolve()
        {
            if (waves == null) waves = FindWaveManager();
            // A level that was already cleared when this component woke (a late activation, for example) must
            // still fade once, and only once.
            if (waves != null && waves.AllWavesCompleted && !FadeStarted) HandleAllWavesCompleted();
        }

        private void Subscribe()
        {
            if (subscribed || waves == null) return;
            waves.OnAllWavesCompleted += HandleAllWavesCompleted;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (waves != null) waves.OnAllWavesCompleted -= HandleAllWavesCompleted;
            subscribed = false;
        }

        private void HandleAllWavesCompleted()
        {
            if (FadeStarted) return;

            MusicAudio music = MusicAudio.Instance;
            if (music == null)
            {
                Debug.LogWarning("[Audio] Waves completed but no soundtrack owner exists; no exit fade.", this);
                return;
            }

            FadeStarted = true;
            FadeStartCount++;
            StartGain = music.TransitionGain;

            float seconds = fadeSeconds > 0f ? fadeSeconds : music.LevelExitFadeSeconds;
            music.FadeOutForLevelCompletion(seconds);

            string levelName = gameObject.scene.IsValid() ? gameObject.scene.name : "this level";
            Debug.Log($"[Audio] Level exit: all {waves.TotalWaveCount} waves cleared in {levelName}; " +
                $"the soundtrack fades {StartGain:F3} → 0 over {seconds:F1}s (user volume {music.UserVolume:F3} untouched, " +
                $"position {music.PlaybackPosition:F3}s preserved).", this);
        }

        private WaveManager FindWaveManager()
        {
            if (!gameObject.scene.IsValid()) return null;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                WaveManager found = root.GetComponentInChildren<WaveManager>(true);
                if (found != null) return found;
            }
            return null;
        }
    }
}
