using JuegoTI.Portal;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// The level's voice at the portal: the fanfare when it unlocks, and the teleport sound when the player
    /// is actually accepted through it.
    ///
    /// It observes <see cref="LevelPortal.StateChanged"/> and reads the portal's own latches to tell the two
    /// events apart: <see cref="LevelPortal.HasConsumedEntry"/> is false for the unlock and true for the one
    /// accepted entry, so a locked portal, a proximity, an enemy overlap or a duplicate callback can never
    /// produce a teleport sound, and the entry can never be heard as a second fanfare. It never unlocks,
    /// enters or transitions anything: the portal's waves gate stays the single authority.
    ///
    /// The teleport cue is the one sound in the game that must outlive its level, so it does not use the
    /// director's one-shot pool — that pool lives on the player's scene-local AudioRig and dies with Level01.
    /// It plays from one fully 2D voice parented to the persistent soundtrack owner instead, which keeps it
    /// audible through the black frame and, if the clip is longer than the transition, lets it finish in the
    /// destination level. No second AudioListener is created.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PortalAudio : MonoBehaviour
    {
        [SerializeField] private LevelPortal portal;
        [SerializeField] private GameAudioDirector director;

        [Tooltip("How often an unbound rig looks for the level's portal.")]
        [SerializeField, Min(.1f)] private float resolveIntervalSeconds = .5f;

        private bool subscribed;
        private float nextResolveAt;
        private bool unlockAnnounced;
        private bool teleportAnnounced;
        private AudioSource teleportVoice;

        public int UnlockSoundCount { get; private set; }
        public int TeleportSoundCount { get; private set; }
        public bool Bound => portal != null;
        public bool UnlockAnnounced => unlockAnnounced;
        public bool TeleportAnnounced => teleportAnnounced;
        public LevelPortal Portal => portal;

        /// <summary>The persistent 2D voice the teleport cue plays on, or null before the first entry.</summary>
        public AudioSource TeleportVoice => teleportVoice;
        public string TeleportClipName => teleportVoice != null && teleportVoice.clip != null ? teleportVoice.clip.name : string.Empty;
        public float TeleportEffectiveVolume => teleportVoice != null ? teleportVoice.volume : 0f;
        public bool TeleportIsPlaying => teleportVoice != null && teleportVoice.isPlaying;
        public float TeleportPlaybackPosition => teleportVoice != null && teleportVoice.clip != null ? teleportVoice.time : -1f;

        /// <summary>True once the teleport voice has been promoted out of the level's scene.</summary>
        public bool TeleportSurvivesSceneUnload =>
            teleportVoice != null && teleportVoice.gameObject.scene.name == "DontDestroyOnLoad";

        private void Awake() { Resolve(); }
        private void OnEnable() { Resolve(); Subscribe(); }
        private void OnDisable() { Unsubscribe(); }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(LevelPortal target, GameAudioDirector audioDirector)
        {
            Unsubscribe();
            portal = target;
            director = audioDirector;
            if (isActiveAndEnabled) { Resolve(); Subscribe(); }
        }

        private void Update()
        {
            if (portal != null) return;
            if (Time.unscaledTime < nextResolveAt) return;
            nextResolveAt = Time.unscaledTime + Mathf.Max(.1f, resolveIntervalSeconds);
            Resolve();
            if (portal != null) Subscribe();
        }

        private void Resolve()
        {
            if (portal == null) portal = FindAnyObjectByType<LevelPortal>(FindObjectsInactive.Include);
            if (director == null) director = GetComponentInParent<GameAudioDirector>();
            if (director == null) director = GameAudioDirector.Instance;
        }

        private void Subscribe()
        {
            if (subscribed || portal == null) return;
            portal.StateChanged += HandleStateChanged;
            subscribed = true;
            // A portal that is already unlocked when this rig appears (a later object activating, for example)
            // must not fire the unlock fanfare again; only a real locked-to-unlocked change does.
            if (portal.IsUnlocked) unlockAnnounced = true;
            // The same is true of a portal whose single accepted entry has already happened.
            if (portal.HasConsumedEntry) teleportAnnounced = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (portal != null) portal.StateChanged -= HandleStateChanged;
            subscribed = false;
        }

        private void HandleStateChanged()
        {
            if (portal == null) return;

            // Entry is read first: it is the only state that owns a teleport sound, and it raises the very
            // same event the unlock does.
            if (portal.HasConsumedEntry)
            {
                if (teleportAnnounced) return;
                teleportAnnounced = true;
                TeleportSoundCount++;
                PlayTeleport();
                return;
            }

            if (unlockAnnounced || !portal.IsUnlocked) return;
            unlockAnnounced = true;
            UnlockSoundCount++;

            if (director == null) director = GameAudioDirector.Instance;
            if (director == null) return;
            director.SetCaller(nameof(PortalAudio));
            director.PlayCue(GameAudioLibrary.PortalUnlock, AudioGroup.Interactions, portal.transform.position);
        }

        /// <summary>One accepted entry, one playback. Everything else is refused upstream by the portal.</summary>
        private void PlayTeleport()
        {
            if (director == null) director = GameAudioDirector.Instance;

            AudioCue cue = director != null ? director.FindCue(GameAudioLibrary.PortalTeleport) : null;
            if (cue == null)
            {
                Debug.LogError($"[Audio] The library has no '{GameAudioLibrary.PortalTeleport}' cue; the portal " +
                    "entry stays silent.", this);
                return;
            }

            AudioClip[] clips = director.ResolveClips(cue);
            if (clips == null || clips.Length == 0)
            {
                Debug.LogError($"[Audio] Cue '{cue.Id}' resolves to no clip; the portal entry stays silent.", this);
                return;
            }

            AudioClip clip = clips[0];
            // Master trim only: the teleport is the dominant cue of the transition, so it is deliberately
            // not pushed down by the interaction group trim an ordinary interaction cue would get.
            float volume = Mathf.Clamp01(cue.Volume * director.GainFor(AudioGroup.Master));

            AudioSource voice = EnsureTeleportVoice();
            voice.clip = clip;
            voice.loop = false;
            voice.pitch = 1f;
            voice.volume = volume;
            voice.spatialBlend = 0f;    // 2D: fully audible wherever the listener ends up
            voice.dopplerLevel = 0f;
            voice.priority = 0;         // never the first voice Unity drops during the load
            voice.Play();

            director.SetCaller(nameof(PortalAudio));
            director.RecordExternalPlayback(cue, AudioGroup.Master, transform.position, volume, 1f, clip, voice);

            // The bed is already on its way to silence. This only tells it that the next load is the portal's
            // destination, so that load restores the music instead of being treated as a retry.
            if (MusicAudio.Instance != null) MusicAudio.Instance.BeginPortalTransition();

            Debug.Log($"[Audio] Teleport entry cue '{clip.name}' played once at {volume:F4} " +
                $"({clip.length:F2}s, 2D, one-shot) on the persistent voice; the scene load cannot cut it short.", this);
        }

        private AudioSource EnsureTeleportVoice()
        {
            if (teleportVoice != null) return teleportVoice;

            var host = new GameObject("PortalTeleportVoice");

            // Riding on the already persistent soundtrack owner means this one-shot outlives Level01 without
            // adding a second DontDestroyOnLoad root — and with no AudioSource of its own it adds no listener.
            MusicAudio music = MusicAudio.Instance;
            if (music != null)
            {
                host.transform.SetParent(music.transform, false);
            }
            else
            {
                host.transform.SetParent(null, true);
                DontDestroyOnLoad(host);
            }

            teleportVoice = host.AddComponent<AudioSource>();
            teleportVoice.playOnAwake = false;
            teleportVoice.loop = false;
            teleportVoice.spatialBlend = 0f;
            teleportVoice.dopplerLevel = 0f;
            teleportVoice.spatialize = false;
            teleportVoice.pitch = 1f;
            teleportVoice.priority = 0;
            teleportVoice.mute = false;
            teleportVoice.bypassEffects = true;
            teleportVoice.bypassListenerEffects = true;
            teleportVoice.bypassReverbZones = true;
            return teleportVoice;
        }
    }
}
