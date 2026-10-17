using System;
using UnityEngine;

namespace JuegoTI.Game
{
    [DefaultExecutionOrder(-1000)]
    [DisallowMultipleComponent]
    public sealed class GameSession : MonoBehaviour
    {
        public const double NewRunTime = 540d;

        /// <summary>Length of one full day/night cycle in game minutes. The absolute clock never wraps.</summary>
        public const double MinutesPerDay = 1440d;

        /// <summary>Local time of day both levels present when gameplay begins (09:00 Day).</summary>
        public const double DayStartTime = 540d;

        // Sub-millisecond game-minute tolerance used when matching an already-reached occurrence.
        private const double OccurrenceTolerance = 1e-3d;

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

        /// <summary>
        /// Safe positive modulo: maps the monotonic absolute clock onto one repeating 24-hour day
        /// (0 = 00:00, 540 = 09:00, 1260 = 21:00, 1440 = next 00:00).
        /// </summary>
        public static double LocalTimeOfDay(double absoluteGameMinutes)
        {
            double local = absoluteGameMinutes % MinutesPerDay;
            if (local < 0d) local += MinutesPerDay;
            return local;
        }

        /// <summary>
        /// Advances the monotonic absolute clock forward to the next occurrence of a local time of day.
        /// The clock is never moved backwards: a value already sitting exactly on the target is left alone.
        /// </summary>
        public bool AdvanceToNextOccurrenceOfTimeOfDay(double localTimeOfDay)
        {
            ValidateMinutes(localTimeOfDay, nameof(localTimeOfDay));
            if (localTimeOfDay >= MinutesPerDay)
            {
                throw new ArgumentOutOfRangeException(nameof(localTimeOfDay),
                    "A local time of day must be inside a single day (< 1440 minutes).");
            }

            double local = LocalTimeOfDay(currentTime);
            double candidate = currentTime - local + localTimeOfDay;
            // Only a genuinely earlier occurrence rolls the clock into the next day; float noise does not.
            if (candidate < currentTime - OccurrenceTolerance) candidate += MinutesPerDay;
            return AdvanceToAtLeast(candidate);
        }

        /// <summary>Formats a local time of day as HH:MM (never 24:00 or above).</summary>
        public static string FormatClock(double absoluteGameMinutes)
        {
            int total = (int)Math.Floor(LocalTimeOfDay(absoluteGameMinutes));
            if (total < 0) total = 0;
            if (total > 1439) total = 1439;
            return $"{total / 60:00}:{total % 60:00}";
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
