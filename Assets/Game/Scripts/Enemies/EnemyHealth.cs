using System;
using JuegoTI.Combat;
using JuegoTI.Game;
using UnityEngine;

namespace JuegoTI.Enemies
{
    // Damage contract for the basic enemy: exactly like PlayerHealth it is idempotent, ignores
    // invalid values, and emits Died at most once. It owns no navigation, collision or visual
    // concerns - EnemyController reacts to Died.
    [DefaultExecutionOrder(-965)]
    [DisallowMultipleComponent]
    public sealed class EnemyHealth : MonoBehaviour, IDamageable
    {
        [SerializeField] private EnemyConfig config;

        private float maxHealth = 75f;

        public float MaxHealth => maxHealth;
        public float CurrentHealth { get; private set; }
        public bool IsDead { get; private set; }
        public int Hits { get; private set; }
        public int DeathCount { get; private set; }
        public float LastDamage { get; private set; }
        public float TotalDamage { get; private set; }
        public EnemyConfig Configuration => config;
        public event Action<float, float> HealthChanged;
        public event Action Died;

        // Safe to call from either component's Awake: it re-derives the pool from the asset, so
        // EnemyHealth does not depend on its own serialized reference being the one that is set.
        public void Configure(EnemyConfig value)
        {
            config = value;
            if (config == null) return;
            maxHealth = Mathf.Max(1f, Mathf.Round(config.MaxHealth * GameSettings.EnemyHealthMultiplier));
            if (!IsDead) CurrentHealth = maxHealth;
        }

        private void Awake()
        {
            float baseHp = config != null ? config.MaxHealth : maxHealth;
            maxHealth = Mathf.Max(1f, Mathf.Round(baseHp * GameSettings.EnemyHealthMultiplier));
            CurrentHealth = maxHealth;
        }

        public void TakeDamage(float damage)
        {
            if (IsDead || damage <= 0f || float.IsNaN(damage) || float.IsInfinity(damage)) return;
            Hits++;
            LastDamage = damage;
            TotalDamage += damage;
            CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);
            if (CurrentHealth <= 0f) { IsDead = true; DeathCount++; }
            HealthChanged?.Invoke(CurrentHealth, maxHealth);
            if (!IsDead) return;
            Debug.Log($"[Enemy] {name} defeated by {Hits} hits totalling {TotalDamage:F0} damage; one death event.", this);
            Died?.Invoke();
        }
    }
}
