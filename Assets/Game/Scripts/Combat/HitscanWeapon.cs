using System;
using JuegoTI.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace JuegoTI.Combat
{
    [DefaultExecutionOrder(10)]
    [DisallowMultipleComponent]
    public sealed class HitscanWeapon : MonoBehaviour
    {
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
        public event Action<double> ShotFired;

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
            double now = Time.timeAsDouble;
            if (reloading && now + .000001 >= reloadEndsAt) CompleteReload();
            if (muzzleFlash.activeSelf && now >= flashUntil) muzzleFlash.SetActive(false);
            if (impact != null && impact.activeSelf && now >= impactUntil) impact.SetActive(false);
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
            Ray ray = new Ray(gameplayCamera.transform.position, gameplayCamera.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, range, hitMask, QueryTriggerInteraction.Ignore))
            {
                LastHitCollider = hit.collider;
                if (!hit.collider.transform.IsChildOf(input.transform))
                    hit.collider.GetComponentInParent<IDamageable>()?.TakeDamage(damage);
                impact.transform.position = hit.point + hit.normal * .012f;
                impact.SetActive(true); impactUntil = now + .12;
            }
            ShotFired?.Invoke(now);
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
