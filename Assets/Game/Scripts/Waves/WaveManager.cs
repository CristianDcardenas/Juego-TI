using System;
using System.Collections.Generic;
using JuegoTI.Enemies;
using JuegoTI.Player;
using UnityEngine;
using UnityEngine.AI;

namespace JuegoTI.Waves
{
    [DefaultExecutionOrder(-50)]
    [DisallowMultipleComponent]
    public sealed class WaveManager : MonoBehaviour
    {
        [Header("Wave Configuration")]
        [SerializeField] private GameObject enemyPrefab;
        [SerializeField] private Transform[] spawnPoints = new Transform[0];
        [SerializeField] private int[] enemiesPerWave = { 3, 4, 5 };
        [SerializeField, Min(0.1f)] private float spawnDelay = 1.5f;
        [SerializeField, Min(0.1f)] private float interWaveDelay = 6f;
        [SerializeField, Min(1)] private int maxSimultaneousAlive = 5;
        [SerializeField] private Transform spawnedEnemiesParent;

        // ---- Boss encounter ---------------------------------------------------------------------
        // Additive: when a boss prefab is assigned it joins the boss wave exactly once and is then counted
        // with the rest of that wave's living enemies, so "all waves cleared" can never fire while it stands.
        [Header("Boss Encounter")]
        [Tooltip("Optional. The level's unique boss. Spawned once, at the start of the boss wave.")]
        [SerializeField] private GameObject bossPrefab;
        [Tooltip("1-based wave the boss joins. 0 or less means the final wave.")]
        [SerializeField, Min(0)] private int bossWaveIndex;

        private readonly List<EnemyHealth> aliveEnemies = new List<EnemyHealth>();
        private readonly List<EnemyHealth> allSpawnedInSession = new List<EnemyHealth>();
        private readonly List<double> spawnTimestamps = new List<double>();
        private readonly List<double> waveStartTimes = new List<double>();
        private readonly List<double> waveClearedTimes = new List<double>();

        private Transform playerSpawnTransform;
        private int currentWaveIndex = -1;
        private int currentWaveTargetCount;
        private int currentWaveSpawnedCount;
        private int currentWaveDefeatedCount;
        private double nextSpawnAt;
        private double nextWaveAt;
        private bool waveActive;
        private bool waitingBetweenWaves;
        private bool allWavesCompleted;
        private bool startupFailed;
        private int nextSpawnPointCursor;
        private bool bossSpawned;
        private EnemyHealth bossHealth;

        public int CurrentWaveIndex => currentWaveIndex;
        public int CurrentWaveNumber => currentWaveIndex >= 0 ? currentWaveIndex + 1 : 0;
        public int TotalWaveCount => enemiesPerWave != null ? enemiesPerWave.Length : 0;
        public int EnemiesAlive => aliveEnemies.Count;
        public int EnemiesWaitingToSpawn => waveActive ? Mathf.Max(0, currentWaveTargetCount - currentWaveSpawnedCount) : 0;
        public int CurrentWaveTargetCount => currentWaveTargetCount;
        public int CurrentWaveSpawnedCount => currentWaveSpawnedCount;
        public int CurrentWaveDefeatedCount => currentWaveDefeatedCount;
        public int PeakSimultaneousAlive { get; private set; }
        public int TotalSpawnedCount => allSpawnedInSession.Count;
        public int TotalDefeatedCount { get; private set; }
        public int AllWavesCompletedFireCount { get; private set; }
        public float SpawnDelay => spawnDelay;
        public float InterWaveDelay => interWaveDelay;
        public int MaxSimultaneousAlive => maxSimultaneousAlive;
        public GameObject EnemyPrefab => enemyPrefab;
        public IReadOnlyList<Transform> SpawnPoints => spawnPoints;
        public IReadOnlyList<int> EnemiesPerWave => enemiesPerWave;
        public IReadOnlyList<EnemyHealth> AliveEnemies => aliveEnemies;
        public IReadOnlyList<EnemyHealth> AllSpawnedEnemies => allSpawnedInSession;
        public IReadOnlyList<double> SpawnTimestamps => spawnTimestamps;
        public IReadOnlyList<double> WaveStartTimes => waveStartTimes;
        public IReadOnlyList<double> WaveClearedTimes => waveClearedTimes;
        public bool IsWaveActive => waveActive;
        public bool IsWaitingBetweenWaves => waitingBetweenWaves;
        public bool AllWavesCompleted => allWavesCompleted;
        public bool StartupFailed => startupFailed;
        public GameObject BossPrefab => bossPrefab;
        public bool HasBossConfigured => bossPrefab != null;
        public bool BossSpawned => bossSpawned;
        public EnemyHealth Boss => bossHealth;
        public int BossWaveNumber => ResolveBossWaveIndex() + 1;
        public double NextSpawnTime => nextSpawnAt;
        public double NextWaveStartTime => nextWaveAt;

        public event Action StateChanged;
        public event Action<int, int> OnWaveStarted;
        public event Action<int, int> OnWaveCleared;
        public event Action<EnemyController, int, int> OnEnemySpawned;
        public event Action<EnemyHealth, int, int> OnEnemyDefeated;
        public event Action OnAllWavesCompleted;
        public event Action<EnemyHealth> OnBossSpawned;

        private void Awake()
        {
            if (!ValidateConfiguration())
            {
                startupFailed = true;
                enabled = false;
                return;
            }

            if (spawnedEnemiesParent == null)
            {
                var container = new GameObject("SpawnedWaveEnemies");
                container.transform.SetParent(transform, false);
                spawnedEnemiesParent = container.transform;
            }
        }

        private void Start()
        {
            if (!enabled || startupFailed) return;

            if (!ValidateSpawnPointsOnNavMesh())
            {
                startupFailed = true;
                enabled = false;
                return;
            }

            BeginWave(0);
        }

        private void Update()
        {
            if (startupFailed || allWavesCompleted) return;

            double now = Time.timeAsDouble;

            if (waitingBetweenWaves)
            {
                if (now + 0.000001 >= nextWaveAt)
                {
                    waitingBetweenWaves = false;
                    BeginWave(currentWaveIndex + 1);
                }
                return;
            }

            if (!waveActive) return;

            if (currentWaveSpawnedCount < currentWaveTargetCount &&
                aliveEnemies.Count < maxSimultaneousAlive &&
                now + 0.000001 >= nextSpawnAt)
            {
                if (!SpawnNextEnemy(now))
                {
                    startupFailed = true;
                    waveActive = false;
                    enabled = false;
                    StateChanged?.Invoke();
                    return;
                }
            }
        }

        private bool ValidateConfiguration()
        {
            if (enemyPrefab == null)
            {
                Debug.LogError("[Wave] Enemy prefab is not assigned on WaveManager.", this);
                return false;
            }

            var controller = enemyPrefab.GetComponent<EnemyController>();
            var health = enemyPrefab.GetComponent<EnemyHealth>();
            var agent = enemyPrefab.GetComponent<NavMeshAgent>();
            if (controller == null || health == null || agent == null || controller.Configuration == null || !controller.Configuration.IsValid)
            {
                Debug.LogError("[Wave] Enemy prefab must have valid NavMeshAgent, EnemyHealth, EnemyController and EnemyConfig.", this);
                return false;
            }

            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                Debug.LogError("[Wave] At least one spawn point must be assigned on WaveManager.", this);
                return false;
            }

            for (int i = 0; i < spawnPoints.Length; i++)
            {
                if (spawnPoints[i] == null)
                {
                    Debug.LogError($"[Wave] Spawn point at index {i} is null.", this);
                    return false;
                }
            }

            if (enemiesPerWave == null || enemiesPerWave.Length == 0)
            {
                Debug.LogError("[Wave] At least one wave entry must be configured.", this);
                return false;
            }

            for (int i = 0; i < enemiesPerWave.Length; i++)
            {
                if (enemiesPerWave[i] <= 0 || enemiesPerWave[i] > maxSimultaneousAlive)
                {
                    Debug.LogError($"[Wave] Wave {i + 1} enemy count ({enemiesPerWave[i]}) must be between 1 and maxSimultaneousAlive ({maxSimultaneousAlive}).", this);
                    return false;
                }
            }

            if (spawnDelay <= 0f || interWaveDelay <= 0f || maxSimultaneousAlive <= 0)
            {
                Debug.LogError("[Wave] Delays and maxSimultaneousAlive must be positive.", this);
                return false;
            }

            // A broken boss prefab must never brick the whole wave director: the encounter is dropped and the
            // regular waves run exactly as before, while the error stays loud in the console.
            if (bossPrefab != null)
            {
                var bossController = bossPrefab.GetComponent<EnemyController>();
                var bossHealthComponent = bossPrefab.GetComponent<EnemyHealth>();
                var bossAgent = bossPrefab.GetComponent<NavMeshAgent>();
                if (bossController == null || bossHealthComponent == null || bossAgent == null)
                {
                    Debug.LogError("[Wave] bossPrefab must have a NavMeshAgent, EnemyHealth and EnemyController; " +
                                   "the boss encounter is disabled for this scene.", this);
                    bossPrefab = null;
                }
            }

            return true;
        }

        private bool ValidateSpawnPointsOnNavMesh()
        {
            ResolvePlayerSpawnReference();
            Vector3 targetPos = playerSpawnTransform != null ? playerSpawnTransform.position : Vector3.zero;
            if (NavMesh.SamplePosition(targetPos, out NavMeshHit targetHit, 2f, NavMesh.AllAreas))
            {
                targetPos = targetHit.position;
            }

            for (int i = 0; i < spawnPoints.Length; i++)
            {
                Transform marker = spawnPoints[i];
                if (!NavMesh.SamplePosition(marker.position, out NavMeshHit hit, 1f, NavMesh.AllAreas))
                {
                    Debug.LogError($"[Wave] Spawn point '{marker.name}' at {marker.position} has no baked NavMesh within 1.0 m.", this);
                    return false;
                }

                var path = new NavMeshPath();
                if (!NavMesh.CalculatePath(hit.position, targetPos, NavMesh.AllAreas, path) ||
                    path.status != NavMeshPathStatus.PathComplete)
                {
                    Debug.LogError($"[Wave] Spawn point '{marker.name}' at {hit.position} cannot reach the playable arena (path status: {path.status}).", this);
                    return false;
                }
            }

            return true;
        }

        // Resolved once, from the level's own authored PlayerSpawn marker: no scene-wide search, and
        // the spawn facing is therefore stable regardless of where the player currently stands.
        private void ResolvePlayerSpawnReference()
        {
            if (playerSpawnTransform != null) return;

            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name != "LevelRoot") continue;
                Transform marker = root.transform.Find("FutureGameplayMarkers/PlayerSpawn");
                if (marker != null)
                {
                    playerSpawnTransform = marker;
                    return;
                }
            }
        }

        private void BeginWave(int waveIndex)
        {
            if (waveIndex < 0 || waveIndex >= enemiesPerWave.Length) return;

            currentWaveIndex = waveIndex;
            currentWaveTargetCount = enemiesPerWave[waveIndex];
            currentWaveSpawnedCount = 0;
            currentWaveDefeatedCount = 0;
            waitingBetweenWaves = false;
            waveActive = true;

            double now = Time.timeAsDouble;
            waveStartTimes.Add(now);
            nextSpawnAt = now;

            Debug.Log($"[Wave] Wave {CurrentWaveNumber}/{TotalWaveCount} started ({currentWaveTargetCount} enemies).", this);
            OnWaveStarted?.Invoke(CurrentWaveNumber, TotalWaveCount);
            StateChanged?.Invoke();

            // The boss joins its wave exactly once. ResolveBossWaveIndex plus the bossSpawned latch are the only
            // gates, so repeated state changes, a second spawn check in Update or any extra BeginWave call can
            // never produce a duplicate boss. It is added to aliveEnemies without touching the regular spawn
            // counters, which is exactly what makes the wave - and therefore the portal - wait for it.
            if (!bossSpawned && bossPrefab != null && waveIndex == ResolveBossWaveIndex()) SpawnBoss(now);

            // Spawn the first enemy of the wave immediately upon wave start.
            if (!SpawnNextEnemy(now))
            {
                startupFailed = true;
                waveActive = false;
                enabled = false;
                StateChanged?.Invoke();
            }
        }

        private bool SpawnNextEnemy(double now)
        {
            if (aliveEnemies.Count >= maxSimultaneousAlive)
            {
                return true;
            }

            Transform marker = SelectSpawnMarker();
            // 0.5 m matches the acceptance tolerance for every authored EnemySpawn marker, so a marker that has
            // drifted off the baked NavMesh fails loudly here instead of producing an enemy that cannot navigate.
            if (!NavMesh.SamplePosition(marker.position, out NavMeshHit hit, 0.5f, NavMesh.AllAreas))
            {
                Debug.LogError($"[Wave] Failed to sample NavMesh within 0.5 m of spawn point '{marker.name}' ({marker.position}).", this);
                return false;
            }

            Vector3 spawnPos = ApplyLocalSeparationIfOccupied(hit.position);
            ResolvePlayerSpawnReference();
            Vector3 lookTarget = playerSpawnTransform != null ? playerSpawnTransform.position : Vector3.zero;
            Vector3 facing = lookTarget - spawnPos;
            facing.y = 0f;
            Quaternion spawnRot = facing.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(facing.normalized, Vector3.up)
                : marker.rotation;

            GameObject instance = Instantiate(enemyPrefab, spawnPos, spawnRot, spawnedEnemiesParent);
            int numberInWave = currentWaveSpawnedCount + 1;
            instance.name = $"BasicEnemy_W{CurrentWaveNumber}_{numberInWave}";

            var agent = instance.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled)
            {
                agent.Warp(spawnPos);
            }

            var health = instance.GetComponent<EnemyHealth>();
            var controller = instance.GetComponent<EnemyController>();
            if (health == null || controller == null || agent == null || !agent.enabled)
            {
                Debug.LogError($"[Wave] Spawned enemy '{instance.name}' is missing required components at {spawnPos}.", this);
                return false;
            }
            // The agent binds to the baked NavMesh on its own first update; the spawn position was already
            // sampled onto that NavMesh, and EnemyController.Start re-checks and reports if it truly failed.

            currentWaveSpawnedCount++;
            nextSpawnAt = now + spawnDelay;
            spawnTimestamps.Add(now);
            aliveEnemies.Add(health);
            allSpawnedInSession.Add(health);
            if (aliveEnemies.Count > PeakSimultaneousAlive)
            {
                PeakSimultaneousAlive = aliveEnemies.Count;
            }

            Action deathHandler = null;
            deathHandler = () =>
            {
                health.Died -= deathHandler;
                HandleEnemyDied(health);
            };
            health.Died += deathHandler;

            Debug.Log($"[Wave] Spawned {instance.name} at {marker.name} ({spawnPos:F2}), sample {hit.distance:F3} m; alive={aliveEnemies.Count}, spawned={currentWaveSpawnedCount}/{currentWaveTargetCount}.", this);
            OnEnemySpawned?.Invoke(controller, currentWaveSpawnedCount, currentWaveTargetCount);
            StateChanged?.Invoke();
            return true;
        }

        private int ResolveBossWaveIndex()
        {
            if (enemiesPerWave == null || enemiesPerWave.Length == 0) return -1;
            if (bossWaveIndex <= 0) return enemiesPerWave.Length - 1;
            return Mathf.Clamp(bossWaveIndex - 1, 0, enemiesPerWave.Length - 1);
        }

        // Mirrors SpawnNextEnemy: same marker choice, same NavMesh sampling, same separation and the same
        // death hook, so the boss is a first-class member of the wave rather than a special case bolted on.
        private void SpawnBoss(double now)
        {
            bossSpawned = true;   // one attempt per encounter, whatever the outcome

            Transform marker = SelectSpawnMarker();
            if (!NavMesh.SamplePosition(marker.position, out NavMeshHit hit, 0.5f, NavMesh.AllAreas))
            {
                Debug.LogError($"[Wave] Failed to sample NavMesh within 0.5 m of the boss spawn point '{marker.name}' ({marker.position}).", this);
                return;
            }

            Vector3 spawnPos = ApplyLocalSeparationIfOccupied(hit.position);
            ResolvePlayerSpawnReference();
            Vector3 lookTarget = playerSpawnTransform != null ? playerSpawnTransform.position : Vector3.zero;
            Vector3 facing = lookTarget - spawnPos;
            facing.y = 0f;
            Quaternion spawnRot = facing.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(facing.normalized, Vector3.up)
                : marker.rotation;

            GameObject instance = Instantiate(bossPrefab, spawnPos, spawnRot, spawnedEnemiesParent);
            EnemyBoss bossMarker = instance.GetComponent<EnemyBoss>();
            instance.name = bossMarker != null
                ? $"Boss_{bossMarker.DisplayName.Replace(' ', '_')}"
                : $"Boss_{gameObject.scene.name}";

            var agent = instance.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled) agent.Warp(spawnPos);

            var health = instance.GetComponent<EnemyHealth>();
            var controller = instance.GetComponent<EnemyController>();
            if (health == null || controller == null || agent == null || !agent.enabled)
            {
                Debug.LogError($"[Wave] Spawned boss '{instance.name}' is missing required components at {spawnPos}.", this);
                return;
            }

            bossHealth = health;
            spawnTimestamps.Add(now);
            aliveEnemies.Add(health);
            allSpawnedInSession.Add(health);
            if (aliveEnemies.Count > PeakSimultaneousAlive) PeakSimultaneousAlive = aliveEnemies.Count;

            Action deathHandler = null;
            deathHandler = () =>
            {
                health.Died -= deathHandler;
                HandleEnemyDied(health);
            };
            health.Died += deathHandler;

            Debug.Log($"[Wave] Boss '{instance.name}' joined wave {CurrentWaveNumber}/{TotalWaveCount} at {marker.name} " +
                      $"({spawnPos:F2}); alive={aliveEnemies.Count}. The wave cannot clear until it dies.", this);
            OnBossSpawned?.Invoke(health);
            OnEnemySpawned?.Invoke(controller, currentWaveSpawnedCount, currentWaveTargetCount);
            StateChanged?.Invoke();
        }

        private Transform SelectSpawnMarker()
        {
            int count = spawnPoints.Length;
            int bestIndex = nextSpawnPointCursor % count;
            float bestClearance = -1f;

            for (int offset = 0; offset < count; offset++)
            {
                int candidateIdx = (nextSpawnPointCursor + offset) % count;
                Vector3 candidatePos = spawnPoints[candidateIdx].position;
                float minDist = float.PositiveInfinity;
                for (int i = 0; i < aliveEnemies.Count; i++)
                {
                    EnemyHealth living = aliveEnemies[i];
                    if (living == null || living.IsDead) continue;
                    float d = Vector3.Distance(candidatePos, living.transform.position);
                    if (d < minDist) minDist = d;
                }

                if (minDist > bestClearance)
                {
                    bestClearance = minDist;
                    bestIndex = candidateIdx;
                }
            }

            nextSpawnPointCursor = (bestIndex + 1) % count;
            return spawnPoints[bestIndex];
        }

        private Vector3 ApplyLocalSeparationIfOccupied(Vector3 baseNavPos)
        {
            const float minSeparation = 0.9f;
            bool occupied = false;
            for (int i = 0; i < aliveEnemies.Count; i++)
            {
                EnemyHealth living = aliveEnemies[i];
                if (living == null || living.IsDead) continue;
                Vector3 delta = living.transform.position - baseNavPos;
                delta.y = 0f;
                if (delta.sqrMagnitude < minSeparation * minSeparation)
                {
                    occupied = true;
                    break;
                }
            }

            if (!occupied) return baseNavPos;

            Vector3[] offsets =
            {
                new Vector3(1.1f, 0f, 0f),
                new Vector3(-1.1f, 0f, 0f),
                new Vector3(0f, 0f, 1.1f),
                new Vector3(0f, 0f, -1.1f),
                new Vector3(0.85f, 0f, 0.85f),
                new Vector3(-0.85f, 0f, 0.85f),
                new Vector3(0.85f, 0f, -0.85f),
                new Vector3(-0.85f, 0f, -0.85f)
            };

            for (int i = 0; i < offsets.Length; i++)
            {
                Vector3 candidate = baseNavPos + offsets[i];
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.8f, NavMesh.AllAreas)) continue;
                if (Mathf.Abs(hit.position.x) > 19f || Mathf.Abs(hit.position.z) > 19f) continue;

                bool clear = true;
                for (int j = 0; j < aliveEnemies.Count; j++)
                {
                    EnemyHealth living = aliveEnemies[j];
                    if (living == null || living.IsDead) continue;
                    Vector3 delta = living.transform.position - hit.position;
                    delta.y = 0f;
                    if (delta.sqrMagnitude < minSeparation * minSeparation)
                    {
                        clear = false;
                        break;
                    }
                }

                if (clear) return hit.position;
            }

            return baseNavPos;
        }

        private void HandleEnemyDied(EnemyHealth enemy)
        {
            if (enemy == null) return;
            if (!aliveEnemies.Remove(enemy)) return;

            // The boss is counted as a living enemy so the wave cannot clear without it, but it must not
            // inflate the regular wave tally: "defeated 8/7" would be a lie and every phase harness that
            // reads CurrentWaveDefeatedCount would see a count above the wave's own target.
            bool isBoss = bossHealth != null && ReferenceEquals(enemy, bossHealth);
            if (!isBoss) currentWaveDefeatedCount++;
            TotalDefeatedCount++;
            Debug.Log($"[Wave] {(isBoss ? "Boss" : "Enemy")} defeated ({enemy.name}); wave {CurrentWaveNumber}/{TotalWaveCount}, " +
                      $"alive={aliveEnemies.Count}, defeated={currentWaveDefeatedCount}/{currentWaveTargetCount}.", this);
            OnEnemyDefeated?.Invoke(enemy, currentWaveDefeatedCount, currentWaveTargetCount);

            if (waveActive && currentWaveSpawnedCount >= currentWaveTargetCount && aliveEnemies.Count == 0)
            {
                CompleteCurrentWave();
            }
            else
            {
                StateChanged?.Invoke();
            }
        }

        private void CompleteCurrentWave()
        {
            waveActive = false;
            double now = Time.timeAsDouble;
            waveClearedTimes.Add(now);
            int clearedWaveNumber = CurrentWaveNumber;

            Debug.Log($"[Wave] Wave {clearedWaveNumber}/{TotalWaveCount} cleared.", this);
            OnWaveCleared?.Invoke(clearedWaveNumber, TotalWaveCount);

            if (currentWaveIndex + 1 < enemiesPerWave.Length)
            {
                waitingBetweenWaves = true;
                nextWaveAt = now + interWaveDelay;
                Debug.Log($"[Wave] Waiting {interWaveDelay:F1}s before Wave {clearedWaveNumber + 1}/{TotalWaveCount}.", this);
                StateChanged?.Invoke();
            }
            else
            {
                waitingBetweenWaves = false;
                allWavesCompleted = true;
                AllWavesCompletedFireCount++;
                Debug.Log($"[Wave] All {TotalWaveCount} waves completed in {gameObject.scene.name}.", this);
                StateChanged?.Invoke();
                OnAllWavesCompleted?.Invoke();
            }
        }
    }
}
