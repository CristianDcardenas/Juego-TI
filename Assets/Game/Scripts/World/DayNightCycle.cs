using System;
using JuegoTI.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JuegoTI.World
{
    // Run before LevelController so a genuinely cold Editor entry can be detected.
    [DefaultExecutionOrder(-950)]
    [DisallowMultipleComponent]
    public sealed class DayNightCycle : MonoBehaviour
    {
        [SerializeField] private DayNightSettings settings;
        [SerializeField] private Light sun;
        [SerializeField] private Material skyboxTemplate;
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField, Min(0)] private float minutesPerRealSecond = 4.25f;
        [SerializeField, Min(1)] private float accelerationMultiplier = 8f;
        [Tooltip("Editor-only cold-start alignment: local time of day (540 = 09:00) applied only when no session exists yet. Zero disables it.")]
        [SerializeField, Min(0)] private double editorColdStartMinutes;
        [SerializeField] private Color atmosphereTint = Color.white;
        [SerializeField, Range(.25f, 1.5f)] private float ambientMultiplier = 1f;
        [SerializeField, Range(.25f, 3f)] private float fogMultiplier = 1f;
        [SerializeField, Range(.25f, 1.5f)] private float sunlightMultiplier = 1f;

        private static DayNightCycle activeDriver;
        private GameSession session;
        private Material runtimeSkybox;
        private Material previousSkybox;
        private InputAction accelerateAction;
        private bool externalInput;
        private bool externalHeld;
        private bool suspended;
        private bool initialized;
        private bool wasAccelerating;
        private bool requireRelease;
        private bool hasFocus = true;
        private float nextPresentationRefresh;
        private string lastVisualState;

        public double ObservedTime => session != null ? session.CurrentTime : 0d;
        public double LocalTimeOfDay => session != null ? GameSession.LocalTimeOfDay(session.CurrentTime) : 0d;
        public float MinutesPerRealSecond => minutesPerRealSecond;
        public float AccelerationMultiplier => accelerationMultiplier;
        public bool IsAccelerating { get; private set; }
        public string VisualStateName { get; private set; }
        public bool UsedEditorFallback { get; private set; }
        public Material RuntimeSkybox => runtimeSkybox;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { activeDriver = null; }

        private void Awake()
        {
            if (settings == null || !settings.IsValid || sun == null || skyboxTemplate == null || inputActions == null)
            {
                Debug.LogError("[Time] Assign valid settings, Sun, skybox and input actions.", this);
                enabled = false;
                return;
            }
            runtimeSkybox = new Material(skyboxTemplate) { name = skyboxTemplate.name + " (Runtime)", hideFlags = HideFlags.DontSave };
            InitializeIfActive();
        }

        private bool ClaimActiveScene()
        {
            if (gameObject.scene != SceneManager.GetActiveScene()) return false;
            if (activeDriver != null && activeDriver != this && activeDriver.isActiveAndEnabled &&
                activeDriver.gameObject.scene == gameObject.scene) return false;
            activeDriver = this;
            return true;
        }

        private bool InitializeIfActive()
        {
            if (!ClaimActiveScene()) return false;
            if (initialized) return true;
            bool coldEntry = GameSession.Instance == null;
            session = GameSession.GetOrCreate();
#if UNITY_EDITOR
            // The session already starts at 09:00; this only matters if a scene is authored to cold-start elsewhere.
            if (coldEntry && editorColdStartMinutes > 0d &&
                session.AdvanceToNextOccurrenceOfTimeOfDay(editorColdStartMinutes))
            {
                UsedEditorFallback = true;
                Debug.LogWarning($"[Time] Direct {gameObject.scene.name} Editor start without an initialized session: " +
                    $"cold start aligned to {GameSession.FormatClock(session.CurrentTime)} (local).", this);
            }
#endif
            previousSkybox = RenderSettings.skybox;
            initialized = true;
            RefreshPresentation();
            return true;
        }

        private void OnEnable()
        {
            if (inputActions == null) return;
            InputAction source = inputActions.FindAction("Player/AccelerateTime", false);
            if (source == null)
            {
                Debug.LogError("[Time] Player/AccelerateTime action is missing.", this);
                enabled = false;
                return;
            }
            // Own only this clone, never enable movement/combat or the shared action asset.
            accelerateAction = source.Clone();
            accelerateAction.wantsInitialStateCheck = false;
            if (!externalInput) accelerateAction.Enable();
            requireRelease = true;
        }

        private void Update()
        {
            if (!InitializeIfActive()) { ClearAcceleration(); return; }
            bool pressed = !externalInput && accelerateAction != null && accelerateAction.IsPressed();
            // Inspect the physical binding too: Button actions do not initial-check an already held T.
            if (requireRelease)
            {
                bool physicalT = Keyboard.current != null && Keyboard.current.tKey.isPressed;
                if (!pressed && !physicalT && !externalHeld) requireRelease = false;
            }
            bool held = externalInput ? externalHeld : pressed;
            IsAccelerating = !requireRelease && !suspended && hasFocus && held;
            if (wasAccelerating != IsAccelerating)
            {
                Debug.Log(IsAccelerating ? "[Time] Clock acceleration ON (8x by default)." : "[Time] Clock acceleration OFF.", this);
                wasAccelerating = IsAccelerating;
            }
            if (!suspended && Time.timeScale > 0f)
                AdvanceClock(Time.unscaledDeltaTime, IsAccelerating);
            if (Time.unscaledTime >= nextPresentationRefresh)
            {
                RefreshPresentation();
                nextPresentationRefresh = Time.unscaledTime + .1f;
            }
        }

        // No local game-time accumulator and no ceiling: every tick reads/writes the sole GameSession clock,
        // which is monotonic and unbounded. The repeating day is derived by the visual system with modulo.
        private void AdvanceClock(double realSeconds, bool accelerate)
        {
            if (session == null || realSeconds <= 0 || double.IsNaN(realSeconds) || double.IsInfinity(realSeconds)) return;
            double delta = realSeconds * minutesPerRealSecond * (accelerate ? accelerationMultiplier : 1d);
            session.AdvanceTime(delta);
        }

        // Phase 3 input owner can hand off without enabling a second action listener.
        public void UseExternalAccelerationInput(bool useExternal)
        {
            externalInput = useExternal;
            ClearAcceleration();
            if (accelerateAction == null) return;
            if (useExternal) accelerateAction.Disable(); else accelerateAction.Enable();
        }
        public void SetAccelerationHeld(bool held) { if (externalInput && !suspended) externalHeld = held; }
        public void SetClockSuspended(bool value)
        {
            suspended = value;
            ClearAcceleration();
            if (accelerateAction == null || externalInput) return;
            if (value) accelerateAction.Disable(); else accelerateAction.Enable();
        }

        public void RefreshPresentation()
        {
            if (session == null || runtimeSkybox == null || !ClaimActiveScene()) return;
            DayNightSettings.VisualState state = settings.Evaluate(session.CurrentTime);
            VisualStateName = state.Name;
            sun.transform.rotation = Quaternion.Euler(state.SunEuler);
            sun.color = state.SunColor * atmosphereTint;
            sun.intensity = state.SunIntensity * sunlightMultiplier;
            // Fade shallow-angle shadow artifacts while keeping daytime contact/readability.
            sun.shadowStrength = Mathf.Lerp(.2f, .85f, Mathf.InverseLerp(.7f, 1.45f, state.SunIntensity));
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            Color sky = state.AmbientSky * atmosphereTint * ambientMultiplier;
            Color equator = state.AmbientEquator * atmosphereTint * ambientMultiplier;
            Color ground = state.AmbientGround * atmosphereTint * ambientMultiplier;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            // Cheap analytic ambient probe; no DynamicGI.UpdateEnvironment or realtime GI.
            var probe = new SphericalHarmonicsL2();
            probe.AddAmbientLight(equator.linear * .65f);
            probe.AddDirectionalLight(Vector3.up, sky.linear, .9f);
            probe.AddDirectionalLight(Vector3.down, ground.linear, .65f);
            RenderSettings.ambientProbe = probe;
            RenderSettings.reflectionIntensity = .15f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = state.FogColor * atmosphereTint;
            RenderSettings.fogDensity = state.FogDensity * fogMultiplier;
            runtimeSkybox.SetColor("_ZenithColor", state.SkyZenith * atmosphereTint);
            runtimeSkybox.SetColor("_HorizonColor", state.SkyHorizon * atmosphereTint);
            runtimeSkybox.SetColor("_GroundColor", ground);
            runtimeSkybox.SetFloat("_Exposure", state.SkyExposure);
            runtimeSkybox.SetVector("_SunDirection", -sun.transform.forward);
            runtimeSkybox.SetColor("_SunColor", state.SunColor * state.SunIntensity);
            RenderSettings.skybox = runtimeSkybox;
            if (lastVisualState != state.Name)
            {
                lastVisualState = state.Name;
                Debug.Log($"[Time] {state.Name} at {GameSession.FormatClock(session.CurrentTime)} local " +
                    $"({session.CurrentTime:F2} absolute minutes, {gameObject.scene.name}).", this);
            }
        }

        private void ClearAcceleration() { externalHeld = false; IsAccelerating = false; requireRelease = true; }
        private void OnApplicationFocus(bool focus) { hasFocus = focus; if (!focus) ClearAcceleration(); }
        private void OnDisable()
        {
            ClearAcceleration();
            wasAccelerating = false;
            if (accelerateAction != null) { accelerateAction.Disable(); accelerateAction.Dispose(); accelerateAction = null; }
            if (activeDriver == this) activeDriver = null;
        }
        private void OnDestroy()
        {
            if (runtimeSkybox == null) return;
            if (RenderSettings.skybox == runtimeSkybox) RenderSettings.skybox = previousSkybox;
            Destroy(runtimeSkybox);
        }
    }
}
