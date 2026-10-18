using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoTI.Combat;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.UI;
using JuegoTI.Waves;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only Play Mode acceptance harness for the professional HUD pass:
// the center-screen wave countdown (driven by WaveManager.NextWaveStartTime) and the
// animated bottom-left player health bar (driven by PlayerHealth).
// It changes no gameplay value: every number it asserts already belongs to the
// validated Phase 3/4/5/6 implementation.
[InitializeOnLoad]
public static class HudPolishValidationTools
{
    private const string SessionKey = "JuegoTI.HudPolish.Validation";
    private const string Folder = ".Aura/Automation/HudScreenshots";
    private const string ValidationFile = ".Aura/Automation/HudPolishValidation.txt";
    private const string ProgressFile = ".Aura/Automation/HudPolishProgress.txt";
    private const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string RuinsScene = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string Forest = "Level01_CursedForest";
    private const string Ruins = "Level02_CorruptedRuins";

    // Mirrors of the GameHud tier colours, so a silent palette regression fails here.
    private static readonly Color Healthy = new Color(.36f, .85f, .44f);
    private static readonly Color Caution = new Color(.95f, .72f, .22f);
    private static readonly Color Critical = new Color(.94f, .28f, .26f);

    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<InputDevice> suppressedDevices = new List<InputDevice>();
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    private static Keyboard keyboard;
    private static Mouse mouse;
    private static GameSession owner;
    private static FpsInput input;
    private static FpsPlayerController controller;
    private static PlayerHealth health;
    private static HitscanWeapon weapon;
    private static GameHud hud;
    private static DayNightCycle cycle;
    private static CharacterController body;
    private static Camera camera;
    private static WaveManager waveManager;
    private static Func<bool> pending;

    private static bool running, clockFrozen, freezeAi;
    private static Key[] heldKeys = new Key[0];
    private static bool heldMouse;
    private static Vector2 heldDelta;
    private static double lastMinutes, bootMinutes, timeout;
    private static float originalScale, originalFixed;
    private static int loads;
    private static string activity;

    static HudPolishValidationTools()
    {
        EditorApplication.playModeStateChanged += PlayModeChanged;
        SceneManager.sceneLoaded += SceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CaptureBoot()
    {
        if (!SessionState.GetBool(SessionKey + ".Armed", false) || GameSession.Instance == null) return;
        bootMinutes = GameSession.Instance.CurrentTime;
        DayNightCycle found = Optional<DayNightCycle>();
        if (found != null) found.SetClockSuspended(true);
    }

    public static string BeginValidation()
    {
        Require(!EditorApplication.isPlaying, "Arm the HUD polish harness in Edit Mode.");
        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        Require(!SceneManager.GetActiveScene().isDirty, "Scene must be clean before Play Mode.");
        Directory.CreateDirectory(Folder);
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result",
            "ARMED: enter Play Mode; the HUD acceptance sequence runs Level01 then Level02 and takes about 60 seconds.");
        return Result();
    }

    public static string Result() { return SessionState.GetString(SessionKey + ".Result", "No HUD polish run yet."); }

    private static void PlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) { if (running) Interrupted(); else Cleanup(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(SessionKey + ".Armed", false)) return;
        SessionState.SetBool(SessionKey + ".Armed", false);

        if (bootMinutes <= 0d && GameSession.Instance != null)
        {
            bootMinutes = GameSession.Instance.CurrentTime;
            DayNightCycle bootCycle = Optional<DayNightCycle>();
            if (bootCycle != null) bootCycle.SetClockSuspended(true);
        }

        try
        {
            checks.Clear(); errors.Clear(); warnings.Clear(); stack.Clear();
            pending = null; freezeAi = false;
            running = true; activity = "boot"; loads = 0;
            originalScale = Time.timeScale; originalFixed = Time.fixedDeltaTime;
            owner = GameSession.Instance;
            Require(owner != null, "A persistent GameSession must exist at boot.");
            lastMinutes = owner.CurrentTime;
            FocusGame();
            suppressedDevices.Clear();
            foreach (InputDevice device in InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }
            keyboard = InputSystem.AddDevice<Keyboard>("HudPolishKeyboard");
            mouse = InputSystem.AddDevice<Mouse>("HudPolishMouse");
            Bind();
            Application.logMessageReceived += OnLog;
            stack.Push(Main());
            EditorApplication.update += Update;
            timeout = EditorApplication.timeSinceStartup + 600;
            SetResult("RUNNING: boot");
        }
        catch (Exception e) { Fail(e); }
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!running || scene != SceneManager.GetActiveScene()) return;
        loads++;
        Bind();
        ResyncClock();
    }

    private static void Bind()
    {
        input = Single<FpsInput>();
        controller = input.GetComponent<FpsPlayerController>();
        health = input.GetComponent<PlayerHealth>();
        weapon = input.GetComponent<HitscanWeapon>();
        hud = input.GetComponent<GameHud>();
        body = input.GetComponent<CharacterController>();
        camera = input.GetComponentInChildren<Camera>();
        cycle = Single<DayNightCycle>();
        waveManager = Single<WaveManager>();

        Require(hud != null, "GameHud must exist on the Player in " + SceneManager.GetActiveScene().name + ".");
        Require(hud.GetComponentsInChildren<Canvas>(true).Length == 1,
            "GameHud must own exactly one Canvas (found " + hud.GetComponentsInChildren<Canvas>(true).Length + ").");
        Require(hud.GetComponentsInChildren<Transform>(true).Count(t => t.name == "WaveCountdown") == 1,
            "Exactly one WaveCountdown subtree must exist under the HUD canvas.");
        Require(All<GameHud>().Length == 1,
            "Exactly one GameHud must exist in the scene (found " + All<GameHud>().Length + ").");
    }

    private static void Update()
    {
        if (!running || !EditorApplication.isPlaying) return;
        try
        {
            Require(EditorApplication.timeSinceStartup < timeout, "Validation timeout during " + activity + ".");
            Require(Time.timeScale == originalScale && originalScale == 1f && Time.fixedDeltaTime == originalFixed,
                "Time.timeScale (" + Time.timeScale.ToString("R") + ") or Time.fixedDeltaTime (" +
                Time.fixedDeltaTime.ToString("R") + ") was modified.");
            Require(owner != null && GameSession.Instance == owner && owner.CurrentTime >= lastMinutes,
                "One unchanged GameSession owning a monotonic clock.");
            lastMinutes = owner.CurrentTime;

            // Enemies keep their hit capsule; only their AI is parked, so damage numbers stay attributable.
            if (freezeAi) SetEnemyAi(false);

            RestoreControl();
            if (pending != null) { if (!pending()) return; pending = null; }
            if (stack.Count == 0) { Finish(); return; }
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); return; }
            if (top.Current is IEnumerator nested) stack.Push(nested);
            else if (top.Current is Func<bool> condition) pending = condition;
        }
        catch (Exception e) { Fail(e); }
    }

    private static IEnumerator Main()
    {
        yield return null;
        BootState(Forest);
        yield return HealthTiers(Forest);
        yield return ReticleCombatAndMovement(Forest);

        // Level01 (3-enemy wave 1) -> full countdown observation up to Wave 2 spawning.
        yield return CountdownWindow(Forest, 1, false, false);
        // Level01 (4-enemy wave 2) -> countdown evidence, then death mid-countdown and an R retry.
        yield return CountdownWindow(Forest, 2, true, true);
        yield return LevelTwoBoot();
    }

    // ------------------------------------------------------------------ boot / palette

    private static void BootState(string label)
    {
        activity = label + " boot HUD state"; SetResult("RUNNING: " + activity);

        Require(hud.DisplayedHealth == "100 / 100", label + ": boot HUD reads '100 / 100' (actual '" + hud.DisplayedHealth + "').");
        Require(Mathf.Abs(hud.HealthTargetFraction - 1f) < .001f && hud.HealthBarFraction > .985f,
            label + ": health bar starts full (target " + hud.HealthTargetFraction.ToString("F3") +
            ", rendered " + hud.HealthBarFraction.ToString("F3") + ").");
        Require(IsColour(hud.HealthBarColor, Healthy),
            label + ": full health uses the healthy green tier (actual " + Name(hud.HealthBarColor) + ").");
        Require(hud.HealthOverlayAlpha < .02f, label + ": no danger feedback is shown at full health.");
        Require(hud.CrosshairVisible, label + ": the aiming reticle is still present.");
        Require(!hud.CountdownVisible,
            label + ": the wave countdown is hidden while Wave 1 is being fought (digit '" + hud.DisplayedCountdown + "').");
        Require(hud.DisplayedWaveTitle == "WAVE 1/3",
            label + ": the wave panel still reads 'WAVE 1/3' (actual '" + hud.DisplayedWaveTitle + "').");

        hud.RefreshClock();
        string expectedClock = GameSession.FormatClock(owner.CurrentTime);
        Require(hud.DisplayedClock == expectedClock,
            label + ": the HUD clock still mirrors the authoritative session (" + hud.DisplayedClock + " vs " + expectedClock + ").");

        Pass(label + ": one HUD canvas, one countdown subtree, full green bar reading '100 / 100', reticle and wave panel intact, clock authoritative at " + expectedClock + ".");
    }

    // ------------------------------------------------------------------ health bar

    private static IEnumerator HealthTiers(string label)
    {
        activity = label + " health bar tiers"; SetResult("RUNNING: " + activity);
        freezeAi = true;
        health.Heal(1000f);
        yield return Settle(() => hud.HealthBarFraction > .985f, .9);
        Require(health.CurrentHealth == 100f && hud.DisplayedHealth == "100 / 100" && IsColour(hud.HealthBarColor, Healthy),
            label + ": baseline at full health is green '100 / 100' (actual '" + hud.DisplayedHealth + "', " + Name(hud.HealthBarColor) + ").");

        // ---- medium tier ----
        health.TakeDamage(45f);
        Require(health.CurrentHealth == 55f && hud.DisplayedHealth == "55 / 100",
            label + ": damage updates the numeric readout synchronously (health " + health.CurrentHealth.ToString("F1") +
            ", HUD '" + hud.DisplayedHealth + "').");
        yield return Settle(() => hud.HealthBarFraction <= .562f, .9);
        Require(Mathf.Abs(hud.HealthBarFraction - .55f) < .02f,
            label + ": the bar fill animates to 55% (rendered " + hud.HealthBarFraction.ToString("F3") + ").");
        Require(IsColour(hud.HealthBarColor, Caution),
            label + ": 55/100 uses the amber medium tier (actual " + Name(hud.HealthBarColor) + ").");
        Pass(label + ": 45 damage -> '55 / 100', bar animated to " + hud.HealthBarFraction.ToString("F3") + " of the track in amber.");

        // ---- critical tier ----
        health.TakeDamage(30f);
        Require(health.CurrentHealth == 25f && hud.DisplayedHealth == "25 / 100",
            label + ": the second hit drops the readout to '25 / 100' (actual '" + hud.DisplayedHealth + "').");
        yield return Settle(() => hud.HealthBarFraction <= .262f, .9);
        Require(Mathf.Abs(hud.HealthBarFraction - .25f) < .02f,
            label + ": the bar fill animates to 25% (rendered " + hud.HealthBarFraction.ToString("F3") + ").");
        Require(IsColour(hud.HealthBarColor, Critical),
            label + ": 25/100 uses the red critical tier (actual " + Name(hud.HealthBarColor) + ").");
        yield return Wait(.3);
        Require(hud.HealthOverlayAlpha > .03f && hud.HealthOverlayAlpha <= .30f,
            label + ": the critical pulse stays in a restrained range (overlay alpha " + hud.HealthOverlayAlpha.ToString("F3") + ").");
        Pass(label + ": 25/100 is red with a restrained danger pulse (overlay alpha " + hud.HealthOverlayAlpha.ToString("F3") + ", ceiling 0.30).");
        yield return Capture(label + "_Health_Critical.png", "critical health bar");

        // ---- healing returns to the healthy tier ----
        health.Heal(75f);
        Require(health.CurrentHealth == 100f && hud.DisplayedHealth == "100 / 100",
            label + ": healing restores '100 / 100' (actual '" + hud.DisplayedHealth + "').");
        yield return Settle(() => hud.HealthBarFraction >= .985f, .9);
        Require(IsColour(hud.HealthBarColor, Healthy) && hud.HealthOverlayAlpha < .05f,
            label + ": healing returns the bar to green and clears the danger feedback.");
        Pass(label + ": a heal from 25 to 100 animated the bar back to " + hud.HealthBarFraction.ToString("F3") + " and reset the green tier.");
        freezeAi = false;
    }

    // ------------------------------------------------------------------ preserved input/combat

    private static IEnumerator ReticleCombatAndMovement(string label)
    {
        activity = label + " reticle, combat and movement"; SetResult("RUNNING: " + activity);
        freezeAi = true;

        Require(hud.CrosshairVisible, label + ": the reticle is visible during combat.");
        Require(waveManager.IsWaveActive && waveManager.CurrentWaveNumber == 1,
            label + ": Wave 1 is active while the preserved systems are exercised.");

        EnemyHealth target = waveManager.AliveEnemies.FirstOrDefault(e => e != null && !e.IsDead);
        Require(target != null, label + ": a live wave enemy exists to shoot.");
        health.Heal(1000f);
        int hitsBefore = target.Hits;
        PositionPlayerForClearShot(label, target);
        LookAt(target.transform.position + Vector3.up * 1.0f);
        Physics.SyncTransforms();
        weapon.TryFire();
        yield return null;
        yield return null;
        Require(target.Hits == hitsBefore + 1 && Mathf.Abs(target.LastDamage - 25f) < .001f,
            label + ": hitscan shooting still applies 25 damage per shot (hits " + hitsBefore + " -> " + target.Hits +
            ", last damage " + target.LastDamage.ToString("F1") + ").");
        Pass(label + ": the reticle is intact and HitscanWeapon still deals 25 damage per shot.");

        // Movement: a short forward walk from the authored spawn must still move the player.
        Teleport(Home());
        yield return Wait(.15);
        Vector3 start = body.transform.position;
        SetKeys(Key.W);
        yield return Wait(.5);
        SetKeys();
        float walked = FlatDistance(start, body.transform.position);
        Require(walked > 1.0f, label + ": walking forward still moves the player (moved " + walked.ToString("F2") + " m in 0.5 s).");
        Pass(label + ": walking moved the player " + walked.ToString("F2") + " m in 0.50 s (about " +
             (walked / 0.5f).ToString("F2") + " m/s), consistent with the untouched 4.5 m/s walk speed.");
        Teleport(Home());
        health.Heal(1000f);
        freezeAi = false;
    }

    // ------------------------------------------------------------------ countdown

    private static IEnumerator CountdownWindow(string label, int waveToClear, bool captureEvidence, bool dieAndRetry)
    {
        activity = label + " wave " + waveToClear + " -> countdown"; SetResult("RUNNING: " + activity);

        Require(waveManager.IsWaveActive && waveManager.CurrentWaveNumber == waveToClear,
            label + ": wave " + waveToClear + " is active before it is cleared for the countdown check.");
        Require(!hud.CountdownVisible, label + ": no countdown is shown while wave " + waveToClear + " is still running.");

        // Let the whole wave spawn, then clear it, so the wave genuinely completes.
        health.Heal(1000f);
        double spawnWait = Now + 20.0;
        while (waveManager.CurrentWaveSpawnedCount < waveManager.CurrentWaveTargetCount && Now < spawnWait)
        {
            health.Heal(1000f);
            yield return null;
        }
        Require(waveManager.CurrentWaveSpawnedCount == waveManager.CurrentWaveTargetCount,
            label + ": wave " + waveToClear + " fully spawned (" + waveManager.CurrentWaveSpawnedCount + "/" +
            waveManager.CurrentWaveTargetCount + ").");

        EnemyHealth[] living = waveManager.AliveEnemies.Where(e => e != null && !e.IsDead).ToArray();
        for (int i = 0; i < living.Length; i++) living[i].TakeDamage(1000f);

        yield return Until(() => waveManager.IsWaitingBetweenWaves || waveManager.AllWavesCompleted);
        Require(waveManager.IsWaitingBetweenWaves,
            label + ": clearing wave " + waveToClear + " must enter the inter-wave interval, not end the level.");
        Require(!waveManager.AllWavesCompleted, label + ": the level still has a following wave scheduled.");

        double cleared = waveManager.WaveClearedTimes[waveToClear - 1];
        double scheduled = waveManager.NextWaveStartTime;
        double window = scheduled - cleared;
        Require(Math.Abs(window - waveManager.InterWaveDelay) < .05,
            label + ": the countdown window is the authoritative inter-wave delay (" + window.ToString("F3") + "s vs " +
            waveManager.InterWaveDelay.ToString("F3") + "s).");

        yield return Settle(() => hud.CountdownVisible && hud.CountdownAlpha > .95f, 1.2);
        Require(hud.CountdownVisible && hud.CountdownAlpha > .95f,
            label + ": the center-screen countdown faded in (visible " + hud.CountdownVisible +
            ", alpha " + hud.CountdownAlpha.ToString("F3") + ").");
        Require(hud.DisplayedWaveTitle == "WAVE " + (waveToClear + 1) + "/" + waveManager.TotalWaveCount,
            label + ": the corner wave panel still announces the next wave (actual '" + hud.DisplayedWaveTitle + "').");
        Require(hud.CrosshairVisible, label + ": the reticle stays available while the countdown is on screen.");
        Pass(label + ": the countdown faded in at the start of the authoritative inter-wave interval (" +
             window.ToString("F2") + "s) with the reticle still visible.");

        if (captureEvidence)
            yield return Capture(label + "_Countdown_" + hud.DisplayedCountdown + ".png", "center-screen wave countdown");

        List<int> sequence = new List<int>();
        double watchEnd = Now + window + 2.5;
        bool brokeForDeath = false;
        while ((waveManager.IsWaitingBetweenWaves || hud.CountdownVisible) && Now < watchEnd)
        {
            if (dieAndRetry && Now - cleared > 1.7 && waveManager.IsWaitingBetweenWaves)
            {
                brokeForDeath = true;
                break;
            }

            if (waveManager.IsWaitingBetweenWaves)
            {
                int digit = hud.CountdownSeconds;
                if (digit >= 0)
                {
                    double remaining = waveManager.NextWaveStartTime - Now;
                    int expected = Mathf.Clamp(Mathf.RoundToInt((float)remaining), 0, 10);
                    Require(Math.Abs(digit - expected) <= 1,
                        label + ": the displayed digit must track the authoritative schedule (shown " + digit +
                        ", schedule says " + expected + " at " + remaining.ToString("F3") + "s remaining).");
                    Require(hud.DisplayedCountdown == digit.ToString("0"),
                        label + ": the rendered text matches the tracked digit (text '" + hud.DisplayedCountdown +
                        "', digit " + digit + ").");
                    if (sequence.Count == 0 || sequence[sequence.Count - 1] != digit) sequence.Add(digit);
                }
            }
            yield return null;
        }

        Require(sequence.Count >= 2, label + ": the countdown produced a digit sequence (got " + string.Join(",", sequence) + ").");
        Require(sequence[0] <= (int)Math.Ceiling(window),
            label + ": the first digit comes from the real schedule, not a hard-coded 10 (first digit " + sequence[0] +
            ", window " + window.ToString("F2") + "s).");
        Require(sequence[0] >= (int)Math.Round(window) - 1,
            label + ": the countdown starts right at the beginning of the interval (first digit " + sequence[0] + ").");
        for (int i = 1; i < sequence.Count; i++)
            Require(sequence[i] == sequence[i - 1] - 1,
                label + ": the countdown decreases by exactly one per step (sequence " + string.Join(",", sequence) + ").");
        if (!brokeForDeath)
            Require(sequence[sequence.Count - 1] == 0,
                label + ": the countdown reaches 0 (sequence " + string.Join(",", sequence) + ").");
        Pass(label + ": the countdown tracked the schedule digit-for-digit: " + string.Join(" -> ", sequence) + ".");

        if (brokeForDeath)
        {
            yield return DieAndRetryDuringCountdown(label, waveToClear);
            yield break;
        }

        Require(!waveManager.IsWaitingBetweenWaves && waveManager.IsWaveActive && waveManager.CurrentWaveNumber == waveToClear + 1,
            label + ": wave " + (waveToClear + 1) + " started once the schedule expired.");
        double elapsed = waveManager.WaveStartTimes[waveToClear] - cleared;
        Require(elapsed >= 5.85 && elapsed <= 6.35,
            label + ": the real inter-wave delay is unchanged at " + elapsed.ToString("F3") + "s (approved 6.0s).");

        yield return Settle(() => !hud.CountdownVisible, .6);
        Require(!hud.CountdownVisible,
            label + ": the countdown is gone once the wave begins (visible " + hud.CountdownVisible +
            ", alpha " + hud.CountdownAlpha.ToString("F3") + ").");

        Pass(label + ": intermission " + waveToClear + "->" + (waveToClear + 1) + " showed the countdown for exactly the scheduled " +
             window.ToString("F2") + "s (" + string.Join(" -> ", sequence) + "), hid it when Wave " + (waveToClear + 1) +
             " spawned, and Wave " + (waveToClear + 1) + " still started at " + elapsed.ToString("F3") + "s after the clear.");
    }

    private static IEnumerator DieAndRetryDuringCountdown(string label, int clearedWave)
    {
        activity = label + " death mid-countdown and R retry"; SetResult("RUNNING: " + activity);

        Require(waveManager.IsWaitingBetweenWaves,
            label + ": the intermission is still running when the player dies.");
        Require(hud.CountdownVisible,
            label + ": the countdown is on screen at the moment of death (visible " + hud.CountdownVisible + ").");
        int digitAtDeath = hud.CountdownSeconds;

        health.TakeDamage(1000f);
        Require(health.IsDead && hud.DeathVisible && hud.DisplayedHealth == "0 / 100",
            label + ": lethal damage shows the death overlay and '0 / 100' (actual '" + hud.DisplayedHealth + "').");
        Require(!hud.CrosshairVisible, label + ": the reticle is hidden by the death overlay.");
        Require(!hud.CountdownVisible,
            label + ": the countdown is killed immediately on death (visible " + hud.CountdownVisible +
            ", alpha " + hud.CountdownAlpha.ToString("F3") + ").");
        yield return Settle(() => hud.HealthBarFraction < .02f, .8);
        Require(hud.HealthBarFraction < .02f,
            label + ": the health bar drains to zero on death (rendered " + hud.HealthBarFraction.ToString("F3") + ").");
        Pass(label + ": death at countdown digit " + digitAtDeath + " showed '0 / 100', emptied the bar, hid the reticle and stopped the countdown instantly.");

        double deadFor = Now + 1.0;
        while (Now < deadFor)
        {
            Require(!hud.CountdownVisible, label + ": no countdown may appear while the player is dead.");
            yield return null;
        }

        SetKeys(Key.R);
        int beforeLoad = loads;
        yield return Until(() => loads > beforeLoad);
        SetKeys();
        yield return null;
        yield return null;

        Require(SceneManager.GetActiveScene().path == ForestScene, label + ": retry reloaded the current scene only.");
        Require(!health.IsDead && health.CurrentHealth == 100f && !hud.DeathVisible && hud.DisplayedHealth == "100 / 100",
            label + ": retry restored 100 HP and cleared the death overlay (actual '" + hud.DisplayedHealth + "').");
        yield return Settle(() => hud.HealthBarFraction > .98f, .8);
        Require(hud.HealthBarFraction > .98f && IsColour(hud.HealthBarColor, Healthy),
            label + ": the rebuilt bar is full and green (rendered " + hud.HealthBarFraction.ToString("F3") + ", " + Name(hud.HealthBarColor) + ").");
        Require(!hud.CountdownVisible && hud.CountdownSeconds == -1,
            label + ": the rebuilt HUD carries no stale countdown from the previous run (visible " + hud.CountdownVisible +
            ", digit " + hud.CountdownSeconds + ").");
        Require(waveManager.CurrentWaveNumber == 1 && waveManager.IsWaveActive && waveManager.TotalDefeatedCount == 0,
            label + ": the rebuilt WaveManager restarted at Wave 1 with no carried-over kills.");
        Require(hud.GetComponentsInChildren<Transform>(true).Count(t => t.name == "WaveCountdown") == 1 && All<GameHud>().Length == 1,
            label + ": retry produced exactly one GameHud and one countdown subtree (no duplicates).");
        Require(hud.CrosshairVisible, label + ": the reticle returned with the rebuilt HUD.");
        Pass(label + ": R retry rebuilt the HUD with a full green bar, no stale countdown, one countdown subtree and Wave 1/3 restarted.");
        yield return Capture(label + "_AfterRetry.png", "HUD after R retry");
    }

    // ------------------------------------------------------------------ second scene

    private static IEnumerator LevelTwoBoot()
    {
        activity = Ruins + " boot"; SetResult("RUNNING: " + activity);

        SetKeys();
        ClockActive(false);
        owner.AdvanceToAtLeast(1080d);
        cycle.RefreshPresentation();
        int beforeLoad = loads;
        SceneManager.LoadSceneAsync(RuinsScene, LoadSceneMode.Single);
        yield return Until(() => loads > beforeLoad);
        yield return null;
        yield return null;

        Require(SceneManager.GetActiveScene().path == RuinsScene, "Level 02 is the active scene after the test-only load.");
        Require(GameSession.Instance == owner, "Level 02 shares the same persistent GameSession.");

        Require(hud != null && hud.DisplayedHealth == "100 / 100", Ruins + ": the redesigned HUD boots with '100 / 100'.");
        Require(hud.HealthBarFraction > .985f && IsColour(hud.HealthBarColor, Healthy),
            Ruins + ": the health bar boots full and green (rendered " + hud.HealthBarFraction.ToString("F3") + ").");
        Require(!hud.CountdownVisible, Ruins + ": no countdown is shown while Level 02's Wave 1 is active.");
        Require(hud.CrosshairVisible, Ruins + ": the reticle is present in Level 02.");
        Require(hud.FinalLevel && hud.Portal == null && !hud.PortalPanelVisible,
            Ruins + ": the final-level presentation is unchanged (no portal panel).");
        hud.RefreshClock();
        Require(hud.DisplayedClock == GameSession.FormatClock(owner.CurrentTime) && hud.DisplayedClock == "18:00",
            Ruins + ": the HUD clock shows the authoritative arrival time (actual '" + hud.DisplayedClock + "').");
        Pass(Ruins + ": the same redesigned HUD boots correctly in the second gameplay scene at " + hud.DisplayedClock +
             " with a full green bar, intact reticle and no countdown.");
        yield return Capture(Ruins + "_HudBoot.png", "Level02 HUD");
    }

    // ------------------------------------------------------------------ helpers

    private static IEnumerator Wait(double seconds) { double end = Now + seconds; while (Now < end) yield return null; }
    private static Func<bool> Until(Func<bool> predicate) { return predicate; }

    private static IEnumerator Settle(Func<bool> done, double seconds)
    {
        double end = Now + seconds;
        while (Now < end && !done()) yield return null;
    }

    private static IEnumerator Capture(string name, string caption)
    {
        hud.RefreshClock();
        hud.RefreshWave();
        string path = Folder + "/" + name;
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        yield return Wait(.45);
        Require(File.Exists(path) && new FileInfo(path).Length > 1000, "Screenshot was not saved: " + path);
        Pass("Evidence " + path + " (" + caption + ", HUD health '" + hud.DisplayedHealth + "', wave '" +
             hud.DisplayedWaveTitle + " / " + hud.DisplayedWaveDetail + "', countdown '" +
             (hud.CountdownVisible ? hud.DisplayedCountdown : "hidden") + "').");
    }

    private static void SetEnemyAi(bool enabled)
    {
        if (waveManager == null) return;
        foreach (EnemyHealth enemy in waveManager.AllSpawnedEnemies)
        {
            if (enemy == null || enemy.IsDead) continue;
            EnemyController ai = enemy.GetComponent<EnemyController>();
            if (ai != null && ai.enabled != enabled) ai.enabled = enabled;
        }
    }

    private static bool IsColour(Color actual, Color expected)
    {
        return Mathf.Abs(actual.r - expected.r) < .02f && Mathf.Abs(actual.g - expected.g) < .02f && Mathf.Abs(actual.b - expected.b) < .02f;
    }

    private static string Name(Color c)
    {
        if (IsColour(c, Healthy)) return "healthy green";
        if (IsColour(c, Caution)) return "amber";
        if (IsColour(c, Critical)) return "critical red";
        return "rgb(" + c.r.ToString("F2") + "," + c.g.ToString("F2") + "," + c.b.ToString("F2") + ")";
    }

    private static double Now => Time.timeAsDouble;
    private static float FlatDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

    private static Transform LevelRoot()
    {
        return SceneManager.GetActiveScene().GetRootGameObjects().Single(g => g.name == "LevelRoot").transform;
    }

    private static Vector3 Home() { return LevelRoot().Find("FutureGameplayMarkers/PlayerSpawn").position; }

    private static T Single<T>() where T : Component
    { return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>()).Single(); }

    private static T Optional<T>() where T : Component
    { return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>()).FirstOrDefault(); }

    private static T[] All<T>() where T : Component
    { return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>()).ToArray(); }

    private static void FocusGame()
    {
        Type type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        EditorWindow window = EditorWindow.GetWindow(type);
        if (window != null) window.Focus();
    }

    private static void ClockActive(bool active)
    {
        if (clockFrozen == !active) return;
        cycle.SetClockSuspended(!active);
        clockFrozen = !active;
    }

    private static void ResyncClock()
    {
        clockFrozen = true;
        if (cycle != null) cycle.SetClockSuspended(true);
    }

    private static void PositionPlayerForClearShot(string label, EnemyHealth targetEnemy)
    {
        Vector3 enemyPos = targetEnemy.transform.position;
        CapsuleCollider targetCol = targetEnemy.GetComponent<CapsuleCollider>();
        Require(targetCol != null, label + ": " + targetEnemy.name + " has no hit capsule to aim at.");
        Vector3 aimPoint = enemyPos + Vector3.up * 1.0f;
        float baseY = Home().y;

        Vector3[] directions =
        {
            new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, 1f), new Vector3(-1f, 0f, 0f), new Vector3(1f, 0f, 0f),
            new Vector3(-0.707f, 0f, -0.707f), new Vector3(0.707f, 0f, -0.707f),
            new Vector3(-0.707f, 0f, 0.707f), new Vector3(0.707f, 0f, 0.707f)
        };
        float[] distances = { 1.8f, 2.4f, 3.2f };

        for (int d = 0; d < distances.Length; d++)
        {
            for (int i = 0; i < directions.Length; i++)
            {
                Vector3 candidate = enemyPos + directions[i] * distances[d];
                candidate.y = baseY;
                if (Mathf.Abs(candidate.x) > 18.3f || Mathf.Abs(candidate.z) > 18.3f) continue;

                Vector3 camOrigin = candidate + Vector3.up * 1.65f;
                Vector3 rayDir = (aimPoint - camOrigin).normalized;
                if (Physics.Raycast(camOrigin, rayDir, out RaycastHit hit, 12f, weapon.HitMask, QueryTriggerInteraction.Ignore) &&
                    hit.collider == targetCol)
                {
                    Teleport(candidate);
                    LookAt(aimPoint);
                    Physics.SyncTransforms();
                    return;
                }
            }
        }

        throw new InvalidOperationException(label + ": no unobstructed firing pose was found for " + targetEnemy.name + ".");
    }

    private static void LookAt(Vector3 world)
    {
        Vector3 eye = camera.transform.position;
        Vector3 flat = world - eye; flat.y = 0f;
        float yaw = flat.sqrMagnitude < .0001f ? body.transform.eulerAngles.y : Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        SetLook(yaw, -Mathf.Atan2(world.y - eye.y, flat.magnitude) * Mathf.Rad2Deg);
    }

    private static void SetLook(float yaw, float pitch)
    {
        body.enabled = false;
        body.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        body.enabled = true;
        typeof(FpsPlayerController).GetField("pitch", Private).SetValue(controller, pitch);
        camera.transform.parent.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        Physics.SyncTransforms();
    }

    private static void Teleport(Vector3 position, float yaw = 0f)
    {
        body.enabled = false;
        body.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        typeof(FpsPlayerController).GetField("verticalSpeed", Private).SetValue(controller, 0f);
        typeof(FpsPlayerController).GetField("pitch", Private).SetValue(controller, 0f);
        camera.transform.parent.localRotation = Quaternion.identity;
        Physics.SyncTransforms();
        body.enabled = true;
    }

    private static void SetKeys(params Key[] keys) { heldKeys = keys ?? new Key[0]; PushKeys(heldKeys); }

    private static void PushKeys(Key[] keys)
    { if (keyboard == null || !keyboard.added) return; InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); InputSystem.Update(); }

    private static void PushMouse()
    {
        if (mouse == null || !mouse.added) return;
        InputSystem.QueueStateEvent(mouse, new MouseState { buttons = (ushort)(heldMouse ? 1 : 0), delta = heldDelta });
        InputSystem.Update();
        heldDelta = Vector2.zero;
    }

    private static void RestoreControl()
    {
        if (input == null || health == null || health.IsDead) return;
        bool repaired = false;
        if (keyboard != null && keyboard.added && !keyboard.enabled) { InputSystem.EnableDevice(keyboard); repaired = true; }
        if (mouse != null && mouse.added && !mouse.enabled) { InputSystem.EnableDevice(mouse); repaired = true; }
        input.SendMessage("OnApplicationFocus", true);
        if (cycle != null) cycle.SendMessage("OnApplicationFocus", true);
        if (!input.CursorCaptured) { input.SetCursorCaptured(true); repaired = true; }
        if (repaired) { heldKeys = new Key[0]; PushKeys(heldKeys); }
        else { PushKeys(heldKeys); PushMouse(); }
    }

    private static void OnLog(string text, string trace, LogType type)
    {
        if (!running) return;
        if (type == LogType.Error || type == LogType.Exception) errors.Add(text);
        else if (type == LogType.Warning) warnings.Add(text);
    }

    private static void Pass(string text) { checks.Add("PASS: " + text); }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void SetResult(string text)
    {
        SessionState.SetString(SessionKey + ".Result", text);
        try { File.WriteAllText(ProgressFile, text); } catch { }
    }

    private static void Finish()
    {
        Require(errors.Count == 0, "Runtime errors were produced: " + string.Join(" | ", errors));
        Pass("No runtime errors or exceptions were produced during the whole HUD run. Time.timeScale stayed 1 and " +
             "Time.fixedDeltaTime stayed " + originalFixed.ToString("R", CultureInfo.InvariantCulture) + ". Warnings observed: " +
             (warnings.Count == 0 ? "none." : string.Join(" | ", warnings)));
        string result = "PASS\n" + string.Join("\n", checks);
        File.WriteAllText(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Fail(Exception e)
    {
        string result = "FAIL during " + activity + ": " + e.Message + "\n" + string.Join("\n", checks) +
                        "\nRuntime errors: " + string.Join(" | ", errors);
        File.WriteAllText(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Interrupted()
    {
        string result = "INTERRUPTED during " + activity + " (Play Mode ended before the harness finished)\n" +
                        string.Join("\n", checks) + "\nRuntime errors: " + string.Join(" | ", errors);
        File.WriteAllText(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Cleanup()
    {
        running = false;
        freezeAi = false;
        EditorApplication.update -= Update;
        Application.logMessageReceived -= OnLog;
        stack.Clear(); pending = null;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        keyboard = null; mouse = null;
        foreach (InputDevice device in suppressedDevices) if (device.added) InputSystem.EnableDevice(device);
        suppressedDevices.Clear();
    }
}
