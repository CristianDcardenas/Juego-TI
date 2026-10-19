using JuegoTI.Game;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// Plays the collection chime for an ammunition pickup.
    ///
    /// It hooks <see cref="AmmoPickup.Collected"/>, which only fires for the single accepted collection, so a
    /// refused collection against a full reserve makes no sound. The sound is played from the pool owned by the
    /// player's director rather than from the pickup, which is important because the pickup destroys itself in
    /// the same frame.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PickupAudio : MonoBehaviour
    {
        [SerializeField] private AmmoPickup pickup;
        [SerializeField] private GameAudioDirector director;

        private bool subscribed;

        public int PickupSoundCount { get; private set; }
        public Vector3 LastSoundPosition { get; private set; }
        public AmmoPickup Pickup => pickup;

        private void Awake() { Resolve(); }
        private void OnEnable() { Resolve(); Subscribe(); }
        private void OnDisable() { Unsubscribe(); }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(AmmoPickup target, GameAudioDirector audioDirector)
        {
            Unsubscribe();
            pickup = target;
            director = audioDirector;
            if (isActiveAndEnabled) { Resolve(); Subscribe(); }
        }

        private void Resolve()
        {
            if (pickup == null) pickup = GetComponent<AmmoPickup>();
            if (director == null) director = GameAudioDirector.Instance;
        }

        private void Subscribe()
        {
            if (subscribed || pickup == null) return;
            pickup.Collected += HandleCollected;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (pickup != null) pickup.Collected -= HandleCollected;
            subscribed = false;
        }

        private void HandleCollected(AmmoPickup source, int acceptedAmount)
        {
            LastSoundPosition = transform.position;
            PickupSoundCount++;
            if (director == null) director = GameAudioDirector.Instance;
            if (director == null) return;
            director.SetCaller(nameof(PickupAudio));
            director.PlayCue(GameAudioLibrary.PickupAmmo, AudioGroup.Interactions, LastSoundPosition);
        }
    }
}
