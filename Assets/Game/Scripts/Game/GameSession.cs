using System;
using UnityEngine;

namespace JuegoTI.Game
{
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class GameSession : MonoBehaviour
    {
        public const double NewRunTime = 540d;

        private static GameSession instance;
        private double currentTime = NewRunTime;
        private string currentLevel = string.Empty;

        public static GameSession Instance => instance;
        public double CurrentTime => currentTime;
        public string CurrentLevel => currentLevel;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
        }

        public static GameSession GetOrCreate()
        {
            if (!Application.isPlaying)
            {
                throw new InvalidOperationException("GameSession can only be created in Play Mode.");
            }

            if (instance != null)
            {
                return instance;
            }

            var existing = FindFirstObjectByType<GameSession>(FindObjectsInactive.Include);
            if (existing != null)
            {
                existing.TryBecomeInstance();
                return instance;
            }

            return new GameObject("GameSession").AddComponent<GameSession>();
        }

        private void Awake()
        {
            TryBecomeInstance();
        }

        private bool TryBecomeInstance()
        {
            if (instance != null && instance != this)
            {
                enabled = false;
                Debug.Log("[Session] Rejected duplicate GameSession.", this);
                Destroy(gameObject);
                return false;
            }

            if (instance == this)
            {
                return true;
            }

            instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            Debug.Log($"[Session] Session ready at {currentTime:F2} absolute game minutes.", this);
            return true;
        }

        public bool AdvanceToAtLeast(double absoluteGameMinutes)
        {
            ValidateMinutes(absoluteGameMinutes, nameof(absoluteGameMinutes));
            if (absoluteGameMinutes <= currentTime)
            {
                return false;
            }

            currentTime = absoluteGameMinutes;
            return true;
        }

        public bool AdvanceTime(double gameMinutes)
        {
            ValidateMinutes(gameMinutes, nameof(gameMinutes));
            return AdvanceToAtLeast(currentTime + gameMinutes);
        }

        public void SetCurrentLevel(string levelId)
        {
            if (string.IsNullOrWhiteSpace(levelId))
            {
                throw new ArgumentException("A non-empty level ID is required.", nameof(levelId));
            }

            if (currentLevel == levelId)
            {
                return;
            }

            currentLevel = levelId;
            Debug.Log($"[Session] Current level: {currentLevel}; time: {currentTime:F2}.", this);
        }

        private static void ValidateMinutes(double minutes, string parameterName)
        {
            if (double.IsNaN(minutes) || double.IsInfinity(minutes) || minutes < 0d)
            {
                throw new ArgumentOutOfRangeException(parameterName,
                    "Game minutes must be finite and non-negative.");
            }
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }
    }
}
