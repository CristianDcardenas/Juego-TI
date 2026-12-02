using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Waves;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JuegoTI.Audio
{
    public enum MusicMood
    {
        Menu = 0,
        Combat = 1,
        Boss = 2
    }

    /// <summary>
    /// Persistent adaptive dual-deck soundtrack owner.
    ///
    /// Automatically crossfades between bespoke Menu, Combat and Boss themes while keeping
    /// the original level-exit fade, portal transition restore, user volume slider and
    /// telemetry API intact. Applies warm low-pass muffling and subtle ducking when paused,
    /// dead, or resting between waves so the soundtrack always supports gameplay without fatigue.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-950)]
    public sealed class MusicAudio : MonoBehaviour
    {
        [Tooltip("Fallback soundtrack clip if the adaptive manifest clips are not assigned.")]
        [SerializeField] private AudioClip soundtrack;

        [Tooltip("The user's music level. Transition fades and context ducking multiply on top of this.")]
        [SerializeField, Range(0f, 1f)] private float volume = .35f;

        [Tooltip("Seconds the level-exit fade takes to reach silence after the final wave of a level clears.")]
        [SerializeField, Min(0f)] private float levelExitFadeSeconds = 2.5f;

        [Tooltip("Seconds the bed takes to come back after the portal's destination level has loaded.")]
        [SerializeField, Min(0f)] private float portalRestoreFadeSeconds = 2.5f;

        [Tooltip("Silence deliberately kept after the destination loads, so the portal's own cue leads the return.")]
        [SerializeField, Min(0f)] private float portalRestoreGraceSeconds = .5f;

        private static MusicAudio instance;

        // Dual decks for click-free equal-power crossfades between Menu / Combat / Boss themes
        private AudioSource deckA;
        private AudioSource deckB;
        private AudioLowPassFilter filterA;
        private AudioLowPassFilter filterB;
        private bool deckAIsPrimary = true;
        private float crossfade = 1f; // 1 = primary fully audible, 0 = secondary fully audible
        private float crossfadeDuration = 1.6f;

        private AudioClip menuClip;
        private AudioClip combatClip;
        private AudioClip bossClip;
        private MusicMood activeMood = MusicMood.Menu;
        private bool moodInitialized;

        // Dynamic context shaping (pause / inter-wave breather / death)
        private float contextGain = 1f;
        private float currentCutoff = 20000f;
        private WaveManager cachedWaveManager;
        private PlayerHealth cachedPlayerHealth;
        private float nextSceneProbeAt;

        private bool rejected;

        // Transition multiplier (1 in normal play, 1 -> 0 on level exit, 0 -> 1 on portal arrival)
        private float transitionGain = 1f;
        private bool fading;
        private float fadeFrom = 1f;
        private float fadeTo = 1f;
        private float fadeElapsed;
        private float fadeDuration;
        private float fadeDelayRemaining;
        private bool portalTransitionPending;

        public static MusicAudio Instance => instance;
        public static int AcceptedCount { get; private set; }
        public static int RejectedCount { get; private set; }

        private AudioSource PrimarySource => deckAIsPrimary ? deckA : deckB;

        public bool IsOwner => ReferenceEquals(instance, this) && !rejected;
        public AudioClip Soundtrack => PrimarySource != null && PrimarySource.clip != null ? PrimarySource.clip : soundtrack;
        public float Volume => volume;
        public float UserVolume => volume;
        public float TransitionGain => transitionGain;
        public MusicMood ActiveMood => activeMood;

        public AudioSource Source => PrimarySource;
        public bool IsPlaying => (deckA != null && deckA.isPlaying) || (deckB != null && deckB.isPlaying);
        public bool IsLooping => PrimarySource != null && PrimarySource.loop;
        public float SpatialBlend => PrimarySource != null ? PrimarySource.spatialBlend : -1f;
        public float Pitch => PrimarySource != null ? PrimarySource.pitch : -1f;
        public float PlaybackPosition => PrimarySource != null && PrimarySource.clip != null ? PrimarySource.time : -1f;
        public string ClipName => PrimarySource != null && PrimarySource.clip != null ? PrimarySource.clip.name : string.Empty;
        public float ClipLength => PrimarySource != null && PrimarySource.clip != null ? PrimarySource.clip.length : 0f;
        public float EffectiveVolume => PrimarySource != null ? PrimarySource.volume : 0f;

        public bool FadeActive => fading;
        public float LevelExitFadeSeconds => levelExitFadeSeconds;
        public float PortalRestoreFadeSeconds => portalRestoreFadeSeconds;
        public float PortalRestoreGraceSeconds => portalRestoreGraceSeconds;
        public int LevelExitFadeCount { get; private set; }
        public int PortalRestoreCount { get; private set; }
        public int SceneResetCount { get; private set; }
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
                rejected = true;
                RejectedCount++;
                Destroy(gameObject);
                return;
            }

            instance = this;
            AcceptedCount++;
            transform.SetParent(null, true);
            DontDestroyOnLoad(gameObject);
            volume = GameSettings.MusicVolume;
            GameSettings.SettingsChanged += HandleSettingsChanged;
            SceneManager.sceneLoaded += HandleSceneLoaded;
            EnemyBoss.RegistryChanged += HandleBossChanged;
        }

        private void Start()
        {
            LoadAdaptiveClips();
            Build();
            RefreshSceneRefs(SceneManager.GetActiveScene());
            EvaluateMood(immediate: true);
        }

        private void HandleSettingsChanged()
        {
            SetUserVolume(GameSettings.MusicVolume);
        }

        private void HandleBossChanged()
        {
            EvaluateMood(immediate: false);
        }

        private void OnDestroy()
        {
            GameSettings.SettingsChanged -= HandleSettingsChanged;
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            EnemyBoss.RegistryChanged -= HandleBossChanged;
            if (ReferenceEquals(instance, this)) instance = null;
        }

        private void Update()
        {
            if (rejected || deckA == null) return;

            float dt = Mathf.Min(Time.unscaledDeltaTime, .1f);

            // 1. Update level-exit / portal transition envelope
            if (fading)
            {
                float stepDt = dt;
                if (fadeDelayRemaining > 0f)
                {
                    fadeDelayRemaining -= stepDt;
                    if (fadeDelayRemaining <= 0f)
                    {
                        stepDt = -fadeDelayRemaining;
                        fadeDelayRemaining = 0f;
                    }
                    else
                    {
                        stepDt = 0f;
                    }
                }

                if (stepDt > 0f)
                {
                    fadeElapsed += stepDt;
                    float t = fadeDuration <= 0f ? 1f : Mathf.Clamp01(fadeElapsed / fadeDuration);
                    transitionGain = Mathf.SmoothStep(fadeFrom, fadeTo, t);
                    if (t >= 1f)
                    {
                        transitionGain = fadeTo;
                        fading = false;
                    }
                }
            }

            // 2. Periodically verify scene refs (covers late-spawning objects) & check mood changes
            if (Time.unscaledTime >= nextSceneProbeAt)
            {
                nextSceneProbeAt = Time.unscaledTime + 0.35f;
                Scene activeScene = SceneManager.GetActiveScene();
                if (!IsMenuScene(activeScene) && (cachedWaveManager == null || cachedPlayerHealth == null))
                    RefreshSceneRefs(activeScene);
                EvaluateMood(immediate: false);
            }

            // 3. Advance equal-power deck crossfade
            if (crossfade < 1f)
            {
                crossfade = Mathf.MoveTowards(crossfade, 1f, dt / Mathf.Max(0.15f, crossfadeDuration));
                if (crossfade >= 1f)
                {
                    AudioSource secondary = deckAIsPrimary ? deckB : deckA;
                    if (secondary != null && secondary.isPlaying) secondary.Stop();
                }
            }

            // 4. Smooth context filter + ducking (Pause / Dead / Between Waves / Boss / Menu)
            ComputeContextTargets(out float targetGain, out float targetCutoff);
            float smooth = 1f - Mathf.Exp(-6.5f * dt);
            contextGain = Mathf.Lerp(contextGain, targetGain, smooth);
            currentCutoff = Mathf.Lerp(currentCutoff, targetCutoff, smooth);

            ApplyGainAndFilters();
        }

        private void ComputeContextTargets(out float targetGain, out float targetCutoff)
        {
            if (GamePauseState.IsPaused)
            {
                targetGain = 0.48f;
                targetCutoff = 650f;
                return;
            }

            if (cachedPlayerHealth != null && cachedPlayerHealth.IsDead)
            {
                targetGain = 0.40f;
                targetCutoff = 520f;
                return;
            }

            if (activeMood == MusicMood.Menu)
            {
                targetGain = 0.90f;
                targetCutoff = 16000f;
                return;
            }

            if (activeMood == MusicMood.Boss)
            {
                targetGain = 1.05f;
                targetCutoff = 20000f;
                return;
            }

            if (cachedWaveManager != null && cachedWaveManager.IsWaitingBetweenWaves)
            {
                targetGain = 0.74f;
                targetCutoff = 1650f;
                return;
            }

            targetGain = 0.95f;
            targetCutoff = 18500f;
        }

        private void EvaluateMood(bool immediate)
        {
            Scene scene = SceneManager.GetActiveScene();
            MusicMood desired;
            if (IsMenuScene(scene))
            {
                desired = MusicMood.Menu;
            }
            else if (scene.name.Contains("Level02") && cachedWaveManager != null && cachedWaveManager.AllWavesCompleted)
            {
                // Peaceful atmospheric resolution after defeating the final campaign wave
                desired = MusicMood.Menu;
            }
            else if (EnemyBoss.Current != null && EnemyBoss.Current.IsAlive && EnemyBoss.Current.gameObject.scene == scene)
            {
                desired = MusicMood.Boss;
            }
            else
            {
                desired = MusicMood.Combat;
            }

            if (moodInitialized && desired == activeMood && PrimarySource != null && PrimarySource.isPlaying)
                return;

            moodInitialized = true;
            activeMood = desired;

            AudioClip targetClip = ResolveClipForMood(desired);
            if (targetClip == null) return;

            SwitchToClip(targetClip, immediate ? 0f : (desired == MusicMood.Boss ? 1.15f : 1.75f));
        }

        private AudioClip ResolveClipForMood(MusicMood mood)
        {
            LoadAdaptiveClips();
            return mood switch
            {
                MusicMood.Menu => menuClip != null ? menuClip : (combatClip != null ? combatClip : soundtrack),
                MusicMood.Boss => bossClip != null ? bossClip : (combatClip != null ? combatClip : soundtrack),
                _ => combatClip != null ? combatClip : (menuClip != null ? menuClip : soundtrack)
            };
        }

        private void SwitchToClip(AudioClip clip, float fadeSeconds)
        {
            if (deckA == null || deckB == null || clip == null) return;

            AudioSource current = PrimarySource;
            if (current.clip == clip && current.isPlaying) return;

            if (fadeSeconds <= 0.01f || !current.isPlaying)
            {
                current.clip = clip;
                current.time = 0f;
                current.Play();
                AudioSource other = deckAIsPrimary ? deckB : deckA;
                if (other.isPlaying) other.Stop();
                crossfade = 1f;
                ApplyGainAndFilters();
                return;
            }

            // Flip primary deck and crossfade smoothly into the new theme
            deckAIsPrimary = !deckAIsPrimary;
            AudioSource incoming = PrimarySource;
            incoming.clip = clip;
            incoming.time = 0f;
            incoming.volume = 0f;
            incoming.Play();
            crossfade = 0f;
            crossfadeDuration = fadeSeconds;
            ApplyGainAndFilters();
        }

        private void LoadAdaptiveClips()
        {
            if (menuClip != null && combatClip != null && bossClip != null) return;
            PresentationAssetManifest manifest = PresentationAssetManifest.Load();
            if (manifest == null) return;
            if (menuClip == null) menuClip = manifest.MenuTheme;
            if (combatClip == null) combatClip = manifest.CombatTheme;
            if (bossClip == null) bossClip = manifest.BossTheme;
        }

        private void RefreshSceneRefs(Scene scene)
        {
            cachedWaveManager = null;
            cachedPlayerHealth = null;
            if (!scene.IsValid() || !scene.isLoaded || IsMenuScene(scene)) return;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (cachedWaveManager == null) cachedWaveManager = root.GetComponentInChildren<WaveManager>(true);
                if (cachedPlayerHealth == null) cachedPlayerHealth = root.GetComponentInChildren<PlayerHealth>(true);
                if (cachedWaveManager != null && cachedPlayerHealth != null) break;
            }
        }

        private static bool IsMenuScene(Scene scene)
        {
            if (!scene.IsValid()) return true;
            return scene.name == "MainMenu" || scene.name == "SampleScene";
        }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(AudioClip clip, float level)
        {
            soundtrack = clip;
            volume = Mathf.Clamp01(level);
            ApplyGainAndFilters();
        }

        /// <summary>Live audio slider target. Transition fades are untouched by it.</summary>
        public void SetUserVolume(float level)
        {
            volume = Mathf.Clamp01(level);
            ApplyGainAndFilters();
        }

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
            ApplyGainAndFilters();
        }

        public void BeginPortalTransition()
        {
            portalTransitionPending = true;
        }

        public void RestoreNormalGain()
        {
            fading = false;
            transitionGain = 1f;
            ApplyGainAndFilters();
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (rejected || !ReferenceEquals(instance, this)) return;

            RefreshSceneRefs(scene);

            if (portalTransitionPending)
            {
                portalTransitionPending = false;
                PortalRestoreCount++;

                fading = false;
                transitionGain = 0f;
                ApplyGainAndFilters();
                EvaluateMood(immediate: true);
                FadeTransitionTo(1f, portalRestoreFadeSeconds, portalRestoreGraceSeconds);
                Debug.Log($"[Audio] '{scene.name}' loaded through the portal; soundtrack '{ClipName}' returns over " +
                    $"{portalRestoreFadeSeconds:F1}s after a {portalRestoreGraceSeconds:F1}s grace.", this);
                return;
            }

            EvaluateMood(immediate: false);

            if (!fading && Mathf.Approximately(transitionGain, 1f)) return;

            SceneResetCount++;
            RestoreNormalGain();
        }

        private void ApplyGainAndFilters()
        {
            if (deckA == null || deckB == null) return;
            float baseVol = Mathf.Clamp01(volume * Mathf.Clamp01(transitionGain) * contextGain);

            // Equal-power crossfade keeps perceived loudness rock-steady while morphing between tracks
            float primaryWeight = Mathf.Sin(Mathf.Clamp01(crossfade) * Mathf.PI * 0.5f);
            float secondaryWeight = Mathf.Cos(Mathf.Clamp01(crossfade) * Mathf.PI * 0.5f);

            AudioSource primary = PrimarySource;
            AudioSource secondary = deckAIsPrimary ? deckB : deckA;

            primary.volume = baseVol * primaryWeight;
            secondary.volume = baseVol * secondaryWeight;

            if (filterA != null) filterA.cutoffFrequency = currentCutoff;
            if (filterB != null) filterB.cutoffFrequency = currentCutoff;
        }

        private void Build()
        {
            if (rejected || deckA != null) return;

            deckA = CreateDeck("MusicSource", out filterA);
            deckB = CreateDeck("MusicSourceB", out filterB);
        }

        private AudioSource CreateDeck(string deckName, out AudioLowPassFilter filter)
        {
            var host = new GameObject(deckName);
            host.transform.SetParent(transform, false);

            var src = host.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.volume = 0f;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            src.spatialize = false;
            src.pitch = 1f;
            src.priority = 0;
            src.mute = false;
            src.ignoreListenerPause = true;
            src.bypassEffects = false; // enables warm AudioLowPassFilter for pause/inter-wave states
            src.bypassListenerEffects = true;
            src.bypassReverbZones = true;

            filter = host.AddComponent<AudioLowPassFilter>();
            filter.cutoffFrequency = 20000f;
            filter.lowpassResonanceQ = 1f;
            return src;
        }
    }
}
