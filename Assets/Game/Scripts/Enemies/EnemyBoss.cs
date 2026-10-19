using System;
using System.Collections.Generic;
using UnityEngine;

namespace JuegoTI.Enemies
{
    /// <summary>
    /// Marker and registry for the one unique boss of a level.
    ///
    /// It owns no combat logic: <see cref="EnemyController"/> still runs the same detect -> chase -> attack
    /// state machine and <see cref="EnemyHealth"/> still owns damage and the single death event. This component
    /// only (a) publishes the boss name the HUD shows, and (b) maintains the small active list the HUD reads,
    /// so the boss bar can never attach itself to a regular enemy and there can never be two registrations of
    /// the same boss.
    ///
    /// A boss removes itself the moment it dies, so a defeated boss can never be tracked again, while its
    /// <see cref="EnemyHealth.HealthChanged"/> has already published the zero that drains the bar.
    /// </summary>
    [DefaultExecutionOrder(-960)]
    [DisallowMultipleComponent]
    public sealed class EnemyBoss : MonoBehaviour
    {
        [Header("Identity")]
        [Tooltip("Name shown above the boss health bar.")]
        [SerializeField] private string displayName = "BOSS";
        [Tooltip("1 for the Level 01 boss, 2 for the Level 02 boss. Presentation only.")]
        [SerializeField, Min(1)] private int encounterTier = 1;

        [Header("Wiring")]
        [SerializeField] private EnemyHealth health;

        private static readonly List<EnemyBoss> registered = new List<EnemyBoss>();

        /// <summary>Raised after any boss registers or unregisters. The HUD listens instead of polling.</summary>
        public static event Action RegistryChanged;

        public static IReadOnlyList<EnemyBoss> Registered => registered;

        /// <summary>The boss currently alive in a loaded scene, or null. Never a regular enemy.</summary>
        public static EnemyBoss Current
        {
            get
            {
                for (int i = 0; i < registered.Count; i++)
                {
                    EnemyBoss boss = registered[i];
                    if (boss == null) continue;
                    if (!boss.IsAlive) continue;
                    if (!boss.gameObject.scene.IsValid()) continue;
                    return boss;
                }
                return null;
            }
        }

        public static int RegisteredCount => registered.Count;

        public string DisplayName => string.IsNullOrEmpty(displayName) ? name : displayName;
        public int EncounterTier => encounterTier;
        public EnemyHealth Health => health;
        public bool IsAlive => health != null && !health.IsDead;

        // Domain reload can be disabled in this project, so the static list is cleared explicitly before
        // every play session instead of trusting the previous run's leftovers.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistry()
        {
            registered.Clear();
            RegistryChanged = null;
        }

        private void Awake()
        {
            if (health == null) health = GetComponent<EnemyHealth>();
        }

        private void OnEnable()
        {
            if (health == null) health = GetComponent<EnemyHealth>();
            if (health != null)
            {
                health.Died -= HandleDied;
                health.Died += HandleDied;
            }
            Register();
        }

        private void OnDisable()
        {
            if (health != null) health.Died -= HandleDied;
            Unregister();
        }

        private void OnDestroy()
        {
            if (health != null) health.Died -= HandleDied;
            Unregister();
        }

        private void HandleDied()
        {
            // The bar has already received CurrentHealth == 0 through HealthChanged; dropping out of the
            // registry here is what stops the HUD from keeping a defeated boss on screen.
            Unregister();
        }

        private void Register()
        {
            if (registered.Contains(this)) return;
            registered.Add(this);
            RegistryChanged?.Invoke();
        }

        private void Unregister()
        {
            if (!registered.Remove(this)) return;
            RegistryChanged?.Invoke();
        }

        /// <summary>Validation hook: publishes the registry state without touching any gameplay value.</summary>
        public static void NotifyRegistryChangedForValidation()
        {
            RegistryChanged?.Invoke();
        }
    }
}
