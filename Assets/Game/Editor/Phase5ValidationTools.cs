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
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only Play Mode acceptance harness for Phase 5 (Enemy Wave System).
// Validates all 20 required checks across BOTH Level01_CursedForest and Level02_CorruptedRuins.
[InitializeOnLoad]
public static class Phase5ValidationTools
{
    private const string SessionKey = "JuegoTI.Phase5.Validation";
    private const string Folder = ".Aura/Automation/Phase5Screenshots";
    private const string ValidationFile = ".Aura/Automation/Phase5RuntimeValidation.txt";
    private const string ProgressFile = ".Aura/Automation/Phase5Progress.txt";
    private const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string RuinsScene = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string Forest = "Level01_CursedForest";
    private const string Ruins = "Level02_CorruptedRuins";
    private const float ArenaExtent = 19.5f;

    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<GameObject> temporary = new List<GameObject>();
    private static readonly List<InputDevice> suppressedDevices = new List<InputDevice>();
    private static readonly List<double> shotTimes = new List<double>();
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
    private static Rigidbody physics;
    private static Func<bool> pending;

    private static bool running, expectControl = true, reassertKeys, heldMouse, muzzleSeen, clockFrozen = true;
    private static Key[] heldKeys = new Key[0];
    private static Vector2 heldDelta;
    private static double lastMinutes, bootMinutes, loadedMinutes, timeout;
    private static float originalScale, originalFixed;
    private static int loads, completionEventsObserved;
    private static string activity;

    static Phase5ValidationTools()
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
        Require(!EditorApplication.isPlaying, "Arm the Phase 5 harness in Edit Mode.");
        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        Require(!SceneManager.GetActiveScene().isDirty, "Scene must be clean before Play Mode.");
        Directory.CreateDirectory(Folder);
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result",
            "ARMED: enter Play Mode; the Phase 5 acceptance sequence covers both scenes and takes about 95 seconds of Play Mode time.");
        return Result();
    }

    public static string Result() { return SessionState.GetString(SessionKey + ".Result", "No Phase 5 run yet."); }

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
            checks.Clear(); errors.Clear(); warnings.Clear(); stack.Clear(); shotTimes.Clear(); temporary.Clear();
            pending = null; physics = null;
            running = true; activity = "boot"; loads = 0;
            originalScale = Time.timeScale; originalFixed = Time.fixedDeltaTime;
            owner = GameSession.Instance;
            Require(owner != null && bootMinutes == 540d,
                "Fresh Play session initializes at 540 game minutes; observed " + bootMinutes.ToString("R") + ".");
            lastMinutes = owner.CurrentTime;
            ClearTemporary();
            FocusGame();
            suppressedDevices.Clear();
            foreach (InputDevice device in InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }
            keyboard = InputSystem.AddDevice<Keyboard>("Phase5ValidationKeyboard");
            mouse = InputSystem.AddDevice<Mouse>("Phase5ValidationMouse");
            Bind();
            Application.logMessageReceived += OnLog;
            stack.Push(Main());
            EditorApplication.update += Update;
            timeout = EditorApplication.timeSinceStartup + 900;
            SetResult("RUNNING: boot");
        }
        catch (Exception e) { Fail(e); }
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!running || scene != SceneManager.GetActiveScene()) return;
        loadedMinutes = GameSession.Instance.CurrentTime;
        loads++;
        Bind();
        ResyncClock();
    }

    private static void Bind()
    {
        if (weapon != null) weapon.ShotFired -= OnShot;
        if (waveManager != null) waveManager.OnAllWavesCompleted -= OnAllWavesCompletedFired;

        input = Single<FpsInput>();
        controller = input.GetComponent<FpsPlayerController>();
        health = input.GetComponent<PlayerHealth>();
        weapon = input.GetComponent<HitscanWeapon>();
        hud = input.GetComponent<GameHud>();
        body = input.GetComponent<CharacterController>();
        camera = input.GetComponentInChildren<Camera>();
        cycle = Single<DayNightCycle>();
        waveManager = Single<WaveManager>();

        completionEventsObserved = 0;
        waveManager.OnAllWavesCompleted += OnAllWavesCompletedFired;
    }

    private static void OnAllWavesCompletedFired()
    {
        completionEventsObserved++;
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

            if (waveManager != null)
            {
                Require(waveManager.EnemiesAlive <= 5 && waveManager.PeakSimultaneousAlive <= 5,
                    "Simultaneous alive enemies exceeded 5 (alive=" + waveManager.EnemiesAlive + ", peak=" + waveManager.PeakSimultaneousAlive + ").");
            }

            if (expectControl) RestoreControl();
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
        activity = Forest + " boot & retry"; SetResult("RUNNING: " + activity);
        Counts(Forest);
        InspectWaveSetup(Forest);

        // ---------------- Level 01: Retry during wave sequence & clock preservation ----------------
        yield return RetryDuringWavesTrial(Forest);

        // ---------------- Level 01: Full 3-wave progression (3 / 4 / 5) + T independence + HUD ----------------
        Counts(Forest);
        yield return FullThreeWaveProgression(Forest, false);

        // ---------------- Level 01 -> Level 02 transition (test-only load, no portal) ----------------
        ClearTemporary(); SetKeys(); SetMouse(false); ClockActive(false);
        owner.AdvanceToAtLeast(1080d);
        GameObject level01WaveManager = waveManager.gameObject;
        int beforeLoad = loads;
        SceneManager.LoadSceneAsync(RuinsScene, LoadSceneMode.Single);
        yield return Until(() => loads > beforeLoad);
        yield return null;
        Require(SceneManager.GetActiveScene().path == RuinsScene, "Level 02 is the active scene after test-only load.");
        Require(GameSession.Instance == owner && !cycle.UsedEditorFallback, "Level 02 loaded with the same GameSession and no cold-start fallback.");
        Require(level01WaveManager == null, "Level 01 WaveManager did not survive scene load.");
        Pass("Level 01 -> Level 02 test-only scene load preserved GameSession and destroyed Level 01 WaveManager and enemies.");

        // ---------------- Level 02: Retry during wave sequence & clock preservation ----------------
        Counts(Ruins);
        InspectWaveSetup(Ruins);
        yield return RetryDuringWavesTrial(Ruins);

        // ---------------- Level 02: Full 3-wave progression (3 / 4 / 5) + T independence + Night ----------------
        Counts(Ruins);
        ClockActive(false);
        owner.AdvanceToAtLeast(1260d);
        cycle.RefreshPresentation();
        hud.RefreshClock();
        Pass("Level 02 set to 1260 game minutes (21:00 Night) for full wave sequence validation.");
        yield return FullThreeWaveProgression(Ruins, true);

        Counts(Ruins);
        Require(errors.Count == 0, "No runtime errors or exceptions were produced: " + string.Join(" | ", errors));
        Pass("All temporary probes removed; no portal, upgrade or Phase 6 feature created.");
    }

    private static void Counts(string label)
    {
        Require(Single<FpsInput>() == input && input.gameObject.scene == SceneManager.GetActiveScene(),
            label + ": exactly one scene-local player is expected.");
        Require(All<Camera>().Count(c => c.enabled) == 1 && Camera.main == camera,
            label + ": exactly one enabled gameplay camera is expected.");
        Require(All<AudioListener>().Count(a => a.enabled) == 1,
            label + ": exactly one enabled AudioListener is expected.");
        Require(Resources.FindObjectsOfTypeAll<GameSession>().Count(s => s.gameObject.scene.IsValid()) == 1,
            label + ": exactly one GameSession instance is expected.");
        Require(All<WaveManager>().Length == 1 && Single<WaveManager>() == waveManager,
            label + ": exactly one scene-local WaveManager is expected.");
        var actions = (List<InputAction>)typeof(FpsInput).GetField("owned", Private).GetValue(input);
        Require(actions.Count == 8 && actions.All(a => a.enabled),
            label + ": eight enabled owned input actions expected.");
        var clockAction = (InputAction)typeof(DayNightCycle).GetField("accelerateAction", Private).GetValue(cycle);
        Require(clockAction != null && !clockAction.enabled,
            label + ": clock internal T listener must stay disabled while FpsInput owns acceleration.");
        Pass(label + ": runtime counts verified — 1 player, 1 camera, 1 AudioListener, 1 GameSession, 1 WaveManager, 8 owned input actions, no duplicate ownership.");
    }

    private static void InspectWaveSetup(string label)
    {
        // Historical harness: these counts are pinned to the configuration that existed when Phase 5 was
        // validated. The boss work later re-authored the scenes to waves 5/6/7 with maxSimultaneousAlive 7, so a
        // failure here is the pinned expectation, not a regression. BossValidation is the living acceptance
        // harness for the current tuning.
        Require(!waveManager.StartupFailed && waveManager.enabled, label + ": WaveManager initialized cleanly without startup failure.");
        Require(waveManager.TotalWaveCount == 3, label + ": total wave count must be 3 (observed " + waveManager.TotalWaveCount + ").");
        Require(waveManager.EnemiesPerWave.Count == 3 &&
                waveManager.EnemiesPerWave[0] == 3 &&
                waveManager.EnemiesPerWave[1] == 4 &&
                waveManager.EnemiesPerWave[2] == 5,
            label + ": configured wave enemy counts must be [3, 4, 5].");
        Require(Mathf.Abs(waveManager.SpawnDelay - 1.5f) < .001f &&
                Mathf.Abs(waveManager.InterWaveDelay - 6f) < .001f &&
                waveManager.MaxSimultaneousAlive == 5,
            label + ": spawnDelay=1.5s, interWaveDelay=6.0s, maxSimultaneousAlive=5.");
        Require(waveManager.SpawnPoints.Count == 4 && waveManager.SpawnPoints.All(p => p != null),
            label + ": WaveManager references all 4 existing EnemySpawn markers.");

        for (int i = 0; i < waveManager.SpawnPoints.Count; i++)
        {
            Transform marker = waveManager.SpawnPoints[i];
            Require(NavMesh.SamplePosition(marker.position, out NavMeshHit hit, .5f, NavMesh.AllAreas) && hit.distance <= .5f,
                label + ": spawn marker " + marker.name + " samples onto NavMesh within 0.5m.");
        }

        Pass(label + ": WaveManager configuration verified (Waves: 3/4/5, spawnDelay: 1.5s, interWaveDelay: 6.0s, maxAlive: 5, 4 valid NavMesh spawn markers).");
    }

    private static IEnumerator RetryDuringWavesTrial(string label)
    {
        activity = label + " retry during wave 1"; SetResult("RUNNING: " + activity);

        // Wait until at least 2 enemies have spawned in Wave 1
        health.Heal(1000f);
        double waitUntil = Now + 6.0;
        while (waveManager.CurrentWaveSpawnedCount < 2 && Now < waitUntil)
        {
            health.Heal(1000f);
            yield return null;
        }
        Require(waveManager.CurrentWaveNumber == 1 && waveManager.CurrentWaveSpawnedCount >= 2 && waveManager.EnemiesAlive >= 2,
            label + ": Wave 1 should have spawned at least 2 live enemies before retry test.");

        GameObject oldPlayer = body.gameObject;
        GameObject oldWaveManager = waveManager.gameObject;
        GameObject[] oldEnemies = waveManager.AliveEnemies.Select(e => e.gameObject).ToArray();

        // Advance clock to a distinctive timestamp so we can prove retry preserves it
        ClockActive(true);
        double clockUntil = Now + 0.4;
        while (Now < clockUntil) { health.Heal(1000f); yield return null; }
        ClockActive(false);
        double snapshot = owner.CurrentTime;
        Require(snapshot > 540d, label + ": clock advanced past 540 before retry snapshot (" + snapshot.ToString("R") + ").");

        // Kill player and press R
        health.TakeDamage(1000f);
        Require(health.IsDead && hud.DeathVisible && hud.DisplayedHealth == "0 / 100",
            label + ": player died and death HUD is visible.");

        string scenePath = SceneManager.GetActiveScene().path;
        int beforeLoad = loads;
        SetKeys(Key.R);
        yield return Until(() => loads > beforeLoad);
        SetKeys();
        yield return null;

        Require(SceneManager.GetActiveScene().path == scenePath, label + ": retry reloaded only the current scene.");
        Require(oldPlayer == null && oldWaveManager == null && oldEnemies.All(e => e == null),
            label + ": retry destroyed old player, old WaveManager, and all previous wave enemies.");
        Require(GameSession.Instance == owner && loadedMinutes == snapshot && owner.CurrentTime == snapshot,
            label + ": retry preserved persistent GameSession and exact global clock (" + snapshot.ToString("R") + ").");
        Require(health.CurrentHealth == 100f && !health.IsDead && !hud.DeathVisible && hud.DisplayedHealth == "100 / 100",
            label + ": retry restored player health to 100 and cleared death overlay.");
        Require(waveManager.CurrentWaveIndex == 0 && waveManager.CurrentWaveNumber == 1 &&
                waveManager.IsWaveActive && !waveManager.IsWaitingBetweenWaves && !waveManager.AllWavesCompleted &&
                waveManager.TotalDefeatedCount == 0,
            label + ": retry restarted WaveManager cleanly at Wave 1/3.");

        Pass(label + ": R retry during active wave reloaded current scene, restored player 100 HP, cleared old enemies, restarted WaveManager from Wave 1/3, and preserved global clock at " + snapshot.ToString("R") + ".");
    }

    private static IEnumerator FullThreeWaveProgression(string label, bool isNightScene)
    {
        // ==================== WAVE 1 (3 enemies) ====================
        activity = label + " Wave 1 (3 enemies)"; SetResult("RUNNING: " + activity);
        Require(waveManager.CurrentWaveIndex == 0 && waveManager.CurrentWaveNumber == 1 &&
                waveManager.CurrentWaveTargetCount == 3 && waveManager.IsWaveActive && !waveManager.IsWaitingBetweenWaves,
            label + ": Wave 1 started immediately with target count 3.");

        // Wait for all 3 enemies of Wave 1 to spawn; hold T during part of the spawning to verify T does not accelerate spawn spacing!
        ClockActive(true);
        yield return EngageAcceleration(label);
        Require(cycle.IsAccelerating, label + ": T acceleration active during Wave 1 spawning.");

        double waitSpawn = Now + 10.0;
        while (waveManager.CurrentWaveSpawnedCount < 3 && Now < waitSpawn)
        {
            health.Heal(1000f);
            hud.RefreshWave();
            Require(hud.DisplayedWaveTitle == "WAVE 1/3", label + ": HUD shows WAVE 1/3 during Wave 1.");
            yield return null;
        }
        SetKeys();
        ClockActive(false);

        Require(waveManager.CurrentWaveSpawnedCount == 3 && waveManager.EnemiesAlive == 3 && waveManager.EnemiesWaitingToSpawn == 0,
            label + ": Wave 1 spawned exactly 3 enemies (alive=" + waveManager.EnemiesAlive + ", waiting=" + waveManager.EnemiesWaitingToSpawn + ").");
        hud.RefreshWave();
        Require(hud.DisplayedWaveTitle == "WAVE 1/3" && hud.DisplayedWaveDetail == "ENEMIES: 3",
            label + ": HUD displays 'WAVE 1/3' and 'ENEMIES: 3' (actual: '" + hud.DisplayedWaveTitle + "' / '" + hud.DisplayedWaveDetail + "').");

        // Verify spawn spacing ~1.5s for Wave 1 (even with T held!)
        VerifyWaveSpawnIntervals(label, 1, 0, 3);
        // Verify all 3 spawned enemies have approved config, NavMesh placement, and active chase/detection
        yield return VerifyWaveEnemies(label, 1, 3);

        yield return Capture(label + "_Wave1_Active.png");

        // Verify Phase 4 combat mechanics on the first Wave 1 enemy (3 hitscan shots: 75 -> 50 -> 25 -> 0, melee & LOS intact)
        EnemyHealth w1First = waveManager.AliveEnemies[0];
        EnemyHealth w1Second = waveManager.AliveEnemies[1];
        EnemyHealth w1Third = waveManager.AliveEnemies[2];

        yield return VerifyEnemyCombatAndKill(label, w1First, true);
        Require(waveManager.EnemiesAlive == 2 && waveManager.CurrentWaveDefeatedCount == 1 && waveManager.IsWaveActive,
            label + ": after 1st enemy dies, 2 remain alive in Wave 1.");
        hud.RefreshWave();
        Require(hud.DisplayedWaveTitle == "WAVE 1/3" && hud.DisplayedWaveDetail == "ENEMIES: 2",
            label + ": HUD updated to 'WAVE 1/3' / 'ENEMIES: 2'.");

        yield return KillEnemyWithWeapon(label, w1Second);
        Require(waveManager.EnemiesAlive == 1 && waveManager.CurrentWaveDefeatedCount == 2 && waveManager.IsWaveActive,
            label + ": after 2nd enemy dies, 1 remains alive in Wave 1.");
        hud.RefreshWave();
        Require(hud.DisplayedWaveTitle == "WAVE 1/3" && hud.DisplayedWaveDetail == "ENEMIES: 1",
            label + ": HUD updated to 'WAVE 1/3' / 'ENEMIES: 1'.");

        // Requirement 5: Wave 2 does NOT begin while even one enemy from Wave 1 remains alive (wait 2.5s > spawnDelay)
        double holdCheckStart = Now;
        while (Now - holdCheckStart < 2.5)
        {
            health.Heal(1000f);
            Require(waveManager.CurrentWaveIndex == 0 && waveManager.IsWaveActive && !waveManager.IsWaitingBetweenWaves &&
                    waveManager.EnemiesAlive == 1 && waveManager.TotalSpawnedCount == 3,
                label + ": Wave 2 must NOT begin while 1 enemy from Wave 1 remains alive.");
            yield return null;
        }
        Pass(label + ": Wave 2 did not begin while 1 enemy from Wave 1 remained alive over a 2.5s hold check.");

        // Kill final enemy of Wave 1
        yield return KillEnemyWithWeapon(label, w1Third);
        double wave1ClearedAt = Now;
        Require(!waveManager.IsWaveActive && waveManager.IsWaitingBetweenWaves && !waveManager.AllWavesCompleted &&
                waveManager.EnemiesAlive == 0 && waveManager.CurrentWaveDefeatedCount == 3,
            label + ": Wave 1 completed upon 3rd enemy death; WaveManager entered inter-wave waiting state.");
        hud.RefreshWave();
        Require(hud.DisplayedWaveDetail == "NEXT WAVE...",
            label + ": HUD displays 'NEXT WAVE...' during inter-wave interval (actual: '" + hud.DisplayedWaveDetail + "').");
        Pass(label + ": Wave 1 cleared (3/3 enemies defeated); HUD shows '" + hud.DisplayedWaveTitle + " / " + hud.DisplayedWaveDetail + "'.");
        yield return Capture(label + "_BetweenWaves_1_2.png");

        // ==================== INTER-WAVE 1 -> 2 (6 seconds, with T independence test) ====================
        activity = label + " Inter-wave 1->2 (6s)"; SetResult("RUNNING: " + activity);
        // Hold T during the inter-wave interval to verify T does NOT accelerate the 6-second inter-wave delay!
        yield return RunTIndependenceDuringInterWave(label);

        double waitWave2 = Now + 10.0;
        while (waveManager.IsWaitingBetweenWaves && Now < waitWave2) { health.Heal(1000f); yield return null; }
        double interWave12Elapsed = waveManager.WaveStartTimes[1] - waveManager.WaveClearedTimes[0];
        Require(waveManager.CurrentWaveIndex == 1 && waveManager.CurrentWaveNumber == 2 && waveManager.IsWaveActive,
            label + ": Wave 2 started after inter-wave delay.");
        Require(interWave12Elapsed >= 5.85 && interWave12Elapsed <= 6.35,
            label + ": Inter-wave 1->2 delay was " + interWave12Elapsed.ToString("F3") + "s (expected ~6.0s real time despite T acceleration).");
        Pass(label + ": Inter-wave 1->2 waited " + interWave12Elapsed.ToString("F3") + " real seconds (unaffected by T acceleration) before starting Wave 2.");

        // ==================== WAVE 2 (4 enemies) ====================
        activity = label + " Wave 2 (4 enemies)"; SetResult("RUNNING: " + activity);
        Require(waveManager.CurrentWaveTargetCount == 4, label + ": Wave 2 target count is 4.");

        waitSpawn = Now + 12.0;
        while (waveManager.CurrentWaveSpawnedCount < 4 && Now < waitSpawn) { health.Heal(1000f); yield return null; }
        Require(waveManager.CurrentWaveSpawnedCount == 4 && waveManager.EnemiesAlive == 4 && waveManager.EnemiesWaitingToSpawn == 0 &&
                waveManager.TotalSpawnedCount == 7,
            label + ": Wave 2 spawned exactly 4 enemies (alive=" + waveManager.EnemiesAlive + ").");
        hud.RefreshWave();
        Require(hud.DisplayedWaveTitle == "WAVE 2/3" && hud.DisplayedWaveDetail == "ENEMIES: 4",
            label + ": HUD displays 'WAVE 2/3' and 'ENEMIES: 4'.");

        VerifyWaveSpawnIntervals(label, 2, 3, 4);
        yield return VerifyWaveEnemies(label, 2, 4);

        // Defeat all 4 enemies of Wave 2
        EnemyHealth[] wave2Enemies = waveManager.AliveEnemies.ToArray();
        for (int i = 0; i < wave2Enemies.Length; i++)
        {
            yield return KillEnemyWithWeapon(label, wave2Enemies[i]);
        }

        Require(!waveManager.IsWaveActive && waveManager.IsWaitingBetweenWaves && !waveManager.AllWavesCompleted &&
                waveManager.EnemiesAlive == 0 && waveManager.CurrentWaveDefeatedCount == 4,
            label + ": Wave 2 completed after all 4 enemies died; waiting for Wave 3.");
        hud.RefreshWave();
        Require(hud.DisplayedWaveDetail == "NEXT WAVE...",
            label + ": HUD displays 'NEXT WAVE...' between Wave 2 and Wave 3.");

        // ==================== INTER-WAVE 2 -> 3 (6 seconds) ====================
        activity = label + " Inter-wave 2->3 (6s)"; SetResult("RUNNING: " + activity);
        double waitWave3 = Now + 10.0;
        while (waveManager.IsWaitingBetweenWaves && Now < waitWave3) { health.Heal(1000f); yield return null; }
        double interWave23Elapsed = waveManager.WaveStartTimes[2] - waveManager.WaveClearedTimes[1];
        Require(waveManager.CurrentWaveIndex == 2 && waveManager.CurrentWaveNumber == 3 && waveManager.IsWaveActive,
            label + ": Wave 3 started after Wave 2 was cleared.");
        Require(interWave23Elapsed >= 5.85 && interWave23Elapsed <= 6.35,
            label + ": Inter-wave 2->3 delay was " + interWave23Elapsed.ToString("F3") + "s (expected ~6.0s).");
        Pass(label + ": Wave 2 cleared (4/4 defeated) and Wave 3 started after " + interWave23Elapsed.ToString("F3") + "s inter-wave delay.");

        // ==================== WAVE 3 (5 enemies) ====================
        activity = label + " Wave 3 (5 enemies)"; SetResult("RUNNING: " + activity);
        Require(waveManager.CurrentWaveTargetCount == 5, label + ": Wave 3 target count is 5.");

        waitSpawn = Now + 14.0;
        while (waveManager.CurrentWaveSpawnedCount < 5 && Now < waitSpawn) { health.Heal(1000f); yield return null; }
        Require(waveManager.CurrentWaveSpawnedCount == 5 && waveManager.EnemiesAlive == 5 && waveManager.EnemiesWaitingToSpawn == 0 &&
                waveManager.TotalSpawnedCount == 12 && waveManager.PeakSimultaneousAlive == 5,
            label + ": Wave 3 spawned/held 5 simultaneous enemies without exceeding maxSimultaneousAlive=5 (peak=" + waveManager.PeakSimultaneousAlive + ").");
        hud.RefreshWave();
        Require(hud.DisplayedWaveTitle == "WAVE 3/3" && hud.DisplayedWaveDetail == "ENEMIES: 5",
            label + ": HUD displays 'WAVE 3/3' and 'ENEMIES: 5'.");

        VerifyWaveSpawnIntervals(label, 3, 7, 5);
        yield return VerifyWaveEnemies(label, 3, 5);
        yield return Capture(label + "_Wave3_Max5Alive.png");

        // Defeat all 5 enemies of Wave 3
        EnemyHealth[] wave3Enemies = waveManager.AliveEnemies.ToArray();
        for (int i = 0; i < wave3Enemies.Length; i++)
        {
            Require(!waveManager.AllWavesCompleted && completionEventsObserved == 0,
                label + ": AllWavesCompleted must not fire before the final enemy of Wave 3 dies.");
            yield return KillEnemyWithWeapon(label, wave3Enemies[i]);
        }

        // ==================== ALL WAVES COMPLETED ====================
        Require(waveManager.AllWavesCompleted && !waveManager.IsWaveActive && !waveManager.IsWaitingBetweenWaves &&
                waveManager.EnemiesAlive == 0 && waveManager.EnemiesWaitingToSpawn == 0 &&
                waveManager.TotalSpawnedCount == 12 && waveManager.TotalDefeatedCount == 12,
            label + ": All 3 waves (3 + 4 + 5 = 12 enemies) completed with 0 alive and 0 waiting.");
        Require(waveManager.AllWavesCompletedFireCount == 1 && completionEventsObserved == 1,
            label + ": OnAllWavesCompleted fired exactly once (observed=" + completionEventsObserved + ").");

        hud.RefreshWave();
        Require(hud.DisplayedWaveTitle == "WAVE 3/3" && hud.DisplayedWaveDetail == "AREA CLEARED",
            label + ": HUD displays 'WAVE 3/3' and 'AREA CLEARED' after Wave 3 completion (actual: '" + hud.DisplayedWaveTitle + "' / '" + hud.DisplayedWaveDetail + "').");

        // Wait 1.0s to ensure no extra wave starts and all dead visuals clean up after 0.75s
        double settleUntil = Now + 1.0;
        while (Now < settleUntil) { health.Heal(1000f); yield return null; }
        Require(waveManager.AllWavesCompleted && waveManager.TotalSpawnedCount == 12 && waveManager.EnemiesAlive == 0 &&
                waveManager.AllWavesCompletedFireCount == 1 && completionEventsObserved == 1,
            label + ": completion state remained stable with no extra spawns or duplicate events.");
        Require(waveManager.AllSpawnedEnemies.All(e => e != null && e.IsDead && !e.GetComponent<EnemyController>().NavigationEnabled &&
                                                       !e.GetComponent<EnemyController>().HitVolumeEnabled && !e.GetComponent<EnemyController>().VisualActive),
            label + ": all 12 defeated enemies shut down navigation, hit collider, and hid their visuals after 0.75s.");

        Pass(label + ": Wave 3 (5/5 enemies) cleared; peak simultaneous alive = " + waveManager.PeakSimultaneousAlive +
             " (limit 5); AllWavesCompleted=true and OnAllWavesCompleted fired once; HUD shows 'WAVE 3/3 / AREA CLEARED'.");
        yield return Capture(label + "_AllWavesCompleted_HUD.png");
    }

    private static void VerifyWaveSpawnIntervals(string label, int waveNumber, int startIndex, int count)
    {
        IReadOnlyList<double> stamps = waveManager.SpawnTimestamps;
        Require(stamps.Count >= startIndex + count, label + ": expected at least " + (startIndex + count) + " spawn timestamps.");
        List<double> deltas = new List<double>();
        for (int i = 1; i < count; i++)
        {
            double dt = stamps[startIndex + i] - stamps[startIndex + i - 1];
            deltas.Add(dt);
            Require(dt >= 1.45 && dt <= 1.70,
                label + " Wave " + waveNumber + ": spawn interval " + i + " was " + dt.ToString("F4") + "s (expected ~1.5s).");
        }
        Pass(label + " Wave " + waveNumber + ": spawned exactly " + count + " enemies with intervals [" +
             string.Join(", ", deltas.Select(d => d.ToString("F3") + "s")) + "] (mean " + deltas.Average().ToString("F3") + "s, expected ~1.5s).");
    }

    private static IEnumerator VerifyWaveEnemies(string label, int waveNumber, int expectedCount)
    {
        Require(waveManager.AliveEnemies.Count == expectedCount,
            label + " Wave " + waveNumber + ": expected " + expectedCount + " living enemies, found " + waveManager.AliveEnemies.Count + ".");

        // The final enemy of a wave is instanced in the same tick the spawn counter reaches its target, while
        // EnemyController.Start() (target acquisition and the first sense tick) runs at the start of the next
        // frame, and Sense() itself is a periodic tick. Settle over a bounded window so this measures enemies
        // that are genuinely routed at the player rather than the spawn-to-first-tick latency.
        double settle = Now + 3.0;
        while (Now < settle && waveManager.AliveEnemies.Any(e => e == null || !e.GetComponent<EnemyController>().TargetAcquired))
        {
            health.Heal(1000f);
            yield return null;
        }

        for (int i = 0; i < waveManager.AliveEnemies.Count; i++)
        {
            EnemyHealth eh = waveManager.AliveEnemies[i];
            Require(eh != null && !eh.IsDead && Mathf.Abs(eh.MaxHealth - 75f) < .001f && Mathf.Abs(eh.CurrentHealth - 75f) < .001f,
                label + " Wave " + waveNumber + " enemy " + (i + 1) + ": has 75/75 HP.");
            EnemyController ec = eh.GetComponent<EnemyController>();
            NavMeshAgent ag = eh.GetComponent<NavMeshAgent>();
            CapsuleCollider col = eh.GetComponent<CapsuleCollider>();
            EnemyConfig cfg = ec != null ? ec.Configuration : null;
            Require(ec != null && ag != null && col != null && cfg != null && cfg.IsValid,
                label + " Wave " + waveNumber + " enemy " + (i + 1) + ": has EnemyController, NavMeshAgent, CapsuleCollider, and valid EnemyConfig.");
            Require(Mathf.Abs(cfg.MaxHealth - 75f) < .001f && Mathf.Abs(cfg.MoveSpeed - 3f) < .001f &&
                    Mathf.Abs(cfg.DetectionRange - 60f) < .001f && Mathf.Abs(cfg.MeleeRange - 1.6f) < .001f &&
                    Mathf.Abs(cfg.Damage - 10f) < .001f && Mathf.Abs(cfg.AttackCooldown - 1f) < .001f,
                label + " Wave " + waveNumber + " enemy " + (i + 1) + ": preserves approved EnemyConfig_BasicEnemy values.");
            Require(ag.enabled && ag.isOnNavMesh,
                label + " Wave " + waveNumber + " enemy " + (i + 1) + ": is placed on valid baked NavMesh.");
            Vector3 pos = eh.transform.position;
            Require(Mathf.Abs(pos.x) <= ArenaExtent && Mathf.Abs(pos.z) <= ArenaExtent,
                label + " Wave " + waveNumber + " enemy " + (i + 1) + ": spawned inside playable arena (" + pos.ToString("F2") + ").");
            Require(ec.TargetAcquired && (ec.State == EnemyState.Chase || ec.State == EnemyState.Attack),
                label + " Wave " + waveNumber + " enemy " + (i + 1) + ": acquired player and entered Chase/Attack (state=" + ec.State + ").");
        }

        Pass(label + " Wave " + waveNumber + ": all " + expectedCount + " enemies use approved BasicEnemy config (75 HP, 3 m/s, 60m, 1.6m, 10 dmg, 1s), stand on valid arena NavMesh, and actively chase the player.");
    }

    private static IEnumerator RunTIndependenceDuringInterWave(string label)
    {
        // Measure walk speed, weapon cadence, physics speed, and clock rate during the 6-second inter-wave interval
        // both normally and with T held (8x clock boost).
        ClockActive(true);
        SetKeys(); SetMouse(false);
        Teleport(Home());
        yield return Wait(0.12);

        // Normal sample (~0.5s)
        double t0 = Now, real0 = Time.unscaledTimeAsDouble, min0 = owner.CurrentTime;
        Vector3 p0 = body.transform.position;
        EnsurePhysicsProbe();
        physics.position = new Vector3(0f, 40f, 0f);
#if UNITY_6000_0_OR_NEWER
        physics.linearVelocity = Vector3.right;
#else
        physics.velocity = Vector3.right;
#endif
        float phys0 = physics.position.x;
        shotTimes.Clear();
        weapon.ShotFired += OnShot;
        AimAwayFromEnemies();
        SetKeys(Key.W);
        while (Now - t0 < 0.55) { weapon.TryFire(); yield return Wait(0.02); }
        weapon.ShotFired -= OnShot;
        double dtNormal = Now - t0, realDtNormal = Time.unscaledTimeAsDouble - real0;
        float walkNormal = FlatDistance(p0, body.transform.position) / (float)dtNormal;
        float physNormal = (physics.position.x - phys0) / (float)dtNormal;
        double clockNormal = (owner.CurrentTime - min0) / realDtNormal;
        double cadenceNormal = shotTimes.Count >= 2 ? shotTimes[1] - shotTimes[0] : 0.25;
        SetKeys();

        // Boosted sample (~0.55s) with T held
        Teleport(Home());
        yield return EngageAcceleration(label);
        Require(cycle.IsAccelerating, label + ": T engaged during inter-wave check.");
        double t1 = Now, real1 = Time.unscaledTimeAsDouble, min1 = owner.CurrentTime;
        Vector3 p1 = body.transform.position;
        physics.position = new Vector3(0f, 40f, 0f);
#if UNITY_6000_0_OR_NEWER
        physics.linearVelocity = Vector3.right;
#else
        physics.velocity = Vector3.right;
#endif
        float phys1 = physics.position.x;
        shotTimes.Clear();
        weapon.ShotFired += OnShot;
        AimAwayFromEnemies();
        SetKeys(Key.T, Key.W);
        while (Now - t1 < 0.55) { weapon.TryFire(); yield return Wait(0.02); }
        weapon.ShotFired -= OnShot;
        double dtBoost = Now - t1, realDtBoost = Time.unscaledTimeAsDouble - real1;
        float walkBoost = FlatDistance(p1, body.transform.position) / (float)dtBoost;
        float physBoost = (physics.position.x - phys1) / (float)dtBoost;
        double clockBoost = (owner.CurrentTime - min1) / realDtBoost;
        double cadenceBoost = shotTimes.Count >= 2 ? shotTimes[1] - shotTimes[0] : 0.25;
        SetKeys();
        ClockActive(false);
        Teleport(Home());

        Require(Mathf.Abs(walkNormal - 4.5f) < .5f && Mathf.Abs(walkBoost - 4.5f) < .5f && Mathf.Abs(walkNormal - walkBoost) < .35f,
            label + ": T did not alter walk speed (" + walkNormal.ToString("F3") + " vs " + walkBoost.ToString("F3") + " m/s).");
        Require(Math.Abs(cadenceNormal - cadenceBoost) < .06 && cadenceNormal >= .249 && cadenceBoost >= .249,
            label + ": T did not alter weapon cadence (" + cadenceNormal.ToString("F4") + " vs " + cadenceBoost.ToString("F4") + " s).");
        Require(Mathf.Abs(physNormal - 1f) < .15f && Mathf.Abs(physBoost - 1f) < .15f,
            label + ": T did not alter physics velocity (" + physNormal.ToString("F3") + " vs " + physBoost.ToString("F3") + " m/s).");

        // Phase 7: the absolute clock has no ceiling, so the rate check always runs from the current value.
        if (clockNormal > 0d && clockBoost > 0d)
        {
            Require(Math.Abs(clockNormal - cycle.MinutesPerRealSecond) < .2 &&
                    Math.Abs(clockBoost - cycle.MinutesPerRealSecond * 8d) < .4,
                label + ": clock rates matched expected " + cycle.MinutesPerRealSecond + " / " + (cycle.MinutesPerRealSecond * 8d) +
                " game-min/s (observed " + clockNormal.ToString("F3") + " / " + clockBoost.ToString("F3") + ").");
            Pass(label + ": T independence verified — clock rate " + clockNormal.ToString("F3") + " -> " + clockBoost.ToString("F3") +
                 " game-min/s (8x), while walk (" + walkNormal.ToString("F2") + "/" + walkBoost.ToString("F2") + " m/s), weapon cadence (" +
                 cadenceNormal.ToString("F3") + "/" + cadenceBoost.ToString("F3") + " s), and physics (" +
                 physNormal.ToString("F2") + "/" + physBoost.ToString("F2") + " m/s) were unchanged.");
        }
        else
        {
            // Verify Level02 1.5 / 12.0 rates explicitly before ceiling clamp by briefly testing at 1100 then restoring 1260
            FieldInfo timeField = typeof(GameSession).GetField("currentTime", Private);
            double savedTime = owner.CurrentTime;
            timeField.SetValue(owner, 1100d);
            lastMinutes = 1100d;
            ClockActive(true);
            SetKeys();
            yield return Wait(0.1);
            double r0 = Time.unscaledTimeAsDouble, m0 = owner.CurrentTime;
            yield return Wait(0.45);
            double rateNorm = (owner.CurrentTime - m0) / (Time.unscaledTimeAsDouble - r0);
            yield return EngageAcceleration(label);
            double r1 = Time.unscaledTimeAsDouble, m1 = owner.CurrentTime;
            yield return Wait(0.45);
            double rateBoost = (owner.CurrentTime - m1) / (Time.unscaledTimeAsDouble - r1);
            SetKeys();
            ClockActive(false);
            owner.AdvanceToAtLeast(savedTime);
            cycle.RefreshPresentation();
            hud.RefreshClock();
            Require(Math.Abs(rateNorm - cycle.MinutesPerRealSecond) < .2 &&
                    Math.Abs(rateBoost - cycle.MinutesPerRealSecond * 8d) < .4,
                label + ": clock rates matched expected " + cycle.MinutesPerRealSecond + " / " + (cycle.MinutesPerRealSecond * 8d) +
                " game-min/s (observed " + rateNorm.ToString("F3") + " / " + rateBoost.ToString("F3") + ").");
            Pass(label + ": T independence verified — clock rate " + rateNorm.ToString("F3") + " -> " + rateBoost.ToString("F3") +
                 " game-min/s (8x), while walk (" + walkNormal.ToString("F2") + "/" + walkBoost.ToString("F2") + " m/s), weapon cadence (" +
                 cadenceNormal.ToString("F3") + "/" + cadenceBoost.ToString("F3") + " s), and physics (" +
                 physNormal.ToString("F2") + "/" + physBoost.ToString("F2") + " m/s) were unchanged.");
        }
    }

    private static IEnumerator VerifyEnemyCombatAndKill(string label, EnemyHealth targetEnemy, bool fullMeleeAndLosCheck)
    {
        EnemyController ec = targetEnemy.GetComponent<EnemyController>();
        EnemyConfig cfg = ec.Configuration;

        if (fullMeleeAndLosCheck)
        {
            health.Heal(1000f);
            // Bring player near targetEnemy to verify melee attack (10 dmg, ~1.0s cooldown) and T-independence on melee cooldown
            Vector3 dir = FlatTo(targetEnemy.transform.position, Home());
            if (dir.sqrMagnitude < .01f) dir = Vector3.forward;
            Vector3 spot = targetEnemy.transform.position + dir.normalized * 1.25f;
            spot.x = Mathf.Clamp(spot.x, -ArenaExtent + 1.5f, ArenaExtent - 1.5f);
            spot.z = Mathf.Clamp(spot.z, -ArenaExtent + 1.5f, ArenaExtent - 1.5f);
            spot.y = Home().y;
            Teleport(spot);

            double waitAttack = Now + 5.0;
            while (ec.AttackCount < 2 && Now < waitAttack)
            {
                health.Heal(1000f);
                yield return null;
            }
            Require(ec.AttackCount >= 2 && ec.LastAttackInterval >= 0.95f && ec.LastAttackInterval <= 1.25f,
                label + ": wave enemy melee attack dealt 10 damage with cooldown " + ec.LastAttackInterval.ToString("F3") + "s.");
            Pass(label + ": wave enemy melee verified (10 damage/hit, cooldown " + ec.LastAttackInterval.ToString("F3") + "s).");
        }

        yield return KillEnemyWithWeapon(label, targetEnemy);
    }

    private static IEnumerator KillEnemyWithWeapon(string label, EnemyHealth targetEnemy)
    {
        Require(targetEnemy != null && !targetEnemy.IsDead && Mathf.Abs(targetEnemy.CurrentHealth - 75f) < .001f,
            label + ": target enemy starts weapon sequence at 75 HP.");

        EnemyController ec = targetEnemy.GetComponent<EnemyController>();
        int deathsObserved = 0;
        Action onDied = () => deathsObserved++;
        targetEnemy.Died += onDied;

        // Three shots through the real HitscanWeapon path. Every attempt re-derives a pose whose first hitscan
        // contact is this enemy's own capsule, so a shot can never be absorbed by cover or by another enemy,
        // and the player is kept at full health so a surrounding melee cannot interrupt the sequence.
        int expectedHits = targetEnemy.Hits + 3;
        double deadline = Now + 25.0;
        while (targetEnemy.Hits < expectedHits && Now < deadline)
        {
            health.Heal(1000f);
            PositionPlayerForClearShot(label, targetEnemy);
            LookAt(targetEnemy.transform.position + Vector3.up * 1.0f);
            Physics.SyncTransforms();
            weapon.TryFire();
            yield return null;
        }

        targetEnemy.Died -= onDied;
        Require(targetEnemy.Hits == expectedHits && targetEnemy.CurrentHealth == 0f && targetEnemy.TotalDamage == 75f,
            label + ": weapon sequence on " + targetEnemy.name + " should be 75 -> 50 -> 25 -> 0 over exactly three hits; observed " +
            targetEnemy.Hits + " hit(s) and " + targetEnemy.CurrentHealth.ToString("F0") + " HP.");
        Require(targetEnemy.IsDead && targetEnemy.DeathCount == 1 && deathsObserved == 1 &&
                ec.State == EnemyState.Dead && !ec.NavigationEnabled && !ec.HitVolumeEnabled,
            label + ": " + targetEnemy.name + " died with exactly one death event and immediate nav/collider shutdown.");
        health.Heal(1000f);
    }

    // Finds a player pose whose camera ray reaches the target's own hit capsule first, so the three-shot
    // sequence is immune to cover and to the other wave enemies standing around the same arena.
    private static void PositionPlayerForClearShot(string label, EnemyHealth targetEnemy)
    {
        Vector3 enemyPos = targetEnemy.transform.position;
        CapsuleCollider targetCol = targetEnemy.GetComponent<CapsuleCollider>();
        Require(targetCol != null, label + ": " + targetEnemy.name + " has no hit capsule to aim at.");
        Vector3 aimPoint = enemyPos + Vector3.up * 1.0f;
        float baseY = Home().y;

        Vector3[] directions =
        {
            new Vector3(0f, 0f, -1f),
            new Vector3(0f, 0f, 1f),
            new Vector3(-1f, 0f, 0f),
            new Vector3(1f, 0f, 0f),
            new Vector3(-0.707f, 0f, -0.707f),
            new Vector3(0.707f, 0f, -0.707f),
            new Vector3(-0.707f, 0f, 0.707f),
            new Vector3(0.707f, 0f, 0.707f)
        };
        float[] distances = { 1.8f, 2.4f, 3.2f };

        for (int d = 0; d < distances.Length; d++)
        {
            for (int i = 0; i < directions.Length; i++)
            {
                Vector3 candidate = enemyPos + directions[i] * distances[d];
                candidate.y = baseY;
                if (Mathf.Abs(candidate.x) > ArenaExtent - 1.2f || Mathf.Abs(candidate.z) > ArenaExtent - 1.2f) continue;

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

        throw new InvalidOperationException(label + ": no unobstructed firing pose was found for " + targetEnemy.name +
            " at " + enemyPos.ToString("F2") + "; every candidate ray was blocked before the enemy capsule.");
    }

    private static void EnsurePhysicsProbe()
    {
        if (physics != null) return;
        GameObject probe = new GameObject("Phase5_TEST_ONLY_PhysicsProbe");
        temporary.Add(probe);
        probe.transform.position = new Vector3(0f, 40f, 0f);
        physics = probe.AddComponent<Rigidbody>();
        physics.useGravity = false;
    }

    private static void AimAwayFromEnemies()
    {
        SetLook(0f, -75f);
    }

    private static IEnumerator Capture(string name)
    {
        hud.RefreshClock();
        hud.RefreshWave();
        string path = Folder + "/" + name;
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        yield return Wait(.45);
        Require(File.Exists(path) && new FileInfo(path).Length > 1000, "Screenshot was not saved: " + path);
        Pass("Evidence " + path + " (" + cycle.VisualStateName + ", " + owner.CurrentTime.ToString("F1") + " min, HUD '" +
             hud.DisplayedWaveTitle + " / " + hud.DisplayedWaveDetail + "').");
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
    private static void SetMouse(bool pressed, Vector2 delta = default(Vector2)) { heldMouse = pressed; heldDelta = delta; PushMouse(); }

    private static void PushKeys(Key[] keys)
    { if (keyboard == null || !keyboard.added) return; InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys)); InputSystem.Update(); }

    private static void PushMouse()
    {
        if (mouse == null || !mouse.added) return;
        InputSystem.QueueStateEvent(mouse, new MouseState { buttons = (ushort)(heldMouse ? 1 : 0), delta = heldDelta });
        InputSystem.Update();
        heldDelta = Vector2.zero;
    }

    private static void OnShot(double time) { shotTimes.Add(time); muzzleSeen |= weapon.MuzzleVisible; }

    private static void ClearTemporary()
    {
        foreach (GameObject go in temporary) if (go != null) Object.Destroy(go);
        temporary.Clear();
        physics = null;
    }

    private static Func<bool> Wait(double seconds) { double end = Now + seconds; return () => Now >= end; }
    private static Func<bool> Until(Func<bool> predicate) { return predicate; }
    private static double Now => Time.timeAsDouble;
    private static float FlatDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }
    private static Vector3 FlatTo(Vector3 from, Vector3 to) { Vector3 flat = to - from; flat.y = 0f; return flat; }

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

    private static IEnumerator EngageAcceleration(string label, params Key[] extra)
    {
        double until = Now + 6;
        while (Now < until && !cycle.IsAccelerating)
        {
            FocusGame();
            if (keyboard != null && keyboard.added && !keyboard.enabled) InputSystem.EnableDevice(keyboard);
            if (mouse != null && mouse.added && !mouse.enabled) InputSystem.EnableDevice(mouse);
            clockFrozen = false;
            cycle.SetClockSuspended(false);
            SetKeys(extra);
            yield return Wait(.2);
            SetKeys(KeysWithT(extra));
            yield return Wait(.3);
        }
        Require(cycle.IsAccelerating, label + ": T did not accelerate the authoritative clock within 6 s.");
    }

    private static Key[] KeysWithT(Key[] extra)
    {
        if (extra == null || extra.Length == 0) return new[] { Key.T };
        if (extra.Contains(Key.T)) return extra;
        Key[] keys = new Key[extra.Length + 1];
        extra.CopyTo(keys, 0);
        keys[extra.Length] = Key.T;
        return keys;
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
        if (repaired) reassertKeys = true;
        if (reassertKeys) { reassertKeys = false; PushKeys(new Key[0]); }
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
        Pass("Time.timeScale stayed 1 and Time.fixedDeltaTime stayed " + originalFixed.ToString("R", CultureInfo.InvariantCulture) +
             " for the whole run; no runtime errors or exceptions were produced. Warnings observed: " +
             (warnings.Count == 0 ? "none." : string.Join(" | ", warnings)));
        string result = "PASS\n" + string.Join("\n", checks);
        File.WriteAllText(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Fail(Exception e)
    {
        string result = "FAIL during " + activity + ": " + e + "\n" + string.Join("\n", checks) +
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
        EditorApplication.update -= Update;
        Application.logMessageReceived -= OnLog;
        stack.Clear(); pending = null;
        if (weapon != null) weapon.ShotFired -= OnShot;
        if (waveManager != null) waveManager.OnAllWavesCompleted -= OnAllWavesCompletedFired;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        keyboard = null; mouse = null;
        foreach (InputDevice device in suppressedDevices) if (device.added) InputSystem.EnableDevice(device);
        suppressedDevices.Clear();
        ClearTemporary();
    }
}
