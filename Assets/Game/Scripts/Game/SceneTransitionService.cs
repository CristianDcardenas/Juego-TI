using System;
using System.Collections;
using JuegoTI.Player;
using JuegoTI.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JuegoTI.Game
{
    /// <summary>
    /// The single persistent owner of scene transitions: it validates the destination, refuses overlapping
    /// requests, locks player input, freezes the authoritative clock, fades a full-screen overlay to black on
    /// real (unscaled) time, advances the persistent absolute clock forward to the next occurrence of the
    /// requested local time of day through the existing GameSession, loads the destination in Single mode,
    /// then fades back in. It never creates, resets or destroys a GameSession, never moves the clock
    /// backwards, never uses Time.timeScale, and never reads or writes a local game clock.
    /// </summary>
    [DefaultExecutionOrder(-990)]
    [DisallowMultipleComponent]
    public sealed class SceneTransitionService : MonoBehaviour
    {
        /// <summary>Suffix-free class name used for the single persistent instance's GameObject.</summary>
        public const string ServiceName = "SceneTransitionService";

        [SerializeField, Min(.01f)] private float fadeOutSeconds = .3f;
        [SerializeField, Min(0f)] private float holdSeconds = .1f;
        [SerializeField, Min(.01f)] private float fadeInSeconds = .35f;

        private static SceneTransitionService instance;
        private GameObject fadeRoot;
        private Image fadeImage;
        private bool transitioning;
        private float coverage;

        public static SceneTransitionService Instance => instance;
        public static bool IsTransitioning => instance != null && instance.transitioning;

        public bool Transitioning => transitioning;
        public string LastDestination { get; private set; }
        public string LastCompletedScene { get; private set; }
        public string LastRequestedBy { get; private set; }
        public double LastHandoffLocalMinutes { get; private set; }
        public double LastClockAtStart { get; private set; }
        public double LastClockAtArrival { get; private set; }
        public float LastFadeOutSeconds { get; private set; }
        public float LastFadeInSeconds { get; private set; }
        public float LastTimeScaleAtStart { get; private set; }
        public bool LastStartedUnderAcceleration { get; private set; }
        public int StartedCount { get; private set; }
        public int CompletedCount { get; private set; }
        public int RejectedCount { get; private set; }
        public double LastStartedAt { get; private set; }
        public double LastCompletedAt { get; private set; }
        public float FadeCoverage => coverage;
        public bool FadeVisible => fadeRoot != null && fadeRoot.activeSelf;
        public float ConfiguredFadeOutSeconds => fadeOutSeconds;
        public float ConfiguredFadeInSeconds => fadeInSeconds;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { instance = null; }

        /// <summary>Returns the single persistent service, creating it once on first demand.</summary>
        public static SceneTransitionService GetOrCreate()
        {
            if (!Application.isPlaying)
            {
                throw new InvalidOperationException("SceneTransitionService can only be created in Play Mode.");
            }

            if (instance != null) return instance;

            var existing = FindAnyObjectByType<SceneTransitionService>(FindObjectsInactive.Include);
            if (existing != null)
            {
                existing.TryBecomeInstance();
                return instance;
            }

            return new GameObject(ServiceName).AddComponent<SceneTransitionService>();
        }

        private void Awake()
        {
            if (TryBecomeInstance()) BuildOverlay();
        }

        private bool TryBecomeInstance()
        {
            if (instance != null && instance != this)
            {
                enabled = false;
                Debug.Log("[Scene] Rejected duplicate SceneTransitionService.", this);
                Destroy(gameObject);
                return false;
            }

            if (instance == this) return true;

            instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            return true;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        public static bool IsLoadableScenePath(string path)
        {
            return !string.IsNullOrWhiteSpace(path)
                && path.StartsWith("Assets/", StringComparison.Ordinal)
                && path.EndsWith(".unity", StringComparison.Ordinal)
                && Application.CanStreamedLevelBeLoaded(path);
        }

        /// <summary>
        /// Transitions back to a non-gameplay scene (such as MainMenu) without advancing the game clock.
        /// </summary>
        public bool BeginMenuTransition(string destinationScenePath, string requestedBy)
        {
            if (transitioning)
            {
                RejectedCount++;
                Debug.LogWarning($"[Scene] Refused overlapping menu transition request from '{requestedBy}' to " +
                    $"'{destinationScenePath}'; '{LastDestination}' is already loading.", this);
                return false;
            }

            if (!IsLoadableScenePath(destinationScenePath))
            {
                RejectedCount++;
                Debug.LogError($"[Scene] Invalid menu destination scene '{destinationScenePath}' requested by '{requestedBy}'.", this);
                return false;
            }

            LastDestination = destinationScenePath;
            LastRequestedBy = requestedBy;
            LastHandoffLocalMinutes = -1d;
            LastStartedAt = Time.unscaledTimeAsDouble;
            LastTimeScaleAtStart = Time.timeScale;
            StartedCount++;
            transitioning = true;
            GamePauseState.Reset();
            StartCoroutine(Run(destinationScenePath, -1d, requestedBy, advanceClock: false));
            return true;
        }

        /// <summary>
        /// Starts one transition. Returns false without side effects when a transition is already in flight or
        /// the destination is not a registered loadable scene, so a caller can keep offering entry.
        /// </summary>
        public bool BeginTransition(string destinationScenePath, double handoffTargetLocalMinutes, string requestedBy)
        {
            if (transitioning)
            {
                RejectedCount++;
                Debug.LogWarning($"[Scene] Refused overlapping transition request from '{requestedBy}' to " +
                    $"'{destinationScenePath}'; '{LastDestination}' is already loading.", this);
                return false;
            }

            if (!IsLoadableScenePath(destinationScenePath))
            {
                RejectedCount++;
                Debug.LogError($"[Scene] Invalid destination scene '{destinationScenePath}' requested by '{requestedBy}'.", this);
                return false;
            }

            if (handoffTargetLocalMinutes < 0d || handoffTargetLocalMinutes >= GameSession.MinutesPerDay ||
                double.IsNaN(handoffTargetLocalMinutes) || double.IsInfinity(handoffTargetLocalMinutes))
            {
                RejectedCount++;
                Debug.LogError($"[Scene] Invalid handoff local time of day {handoffTargetLocalMinutes:R} requested by '{requestedBy}' " +
                    $"(expected 0..1439 game minutes).", this);
                return false;
            }

            LastDestination = destinationScenePath;
            LastRequestedBy = requestedBy;
            LastHandoffLocalMinutes = handoffTargetLocalMinutes;
            LastStartedAt = Time.unscaledTimeAsDouble;
            LastTimeScaleAtStart = Time.timeScale;
            StartedCount++;
            transitioning = true;
            GamePauseState.Reset();
            StartCoroutine(Run(destinationScenePath, handoffTargetLocalMinutes, requestedBy, advanceClock: true));
            return true;
        }

        private IEnumerator Run(string destination, double handoffTargetLocalMinutes, string requestedBy, bool advanceClock)
        {
            string source = SceneManager.GetActiveScene().name;
            GameSession session = GameSession.GetOrCreate();
            FpsInput input = FindAnyObjectByType<FpsInput>(FindObjectsInactive.Include);
            DayNightCycle cycle = FindAnyObjectByType<DayNightCycle>(FindObjectsInactive.Include);

            LastStartedUnderAcceleration = cycle != null && cycle.IsAccelerating;

            // Lock play input and freeze the authoritative clock for the whole fade/load; the destination's own
            // scene-local player and presenter re-acquire control when they initialize.
            if (input != null) input.SetCursorCaptured(false);
            if (cycle != null) cycle.SetClockSuspended(true);

            if (advanceClock)
            {
                Debug.Log($"[Scene] Transition '{source}' -> '{destination}' requested by '{requestedBy}' at " +
                    $"{LastStartedAt:F3}s unscaled; clock {session.CurrentTime:F3} -> next occurrence of " +
                    $"{GameSession.FormatClock(handoffTargetLocalMinutes)} local.", this);
            }
            else
            {
                Debug.Log($"[Scene] Menu transition '{source}' -> '{destination}' requested by '{requestedBy}' at " +
                    $"{LastStartedAt:F3}s unscaled.", this);
            }

            SetCoverage(0f);
            double fadeOutStart = Time.unscaledTimeAsDouble;
            yield return Fade(0f, 1f, fadeOutSeconds);
            LastFadeOutSeconds = (float)(Time.unscaledTimeAsDouble - fadeOutStart);

            if (advanceClock)
            {
                // Forward-only handoff through the existing GameSession API: the absolute clock advances to the
                // next occurrence of the requested local time of day and can never move backwards.
                session.AdvanceToNextOccurrenceOfTimeOfDay(handoffTargetLocalMinutes);
            }
            LastClockAtStart = session.CurrentTime;
            if (holdSeconds > 0f) yield return WaitUnscaled(holdSeconds);

            AsyncOperation operation = null;
            try
            {
                operation = SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
            }
            catch (Exception e)
            {
                Release(cycle, input, "LoadSceneAsync threw for '" + destination + "': " + e.Message);
                yield break;
            }

            if (operation == null)
            {
                Release(cycle, input, "LoadSceneAsync returned no operation for '" + destination + "'.");
                yield break;
            }

            operation.allowSceneActivation = true;
            while (!operation.isDone) yield return null;

            if (SceneManager.GetActiveScene().path != destination)
            {
                Release(cycle, input, "Load of '" + destination + "' did not become the active scene.");
                yield break;
            }

            LastCompletedScene = SceneManager.GetActiveScene().name;
            LastClockAtArrival = GameSession.Instance != null ? GameSession.Instance.CurrentTime : -1d;
            Debug.Log($"[Scene] '{source}' -> '{LastCompletedScene}' loaded; clock {LastClockAtArrival:F3} absolute minutes " +
                $"({GameSession.FormatClock(LastClockAtArrival)} local); one GameSession: {GameSession.Instance != null}.", this);

            double fadeInStart = Time.unscaledTimeAsDouble;
            yield return Fade(1f, 0f, fadeInSeconds);
            LastFadeInSeconds = (float)(Time.unscaledTimeAsDouble - fadeInStart);

            SetCoverage(0f);
            transitioning = false;
            CompletedCount++;
            LastCompletedAt = Time.unscaledTimeAsDouble;
            Debug.Log($"[Scene] Transition complete: fade-out {LastFadeOutSeconds:F3}s, fade-in {LastFadeInSeconds:F3}s, " +
                $"total {LastCompletedAt - LastStartedAt:F3}s unscaled.", this);
        }

        private void Release(DayNightCycle cycle, FpsInput input, string message)
        {
            Debug.LogError("[Scene] " + message, this);
            if (cycle != null) cycle.SetClockSuspended(false);
            if (input != null) input.SetCursorCaptured(true);
            SetCoverage(0f);
            transitioning = false;
        }

        private IEnumerator Fade(float from, float to, float seconds)
        {
            if (seconds <= 0f) { SetCoverage(to); yield break; }
            float elapsed = 0f;
            while (elapsed < seconds)
            {
                // Real time only: Time.unscaledDeltaTime is unaffected by T and by Time.timeScale.
                elapsed += Time.unscaledDeltaTime;
                SetCoverage(Mathf.Lerp(from, to, Mathf.Clamp01(elapsed / seconds)));
                yield return null;
            }
            SetCoverage(to);
        }

        private static IEnumerator WaitUnscaled(float seconds)
        {
            float elapsed = 0f;
            while (elapsed < seconds) { elapsed += Time.unscaledDeltaTime; yield return null; }
        }

        private void SetCoverage(float value)
        {
            coverage = Mathf.Clamp01(value);
            if (fadeImage == null) return;
            fadeImage.color = new Color(0f, 0f, 0f, coverage);
            fadeImage.enabled = coverage > 0f;
            fadeRoot.SetActive(coverage > 0f);
        }

        private void BuildOverlay()
        {
            if (fadeRoot != null) return;

            fadeRoot = new GameObject("SceneTransitionFade",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(Image));
            fadeRoot.transform.SetParent(transform, false);
            fadeRoot.layer = 5;   // UI

            Canvas canvas = fadeRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;   // above the gameplay HUD canvas (20)

            CanvasScaler scaler = fadeRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = .5f;

            RectTransform rect = fadeRoot.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            fadeImage = fadeRoot.GetComponent<Image>();
            fadeImage.color = new Color(0f, 0f, 0f, 0f);
            fadeImage.raycastTarget = false;
            fadeImage.enabled = false;

            fadeRoot.SetActive(false);
        }
    }
}
