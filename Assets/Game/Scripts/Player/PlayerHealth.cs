using System;
using JuegoTI.Combat;
using JuegoTI.Game;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JuegoTI.Player
{
    [DefaultExecutionOrder(-970)]
    [DisallowMultipleComponent]
    public sealed class PlayerHealth : MonoBehaviour, IDamageable
    {
        [SerializeField, Min(1)] private float maxHealth = 100f;
        public float MaxHealth => maxHealth;
        public float CurrentHealth { get; private set; }
        public bool IsDead { get; private set; }
        public bool RetryInProgress { get; private set; }
        public int DeathCount { get; private set; }
        public event Action<float, float> HealthChanged;
        public event Action Died;

        private FpsPlayerController playerController;

        private void Awake()
        {
            CurrentHealth = maxHealth;
            playerController = GetComponent<FpsPlayerController>();
        }

        public void TakeDamage(float damage)
        {
            if (IsDead || damage <= 0 || float.IsNaN(damage) || float.IsInfinity(damage)) return;
            if (playerController != null && playerController.IsDashInvulnerable) return;
            CurrentHealth = Mathf.Max(0, CurrentHealth - damage);
            if (CurrentHealth <= 0) { IsDead = true; DeathCount++; }
            if (playerController != null) playerController.AddCameraShake(Mathf.Lerp(0.24f, 0.55f, Mathf.Clamp01(damage / 25f)));
            HealthChanged?.Invoke(CurrentHealth, maxHealth);
            if (!IsDead) return;
            Debug.Log("[Player] HAS MUERTO; press R to retry the current level.", this);
            Died?.Invoke();
        }

        public void Heal(float amount)
        {
            if (IsDead || amount <= 0 || float.IsNaN(amount) || float.IsInfinity(amount)) return;
            CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + amount);
            HealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        public void RetryCurrentLevel()
        {
            if (!IsDead || RetryInProgress) return;
            // A portal scene transition already owns the scene load; a second overlapping request is refused
            // so exactly one LoadSceneAsync can ever be in flight.
            if (SceneTransitionService.IsTransitioning)
            {
                Debug.Log("[Player] Retry ignored: a scene transition is already loading the next scene.", this);
                return;
            }
            string path = gameObject.scene.path;
            if (!Application.CanStreamedLevelBeLoaded(path))
            {
                Debug.LogError("[Player] Cannot retry unregistered scene: " + path, this);
                return;
            }
            RetryInProgress = true;
            GamePauseState.Reset();
            // GameSession is not reset or replaced. The old player/clock are scene-local.
            Debug.Log($"[Player] Retrying {path}; preserving {GameSession.Instance.CurrentTime:F3} absolute minutes.", this);
            try
            {
                if (SceneManager.LoadSceneAsync(path, LoadSceneMode.Single) == null)
                    throw new InvalidOperationException("LoadSceneAsync returned no operation.");
            }
            catch (Exception e)
            {
                RetryInProgress = false;
                Debug.LogError("[Player] Retry failed: " + e.Message, this);
            }
        }
    }
}
