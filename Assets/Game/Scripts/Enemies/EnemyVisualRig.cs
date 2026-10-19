using UnityEngine;
using UnityEngine.AI;

namespace JuegoTI.Enemies
{
    // Procedural performance layer for the enemy's authored part hierarchy.
    //
    // The project ships no skinned character mesh and no animation clips, so locomotion, the attack
    // telegraph, recoil and death are posed here from two sources that already exist: the agent's real
    // velocity (so the gait can never slide independently of ground travel) and the controller's attack
    // sub-phase (so the swing can never desync from the strike that deals the damage).
    //
    // It writes to child local rotations of the Visual root only. It never touches the agent, the hit
    // collider, health, the wave system or the Visual root's own transform, so the controller's death
    // contract - hide the Visual root 0.75 s after death - is untouched.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(30)]
    public sealed class EnemyVisualRig : MonoBehaviour
    {
        [Header("Skeleton (assigned by the installer)")]
        [SerializeField] private Transform rig;
        [SerializeField] private Transform spine;
        [SerializeField] private Transform head;
        [SerializeField] private Transform armLeft;
        [SerializeField] private Transform armRight;
        [SerializeField] private Transform forearmLeft;
        [SerializeField] private Transform forearmRight;
        [SerializeField] private Transform legLeft;
        [SerializeField] private Transform legRight;
        [SerializeField] private Transform shinLeft;
        [SerializeField] private Transform shinRight;

        [Header("Locomotion")]
        [Tooltip("Ground distance, in metres, covered by one full two-step gait cycle.")]
        [SerializeField, Min(.2f)] private float strideLength = 1.7f;
        [SerializeField, Min(0f)] private float legSwingDegrees = 34f;
        [SerializeField, Min(0f)] private float kneeBendDegrees = 42f;
        [SerializeField, Min(0f)] private float armSwingDegrees = 24f;
        [SerializeField, Min(0f)] private float bobHeight = .045f;
        [SerializeField, Min(0f)] private float forwardLeanDegrees = 7f;
        [SerializeField, Min(0f)] private float strafeLeanDegrees = 6f;
        [Tooltip("How quickly the gait blends in and out, in gait units per second.")]
        [SerializeField, Min(.1f)] private float gaitBlendSpeed = 5f;

        [Header("Attack and damage")]
        [SerializeField, Min(0f)] private float windupCoilDegrees = 26f;
        [SerializeField, Min(0f)] private float strikeLungeDegrees = 30f;
        [SerializeField, Min(0f)] private float flinchDegrees = 12f;
        [SerializeField, Min(.02f)] private float flinchSeconds = .18f;

        // Level 02's attack. Same skeleton, deliberately different silhouette: the torso stays upright while
        // the right arm is cocked overhead and driven down through the strike.
        [Header("Overhead Smash (Level 02)")]
        [Tooltip("Degrees the right arm is cocked back from hanging straight down at the top of the windup.")]
        [SerializeField, Min(0f)] private float smashRaiseDegrees = 125f;
        [Tooltip("Degrees from hanging straight down the right arm reaches at the strike itself.")]
        [SerializeField, Min(0f)] private float smashImpactDegrees = 35f;
        [Tooltip("Elbow fold, in degrees, while the arm is cocked.")]
        [SerializeField, Min(0f)] private float smashElbowFoldDegrees = 65f;
        [Tooltip("Backward torso lean, in degrees, while the arm is cocked.")]
        [SerializeField, Min(0f)] private float smashWindupLeanDegrees = 8f;
        [Tooltip("Forward torso lean, in degrees, at the strike and through the follow-through.")]
        [SerializeField, Min(0f)] private float smashStrikeLeanDegrees = 20f;
        [Tooltip("Torso twist, in degrees, opening the striking shoulder on the windup and closing it on the strike.")]
        [SerializeField, Min(0f)] private float smashTwistDegrees = 10f;
        [Tooltip("Metres the hips drop and the body pushes forward at the strike.")]
        [SerializeField, Min(0f)] private float smashLungeDistance = .12f;

        [Header("Death")]
        [SerializeField, Min(.05f)] private float deathFallSeconds = .55f;
        [SerializeField, Min(0f)] private float deathFallDegrees = 78f;

        private NavMeshAgent agent;
        private EnemyController controller;
        private EnemyHealth health;

        private Quaternion rigBase = Quaternion.identity;
        private Quaternion spineBase = Quaternion.identity;
        private Quaternion headBase = Quaternion.identity;
        private Quaternion armLeftBase = Quaternion.identity;
        private Quaternion armRightBase = Quaternion.identity;
        private Quaternion forearmLeftBase = Quaternion.identity;
        private Quaternion forearmRightBase = Quaternion.identity;
        private Quaternion legLeftBase = Quaternion.identity;
        private Quaternion legRightBase = Quaternion.identity;
        private Quaternion shinLeftBase = Quaternion.identity;
        private Quaternion shinRightBase = Quaternion.identity;
        private Vector3 rigBasePosition;

        private float walkPhase;
        private float gait;
        private float forwardSign;
        private float sideOffset;
        private float flinch;
        private float deathProgress = -1f;

        public float Gait => gait;
        public bool IsFalling => deathProgress >= 0f;
        public Transform Rig => rig;
        // Read-only limb accessors (the rig itself only ever poses them); used to measure a pose from outside.
        public Transform Spine => spine;
        public Transform Head => head;
        public Transform ArmRight => armRight;
        public Transform ForearmRight => forearmRight;

        private void Awake()
        {
            agent = GetComponentInParent<NavMeshAgent>();
            controller = GetComponentInParent<EnemyController>();
            health = GetComponentInParent<EnemyHealth>();

            if (rig == null) rig = transform;
            rigBasePosition = rig.localPosition;
            rigBase = rig.localRotation;
            spineBase = LocalRotation(spine);
            headBase = LocalRotation(head);
            armLeftBase = LocalRotation(armLeft);
            armRightBase = LocalRotation(armRight);
            forearmLeftBase = LocalRotation(forearmLeft);
            forearmRightBase = LocalRotation(forearmRight);
            legLeftBase = LocalRotation(legLeft);
            legRightBase = LocalRotation(legRight);
            shinLeftBase = LocalRotation(shinLeft);
            shinRightBase = LocalRotation(shinRight);
        }

        private void OnEnable()
        {
            if (health == null) health = GetComponentInParent<EnemyHealth>();
            if (controller == null) controller = GetComponentInParent<EnemyController>();
            if (health == null) return;
            health.HealthChanged += OnHealthChanged;
            health.Died += OnDied;
        }

        private void OnDisable()
        {
            if (health == null) return;
            health.HealthChanged -= OnHealthChanged;
            health.Died -= OnDied;
        }

        private void OnHealthChanged(float current, float max)
        {
            if (health != null && health.IsDead) return;
            flinch = 1f;
        }

        private void OnDied()
        {
            if (deathProgress < 0f) deathProgress = 0f;
        }

        private void LateUpdate()
        {
            if (rig == null) return;

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > .25f) dt = .02f;

            if (deathProgress >= 0f) { AnimateDeath(dt); return; }

            // Real ground speed, so the gait is driven by travel rather than by intent.
            float speedReference = agent != null ? Mathf.Max(.1f, agent.speed) : 3f;
            float targetGait = 0f;
            forwardSign = 0f;
            sideOffset = 0f;

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                Vector3 velocity = agent.velocity;
                velocity.y = 0f;
                targetGait = Mathf.Clamp01(velocity.magnitude / speedReference);

                Vector3 local = transform.InverseTransformDirection(velocity);
                forwardSign = Mathf.Clamp(local.z / speedReference, -1f, 1f);
                sideOffset = Mathf.Clamp(local.x / speedReference, -1f, 1f);
            }

            gait = Mathf.MoveTowards(gait, targetGait, dt * gaitBlendSpeed);
            walkPhase += gait * speedReference * dt * Mathf.PI * 2f / Mathf.Max(.2f, strideLength);
            if (walkPhase > Mathf.PI * 2f) walkPhase -= Mathf.PI * 2f;

            flinch = Mathf.MoveTowards(flinch, 0f, dt / Mathf.Max(.02f, flinchSeconds));

            PoseLocomotion();
        }

        private void PoseLocomotion()
        {
            float swing = Mathf.Sin(walkPhase);
            float counter = Mathf.Sin(walkPhase + Mathf.PI);
            float breath = Mathf.Sin(Time.unscaledTime * 1.7f) * .008f * (1f - gait);

            // Attack telegraph comes from the controller, so the pose cannot desync from the strike.
            float coil = 0f, lunge = 0f;
            if (controller != null)
            {
                if (controller.AttackPhase == EnemyAttackPhase.Windup)
                    coil = Mathf.SmoothStep(0f, 1f, controller.AttackPhaseProgress);
                else if (controller.AttackPhase == EnemyAttackPhase.Recovery)
                    lunge = 1f - Mathf.SmoothStep(0f, 1f, controller.AttackPhaseProgress);
            }

            float recoil = flinch * flinchDegrees;

            // The level's pattern decides the silhouette. Level 01 falls through to the original headbutt below,
            // untouched; Level 02 poses the same skeleton upright around an overhead right-arm smash.
            if (controller != null && controller.AttackPattern == EnemyAttackPattern.OverheadSmash)
            {
                PoseOverheadSmash(swing, counter, gait, coil, lunge, recoil);
                return;
            }

            // Hips, torso and head: bob on the double step, lean into travel, sway with the weave.
            float bob = Mathf.Sin(walkPhase * 2f) * bobHeight * gait;
            float underDamped = Mathf.Sin(walkPhase * 2f + Mathf.PI * .5f) * 1.4f * gait;
            rig.localPosition = rigBasePosition + new Vector3(0f, bob + breath, 0f);
            rig.localRotation = rigBase * Quaternion.Euler(
                (forwardLeanDegrees * gait * Mathf.Abs(forwardSign)) - (windupCoilDegrees * .55f * coil) + (strikeLungeDegrees * .55f * lunge) - recoil * .6f,
                underDamped * 2.2f,
                -sideOffset * strafeLeanDegrees);

            Set(spine, spineBase, new Vector3(
                (-windupCoilDegrees * .45f * coil) + (strikeLungeDegrees * .45f * lunge),
                underDamped * 1.6f,
                0f));
            Set(head, headBase, new Vector3(-recoil, -underDamped * 1.2f, 0f));

            // Legs alternate; a negative swing sends the foot forward, so the knee folds on the back swing.
            Set(legLeft, legLeftBase, new Vector3(swing * legSwingDegrees * gait, 0f, 0f));
            Set(legRight, legRightBase, new Vector3(counter * legSwingDegrees * gait, 0f, 0f));
            Set(shinLeft, shinLeftBase, new Vector3(Mathf.Max(0f, -swing) * kneeBendDegrees * gait, 0f, 0f));
            Set(shinRight, shinRightBase, new Vector3(Mathf.Max(0f, -counter) * kneeBendDegrees * gait, 0f, 0f));

            // Arms counter-swing the legs and carry the telegraph.
            float armDrive = (coil * -windupCoilDegrees) + (lunge * strikeLungeDegrees);
            Set(armLeft, armLeftBase, new Vector3((counter * armSwingDegrees * gait) + armDrive, 0f, 0f));
            Set(armRight, armRightBase, new Vector3((swing * armSwingDegrees * gait) + armDrive, 0f, 0f));
            Set(forearmLeft, forearmLeftBase, new Vector3((-18f * gait) - (coil * 22f) + (lunge * 12f), 0f, 0f));
            Set(forearmRight, forearmRightBase, new Vector3((-18f * gait) - (coil * 22f) + (lunge * 12f), 0f, 0f));
        }

        // Level 02's attack, driven by the same two controller signals as the headbutt, so it can never desync
        // from the strike either. The arm climbs through the first 55% of the telegraph and is already coming
        // down through the last 45%, which puts the fast part of the swing immediately before the strike
        // instead of leaving a one-frame 90-degree pop at the impact moment.
        private void PoseOverheadSmash(float swing, float counter, float gait, float coil, float lunge, float recoil)
        {
            float breath = Mathf.Sin(Time.unscaledTime * 1.7f) * .008f * (1f - gait);
            float bob = Mathf.Sin(walkPhase * 2f) * bobHeight * gait;
            float underDamped = Mathf.Sin(walkPhase * 2f + Mathf.PI * .5f) * 1.4f * gait;

            float raise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(coil / .55f));
            float drop = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((coil - .55f) / .45f));
            // 0 at rest, 1 fully cocked, and back down to the impact angle as the telegraph ends.
            float cocked = raise - drop * (1f - smashImpactDegrees / Mathf.Max(1f, smashRaiseDegrees));
            float followThrough = drop + lunge;
            // Torso pitch deliberately lags the arm: the body stays upright right through the telegraph and only
            // pitches onto the strike afterwards. That is what keeps the Level 02 silhouette distinct from the
            // Level 01 fold, where the torso itself is the attack.
            float settle = (drop * .35f) + lunge;

            // The torso stays upright and opens to the right, then closes and drops onto the strike.
            rig.localPosition = rigBasePosition + new Vector3(0f,
                bob + breath - smashLungeDistance * .45f * followThrough,
                smashLungeDistance * followThrough);
            rig.localRotation = rigBase * Quaternion.Euler(
                (forwardLeanDegrees * gait * Mathf.Abs(forwardSign)) -
                (smashWindupLeanDegrees * raise) + (smashStrikeLeanDegrees * settle) - recoil * .6f,
                (underDamped * 2.2f) + (smashTwistDegrees * raise) - (smashTwistDegrees * 1.6f * followThrough),
                -sideOffset * strafeLeanDegrees);

            Set(spine, spineBase, new Vector3(
                (-smashWindupLeanDegrees * .5f * raise) + (smashStrikeLeanDegrees * .7f * settle),
                (smashTwistDegrees * .6f * raise) - (smashTwistDegrees * 1.1f * followThrough),
                0f));
            // The head keeps looking at the target instead of following the chest around.
            Set(head, headBase, new Vector3(
                (-recoil) - (smashWindupLeanDegrees * .7f * raise) + (10f * settle),
                (-underDamped * 1.2f) - (smashTwistDegrees * .5f * raise) + (smashTwistDegrees * 1.2f * followThrough),
                0f));

            // Legs and knees are the shared gait, plus a little give as the weight drops onto the strike.
            float give = followThrough * .5f * kneeBendDegrees * .35f;
            Set(legLeft, legLeftBase, new Vector3(swing * legSwingDegrees * gait, 0f, 0f));
            Set(legRight, legRightBase, new Vector3(counter * legSwingDegrees * gait, 0f, 0f));
            Set(shinLeft, shinLeftBase, new Vector3((Mathf.Max(0f, -swing) * kneeBendDegrees * gait) + give, 0f, 0f));
            Set(shinRight, shinRightBase, new Vector3((Mathf.Max(0f, -counter) * kneeBendDegrees * gait) + give, 0f, 0f));

            // Right arm carries the smash; the left opens the chest on the windup and drives with the strike.
            Set(armRight, armRightBase, new Vector3((swing * armSwingDegrees * gait) - (smashRaiseDegrees * cocked) - (smashImpactDegrees * lunge), 0f, 0f));
            Set(armLeft, armLeftBase, new Vector3(
                (counter * armSwingDegrees * gait) + (smashTwistDegrees * 1.4f * raise) - (smashTwistDegrees * .8f * followThrough), 0f, 0f));
            Set(forearmRight, forearmRightBase, new Vector3((-18f * gait) - (smashElbowFoldDegrees * cocked), 0f, 0f));
            Set(forearmLeft, forearmLeftBase, new Vector3((-18f * gait) - (smashElbowFoldDegrees * .45f * raise), 0f, 0f));
        }

        // Topples away from where the killing shot came from, then settles. The controller hides the whole
        // Visual root before this can over-run, so the wave system still counts the death at the same moment.
        private void AnimateDeath(float dt)
        {
            deathProgress = Mathf.Min(1f, deathProgress + dt / Mathf.Max(.05f, deathFallSeconds));
            float fall = Mathf.SmoothStep(0f, 1f, deathProgress);
            float bounce = Mathf.Sin(fall * Mathf.PI * 3f) * (1f - fall) * .06f;

            rig.localPosition = rigBasePosition + new Vector3(0f, -.34f * fall + bounce, -.30f * fall);
            rig.localRotation = rigBase * Quaternion.Euler(-deathFallDegrees * fall, 0f, 16f * fall);

            Set(spine, spineBase, new Vector3(-14f * fall, 0f, 0f));
            Set(head, headBase, new Vector3(22f * fall, 12f * fall, 0f));
            Set(armLeft, armLeftBase, new Vector3(-52f * fall, 0f, -26f * fall));
            Set(armRight, armRightBase, new Vector3(-38f * fall, 0f, 22f * fall));
            Set(forearmLeft, forearmLeftBase, new Vector3(-34f * fall, 0f, 0f));
            Set(forearmRight, forearmRightBase, new Vector3(-28f * fall, 0f, 0f));
            Set(legLeft, legLeftBase, new Vector3(26f * fall, 0f, -8f * fall));
            Set(legRight, legRightBase, new Vector3(14f * fall, 0f, 6f * fall));
            Set(shinLeft, shinLeftBase, new Vector3(38f * fall, 0f, 0f));
            Set(shinRight, shinRightBase, new Vector3(24f * fall, 0f, 0f));
        }

        private static Quaternion LocalRotation(Transform part)
        {
            return part != null ? part.localRotation : Quaternion.identity;
        }

        private static void Set(Transform part, Quaternion baseRotation, Vector3 euler)
        {
            if (part != null) part.localRotation = baseRotation * Quaternion.Euler(euler);
        }

        // Test hook: lets a validation pass drive the pose without waiting for a real death.
        public void ForceDeathForValidation(float progress)
        {
            deathProgress = Mathf.Clamp01(progress);
        }
    }
}
