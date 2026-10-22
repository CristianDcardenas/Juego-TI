using JuegoTI.Player;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// The player's own body feedback: a hurt cue scaled by how much health was lost, and a death cue.
    ///
    /// It listens to <see cref="PlayerHealth"/> only. It cannot heal, damage, retry or revive anything; the death
    /// cue exists purely so the player hears the moment the HUD death overlay appears.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlayerFeedbackAudio : MonoBehaviour
    {
        [SerializeField] private PlayerHealth health;
        [SerializeField] private GameAudioDirector director;

        [Tooltip("Health lost below this value is ignored so tiny chip damage does not machine-gun the cue.")]
        [SerializeField, Min(0f)] private float minimumDamageForCue = .5f;

        private bool subscribed;
        private float lastHealth = -1f;

        public int HurtSoundCount { get; private set; }
        public int DeathSoundCount { get; private set; }
        public float LastDamageAmount { get; private set; }
        public float LastVolumeScale { get; private set; }
        public PlayerHealth Health => health;

        private void Awake() { Resolve(); }
        private void OnEnable() { Resolve(); Subscribe(); }
        private void OnDisable() { Unsubscribe(); }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(PlayerHealth target, GameAudioDirector audioDirector)
        {
            Unsubscribe();
            health = target;
            director = audioDirector;
            if (isActiveAndEnabled) { Resolve(); Subscribe(); }
        }

        private void Resolve()
        {
            if (health == null) health = GetComponentInParent<PlayerHealth>();
            if (director == null) director = GetComponentInParent<GameAudioDirector>();
            if (director == null) director = GameAudioDirector.Instance;
        }

        private void Subscribe()
        {
            if (subscribed || health == null) return;
            health.HealthChanged += HandleHealthChanged;
            health.Died += HandleDied;
            lastHealth = health.CurrentHealth;
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (health != null)
            {
                health.HealthChanged -= HandleHealthChanged;
                health.Died -= HandleDied;
            }
            subscribed = false;
        }

        private void HandleHealthChanged(float current, float maximum)
        {
            float previous = lastHealth;
            lastHealth = current;

            if (previous < 0f || current >= previous) return;

            float lost = previous - current;
            if (lost < minimumDamageForCue) return;
            if (current <= 0f) return;      // the death cue owns that moment

            LastDamageAmount = lost;
            // A heavier hit is louder, but the cue never exceeds its authored ceiling. The knee sits on one
            // standard enemy melee hit (10 damage), so every real hit plays the authored hurt clip at full strength
            // and only lighter chip damage is trimmed.
            LastVolumeScale = Mathf.Lerp(.55f, 1f, Mathf.Clamp01(lost / 10f));
            HurtSoundCount++;
            Play(GameAudioLibrary.PlayerHurt, LastVolumeScale);
        }

        private void HandleDied()
        {
            DeathSoundCount++;
            LastVolumeScale = 1f;
            Play(GameAudioLibrary.PlayerDeath, 1f);
        }

        private void Play(string cueId, float volumeScale)
        {
            if (director == null) Resolve();
            if (director == null) return;
            director.SetCaller(nameof(PlayerFeedbackAudio));
            director.PlayCue(cueId, AudioGroup.PlayerFeedback, transform.position, volumeScale);
        }
    }
}
