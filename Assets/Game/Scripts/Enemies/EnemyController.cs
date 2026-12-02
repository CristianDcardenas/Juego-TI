using System;
using System.Collections.Generic;
using JuegoTI.Player;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace JuegoTI.Enemies
{
    public enum EnemyState { Idle, Chase, Attack, Dead }

    // Sub-phase inside Attack. It exists so the visual layer can telegraph a strike and play a
    // follow-through; the state machine itself still has exactly the four states above.
    public enum EnemyAttackPhase { None, Windup, Recovery }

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

        // ---- attack pattern ----------------------------------------------------------------------
        // The two levels share one prefab and one EnemyConfig asset, so the attack cannot be selected by a
        // prefab field or a config value: it is resolved once, here, from the level being played.
        [Header("Attack Pattern")]
        [Tooltip("Off: the pattern follows the level being played (see EnemyAttackPatterns). On: pins one pattern, for tests only.")]
        [SerializeField] private bool pinAttackPattern;
        [SerializeField] private EnemyAttackPattern pinnedAttackPattern = EnemyAttackPattern.Headbutt;

        // ---- combat movement --------------------------------------------------------------------
        // Every value below is additive. The authored EnemyConfig, the agent settings copied from it and
        // the melee gate itself are untouched; these only decide *which* point inside the chase the enemy
        // walks towards, and how often that point is rewritten.
        [Header("Combat Movement")]
        [Tooltip("Lateral bias in metres added to the chase destination at full approach range.")]
        [SerializeField, Min(0f)] private float approachArcRadius = 2.6f;
        [Tooltip("Metres over which that bias fades out as the enemy closes, so the last metres are a direct approach.")]
        [SerializeField, Min(.5f)] private float approachFadeDistance = 3f;
        [Tooltip("Seconds for one full weave cycle.")]
        [SerializeField, Min(.1f)] private float approachPeriod = 4.2f;
        [Tooltip("Metres; enemies closer than this push each other's chase destination apart.")]
        [SerializeField, Min(0f)] private float crowdRadius = 2.2f;
        [Tooltip("Metres of destination offset at the centre of the crowding radius.")]
        [SerializeField, Min(0f)] private float crowdStrength = 1.1f;
        [Tooltip("A new destination is only written once the planned one moved further than this.")]
        [SerializeField, Min(.05f)] private float repathDistance = .35f;
        [Tooltip("Seconds of near-zero progress while chasing before the approach arc is flipped.")]
        [SerializeField, Min(.2f)] private float stuckTimeout = .85f;

        // ---- attack rhythm ----------------------------------------------------------------------
        // The telegraph runs before a strike and the follow-through after it, but the strike itself
        // still lands on the authored cooldown: the strike-to-strike interval does not move.
        [Header("Attack Rhythm")]
        [SerializeField, Min(0f)] private float attackWindup = .22f;
        [SerializeField, Min(0f)] private float attackRecovery = .3f;

        // Registered in OnEnable so crowding stays O(active enemies); never a scene-wide search.
        private static readonly List<EnemyController> ActiveEnemies = new List<EnemyController>();
        public static IReadOnlyList<EnemyController> Active => ActiveEnemies;
        private static int behaviorCounter;

        private NavMeshAgent agent;
        private PlayerHealth target;
        private Transform targetTransform;
        private Vector3 aimPoint;
        private double nextSense, nextStrike;
        private double recoveryUntil;
        private float deathVisualAt = -1f;
        private int targetSearchAttempts;
        private bool searchExhausted;
        private bool sightClear;

        // Deterministic per-instance variation: no runtime randomness, so two enemies spawned in the
        // same wave never share an approach arc and a validation run is repeatable.
        private float orbitPhase;
        private float orbitOffsetAngle;
        private float strafeSign = 1f;
        private float strafeScale = 1f;
        private float stuckTimer;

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
        public EnemyAttackPhase AttackPhase { get; private set; } = EnemyAttackPhase.None;
        // Which melee pattern this enemy resolved to from the level; the visual rig poses it.
        public EnemyAttackPattern AttackPattern { get; private set; } = EnemyAttackPatterns.Fallback;
        // 0..1 through the current Attack sub-phase; the visual rig uses it to pose the telegraph.
        public float AttackPhaseProgress { get; private set; }
        // Signed lateral bias currently applied to the chase destination, in metres.
        public float ChaseLateralBias { get; private set; }
        public bool IsWindingUp => AttackPhase == EnemyAttackPhase.Windup;
        public bool IsRecovering => AttackPhase == EnemyAttackPhase.Recovery;
        public int BehaviorVariation => behaviorIndex;
        public event Action<double> Attacked;

        private int behaviorIndex;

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
            agent.speed = config.MoveSpeed * JuegoTI.Game.GameSettings.EnemySpeedMultiplier;
            agent.acceleration = config.Acceleration;
            agent.angularSpeed = config.AngularSpeed;
            agent.stoppingDistance = config.MeleeRange;
            agent.autoBraking = true;
            agent.autoRepath = true;
            agent.updateRotation = true;

            // Resolved before any Start runs, so the first telegraph a spawned enemy plays is already the
            // right one. GameSession is a plain managed lookup: no scene search, no allocation.
            JuegoTI.Game.GameSession session = JuegoTI.Game.GameSession.Instance;
            AttackPattern = pinAttackPattern
                ? pinnedAttackPattern
                : EnemyAttackPatterns.Resolve(gameObject.scene, session != null ? session.CurrentLevel : null);

            // Golden-angle spread plus an alternating weave sign: two enemies spawned together in the same
            // wave approach from different arcs without any randomness at runtime.
            behaviorIndex = behaviorCounter++;
            orbitOffsetAngle = behaviorIndex * 137.508f % 360f;
            strafeSign = (behaviorIndex & 1) == 0 ? 1f : -1f;
            strafeScale = .75f + .5f * ((behaviorIndex * 3) % 5) / 4f;
            orbitPhase = behaviorIndex * 1.7f % (Mathf.PI * 2f);
        }

        private void OnEnable()
        {
            if (!ActiveEnemies.Contains(this)) ActiveEnemies.Add(this);
        }

        private void OnDisable()
        {
            ActiveEnemies.Remove(this);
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
            orbitPhase += Time.deltaTime * (Mathf.PI * 2f / Mathf.Max(.1f, approachPeriod));
            if (orbitPhase > Mathf.PI * 2f) orbitPhase -= Mathf.PI * 2f;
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

            UpdateAttackPhase(now);
        }

        // Mirror of the scheduled strike, published for the visual layer only. It never gates damage.
        private void UpdateAttackPhase(double now)
        {
            if (State != EnemyState.Attack)
            {
                AttackPhase = EnemyAttackPhase.None;
                AttackPhaseProgress = 0f;
                return;
            }

            if (attackWindup > 0f && now < nextStrike && now >= nextStrike - attackWindup)
            {
                AttackPhase = EnemyAttackPhase.Windup;
                AttackPhaseProgress = Mathf.Clamp01((float)((attackWindup - (nextStrike - now)) / attackWindup));
                return;
            }

            if (now < recoveryUntil)
            {
                AttackPhase = EnemyAttackPhase.Recovery;
                AttackPhaseProgress = attackRecovery > 0f
                    ? Mathf.Clamp01(1f - (float)((recoveryUntil - now) / attackRecovery))
                    : 1f;
                return;
            }

            AttackPhase = EnemyAttackPhase.None;
            AttackPhaseProgress = 0f;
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
            TrackStuck();
            RefreshChaseDestination();
        }

        // A low-quality avoidance agent wedged on a wall corner reports almost no velocity while its
        // destination is still far away. Rather than re-planning every frame, the arc is flipped once
        // and the path dropped, so the enemy walks out of the corner on its own approach lane.
        private void TrackStuck()
        {
            bool wantsToMove = TargetAcquired && DistanceToTarget > config.MeleeRange + .3f;
            bool creeping = !agent.isStopped && agent.velocity.sqrMagnitude < .04f;
            if (!wantsToMove || !creeping) { stuckTimer = 0f; return; }

            stuckTimer += Time.deltaTime;
            if (stuckTimer < stuckTimeout) return;

            stuckTimer = 0f;
            strafeSign = -strafeSign;
            orbitOffsetAngle += 55f;
            if (orbitPhase > Mathf.PI) orbitPhase -= Mathf.PI;
            if (agent.hasPath) agent.ResetPath();
        }

        // One destination write per sense tick at most, and only when the planned point actually moved.
        // That hysteresis is what stops an enemy pressed against a strafing player from re-pathing every
        // tick (the original jitter) while still tracking a walking target.
        private void RefreshChaseDestination()
        {
            if (targetTransform == null) return;

            Vector3 desired = ComputeChaseDestination();

            // A destination written while still approaching can leave the agent parked a few centimetres outside its own
            // attack gate - the stop distance is MeleeRange, so the agent halts that far from the *destination* - and
            // the hysteresis below then refuses to rewrite it because the planned point barely moved. Measured at
            // 1.62 m with speed 0 and a live path after a peer crowded the enemy back out of Attack: inside release
            // range, outside MeleeRange, never swinging again. When the agent has arrived but is still short of the
            // gate, the destination is aimed a step through the target so that last half metre is actually walked.
            bool arrived = !agent.pathPending && agent.hasPath && agent.remainingDistance <= agent.stoppingDistance + .05f;
            bool stranded = TargetAcquired && DistanceToTarget > config.MeleeRange && arrived;
            if (stranded)
            {
                Vector3 through = desired - transform.position;
                through.y = 0f;
                if (through.sqrMagnitude > .0001f) desired -= through.normalized * .35f;
            }

            if (!stranded && agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathComplete &&
                (agent.destination - desired).sqrMagnitude < repathDistance * repathDistance) return;

            if (NavMesh.SamplePosition(desired, out NavMeshHit hit, 1.2f, NavMesh.AllAreas)) agent.SetDestination(hit.position);
            else agent.SetDestination(aimPoint);
        }

        // The chase point is still the player - the attack gate, the stop distance and the release band are
        // untouched - but pushed sideways on this enemy's own lane. The sideways push fades to zero inside
        // the last approach metres, so the enemy always finishes on a direct line into melee range.
        private Vector3 ComputeChaseDestination()
        {
            Vector3 targetPosition = targetTransform.position;
            Vector3 toTarget = targetPosition - transform.position;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            if (distance < .01f) return targetPosition;

            Vector3 direction = toTarget / distance;
            float close = Mathf.Clamp01((distance - (config.MeleeRange + .35f)) / Mathf.Max(.5f, approachFadeDistance));

            Vector3 lane = Quaternion.Euler(0f, orbitOffsetAngle * close, 0f) * direction;
            Vector3 side = Vector3.Cross(Vector3.up, lane);
            float weave = Mathf.Sin(orbitPhase) * strafeSign * strafeScale;
            ChaseLateralBias = weave * approachArcRadius * close;

            // The crowd push is faded by the same term as the weave. Added unscaled it held the destination up to a
            // metre off the player through the final approach, and because the agent stops at stoppingDistance ==
            // MeleeRange from that destination, an enemy could settle just outside its own attack gate - measured at
            // 1.64 m with speed 0 and a live path, inside the dead zone between the 1.6 m gate and the 1.9 m
            // stuck-detection floor - and never swing at all. Faded out inside MeleeRange + .35 the destination is
            // exactly the player there, so the last metres and the gate behave as they did before the redesign.
            Vector3 desired = targetPosition + side * ChaseLateralBias + ComputeCrowdPush() * close;
            desired.y = transform.position.y;
            return desired;
        }

        // Keeps simultaneous attackers out of one another's slot. O(active enemies), no scene search.
        private Vector3 ComputeCrowdPush()
        {
            if (crowdRadius <= 0f || crowdStrength <= 0f) return Vector3.zero;

            Vector3 push = Vector3.zero;
            for (int i = 0; i < ActiveEnemies.Count; i++)
            {
                EnemyController peer = ActiveEnemies[i];
                if (peer == null || ReferenceEquals(peer, this)) continue;
                if (peer.State == EnemyState.Dead) continue;
                if (peer.gameObject.scene != gameObject.scene) continue;

                Vector3 away = transform.position - peer.transform.position;
                away.y = 0f;
                float separation = away.magnitude;
                if (separation >= crowdRadius) continue;

                Vector3 awayDirection;
                if (separation < .05f)
                {
                    Vector3 flat = FlatDirection();
                    awayDirection = flat.sqrMagnitude > .0001f
                        ? Vector3.Cross(Vector3.up, flat.normalized)
                        : Vector3.right;
                }
                else awayDirection = away / separation;

                push += awayDirection * (1f - separation / crowdRadius) * crowdStrength;
            }
            return push;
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
            if (now + .000001 < nextStrike) return;
            if (Vector3.Angle(transform.forward, FlatDirection()) > config.AttackFacingTolerance) return;
            Strike(now);
        }

        private void Strike(double now)
        {
            if (LastAttackTime > 0d) LastAttackInterval = (float)(now - LastAttackTime);
            LastAttackTime = now;
            AttackCount++;
            nextStrike = now + config.AttackCooldown;
            recoveryUntil = now + Mathf.Min(attackRecovery, Mathf.Max(0f, config.AttackCooldown - attackWindup));
            if (target != null && !target.IsDead) target.TakeDamage(config.Damage * JuegoTI.Game.GameSettings.EnemyDamageMultiplier);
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
            recoveryUntil = 0d;
            stuckTimer = 0f;
        }

        private void EnterChase()
        {
            if (State == EnemyState.Chase) return;
            State = EnemyState.Chase;
            if (agent != null) agent.updateRotation = true;
            SetAgentStopped(false);
            recoveryUntil = 0d;
            stuckTimer = 0f;
        }

        private void EnterAttack()
        {
            if (State == EnemyState.Attack) return;
            State = EnemyState.Attack;
            SetAgentStopped(true);
            // Held by hand while attacking so the enemy keeps facing a strafing player.
            if (agent != null) agent.updateRotation = false;
            // The telegraph runs before the first strike; every later strike is scheduled on the authored
            // cooldown, so the interval between strikes is unchanged.
            nextStrike = Time.timeAsDouble + attackWindup;
            recoveryUntil = 0d;
            stuckTimer = 0f;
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
            AttackPhase = EnemyAttackPhase.None;
            AttackPhaseProgress = 0f;
            recoveryUntil = 0d;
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
            ActiveEnemies.Remove(this);
        }
    }
}
