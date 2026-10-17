using System;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Waves;
using UnityEngine;

namespace JuegoTI.Portal
{
    /// <summary>
    /// A reusable scene portal. It starts locked, unlocks exactly once when the scene-local WaveManager
    /// reports that every wave is cleared, and then accepts a single living player entry which it hands to
    /// the persistent SceneTransitionService. The portal never loads a scene itself and never owns a clock.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    [DisallowMultipleComponent]
    public sealed class LevelPortal : MonoBehaviour
    {
        [Header("Destination")]
        [SerializeField] private string destinationScene = "Assets/Scenes/Level02_CorruptedRuins.unity";
        [Tooltip("Local time of day the destination must present (540 = 09:00 Day). The transition advances the persistent " +
            "absolute clock forward to the next occurrence of this time; it never moves the clock backwards.")]
        [SerializeField, Min(0)] private double handoffLocalMinutes = 540d;

        [Header("Wiring")]
        [SerializeField] private WaveManager waveManager;
        [Tooltip("Trigger collider that accepts the player. Disabled while locked.")]
        [SerializeField] private Collider entryTrigger;
        [Tooltip("Dormant visual. Its solid collider is the closed barrier while locked.")]
        [SerializeField] private GameObject lockedVisual;
        [Tooltip("Active visual (emissive surface, energy light, wisps). Shown only when unlocked.")]
        [SerializeField] private GameObject unlockedVisual;

        private bool consumedEntry;
        private bool lockedEntryLogged;

        public bool IsUnlocked { get; private set; }
        public bool HasConsumedEntry => consumedEntry;
        public string DestinationScene => destinationScene;
        public double HandoffLocalMinutes => handoffLocalMinutes;
        public int UnlockCount { get; private set; }
        public int AcceptedEntryCount { get; private set; }
        public int RejectedLockedEntryCount { get; private set; }
        public int TransitionRefusalCount { get; private set; }
        public WaveManager Waves => waveManager;
        public Collider EntryTrigger => entryTrigger;
        public GameObject LockedVisual => lockedVisual;
        public GameObject UnlockedVisual => unlockedVisual;
        public event Action StateChanged;

        private void Awake()
        {
            if (!SceneTransitionService.IsLoadableScenePath(destinationScene))
            {
                Debug.LogError($"[Portal] Destination scene '{destinationScene}' is not a registered loadable scene.", this);
                enabled = false;
                return;
            }

            if (entryTrigger == null || !entryTrigger.isTrigger)
            {
                Debug.LogError("[Portal] A trigger collider must be assigned as the entry volume.", this);
                enabled = false;
                return;
            }

            if (lockedVisual == null || unlockedVisual == null)
            {
                Debug.LogError("[Portal] Both the locked and unlocked visuals must be assigned.", this);
                enabled = false;
                return;
            }

            // Authored state is already locked; this re-asserts it so no frame can offer entry before waves clear.
            ApplyState(false);
        }

        private void OnEnable()
        {
            if (waveManager == null) waveManager = FindWaveManager();
            if (waveManager == null) return;
            waveManager.OnAllWavesCompleted -= HandleAllWavesCompleted;
            waveManager.OnAllWavesCompleted += HandleAllWavesCompleted;
            if (waveManager.AllWavesCompleted) Unlock();
        }

        private void Start()
        {
            if (!enabled) return;
            if (waveManager == null)
            {
                Debug.LogError("[Portal] A WaveManager is required so the portal unlocks when every wave is cleared.", this);
                enabled = false;
            }
        }

        private void OnDisable()
        {
            if (waveManager != null) waveManager.OnAllWavesCompleted -= HandleAllWavesCompleted;
        }

        private void HandleAllWavesCompleted() { Unlock(); }

        /// <summary>Unlocks the portal. Idempotent: the first call wins and every later call is a no-op.</summary>
        public bool Unlock()
        {
            if (IsUnlocked) return false;

            ApplyState(true);
            UnlockCount++;
            Debug.Log($"[Portal] Unlocked once after WaveManager completion; destination '{destinationScene}', " +
                $"handoff to the next {GameSession.FormatClock(handoffLocalMinutes)} " +
                $"({handoffLocalMinutes:F0} local minutes).", this);
            StateChanged?.Invoke();
            return true;
        }

        private void ApplyState(bool unlocked)
        {
            IsUnlocked = unlocked;
            if (entryTrigger != null) entryTrigger.enabled = unlocked;
            if (lockedVisual != null) lockedVisual.SetActive(!unlocked);
            if (unlockedVisual != null) unlockedVisual.SetActive(unlocked);
        }

        private void OnTriggerEnter(Collider other) { ResolveEntry(other); }

        // Safety net for a player already standing in the doorway when it unlocks: a disabled trigger collider
        // that becomes enabled while overlapping does raise OnTriggerEnter, and this covers any physics-order
        // edge case without polling the scene. Guarded by the same once-only latch as the entry path.
        private void OnTriggerStay(Collider other) { if (IsUnlocked && !consumedEntry) ResolveEntry(other); }

        private void ResolveEntry(Collider other)
        {
            if (!enabled || consumedEntry || other == null) return;

            PlayerHealth player = other.GetComponentInParent<PlayerHealth>();
            if (player == null) return;   // enemies, debris and world geometry are never accepted
            if (player.IsDead) return;

            if (!IsUnlocked)
            {
                RejectedLockedEntryCount++;
                if (!lockedEntryLogged)
                {
                    lockedEntryLogged = true;
                    Debug.Log("[Portal] Rejected entry while locked; every wave must be cleared first.", this);
                }
                return;
            }

            // The transition service is the single arbiter of scene loads: it refuses an overlapping request.
            SceneTransitionService service = SceneTransitionService.GetOrCreate();
            if (!service.BeginTransition(destinationScene, handoffLocalMinutes, name))
            {
                TransitionRefusalCount++;
                Debug.LogWarning("[Portal] Transition request was refused; the portal stays enterable.", this);
                return;
            }

            consumedEntry = true;
            AcceptedEntryCount++;
            entryTrigger.enabled = false;   // the trigger can never fire a second time
            Debug.Log($"[Portal] Accepted a living player entry and started exactly one transition to '{destinationScene}'.", this);
            StateChanged?.Invoke();
        }

        private WaveManager FindWaveManager()
        {
            if (!gameObject.scene.IsValid()) return null;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                WaveManager found = root.GetComponentInChildren<WaveManager>(true);
                if (found != null) return found;
            }
            return null;
        }
    }
}
