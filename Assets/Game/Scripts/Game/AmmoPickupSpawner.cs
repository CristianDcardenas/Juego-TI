using System;
using System.Collections.Generic;
using JuegoTI.Player;
using JuegoTI.Waves;
using UnityEngine;
using UnityEngine.AI;

namespace JuegoTI.Game
{
    /// <summary>
    /// The single, scene-local owner of random ammunition pickups. Exactly one instance exists per level
    /// (authored under LevelRoot), so no wave, retry or scene transition ever creates a second spawner.
    /// Spawn positions are chosen from the level's own ground bounds, snapped onto the existing baked
    /// NavMesh and then dropped onto the ground with a raycast, so a pickup can never land inside geometry,
    /// outside the arena or on top of the player. Timing uses unscaled real time, independent of the
    /// accelerated global clock, and spawning is suspended whenever gameplay is not active.
    /// </summary>
    [DefaultExecutionOrder(-45)]
    [DisallowMultipleComponent]
    public sealed class AmmoPickupSpawner : MonoBehaviour
    {
        public const string ContainerName = "SpawnedAmmoPickups";
        public const string HostName = "AmmoPickupSpawner";

        [Header("Pickup")]
        [SerializeField] private AmmoPickup pickupPrefab;

        [Header("Timing (real time, not the accelerated global clock)")]
        [SerializeField, Min(1f)] private float minIntervalSeconds = 20f;
        [SerializeField, Min(1f)] private float maxIntervalSeconds = 35f;
        [Tooltip("Delay before the first pickup of a level appears.")]
        [SerializeField, Min(0f)] private float firstSpawnDelaySeconds = 10f;
        [Tooltip("Re-check delay used while the level is at its active-pickup cap or a placement attempt fails.")]
        [SerializeField, Min(.5f)] private float retrySeconds = 3f;

        [Header("Limits")]
        [SerializeField, Min(1)] private int maxActivePickups = 3;

        [Header("Placement")]
        [Tooltip("Ground object whose collider bounds define the playable field. Left empty, fallbackHalfExtents is used.")]
        [SerializeField] private Transform arenaGround;
        [SerializeField] private Vector2 fallbackHalfExtents = new Vector2(16f, 16f);
        [Tooltip("Keeps pickups away from the arena walls.")]
        [SerializeField, Min(0f)] private float areaInset = 2.5f;
        [SerializeField] private LayerMask placementMask = 1 | (1 << 8);
        [SerializeField, Min(0f)] private float minDistanceFromPlayer = 8f;
        [SerializeField, Min(0f)] private float minSeparationBetweenPickups = 5f;
        [SerializeField, Min(.05f)] private float clearanceRadius = .45f;
        [SerializeField, Range(5f, 60f)] private float maxGroundSlopeDegrees = 30f;
        [SerializeField, Min(1)] private int placementAttempts = 24;
        [SerializeField, Min(0f)] private float heightAboveGround = .30f;

        [Header("Wiring")]
        [SerializeField] private WaveManager waveManager;
        [SerializeField] private PlayerHealth player;

        private readonly List<AmmoPickup> active = new List<AmmoPickup>(8);
        private Transform container;
        private Vector3 areaCenter;
        private Vector2 areaHalfExtents;
        private bool areaResolved;
        private double nextSpawnAt;
        private double nextPlayerLookup;

        public AmmoPickup PickupPrefab => pickupPrefab;
        public float MinIntervalSeconds => minIntervalSeconds;
        public float MaxIntervalSeconds => maxIntervalSeconds;
        public float FirstSpawnDelaySeconds => firstSpawnDelaySeconds;
        public int MaxActivePickups => maxActivePickups;
        public int AmmoPerPickup => pickupPrefab != null ? pickupPrefab.AmmoAmount : 0;
        public int MaxActiveReachedCount { get; private set; }
        public int RejectedPlacementAttempts { get; private set; }
        public Vector3 AreaCenter => areaCenter;
        public Vector2 AreaHalfExtents => areaHalfExtents;
        public double NextSpawnTime => nextSpawnAt;
        public IReadOnlyList<AmmoPickup> ActivePickups => active;
        public int ActivePickupCount
        {
            get { PruneDestroyed(); return active.Count; }
        }

        public int TotalSpawnedCount { get; private set; }
        public int TotalCollectedCount { get; private set; }

        public event Action<AmmoPickup> PickupSpawned;
        public event Action<AmmoPickup, int> PickupCollected;

        private void Awake()
        {
            if (pickupPrefab == null)
            {
                Debug.LogError("[Ammo] No pickup prefab assigned on AmmoPickupSpawner.", this);
                enabled = false;
                return;
            }

            ResolveArea();
            container = transform.Find(ContainerName);
            if (container == null)
            {
                var child = new GameObject(ContainerName);
                child.transform.SetParent(transform, false);
                container = child.transform;
            }
        }

        private void Start()
        {
            if (!enabled) return;
            ResolveReferences();
            nextSpawnAt = Time.unscaledTimeAsDouble + firstSpawnDelaySeconds;
            Debug.Log($"[Ammo] Spawner ready: every {minIntervalSeconds:F0}-{maxIntervalSeconds:F0}s, up to {maxActivePickups} " +
                      $"active, {pickupPrefab.AmmoAmount} rounds each, area {areaHalfExtents.x:F1}x{areaHalfExtents.y:F1} m centred at {areaCenter}.", this);
        }

        private void Update()
        {
            if (!enabled || pickupPrefab == null) return;

            double now = Time.unscaledTimeAsDouble;
            if (!IsGameplayActive)
            {
                // Never accumulate spawn time while gameplay is suspended (death, transition, area cleared).
                if (nextSpawnAt < now + retrySeconds) nextSpawnAt = now + retrySeconds;
                return;
            }

            if (now + .000001 < nextSpawnAt) return;

            PruneDestroyed();
            if (active.Count >= maxActivePickups)
            {
                MaxActiveReachedCount++;
                nextSpawnAt = now + retrySeconds;
                return;
            }

            nextSpawnAt = now + (TrySpawnNow() ? UnityEngine.Random.Range(minIntervalSeconds, maxIntervalSeconds) : retrySeconds);
        }

        /// <summary>True while pickups may appear: alive player, running waves, no scene transition.</summary>
        public bool IsGameplayActive
        {
            get
            {
                if (SceneTransitionService.IsTransitioning) return false;
                if (waveManager != null && (waveManager.StartupFailed || waveManager.AllWavesCompleted)) return false;
                if (player != null && player.IsDead) return false;
                return true;
            }
        }

        /// <summary>
        /// Places one pickup immediately, using the same validation the interval path uses. Exposed so the
        /// behaviour can be exercised without waiting out a full interval.
        /// </summary>
        public bool TrySpawnNow()
        {
            if (pickupPrefab == null) return false;
            ResolveArea();
            ResolveReferences();
            if (!TryFindSpawnPosition(out Vector3 position))
            {
                RejectedPlacementAttempts++;
                return false;
            }

            AmmoPickup instance = Instantiate(pickupPrefab, position,
                Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f), container);
            TotalSpawnedCount++;
            instance.name = $"AmmoPickup_{TotalSpawnedCount}";
            instance.Collected -= HandleCollected;
            instance.Collected += HandleCollected;
            active.Add(instance);
            Debug.Log($"[Ammo] Spawned {instance.name} at {position:F2} ({pickupPrefab.AmmoAmount} rounds); " +
                      $"active={active.Count}/{maxActivePickups}.", this);
            PickupSpawned?.Invoke(instance);
            return true;
        }

        /// <summary>Removes every live pickup. Used when gameplay is torn down; scenes also clean up on load.</summary>
        public void DespawnAll()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                AmmoPickup pickup = active[i];
                if (pickup == null) continue;
                pickup.Collected -= HandleCollected;
                Destroy(pickup.gameObject);
            }
            active.Clear();
        }

        private bool TryFindSpawnPosition(out Vector3 position)
        {
            position = Vector3.zero;
            int attempts = Mathf.Max(1, placementAttempts);
            float probeHeight = areaCenter.y + 4f;

            for (int attempt = 0; attempt < attempts; attempt++)
            {
                float x = areaCenter.x + UnityEngine.Random.Range(-areaHalfExtents.x, areaHalfExtents.x);
                float z = areaCenter.z + UnityEngine.Random.Range(-areaHalfExtents.y, areaHalfExtents.y);

                // Reachability first: the baked NavMesh already excludes walls, cover and anything off the field.
                if (!NavMesh.SamplePosition(new Vector3(x, probeHeight, z), out NavMeshHit navHit, 4f, NavMesh.AllAreas)) continue;
                Vector3 sampled = navHit.position;
                if (Mathf.Abs(sampled.x - areaCenter.x) > areaHalfExtents.x + .01f) continue;
                if (Mathf.Abs(sampled.z - areaCenter.z) > areaHalfExtents.y + .01f) continue;

                if (player != null && FlatDistance(sampled, player.transform.position) < minDistanceFromPlayer) continue;
                if (TooCloseToActivePickup(sampled)) continue;

                // Then the actual surface: the pickup must sit on the ground, not on a canopy, trunk or wall top.
                if (!Physics.Raycast(sampled + Vector3.up * 4f, Vector3.down, out RaycastHit ground, 9f,
                        placementMask, QueryTriggerInteraction.Ignore)) continue;
                if (Vector3.Angle(ground.normal, Vector3.up) > maxGroundSlopeDegrees) continue;

                Vector3 candidate = ground.point + Vector3.up * heightAboveGround;
                if (Physics.CheckSphere(candidate + Vector3.up * clearanceRadius, clearanceRadius,
                        placementMask, QueryTriggerInteraction.Ignore)) continue;

                position = candidate;
                return true;
            }

            return false;
        }

        private bool TooCloseToActivePickup(Vector3 candidate)
        {
            if (minSeparationBetweenPickups <= 0f) return false;
            for (int i = 0; i < active.Count; i++)
            {
                AmmoPickup other = active[i];
                if (other == null) continue;
                if (FlatDistance(candidate, other.transform.position) < minSeparationBetweenPickups) return true;
            }
            return false;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private void ResolveArea()
        {
            if (areaResolved) return;
            areaResolved = true;
            areaCenter = transform.position;
            areaHalfExtents = fallbackHalfExtents;

            if (arenaGround == null) return;
            Collider collider = arenaGround.GetComponent<Collider>();
            if (collider == null) return;

            Bounds bounds = collider.bounds;
            areaCenter = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            areaHalfExtents = new Vector2(
                Mathf.Max(1f, bounds.extents.x - areaInset),
                Mathf.Max(1f, bounds.extents.z - areaInset));
        }

        // Scene-local lookups only, and the player retry is throttled so a missing reference can never cause
        // a scene search per frame.
        private void ResolveReferences()
        {
            if (waveManager == null) waveManager = FindInScene<WaveManager>();
            if (player != null) return;
            double now = Time.unscaledTimeAsDouble;
            if (now < nextPlayerLookup) return;
            nextPlayerLookup = now + 1d;
            player = FindInScene<PlayerHealth>();
        }

        private T FindInScene<T>() where T : Component
        {
            if (!gameObject.scene.IsValid()) return null;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                T found = root.GetComponentInChildren<T>(true);
                if (found != null) return found;
            }
            return null;
        }

        private void HandleCollected(AmmoPickup pickup, int amount)
        {
            TotalCollectedCount++;
            if (pickup != null) pickup.Collected -= HandleCollected;
            PruneDestroyed();
            PickupCollected?.Invoke(pickup, amount);
        }

        private void PruneDestroyed()
        {
            for (int i = active.Count - 1; i >= 0; i--)
            {
                if (active[i] == null) active.RemoveAt(i);
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < active.Count; i++)
            {
                if (active[i] != null) active[i].Collected -= HandleCollected;
            }
            active.Clear();
        }
    }
}
