using UnityEngine;

namespace JuegoTI.Enemies
{
    // Reusable tuning asset for the single basic melee enemy. Every gameplay number the
    // controller and the health component need lives here so Phase 5 waves only need to
    // reference a config, not re-author a prefab.
    [CreateAssetMenu(menuName = "Juego TI/Enemy Config", fileName = "EnemyConfig")]
    public sealed class EnemyConfig : ScriptableObject
    {
        [Header("Vitality")]
        [SerializeField, Min(1)] private float maxHealth = 75f;

        [Header("Navigation")]
        [SerializeField, Min(0)] private float moveSpeed = 3f;
        [SerializeField, Min(0)] private float acceleration = 12f;
        [SerializeField, Min(0)] private float angularSpeed = 480f;
        // Drives both target sensing and destination refresh; one cheap tick, never per frame.
        [SerializeField, Min(.05f)] private float senseInterval = .2f;

        [Header("Combat")]
        [SerializeField, Min(0)] private float detectionRange = 60f;
        [SerializeField, Min(.1f)] private float meleeRange = 1.6f;
        // Hysteresis: the enemy only gives up the attack stance once the player really left reach.
        [SerializeField, Min(.1f)] private float meleeReleaseRange = 2f;
        [SerializeField, Min(0)] private float damage = 10f;
        [SerializeField, Min(.05f)] private float attackCooldown = 1f;
        [SerializeField, Range(1, 180)] private float attackFacingTolerance = 35f;
        [SerializeField, Min(0)] private float turnSpeed = 540f;
        // Eye height above the enemy's feet; the melee line-of-sight check starts here.
        [SerializeField, Min(.01f)] private float eyeHeight = 1.5f;
        // Aim point above the player's feet; roughly the chest, so waist-high cover is not a shield.
        [SerializeField, Min(0)] private float targetAimHeight = 1f;

        [Header("Death")]
        [SerializeField, Min(0)] private float deathVisualLifetime = .75f;

        public float MaxHealth => maxHealth;
        public float MoveSpeed => moveSpeed;
        public float Acceleration => acceleration;
        public float AngularSpeed => angularSpeed;
        public float SenseInterval => senseInterval;
        public float DetectionRange => detectionRange;
        public float MeleeRange => meleeRange;
        public float MeleeReleaseRange => meleeReleaseRange;
        public float Damage => damage;
        public float AttackCooldown => attackCooldown;
        public float AttackFacingTolerance => attackFacingTolerance;
        public float TurnSpeed => turnSpeed;
        public float EyeHeight => eyeHeight;
        public float TargetAimHeight => targetAimHeight;
        public float DeathVisualLifetime => deathVisualLifetime;

        public bool IsValid => maxHealth >= 1f && meleeRange > 0f && meleeReleaseRange > meleeRange &&
            attackCooldown > 0f && senseInterval > 0f && detectionRange > 0f;
    }
}
