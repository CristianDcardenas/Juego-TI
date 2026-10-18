using System;
using JuegoTI.Combat;
using JuegoTI.Player;
using UnityEngine;

namespace JuegoTI.Game
{
    /// <summary>
    /// A single ammunition pickup. It is presentation plus one write into the weapon's reserve ammunition:
    /// it never owns ammunition state, never touches health and never awards twice. Collection follows the
    /// project's existing convention (a trigger volume read through <see cref="GetComponentInParent{T}"/>,
    /// exactly like LevelPortal's entry trigger), and presentation (spin + bob) runs on unscaled time so the
    /// accelerated global clock cannot change how a pickup looks.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class AmmoPickup : MonoBehaviour
    {
        [Header("Payload")]
        [SerializeField, Min(1)] private int ammoAmount = 30;

        [Header("Presentation")]
        [Tooltip("Rotated and bobbed. Kept separate from the root so the trigger volume never moves.")]
        [SerializeField] private Transform visual;
        [SerializeField, Min(0f)] private float spinDegreesPerSecond = 55f;
        [SerializeField, Min(0f)] private float bobAmplitude = .08f;
        [SerializeField, Min(.1f)] private float bobSeconds = 2.4f;

        private Vector3 visualOrigin;
        private bool collected;
        private int acceptedAmount;
        private double nextFullLogAt;

        /// <summary>Raised once, with the amount actually accepted by the weapon's reserve.</summary>
        public event Action<AmmoPickup, int> Collected;

        public int AmmoAmount => ammoAmount;
        public bool IsCollected => collected;
        public int AcceptedAmount => acceptedAmount;
        public int FullReserveRejectionCount { get; private set; }
        public Transform Visual => visual;

        private void Awake()
        {
            if (visual == null) visual = transform;
            visualOrigin = visual.localPosition;

            Collider volume = GetComponent<Collider>();
            // A solid pickup collider would block the player, so a mis-authored prefab fails loudly here.
            if (volume != null && !volume.isTrigger)
                Debug.LogError("[Ammo] The pickup collider must be a trigger.", this);
        }

        private void Update()
        {
            if (collected || visual == null) return;

            float dt = Time.unscaledDeltaTime;
            if (spinDegreesPerSecond > 0f) visual.Rotate(0f, spinDegreesPerSecond * dt, 0f, Space.Self);
            if (bobAmplitude > 0f)
            {
                float bob = Mathf.Sin(Time.unscaledTime * Mathf.PI * 2f / Mathf.Max(.1f, bobSeconds)) * bobAmplitude;
                visual.localPosition = visualOrigin + Vector3.up * bob;
            }
        }

        private void OnTriggerEnter(Collider other) { TryCollect(other); }

        /// <summary>
        /// Collection entry point shared by the trigger and by validation. Returns true only for the single
        /// accepted collection; a full reserve leaves the pickup in place and collectible later.
        /// </summary>
        public bool TryCollect(Collider other)
        {
            if (collected || other == null) return false;

            HitscanWeapon weapon = other.GetComponentInParent<HitscanWeapon>();
            if (weapon == null) return false;                 // enemies, debris and world geometry are ignored

            PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
            if (health != null && health.IsDead) return false;

            int accepted = weapon.RefillReserve(ammoAmount);
            if (accepted <= 0)
            {
                FullReserveRejectionCount++;
                if (Time.unscaledTimeAsDouble >= nextFullLogAt)
                {
                    nextFullLogAt = Time.unscaledTimeAsDouble + 2d;
                    Debug.Log($"[Ammo] Reserve is already full ({weapon.Reserve}/{weapon.MaxReserveAmmo}); the pickup stays in the world.", this);
                }
                return false;
            }

            collected = true;
            acceptedAmount = accepted;
            Collider volume = GetComponent<Collider>();
            if (volume != null) volume.enabled = false;       // no second trigger, ever
            Debug.Log($"[Ammo] Collected {accepted} rounds; reserve is now {weapon.Reserve}/{weapon.MaxReserveAmmo} " +
                      $"(magazine {weapon.Magazine}/{weapon.MagazineSize}).", this);

            Collected?.Invoke(this, accepted);
            Destroy(gameObject);
            return true;
        }
    }
}
