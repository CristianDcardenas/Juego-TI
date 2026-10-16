using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Combat;
using JuegoTI.UI;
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

// Editor-only Play Mode acceptance for the Phase 4 enemy foundation.
//
// Nothing here is saved into a scene and nothing is compiled into a player build: the whole harness lives in
// the Editor assembly, and every fixture it needs (the obstructed-line-of-sight blocker, the physics probe)
// is a plain primitive created and destroyed at run time by this file. There is deliberately no runtime
// validation MonoBehaviour, so no test component can ever ship with normal gameplay.
[InitializeOnLoad]
public static class Phase4ValidationTools
{
    private const string SessionKey = "JuegoTI.Phase4.Validation";
    private const string Folder = ".Aura/Automation/Phase4Screenshots";
    private const string ValidationFile = ".Aura/Automation/Phase4RuntimeValidation.txt";
    private const string ProgressFile = ".Aura/Automation/Phase4Progress.txt";
    private const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string RuinsScene = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string Forest = "Level01_CursedForest";
    private const string Ruins = "Level02_CorruptedRuins";
    // The 40x40 arena ground ends at +/-20 and the 1 m boundary walls present their inner face at +/-19.5,
    // so any reachable agent position must satisfy |x|,|z| <= 19.5.
    private const float ArenaExtent = 19.5f;
    private const float EnemyVisualHeight = 1.8f;
    // The enemy's spawn->player transit is about 34 m at 3 m/s, which is longer than the boot and T-isolation
    // phase (about 12 s of Play Mode) that runs before the detection / chase trial. The harness therefore holds
    // the encounter in the "walking in from far away" state: whenever the enemy closes inside this radius it is
    // returned to its own start point, so that trial still measures a full arena approach and none of the melee
    // attacks it asserts on have been spent before it begins. The hold is lifted at the start of the trial.
    private const float HoldDistance = 12f;
    // The masked night sample starts its background band this many pixels outside the enemy's silhouette, and reads
    // it for this many pixels further out. The margin clears the silhouette's own edge, the antialiasing sitting on
    // it and any bloom spill that belongs to the enemy rather than to its surroundings; the band is wide enough to
    // average a real patch of those surroundings. Both are fixed constants declared before the sample was ever taken,
    // and the 0.020 threshold they feed is unchanged, so no part of the verdict is tuned to the result.
    private const int SilhouetteMargin = 8;
    private const int SilhouetteBand = 20;

    private static readonly List<string> checks = new List<string>();
    // A visual-policy failure is recorded here instead of aborting the run. It is still an acceptance failure -
    // Finish() forces the terminal result to FAIL - but the functional trials that follow the readability sample
    // must produce their own evidence rather than be skipped by an unrelated visual verdict.
    private static readonly List<string> deferredFailures = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<GameObject> temporary = new List<GameObject>();
    private static readonly List<InputDevice> suppressedDevices = new List<InputDevice>();
    private static readonly List<float> playerHealthSeq = new List<float>();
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
    private static EnemyController enemy;
    private static EnemyHealth enemyHealth;
    private static NavMeshAgent agent;
    private static CapsuleCollider enemyVolume;
    private static EnemyConfig config;
    private static Rigidbody physics;
    private static GameObject blocker;
    private static Func<bool> pending;

    private static bool running, expectControl = true, reassertKeys, heldMouse, muzzleSeen;
    private static Key[] heldKeys = new Key[0];
    private static Vector2 heldDelta;
    private static double lastMinutes, bootMinutes, loadedMinutes, timeout;
    private static float originalScale, originalFixed;
    private static int loads, playerDeathsObserved, playerDeathsBefore, enemyDeathsObserved;
    private static float walkNormal, walkBoost, physicsNormal, physicsBoost, meleeStopDistance, meleeMinDistance, attackAngle;
    private static double cadenceNormal, cadenceBoost, cooldownNormal, cooldownBoost, clockNormalRate, clockBoostRate;

    // Continuous approach sampling: the T-isolation sub-trials run while the enemy is crossing the arena, so
    // cruise speed and cover clearance are accumulated every harness tick in the harness itself rather than
    // inside one coroutine. That keeps the normal/boost buckets complete no matter which trial is active.
    private static bool samplingApproach, holdingApproach;
    private static double approachStart, speedSumNormal, speedSumBoost, lastSampleTime;
    private static int speedCountNormal, speedCountBoost;
    private static Vector3 approachA, approachB, lastSamplePosition;
    private static float approachDeviation, approachArenaMax;

    private static string activity;
    private static bool clockFrozen = true;

    static Phase4ValidationTools()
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
        Require(!EditorApplication.isPlaying, "Arm the Phase 4 harness in Edit Mode.");
        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        Require(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()), "Save the Level 01 scene before Play Mode.");
        Directory.CreateDirectory(Folder);
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result",
            "ARMED: enter Play Mode; the Phase 4 acceptance sequence covers both scenes and takes about 4 minutes of Play Mode time.");
        return Result();
    }

    public static string Result() { return SessionState.GetString(SessionKey + ".Result", "No Phase 4 run yet."); }

    private static void PlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) { if (running) Interrupted(); else Cleanup(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(SessionKey + ".Armed", false)) return;
        SessionState.SetBool(SessionKey + ".Armed", false);
        // RuntimeInitializeOnLoadMethod and EnteredPlayMode have no guaranteed relative order, so the boot clock
        // is captured here too: whichever path runs first records it and the other is a no-op.
        if (bootMinutes <= 0d && GameSession.Instance != null)
        {
            bootMinutes = GameSession.Instance.CurrentTime;
            DayNightCycle bootCycle = Optional<DayNightCycle>();
            if (bootCycle != null) bootCycle.SetClockSuspended(true);
        }
        try
        {
            checks.Clear(); deferredFailures.Clear(); errors.Clear(); warnings.Clear(); stack.Clear(); shotTimes.Clear(); temporary.Clear();
            playerHealthSeq.Clear(); pending = null; blocker = null; physics = null;
            running = true; activity = "boot"; loads = 0;
            originalScale = Time.timeScale; originalFixed = Time.fixedDeltaTime;
            owner = GameSession.Instance;
            Require(owner != null && bootMinutes == 540d,
                "A fresh Play session initializes at 540 game minutes before the first tick; observed " + bootMinutes.ToString("R") + ".");
            lastMinutes = owner.CurrentTime;
            ClearTemporary();
            FocusGame();
            // Injected events are isolated from real mouse/keyboard traffic so operating the Editor during the run
            // cannot disturb a measurement.
            suppressedDevices.Clear();
            foreach (InputDevice device in InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }
            keyboard = InputSystem.AddDevice<Keyboard>("Phase4ValidationKeyboard");
            mouse = InputSystem.AddDevice<Mouse>("Phase4ValidationMouse");
            Bind();
            Application.logMessageReceived += OnLog;
            stack.Push(Main());
            EditorApplication.update += Update;
            // Wall-clock guard: an unfocused or throttled Editor advances Play Mode far slower than 1:1.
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
        // A load brings a brand-new DayNightCycle whose suspension state is its own default, so the harness
        // re-asserts the freeze on the new instance instead of trusting the belief it held for the old one.
        ResyncClock();
    }

    private static void Bind()
    {
        if (weapon != null) weapon.ShotFired -= OnShot;
        if (health != null) health.HealthChanged -= OnPlayerHealthChanged;
        input = Single<FpsInput>();
        controller = input.GetComponent<FpsPlayerController>();
        health = input.GetComponent<PlayerHealth>();
        // The melee sequence asserts on the damage events themselves, so the harness listens to the same
        // PlayerHealth event the HUD does rather than polling health between frames.
        health.HealthChanged += OnPlayerHealthChanged;
        weapon = input.GetComponent<HitscanWeapon>();
        hud = input.GetComponent<GameHud>();
        body = input.GetComponent<CharacterController>();
        camera = input.GetComponentInChildren<Camera>();
        cycle = Single<DayNightCycle>();
        enemy = Single<EnemyController>();
        enemyHealth = enemy.GetComponent<EnemyHealth>();
        agent = enemy.GetComponent<NavMeshAgent>();
        enemyVolume = enemy.GetComponent<CapsuleCollider>();
        config = enemy.Configuration;
        Require(config != null && config.IsValid, "The test enemy exposes a valid EnemyConfig.");
        // (Re)arm the continuous approach sampling against this scene's own geometry.
        approachA = enemy.transform.position;
        approachB = health.transform.position;
        approachStart = Time.timeAsDouble;
        lastSampleTime = 0d; lastSamplePosition = approachA;
        approachDeviation = 0f; approachArenaMax = 0f;
        speedSumNormal = speedSumBoost = 0d; speedCountNormal = speedCountBoost = 0;
        samplingApproach = true;
        // Re-armed per scene: the keep-away protects the detection / chase trial in both scenes.
        holdingApproach = true;
    }

    private static void Update()
    {
        if (!running || !EditorApplication.isPlaying) return;
        try
        {
            Require(EditorApplication.timeSinceStartup < timeout, "Validation timeout during " + activity + ".");
            Require(Time.timeScale == originalScale && originalScale == 1f && Time.fixedDeltaTime == originalFixed,
                "T never touched Time.timeScale (" + Time.timeScale.ToString("R") + ") or Time.fixedDeltaTime (" +
                Time.fixedDeltaTime.ToString("R") + ").");
            Require(owner != null && GameSession.Instance == owner && owner.CurrentTime >= lastMinutes,
                "One unchanged GameSession owning a monotonic clock.");
            lastMinutes = owner.CurrentTime;
            SampleApproach();
            if (holdingApproach) HoldApproach();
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
        yield return Wait(.35);
        activity = Forest + " boot"; SetResult("RUNNING: " + activity);
        Counts();

        // ---------------- Level 01: navigation, detection, combat, death/retry, weapon ----------------
        InspectScene(Forest, "EnemySpawn_1");
        Pass("Level 01 boot: one scene-local player, one enabled gameplay camera, one AudioListener, one GameSession, " +
             "one Phase 4 test enemy and eight owned input actions (no duplicate input ownership).");
        yield return AimAtEnemy();
        yield return Capture("Level01_Enemy_Chasing.png");
        yield return IsolationBlock(Forest);
        yield return ApproachTrial(Forest, null);
        yield return MeleeTrial(Forest);
        yield return Capture("Level01_Melee_Damage.png");
        yield return Capture("Level01_Player_Damaged_HUD.png");
        yield return AttackCooldownBoost(Forest);
        yield return LosTrial(Forest);
        yield return OutOfRangeTrial(Forest);
        yield return PlayerDeathTrial(Forest, "Level01_PlayerDeath_HUD.png");
        yield return WeaponKillTrial(Forest, "Level01_Enemy_HitByWeapon.png", "Level01_Enemy_Dead.png");
        Counts();
        Pass("Level 01 complete: the same scene-local enemy was used for navigation, melee, line of sight, player death/retry and the weapon sequence.");

        // ---------------- Level 01 -> Level 02 (test-only load, no portal) ----------------
        ClearTemporary(); SetKeys(); SetMouse(false); ClockActive(false);
        GameObject level01Enemy = enemy.gameObject;
        int beforeLoad = loads;
        SceneManager.LoadSceneAsync(RuinsScene, LoadSceneMode.Single);
        yield return Until(() => loads > beforeLoad);
        yield return Wait(.35);
        Require(SceneManager.GetActiveScene().path == RuinsScene, "Level 02 is the active scene after the test-only load.");
        Require(GameSession.Instance == owner && !cycle.UsedEditorFallback,
            "Level 02 loaded with the same GameSession and no cold-start clock fallback.");
        Require(level01Enemy == null, "The Level 01 enemy object did not survive the scene transition.");
        Pass("Level 01 -> Level 02 test-only load preserved the session; the previous scene's enemy was destroyed with its scene.");

        // ---------------- Level 02 at night ----------------
        Counts();
        InspectScene(Ruins, "EnemySpawn_2");
        yield return IsolationBlock(Ruins);
        ClockActive(false);
        owner.AdvanceToAtLeast(1260d);
        cycle.RefreshPresentation();
        hud.RefreshClock();
        double night = owner.CurrentTime;
        Require(night >= 1260d && night <= 1275d, "Level 02 held at 21:00 for the night checks (" + night.ToString("F3") + " min).");
        Require(cycle.VisualStateName == "Night", "Level 02 presents the Night visual state (observed '" + cycle.VisualStateName + "').");
        CheckHud(night, "Night");
        Pass("Level 02 reached " + night.ToString("F0") + " game minutes / 21:00 with the HUD and visual state agreeing.");
        yield return ApproachTrial(Ruins, "Level02_Night_Enemy_Readable.png");
        yield return MeleeTrial(Ruins);
        yield return Capture("Level02_Night_Melee_Damage.png");
        yield return AttackCooldownBoost(Ruins);
        yield return LosTrial(Ruins);
        yield return WeaponKillTrial(Ruins, "Level02_Enemy_HitByWeapon.png", null);
        Counts();
        Pass("Level 02 complete: night navigation, detection, melee, obstructed and clear line of sight and the weapon sequence all reproduced in the second scene.");

        Require(errors.Count == 0, "No runtime errors or exceptions were produced: " + string.Join(" | ", errors));
        Pass("Temporary probes and blockers cleared; no gameplay enemy, wave, portal or upgrade object was created.");
    }

    // ============================================ scene inspection ============================================

    private static void InspectScene(string label, string expectedSpawnMarker)
    {
        activity = label + " navigation"; SetResult("RUNNING: " + activity);

        Require(Mathf.Abs(config.MaxHealth - 75f) < .001f && Mathf.Abs(config.MoveSpeed - 3f) < .001f &&
                Mathf.Abs(config.Acceleration - 12f) < .001f && Mathf.Abs(config.SenseInterval - .2f) < .001f &&
                Mathf.Abs(config.DetectionRange - 60f) < .001f && Mathf.Abs(config.MeleeRange - 1.6f) < .001f &&
                Mathf.Abs(config.MeleeReleaseRange - 2f) < .001f && Mathf.Abs(config.Damage - 10f) < .001f &&
                Mathf.Abs(config.AttackCooldown - 1f) < .001f && Mathf.Abs(config.AttackFacingTolerance - 35f) < .001f &&
                Mathf.Abs(config.EyeHeight - 1.5f) < .001f && Mathf.Abs(config.TargetAimHeight - 1f) < .001f &&
                Mathf.Abs(config.DeathVisualLifetime - .75f) < .001f && config.IsValid,
            label + ": EnemyConfig_BasicEnemy still carries the approved tuning (75 HP, 3 m/s, 60 m detection, " +
            "1.6/2 m melee, 10 damage, 1 s cooldown, 35 deg facing, 0.2 s sense, 0.75 s death).");
        Require(enemyHealth.MaxHealth == 75f && enemyHealth.CurrentHealth == 75f && !enemyHealth.IsDead && enemyHealth.Hits == 0,
            label + ": the test enemy begins at full 75 HP with no hits.");
        Require(enemy.Health == enemyHealth && enemy.Configuration == config,
            label + ": EnemyController and EnemyHealth share the same approved config.");
        Require(Mathf.Abs(agent.speed - 3f) < .001f && Mathf.Abs(agent.acceleration - 12f) < .001f &&
                Mathf.Abs(agent.angularSpeed - 480f) < .001f && Mathf.Abs(agent.stoppingDistance - 1.6f) < .001f &&
                agent.autoBraking && agent.autoRepath && agent.updateRotation,
            label + ": NavMeshAgent mirrors the config (3 m/s, stop 1.6 m, auto-brake/repath).");
        Pass(label + ": the installed enemy configuration and agent settings are unchanged.");

        NavMeshSurface[] surfaces = All<NavMeshSurface>();
        Require(surfaces.Length == 1, label + ": exactly one NavMeshSurface expected, found " + surfaces.Length + ".");
        NavMeshSurface surface = surfaces[0];
        Require(surface.transform.name == "Environment" && surface.transform.parent != null &&
                surface.transform.parent.name == "LevelRoot",
            label + ": the single NavMeshSurface lives on LevelRoot/Environment (found " + Path(surface.transform) + ").");
        Require(surface.collectObjects == CollectObjects.Children && surface.useGeometry == NavMeshCollectGeometry.PhysicsColliders &&
                surface.layerMask == ~0 && surface.defaultArea == 0,
            label + ": the surface collects Environment children as physics colliders on the Walkable area.");
        Require(surface.navMeshData != null, label + ": baked NavMeshData is assigned to the surface.");
        string expectedData = "Assets/Game/Navigation/" + label + "_NavMesh.asset";
        string dataPath = AssetDatabase.GetAssetPath(surface.navMeshData);
        Require(dataPath == expectedData, label + ": the surface references " + expectedData + " but found '" + dataPath + "'.");
        Require(File.Exists(dataPath) && new FileInfo(dataPath).Length > 1000,
            label + ": the baked NavMesh asset exists on disk (" + dataPath + ").");
        Bounds source = surface.navMeshData.sourceBounds;
        Require(Mathf.Abs(source.size.x - 41.1f) < .6f && Mathf.Abs(source.size.z - 41.1f) < .6f && source.size.y > 4f,
            label + ": bake bounds span the arena: size " + source.size.ToString("F2") + " centred " + source.center.ToString("F2") + ".");
        Pass(label + ": one NavMeshSurface on LevelRoot/Environment, " + dataPath + " assigned, bake bounds " +
             source.size.ToString("F2") + ".");

        NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
        Require(tri.vertices.Length > 0 && tri.indices.Length >= 3,
            label + ": a runtime NavMesh is loaded (" + tri.vertices.Length + " vertices).");
        float maxX = 0f, maxZ = 0f, minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < tri.vertices.Length; i++)
        {
            Vector3 v = tri.vertices[i];
            maxX = Mathf.Max(maxX, Mathf.Abs(v.x)); maxZ = Mathf.Max(maxZ, Mathf.Abs(v.z));
            minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y);
        }
        Require(maxX <= 20.6f && maxZ <= 20.6f && minY > -1f && maxY < 9f,
            label + ": baked NavMesh is confined to the 40x40 arena (max |x|=" + maxX.ToString("F2") +
            ", max |z|=" + maxZ.ToString("F2") + ", y " + minY.ToString("F2") + ".." + maxY.ToString("F2") + ").");
        Pass(label + ": runtime NavMesh " + tri.vertices.Length + " verts / " + (tri.indices.Length / 3) +
             " tris, confined to the arena (max |x|=" + maxX.ToString("F2") + ", max |z|=" + maxZ.ToString("F2") + ").");

        Require(agent.enabled && agent.isOnNavMesh,
            label + ": the Phase 4 test enemy begins on valid NavMesh at " + enemy.transform.position.ToString("F3") + ".");
        NavMeshHit standing;
        Require(NavMesh.SamplePosition(enemy.transform.position, out standing, .5f, NavMesh.AllAreas) && standing.distance <= .5f,
            label + ": the enemy start position samples onto the NavMesh within 0.5 m.");
        Require(enemy.transform.parent != null && enemy.transform.parent.name == "Phase4TestEnemies",
            label + ": the enemy instance sits under LevelRoot/Phase4TestEnemies (" + Path(enemy.transform) + ").");
        Pass(label + ": the Phase 4 test enemy begins on the baked NavMesh at " + enemy.transform.position.ToString("F2") + ".");

        Transform spawns = LevelRoot().Find("FutureGameplayMarkers/EnemySpawns");
        Require(spawns != null && spawns.childCount == 4,
            label + ": exactly four EnemySpawn markers expected, found " + (spawns == null ? 0 : spawns.childCount) + ".");
        Vector3 playerSpawn = Home();
        Require(BlockingColliderAt(Home()) == null, label + ": the player spawn marker is not itself inside geometry.");
        for (int i = 0; i < spawns.childCount; i++)
        {
            Transform marker = spawns.GetChild(i);
            string name = "EnemySpawn_" + (i + 1);
            Require(marker.name == name, label + ": marker " + (i + 1) + " is named " + marker.name + ", expected " + name + ".");
            NavMeshHit hit;
            Require(NavMesh.SamplePosition(marker.position, out hit, .5f, NavMesh.AllAreas),
                label + " " + name + ": no NavMesh sample within 0.5 m of " + marker.position.ToString("F2") + ".");
            Require(hit.distance <= .5f,
                label + " " + name + ": nearest NavMesh point is " + hit.distance.ToString("F3") + " m away (limit 0.5 m).");
            NavMeshPath path = new NavMeshPath();
            bool computed = NavMesh.CalculatePath(hit.position, playerSpawn, NavMesh.AllAreas, path);
            Require(computed && path.status == NavMeshPathStatus.PathComplete,
                label + " " + name + ": could not reach the player region (computed=" + computed + ", status=" + path.status + ").");
            float length = PathLength(path);
            Require(length > 1f && length < 120f,
                label + " " + name + ": playable path length " + length.ToString("F2") + " m is not plausible.");
            Require(Contained(path),
                label + " " + name + ": a path corner left the arena (max |x|,|z| must stay <= " + ArenaExtent.ToString("F1") + ").");
            Require(HorizontalDistance(marker.position, playerSpawn) <= config.DetectionRange,
                label + " " + name + ": marker is inside the 60 m detection range of the player spawn.");
            Pass(label + " " + name + " (" + marker.position.ToString("F2") + "): samples onto NavMesh " +
                 hit.distance.ToString("F3") + " m away and reaches the player region over " + length.ToString("F2") +
                 " m with every corner inside the arena (status " + path.status + ").");
        }

        Vector3 lineStart = enemy.transform.position;
        NavMeshHit wall;
        bool blocked = NavMesh.Raycast(lineStart, playerSpawn, out wall, NavMesh.AllAreas);
        Require(blocked,
            label + ": the straight spawn->player line is expected to leave the walkable surface where cover is baked out, " +
            "so a detour is mandatory; the Raycast reported a clear line instead.");
        NavMeshPath detour = new NavMeshPath();
        bool detourOk = NavMesh.CalculatePath(lineStart, playerSpawn, NavMesh.AllAreas, detour);
        Require(detourOk && detour.status == NavMeshPathStatus.PathComplete && detour.corners.Length >= 3,
            label + ": the mandatory detour path should turn at least once; corners=" +
            (detour == null ? 0 : detour.corners.Length) + ", status=" + detour.status + ".");
        Require(Contained(detour), label + ": the detour path stays inside the arena.");
        Pass(label + ": baked cover blocks the straight " + HorizontalDistance(lineStart, playerSpawn).ToString("F2") +
             " m spawn->player line (Raycast hit at " + wall.position.ToString("F2") + "), so navigation turns through " +
             detour.corners.Length + " corners over " + PathLength(detour).ToString("F2") + " m.");
    }

    // A readability-only helper: the spawn marker must not sit inside geometry, expressed through the physics
    // query rather than a scene object lookup so the check needs no authored marker component.
    private static Collider BlockingColliderAt(Vector3 point)
    {
        Collider[] hits = Physics.OverlapSphere(point + Vector3.up * .9f, .34f, ~0, QueryTriggerInteraction.Ignore);
        return hits.FirstOrDefault(c => c.gameObject.layer != LayerMask.NameToLayer("Player") && !c.isTrigger);
    }

    // ============================================ T isolation ============================================

    private static IEnumerator IsolationBlock(string label)
    {
        activity = label + " T isolation"; SetResult("RUNNING: " + activity);
        // The product only exposes T acceleration while its own clock is running: DayNightCycle gates both
        // SetAccelerationHeld and IsAccelerating on !suspended, so a suspended clock would make every T
        // comparison vacuous. The clock runs for this block and is frozen again once it is over.
        ClockActive(true);
        SetKeys(); SetMouse(false);
        yield return Wait(.16);
        yield return MoveWindow(label, false, .7f);
        yield return MoveWindow(label, true, .7f);
        Require(Mathf.Abs(walkNormal - walkBoost) < .35f,
            label + ": T changed the player walk speed (" + walkNormal.ToString("F3") + " normal vs " + walkBoost.ToString("F3") + " m/s with T).");
        Pass(label + ": player walk speed " + walkNormal.ToString("F3") + " / " + walkBoost.ToString("F3") +
             " m/s normal/T (expected 4.5 m/s both).");

        yield return CadenceWindow(label, false, .7);
        yield return CadenceWindow(label, true, .7);
        Require(Math.Abs(cadenceNormal - cadenceBoost) < .06,
            label + ": T changed the weapon cadence (" + cadenceNormal.ToString("F4") + " vs " + cadenceBoost.ToString("F4") + " s).");
        Pass(label + ": weapon cadence " + cadenceNormal.ToString("F4") + " / " + cadenceBoost.ToString("F4") +
             " s normal/T (25 damage, 0.25 s interval).");

        yield return PhysicsWindow(label, false);
        yield return PhysicsWindow(label, true);
        Require(Mathf.Abs(physicsNormal - physicsBoost) < .15f,
            label + ": T changed rigidbody physics (" + physicsNormal.ToString("F3") + " vs " + physicsBoost.ToString("F3") + " m/s).");
        Pass(label + ": rigidbody physics " + physicsNormal.ToString("F3") + " / " + physicsBoost.ToString("F3") +
             " m/s normal/T, unchanged by the clock accelerator.");

        yield return ClockWindow(label, false, .6);
        yield return ClockWindow(label, true, .6);
        Require(Math.Abs(clockNormalRate - cycle.MinutesPerRealSecond) < .15,
            label + ": normal clock rate " + clockNormalRate.ToString("F3") + " game-min/s, expected " +
            cycle.MinutesPerRealSecond.ToString("F3") + ".");
        Require(Math.Abs(clockBoostRate - cycle.MinutesPerRealSecond * 8d) < .3,
            label + ": accelerated clock rate " + clockBoostRate.ToString("F3") + " game-min/s, expected " +
            (cycle.MinutesPerRealSecond * 8d).ToString("F3") + ".");
        Pass(label + ": the authoritative clock ran at " + clockNormalRate.ToString("F3") + " game-min/s normally and " +
             clockBoostRate.ToString("F3") + " with T held (x8), while physics, player movement, weapon cadence and enemy " +
             "navigation stayed untouched; Time.timeScale stayed " + Time.timeScale.ToString("R") + " and fixedDeltaTime " +
             Time.fixedDeltaTime.ToString("R") + ".");
        SetKeys(); SetMouse(false);
        ClockActive(false);
    }

    private static IEnumerator MoveWindow(string label, bool boost, float seconds)
    {
        SetKeys(); SetMouse(false); Teleport(Home()); yield return Wait(.16);
        if (boost) yield return EngageAcceleration(label);
        SetKeys(boost ? new[] { Key.T } : new Key[0]);
        yield return Wait(.2);
        Require(cycle.IsAccelerating == boost, label + ": T acceleration state should be " + boost + " but was " + cycle.IsAccelerating + ".");
        SetLook(0f, 0f);
        yield return null;
        Vector3 start = body.transform.position;
        double t0 = Now;
        SetKeys(boost ? new[] { Key.T, Key.W } : new[] { Key.W });
        yield return Wait(seconds);
        double elapsed = Now - t0;
        float speed = FlatDistance(start, body.transform.position) / (float)elapsed;
        Require(Mathf.Abs(speed - controller.WalkSpeed) < .5f,
            label + ": measured walk speed " + speed.ToString("F3") + " m/s with T " + boost + ", expected " + controller.WalkSpeed.ToString("F2") + ".");
        if (boost) walkBoost = speed; else walkNormal = speed;
        SetKeys();
    }

    private static IEnumerator CadenceWindow(string label, bool boost, double seconds)
    {
        SetKeys(); SetMouse(false); Teleport(Home()); yield return Wait(.16);
        if (boost) yield return EngageAcceleration(label);
        SetKeys(boost ? new[] { Key.T } : new Key[0]);
        yield return Wait(.2);
        Require(cycle.IsAccelerating == boost, label + ": T acceleration state should be " + boost + " but was " + cycle.IsAccelerating + ".");
        // Fire away from the enemy and into the ground so the cadence measurement cannot damage the test enemy.
        AimAwayFromEnemy();
        yield return null;
        int before = weapon.ShotsFired;
        shotTimes.Clear(); muzzleSeen = false;
        weapon.ShotFired += OnShot;
        double t0 = Now;
        while (Now - t0 < seconds) { weapon.TryFire(); yield return Wait(.02); }
        weapon.ShotFired -= OnShot;
        Require(weapon.ShotsFired - before >= 3, label + ": the cadence window produced only " + (weapon.ShotsFired - before) + " shots.");
        double[] intervals = new double[shotTimes.Count - 1];
        for (int i = 1; i < shotTimes.Count; i++) intervals[i - 1] = shotTimes[i] - shotTimes[i - 1];
        for (int i = 0; i < intervals.Length; i++)
            Require(intervals[i] >= .2499 && intervals[i] <= .45,
                label + ": fire interval " + intervals[i].ToString("F4") + " s is outside the 0.25 s cooldown window " +
                "(interval " + (i + 1) + " of " + intervals.Length + ").");
        Require(muzzleSeen, label + ": the muzzle flash was not observed during the cadence window.");
        double average = intervals.Average();
        if (boost) cadenceBoost = average; else cadenceNormal = average;
        Require(enemyHealth.Hits == 0 && enemyHealth.CurrentHealth == 75f,
            label + ": the cadence measurement must not damage the test enemy (hits " + enemyHealth.Hits + ").");
        SetKeys();
    }

    private static IEnumerator PhysicsWindow(string label, bool boost)
    {
        SetKeys(); yield return Wait(.12);
        if (boost) yield return EngageAcceleration(label);
        SetKeys(boost ? new[] { Key.T } : new Key[0]);
        yield return Wait(.15);
        Require(cycle.IsAccelerating == boost, label + ": T acceleration state should be " + boost + " but was " + cycle.IsAccelerating + ".");
        if (physics == null)
        {
            GameObject probe = new GameObject("Phase4_TEST_ONLY_PhysicsProbe");
            temporary.Add(probe);
            probe.transform.position = new Vector3(0f, 40f, 0f);
            physics = probe.AddComponent<Rigidbody>();
            physics.useGravity = false;
        }
        physics.position = new Vector3(0f, 40f, 0f);
#if UNITY_6000_0_OR_NEWER
        physics.linearVelocity = Vector3.right;
#else
        physics.velocity = Vector3.right;
#endif
        float x0 = physics.position.x;
        double t0 = Now;
        yield return Wait(.35);
        float speed = (physics.position.x - x0) / (float)(Now - t0);
        Require(Mathf.Abs(speed - 1f) < .15f,
            label + ": rigidbody travelled at " + speed.ToString("F3") + " m/s with T " + boost + ", expected 1 m/s.");
        if (boost) physicsBoost = speed; else physicsNormal = speed;
        SetKeys();
    }

    private static IEnumerator ClockWindow(string label, bool boost, double seconds)
    {
        ClockActive(true);
        SetKeys(); SetMouse(false);
        yield return Wait(.15);
        if (boost) yield return EngageAcceleration(label);
        SetKeys(boost ? new[] { Key.T } : new Key[0]);
        yield return Wait(.25);
        Require(cycle.IsAccelerating == boost, label + ": T acceleration state should be " + boost + " but was " + cycle.IsAccelerating + ".");
        double t0 = Time.unscaledTimeAsDouble, minutes = owner.CurrentTime;
        yield return Wait(seconds);
        double elapsed = Time.unscaledTimeAsDouble - t0;
        Require(elapsed > .2, label + ": the clock window measured only " + elapsed.ToString("F3") + " s of real time.");
        // The measured rate only means anything if the accelerator held for the whole sample: a press that latched
        // and then dropped mid-window would average into a lower rate instead of being reported as a lost latch.
        Require(cycle.IsAccelerating == boost,
            label + ": the T state changed during the " + seconds.ToString("F2") + " s clock window (expected " + boost +
            " for the whole sample, observed " + cycle.IsAccelerating + ").");
        double rate = (owner.CurrentTime - minutes) / elapsed;
        if (boost) clockBoostRate = rate; else clockNormalRate = rate;
        ClockActive(false);
        SetKeys();
    }

    // ============================================ detection / chase ============================================

    private static void SampleApproach()
    {
        if (!samplingApproach || enemy == null || cycle == null || config == null) return;
        double now = Now;
        Vector3 position = enemy.transform.position;
        if (lastSampleTime > 0d && now > lastSampleTime)
        {
            float dt = (float)(now - lastSampleTime);
            // The initial acceleration ramp and the final braking approach are excluded so the mean is the cruise speed.
            if (now - approachStart > 1d && enemy.DistanceToTarget > config.MeleeReleaseRange + 2f && dt < .25f)
            {
                float moved = FlatDistance(lastSamplePosition, position) / dt;
                if (cycle.IsAccelerating) { speedSumBoost += moved; speedCountBoost++; }
                else { speedSumNormal += moved; speedCountNormal++; }
            }
        }
        lastSampleTime = now;
        lastSamplePosition = position;
        approachDeviation = Mathf.Max(approachDeviation, PerpendicularDistance(position, approachA, approachB));
        approachArenaMax = Mathf.Max(approachArenaMax, Mathf.Max(Mathf.Abs(position.x), Mathf.Abs(position.z)));
    }

    // Keeps the encounter in the state the detection / chase trial measures: a live enemy walking in from its own
    // start point. This is not an assertion - the trial still has to prove the whole approach. Agent.Warp is the
    // engine's own teleport for a NavMeshAgent (the product uses the same call in EnemyController.Start), the enemy
    // stays in normal Chase, and the single frame the teleport skips is dropped from the cruise mean so a warp can
    // never be recorded as navigation.
    private static void HoldApproach()
    {
        if (enemy == null || agent == null || config == null) return;
        if (enemy.State == EnemyState.Dead || enemyHealth == null || enemyHealth.IsDead) return;
        if (!agent.enabled || !agent.isOnNavMesh) return;
        if (enemy.DistanceToTarget > HoldDistance) return;
        NavMeshHit snapped;
        Vector3 start = NavMesh.SamplePosition(approachA, out snapped, 1f, NavMesh.AllAreas) ? snapped.position : approachA;
        if (!agent.Warp(start)) return;
        lastSampleTime = 0d;
        lastSamplePosition = start;
    }

    private static IEnumerator ApproachTrial(string label, string nightShot)
    {
        activity = label + " detection / chase"; SetResult("RUNNING: " + activity);
        // The keep-away ends here: from this tick the enemy closes the arena under its own navigation. The distance
        // it starts from is asserted rather than assumed, so this trial can never again measure the tail of an
        // approach that already finished during the boot / T-isolation phase.
        holdingApproach = false;
        Require(enemy.DistanceToTarget > config.MeleeReleaseRange + 5f,
            label + ": the harness keep-away should hand this trial an enemy still far outside melee range, but it " +
            "starts at " + enemy.DistanceToTarget.ToString("F2") + " m (expected more than " +
            (config.MeleeReleaseRange + 5f).ToString("F2") + " m).");
        Require(enemy.TargetAcquired, label + ": the enemy never acquired the scene player.");
        Require(enemy.State == EnemyState.Chase, label + ": the enemy should be chasing but is " + enemy.State + ".");
        Require(enemy.DistanceToTarget <= config.DetectionRange,
            label + ": the player is inside the 60 m detection range at " + enemy.DistanceToTarget.ToString("F2") + " m.");
        Require(enemy.NavigationEnabled && agent.enabled && agent.isOnNavMesh && !agent.isStopped,
            label + ": the NavMeshAgent should be enabled, on the NavMesh and unpaused while chasing.");
        Require(enemy.AttackCount == 0,
            label + ": the enemy attacked " + enemy.AttackCount + " time(s) while the player was far outside melee range.");
        Pass(label + ": the player at " + enemy.DistanceToTarget.ToString("F2") + " m was detected and the enemy entered Chase with an " +
             "active NavMeshAgent; no attack fired at that range.");

        double start = Now, lastMove = Now;
        Vector3 last = enemy.transform.position;
        bool nightShotTaken = false;
        while (enemy.DistanceToTarget > config.MeleeReleaseRange && Now - start < 35)
        {
            if (FlatDistance(last, enemy.transform.position) > .05f) { last = enemy.transform.position; lastMove = Now; }
            else Require(Now - lastMove < 1.5,
                label + ": the enemy stalled for " + (Now - lastMove).ToString("F2") + " s at " + enemy.transform.position.ToString("F2") + " while chasing.");

            if (nightShot != null && !nightShotTaken && enemy.DistanceToTarget <= 5.5f)
            {
                nightShotTaken = true;
                yield return AimAtEnemy();
                Vector3 feet = enemy.transform.position;
                string path = Folder + "/" + nightShot;
                if (File.Exists(path)) File.Delete(path);
                ScreenCapture.CaptureScreenshot(path);
                yield return Wait(.45);
                // The readability sample is recorded as its own acceptance result and never aborts the run: the night
                // visual verdict and the behavioural trials that follow it are independent evidence. Its failure
                // still fails the whole run, because Finish() reports FAIL whenever a deferred failure was recorded.
                string context = "Level 02 night readability " + path + " (21:00, graybox enemy at " +
                                 enemy.DistanceToTarget.ToString("F1") + " m)";
                if (!File.Exists(path) || new FileInfo(path).Length <= 1000)
                {
                    Defer(context + ": the night evidence screenshot was not saved.");
                }
                else
                {
                    string nightFailure;
                    string nightReport = NightReadability(label, path, feet, out nightFailure);
                    if (nightFailure == null) Pass(context + ": " + nightReport + ".");
                    else Defer(context + ": " + nightFailure);
                }

                // The third readability criterion - the body reading lighter than what it is seen against by 0.02 -
                // is measured here rather than on the frame-wide box above, because that box is the projection of the
                // enemy's whole hit volume: its corners fall outside the mesh, it encloses the ground between the legs
                // and the interface crosshair is drawn inside it, so a mean over it mixes enemy, background and HUD.
                // This sample measures the enemy's own silhouette on a frame the interface is not drawn over, and
                // takes a second frame through the same mask with the body emission switched off as its control. It
                // is recorded as its own acceptance result and, like the frame-wide verdict, never aborts the run.
                string silhouetteShot = "Level02_Night_SilhouetteSample.png";
                string silhouetteFailure = null, silhouetteReport = null;
                yield return NightSilhouette(label, silhouetteShot,
                    (report, failure) => { silhouetteReport = report; silhouetteFailure = failure; });
                string silhouetteContext = "Level 02 night silhouette readability " + Folder + "/" + silhouetteShot +
                    " (21:00, enemy body silhouette at " + enemy.DistanceToTarget.ToString("F1") + " m)";
                if (silhouetteFailure != null) Defer(silhouetteContext + ": " + silhouetteFailure);
                else if (silhouetteReport == null) Defer(silhouetteContext + ": the night silhouette sample produced no measurement.");
                else Pass(silhouetteContext + ": " + silhouetteReport + ".");

                // NightSilhouette holds the enemy still for about a second to take its two frames, so the chase
                // stall watchdog restarts from the enemy's post-sample position: the harness's own pause must not be
                // reported as an enemy stall, and every metre the enemy still has to walk after it stays watched.
                last = enemy.transform.position;
                lastMove = Now;
            }
            yield return null;
        }
        samplingApproach = false;
        Require(enemy.DistanceToTarget <= config.MeleeReleaseRange,
            label + ": the enemy failed to close from 30 m to melee range within " + (Now - start).ToString("F2") + " s.");
        Require(approachArenaMax <= ArenaExtent,
            label + ": the enemy left the intended arena while chasing (max |x|,|z| = " + approachArenaMax.ToString("F2") + ").");
        Require(speedCountNormal >= 25 && speedCountBoost >= 25,
            label + ": too few cruise samples for a fair comparison (normal " + speedCountNormal + ", T " + speedCountBoost + ").");
        float cruiseNormal = (float)(speedSumNormal / speedCountNormal);
        float cruiseBoost = (float)(speedSumBoost / speedCountBoost);
        Require(Mathf.Abs(cruiseNormal - config.MoveSpeed) < .4f,
            label + ": measured enemy cruise speed " + cruiseNormal.ToString("F3") + " m/s, expected ~" + config.MoveSpeed.ToString("F2") + " m/s.");
        Require(Mathf.Abs(cruiseBoost - config.MoveSpeed) < .4f,
            label + ": measured enemy cruise speed with T held " + cruiseBoost.ToString("F3") + " m/s, expected ~" + config.MoveSpeed.ToString("F2") + " m/s.");
        Require(Mathf.Abs(cruiseNormal - cruiseBoost) < .35f,
            label + ": T changed the enemy NavMesh speed (" + cruiseNormal.ToString("F3") + " normal vs " + cruiseBoost.ToString("F3") + " m/s with T).");
        Require(approachDeviation > 1f,
            label + ": the enemy came within " + approachDeviation.ToString("F2") + " m of the straight spawn->player line, " +
            "which is not enough clearance to have gone around the baked cover.");
        Require(agent.isOnNavMesh && agent.remainingDistance >= 0f,
            label + ": the agent ended the approach off the NavMesh.");
        Pass(label + ": closed " + FlatDistance(approachA, approachB).ToString("F2") + " m to melee range in " +
             (Now - start).ToString("F2") + " s with a peak clearance of " + approachDeviation.ToString("F2") +
             " m around baked cover, a cruise speed of " + cruiseNormal.ToString("F3") + " m/s (" + cruiseBoost.ToString("F3") +
             " m/s with T) from " + speedCountNormal + "/" + speedCountBoost + " samples, never stalling more than 1.5 s and " +
             "never leaving the arena (max |x|,|z| = " + approachArenaMax.ToString("F2") + ").");
    }

    // ============================================ melee ============================================

    private static IEnumerator MeleeTrial(string label)
    {
        activity = label + " melee"; SetResult("RUNNING: " + activity);
        health.Heal(1000f);
        playerHealthSeq.Clear();
        Require(health.CurrentHealth == 100f && !health.IsDead, label + ": the player was not restored to 100 HP before the melee sequence.");

        double until = Now + 8;
        while (enemy.State != EnemyState.Attack && Now < until)
        {
            Require(enemy.AttackCount == 0,
                label + ": the enemy attacked " + enemy.AttackCount + " time(s) before entering melee range.");
            yield return null;
        }
        Require(enemy.State == EnemyState.Attack, label + ": the enemy never entered Attack (state " + enemy.State + ").");
        float entered = enemy.DistanceToTarget;
        Require(entered <= config.MeleeRange + .2f,
            label + ": attack stance began at " + entered.ToString("F3") + " m, beyond the 1.6 m melee range (limit 1.8 m).");
        Require(agent.isStopped, label + ": the agent should be held stopped inside melee range.");
        Require(enemy.HasLineOfSight, label + ": the enemy entered Attack without clear line of sight to the player.");
        Pass(label + ": the enemy entered Attack only at valid melee range (" + entered.ToString("F3") + " m) with clear line of sight.");

        int attacksBefore = enemy.AttackCount;
        int lastSeen = enemy.AttackCount;
        attackAngle = 0f;
        meleeMinDistance = float.MaxValue;
        until = Now + 8;
        while (playerHealthSeq.Count < 2 && Now < until)
        {
            // Closest stand-off observed across the whole exchange: a stopped agent must hold its distance
            // rather than creeping into the player while it attacks.
            meleeMinDistance = Mathf.Min(meleeMinDistance, enemy.DistanceToTarget);
            if (enemy.AttackCount != lastSeen)
            {
                lastSeen = enemy.AttackCount;
                attackAngle = Mathf.Max(attackAngle, Vector3.Angle(enemy.transform.forward, FlatTo(enemy.transform.position, health.transform.position)));
            }
            yield return null;
        }
        meleeStopDistance = enemy.DistanceToTarget;
        meleeMinDistance = Mathf.Min(meleeMinDistance, meleeStopDistance);
        Require(playerHealthSeq.Count >= 2,
            label + ": only " + playerHealthSeq.Count + " melee damage tick(s) arrived in 8 s (state " + enemy.State + ", distance " + meleeStopDistance.ToString("F2") + ").");
        Require(Mathf.Abs(100f - playerHealthSeq[0] - config.Damage) < .0001f &&
                Mathf.Abs(playerHealthSeq[0] - playerHealthSeq[1] - config.Damage) < .0001f,
            label + ": melee damage was not exactly 10 per hit (sequence " + Sequence() + ").");
        Require(enemy.AttackCount == attacksBefore + 2,
            label + ": two damage ticks should mean exactly two attack events, observed " + (enemy.AttackCount - attacksBefore) + ".");
        cooldownNormal = enemy.LastAttackInterval;
        Require(cooldownNormal >= .98 && cooldownNormal <= 1.25,
            label + ": melee attack cooldown measured " + cooldownNormal.ToString("F4") + " s, expected ~1.0 s.");
        // EnterAttack() calls SetAgentStopped(true), so the controller halts the agent wherever its ~0.2 s sense tick
        // first observed the player inside the melee range: it never repositions the agent to agent.stoppingDistance.
        // The stand-off is therefore bounded above by the melee range the attack gate itself uses, and below by one
        // sense tick of travel plus the agent's braking tail at the configured acceleration - both derived from the
        // approved EnemyConfig rather than pinned to 1.6 m, which the controller is not specified to hit exactly.
        float settleTail = config.MoveSpeed * config.MoveSpeed / (2f * Mathf.Max(1f, config.Acceleration));
        float settleFloor = config.MeleeRange - config.MoveSpeed * config.SenseInterval - settleTail;
        float settleCeiling = config.MeleeRange + .05f;
        Require(meleeStopDistance <= settleCeiling,
            label + ": the enemy settled at " + meleeStopDistance.ToString("F3") + " m, outside the " +
            config.MeleeRange.ToString("F2") + " m melee range its own attack gate uses.");
        Require(meleeStopDistance >= settleFloor && meleeMinDistance >= settleFloor,
            label + ": the enemy crowded the player at " + meleeMinDistance.ToString("F3") + " m (settled " +
            meleeStopDistance.ToString("F3") + " m), inside the " + settleFloor.ToString("F3") +
            " m floor implied by a " + config.SenseInterval.ToString("F2") + " s sense tick at " +
            config.MoveSpeed.ToString("F2") + " m/s with " + config.Acceleration.ToString("F0") + " m/s^2 braking.");
        Require(attackAngle <= config.AttackFacingTolerance + 3f,
            label + ": an attack fired at " + attackAngle.ToString("F1") + " deg off the facing tolerance of " + config.AttackFacingTolerance.ToString("F0") + " deg.");
        Require(hud.DisplayedHealth == "80 / 100",
            label + ": the HUD shows '" + hud.DisplayedHealth + "' after two melee hits, expected '80 / 100'.");
        Pass(label + ": melee health progression " + Sequence() + " (exactly 10 damage per hit) with " +
             (enemy.AttackCount - attacksBefore) + " attack events, cooldown " + cooldownNormal.ToString("F4") +
             " s, stand-off " + meleeStopDistance.ToString("F3") + " m within the " + config.MeleeRange.ToString("F2") +
             " m melee range (closest " + meleeMinDistance.ToString("F3") + " m, floor " + settleFloor.ToString("F3") +
             " m), facing " + attackAngle.ToString("F1") + " deg and HUD '80 / 100'.");
    }

    private static IEnumerator AttackCooldownBoost(string label)
    {
        int attacksBefore = enemy.AttackCount;
        float hpBefore = health.CurrentHealth;
        ClockActive(true);
        yield return EngageAcceleration(label);
        Require(cycle.IsAccelerating, label + ": T did not engage for the cooldown check.");
        double until = Now + 5;
        while (Now < until && enemy.AttackCount < attacksBefore + 2) yield return null;
        Require(enemy.AttackCount >= attacksBefore + 2,
            label + ": only " + (enemy.AttackCount - attacksBefore) + " attacks landed with T held (player " + health.CurrentHealth.ToString("F0") + " HP).");
        cooldownBoost = enemy.LastAttackInterval;
        Require(cooldownBoost >= .98 && cooldownBoost <= 1.25,
            label + ": melee cooldown with T held measured " + cooldownBoost.ToString("F4") + " s, expected ~1.0 s.");
        Require(Math.Abs(cooldownBoost - cooldownNormal) < .12,
            label + ": T changed the melee cadence (" + cooldownNormal.ToString("F4") + " normal vs " + cooldownBoost.ToString("F4") + " s with T).");
        int landed = Mathf.RoundToInt((hpBefore - health.CurrentHealth) / config.Damage);
        Pass(label + ": with T held the enemy landed " + (enemy.AttackCount - attacksBefore) + " attacks (" + landed +
             " damage ticks) on the same " + cooldownBoost.ToString("F4") + " s cooldown as the measured " +
             cooldownNormal.ToString("F4") + " s without T; the player went " + hpBefore.ToString("F0") + " -> " +
             health.CurrentHealth.ToString("F0") + " HP.");
        SetKeys();
        ClockActive(false);
    }

    private static IEnumerator LosTrial(string label)
    {
        activity = label + " line of sight"; SetResult("RUNNING: " + activity);
        int attacksBefore = enemy.AttackCount;
        float hpBefore = health.CurrentHealth;
        Vector3 eye = enemy.transform.position + Vector3.up * config.EyeHeight;
        Vector3 aim = health.transform.position + Vector3.up * config.TargetAimHeight;
        Vector3 direction = aim - eye;
        Require(direction.magnitude > .5f, label + ": the melee line-of-sight segment is only " + direction.magnitude.ToString("F3") + " m long.");
        float hpClear = health.CurrentHealth;
        double until = Now + 3;
        while (Now < until && health.CurrentHealth == hpClear) yield return null;
        Require(health.CurrentHealth == hpClear - config.Damage,
            label + ": the unobstructed melee case should have dealt exactly 10 damage; health went " + hpClear.ToString("F0") +
            " -> " + health.CurrentHealth.ToString("F0") + ".");
        Pass(label + ": clear line of sight with the player in range dealt exactly " + config.Damage.ToString("F0") +
             " damage (" + hpClear.ToString("F0") + " -> " + health.CurrentHealth.ToString("F0") + " HP).");

        // A thin validation-only slab laid across the eye->chest segment. It is a plain primitive on the World
        // layer, so the enemy's Default|World sight mask sees it, and it is far too thin to touch either capsule.
        blocker = Slab("Phase4_TEST_ONLY_Blocker", eye + direction * .5f, Quaternion.LookRotation(direction),
            new Vector3(1.4f, 2.2f, .1f));
        Physics.SyncTransforms();
        until = Now + 1;
        while (enemy.HasLineOfSight && Now < until) yield return null;
        Require(!enemy.HasLineOfSight,
            label + ": the obstructed case did not register; the enemy still reports line of sight through the blocker.");
        // The window starts only once the enemy's own sense tick has observed the obstruction, so a damage event
        // already in flight cannot be mistaken for a leak.
        yield return Wait(.3);
        int attacksBlocked = enemy.AttackCount;
        float hpBlocked = health.CurrentHealth;
        Require(enemy.State == EnemyState.Attack,
            label + ": the enemy should keep its attack stance inside the release range while obstructed, but is " + enemy.State + ".");
        double blockedUntil = Now + 1.8;
        while (Now < blockedUntil)
        {
            Require(health.CurrentHealth == hpBlocked,
                label + ": the player took damage through cover (" + hpBlocked.ToString("F0") + " -> " + health.CurrentHealth.ToString("F0") + " HP).");
            Require(enemy.AttackCount == attacksBlocked,
                label + ": an attack event fired through cover (" + attacksBlocked + " -> " + enemy.AttackCount + ").");
            yield return null;
        }
        Pass(label + ": with cover across the eye->chest line the player stayed at " + hpBlocked.ToString("F0") +
             " HP for 1.8 s (longer than the 1.0 s cooldown) and the enemy produced no attack event: no damage through cover.");

        UnityEngine.Object.Destroy(blocker);
        blocker = null;
        Physics.SyncTransforms();
        until = Now + 2.5;
        while (Now < until && health.CurrentHealth == hpBlocked) yield return null;
        Require(health.CurrentHealth == hpBlocked - config.Damage,
            label + ": damage did not resume after the obstruction was removed (health " + health.CurrentHealth.ToString("F0") + ").");
        Require(enemy.AttackCount > attacksBlocked, label + ": no new attack event after the obstruction was removed.");
        Require(enemy.HasLineOfSight, label + ": line of sight did not return after the obstruction was removed.");
        Pass(label + ": damage resumed at exactly " + config.Damage.ToString("F0") + " per hit once the line was clear again (" +
             hpBlocked.ToString("F0") + " -> " + health.CurrentHealth.ToString("F0") + " HP).");
        yield return Capture(label + "_Melee_ClearLOS.png");
    }

    private static IEnumerator OutOfRangeTrial(string label)
    {
        activity = label + " melee release"; SetResult("RUNNING: " + activity);
        int attacksBefore = enemy.AttackCount;
        float hpBefore = health.CurrentHealth;
        // The enemy stands off inside the southern half of the arena, so a 12 m retreat along its own facing
        // direction clamps against the boundary wall and leaves it only ~6 m to close - shorter than the trial's
        // own window at 3 m/s. Retreating toward the arena centre keeps a genuine 12 m separation inside the arena,
        // and the retreat point is snapped onto the baked NavMesh so the chase ends exactly as a real approach does.
        Vector3 centreward = FlatTo(enemy.transform.position, Vector3.zero);
        Vector3 direction = centreward.sqrMagnitude < 1f ? FlatTo(enemy.transform.position, health.transform.position) : centreward;
        if (direction.sqrMagnitude < .01f) direction = Vector3.forward;
        Vector3 away = enemy.transform.position + direction.normalized * 12f;
        away.x = Mathf.Clamp(away.x, -ArenaExtent + 1.5f, ArenaExtent - 1.5f);
        away.z = Mathf.Clamp(away.z, -ArenaExtent + 1.5f, ArenaExtent - 1.5f);
        away.y = Home().y;
        NavMeshHit stand;
        Require(NavMesh.SamplePosition(away, out stand, 3f, NavMesh.AllAreas),
            label + ": no baked NavMesh within 3 m of the 12 m retreat point " + away.ToString("F2") + ".");
        away = stand.position; away.y = Home().y;
        Teleport(away);
        yield return Wait(.45);
        float separation = enemy.DistanceToTarget;
        Require(separation > config.MeleeReleaseRange,
            label + ": the player should be beyond the release range but the enemy measures " + separation.ToString("F2") + " m.");
        Require(enemy.State == EnemyState.Chase,
            label + ": leaving melee range should drop the enemy straight back to Chase, but it is " + enemy.State + ".");
        Pass(label + ": retreating " + separation.ToString("F2") + " m out of reach returned the enemy to Chase within one " +
             "sense tick and suppressed damage at " + hpBefore.ToString("F0") + " HP.");

        // The enemy walks the player back down. The only attacks it may land are its own post-re-entry ones: the
        // attack gate uses the 2 m release range, so an attack event outside it - or any damage while the player is
        // out of reach - contradicts TickAttack.
        double until = Now + 8;
        int attacksSeen = attacksBefore;
        while (Now < until && enemy.State != EnemyState.Attack)
        {
            if (enemy.AttackCount != attacksSeen)
            {
                attacksSeen = enemy.AttackCount;
                Require(enemy.DistanceToTarget <= config.MeleeReleaseRange + .1f,
                    label + ": an attack event fired at " + enemy.DistanceToTarget.ToString("F2") + " m, beyond the " +
                    config.MeleeReleaseRange.ToString("F1") + " m melee release range.");
            }
            else Require(enemy.DistanceToTarget <= config.MeleeReleaseRange || health.CurrentHealth == hpBefore,
                label + ": the player took damage at " + enemy.DistanceToTarget.ToString("F2") + " m, beyond the " +
                config.MeleeReleaseRange.ToString("F1") + " m melee release range.");
            yield return null;
        }
        Require(enemy.State == EnemyState.Attack,
            label + ": the enemy did not close back into melee range within 8 s (state " + enemy.State + ", distance " +
            enemy.DistanceToTarget.ToString("F2") + " m).");
        Require(enemy.DistanceToTarget <= config.MeleeRange + .2f,
            label + ": the enemy re-entered Attack at " + enemy.DistanceToTarget.ToString("F2") + " m, beyond the " +
            config.MeleeRange.ToString("F1") + " m attack range.");
        Require(enemy.AttackCount >= attacksSeen, label + ": the attack count went backwards after re-entering reach.");
        Pass(label + ": the enemy re-engaged only after closing back inside the " + config.MeleeRange.ToString("F1") +
             " m attack range (" + enemy.DistanceToTarget.ToString("F2") + " m), and no attack event or damage landed " +
             "beyond the " + config.MeleeReleaseRange.ToString("F1") + " m release range while it closed the " +
             separation.ToString("F2") + " m gap.");
        SetKeys(); SetMouse(false);
    }

    // ============================================ player death / retry ============================================

    private static IEnumerator PlayerDeathTrial(string label, string screenshot)
    {
        activity = label + " player death/retry"; SetResult("RUNNING: " + activity);
        float hpBefore = health.CurrentHealth;
        Require(hpBefore > 0f && !health.IsDead, label + ": the player was already dead before the death trial.");
        playerDeathsObserved = 0; playerDeathsBefore = health.DeathCount;
        health.Died += OnPlayerDied;
        string scenePath = SceneManager.GetActiveScene().path;
        yield return BringToMelee(label);
        int attacksBefore = enemy.AttackCount;
        double until = Now + 30;
        while (!health.IsDead && Now < until) yield return null;
        Require(health.IsDead && health.CurrentHealth == 0f,
            label + ": enemy melee did not take the player from " + hpBefore.ToString("F0") + " HP to death within 30 s.");
        Require(health.DeathCount == playerDeathsBefore + 1 && playerDeathsObserved == 1,
            label + ": player death should fire exactly once (DeathCount " + health.DeathCount + ", events " + playerDeathsObserved + ").");
        Require(hud.DeathVisible && hud.DisplayedHealth == "0 / 100",
            label + ": the death overlay should be visible showing '0 / 100' but shows '" + hud.DisplayedHealth + "'.");
        Pass(label + ": " + (enemy.AttackCount - attacksBefore) + " enemy melee hits at 10 damage each took the player from " +
             hpBefore.ToString("F0") + " HP to 0; one death event and the death HUD were observed.");

        Vector3 position = body.transform.position;
        int shots = weapon.ShotsFired;
        // The clock is resumed here so the dead-input checks exercise the product's own gate (FpsInput.CanControl
        // is false while dead) rather than the harness's suspension.
        ClockActive(true);
        SetKeys(Key.W, Key.Space, Key.LeftShift, Key.T);
        SetMouse(true);
        yield return Wait(.3);
        Require(body.transform.position == position && weapon.ShotsFired == shots && !weapon.TryFire(),
            label + ": movement and shooting were not disabled while dead.");
        Require(!cycle.IsAccelerating, label + ": a held T accelerated the clock while dead.");
        yield return Capture(screenshot);

        // Freeze the authoritative clock so the retry can be compared against an exact session snapshot.
        ClockActive(false);
        double snapshot = owner.CurrentTime;
        Require(snapshot != 540d,
            label + ": the run must have advanced past 09:00 before the retry snapshot (clock " + snapshot.ToString("F3") + ").");

        GameObject oldPlayer = body.gameObject;
        GameObject oldEnemy = enemy.gameObject;
        health.Died -= OnPlayerDied;
        int beforeLoad = loads;
        SetKeys(Key.T, Key.R); SetMouse(true);
        yield return Until(() => loads > beforeLoad);
        yield return Wait(.35);
        Require(SceneManager.GetActiveScene().path == scenePath && oldPlayer == null && oldEnemy == null,
            label + ": R should reload only the current level and discard the old player and enemy instances.");
        Require(loadedMinutes == snapshot && owner.CurrentTime == snapshot && GameSession.Instance == owner,
            label + ": retry must preserve the exact session clock (" + snapshot.ToString("R") + " -> " + loadedMinutes.ToString("R") + ") on the same GameSession.");
        Require(loadedMinutes != 540d, label + ": retry reset the run to 09:00 (540) instead of preserving " + snapshot.ToString("R") + ".");
        Require(health.CurrentHealth == 100f && !health.IsDead && !hud.DeathVisible && hud.DisplayedHealth == "100 / 100",
            label + ": retry should restore the player at 100 HP with a live HUD (health " + health.CurrentHealth.ToString("F0") + ").");
        Counts();
        Require(enemyHealth.CurrentHealth == 75f && !enemyHealth.IsDead && enemy.State != EnemyState.Dead,
            label + ": exactly one fresh enemy instance at 75 HP should be restored (health " + enemyHealth.CurrentHealth.ToString("F0") + ").");
        ClockActive(true);
        Require(!cycle.IsAccelerating && weapon.ShotsFired == 0,
            label + ": held T or LMB auto-engaged through the reload.");
        Pass(label + ": R reloaded only the current level, destroyed the old player and enemy, restored 100 HP with one fresh " +
             "enemy at 75 HP and preserved the session clock at " + snapshot.ToString("R") + " (not reset to 09:00).");

        yield return EngageAcceleration(label);
        Require(cycle.IsAccelerating, label + ": a fresh T press did not resume acceleration after the retry.");
        SetKeys();
        yield return Wait(.2);
    }

    private static IEnumerator BringToMelee(string label)
    {
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector3 direction = FlatTo(enemy.transform.position, health.transform.position);
            if (direction.sqrMagnitude < .01f) direction = enemy.transform.forward;
            Vector3 spot = enemy.transform.position + direction.normalized * 1.3f;
            spot.x = Mathf.Clamp(spot.x, -ArenaExtent + 1.5f, ArenaExtent - 1.5f);
            spot.z = Mathf.Clamp(spot.z, -ArenaExtent + 1.5f, ArenaExtent - 1.5f);
            spot.y = enemy.transform.position.y + .05f;
            Teleport(spot);
            double until = Now + 6;
            while (enemy.State != EnemyState.Attack && Now < until) yield return null;
            if (enemy.State == EnemyState.Attack) yield break;
        }
        Require(false, label + ": the enemy could not be brought into melee attack range (state " + enemy.State + ", distance " +
            enemy.DistanceToTarget.ToString("F3") + " m).");
    }

    // ============================================ weapon vs BasicEnemy ============================================

    private static IEnumerator WeaponKillTrial(string label, string hitShot, string deadShot)
    {
        activity = label + " weapon vs enemy"; SetResult("RUNNING: " + activity);
        yield return BringToMelee(label);
        SetKeys(); SetMouse(false);
        yield return Wait(.2);
        yield return AimAtEnemy();
        Require(Mathf.Abs(weapon.Damage - 25f) < .001f && Mathf.Abs(weapon.FireInterval - .25f) < .001f,
            label + ": the Phase 3 weapon should still deal 25 damage every 0.25 s (damage " + weapon.Damage.ToString("F2") +
            ", interval " + weapon.FireInterval.ToString("F3") + ").");
        Require(enemyHealth.CurrentHealth == 75f && enemyHealth.Hits == 0 && !enemyHealth.IsDead,
            label + ": the enemy should start the weapon sequence at 75 HP with no hits (health " +
            enemyHealth.CurrentHealth.ToString("F0") + ", hits " + enemyHealth.Hits + ").");

        enemyDeathsObserved = 0;
        enemyHealth.Died += OnEnemyDied;

        // Hit 1 travels the real input path: a genuine LMB press through FpsInput and HitscanWeapon.Update.
        SetMouse(false);
        yield return Wait(.18);
        SetMouse(true);
        yield return Wait(.15);
        SetMouse(false);
        yield return Wait(.1);
        Require(enemyHealth.Hits == 1 && Mathf.Abs(enemyHealth.CurrentHealth - 50f) < .001f,
            label + ": the first LMB hit should leave 50 HP, observed " + enemyHealth.CurrentHealth.ToString("F0") +
            " HP after " + enemyHealth.Hits + " hit(s).");
        Require(weapon.LastHitCollider == enemyVolume,
            label + ": the hitscan should resolve on the enemy capsule but hit " +
            (weapon.LastHitCollider == null ? "nothing" : weapon.LastHitCollider.name) + ".");
        Pass(label + ": first weapon hit through the real LMB path took the enemy 75 -> 50 HP on its own capsule.");
        yield return Capture(hitShot);

        yield return AimAtEnemy();
        yield return Wait(.35);
        Require(weapon.TryFire(), label + ": the second shot did not fire (cooldown or dead player).");
        Require(enemyHealth.Hits == 2 && Mathf.Abs(enemyHealth.CurrentHealth - 25f) < .001f,
            label + ": the second hit should leave 25 HP, observed " + enemyHealth.CurrentHealth.ToString("F0") + " HP.");

        yield return AimAtEnemy();
        yield return Wait(.35);
        Require(weapon.TryFire(), label + ": the third shot did not fire.");
        Require(enemyHealth.Hits == 3 && enemyHealth.CurrentHealth == 0f && enemyHealth.IsDead,
            label + ": the third hit should kill the enemy, observed " + enemyHealth.CurrentHealth.ToString("F0") +
            " HP after " + enemyHealth.Hits + " hit(s).");
        Require(Mathf.Abs(enemyHealth.TotalDamage - 75f) < .001f && enemyHealth.DeathCount == 1 && enemyDeathsObserved == 1,
            label + ": exactly three hits totalling 75 damage should raise one death event (damage " + enemyHealth.TotalDamage.ToString("F0") +
            ", DeathCount " + enemyHealth.DeathCount + ", events " + enemyDeathsObserved + ").");
        Pass(label + ": weapon sequence 75 -> 50 -> 25 -> 0 over exactly three hits totalling 75 damage, with exactly one death event.");

        int attacksAtDeath = enemy.AttackCount;
        float hpAtDeath = health.CurrentHealth;
        yield return Wait(.4);
        int hitsAtDeath = enemyHealth.Hits;
        Require(weapon.TryFire(), label + ": the weapon stopped firing after the kill.");
        Require(enemyHealth.Hits == hitsAtDeath && enemyHealth.DeathCount == 1 && enemyHealth.CurrentHealth == 0f,
            label + ": a fourth hit damaged or re-killed the enemy (hits " + enemyHealth.Hits + ", deaths " + enemyHealth.DeathCount + ").");
        Require(enemy.State == EnemyState.Dead && !enemy.NavigationEnabled && !enemy.HitVolumeEnabled,
            label + ": post-death state should hold navigation and collision disabled (state " + enemy.State + ", nav " +
            enemy.NavigationEnabled + ", collider " + enemy.HitVolumeEnabled + ").");
        yield return Wait(1.1);
        Require(enemy.AttackCount == attacksAtDeath && health.CurrentHealth == hpAtDeath,
            label + ": the dead enemy kept attacking or damaging the player (attacks " + attacksAtDeath + " -> " +
            enemy.AttackCount + ", player " + hpAtDeath.ToString("F0") + " -> " + health.CurrentHealth.ToString("F0") + " HP).");
        Require(!enemy.VisualActive, label + ": the graybox visual should be hidden after the 0.75 s death delay.");
        RaycastHit probe;
        Require(!Physics.Raycast(enemy.transform.position + Vector3.up * 3f, Vector3.down, out probe, 6f,
                1 << LayerMask.NameToLayer("Enemy"), QueryTriggerInteraction.Ignore),
            label + ": the dead enemy still blocks gameplay rays");
        Require(errors.Count == 0, label + ": recurring errors appeared after the enemy died: " + string.Join(" | ", errors));
        enemyHealth.Died -= OnEnemyDied;
        Pass(label + ": post-death behaviour clean: attacks stopped, navigation and collision disabled, one death event, " +
             "no further player damage, the visual hidden after 0.75 s and no recurring exceptions.");
        if (deadShot != null) yield return Capture(deadShot);
    }

    // ============================================ night readability ============================================

    // Evaluates the two frame-wide parts of the night readability verdict (0.20 visible feature, 0.06 stand-out) on
    // the evidence screenshot. It never throws: it returns the measurement report when both thresholds are satisfied,
    // and otherwise returns null with the failure message in 'failure', so a visual verdict is recorded without
    // aborting the functional trials that follow it.
    //
    // The third threshold - the body reading lighter than what it is seen against by 0.02 - is NOT evaluated here. It
    // is evaluated by NightSilhouette, on a frame the interface is not drawn over and against the enemy's real
    // silhouette, because this method's box is the projection of the enemy's whole hit volume rather than the shape
    // the mesh covers: its corners project outside the mesh, it encloses the ground between the legs, and the
    // interface crosshair sits inside it, so a mean over that box is a mixture of enemy, background and HUD pixels.
    // These two frame-wide numbers and their thresholds are kept exactly as they were.
    private static string NightReadability(string label, string path, Vector3 feet, out string failure)
    {
        failure = null;
        // The sampling box is the projection of the enemy's whole hit volume (a 0.8 m wide, 1.8 m tall capsule),
        // instead of the feet->head line the first version used: a perspective projection collapses an upright line
        // onto a single pixel column, so a line-based box is zero pixels wide whenever the enemy stands straight in
        // front of the camera and cannot bound anything to sample. The capsule's two sphere centres plus its radius
        // give the silhouette the player actually sees, legs and head included.
        Vector3 centre = enemyVolume == null
            ? feet + Vector3.up * (EnemyVisualHeight * .5f)
            : enemyVolume.transform.TransformPoint(enemyVolume.center);
        float half = enemyVolume == null ? EnemyVisualHeight * .5f : Mathf.Max(.1f, enemyVolume.height * .5f - enemyVolume.radius);
        float radius = enemyVolume == null ? .35f : Mathf.Max(.1f, enemyVolume.radius);
        Vector3 low = new Vector3(centre.x - radius, centre.y - half - radius, centre.z - radius);
        Vector3 high = new Vector3(centre.x + radius, centre.y + half + radius, centre.z + radius);

        float minX = 1f, maxX = 0f, minY = 1f, maxY = 0f;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3((i & 1) == 0 ? low.x : high.x, (i & 2) == 0 ? low.y : high.y, (i & 4) == 0 ? low.z : high.z);
            Vector3 vp = camera.WorldToViewportPoint(corner);
            if (vp.z <= 0f) { failure = label + ": the enemy is behind the camera for the night readability sample."; return null; }
            minX = Mathf.Min(minX, vp.x); maxX = Mathf.Max(maxX, vp.x);
            minY = Mathf.Min(minY, vp.y); maxY = Mathf.Max(maxY, vp.y);
        }
        if (!(minX > .18f && maxX < .82f && minY > .12f && maxY < .92f))
        {
            failure = label + ": the enemy is not framed inside the viewport for the readability sample (x " + minX.ToString("F2") +
                ".." + maxX.ToString("F2") + ", y " + minY.ToString("F2") + ".." + maxY.ToString("F2") + ").";
            return null;
        }

        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!ImageConversion.LoadImage(tex, File.ReadAllBytes(path)))
        {
            Object.Destroy(tex);
            failure = label + ": could not decode " + path + " for luminance sampling.";
            return null;
        }
        int w = tex.width, h = tex.height;
        int left = Mathf.Clamp(Mathf.FloorToInt(minX * w), 0, w - 1), right = Mathf.Clamp(Mathf.CeilToInt(maxX * w), 0, w - 1);
        int top = Mathf.Clamp(Mathf.FloorToInt((1f - maxY) * h), 0, h - 1), bottom = Mathf.Clamp(Mathf.CeilToInt((1f - minY) * h), 0, h - 1);
        if (!(right - left >= 4 && bottom - top >= 4))
        {
            Object.Destroy(tex);
            failure = label + ": the enemy occupies too few pixels to sample (" + (right - left) + "x" + (bottom - top) + ").";
            return null;
        }

        float enemyMax = 0f, enemySum = 0f; int enemyCount = 0;
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            { float l = Luma(tex.GetPixel(x, y)); enemyMax = Mathf.Max(enemyMax, l); enemySum += l; enemyCount++; }
        float enemyMean = enemySum / enemyCount;

        int thickness = Mathf.Max(2, (right - left) / 4);
        float ringSum = 0f, ringMax = 0f; int ringCount = 0;
        for (int y = top; y <= bottom; y++)
        {
            for (int i = 1; i <= thickness; i++)
            {
                int lx = left - i, rx = right + i;
                if (lx >= 0) { float l = Luma(tex.GetPixel(lx, y)); ringSum += l; ringMax = Mathf.Max(ringMax, l); ringCount++; }
                if (rx < w) { float l = Luma(tex.GetPixel(rx, y)); ringSum += l; ringMax = Mathf.Max(ringMax, l); ringCount++; }
            }
        }
        for (int x = left; x <= right; x++)
        {
            for (int i = 1; i <= thickness; i++)
            {
                int ty = top - i, by = bottom + i;
                if (ty >= 0) { float l = Luma(tex.GetPixel(x, ty)); ringSum += l; ringMax = Mathf.Max(ringMax, l); ringCount++; }
                if (by < h) { float l = Luma(tex.GetPixel(x, by)); ringSum += l; ringMax = Mathf.Max(ringMax, l); ringCount++; }
            }
        }
        if (ringCount <= 0)
        {
            Object.Destroy(tex);
            failure = label + ": the night readability sample produced no surrounding ring.";
            return null;
        }
        float ringMean = ringSum / ringCount;
        float groundMax = PatchMax(tex, left, right, bottom + thickness, Mathf.Min(h - 1, bottom + thickness * 4));
        float sideMax = Mathf.Max(PatchMax(tex, Mathf.Max(0, left - thickness * 6), Mathf.Max(0, left - thickness), top, bottom),
                                  PatchMax(tex, Mathf.Min(w - 1, right + thickness), Mathf.Min(w - 1, right + thickness * 6), top, bottom));
        Object.Destroy(tex);

        string report = "enemy luminance mean " + enemyMean.ToString("F3") + " / max " + enemyMax.ToString("F3") +
            "; adjacent background mean " + ringMean.ToString("F3") + " / max " + ringMax.ToString("F3") +
            "; ground patch max " + groundMax.ToString("F3") + "; wall/pillar patch max " + sideMax.ToString("F3") +
            " (sampled " + (right - left) + "x" + (bottom - top) + " px in " + w + "x" + h + ")";
        if (!(enemyMax >= .20f))
        {
            failure = label + ": the enemy presents no clearly visible feature at 21:00 - " + report + ".";
            return null;
        }
        if (!(enemyMax - ringMean >= .06f))
        {
            failure = label + ": the enemy does not stand out from its immediate surroundings at 21:00 - " + report + ".";
            return null;
        }
        return report;
    }

    // Criterion 3 of the night readability verdict (the body has to read lighter than what it is seen against by
    // 0.020), measured on the enemy's real silhouette instead of a projected capsule box.
    //
    // It needs evidence the frame-wide check cannot give it: a frame the interface is not drawn over, and a pose the
    // enemy is not moving through while the captures are taken. The encounter is therefore held still for the length
    // of the sample and put back exactly as it was - same position, same state, same material assets - so the enemy
    // is never repositioned, only paused. The navigation sampling is suspended for the same window, because a frozen
    // enemy must not be recorded as a cruise-speed sample.
    //
    // The frame origin is this harness's own measurement, not an assumption: ScreenCapture frames come back with row
    // 0 holding the bottom of the picture, which was verified against this HUD's own anchors (its panels sit at the
    // top of the screen and land at the high rows, its centred crosshair lands at the centre rows) before this metric
    // was written. Mask row y and screen pixel y are therefore the same row.
    //
    // The body is measured only on pixels the enemy's own emissive mesh covers, the accent pieces are measured
    // separately and never folded into it, and the background is the band that begins outside the silhouette plus a
    // fixed margin. A second capture with the body material's _EMISSION keyword disabled - a reduction from the
    // shipped state, applied to a throwaway runtime instance, with no asset written - has to show the body sample
    // dropping while the background sample holds. That control is what makes the verdict evidence about the enemy
    // rather than an assertion about a rectangle.
    private static IEnumerator NightSilhouette(string label, string shot, Action<string, string> done)
    {
        if (camera == null || enemy == null || hud == null || agent == null)
        {
            done(null, label + ": the night silhouette sample needs the gameplay camera, the test enemy and its agent.");
            yield break;
        }

        const string bodyPath = "Assets/Game/Materials/Enemy_GrayboxBody.mat";
        const string accentPath = "Assets/Game/Materials/Enemy_GrayboxAccent.mat";
        string sample = Folder + "/" + shot;
        string control = Folder + "/" + System.IO.Path.GetFileNameWithoutExtension(shot) + "_EmissionOff.png";

        string failure = null;
        string report = null;
        NightSilhouetteSampler.Mask mask = null;
        NightSilhouetteSampler.Measurement masked = null, unlit = null;

        bool samplingWasOn = samplingApproach;
        samplingApproach = false;
        bool enemyWasEnabled = enemy.enabled;
        bool agentWasEnabled = agent.enabled;
        bool agentWasStopped = agent.isStopped;
        bool paused = agentWasEnabled && agent.isOnNavMesh;
        if (paused) agent.isStopped = true;
        enemy.enabled = false;
        // The crosshair and the clock are drawn over the middle of the view, which is where the enemy is; a body
        // sample that included them would be measuring the interface. The artifact screenshot still carries the HUD.
        // GameHud lives on the player and constructs GameHudCanvas BELOW itself in Awake, not above it.
        // Snapshot every owned canvas so nested HUD canvases are suppressed too, without disabling the player.
        Canvas[] hudCanvases = hud.GetComponentsInChildren<Canvas>(true);
        Require(hudCanvases.Length > 0, label + ": no child HUD canvas was found; refusing a HUD-contaminated sample.");
        bool[] canvasWasEnabled = hudCanvases.Select(c => c.enabled).ToArray();
        foreach (Canvas canvas in hudCanvases) canvas.enabled = false;

        List<Renderer> bodyRenderers = new List<Renderer>();
        List<Material> originals = new List<Material>();
        List<Material> instanced = new List<Material>();
        foreach (Renderer renderer in enemy.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
            if (NightSilhouetteSampler.Classify(renderer, bodyPath, accentPath) != NightSilhouetteSampler.Body) continue;
            bodyRenderers.Add(renderer);
            originals.Add(renderer.sharedMaterial);
        }

        try
        {
            yield return null;
            yield return null;
            Require(All<Canvas>().All(c => !c.isActiveAndEnabled),
                label + ": a canvas is still rendering during the quantitative silhouette sample.");
            yield return CaptureFile(sample);

            foreach (Renderer renderer in bodyRenderers)
            {
                Material instance = renderer.material;
                if (instance == null) continue;
                instance.DisableKeyword("_EMISSION");
                instanced.Add(instance);
            }
            if (instanced.Count == 0)
            {
                failure = label + ": none of the enemy's emissive body renderers could be instanced for the night " +
                    "silhouette emission control.";
            }
            else
            {
                yield return null;
                yield return CaptureFile(control);
            }
        }
        finally
        {
            for (int i = 0; i < bodyRenderers.Count; i++) if (bodyRenderers[i] != null) bodyRenderers[i].sharedMaterial = originals[i];
            for (int i = 0; i < instanced.Count; i++) if (instanced[i] != null) Object.Destroy(instanced[i]);
            for (int i = 0; i < hudCanvases.Length; i++)
                if (hudCanvases[i] != null) hudCanvases[i].enabled = canvasWasEnabled[i];
            enemy.enabled = enemyWasEnabled;
            if (paused) agent.isStopped = agentWasStopped;
            samplingApproach = samplingWasOn;
        }

        if (failure == null && !Saved(sample))
            failure = label + ": the night silhouette sample screenshot was not saved.";
        if (failure == null && !Saved(control))
            failure = label + ": the night silhouette emission control screenshot was not saved.";

        if (failure == null)
        {
            Texture2D frame = LoadFrame(sample);
            Texture2D off = LoadFrame(control);
            if (frame == null || off == null)
            {
                failure = label + ": the night silhouette sample frames could not be decoded.";
            }
            else
            {
                // Built after the throwaway instances were dropped, so the mask classifies the enemy's own renderers
                // by the material assets they ship with.
                mask = NightSilhouetteSampler.Build(enemy.gameObject, camera, frame.width, frame.height, bodyPath,
                    accentPath, SilhouetteMargin + SilhouetteBand + 1, out failure);
                if (mask != null && failure == null)
                {
                    masked = NightSilhouetteSampler.Measure(frame, mask, SilhouetteMargin, SilhouetteBand);
                    unlit = NightSilhouetteSampler.Measure(off, mask, SilhouetteMargin, SilhouetteBand);
                    if (!masked.ok) failure = label + ": " + masked.failure;
                    else if (!unlit.ok) failure = label + ": " + unlit.failure;
                    else if (masked.frameMax <= 0f && masked.backgroundMax <= 0f)
                        failure = label + ": the night silhouette sample captured a blank frame.";
                }

                if (failure == null && mask != null)
                {
                    string shape = "the mask covers " + mask.bodyPixels + " body px and " + mask.accentPixels +
                        " accent px in rows " + mask.minY + ".." + mask.maxY + " and columns " + mask.minX + ".." +
                        mask.maxX + " of the " + frame.width + "x" + frame.height + " frame";
                    // Evidence only: persist full-precision values from the unchanged sampler, including failed trials.
                    File.WriteAllText(sample + ".measurement.json", JsonUtility.ToJson(masked, true));
                    File.WriteAllText(control + ".measurement.json", JsonUtility.ToJson(unlit, true));
                    float bodyDrop = masked.bodyMean - unlit.bodyMean;
                    float backgroundDrop = masked.backgroundMean - unlit.backgroundMean;
                    string emission = "emission control (the same mask on a frame with _EMISSION disabled on runtime " +
                        "instances): body mean " + unlit.bodyMean.ToString("F3") + " (down " + bodyDrop.ToString("F3") +
                        "), accent mean " + unlit.accentMean.ToString("F3") + ", background mean " +
                        unlit.backgroundMean.ToString("F3") + " (down " + backgroundDrop.ToString("F3") + ")";
                    string verdict = "masked body mean - isolated background mean = " + masked.difference.ToString("F3") +
                        ", required >= 0.020";
                    // Physical precondition, not a readability threshold: switching the enemy's own emission off has to
                    // make the pixels this mask calls the body darker. If it does not, the sample is not the enemy.
                    if (!(bodyDrop > 0f))
                        failure = label + ": the night silhouette sample does not respond to the enemy's own emission, " +
                            "so the mask is not measuring the enemy body - " + shape + "; " + emission + ".";
                    else if (!(masked.difference >= .02f))
                        failure = label + ": the enemy body does not read lighter than the ground and background it is " +
                            "seen against at 21:00 - " + NightSilhouetteSampler.Describe(masked) + "; " + shape + "; " +
                            emission + "; " + verdict + ".";
                    else
                        report = NightSilhouetteSampler.Describe(masked) + "; " + shape + "; " + emission + "; " + verdict;
                }
                Object.Destroy(frame);
                Object.Destroy(off);
            }
        }

        if (failure != null) done(null, failure);
        else done(report, null);
    }

    // One screenshot request plus the wait for its file, which every capture in this harness needs; what a missing
    // file means is left to the caller, because a missing artifact and a missing measurement are different failures.
    private static IEnumerator CaptureFile(string path)
    {
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        yield return Wait(.45);
    }

    private static bool Saved(string path) { return File.Exists(path) && new FileInfo(path).Length > 1000; }

    private static Texture2D LoadFrame(string path)
    {
        Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (ImageConversion.LoadImage(tex, File.ReadAllBytes(path))) return tex;
        Object.Destroy(tex);
        return null;
    }

    private static float PatchMax(Texture2D tex, int x0, int x1, int y0, int y1)
    {
        float max = 0f;
        for (int y = Mathf.Clamp(y0, 0, tex.height - 1); y <= Mathf.Clamp(y1, 0, tex.height - 1); y++)
            for (int x = Mathf.Clamp(x0, 0, tex.width - 1); x <= Mathf.Clamp(x1, 0, tex.width - 1); x++)
                max = Mathf.Max(max, Luma(tex.GetPixel(x, y)));
        return max;
    }

    private static float Luma(Color c) { return .2126f * c.r + .7152f * c.g + .0722f * c.b; }

    // ============================================ counts / hud ============================================

    private static void Counts()
    {
        Require(Single<FpsInput>() == input && input.gameObject.scene == SceneManager.GetActiveScene(),
            "Exactly one scene-local player is expected.");
        Require(All<Camera>().Count(c => c.enabled) == 1 && Camera.main == camera,
            "Exactly one enabled gameplay camera is expected (Camera.main must be it).");
        Require(All<AudioListener>().Count(a => a.enabled) == 1, "Exactly one enabled AudioListener is expected.");
        Require(Resources.FindObjectsOfTypeAll<GameSession>().Count(s => s.gameObject.scene.IsValid()) == 1,
            "Exactly one GameSession instance is expected.");
        Require(All<EnemyController>().Length == 1 && All<EnemyHealth>().Length == 1,
            "Exactly one Phase 4 test enemy is expected per scene (controllers " + All<EnemyController>().Length +
            ", health components " + All<EnemyHealth>().Length + ").");
        Require(enemy.gameObject.name == "BasicEnemy_TestInstance" && enemy.transform.parent != null &&
                enemy.transform.parent.name == "Phase4TestEnemies",
            "The test enemy must be the installed instance under LevelRoot/Phase4TestEnemies.");
        var actions = (List<InputAction>)typeof(FpsInput).GetField("owned", Private).GetValue(input);
        Require(actions.Count == 8 && actions.All(a => a.enabled),
            "Exactly eight enabled owned input actions are expected (found " + actions.Count + ").");
        var clockAction = (InputAction)typeof(DayNightCycle).GetField("accelerateAction", Private).GetValue(cycle);
        Require(clockAction != null && !clockAction.enabled,
            "The clock's internal T listener must stay disabled while FpsInput owns acceleration.");
        // Unity auto-enables this project's Project-Wide Actions asset; Phase 4 must own isolated clones only.
        InputActionAsset source = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
        Require(source != null && source.actionMaps.SelectMany(m => m.actions).All(a => !actions.Contains(a) && a != clockAction),
            "Player and clock must own clones, never the shared source actions.");
        Pass("Runtime counts: one player, one enabled gameplay camera, one AudioListener, one GameSession, one Phase 4 test enemy " +
             "and eight owned input actions with no duplicate ownership.");
    }

    private static void CheckHud(double minutes, string state)
    {
        hud.RefreshClock();
        long value = (long)Math.Floor(minutes);
        string text = string.Format("{0:00}:{1:00}", (value / 60) % 24, value % 60);
        Require(hud.DisplayedClock == text && hud.DisplayedDayState == state,
            "HUD shows " + hud.DisplayedClock + "/" + hud.DisplayedDayState + ", expected " + text + "/" + state + ".");
    }

    // ============================================ input / camera plumbing ============================================

    private static IEnumerator Capture(string name)
    {
        hud.RefreshClock();
        string path = Folder + "/" + name;
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        yield return Wait(.45);
        Require(File.Exists(path) && new FileInfo(path).Length > 1000, "Game screenshot was not saved: " + path);
        Pass("Evidence " + path + " (" + cycle.VisualStateName + ", " + owner.CurrentTime.ToString("F1") + " min, player " +
             health.CurrentHealth.ToString("F0") + " HP).");
    }

    private static IEnumerator AimAtEnemy()
    {
        LookAt(enemy.transform.position + Vector3.up * config.TargetAimHeight);
        yield return null;
        LookAt(enemy.transform.position + Vector3.up * config.TargetAimHeight);
        yield return null;
    }

    private static void AimAwayFromEnemy()
    {
        Vector3 flat = FlatTo(enemy.transform.position, health.transform.position);
        if (flat.sqrMagnitude < .01f) flat = Vector3.forward;
        SetLook(Mathf.Atan2(-flat.x, -flat.z) * Mathf.Rad2Deg, -55f);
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
        Physics.SyncTransforms();
    }

    private static void Teleport(Vector3 position, float yaw = 0f)
    {
        body.enabled = false;
        body.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        typeof(FpsPlayerController).GetField("verticalSpeed", Private).SetValue(controller, 0f);
        typeof(FpsPlayerController).GetField("pitch", Private).SetValue(controller, 0f);
        Physics.SyncTransforms();
        body.enabled = true;
    }

    private static void SetKeys(params Key[] keys) { heldKeys = keys ?? new Key[0]; PushKeys(heldKeys); }

    private static void SetMouse(bool pressed, Vector2 delta = default(Vector2))
    { heldMouse = pressed; heldDelta = delta; PushMouse(); }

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
    private static void OnPlayerDied() { playerDeathsObserved++; }
    private static void OnEnemyDied() { enemyDeathsObserved++; }

    private static void OnPlayerHealthChanged(float current, float max) { playerHealthSeq.Add(current); }

    // A validation-only probe: a thin, unlit primitive slab on the World layer, destroyed again by the trial.
    private static GameObject Slab(string name, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        temporary.Add(go);
        go.name = name;
        go.layer = LayerMask.NameToLayer("World");
        go.transform.SetPositionAndRotation(position, rotation);
        go.transform.localScale = scale;
        Collider collider = go.GetComponent<Collider>();
        collider.isTrigger = false;
        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer != null) renderer.enabled = false;
        return go;
    }

    private static void ClearTemporary()
    {
        foreach (GameObject go in temporary) if (go != null) Object.Destroy(go);
        temporary.Clear();
        physics = null; blocker = null;
    }

    // ============================================ harness plumbing ============================================

    private static Func<bool> Wait(double seconds) { double end = Now + seconds; return () => Now >= end; }
    private static Func<bool> Until(Func<bool> predicate) { return predicate; }
    private static double Now { get { return Time.timeAsDouble; } }
    private static float FlatDistance(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }
    private static float HorizontalDistance(Vector3 a, Vector3 b) { return FlatDistance(a, b); }

    private static Vector3 FlatTo(Vector3 from, Vector3 to)
    { Vector3 flat = to - from; flat.y = 0f; return flat; }

    private static float PerpendicularDistance(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a; ab.y = 0f;
        Vector3 ap = point - a; ap.y = 0f;
        float length = ab.magnitude;
        if (length < .001f) return ap.magnitude;
        return Mathf.Abs(ab.x * ap.z - ab.z * ap.x) / length;
    }

    private static float PathLength(NavMeshPath path)
    {
        float total = 0f;
        for (int i = 1; i < path.corners.Length; i++) total += FlatDistance(path.corners[i - 1], path.corners[i]);
        return total;
    }

    private static bool Contained(NavMeshPath path)
    {
        for (int i = 0; i < path.corners.Length; i++)
            if (Mathf.Abs(path.corners[i].x) > ArenaExtent || Mathf.Abs(path.corners[i].z) > ArenaExtent) return false;
        return true;
    }

    private static string Sequence()
    {
        string text = "100";
        for (int i = 0; i < playerHealthSeq.Count; i++) text += " -> " + playerHealthSeq[i].ToString("F0");
        return text + " HP";
    }

    private static string Path(Transform t)
    {
        string path = t.name;
        while (t.parent != null) { t = t.parent; path = t.name + "/" + path; }
        return path;
    }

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

    // The run injects its own input, so an incidental Editor focus change must not silently stall a measurement.
    // Captured state is re-asserted, and one release frame rebuilds the press latches a recapture cleared.
    // SetClockSuspended also clears DayNightCycle's acceleration latch, so a window that resumes the clock
    // must release T for at least one frame before pressing it, and a redundant toggle can break a latch that
    // is already established. Tracking the harness's belief keeps the toggle a real transition.
    private static void ClockActive(bool active)
    {
        if (clockFrozen == !active) return;
        cycle.SetClockSuspended(!active);
        clockFrozen = !active;
    }

    // Scene entry replaces the clock presenter, so the harness's cached belief no longer describes the live object.
    private static void ResyncClock()
    {
        clockFrozen = true;
        if (cycle != null) cycle.SetClockSuspended(true);
    }

    // Holding T until the action latches is an input-protocol precondition, not a product claim. FpsInput demands a
    // fresh press after it recaptures the cursor (SetCursorCaptured re-arms requireBoostRelease) and DayNightCycle
    // arms its own release latch on every SetClockSuspended, and both the cursor latch and the Input System's device
    // state can be disturbed by an incidental Editor focus change, so a held T can stop latching for reasons that
    // have nothing to do with the clock. The helper re-establishes the precondition (re-focusing the Game View and
    // re-asserting the input devices as it goes) and, if it cannot, reports every gate it inspected instead of
    // blaming the product. Every caller still asserts what the clock then did, so no T assertion is relaxed.
    private static IEnumerator EngageAcceleration(string label, params Key[] extra)
    {
        FieldInfo accelerateField = typeof(FpsInput).GetField("accelerate", Private);
        InputAction accelerate = accelerateField == null ? null : accelerateField.GetValue(input) as InputAction;
        double until = Now + 6;
        int attempts = 0;
        string last = "no attempt was made";
        while (Now < until && !cycle.IsAccelerating)
        {
            attempts++;
            // An incidental focus change is the one thing the harness can repair instead of reporting: the run
            // injects its own input, so the Game View must be the focused window for T to be delivered at all.
            FocusGame();
            if (keyboard != null && keyboard.added && !keyboard.enabled) InputSystem.EnableDevice(keyboard);
            if (mouse != null && mouse.added && !mouse.enabled) InputSystem.EnableDevice(mouse);
            // A product-side suspension (the player's own death suspends the clock) would make every press
            // vacuous, so a running clock is re-asserted first; the release window below clears the latch it arms.
            clockFrozen = false;
            cycle.SetClockSuspended(false);
            SetKeys(extra);
            yield return Wait(.25);
            SetKeys(KeysWithT(extra));
            yield return Wait(.45);
            last = "T injected on the harness keyboard " + (keyboard != null && keyboard.added) +
                ", the product's accelerate action reads pressed " + (accelerate != null && accelerate.IsPressed()) +
                ", Keyboard.current T " + (Keyboard.current == null ? "has no device" : Keyboard.current.tKey.isPressed.ToString()) +
                ", captured " + input.CursorCaptured + ", CanControl " + input.CanControl +
                ", FpsInput.requireBoostRelease " + Flag(input, "requireBoostRelease") +
                ", FpsInput.hasFocus " + Flag(input, "hasFocus") +
                ", DayNightCycle.requireRelease " + Flag(cycle, "requireRelease") +
                ", DayNightCycle.externalHeld " + Flag(cycle, "externalHeld") +
                ", externalInput " + Flag(cycle, "externalInput") +
                ", hasFocus " + Flag(cycle, "hasFocus") + ", suspended " + Flag(cycle, "suspended") +
                ", player dead " + health.IsDead + ", frame " + Time.frameCount;
        }
        Require(cycle.IsAccelerating,
            label + ": T did not accelerate the authoritative clock within 6 s of repeated presses. Last attempt: " + last + ".");
        if (attempts > 1)
            Pass(label + ": holding T needed " + attempts + " press attempts to latch after an Editor input disturbance (" + last + ").");
    }

    // Reads a private field for the input-path diagnostics, so a stuck latch can be named instead of blamed.
    private static string Flag(object target, string name)
    {
        if (target == null) return "no instance";
        FieldInfo field = target.GetType().GetField(name, Private);
        return field == null ? "unknown" : "" + field.GetValue(target);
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

    private static bool Suspended()
    {
        FieldInfo field = typeof(DayNightCycle).GetField("suspended", Private);
        return field != null && (bool)field.GetValue(cycle);
    }

    // The run injects its own input, so an incidental Editor focus change must not silently stall a measurement.
    // Captured state is re-asserted, and one release frame rebuilds the press latches a recapture cleared.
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

    // Records an acceptance failure that must not stop the run. The comparison and its wording are unchanged; only
    // the consequence differs, because a night readability verdict and the behavioural verdicts that follow it are
    // independent evidence. The failure stays fatal to the final result: Finish() reports FAIL while it is set.
    private static void Defer(string message)
    {
        deferredFailures.Add("FAIL: " + message);
        checks.Add("FAIL: " + message);
        SetResult("RUNNING: " + activity + " (deferred readability failure recorded)");
    }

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
        string result = (deferredFailures.Count == 0 ? "PASS" : "FAIL - " + deferredFailures.Count +
                         " acceptance check(s) failed during the run") + "\n" + string.Join("\n", checks);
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

    // A Play Mode restart aborts the run without reaching Finish/Fail; persist what was already proven.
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
        running = false; samplingApproach = false; holdingApproach = false;
        EditorApplication.update -= Update;
        Application.logMessageReceived -= OnLog;
        stack.Clear(); pending = null;
        if (weapon != null) weapon.ShotFired -= OnShot;
        if (health != null) { health.Died -= OnPlayerDied; health.HealthChanged -= OnPlayerHealthChanged; }
        if (enemyHealth != null) enemyHealth.Died -= OnEnemyDied;
        if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
        if (mouse != null && mouse.added) InputSystem.RemoveDevice(mouse);
        keyboard = null; mouse = null;
        foreach (InputDevice device in suppressedDevices) if (device.added) InputSystem.EnableDevice(device);
        suppressedDevices.Clear();
        ClearTemporary();
    }
}
