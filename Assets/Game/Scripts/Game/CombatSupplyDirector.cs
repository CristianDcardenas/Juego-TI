using System;
using JuegoTI.Enemies;
using JuegoTI.Player;
using JuegoTI.Waves;
using UnityEngine;

namespace JuegoTI.Game
{
    /// <summary>
    /// Rewards smart play across waves:
    /// - Defeated enemies drop tactical HealthPickups (adaptive chance based on current player HP,
    ///   guaranteed on Boss defeat) capped at 3 active medkits.
    /// - Clearing intermediate waves grants a tactical recovery pulse (+20 HP) and score bonus.
    /// - Clearing the final wave awards a completion score bonus.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(40)]
    public sealed class CombatSupplyDirector : MonoBehaviour
    {
        private const int MaxActiveMedkits = 3;
        private const float InterWaveHealAmount = 20f;
        private const int WaveClearScoreBonus = 250;
        private const int CampaignClearBonus = 1000;

        public static event Action<string, Color> TacticalNotice;

        private WaveManager waveManager;
        private PlayerHealth playerHealth;
        private int dropSeed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            TacticalNotice = null;
        }

        private void Start()
        {
            playerHealth = GetComponent<PlayerHealth>();
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                if (waveManager == null) waveManager = root.GetComponentInChildren<WaveManager>(true);
                if (playerHealth == null) playerHealth = root.GetComponentInChildren<PlayerHealth>(true);
            }

            if (waveManager != null)
            {
                waveManager.OnEnemyDefeated -= HandleEnemyDefeated;
                waveManager.OnEnemyDefeated += HandleEnemyDefeated;
                waveManager.OnWaveCleared -= HandleWaveCleared;
                waveManager.OnWaveCleared += HandleWaveCleared;
                waveManager.OnBossSpawned -= HandleBossSpawned;
                waveManager.OnBossSpawned += HandleBossSpawned;
                waveManager.OnAllWavesCompleted -= HandleAllWavesCompleted;
                waveManager.OnAllWavesCompleted += HandleAllWavesCompleted;
            }

            HealthPickup.AnyCollected -= HandleMedkitCollected;
            HealthPickup.AnyCollected += HandleMedkitCollected;

            AnnounceLevelEntry();
        }

        private void OnDisable()
        {
            if (waveManager != null)
            {
                waveManager.OnEnemyDefeated -= HandleEnemyDefeated;
                waveManager.OnWaveCleared -= HandleWaveCleared;
                waveManager.OnBossSpawned -= HandleBossSpawned;
                waveManager.OnAllWavesCompleted -= HandleAllWavesCompleted;
            }
            HealthPickup.AnyCollected -= HandleMedkitCollected;
        }

        private void AnnounceLevelEntry()
        {
            string sceneName = gameObject.scene.name;
            if (sceneName.Contains("Level01"))
                EmitNotice("NIVEL 1 — BOSQUE MALDITO", new Color(0.55f, 0.92f, 0.65f));
            else if (sceneName.Contains("Level02"))
                EmitNotice("NIVEL 2 — RUINAS CORRUPTAS", new Color(0.75f, 0.62f, 1.0f));
        }

        private void HandleEnemyDefeated(EnemyHealth enemy, int defeated, int target)
        {
            if (enemy == null || playerHealth == null || playerHealth.IsDead) return;
            if (HealthPickup.ActivePickups.Count >= MaxActiveMedkits) return;

            bool isBoss = enemy.GetComponent<EnemyBoss>() != null;
            float hpFraction = playerHealth.MaxHealth > 0f ? playerHealth.CurrentHealth / playerHealth.MaxHealth : 1f;

            float dropChance = isBoss ? 1.0f
                : hpFraction < 0.45f ? 0.65f
                : hpFraction < 0.75f ? 0.38f
                : 0.16f;

            dropSeed++;
            float roll = UnityEngine.Random.value;
            if (roll > dropChance) return;

            Vector3 spawnPos = enemy.transform.position;
            if (Physics.Raycast(spawnPos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 5f, ~0, QueryTriggerInteraction.Ignore))
                spawnPos = hit.point;

            HealthPickup.Spawn(spawnPos, isBoss ? 40f : 25f);
        }

        private void HandleWaveCleared(int clearedWave, int totalWaves)
        {
            if (GameSession.Instance != null) GameSession.Instance.AddBonusScore(WaveClearScoreBonus);

            if (clearedWave < totalWaves && playerHealth != null && !playerHealth.IsDead)
            {
                float heal = Mathf.Round(InterWaveHealAmount * GameSettings.HealthPickupBonusMultiplier);
                bool healed = playerHealth.CurrentHealth < playerHealth.MaxHealth - 0.5f;
                if (healed) playerHealth.Heal(heal);
                string msg = healed
                    ? $"OLEADA {clearedWave} DESPEJADA · +{heal:0} SALUD · +{WaveClearScoreBonus} PTS"
                    : $"OLEADA {clearedWave} DESPEJADA · +{WaveClearScoreBonus} PTS";
                EmitNotice(msg, new Color(0.45f, 0.92f, 0.58f));
            }
        }

        private void HandleBossSpawned(EnemyHealth boss)
        {
            EnemyBoss marker = boss != null ? boss.GetComponent<EnemyBoss>() : null;
            string bossName = marker != null ? marker.DisplayName : "JEFE";
            EmitNotice($"¡JEFE EN CAMPO: {bossName}!", new Color(1f, 0.36f, 0.34f));
        }

        private void HandleAllWavesCompleted()
        {
            string sceneName = gameObject.scene.name;
            if (sceneName.Contains("Level01"))
            {
                EmitNotice("¡PORTAL DESBLOQUEADO! AVANZA HACIA EL PORTAL", new Color(0.42f, 0.95f, 1f));
            }
            else if (sceneName.Contains("Level02"))
            {
                if (GameSession.Instance != null) GameSession.Instance.AddBonusScore(CampaignClearBonus);
                EmitNotice("¡TODAS LAS OLEADAS DERROTADAS!", new Color(0.55f, 1f, 0.68f));
            }
        }

        private void HandleMedkitCollected(int healed)
        {
            EmitNotice($"BOTIQUÍN RECOGIDO · +{healed} SALUD", new Color(0.36f, 0.95f, 0.52f));
        }

        public static void EmitNotice(string message, Color color)
        {
            if (!string.IsNullOrEmpty(message)) TacticalNotice?.Invoke(message, color);
        }
    }
}
