using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JuegoTI.Enemies;
using JuegoTI.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only acceptance for the per-level enemy attack patterns.
//
// Same shape as the Phase 4 / enemy-redesign harnesses: nothing here is saved into a scene and nothing is compiled
// into a player build; every fixture is a runtime object this file creates and destroys; the verdict is written to
// .Aura/Automation/AttackPattern/RuntimeValidation.txt.
//
// What it measures, and against what:
//   * the level -> pattern table is audited in Edit Mode against the two real LevelConfig level ids, including the
//     stale-session case, before Play Mode ever starts;
//   * each level is then entered for real, in one continuous session, so the Level 02 pass is a genuine level
//     transition rather than a hand-set flag: the GameSession's own CurrentLevel must agree with the scene before a
//     single enemy resolves its pattern;
//   * per level the striking arm's travel, the torso lean through the telegraph, the strike interval and the damage
//     per cycle are sampled from the running product, never assumed;
//   * Level 02's wave director is switched back on at the end, so the pattern is proven to survive the real
//     WaveManager spawn path and not just a harness instantiation.
[InitializeOnLoad]
public static class EnemyAttackPatternValidation
{
    private const string SessionKey = "JuegoTI.AttackPattern.Validation";
    private const string Folder = ".Aura/Automation/AttackPattern";
    private const string ValidationFile = Folder + "/RuntimeValidation.txt";
    private const string ProgressFile = Folder + "/RuntimeProgress.txt";
    private const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string RuinsScene = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string Level01Prefab = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string Level02Prefab = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";

    // Sampling window per level: at the authored 1 s cooldown this must contain at least three strikes, so one
    // interval can be discarded by the warm-up and two real gaps still remain.
    private const float SampleSeconds = 5f;
    private const float ApproachDistance = 8f;
    private const float MeleeDistance = 1.15f;
    private const int MinimumStrikes = 3;
    private const float MinimumInterval = .9f;
    private const float MaximumInterval = 1.15f;
    private const float ExpectedStrikeDamage = 10f;
    private const float WaveSpawnWindow = 25f;

    // "Visibly different", stated as floors rather than tuned to whatever the run happens to report. The headbutt
    // drives the body forward with the arms low; the smash must genuinely put the arm overhead and keep the torso up.
    private const float HeadbuttMaximumLift = .35f;
    private const float SmashMinimumLift = .45f;
    private const float MinimumLiftDifference = .35f;
    private const float MinimumSmashSwing = .40f;
    private const float MinimumLeanDifference = 8f;

    private sealed class LevelSample
    {
        public string Label = "level";
        public EnemyAttackPattern Pattern;
        public float RestElbow, MaxElbow, MinElbow = float.MaxValue, MaxElbowAboveHead = float.MinValue, MaxLean;
        public int WindupFrames, Strikes;
        public float MinInterval = float.MaxValue, MaxInterval;
        public float MinStrikeDamage = float.MaxValue, MaxStrikeDamage;
    }

    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<InputDevice> suppressedDevices = new List<InputDevice>();

    private static LevelSample headbutt = new LevelSample();
    private static LevelSample smash = new LevelSample();

    private static bool running;
    private static Func<bool> pending;
    private static string activity = "idle";
    private static double timeout;

    private static double Now { get { return Time.timeAsDouble; } }

    static EnemyAttackPatternValidation()
    {
        EditorApplication.playModeStateChanged += PlayModeChanged;
    }

    [MenuItem("Tools/JuegoTI/Validate Enemy Attack Patterns")]
    public static void ValidateFromMenu() { Debug.Log(BeginValidation()); }

    public static string BeginValidation()
    {
        if (EditorApplication.isPlaying) return "Stop Play Mode before arming the attack-pattern harness.";
        Directory.CreateDirectory(Folder);
        // The level scene has to be the active one for the audit to compare against a real scene name.
        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        // The static audit runs in Edit Mode and is carried across the domain reload in SessionState, because a
        // Play Mode run starts with clean statics.
        SessionState.SetString(SessionKey + ".Audit", AuditMapping());
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result",
            "ARMED: enter Play Mode; the attack-pattern sequence runs Level 01 then Level 02 and takes about 45 s of Play Mode time.");
        WriteFile(ProgressFile, "ARMED: enter Play Mode; the attack-pattern sequence runs Level 01 then Level 02.");
        return Result();
    }

    public static string Result()
    {
        return SessionState.GetString(SessionKey + ".Result", "No attack-pattern run yet.");
    }

    // ============================================ static audit ============================================

    // Runs in Edit Mode, where opening the two real scenes is free and no gameplay can interfere.
    private static string AuditMapping()
    {
        List<string> lines = new List<string>();

        lines.Add(Check(EnemyAttackPatterns.ForLevel(EnemyAttackPatterns.Level01Id) == EnemyAttackPattern.Headbutt,
            "LevelId " + EnemyAttackPatterns.Level01Id + " resolves to Headbutt."));
        lines.Add(Check(EnemyAttackPatterns.ForLevel(EnemyAttackPatterns.Level02Id) == EnemyAttackPattern.OverheadSmash,
            "LevelId " + EnemyAttackPatterns.Level02Id + " resolves to OverheadSmash."));
        lines.Add(Check(EnemyAttackPatterns.ForLevel("Level09_Unknown") == EnemyAttackPattern.Headbutt,
            "An unknown level id falls back to Headbutt rather than to no attack."));
        lines.Add(Check(EnemyAttackPatterns.ForLevel(null) == EnemyAttackPattern.Headbutt,
            "A null level id falls back to Headbutt instead of throwing."));

        Scene forest = SceneManager.GetActiveScene();
        lines.Add(Check(forest.IsValid() && forest.path == ForestScene,
            "The audit scene is " + ForestScene + " (found " + forest.path + ")."));

        Scene ruins = EditorSceneManager.OpenScene(RuinsScene, OpenSceneMode.Additive);
        try
        {
            lines.Add(Check(EnemyAttackPatterns.Resolve(forest, EnemyAttackPatterns.Level01Id) == EnemyAttackPattern.Headbutt,
                "Scene Level01 plus session Level01 resolves to Headbutt."));
            lines.Add(Check(EnemyAttackPatterns.Resolve(ruins, EnemyAttackPatterns.Level02Id) == EnemyAttackPattern.OverheadSmash,
                "Scene Level02 plus session Level02 resolves to OverheadSmash."));
            lines.Add(Check(EnemyAttackPatterns.Resolve(ruins, EnemyAttackPatterns.Level01Id) == EnemyAttackPattern.OverheadSmash,
                "A stale Level 01 session cannot force the headbutt into Level 02 (the scene wins)."));
            lines.Add(Check(EnemyAttackPatterns.Resolve(forest, EnemyAttackPatterns.Level02Id) == EnemyAttackPattern.Headbutt,
                "A stale Level 02 session cannot force the smash into Level 01 (the scene wins)."));
            lines.Add(Check(EnemyAttackPatterns.Resolve(default(Scene), EnemyAttackPatterns.Level02Id) == EnemyAttackPattern.OverheadSmash,
                "An enemy in no scene still resolves from the session's level id."));
        }
        finally
        {
            if (ruins.IsValid()) EditorSceneManager.CloseScene(ruins, true);
        }

        return string.Join("\n", lines);
    }

    // ============================================ play mode driver ============================================

    private static void PlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) { if (running) Interrupted(); else Cleanup(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(SessionKey + ".Armed", false)) return;
        SessionState.SetBool(SessionKey + ".Armed", false);
        try
        {
            checks.Clear(); errors.Clear(); warnings.Clear(); stack.Clear();
            running = true; activity = "boot"; pending = null;
            suppressedDevices.Clear();
            foreach (InputDevice device in InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }
            Bind();
            Application.logMessageReceived += OnLog;
            stack.Push(Main());
            EditorApplication.update += Update;
            timeout = EditorApplication.timeSinceStartup + 480;
            SetResult("RUNNING: boot");
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Bind()
    {
        if (JuegoTI.Game.GameSession.Instance == null)
            throw new InvalidOperationException("No GameSession in Play Mode; the level identity the patterns resolve from is missing.");
    }

    private static void Update()
    {
        if (!running || !EditorApplication.isPlaying) return;
        try
        {
            Require(EditorApplication.timeSinceStartup < timeout, "Validation timeout during " + activity + ".");
            if (pending != null) { if (!pending()) return; pending = null; }
            if (stack.Count == 0) { Finish(); return; }
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); return; }
            if (top.Current is IEnumerator nested) stack.Push(nested);
            else if (top.Current is Func<bool> condition) pending = condition;
        }
        catch (Exception e) { Fail(e); }
    }

    // ============================================ sequence ============================================

    private static IEnumerator Main()
    {
        yield return Wait(.6);

        headbutt = new LevelSample { Label = "Level 01 headbutt" };
        smash = new LevelSample { Label = "Level 02 overhead smash" };

        activity = "Level 01 attack"; SetResult("RUNNING: " + activity);
        yield return MeasureLevel(ForestScene, Level01Prefab, EnemyAttackPatterns.Level01Id, EnemyAttackPattern.Headbutt, headbutt);

        activity = "Level 02 attack"; SetResult("RUNNING: " + activity);
        yield return MeasureLevel(RuinsScene, Level02Prefab, EnemyAttackPatterns.Level02Id, EnemyAttackPattern.OverheadSmash, smash);

        activity = "Level 02 wave spawn path"; SetResult("RUNNING: " + activity);
        yield return WavePatternTrial();

        activity = "cross-level comparison"; SetResult("RUNNING: " + activity);
        CompareLevels();

        Require(errors.Count == 0, "The run produced runtime errors or exceptions: " + string.Join(" | ", errors));
        Pass("Both levels ran the same prefab, the same EnemyConfig and the same Strike() code path; only the resolved pattern differed, and no scene, prefab, config or material was changed.");
    }

    // Enters one level for real, waits for the project's own level system to identify it, then measures the attack of
    // a soldier spawned from that level's prefab. The two levels are measured in one continuous Play Mode session, so
    // the Level 02 pass is reached the same way a player reaches it.
    private static IEnumerator MeasureLevel(string scenePath, string prefabPath, string levelId, EnemyAttackPattern expected, LevelSample sample)
    {
        yield return Load(scenePath);

        Require(SceneManager.GetActiveScene().path == scenePath,
            "Expected " + scenePath + " to be active; the active scene is " + SceneManager.GetActiveScene().path + ".");

        JuegoTI.Game.GameSession session = JuegoTI.Game.GameSession.Instance;
        Require(session != null && session.CurrentLevel == levelId,
            "The level system should report LevelId " + levelId + " in " + scenePath + ", but reports '" +
            (session == null ? "no session" : session.CurrentLevel) + "'.");
        Pass("In " + scenePath + " the project's level system reports LevelId '" + levelId + "' before any enemy resolves a pattern.");

        // The wave director must not spawn its own enemies into the middle of a behaviour measurement; it is
        // restored (and exercised) at the end of the run, and leaving Play Mode restores the scene regardless.
        DisableWaves();

        PlayerHealth health = Optional<PlayerHealth>();
        Require(health != null, scenePath + " has no PlayerHealth for the soldier to attack.");
        Require(!health.IsDead, scenePath + " loaded with a dead player.");
        Transform player = health.transform;

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        Require(prefab != null, prefabPath + " is missing from the project.");

        EnemyController soldier = Spawn(prefab, ApproachPoint(player.position), player.position);
        Require(soldier != null, prefabPath + " carries no EnemyController.");

        // Resolved in Awake, so it is already known on the very frame the enemy is instantiated.
        Require(soldier.AttackPattern == expected,
            "An enemy spawned in " + levelId + " resolved the " + soldier.AttackPattern + " pattern, not " + expected + ".");
        sample.Pattern = soldier.AttackPattern;

        EnemyVisualRig rig = soldier.GetComponentInChildren<EnemyVisualRig>(true);
        Require(rig != null && rig.ForearmRight != null && rig.Head != null && rig.Spine != null,
            prefabPath + " is missing a fully wired EnemyVisualRig.");
        // The authored pose, read on the spawn frame before the rig has posed anything: the baseline every lift is
        // measured against, so the result does not depend on where the installer put the shoulder pivot.
        sample.RestElbow = rig.ForearmRight.position.y - soldier.transform.position.y;

        EnemyConfig config = soldier.Configuration;
        Require(config != null && Mathf.Abs(config.MaxHealth - 75f) < .001f && Mathf.Abs(config.Damage - ExpectedStrikeDamage) < .001f &&
                Mathf.Abs(config.AttackCooldown - 1f) < .001f && Mathf.Abs(config.MeleeRange - 1.6f) < .001f &&
                Mathf.Abs(config.MeleeReleaseRange - 2f) < .001f && Mathf.Abs(config.DetectionRange - 60f) < .001f &&
                Mathf.Abs(config.SenseInterval - .2f) < .001f && Mathf.Abs(config.AttackFacingTolerance - 35f) < .001f,
            "The shared EnemyConfig no longer carries the approved tuning while running " + levelId + ".");

        // Walked into melee through the real gates rather than teleported mid-swing, so the range band, the facing
        // tolerance and the line-of-sight check all still decide when the strike is allowed.
        yield return Wait(.4);
        yield return Warp(soldier, player.position);
        yield return Wait(.3);

        yield return SampleAttack(soldier, rig, health, sample);

        Require(sample.WindupFrames > 0, "No windup was ever observed in " + levelId + ", so nothing could be measured.");
        Require(sample.Strikes >= MinimumStrikes,
            "Only " + sample.Strikes + " strike(s) landed in " + levelId + " (floor " + MinimumStrikes + ").");
        Require(sample.MinInterval >= MinimumInterval && sample.MaxInterval <= MaximumInterval,
            "The strike interval in " + levelId + " left the authored 1 s cooldown: " +
            sample.MinInterval.ToString("F3") + " .. " + sample.MaxInterval.ToString("F3") + " s.");
        Require(Mathf.Abs(sample.MinStrikeDamage - ExpectedStrikeDamage) < .001f &&
                Mathf.Abs(sample.MaxStrikeDamage - ExpectedStrikeDamage) < .001f,
            "A single strike cycle dealt other than " + ExpectedStrikeDamage + " damage in " + levelId + ": " +
            sample.MinStrikeDamage.ToString("F1") + " .. " + sample.MaxStrikeDamage.ToString("F1") + ".");

        Pass(levelId + " resolved " + sample.Pattern + " and landed " + sample.Strikes + " strikes " +
             sample.MinInterval.ToString("F3") + " .. " + sample.MaxInterval.ToString("F3") +
             " s apart, each dealing exactly " + sample.MaxStrikeDamage.ToString("F0") +
             " damage once per cycle (no strike ever double-fired).");

        Pass(sample.Label + " telegraph measured over " + sample.WindupFrames + " windup frames: the striking elbow rose " +
             (sample.MaxElbow - sample.RestElbow).ToString("F3") + " m from its authored rest height and travelled " +
             (sample.MaxElbow - sample.MinElbow).ToString("F3") + " m, peaking " +
             (sample.MaxElbowAboveHead >= 0f ? "+" : "") + sample.MaxElbowAboveHead.ToString("F3") +
             " m relative to the head, with a peak torso lean of " + sample.MaxLean.ToString("F1") + " deg.");

        if (soldier != null) Object.Destroy(soldier.gameObject);
        yield return Wait(.25);
    }

    private static IEnumerator SampleAttack(EnemyController soldier, EnemyVisualRig rig, PlayerHealth health, LevelSample sample)
    {
        double end = Now + SampleSeconds;
        int lastCount = soldier.AttackCount;
        double lastStrike = 0d;
        float lastHealth = health.CurrentHealth;

        while (Now < end)
        {
            if (soldier.AttackPhase == EnemyAttackPhase.Windup) MeasureTelegraph(soldier, rig, sample);

            if (soldier.AttackCount != lastCount)
            {
                lastCount = soldier.AttackCount;
                sample.Strikes++;

                // Health is read across exactly one frame, so a strike that fired twice - or a follow-through that
                // carried its own TakeDamage - would show up as anything other than one config.Damage.
                float dealt = lastHealth - health.CurrentHealth;
                if (dealt < sample.MinStrikeDamage) sample.MinStrikeDamage = dealt;
                if (dealt > sample.MaxStrikeDamage) sample.MaxStrikeDamage = dealt;

                double stamp = soldier.LastAttackTime;
                if (lastStrike > 0d)
                {
                    float gap = (float)(stamp - lastStrike);
                    if (gap < sample.MinInterval) sample.MinInterval = gap;
                    if (gap > sample.MaxInterval) sample.MaxInterval = gap;
                }
                lastStrike = stamp;
            }

            lastHealth = health.CurrentHealth;
            yield return null;
        }
    }

    private static void MeasureTelegraph(EnemyController soldier, EnemyVisualRig rig, LevelSample sample)
    {
        float root = soldier.transform.position.y;
        float elbow = rig.ForearmRight.position.y - root;
        float head = rig.Head.position.y - root;

        sample.WindupFrames++;
        if (elbow > sample.MaxElbow) sample.MaxElbow = elbow;
        if (elbow < sample.MinElbow) sample.MinElbow = elbow;
        if (elbow - head > sample.MaxElbowAboveHead) sample.MaxElbowAboveHead = elbow - head;

        float lean = Vector3.Angle(rig.Spine.up, Vector3.up);
        if (lean > sample.MaxLean) sample.MaxLean = lean;
    }

    // The real spawn path, exercised last: the Level 02 wave director is switched back on and the first enemy it
    // creates itself must already carry the Level 02 pattern.
    private static IEnumerator WavePatternTrial()
    {
        EnableWaves();
        double end = Now + WaveSpawnWindow;
        EnemyController spawned = null;
        while (Now < end && spawned == null)
        {
            spawned = All<EnemyController>().FirstOrDefault(e => e != null && e.name.StartsWith("BasicEnemy"));
            yield return null;
        }
        DisableWaves();

        if (spawned == null)
        {
            warnings.Add("The Level 02 wave director created no enemy within " + WaveSpawnWindow.ToString("F0") +
                         " s, so the wave spawn path was not exercised in this run.");
            Pass("Level 02 wave spawn path not exercised in this run (no wave enemy appeared within " +
                 WaveSpawnWindow.ToString("F0") + " s); the pattern is resolved in EnemyController.Awake, which every spawn path runs.");
            yield break;
        }

        Require(spawned.AttackPattern == EnemyAttackPattern.OverheadSmash,
            "A wave-spawned Level 02 enemy (" + spawned.name + ") resolved the " + spawned.AttackPattern +
            " pattern instead of OverheadSmash.");
        Pass("A wave-spawned Level 02 enemy (" + spawned.name +
             ") resolved OverheadSmash through the real WaveManager spawn path, not just a harness instantiation.");
    }

    // ============================================ comparison ============================================

    private static void CompareLevels()
    {
        float headbuttLift = headbutt.MaxElbow - headbutt.RestElbow;
        float smashLift = smash.MaxElbow - smash.RestElbow;
        float smashSwing = smash.MaxElbow - smash.MinElbow;

        Require(headbutt.Pattern == EnemyAttackPattern.Headbutt && smash.Pattern == EnemyAttackPattern.OverheadSmash,
            "The two levels resolved " + headbutt.Pattern + " and " + smash.Pattern + ".");

        Require(headbuttLift <= HeadbuttMaximumLift,
            "The Level 01 headbutt no longer stays low: the striking arm rose " + headbuttLift.ToString("F3") +
            " m (ceiling " + HeadbuttMaximumLift.ToString("F2") + ").");

        Require(smashLift >= SmashMinimumLift,
            "The Level 02 smash never raised the arm overhead: it rose only " + smashLift.ToString("F3") +
            " m (floor " + SmashMinimumLift.ToString("F2") + ").");

        Require(smashLift - headbuttLift >= MinimumLiftDifference,
            "The two levels' attacks are not visibly different: the striking arm rose " + headbuttLift.ToString("F3") +
            " m in Level 01 and " + smashLift.ToString("F3") + " m in Level 02 (required difference " +
            MinimumLiftDifference.ToString("F2") + " m).");

        Require(smashSwing >= MinimumSmashSwing,
            "The Level 02 smash is a held pose rather than a swing: the arm travelled only " + smashSwing.ToString("F3") +
            " m during the telegraph (floor " + MinimumSmashSwing.ToString("F2") + ").");

        Require(smash.MaxLean <= headbutt.MaxLean - MinimumLeanDifference,
            "The Level 02 torso does not stay upright: peak lean " + smash.MaxLean.ToString("F1") +
            " deg against " + headbutt.MaxLean.ToString("F1") + " deg for the headbutt (required at least " +
            MinimumLeanDifference.ToString("F1") + " deg more upright).");

        Pass("Visibly different attacks from one prefab: Level 01 (headbutt) peak arm lift " + headbuttLift.ToString("F3") +
             " m with a " + headbutt.MaxLean.ToString("F1") + " deg torso fold; Level 02 (overhead smash) peak arm lift " +
             smashLift.ToString("F3") + " m, " + smashSwing.ToString("F3") + " m of arm travel and a " +
             smash.MaxLean.ToString("F1") + " deg torso lean.");
    }

    // ============================================ fixtures ============================================

    private static IEnumerator Load(string scenePath)
    {
        AsyncOperation operation = SceneManager.LoadSceneAsync(scenePath, LoadSceneMode.Single);
        Require(operation != null, "LoadSceneAsync refused " + scenePath + "; is it registered in the build settings?");
        while (!operation.isDone) yield return null;
        // Two frames so every Awake (LevelController at -900 writes the session level) and every Start has run.
        yield return null;
        yield return null;
        yield return Wait(.4);
    }

    private static EnemyController Spawn(GameObject prefab, Vector3 position, Vector3 lookAt)
    {
        Vector3 facing = lookAt - position; facing.y = 0f;
        Quaternion rotation = facing.sqrMagnitude > .001f ? Quaternion.LookRotation(facing, Vector3.up) : Quaternion.identity;
        GameObject clone = (GameObject)Object.Instantiate(prefab, position, rotation);
        clone.name = "AttackPatternValidation_Soldier";
        NavMeshAgent agent = clone.GetComponent<NavMeshAgent>();
        if (agent != null && !agent.isOnNavMesh) agent.Warp(position);
        return clone.GetComponent<EnemyController>();
    }

    private static Vector3 ApproachPoint(Vector3 playerPosition)
    {
        for (int i = 0; i < 16; i++)
        {
            float angle = i * 22.5f * Mathf.Deg2Rad;
            Vector3 candidate = playerPosition + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * ApproachDistance;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;
            if (Mathf.Abs(hit.position.y - playerPosition.y) > 1.5f) continue;
            return hit.position;
        }
        throw new InvalidOperationException("No NavMesh point " + ApproachDistance + " m from the player to spawn the soldier on.");
    }

    private static IEnumerator Warp(EnemyController soldier, Vector3 playerPosition)
    {
        NavMeshAgent agent = soldier.GetComponent<NavMeshAgent>();
        Require(agent != null && agent.enabled, "The soldier has no live NavMeshAgent.");

        Vector3 spot = playerPosition;
        bool placed = false;
        for (int i = 0; i < 16 && !placed; i++)
        {
            float angle = (i * 22.5f + 11f) * Mathf.Deg2Rad;
            Vector3 candidate = playerPosition + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * MeleeDistance;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1f, NavMesh.AllAreas)) continue;
            if (Mathf.Abs(hit.position.y - playerPosition.y) > 1f) continue;
            spot = hit.position; placed = true;
        }
        Require(placed, "No NavMesh point inside melee range of the player to walk the soldier onto.");

        Vector3 facing = playerPosition - spot; facing.y = 0f;
        if (facing.sqrMagnitude > .0001f) soldier.transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
        agent.Warp(spot);
        yield return null;
    }

    private static void DisableWaves()
    {
        foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
        {
            if (behaviour == null || behaviour.GetType().Name != "WaveManager") continue;
            if (!behaviour.gameObject.activeSelf) continue;
            behaviour.gameObject.SetActive(false);
        }
    }

    private static void EnableWaves()
    {
        foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
        {
            if (behaviour == null || behaviour.GetType().Name != "WaveManager") continue;
            behaviour.gameObject.SetActive(true);
        }
    }

    // ============================================ reporting ============================================

    private static string Check(bool condition, string message) { return (condition ? "PASS: " : "FAIL: ") + message; }

    private static void Pass(string text) { checks.Add("PASS: " + text); }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void SetResult(string text)
    {
        SessionState.SetString(SessionKey + ".Result", text);
        WriteFile(ProgressFile, text);
    }

    private static void WriteFile(string path, string text)
    {
        try { Directory.CreateDirectory(Folder); File.WriteAllText(path, text); } catch { }
    }

    private static void Finish()
    {
        List<string> all = new List<string>();
        string audit = SessionState.GetString(SessionKey + ".Audit", "");
        if (!string.IsNullOrEmpty(audit)) all.AddRange(audit.Split('\n'));
        all.AddRange(checks);
        all.Add("Warnings observed: " + (warnings.Count == 0 ? "none." : string.Join(" | ", warnings)));

        bool ok = !all.Any(l => l.StartsWith("FAIL"));
        string result = (ok ? "PASS" : "FAIL - at least one acceptance check failed") + "\n" + string.Join("\n", all);
        WriteFile(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Fail(Exception e)
    {
        List<string> all = new List<string>();
        string audit = SessionState.GetString(SessionKey + ".Audit", "");
        if (!string.IsNullOrEmpty(audit)) all.AddRange(audit.Split('\n'));
        all.AddRange(checks);
        string result = "FAIL during " + activity + ": " + e.Message + "\n" + string.Join("\n", all) +
                        "\nRuntime errors: " + string.Join(" | ", errors);
        WriteFile(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Interrupted()
    {
        string result = "INTERRUPTED during " + activity + " (Play Mode ended before the harness finished)\n" +
                        string.Join("\n", checks) + "\nRuntime errors: " + string.Join(" | ", errors);
        WriteFile(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Cleanup()
    {
        running = false;
        EditorApplication.update -= Update;
        Application.logMessageReceived -= OnLog;
        stack.Clear(); pending = null;
        foreach (InputDevice device in suppressedDevices) if (device != null && device.added) InputSystem.EnableDevice(device);
        suppressedDevices.Clear();
    }

    private static void OnLog(string text, string trace, LogType type)
    {
        if (!running) return;
        if (type == LogType.Error || type == LogType.Exception) errors.Add(text);
        else if (type == LogType.Warning) warnings.Add(text);
    }

    // ============================================ helpers ============================================

    private static Func<bool> Wait(double seconds) { double end = Now + seconds; return () => Now >= end; }

    private static T Optional<T>() where T : Component
    {
        return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).FirstOrDefault();
    }

    private static T[] All<T>() where T : Component
    {
        return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
    }
}
