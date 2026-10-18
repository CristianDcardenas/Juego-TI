using JuegoTI.Portal;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// Announces the portal unlocking, from wherever the portal currently is in the level.
    ///
    /// It observes <see cref="LevelPortal.StateChanged"/> and plays once when the portal becomes unlocked. It
    /// never unlocks, enters or transitions anything: the portal's own waves gate stays the single authority.
    /// The portal is resolved lazily so the rig does not need a scene reference and the scene file is untouched.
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

        public int UnlockSoundCount { get; private set; }
        public bool Bound => portal != null;
        public bool UnlockAnnounced => unlockAnnounced;
        public LevelPortal Portal => portal;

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
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (portal != null) portal.StateChanged -= HandleStateChanged;
            subscribed = false;
        }

        private void HandleStateChanged()
        {
            if (portal == null || unlockAnnounced || !portal.IsUnlocked) return;
            unlockAnnounced = true;
            UnlockSoundCount++;

            if (director == null) director = GameAudioDirector.Instance;
            if (director == null) return;
            director.SetCaller(nameof(PortalAudio));
            director.PlayCue(GameAudioLibrary.PortalUnlock, AudioGroup.Interactions, portal.transform.position);
        }
    }
}
