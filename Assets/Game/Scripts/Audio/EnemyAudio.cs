using JuegoTI.Enemies;
using UnityEngine;

namespace JuegoTI.Audio
{
    /// <summary>
    /// Gives an enemy a voice: a footstep every stride while it walks, an attack cue when it swings, a hurt cue
    /// when it loses health and a death cue when it dies.
    ///
    /// Footsteps are driven by how far the body actually travelled, not by a timer, so an enemy that is standing
    /// still, blocked by a wall or dead makes no noise — and one that is chasing at full speed steps faster. It
    /// reads its own transform and the existing events; it never touches navigation, health or the AI state.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class EnemyAudio : MonoBehaviour
    {
        [SerializeField] private EnemyController controller;
        [SerializeField] private EnemyHealth health;
        [SerializeField] private GameAudioDirector director;

        [Header("Footsteps")]
        [Tooltip("Distance travelled between two steps. A slow shambling enemy and a fast one both sound natural.")]
        [SerializeField, Min(.2f)] private float strideDistance = 2.4f;

        [Tooltip("Below this horizontal speed the enemy counts as standing still.")]
        [SerializeField, Min(0f)] private float minimumFootstepSpeed = .4f;

        private bool subscribed;
        private bool tracking;
        private Vector3 lastPosition;
        private float lastHealth = -1f;

        public int FootstepCount { get; private set; }
        public int AttackSoundCount { get; private set; }
        public int HurtSoundCount { get; private set; }
        public int DeathSoundCount { get; private set; }
        public float DistanceAccumulator { get; private set; }
        public bool IsDead => health != null && health.IsDead;
        public float StrideDistance => strideDistance;
        public EnemyController Controller => controller;
        public EnemyHealth Health => health;

        private void Awake() { Resolve(); }
        private void OnEnable() { Resolve(); Subscribe(); }
        private void OnDisable() { Unsubscribe(); }

        /// <summary>Authoring entry point used by the installer and the harness.</summary>
        public void Configure(EnemyController enemyController, EnemyHealth enemyHealth, GameAudioDirector audioDirector)
        {
            Unsubscribe();
            controller = enemyController;
            health = enemyHealth;
            director = audioDirector;
            if (isActiveAndEnabled) { Resolve(); Subscribe(); }
        }

        private void Resolve()
        {
            if (controller == null) controller = GetComponent<EnemyController>();
            if (health == null) health = GetComponent<EnemyHealth>();
            if (director == null) director = GameAudioDirector.Instance;
        }

        private void Subscribe()
        {
            if (subscribed) return;
            if (controller != null) controller.Attacked += HandleAttacked;
            if (health != null)
            {
                health.HealthChanged += HandleHealthChanged;
                health.Died += HandleDied;
                lastHealth = health.CurrentHealth;
            }
            subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!subscribed) return;
            if (controller != null) controller.Attacked -= HandleAttacked;
            if (health != null)
            {
                health.HealthChanged -= HandleHealthChanged;
                health.Died -= HandleDied;
            }
            subscribed = false;
        }

        private void Update()
        {
            if (director == null) Resolve();
            if (director == null || IsDead) return;

            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f) return;

            Vector3 current = transform.position;
            if (!tracking) { lastPosition = current; tracking = true; return; }

            Vector3 delta = current - lastPosition;
            lastPosition = current;
            delta.y = 0f;

            float travelled = delta.magnitude;
            // Spawning, teleporting or being pushed by physics must not empty a whole clip of footsteps.
            if (travelled > 1.5f) { DistanceAccumulator = 0f; return; }

            if (travelled / deltaTime < minimumFootstepSpeed) return;

            DistanceAccumulator += travelled;
            float stride = Mathf.Max(.2f, strideDistance);
            while (DistanceAccumulator >= stride)
            {
                DistanceAccumulator -= stride;
                FootstepCount++;
                director.SetCaller(nameof(EnemyAudio));
                director.PlayCue(GameAudioLibrary.EnemyFootstep, AudioGroup.Enemies, current);
            }
        }

        private void HandleAttacked(double time)
        {
            if (director == null) Resolve();
            if (director == null) return;
            AttackSoundCount++;
            director.SetCaller(nameof(EnemyAudio));
            director.PlayCue(GameAudioLibrary.EnemyAttack, AudioGroup.Enemies, transform.position);
        }

        private void HandleHealthChanged(float current, float maximum)
        {
            float previous = lastHealth;
            lastHealth = current;

            // The very first callback after spawning only establishes the baseline.
            if (previous < 0f || current >= previous - .001f) return;

            // Health reaching zero is announced by Died; playing both would double the death sound.
            if (current <= 0f) return;

            if (director == null) Resolve();
            if (director == null) return;
            HurtSoundCount++;
            director.SetCaller(nameof(EnemyAudio));
            director.PlayCue(GameAudioLibrary.EnemyHurt, AudioGroup.Enemies, transform.position);
        }

        private void HandleDied()
        {
            if (director == null) Resolve();
            DeathSoundCount++;
            DistanceAccumulator = 0f;
            if (director == null) return;
            director.SetCaller(nameof(EnemyAudio));
            director.PlayCue(GameAudioLibrary.EnemyDeath, AudioGroup.Enemies, transform.position);
        }
    }
}
