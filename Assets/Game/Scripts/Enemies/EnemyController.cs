using System;
using JuegoTI.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace JuegoTI.Enemies
{
    public enum EnemyState { Idle, Chase, Attack, Dead }

    // One deliberately small detect -> chase -> attack -> dead state machine.
    // No behaviour tree: sensing, pathing and both melee gates are refreshed on a single
    // ~0.2 s tick, and every reference is cached once.
    [DefaultExecutionOrder(20)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent), typeof(EnemyHealth))]
    public sealed class EnemyController : MonoBehaviour
    {
        // Bounded retry so a scene whose player is spawned later still acquires a target
        // without paying a scene-wide search every frame.
        private const int MaxTargetSearchAttempts = 25;

        [SerializeField] private EnemyConfig config;
        [SerializeField] private EnemyHealth health;
        [SerializeField] private Transform visual;
        [SerializeField] private CapsuleCollider hitVolume;
        // Only world geometry blocks a melee attack: never the target, never another enemy.
        [SerializeField] private LayerMask sightMask;

        private NavMeshAgent agent;
        private PlayerHealth target;
        private Transform targetTransform;
        private Vector3 aimPoint;
        private double nextSense, nextAttack;
        private float deathVisualAt = -1f;
        private int targetSearchAttempts;
        private bool searchExhausted;
        private bool sightClear;

        public EnemyState State { get; private set; } = EnemyState.Idle;
        public EnemyHealth Health => health;
        public float DistanceToTarget { get; private set; } = float.PositiveInfinity;
        public bool HasLineOfSight => sightClear;
        public bool TargetAcquired => targetTransform != null;
        public int AttackCount { get; private set; }
        public double LastAttackTime { get; private set; }
        public float LastAttackInterval { get; private set; }
        public bool NavigationEnabled => agent != null && agent.enabled;
        public bool HitVolumeEnabled => hitVolume != null && hitVolume.enabled;
        public bool VisualActive => visual != null && visual.gameObject.activeSelf;
        public EnemyConfig Configuration => config;
        public event Action<double> Attacked;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (health == null) health = GetComponent<EnemyHealth>();
            if (hitVolume == null) hitVolume = GetComponent<CapsuleCollider>();
            if (config == null || !config.IsValid)
            {
                Debug.LogError("[Enemy] A valid EnemyConfig is required.", this);
                enabled = false;
                return;
            }
            health.Configure(config);
            health.Died += OnDied;
            agent.speed = config.MoveSpeed;
            agent.acceleration = config.Acceleration;
            agent.angularSpeed = config.AngularSpeed;
            agent.stoppingDistance = config.MeleeRange;
            agent.autoBraking = true;
            agent.autoRepath = true;
            agent.updateRotation = true;
        }

        private void Start()
        {
            if (!enabled || health.IsDead) return;
            if (!agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
                agent.Warp(hit.position);
            if (!agent.isOnNavMesh)
            {
                Debug.LogError("[Enemy] " + name + " spawned outside the baked NavMesh at " + transform.position + ".", this);
                enabled = false;
                return;
            }
            AcquireTarget();
            Sense();
        }

        private void Update()
        {
            if (State == EnemyState.Dead) { UpdateDeathVisual(); return; }
            if (targetTransform == null && !searchExhausted) AcquireTarget();

            double now = Time.timeAsDouble;
            if (now >= nextSense)
            {
                nextSense = now + config.SenseInterval;
                Sense();
            }

            switch (State)
            {
                case EnemyState.Idle: TickIdle(); break;
                case EnemyState.Chase: TickChase(); break;
                case EnemyState.Attack: TickAttack(now); break;
            }
        }

        // Single periodic tick: distance, aim point, melee line of sight and (while chasing) the
        // destination refresh. Everything here is O(1) plus one short Linecast.
        private void Sense()
        {
            if (target == null || targetTransform == null || target.IsDead)
            {
                target = null;
                targetTransform = null;
                aimPoint = Vector3.zero;
                DistanceToTarget = float.PositiveInfinity;
                sightClear = false;
                EnterIdle();
                return;
            }
            Vector3 flat = targetTransform.position - transform.position;
            flat.y = 0f;
            DistanceToTarget = flat.magnitude;
            aimPoint = targetTransform.position + Vector3.up * config.TargetAimHeight;
            Vector3 eye = transform.position + Vector3.up * config.EyeHeight;
            sightClear = !Physics.Linecast(eye, aimPoint, sightMask, QueryTriggerInteraction.Ignore);
        }

        private void TickIdle()
        {
            if (TargetAcquired && DistanceToTarget <= config.DetectionRange) EnterChase();
        }

        private void TickChase()
        {
            if (TargetAcquired && DistanceToTarget <= config.MeleeRange && sightClear) { EnterAttack(); return; }
            if (!agent.enabled || !agent.isOnNavMesh) return;
            agent.SetDestination(aimPoint);
        }

        private void TickAttack(double now)
        {
            // Line of sight lost, or the player left reach: keep chasing instead of hitting through cover.
            if (!TargetAcquired || DistanceToTarget > config.MeleeReleaseRange || !sightClear)
            {
                if (!TargetAcquired || DistanceToTarget > config.MeleeReleaseRange) EnterChase();
                return;
            }
            FaceTarget();
            if (now + .000001 < nextAttack) return;
            if (Vector3.Angle(transform.forward, FlatDirection()) > config.AttackFacingTolerance) return;
            Attack(now);
        }

        private void Attack(double now)
        {
            if (LastAttackTime > 0d) LastAttackInterval = (float)(now - LastAttackTime);
            LastAttackTime = now;
            AttackCount++;
            nextAttack = now + config.AttackCooldown;
            if (target != null && !target.IsDead) target.TakeDamage(config.Damage);
            Attacked?.Invoke(now);
        }

        private void FaceTarget()
        {
            Vector3 flat = FlatDirection();
            if (flat.sqrMagnitude < .0001f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(flat, Vector3.up), config.TurnSpeed * Time.deltaTime);
        }

        private Vector3 FlatDirection()
        {
            if (targetTransform == null) return Vector3.zero;
            Vector3 flat = targetTransform.position - transform.position;
            flat.y = 0f;
            return flat;
        }

        private void EnterIdle()
        {
            if (State == EnemyState.Idle) return;
            State = EnemyState.Idle;
            if (agent != null) agent.updateRotation = true;
            SetAgentStopped(true);
        }

        private void EnterChase()
        {
            if (State == EnemyState.Chase) return;
            State = EnemyState.Chase;
            if (agent != null) agent.updateRotation = true;
            SetAgentStopped(false);
        }

        private void EnterAttack()
        {
            if (State == EnemyState.Attack) return;
            State = EnemyState.Attack;
            SetAgentStopped(true);
            // Held by hand while attacking so the enemy keeps facing a strafing player.
            if (agent != null) agent.updateRotation = false;
            nextAttack = Time.timeAsDouble;
        }

        private void SetAgentStopped(bool stopped)
        {
            if (agent == null || !agent.enabled || !agent.isOnNavMesh) return;
            if (stopped) { agent.ResetPath(); agent.isStopped = true; }
            else agent.isStopped = false;
        }

        private void OnDied()
        {
            // Exactly-once: EnemyHealth raises Died a single time, and this is the only listener path.
            State = EnemyState.Dead;
            if (agent != null)
            {
                if (agent.isOnNavMesh) { agent.ResetPath(); agent.isStopped = true; }
                agent.enabled = false;
            }
            if (hitVolume != null) hitVolume.enabled = false;
            if (visual != null) visual.localPosition = Vector3.zero;
            deathVisualAt = Time.time + config.DeathVisualLifetime;
            Debug.Log("[Enemy] " + name + " stopped navigation, collision and attacks.", this);
        }

        private void UpdateDeathVisual()
        {
            if (deathVisualAt < 0f || visual == null) return;
            if (Time.time < deathVisualAt) return;
            deathVisualAt = -1f;
            visual.gameObject.SetActive(false);
        }

        private void AcquireTarget()
        {
            if (targetSearchAttempts >= MaxTargetSearchAttempts)
            {
                if (!searchExhausted)
                {
                    searchExhausted = true;
                    Debug.LogWarning("[Enemy] No PlayerHealth in the active scene after " +
                        MaxTargetSearchAttempts + " lookups; " + name + " stays idle.", this);
                }
                return;
            }
            targetSearchAttempts++;
            PlayerHealth found = FindScenePlayer();
            if (found == null) return;
            target = found;
            targetTransform = found.transform;
        }

        // Scans only the scene's root objects; it is called at Start and, at worst, on the
        // bounded sense tick while no target exists - never once per frame.
        private static PlayerHealth FindScenePlayer()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded) return null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                PlayerHealth found = roots[i].GetComponentInChildren<PlayerHealth>(true);
                if (found != null) return found;
            }
            return null;
        }

        private void OnDestroy()
        {
            if (health != null) health.Died -= OnDied;
        }
    }
}
