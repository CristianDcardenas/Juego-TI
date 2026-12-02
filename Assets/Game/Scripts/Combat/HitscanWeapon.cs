using System;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace JuegoTI.Combat
{
    public struct ShotResolution
    {
        public Vector3 Origin;
        public Vector3 EndPoint;
        public Vector3 HitNormal;
        public bool DidHit;
        public bool HitEnemy;
        public bool IsHeadshot;
        public bool KilledEnemy;
        public bool IsBoss;
        public float DamageDealt;
        public int PointsAwarded;
    }

    [DefaultExecutionOrder(10)]
    [DisallowMultipleComponent]
    public sealed class HitscanWeapon : MonoBehaviour
    {
        public const float HeadshotDamageMultiplier = 1.6f;

        [SerializeField] private Camera gameplayCamera;
        [SerializeField] private FpsInput input;
        [SerializeField] private PlayerHealth health;
        [SerializeField] private GameObject muzzleFlash;
        [SerializeField] private Material impactMaterial;
        [SerializeField, Min(0)] private float damage = 25f;
        [SerializeField, Min(.01f)] private float fireInterval = .25f;
        [SerializeField, Min(1)] private float range = 80f;
        [SerializeField] private LayerMask hitMask;

        // ---- Ammunition -------------------------------------------------------------
        // Additive only: damage, fire interval, range and the hitscan itself are untouched. The magazine /
        // reserve pair below is the single source of truth that the HUD reads and that pickups write to.
        [Header("Ammunition")]
        [SerializeField, Min(1)] private int magazineSize = 30;
        [SerializeField, Min(0)] private int startingMagazine = 30;
        [SerializeField, Min(0)] private int maxReserveAmmo = 120;
        [SerializeField, Min(0)] private int startingReserveAmmo = 90;
        [SerializeField, Min(.01f)] private float reloadSeconds = 1.15f;
        [SerializeField] private bool autoReloadWhenEmpty = true;

        private double nextShot, flashUntil, impactUntil;
        private GameObject impact;
        private FpsPlayerController playerController;
        private int magazine, reserve;
        private bool reloading;
        private double reloadStartedAt, reloadEndsAt;
        public float Damage => damage;
        public float FireInterval => fireInterval;
        public LayerMask HitMask => hitMask;
        public int ShotsFired { get; private set; }
        public double LastShotTime { get; private set; }
        public Collider LastHitCollider { get; private set; }
        public bool MuzzleVisible => muzzleFlash != null && muzzleFlash.activeSelf;
        public bool ImpactVisible => impact != null && impact.activeSelf;
        public Transform MuzzleTransform => muzzleFlash != null ? muzzleFlash.transform : null;
        public event Action<double> ShotFired;
        public event Action<ShotResolution> ShotResolved;

        // ---- Ammunition surface (HUD + pickups) -------------------------------------
        public int Magazine => magazine;
        public int Reserve => reserve;
        public int MagazineSize => magazineSize;
        public int MaxReserveAmmo => maxReserveAmmo;
        public float ReloadSeconds => reloadSeconds;
        public bool AutoReloadWhenEmpty => autoReloadWhenEmpty;
        public bool IsReloading => reloading;
        public bool IsMagazineEmpty => magazine <= 0;
        public bool IsMagazineFull => magazine >= magazineSize;
        public bool IsReserveFull => reserve >= maxReserveAmmo;
        public bool HasAnyAmmo => magazine > 0 || reserve > 0;
        public float MagazineFraction => magazineSize > 0 ? Mathf.Clamp01((float)magazine / magazineSize) : 0f;
        public float ReserveFraction => maxReserveAmmo > 0 ? Mathf.Clamp01((float)reserve / maxReserveAmmo) : 0f;
        public float ReloadProgress => reloading && reloadSeconds > 0f
            ? Mathf.Clamp01((float)((Time.timeAsDouble - reloadStartedAt) / reloadSeconds))
            : 0f;
        /// <summary>Raised on every shot, reload completion and reserve refill, with (magazine, reserve).</summary>
        public event Action<int, int> AmmoChanged;
        public event Action ReloadStarted;
        public event Action ReloadCompleted;

        private void Awake()
        {
            magazine = Mathf.Clamp(startingMagazine, 0, magazineSize);
            reserve = Mathf.Clamp(startingReserveAmmo, 0, maxReserveAmmo);
            playerController = GetComponent<FpsPlayerController>();
            if (gameplayCamera == null || input == null || health == null || muzzleFlash == null || impactMaterial == null)
            { Debug.LogError("[Weapon] Missing camera/input/health/feedback reference.", this); enabled = false; return; }
            impact = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            impact.name = "HitscanImpact_RUNTIME_ONLY"; impact.hideFlags = HideFlags.DontSave;
            Destroy(impact.GetComponent<Collider>());
            impact.layer = LayerMask.NameToLayer("Ignore Raycast");
            impact.transform.localScale = Vector3.one * .055f;
            var renderer = impact.GetComponent<Renderer>(); renderer.sharedMaterial = impactMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            impact.SetActive(false); muzzleFlash.SetActive(false);
        }
        private void Update()
        {
            if (GamePauseState.IsPaused) return;
            double now = Time.timeAsDouble;
            if (reloading && now + .000001 >= reloadEndsAt) CompleteReload();
            if (muzzleFlash.activeSelf && now >= flashUntil) muzzleFlash.SetActive(false);
            if (impact != null && impact.activeSelf && now >= impactUntil) impact.SetActive(false);
            if (input.ConsumeReload()) TryReload();
            if (input.AttackHeld) TryFire();
        }
        public bool TryFire()
        {
            double now = Time.timeAsDouble;
            if (!enabled || health.IsDead || !input.CanControl || now + .000001 < nextShot) return false;
            if (reloading) return false;
            // A dry magazine does not consume the fire cooldown: the weapon simply cannot shoot until it reloads.
            if (magazine <= 0)
            {
                if (autoReloadWhenEmpty) BeginReload();
                return false;
            }
            nextShot = now + fireInterval;
            magazine--;
            LastShotTime = now; ShotsFired++; LastHitCollider = null;
            muzzleFlash.SetActive(true); flashUntil = now + .04;

            if (playerController != null)
                playerController.AddCameraShake(playerController.IsAiming ? 0.08f : 0.14f);

            Ray ray = new Ray(gameplayCamera.transform.position, gameplayCamera.transform.forward);
            Vector3 tracerOrigin = muzzleFlash != null ? muzzleFlash.transform.position : ray.origin + ray.direction * 0.45f;
            var resolution = new ShotResolution
            {
                Origin = tracerOrigin,
                EndPoint = ray.origin + ray.direction * range,
                HitNormal = -ray.direction
            };

            if (Physics.Raycast(ray, out RaycastHit hit, range, hitMask, QueryTriggerInteraction.Ignore))
            {
                LastHitCollider = hit.collider;
                resolution.DidHit = true;
                resolution.EndPoint = hit.point;
                resolution.HitNormal = hit.normal;

                if (!hit.collider.transform.IsChildOf(input.transform))
                {
                    IDamageable damageable = hit.collider.GetComponentInParent<IDamageable>();
                    if (damageable != null)
                    {
                        EnemyHealth enemyHealth = hit.collider.GetComponentInParent<EnemyHealth>();
                        bool wasAlive = enemyHealth != null && !enemyHealth.IsDead;
                        bool isHeadshot = false;
                        float finalDamage = damage;

                        if (enemyHealth != null)
                        {
                            resolution.HitEnemy = true;
                            Bounds b = hit.collider.bounds;
                            // Top 28% of the enemy hit capsule counts as a precision critical headshot.
                            if (b.size.y > 0.25f && hit.point.y >= b.max.y - b.size.y * 0.28f)
                            {
                                isHeadshot = true;
                                finalDamage = damage * HeadshotDamageMultiplier;
                            }
                        }

                        damageable.TakeDamage(finalDamage);
                        resolution.IsHeadshot = isHeadshot;
                        resolution.DamageDealt = finalDamage;

                        if (wasAlive && enemyHealth.IsDead)
                        {
                            resolution.KilledEnemy = true;
                            resolution.IsBoss = enemyHealth.GetComponent<EnemyBoss>() != null;
                            if (GameSession.Instance != null)
                                resolution.PointsAwarded = GameSession.Instance.RegisterKill(isHeadshot, resolution.IsBoss);
                        }
                    }
                }
                impact.transform.position = hit.point + hit.normal * .012f;
                impact.SetActive(true); impactUntil = now + .12;
            }

            if (GameSession.Instance != null) GameSession.Instance.RegisterShot(resolution.HitEnemy);
            ShotFired?.Invoke(now);
            ShotResolved?.Invoke(resolution);
            AmmoChanged?.Invoke(magazine, reserve);
            if (magazine <= 0 && autoReloadWhenEmpty) BeginReload();
            return true;
        }

        /// <summary>Starts a reload when the magazine is not full and reserve ammunition is available.</summary>
        public bool TryReload() { return BeginReload(); }

        /// <summary>
        /// Adds reserve ammunition, clamped to <see cref="MaxReserveAmmo"/>, and returns how much was actually
        /// accepted so a pickup can refuse to be consumed when the reserve is already full.
        /// </summary>
        public int RefillReserve(int amount)
        {
            if (amount <= 0 || reserve >= maxReserveAmmo) return 0;
            int accepted = Mathf.Min(amount, maxReserveAmmo - reserve);
            if (accepted <= 0) return 0;
            reserve += accepted;
            AmmoChanged?.Invoke(magazine, reserve);
            return accepted;
        }

        private bool BeginReload()
        {
            if (!enabled || reloading || magazine >= magazineSize || reserve <= 0) return false;
            double now = Time.timeAsDouble;
            reloading = true;
            reloadStartedAt = now;
            reloadEndsAt = now + reloadSeconds;
            ReloadStarted?.Invoke();
            return true;
        }

        private void CompleteReload()
        {
            if (!reloading) return;
            int taken = Mathf.Clamp(reserve, 0, Mathf.Max(0, magazineSize - magazine));
            magazine += taken;
            reserve -= taken;
            reloading = false;
            ReloadCompleted?.Invoke();
            AmmoChanged?.Invoke(magazine, reserve);
        }

        private void OnDisable() { reloading = false; if (muzzleFlash != null) muzzleFlash.SetActive(false); if (impact != null) impact.SetActive(false); }
        private void OnDestroy() { if (impact != null) Destroy(impact); }
    }
}
