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
        private double nextShot, flashUntil, impactUntil;
        private GameObject impact;
        public float Damage => damage;
        public float FireInterval => fireInterval;
        public LayerMask HitMask => hitMask;
        public int ShotsFired { get; private set; }
        public double LastShotTime { get; private set; }
        public Collider LastHitCollider { get; private set; }
        public bool MuzzleVisible => muzzleFlash != null && muzzleFlash.activeSelf;
        public bool ImpactVisible => impact != null && impact.activeSelf;
        public event Action<double> ShotFired;

        private void Awake()
        {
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
            if (muzzleFlash.activeSelf && now >= flashUntil) muzzleFlash.SetActive(false);
            if (impact != null && impact.activeSelf && now >= impactUntil) impact.SetActive(false);
            if (input.AttackHeld) TryFire();
        }
        public bool TryFire()
        {
            double now = Time.timeAsDouble;
            if (!enabled || health.IsDead || !input.CanControl || now + .000001 < nextShot) return false;
            nextShot = now + fireInterval;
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
            return true;
        }
        private void OnDisable() { if (muzzleFlash != null) muzzleFlash.SetActive(false); if (impact != null) impact.SetActive(false); }
        private void OnDestroy() { if (impact != null) Destroy(impact); }
    }
}
