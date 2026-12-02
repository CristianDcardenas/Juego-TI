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

        // ---- Run progression & combat telemetry ------------------------------------------------
        public const float ComboWindowSeconds = 5.5f;
        public const int MaxComboMultiplier = 5;

        private int score;
        private int comboCount;
        private float comboTimer;
        private int maxCombo;
        private int totalKills;
        private int headshotKills;
        private int bossesDefeated;
        private int shotsFired;
        private int shotsHit;
        private double runElapsedSeconds;
        private bool isNewHighScore;

        public static GameSession Instance => instance;
        public double CurrentTime => currentTime;
        public string CurrentLevel => currentLevel;

        public int Score => score;
        public int ComboCount => comboCount;
        public int ComboMultiplier => comboCount <= 1 ? 1 : Mathf.Clamp(1 + (comboCount - 1) / 2, 1, MaxComboMultiplier);
        public float ComboRemainingFraction => comboCount > 0 ? Mathf.Clamp01(comboTimer / ComboWindowSeconds) : 0f;
        public int MaxCombo => maxCombo;
        public int TotalKills => totalKills;
        public int HeadshotKills => headshotKills;
        public int BossesDefeated => bossesDefeated;
        public int ShotsFired => shotsFired;
        public int ShotsHit => shotsHit;
        public float AccuracyPercent => shotsFired > 0 ? Mathf.Clamp01((float)shotsHit / shotsFired) * 100f : 0f;
        public double RunElapsedSeconds => runElapsedSeconds;
        public bool IsNewHighScore => isNewHighScore;

        public event Action ScoreChanged;
        public event Action<int, bool, bool> KillRegistered; // (pointsAwarded, isHeadshot, isBoss)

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

        private void Update()
        {
            if (GamePauseState.IsPaused || SceneTransitionService.IsTransitioning) return;

            bool inPlayableLevel = !string.IsNullOrEmpty(currentLevel) &&
                                   !string.Equals(currentLevel, "MainMenu", StringComparison.Ordinal);
            if (inPlayableLevel)
            {
                runElapsedSeconds += Time.deltaTime;
            }

            if (comboCount > 0)
            {
                comboTimer -= Time.deltaTime;
                if (comboTimer <= 0f)
                {
                    comboCount = 0;
                    comboTimer = 0f;
                    ScoreChanged?.Invoke();
                }
            }
        }

        public void ResetForNewRun(double startTime = NewRunTime)
        {
            ValidateMinutes(startTime, nameof(startTime));
            currentTime = startTime;
            currentLevel = string.Empty;
            score = 0;
            comboCount = 0;
            comboTimer = 0f;
            maxCombo = 0;
            totalKills = 0;
            headshotKills = 0;
            bossesDefeated = 0;
            shotsFired = 0;
            shotsHit = 0;
            runElapsedSeconds = 0d;
            isNewHighScore = false;
            ScoreChanged?.Invoke();
            Debug.Log($"[Session] Reset for new run at {currentTime:F2} absolute game minutes.", this);
        }

        public void RegisterShot(bool hitEnemy)
        {
            shotsFired++;
            if (hitEnemy) shotsHit++;
        }

        public int RegisterKill(bool isHeadshot, bool isBoss)
        {
            totalKills++;
            if (isHeadshot) headshotKills++;
            if (isBoss) bossesDefeated++;

            comboCount++;
            comboTimer = ComboWindowSeconds;
            if (comboCount > maxCombo) maxCombo = comboCount;

            int basePoints = isBoss ? 500 : 100;
            if (isHeadshot) basePoints += isBoss ? 150 : 50;
            int awarded = Mathf.RoundToInt(basePoints * ComboMultiplier * GameSettings.ScoreMultiplier);
            score += awarded;

            if (GameSettings.TryRecordHighScore(score)) isNewHighScore = true;

            ScoreChanged?.Invoke();
            KillRegistered?.Invoke(awarded, isHeadshot, isBoss);
            return awarded;
        }

        public void AddBonusScore(int points)
        {
            if (points <= 0) return;
            score += Mathf.RoundToInt(points * GameSettings.ScoreMultiplier);
            if (GameSettings.TryRecordHighScore(score)) isNewHighScore = true;
            ScoreChanged?.Invoke();
        }

        public static string FormatElapsed(double seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt((float)seconds));
            return $"{total / 60:00}:{total % 60:00}";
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
