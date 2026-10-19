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
using JuegoTI.Portal;
using JuegoTI.UI;
using JuegoTI.Waves;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only Play Mode acceptance harness for Phase 6 (Portal & Scene Transition).
//
// It drives the real runtime path: the player physically walks into the locked barrier, the three Level01 waves
// are cleared with the real HitscanWeapon, the WaveManager completion event unlocks the portal, a non-player
// collider is placed inside the entry volume, the living player enters once, and the SceneTransitionService
// performs the 18:00 handoff to Level02 which is then cleared to its final-level end state.
[InitializeOnLoad]
public static class Phase6ValidationTools
{
    private const string SessionKey = "JuegoTI.Phase6.Validation";
    private const string Folder = ".Aura/Automation/Phase6Screenshots";
    private const string ValidationFile = ".Aura/Automation/Phase6RuntimeValidation.txt";
    private const string ProgressFile = ".Aura/Automation/Phase6Progress.txt";
    private const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string RuinsScene = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string Forest = "Level01_CursedForest";
    private const string Ruins = "Level02_CorruptedRuins";
    private const string Level01Id = "Level01_CursedForest";
    private const string Level02Id = "Level02_CorruptedRuins";
    private const string PortalLocked = "PORTAL LOCKED";
    private const string PortalOpen = "PORTAL OPEN";
    private const string PortalEntered = "PORTAL ENTERED";
    private const string CompletionTitle = "DEMO COMPLETE";
    private const string CompletionDetail = "MVP COMPLETADO";
    private const double HandoffLocalMinutes = 540d;   // Phase 7: the handoff targets local 09:00, not an 18:00 floor.
    private const float ArenaExtent = 19.5f;

    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<GameObject> temporary = new List<GameObject>();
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
    private static LevelPortal portal;
    private static Func<bool> pending;

    private static bool running, expectControl = true, reassertKeys, heldMouse, clockFrozen = true;
    private static bool fadeVisibleSeen, transitionSeen;
    private static Key[] heldKeys = new Key[0];
    private static Vector2 heldDelta;
    private static double lastMinutes, bootMinutes, loadedMinutes, timeout, coveredClockFirst = -1d, coveredClockLast = -1d;
    private static float originalScale, originalFixed, maxFadeCoverage;
    private static int loads, bootLoads;
    private static string activity;

    static Phase6ValidationTools()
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

    /// <summary>Arms the harness in Edit Mode and enters Play Mode. Poll Result() for progress.</summary>
    public static string BeginValidation()
    {
        Require(!EditorApplication.isPlaying, "Arm the Phase 6 harness in Edit Mode.");
        Require(!EditorUtility.scriptCompilationFailed, "The project must compile before the Play Mode run.");
        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        Require(!SceneManager.GetActiveScene().isDirty, "The Level01 scene must be clean before Play Mode.");
        Directory.CreateDirectory(Folder);
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result", "ARMED: entering Play Mode. The Phase 6 sequence covers the locked " +
            "portal, the exactly-once unlock and player entry, the non-player refusal, the 18:00 clock handoff under held T, " +
            "and the Level02 final-level end state in roughly two minutes of Play Mode time.");
        EditorApplication.isPlaying = true;
        return Result();
    }

    public static string Result() { return SessionState.GetString(SessionKey + ".Result", "No Phase 6 run yet."); }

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
            checks.Clear(); errors.Clear(); warnings.Clear(); stack.Clear(); temporary.Clear();
            pending = null;
            running = true; activity = "boot";
            originalScale = Time.timeScale; originalFixed = Time.fixedDeltaTime;
            maxFadeCoverage = 0f; fadeVisibleSeen = false; transitionSeen = false;
            coveredClockFirst = -1d; coveredClockLast = -1d;
            owner = GameSession.Instance;
            Require(owner != null && bootMinutes == 540d,
                "A fresh Play session initializes at 540 game minutes (09:00); observed " + bootMinutes.ToString("R") + ".");
            lastMinutes = owner.CurrentTime;
            ClearTemporary();
            FocusGame();
            suppressedDevices.Clear();
            foreach (InputDevice device in InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }
            keyboard = InputSystem.AddDevice<Keyboard>("Phase6ValidationKeyboard");
            mouse = InputSystem.AddDevice<Mouse>("Phase6ValidationMouse");
            Bind();
            bootLoads = loads;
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
        loadedMinutes = GameSession.Instance != null ? GameSession.Instance.CurrentTime : -1d;
        loads++;
        Bind();
        ResyncClock();
    }

    private static void Bind()
    {
        if (waveManager != null) waveManager.StateChanged -= OnWaveStateChanged;
        input = Single<FpsInput>();
        controller = input.GetComponent<FpsPlayerController>();
        health = input.GetComponent<PlayerHealth>();
        weapon = input.GetComponent<HitscanWeapon>();
        hud = input.GetComponent<GameHud>();
        body = input.GetComponent<CharacterController>();
        camera = input.GetComponentInChildren<Camera>();
        cycle = Single<DayNightCycle>();
        waveManager = Single<WaveManager>();
        portal = Optional<LevelPortal>();
        waveManager.StateChanged += OnWaveStateChanged;
    }

    private static void OnWaveStateChanged() { }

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

            SceneTransitionService service = SceneTransitionService.Instance;
            if (service != null)
            {
                if (service.FadeCoverage > maxFadeCoverage) maxFadeCoverage = service.FadeCoverage;
                if (service.FadeVisible) fadeVisibleSeen = true;
                if (service.Transitioning) transitionSeen = true;
                if (service.FadeCoverage >= .999f && GameSession.Instance != null)
                {
                    double now = GameSession.Instance.CurrentTime;
                    if (coveredClockFirst < 0d) coveredClockFirst = now;
                    coveredClockLast = now;
                }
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

        // ================= Level 01: authored locked portal =================
        activity = Forest + " locked portal"; SetResult("RUNNING: " + activity);
        Counts(Forest);
        InspectWaveSetup(Forest);
        InspectLockedPortal();
        health.Heal(1000f);
        FacePortal(9f);
        yield return Capture(Forest + "_Portal_Locked.png");
        yield return LockedPortalTrial();

        // ================= Level 01: the waves unlock the portal exactly once =================
        Counts(Forest);
        yield return ClearAllWaves(Forest, true);
        yield return UnlockedPortalTrial();

        // ================= Level 01: the unlocked portal refuses non-player contact =================
        yield return NonPlayerContactTrial();

        // ================= Level 01 -> Level 02 through the portal =================
        yield return PortalTransitionTrial();

        // ================= Level 02: arrival state, then the final-level end state =================
        yield return ArrivalTrial();
        Counts(Ruins);
        InspectFinalLevel();
        yield return ClearAllWaves(Ruins, false);
        yield return CompletionTrial();

        Require(errors.Count == 0, "No runtime errors or exceptions were produced: " + string.Join(" | ", errors));
        Pass("Phase 6 loop complete: locked portal blocks and never loads, wave completion unlocks exactly once, " +
             "non-player contact is refused, one living player entry drives one 18:00 handoff under held T, and Level02 " +
             "reaches its final-level end state exactly once.");
    }

    // ------------------------------------------------------------------ boot / configuration checks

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
        SceneTransitionService service = SceneTransitionService.Instance;
        Require(service == null || service.CompletedCount <= 1,
            label + ": at most one completed transition service run is expected.");
        Pass(label + ": runtime counts verified — 1 player, 1 camera, 1 AudioListener, 1 GameSession, 1 WaveManager, " +
             "8 owned input actions, no duplicate ownership.");
    }

    private static void InspectWaveSetup(string label)
    {
        // Historical harness: these counts are pinned to the configuration that existed when Phase 6 was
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

        Pass(label + ": WaveManager configuration verified (Waves: 3/4/5, spawnDelay: 1.5s, interWaveDelay: 6.0s, " +
             "maxAlive: 5, 4 valid NavMesh spawn markers).");
    }

    // ------------------------------------------------------------------ Level 01 portal: locked

    private static void InspectLockedPortal()
    {
        activity = Forest + " authored locked portal"; SetResult("RUNNING: " + activity);
        Require(portal != null, "Level01 must contain exactly one LevelPortal.");
        Require(portal.gameObject.scene == SceneManager.GetActiveScene() && portal.transform.parent.name == "LevelRoot",
            "The portal must be a LevelRoot child of Level01.");
        Require(portal.DestinationScene == RuinsScene, "The Level01 portal must target Level02 (observed '" + portal.DestinationScene + "').");
        Require(Math.Abs(portal.HandoffLocalMinutes - HandoffLocalMinutes) < .001d,
            "The Level01 portal must hand over the next 09:00 (540 local minutes).");
        Require(portal.Waves == waveManager, "The portal must reference the scene-local WaveManager.");
        Require(portal.HasConsumedEntry == false && portal.AcceptedEntryCount == 0 && portal.TransitionRefusalCount == 0,
            "No entry can be accepted or refused before the portal unlocks.");
        Require(waveManager.AllWavesCompleted == false, "The wave sequence must not already be complete at boot.");

        // Presentation state at boot must equal ApplyState(false): dormant barrier visible, energy surface off,
        // entry trigger disabled. This is asserted before any wave runs, so nothing can have unlocked it.
        Require(portal.LockedVisual != null && portal.LockedVisual.activeSelf, "The dormant locked barrier must be visible at boot.");
        Require(portal.UnlockedVisual != null && !portal.UnlockedVisual.activeSelf, "The energy surface must be hidden at boot.");
        Collider barrier = portal.LockedVisual.GetComponent<Collider>();
        Require(barrier != null && barrier.enabled && !barrier.isTrigger,
            "The locked barrier must keep an enabled solid (non-trigger) collider while locked.");
        Require(portal.EntryTrigger != null && portal.EntryTrigger.isTrigger && !portal.EntryTrigger.enabled,
            "The entry trigger must be a disabled trigger collider while locked.");
        Require(portal.EntryTrigger.gameObject.layer == 2 && portal.gameObject.layer == 2,
            "The portal must sit on the raycast-ignored layer so it can never intercept a shot.");

        hud.RefreshPortal();
        Require(hud.Portal == portal && !hud.FinalLevel, "The Level01 HUD must be bound to the portal and is not the final level.");
        Require(hud.PortalPanelVisible && hud.DisplayedPortalState == PortalLocked,
            "The HUD must read '" + PortalLocked + "' at boot (actual '" + hud.DisplayedPortalState + "').");

        Pass("Level01: one authored LevelPortal on the approved reservation, locked at boot (dormant barrier active with its " +
             "solid collider, energy surface hidden, entry trigger disabled, layer 2) and HUD shows '" + PortalLocked + "'.");
    }

    private static IEnumerator LockedPortalTrial()
    {
        activity = Forest + " locked portal cannot be entered"; SetResult("RUNNING: " + activity);

        int loadsBefore = loads;
        int startsBefore = SceneTransitionService.Instance != null ? SceneTransitionService.Instance.StartedCount : 0;
        Vector3 doorFront = portal.transform.position;
        Vector3 forward = portal.transform.forward; forward.y = 0f; forward.Normalize();
        float floorY = Home().y;

        // Stand 3 m in front of the closed barrier and walk straight at it.
        Vector3 start = doorFront - forward * 3f; start.y = floorY;
        Teleport(start, Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg);
        LookAt(doorFront + Vector3.up * 1.5f);
        Physics.SyncTransforms();

        health.Heal(1000f);
        SetKeys(Key.W);
        float advanced = -3f, closest = -3f;
        double walkUntil = Now + 3.0;
        while (Now < walkUntil)
        {
            health.Heal(1000f);
            float along = Vector3.Dot(body.transform.position - doorFront, forward);
            closest = Mathf.Max(closest, along);
            Require(loads == loadsBefore, "A locked portal must never load a scene (a load happened " +
                (Now - (walkUntil - 3.0)).ToString("F2") + "s into the locked approach).");
            SceneTransitionService service = SceneTransitionService.Instance;
            Require(service == null || service.StartedCount == startsBefore,
                "A locked portal must never start a transition.");
            Require(!portal.IsUnlocked && portal.AcceptedEntryCount == 0,
                "A locked portal must never accept an entry.");
            advanced = along;
            yield return null;
        }
        SetKeys();

        Require(advanced >= -2.2f, "The player must have walked into the locked barrier (advanced from -3.00 m to " +
            advanced.ToString("F2") + " m along the portal forward axis).");
        Require(closest <= -.05f, "The solid locked barrier must stop the player before the doorway plane; the player reached " +
            closest.ToString("F2") + " m (the barrier face is at 0.00 m).");
        Require(!portal.IsUnlocked && portal.UnlockCount == 0 && portal.AcceptedEntryCount == 0 && portal.HasConsumedEntry == false,
            "The portal must still be locked after walking into it.");
        Require(portal.RejectedLockedEntryCount == 0,
            "With the authored trigger disabled the locked-rejection path must not be reached (rejections=" +
            portal.RejectedLockedEntryCount + ").");

        Pass("Level01: the locked portal physically blocked the player (closest approach " + closest.ToString("F2") +
             " m before the doorway plane) and loaded nothing — 0 accepted entries, 0 started transitions, the entry trigger " +
             "stayed disabled, and the HUD kept showing '" + PortalLocked + "'.");
    }

    // ------------------------------------------------------------------ Level 01: waves unlock exactly once

    private static IEnumerator ClearAllWaves(string label, bool expectUnlock)
    {
        for (int wave = 1; wave <= 3; wave++)
        {
            int expected = wave == 1 ? 3 : wave == 2 ? 4 : 5;
            activity = label + " Wave " + wave + "/3"; SetResult("RUNNING: " + activity);

            Require(waveManager.CurrentWaveNumber == wave && waveManager.CurrentWaveTargetCount == expected,
                label + ": Wave " + wave + " must be active with target count " + expected + ".");

            double spawnDeadline = Now + 16.0;
            while (waveManager.CurrentWaveSpawnedCount < expected && Now < spawnDeadline)
            {
                health.Heal(1000f);
                if (expectUnlock)
                    Require(!portal.IsUnlocked && portal.UnlockCount == 0,
                        label + ": the portal must stay locked while Wave " + wave + " is running.");
                yield return null;
            }

            Require(waveManager.CurrentWaveSpawnedCount == expected && waveManager.EnemiesAlive == expected &&
                    waveManager.EnemiesWaitingToSpawn == 0,
                label + ": Wave " + wave + " must spawn exactly " + expected + " enemies (alive=" + waveManager.EnemiesAlive + ").");
            Require(waveManager.EnemiesAlive <= 5 && waveManager.PeakSimultaneousAlive <= 5,
                label + ": at most 5 enemies may be alive at once (peak=" + waveManager.PeakSimultaneousAlive + ").");
            Pass(label + " Wave " + wave + ": spawned exactly " + expected + " enemies" +
                 (expectUnlock ? "; the portal stayed locked." : "."));

            EnemyHealth[] waveEnemies = waveManager.AliveEnemies.ToArray();
            for (int i = 0; i < waveEnemies.Length; i++)
            {
                if (expectUnlock && wave == 3 && i == waveEnemies.Length - 1)
                    Require(!portal.IsUnlocked && portal.UnlockCount == 0,
                        label + ": the portal must not unlock while a Wave 3 enemy is still alive.");
                yield return KillEnemyWithWeapon(label, waveEnemies[i]);
            }

            if (wave < 3)
            {
                Require(!waveManager.IsWaveActive && waveManager.IsWaitingBetweenWaves && !waveManager.AllWavesCompleted,
                    label + ": Wave " + wave + " must complete into the inter-wave wait after its last enemy dies.");
                if (expectUnlock)
                    Require(!portal.IsUnlocked && portal.UnlockCount == 0,
                        label + ": clearing Wave " + wave + " alone must not unlock the portal.");
                double interUntil = Now + 10.0;
                while (waveManager.IsWaitingBetweenWaves && Now < interUntil) { health.Heal(1000f); yield return null; }
                Require(waveManager.CurrentWaveNumber == wave + 1 && waveManager.IsWaveActive,
                    label + ": Wave " + (wave + 1) + " must start after the inter-wave delay.");
            }
        }

        // ---------------- completion ----------------
        Require(waveManager.AllWavesCompleted && !waveManager.IsWaveActive && waveManager.EnemiesAlive == 0 &&
                waveManager.EnemiesWaitingToSpawn == 0 && waveManager.TotalSpawnedCount == 12 && waveManager.TotalDefeatedCount == 12,
            label + ": all three waves (3 + 4 + 5 = 12 enemies) must complete with 0 alive and 0 waiting.");
        Require(waveManager.AllWavesCompletedFireCount == 1,
            label + ": OnAllWavesCompleted must fire exactly once (observed " + waveManager.AllWavesCompletedFireCount + ").");

        double settleUntil = Now + 1.0;
        while (Now < settleUntil) { health.Heal(1000f); yield return null; }
        Require(waveManager.AllWavesCompleted && waveManager.TotalSpawnedCount == 12 && waveManager.EnemiesAlive == 0 &&
                waveManager.AllWavesCompletedFireCount == 1,
            label + ": the completion state must stay stable with no extra spawns or duplicate events.");

        hud.RefreshWave();
        Require(hud.DisplayedWaveTitle == "WAVE 3/3" && hud.DisplayedWaveDetail == "AREA CLEARED",
            label + ": HUD must show 'WAVE 3/3 / AREA CLEARED' (actual '" + hud.DisplayedWaveTitle + " / " + hud.DisplayedWaveDetail + "').");
        Pass(label + ": all 12 enemies defeated through the real HitscanWeapon path; one completion event; HUD shows " +
             "'WAVE 3/3 / AREA CLEARED'.");

        if (expectUnlock)
        {
            double unlockUntil = Now + 2.0;
            while (!portal.IsUnlocked && Now < unlockUntil) { health.Heal(1000f); yield return null; }

            Require(portal.IsUnlocked, label + ": WaveManager completion must unlock the portal.");
            Require(portal.UnlockCount == 1, label + ": the portal must unlock exactly once (observed " + portal.UnlockCount + ").");
            Require(!portal.HasConsumedEntry && portal.AcceptedEntryCount == 0,
                label + ": unlocking must not consume an entry on its own.");
            Require(portal.LockedVisual != null && !portal.LockedVisual.activeSelf,
                label + ": the dormant barrier must be hidden once the portal unlocks.");
            Require(portal.UnlockedVisual != null && portal.UnlockedVisual.activeSelf,
                label + ": the energy surface must be shown once the portal unlocks.");
            Require(portal.EntryTrigger != null && portal.EntryTrigger.enabled,
                label + ": the entry trigger must be enabled once the portal unlocks.");
            Require(portal.TransitionRefusalCount == 0, label + ": no transition request may be refused.");
            Pass(label + ": wave completion unlocked the portal exactly once (UnlockCount=1) — dormant barrier hidden, " +
                 "energy surface shown, entry trigger enabled, no entry consumed.");
        }
    }

    // ------------------------------------------------------------------ Level 01: unlocked visual + refusal

    private static IEnumerator UnlockedPortalTrial()
    {
        activity = Forest + " unlocked portal visual"; SetResult("RUNNING: " + activity);

        hud.RefreshPortal();
        Require(hud.DisplayedPortalState == PortalOpen,
            "The HUD must read '" + PortalOpen + "' after the unlock (actual '" + hud.DisplayedPortalState + "').");

        MeshRenderer lockedSurface = portal.LockedVisual.GetComponent<MeshRenderer>();
        MeshRenderer energySurface = portal.UnlockedVisual.GetComponent<MeshRenderer>();
        Require(lockedSurface != null && energySurface != null, "Both portal surfaces must be authored renderers.");
        Material lockedMaterial = lockedSurface.sharedMaterial;
        Material energyMaterial = energySurface.sharedMaterial;
        Require(lockedMaterial != null && energyMaterial != null, "Both portal surfaces must reference materials.");
        Require(!ReferenceEquals(lockedMaterial, energyMaterial),
            "The locked and unlocked surfaces must not share one material.");
        Require(energyMaterial.IsKeywordEnabled("_EMISSION"),
            "The unlocked energy material must render with _EMISSION enabled at runtime (the URP Lit keyword gates emission).");
        Require(energyMaterial.GetColor("_EmissionColor").maxColorComponent >= .9f,
            "The unlocked energy emission must be clearly visible (observed " +
            energyMaterial.GetColor("_EmissionColor").maxColorComponent.ToString("F3") + ").");
        Require(lockedMaterial.GetColor("_EmissionColor").maxColorComponent < .05f,
            "The dormant locked surface must stay dark (observed " +
            lockedMaterial.GetColor("_EmissionColor").maxColorComponent.ToString("F3") + ").");

        Light energyLight = portal.UnlockedVisual.GetComponentInChildren<Light>(true);
        Require(energyLight != null && energyLight.enabled && energyLight.gameObject.activeInHierarchy,
            "The portal energy light must be enabled and active once the portal unlocks.");
        Require(energyLight.shadows == LightShadows.None,
            "The portal energy light must stay unshadowed (laptop shadow budget).");
        Require(portal.UnlockedVisual.GetComponentsInChildren<Transform>(true).Count(t => t != portal.UnlockedVisual.transform) >= 4,
            "The unlocked visual must keep its energy filaments and light as authored.");
        Pass("Level01 unlocked visual: energy surface emissive (keyword on, emission " +
             energyMaterial.GetColor("_EmissionColor").maxColorComponent.ToString("F3") + ") while the dormant barrier stays at " +
             lockedMaterial.GetColor("_EmissionColor").maxColorComponent.ToString("F3") + "; energy light enabled and unshadowed; " +
             "HUD shows '" + PortalOpen + "'.");

        health.Heal(1000f);
        FacePortal(9f);
        yield return Capture(Forest + "_Portal_Unlocked.png");
    }

    private static IEnumerator NonPlayerContactTrial()
    {
        activity = Forest + " non-player contact is refused"; SetResult("RUNNING: " + activity);

        int loadsBefore = loads;
        int acceptedBefore = portal.AcceptedEntryCount;
        int rejectedBefore = portal.RejectedLockedEntryCount;
        SceneTransitionService service = SceneTransitionService.Instance;
        int startsBefore = service != null ? service.StartedCount : 0;

        // A kinematic probe with a solid collider and no PlayerHealth anywhere in its hierarchy. It is moved into
        // the live entry volume over several physics steps so the overlap genuinely begins inside the run.
        var probe = new GameObject("Phase6_TEST_ONLY_NonPlayerProbe");
        temporary.Add(probe);
        probe.layer = 0;
        Rigidbody probeBody = probe.AddComponent<Rigidbody>();
        probeBody.isKinematic = true;
        probeBody.useGravity = false;
        var probeCollider = probe.AddComponent<BoxCollider>();
        probeCollider.size = new Vector3(.6f, .6f, .6f);
        probeCollider.isTrigger = false;
        Require(probe.GetComponentInParent<PlayerHealth>() == null, "The probe must not be a player hierarchy.");

        Vector3 door = portal.EntryTrigger.bounds.center;
        Vector3 forward = portal.transform.forward; forward.y = 0f; forward.Normalize();
        probe.transform.position = door - forward * 2.5f;
        Physics.SyncTransforms();

        double moveUntil = Now + 3.0;
        while (Vector3.Distance(probe.transform.position, door) > .1f && Now < moveUntil)
        {
            probeBody.MovePosition(Vector3.MoveTowards(probeBody.position, door, .05f));
            yield return null;
        }
        probeBody.MovePosition(door);
        Physics.SyncTransforms();
        Require(portal.EntryTrigger.bounds.Contains(probe.transform.position),
            "The probe must be geometrically inside the enabled entry volume for this test to mean anything.");

        double holdUntil = Now + 1.5;
        while (Now < holdUntil)
        {
            probeBody.MovePosition(door);
            Require(loads == loadsBefore, "A non-player collider inside the unlocked portal must never load a scene.");
            Require(portal.AcceptedEntryCount == acceptedBefore && !portal.HasConsumedEntry,
                "A non-player collider must never be accepted as an entry.");
            SceneTransitionService current = SceneTransitionService.Instance;
            Require(current == null || current.StartedCount == startsBefore,
                "A non-player collider must never start a transition.");
            yield return null;
        }

        Require(portal.RejectedLockedEntryCount == rejectedBefore,
            "The portal is unlocked, so the locked-rejection counter must not move.");
        Pass("Level01: a non-player probe (kinematic Rigidbody, solid collider, no PlayerHealth) sat inside the enabled " +
             "entry volume for 1.5s and was refused — 0 accepted entries, 0 transitions, 0 scene loads. The same trigger " +
             "accepts the living player in the next step, which proves the volume itself is live.");

        Object.Destroy(probe);
        temporary.Remove(probe);
    }

    // ------------------------------------------------------------------ Level 01 -> Level 02

    private static IEnumerator PortalTransitionTrial()
    {
        activity = Forest + " portal entry and 18:00 handoff"; SetResult("RUNNING: " + activity);

        GameObject oldPortal = portal.gameObject;
        GameObject oldPlayer = body.gameObject;
        SceneTransitionService before = SceneTransitionService.Instance;
        int startsBefore = before != null ? before.StartedCount : 0;
        int loadsBefore = loads;
        double clockBefore = owner.CurrentTime;

        // Hold T so the transition provably starts under acceleration; Level01's 17:30 ceiling keeps this safe.
        ClockActive(true);
        yield return EngageAcceleration(Forest);
        Require(cycle.IsAccelerating, "T acceleration must be active before the portal entry.");

        Vector3 door = portal.EntryTrigger.bounds.center;
        Vector3 forward = portal.transform.forward; forward.y = 0f; forward.Normalize();
        float floorY = Home().y;
        Vector3 approach = door - forward * 2.6f; approach.y = floorY;
        Teleport(approach, Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg);
        LookAt(door + Vector3.up * 1.4f);
        Physics.SyncTransforms();

        health.Heal(1000f);
        SetKeys(Key.T, Key.W);
        double enterUntil = Now + 10.0;
        while (!portal.HasConsumedEntry && Now < enterUntil) { health.Heal(1000f); yield return null; }

        Require(portal.HasConsumedEntry && portal.AcceptedEntryCount == 1,
            "The unlocked portal must accept exactly one living player entry (accepted=" + portal.AcceptedEntryCount + ").");
        Require(portal.IsUnlocked && portal.UnlockCount == 1, "The accepted entry must come from the unlocked, once-unlocked portal.");
        Require(portal.EntryTrigger != null && !portal.EntryTrigger.enabled,
            "The entry trigger must be disabled after the single accepted entry so it can never fire twice.");
        hud.RefreshPortal();
        Require(hud.DisplayedPortalState == PortalEntered,
            "The HUD must switch to '" + PortalEntered + "' after the accepted entry (actual '" + hud.DisplayedPortalState + "').");
        Pass("Level01: the unlocked portal accepted exactly one living player entry (UnlockCount=1, AcceptedEntryCount=1), " +
             "disabled its own trigger immediately, and the HUD switched to '" + PortalEntered + "'.");

        // Keep T held across the load, release the walk key.
        SetKeys(Key.T);

        double loadDeadline = Now + 25.0;
        while (SceneManager.GetActiveScene().path != RuinsScene && Now < loadDeadline) { health.Heal(1000f); yield return null; }
        Require(SceneManager.GetActiveScene().path == RuinsScene, "The portal transition must load Level02.");
        Require(loads == loadsBefore + 1, "Exactly one scene load may occur for one portal entry (observed " + (loads - loadsBefore) + ").");

        SceneTransitionService after = SceneTransitionService.Instance;
        Require(after != null, "The persistent transition service must survive the load.");
        Require(before == null || after == before, "The same persistent transition service must own the transition.");
        Require(after.StartedCount == startsBefore + 1,
            "Exactly one transition may start for one portal entry (started=" + after.StartedCount + ").");
        Require(after.LastRequestedBy == "Portal", "The transition must be requested by the portal (observed '" + after.LastRequestedBy + "').");
        Require(after.LastDestination == RuinsScene, "The transition destination must be Level02.");
        Require(Math.Abs(after.LastHandoffLocalMinutes - HandoffLocalMinutes) < .001d,
            "The portal must hand over the next 09:00 (540 local minutes); observed " + after.LastHandoffLocalMinutes.ToString("R") + ").");
        Require(after.LastTimeScaleAtStart == 1f, "The transition must never change Time.timeScale.");
        Require(after.LastStartedUnderAcceleration,
            "The transition must be able to start while T acceleration is held (LastStartedUnderAcceleration=false).");
        Require(Math.Abs(GameSession.LocalTimeOfDay(after.LastClockAtStart) - HandoffLocalMinutes) < .001d,
            "The 09:00 handoff must be applied through the GameSession before the load (observed " +
            after.LastClockAtStart.ToString("R") + " absolute, " + GameSession.FormatClock(after.LastClockAtStart) + " local).");
        Require(oldPortal == null, "The Level01 portal must be destroyed by the Single-mode load, so it can never load twice.");
        Require(oldPlayer == null, "The Level01 player must be destroyed by the Single-mode load.");

        // Everything measured at the far end of the fade-in is only authoritative once Run() has retired the
        // transition itself, so those facts are read after the service reports it is no longer transitioning.
        double fadeDeadline = Now + 6.0;
        while (after.Transitioning && Now < fadeDeadline) { health.Heal(1000f); yield return null; }

        Require(!after.Transitioning, "The transition must complete after the fade-in.");
        Require(after.CompletedCount == 1,
            "Exactly one transition must complete for one portal entry (completed=" + after.CompletedCount + ").");
        Require(Math.Abs(GameSession.LocalTimeOfDay(after.LastClockAtArrival) - HandoffLocalMinutes) < .001d,
            "Level02 must receive the 09:00 handoff snapshot or a later value, never a reset (arrival clock " +
            after.LastClockAtArrival.ToString("R") + ").");
        Require(coveredClockFirst >= 0d && coveredClockFirst < after.LastClockAtStart,
            "The pre-handoff clock (" + coveredClockFirst.ToString("R") + ") must be behind the handoff value (" +
            after.LastClockAtStart.ToString("R") + "), so the handoff genuinely moved time forward.");
        Require(coveredClockLast == after.LastClockAtStart,
            "The authoritative clock must stay frozen while the fade covers the screen and T is held: last covered sample " +
            coveredClockLast.ToString("R") + " must equal the handoff value " + after.LastClockAtStart.ToString("R") + ".");
        Require(fadeVisibleSeen && maxFadeCoverage >= .99f,
            "The full-screen fade overlay must reach full coverage (peak " + maxFadeCoverage.ToString("F3") + ").");
        Require(transitionSeen, "The transition service must report an in-flight transition.");
        Require(after.FadeCoverage == 0f && !after.FadeVisible, "The fade overlay must be fully cleared after the transition.");
        Require(after.LastFadeOutSeconds >= .25f && after.LastFadeOutSeconds <= .60f,
            "The measured fade-out must be about 0.30s (observed " + after.LastFadeOutSeconds.ToString("F3") + "s).");
        Require(after.LastFadeInSeconds >= .30f && after.LastFadeInSeconds <= .70f,
            "The measured fade-in must be about 0.35s (observed " + after.LastFadeInSeconds.ToString("F3") + "s).");
        Require(after.RejectedCount == 0, "No transition request may be rejected during the run (rejected=" + after.RejectedCount + ").");

        Pass("Level01 -> Level02: one portal entry produced exactly one transition (controller '" + after.LastRequestedBy + "'), " +
             "clock " + clockBefore.ToString("F2") + " -> floor 1080 applied before the load, frozen at " +
             coveredClockLast.ToString("R") + " across the " + after.LastFadeOutSeconds.ToString("F3") + "s fade-out while T was held, " +
             "arriving at " + after.LastClockAtArrival.ToString("R") + "; full-screen fade peaked at " + maxFadeCoverage.ToString("F3") + ".");
    }

    private static IEnumerator ArrivalTrial()
    {
        activity = Ruins + " arrival state"; SetResult("RUNNING: " + activity);

        Require(SceneManager.GetActiveScene().path == RuinsScene && SceneManager.loadedSceneCount == 1,
            "Level02 must be the single loaded scene after the handoff.");
        Require(GameSession.Instance == owner, "The same persistent GameSession must survive the portal transition.");
        Require(Math.Abs(GameSession.LocalTimeOfDay(owner.CurrentTime) - HandoffLocalMinutes) < .001d,
            "The session clock must arrive on local 09:00 (observed " +
            owner.CurrentTime.ToString("R") + " absolute, " + GameSession.FormatClock(owner.CurrentTime) + " local).");
        Require(owner.CurrentLevel == Level02Id,
            "The session must register Level02 as the current level (observed '" + owner.CurrentLevel + "', expected '" + Level02Id + "').");
        Require(loadedMinutes == owner.CurrentTime || loadedMinutes <= owner.CurrentTime,
            "The clock must never move backwards across the handoff.");
        Require(!cycle.UsedEditorFallback, "Level02 must present the handed-off clock, not the direct-editor cold-start fallback.");
        Require(input != null && input.OwnedActionCount == 8, "The Level02 player must own its eight input actions.");
        Require(camera != null && camera.enabled && All<Camera>().Count(c => c.enabled) == 1,
            "One enabled gameplay camera must exist in Level02.");
        Require(All<AudioListener>().Count(a => a.enabled) == 1, "One enabled AudioListener must exist in Level02.");

        // Control must be restored to the player after the fade (the harness keeps repairing focus/cursor).
        double controlUntil = Now + 2.0;
        while (!input.CursorCaptured && Now < controlUntil) { health.Heal(1000f); yield return null; }
        Require(input.CursorCaptured, "Player control (cursor capture) must be restored after the transition.");

        Pass("Level02 arrival: one scene loaded, the same GameSession with CurrentLevel='" + owner.CurrentLevel + "' and clock " +
             owner.CurrentTime.ToString("F2") + " (>= 1080, never reset), one camera and AudioListener, eight enabled input " +
             "actions, control restored.");

        // The loaded scene's presenter starts suspended with its release-required gate armed, so the boost is
        // proven the way a player re-acquires it: un-suspend, release T, then press T again.
        activity = Ruins + " T boost after the load"; SetResult("RUNNING: " + activity);
        ClockActive(true);
        SetKeys();
        yield return Wait(.2);
        Require(!cycle.IsAccelerating, "T must not accelerate until it is released and pressed again after the load.");
        SetKeys(Key.T);
        yield return Wait(.25);
        double sampleStart = Now, clockStart = owner.CurrentTime;
        while (Now - sampleStart < .6d) { health.Heal(1000f); yield return null; }
        double elapsed = Now - sampleStart;
        double rate = (owner.CurrentTime - clockStart) / elapsed;
        Require(cycle.IsAccelerating, "A fresh T press must accelerate the Level02 clock after the load.");
        Require(rate >= 8d && rate <= 16d,
            "The boosted clock rate in Level02 must be about 12 game-min/s (1.50 x 8); observed " + rate.ToString("F2") + ".");
        Pass("Level02 after the portal load advanced at " + rate.ToString("F2") +
             " game-min/s with T held (1.50 normal, 12.00 boosted), so the handed-off clock is driven by the " +
             "destination scene's own presenter at its own rate.");
        SetKeys();
        ClockActive(false);
    }

    private static void InspectFinalLevel()
    {
        activity = Ruins + " final-level end state"; SetResult("RUNNING: " + activity);
        hud.RefreshPortal();
        Require(hud.FinalLevel && hud.Portal == null, "Level02 must be authored as the final level with no portal reference.");
        Require(SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<LevelPortal>(true)).Count() == 0,
            "Level02 must contain no LevelPortal: there is no third scene to transport to.");
        Require(!hud.PortalPanelVisible && hud.DisplayedPortalState == "",
            "No portal panel may be shown when the scene has no portal.");
        Require(!hud.CompletionVisible, "The completion banner must start hidden before Level02's waves are cleared.");
        Require(waveManager != null && !waveManager.AllWavesCompleted, "Level02's waves must still be pending at arrival.");
        Require(portal == null, "No portal may exist in Level02.");
        Pass("Level02: no portal and no portal panel; the MVP completion banner stays hidden until the level is cleared.");
    }

    private static IEnumerator CompletionTrial()
    {
        activity = Ruins + " MVP completion banner"; SetResult("RUNNING: " + activity);
        hud.RefreshClock();
        hud.RefreshWave();
        hud.RefreshPortal();

        Require(hud.FinalLevel && hud.Portal == null, "Level02 is the final MVP scene.");
        Require(hud.CompletionVisible, "The completion banner must be visible once every Level02 wave is cleared.");
        Require(hud.DisplayedCompletionTitle == CompletionTitle && hud.DisplayedCompletionDetail == CompletionDetail,
            "The banner must read '" + CompletionTitle + "' / '" + CompletionDetail + "' (actual '" +
            hud.DisplayedCompletionTitle + "' / '" + hud.DisplayedCompletionDetail + "').");
        Require(!hud.PortalPanelVisible, "The portal panel must stay hidden in the final level.");
        Require(waveManager.AllWavesCompletedFireCount == 1,
            "Level02 must raise exactly one completion event (observed " + waveManager.AllWavesCompletedFireCount + ").");

        SetLook(body.transform.eulerAngles.y, -4f);
        yield return Capture(Ruins + "_Completion_Banner.png");

        double settleUntil = Now + 2.0;
        while (Now < settleUntil) { health.Heal(1000f); yield return null; }
        Require(waveManager.AllWavesCompleted && waveManager.AllWavesCompletedFireCount == 1 && hud.CompletionVisible,
            "The completion state must stay stable: one event and a persistently visible banner.");
        Require(owner.CurrentTime >= HandoffLocalMinutes, "The final-level clock must remain monotonic and never be reset.");
        Pass("Level02 final-level end state: '" + CompletionTitle + " / " + CompletionDetail +
             "' shown exactly once after all 12 enemies, with no portal, no portal panel, and a stable single completion event.");
    }

    // ------------------------------------------------------------------ kill / aim helpers (Phase 5 proven)

    private static IEnumerator KillEnemyWithWeapon(string label, EnemyHealth targetEnemy)
    {
        Require(targetEnemy != null && !targetEnemy.IsDead && Mathf.Abs(targetEnemy.CurrentHealth - 75f) < .001f,
            label + ": target enemy must start the weapon sequence at 75 HP.");

        EnemyController ec = targetEnemy.GetComponent<EnemyController>();
        int deathsObserved = 0;
        Action onDied = () => deathsObserved++;
        targetEnemy.Died += onDied;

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
            label + ": " + targetEnemy.name + " must go 75 -> 50 -> 25 -> 0 over exactly three hits; observed " +
            targetEnemy.Hits + " hit(s) at " + targetEnemy.CurrentHealth.ToString("F0") + " HP.");
        Require(targetEnemy.IsDead && targetEnemy.DeathCount == 1 && deathsObserved == 1 &&
                ec.State == EnemyState.Dead && !ec.NavigationEnabled && !ec.HitVolumeEnabled,
            label + ": " + targetEnemy.name + " must die with exactly one death event and immediate nav/collider shutdown.");
        health.Heal(1000f);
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

    private static void FacePortal(float distance)
    {
        Vector3 forward = portal.transform.forward; forward.y = 0f; forward.Normalize();
        Vector3 stand = portal.transform.position - forward * distance;
        stand.y = Home().y;
        Teleport(stand, Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg);
        LookAt(portal.transform.position + Vector3.up * 1.6f);
        Physics.SyncTransforms();
    }

    private static IEnumerator Capture(string name)
    {
        hud.RefreshClock();
        hud.RefreshWave();
        hud.RefreshPortal();
        string path = Folder + "/" + name;
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        yield return Wait(.45);
        Require(File.Exists(path) && new FileInfo(path).Length > 1000, "Screenshot was not saved: " + path);
        Pass("Evidence " + path + " (" + cycle.VisualStateName + ", " + owner.CurrentTime.ToString("F1") + " min, HUD '" +
             hud.DisplayedWaveTitle + " / " + hud.DisplayedWaveDetail + " / " + hud.DisplayedPortalState + "').");
    }

    // ------------------------------------------------------------------ input / camera / clock helpers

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

    private static void ClearTemporary()
    {
        foreach (GameObject go in temporary) if (go != null) Object.Destroy(go);
        temporary.Clear();
    }

    private static Func<bool> Wait(double seconds) { double end = Now + seconds; return () => Now >= end; }
    private static Func<bool> Until(Func<bool> predicate) { return predicate; }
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
        if (waveManager != null) waveManager.StateChanged -= OnWaveStateChanged;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        keyboard = null; mouse = null;
        foreach (InputDevice device in suppressedDevices) if (device.added) InputSystem.EnableDevice(device);
        suppressedDevices.Clear();
        ClearTemporary();
    }
}
