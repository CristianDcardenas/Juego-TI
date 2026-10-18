using JuegoTI.World;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// The two looping ambience beds and the crossfade between them.
    ///
    /// The only thing read here is <see cref="DayNightCycle.LocalTimeOfDay"/> (local minutes, 0-1439): the beds
    /// cross-fade from night to day between 05:00 and 07:30 and back between 17:00 and 20:00. Nothing is written
    /// to the clock, the lights, the fog or the day/night settings, and the fade runs on unscaled time so an
    /// accelerated global clock changes which bed is audible, never how fast the crossfade sounds.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AmbienceAudio : MonoBehaviour
    {
        /// <summary>Local minutes at which the night bed is at full level.</summary>
        public const double NightEndsAt = 300d;      // 05:00
        public const double DayStartsAt = 450d;      // 07:30
        public const double DayEndsAt = 1020d;       // 17:00
        public const double NightStartsAt = 1200d;   // 20:00

        [SerializeField] private GameAudioDirector director;
        [SerializeField] private DayNightCycle cycle;

        [Tooltip("Seconds the crossfade takes once the clock says a different bed should be audible.")]
        [SerializeField, Min(.1f)] private float fadeSeconds = 3f;

        [SerializeField, Min(.1f)] private float resolveIntervalSeconds = 1f;

        private AudioSource daySource;
        private AudioSource nightSource;
        private AudioCue dayCue;
        private AudioCue nightCue;
        private float dayBaseVolume = 1f;
        private float nightBaseVolume = 1f;
        private float targetNightFactor;
        private float startupFade;
        private float nextResolveAt;
        private bool warned;

        /// <summary>0 = full day bed, 1 = full night bed. Smoothed, so it lags the clock by a few seconds.</summary>
        public float NightFactor { get; private set; }

        public float TargetNightFactor => targetNightFactor;
        public float DayVolume => daySource != null ? daySource.volume : 0f;
        public float NightVolume => nightSource != null ? nightSource.volume : 0f;
        public bool DayPlaying => daySource != null && daySource.isPlaying;
        public bool NightPlaying => nightSource != null && nightSource.isPlaying;
        public bool Ready => daySource != null && nightSource != null;
        public double ObservedLocalMinutes { get; private set; } = -1d;
        public int DayClipChannels => daySource != null && daySource.clip != null ? daySource.clip.channels : 0;
        public int NightClipChannels => nightSource != null && nightSource.clip != null ? nightSource.clip.channels : 0;
        public bool DayClipLooping => daySource != null && daySource.loop;
        public bool NightClipLooping => nightSource != null && nightSource.loop;
        public string DayClipName => daySource != null && daySource.clip != null ? daySource.clip.name : "";
        public string NightClipName => nightSource != null && nightSource.clip != null ? nightSource.clip.name : "";
        public DayNightCycle Cycle => cycle;

        /// <summary>
        /// The pure day/night curve: 1 at night, 0 in full daylight, with two ramps at dawn and dusk. Exposed so
        /// it can be checked without moving the game's clock.
        /// </summary>
        public static float ComputeNightFactor(double localMinutes)
        {
            double minutes = localMinutes % 1440d;
            if (minutes < 0d) minutes += 1440d;

            if (minutes <= NightEndsAt) return 1f;
            if (minutes < DayStartsAt) return 1f - (float)((minutes - NightEndsAt) / (DayStartsAt - NightEndsAt));
            if (minutes <= DayEndsAt) return 0f;
            if (minutes < NightStartsAt) return (float)((minutes - DayEndsAt) / (NightStartsAt - DayEndsAt));
            return 1f;
        }

        private void Start() { ResolveAndBuild(); }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(GameAudioDirector audioDirector, DayNightCycle dayNightCycle)
        {
            director = audioDirector;
            cycle = dayNightCycle;
        }

        private void Update()
        {
            if (!Ready)
            {
                if (Time.unscaledTime < nextResolveAt) return;
                nextResolveAt = Time.unscaledTime + Mathf.Max(.1f, resolveIntervalSeconds);
                ResolveAndBuild();
                if (!Ready) return;
            }

            if (cycle == null && Time.unscaledTime >= nextResolveAt)
            {
                nextResolveAt = Time.unscaledTime + Mathf.Max(.1f, resolveIntervalSeconds);
                cycle = FindAnyObjectByType<DayNightCycle>();
            }

            // Without a clock the level is simply daytime; both beds would be silent guesses otherwise.
            ObservedLocalMinutes = cycle != null ? cycle.LocalTimeOfDay : 540d;
            targetNightFactor = ComputeNightFactor(ObservedLocalMinutes);

            float step = Time.unscaledDeltaTime / Mathf.Max(.1f, fadeSeconds);
            NightFactor = Mathf.MoveTowards(NightFactor, targetNightFactor, step);
            startupFade = Mathf.MoveTowards(startupFade, 1f, step);

            float master = director != null ? director.GainFor(AudioGroup.Ambience) : 0f;
            daySource.volume = (1f - NightFactor) * dayBaseVolume * master * startupFade;
            nightSource.volume = NightFactor * nightBaseVolume * master * startupFade;
        }

        private void ResolveAndBuild()
        {
            if (director == null) director = GetComponentInParent<GameAudioDirector>();
            if (director == null) director = GameAudioDirector.Instance;
            if (cycle == null) cycle = FindAnyObjectByType<DayNightCycle>();

            if (director == null)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning("[Audio] AmbienceAudio found no GameAudioDirector; the ambience beds stay silent.", this);
                }
                return;
            }

            if (daySource == null)
            {
                dayCue = director.FindCue(GameAudioLibrary.AmbienceDay);
                nightCue = director.FindCue(GameAudioLibrary.AmbienceNight);

                daySource = director.CreateDedicatedVoice("AmbienceDay", transform, true);
                nightSource = director.CreateDedicatedVoice("AmbienceNight", transform, true);

                if (dayCue == null || !director.PrepareDedicatedVoice(daySource, dayCue, AudioGroup.Ambience))
                {
                    Debug.LogWarning("[Audio] The ambience.day cue could not be prepared.", this);
                    daySource = null;
                }
                else
                {
                    dayBaseVolume = dayCue.Volume;
                    daySource.Play();
                }

                if (nightCue == null || !director.PrepareDedicatedVoice(nightSource, nightCue, AudioGroup.Ambience))
                {
                    Debug.LogWarning("[Audio] The ambience.night cue could not be prepared.", this);
                    nightSource = null;
                }
                else
                {
                    nightBaseVolume = nightCue.Volume;
                    nightSource.Play();
                }

                // Start already at the level's own bed; only the crossfade fades in, never the choice of bed.
                StartAtCurrentBed();
            }
        }

        private void StartAtCurrentBed()
        {
            ObservedLocalMinutes = cycle != null ? cycle.LocalTimeOfDay : 540d;
            targetNightFactor = ComputeNightFactor(ObservedLocalMinutes);
            NightFactor = targetNightFactor;
            startupFade = 0f;
        }
    }
}
