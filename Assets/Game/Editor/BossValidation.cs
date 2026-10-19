using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoTI.Enemies;
using JuegoTI.Player;
using JuegoTI.Portal;
using JuegoTI.UI;
using JuegoTI.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only acceptance harness for the boss encounter, the per-level boss prefabs and the boss health bar.
//
// Same shape as the Phase 4/5/6 and PortalVortex harnesses: nothing here is saved into a scene and nothing is
// compiled into a player build; every fixture is a runtime object this file creates; the verdict is written to
// .Aura/Automation/Boss/RuntimeValidation.txt.
//
// It answers the questions that cannot be settled by reading the code:
//   * does the boss actually join the configured wave, exactly once, with the authored identity and durability?
//   * does the top-centre bar appear for that boss only, follow its authoritative health, and disappear again
//     after the boss dies without ever tracking a regular enemy, a defeated boss or a boss from another scene?
//   * does the wave - and therefore the portal - still refuse to clear while the boss stands, and complete
//     normally once it is gone?
[InitializeOnLoad]
public static class BossValidation
{
    private const string SessionKey = "JuegoTI.Boss.Validation";
    private const string Folder = ".Aura/Automation/Boss";
    private const string ScreenshotFolder = Folder + "/Screenshots";
    private const string ValidationFile = Folder + "/RuntimeValidation.txt";
    private const string ProgressFile = Folder + "/RuntimeProgress.txt";

    private const string Level01Scene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string Level02Scene = "Assets/Scenes/Level02_CorruptedRuins.unity";

    // Authored numbers this run holds the project to.
    private const float RegularMaxHealth = 90f;
    private const int BossWave = 3;
    private const int FinalWaveEnemies = 7;      // 5 / 6 / 7
    private const int RegularEnemyTotal = 18;    // 5 + 6 + 7
    private const int MaxAlive = 7;

    private static readonly int[] ExpectedWaves = { 5, 6, 7 };
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    // ---- expectations for the armed scene -------------------------------------------------------------
    private static string scenePath = "";
    private static string expectedBossName = "";
    private static string expectedBossPrefab = "";
    private static float expectedBossHealth;
    private static int expectedTier;

    // ---- live references ------------------------------------------------------------------------------
    private static WaveManager waves;
    private static GameHud hud;
    private static PlayerHealth health;
    private static LevelPortal portal;
    private static FpsInput input;
    private static FpsPlayerController controller;
    private static CharacterController body;
    private static Camera camera;

    private static EnemyHealth boss;
    private static GameObject bossObject;
    private static int bossSpawnEvents;
    private static bool trackedARegularEnemy;

    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<InputDevice> suppressedDevices = new List<InputDevice>();

    // Enemies are swept the frame after they are first seen, so EnemyController always gets to start.
    private static readonly HashSet<EnemyHealth> seenEnemies = new HashSet<EnemyHealth>();

    private static bool running;
    private static Func<bool> pending;
    private static string activity = "idle";
    private static double timeout;

    private static double Now { get { return Time.timeAsDouble; } }

    static BossValidation()
    {
        EditorApplication.playModeStateChanged += PlayModeChanged;
    }

    [MenuItem("Tools/JuegoTI/Validate Boss Encounter")]
    public static void ValidateFromMenu() { Debug.Log(BeginValidation()); }

    public static string BeginValidation()
    {
        if (EditorApplication.isPlaying) return "Stop Play Mode before arming the boss harness.";

        Scene active = SceneManager.GetActiveScene();
        if (active.path != Level01Scene && active.path != Level02Scene)
            return "Open Level01_CursedForest or Level02_CorruptedRuins before arming the boss harness (active: " +
                   active.path + ").";

        scenePath = active.path;
        if (scenePath == Level01Scene)
        {
            expectedBossName = "GUARDIÁN DEL BOSQUE";
            expectedBossPrefab = "BasicEnemy_Level01_Boss";
            expectedBossHealth = 450f;
            expectedTier = 1;
        }
        else
        {
            expectedBossName = "CAMPEÓN DE LAS RUINAS";
            expectedBossPrefab = "BasicEnemy_Level02_Boss";
            expectedBossHealth = 650f;
            expectedTier = 2;
        }

        Directory.CreateDirectory(Folder);
        Directory.CreateDirectory(ScreenshotFolder);
        EditorSceneManager.SaveScene(active);

        SessionState.SetString(SessionKey + ".Audit", AuditAuthoring());
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result",
            "ARMED for " + Path.GetFileNameWithoutExtension(scenePath) + ": enter Play Mode.");
        WriteFile(ProgressFile, "ARMED for " + scenePath + "; the boss encounter run takes about 20 s of Play Mode time.");
        return Result();
    }

    public static string Result() { return SessionState.GetString(SessionKey + ".Result", "No boss run yet."); }

    // ============================================ edit-mode authoring audit ============================================

    private static string AuditAuthoring()
    {
        var lines = new List<string>();
        Scene scene = SceneManager.GetActiveScene();

        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (root == null) return "FAIL: LevelRoot is missing from " + scene.path + ".";

        var manager = root.GetComponentInChildren<WaveManager>(true);
        if (manager == null) return "FAIL: the scene has no WaveManager.";

        var so = new SerializedObject(manager);
        SerializedProperty waveProp = so.FindProperty("enemiesPerWave");
        int[] authored = new int[waveProp.arraySize];
        for (int i = 0; i < authored.Length; i++) authored[i] = waveProp.GetArrayElementAtIndex(i).intValue;

        lines.Add(Check(authored.SequenceEqual(ExpectedWaves),
            "Waves are authored as 5/6/7 (found " + string.Join("/", authored) + ")."));
        lines.Add(Check(manager.MaxSimultaneousAlive == MaxAlive,
            "maxSimultaneousAlive is " + MaxAlive + " (found " + manager.MaxSimultaneousAlive + ")."));
        lines.Add(Check(manager.HasBossConfigured, "The WaveManager has a boss prefab assigned."));
        lines.Add(Check(manager.BossWaveNumber == BossWave,
            "The boss joins wave " + BossWave + " (found " + manager.BossWaveNumber + ")."));
        lines.Add(Check(manager.TotalWaveCount == ExpectedWaves.Length,
            "The level still has " + ExpectedWaves.Length + " waves."));

        // Regular enemy durability comes from the one shared config.
        var regularPrefab = manager.EnemyPrefab;
        var regularHealth = regularPrefab != null ? regularPrefab.GetComponent<EnemyHealth>() : null;
        lines.Add(Check(regularHealth != null && regularHealth.Configuration != null &&
                        Mathf.Abs(regularHealth.Configuration.MaxHealth - RegularMaxHealth) < .01f,
            "Regular enemies share EnemyConfig_BasicEnemy at " + RegularMaxHealth + " HP (found " +
            (regularHealth != null && regularHealth.Configuration != null
                ? regularHealth.Configuration.MaxHealth.ToString("F0") + " on " + regularHealth.Configuration.name
                : "none") + ")."));

        // Boss prefab identity, durability and silhouette.
        var bossPrefab = manager.BossPrefab;
        lines.Add(Check(bossPrefab != null && bossPrefab.name == expectedBossPrefab,
            "The boss prefab is " + expectedBossPrefab + "."));
        if (bossPrefab == null) return string.Join("\n", lines);

        var marker = bossPrefab.GetComponent<EnemyBoss>();
        lines.Add(Check(marker != null, "The boss prefab carries an EnemyBoss marker."));
        if (marker == null) return string.Join("\n", lines);

        lines.Add(Check(marker.DisplayName == expectedBossName,
            "The boss presents itself as '" + expectedBossName + "' (found '" + marker.DisplayName + "')."));
        lines.Add(Check(marker.EncounterTier == expectedTier,
            "The boss encounter tier is " + expectedTier + " (found " + marker.EncounterTier + ")."));

        var bossHealth = bossPrefab.GetComponent<EnemyHealth>();
        var bossController = bossPrefab.GetComponent<EnemyController>();
        lines.Add(Check(bossHealth != null && bossHealth.Configuration != null &&
                        Mathf.Abs(bossHealth.Configuration.MaxHealth - expectedBossHealth) < .01f,
            "The boss has " + expectedBossHealth + " HP (found " +
            (bossHealth != null && bossHealth.Configuration != null
                ? bossHealth.Configuration.MaxHealth.ToString("F0") : "none") + ")."));
        lines.Add(Check(bossHealth != null && bossController != null &&
                        bossHealth.Configuration != null && bossController.Configuration == bossHealth.Configuration,
            "EnemyHealth and EnemyController read the same boss config (one source of truth)."));
        lines.Add(Check(bossHealth != null && bossHealth.Configuration != null &&
                        Mathf.Abs(bossHealth.Configuration.MeleeRange - 1.6f) > .3f,
            "The boss reaches further than the regular enemy (" +
            (bossHealth != null && bossHealth.Configuration != null
                ? bossHealth.Configuration.MeleeRange.ToString("F1") + " m vs 1.6 m)" : "unknown") + "."));
        lines.Add(Check(bossHealth != null && bossHealth.Configuration != null &&
                        Mathf.Abs(bossHealth.Configuration.Damage - 10f) < .01f &&
                        Mathf.Abs(bossHealth.Configuration.AttackCooldown - 1f) < .01f &&
                        Mathf.Abs(bossHealth.Configuration.MoveSpeed - 3f) < .01f,
            "Boss damage, cadence and speed are unchanged at 10 / 1 s / 3."));

        Transform visual = FindDeep(bossPrefab.transform, "Visual");
        lines.Add(Check(visual != null && visual.localScale.x > 1.2f,
            "The boss silhouette is scaled up (Visual scale " + (visual != null ? visual.localScale.ToString("0.00") : "none") + ")."));

        var capsule = bossPrefab.GetComponent<CapsuleCollider>();
        lines.Add(Check(capsule != null && capsule.height > 2.2f && capsule.radius > .5f,
            "The boss capsule grew with it (r " + (capsule != null ? capsule.radius.ToString("0.00") : "?") +
            ", h " + (capsule != null ? capsule.height.ToString("0.00") : "?") + ")."));

        if (visual != null)
        {
            var renderers = visual.GetComponentsInChildren<MeshRenderer>(true);
            var materials = new HashSet<string>(renderers
                .Where(r => r.sharedMaterial != null).Select(r => r.sharedMaterial.name));
            lines.Add(Check(materials.Count >= 4 && materials.All(m => m.StartsWith("Boss")),
                "The boss wears only its own materials (" + string.Join(", ", materials) + ")."));
            lines.Add(Check(visual.GetComponentsInChildren<Collider>(true).Length == 0,
                "No visual part of the boss carries a collider, so it has one hit box."));
            int details = visual.GetComponentsInChildren<Transform>(true).Count(t => t.name.StartsWith("Boss"));
            lines.Add(Check(details >= 8, "The boss has its authored silhouette parts (" + details + " found)."));
        }

        // Existing systems untouched.
        var hudComponent = root.GetComponentInChildren<GameHud>(true);
        if (scenePath == Level01Scene)
        {
            lines.Add(Check(hudComponent != null && hudComponent.Portal != null &&
                            hudComponent.Portal.LockedVisual != null && hudComponent.Portal.LockedVisual.activeSelf,
                "The portal is still authored locked, exactly as the previous feature set left it."));
        }
        else
        {
            lines.Add(Check(hudComponent != null && hudComponent.FinalLevel,
                "Level 02 is still marked as the final level."));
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
            checks.Clear(); errors.Clear(); warnings.Clear(); stack.Clear(); suppressedDevices.Clear();
            boss = null; bossObject = null; bossSpawnEvents = 0; trackedARegularEnemy = false;
            seenEnemies.Clear();
            running = true; activity = "boot"; pending = null;

            foreach (InputDevice device in InputSystem.devices
                         .Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }

            Bind();
            Application.logMessageReceived += OnLog;
            stack.Push(Main());
            EditorApplication.update += Update;
            timeout = EditorApplication.timeSinceStartup + 300;
            SetResult("RUNNING: boot");
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Bind()
    {
        Scene scene = SceneManager.GetActiveScene();
        Require(scene.path == scenePath, "the armed scene is " + scenePath + " but " + scene.path + " is playing.");

        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        Require(root != null, "LevelRoot is missing.");

        waves = root.GetComponentInChildren<WaveManager>(true);
        Require(waves != null, "the scene has no WaveManager.");

        hud = root.GetComponentInChildren<GameHud>(true);
        Require(hud != null, "the scene has no GameHud.");

        health = root.GetComponentInChildren<PlayerHealth>(true);
        input = root.GetComponentInChildren<FpsInput>(true);
        controller = input != null ? input.GetComponent<FpsPlayerController>() : null;
        body = input != null ? input.GetComponent<CharacterController>() : null;
        camera = input != null ? input.GetComponentInChildren<Camera>() : null;

        Transform portalTransform = root.transform.Find("Portal");
        portal = portalTransform != null ? portalTransform.GetComponent<LevelPortal>() : null;

        waves.OnBossSpawned += _ => bossSpawnEvents++;
    }

    private static void Update()
    {
        if (!running || !EditorApplication.isPlaying) return;
        try
        {
            Require(EditorApplication.timeSinceStartup < timeout, "Validation timeout during " + activity + ".");
            if (health != null && health.CurrentHealth < health.MaxHealth) health.Heal(1000f);   // never die mid-run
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
        yield return Wait(.8);

        activity = "wave director sanity"; SetResult("RUNNING: " + activity);
        WaveDirectorTrial();

        activity = "boss joins its wave"; SetResult("RUNNING: " + activity);
        yield return BossSpawnTrial();

        activity = "boss bar appears"; SetResult("RUNNING: " + activity);
        yield return BarAppearsTrial();

        activity = "boss bar follows health"; SetResult("RUNNING: " + activity);
        yield return BarFollowsHealthTrial();

        activity = "bar never binds a regular enemy"; SetResult("RUNNING: " + activity);
        BarIsolationTrial();

        activity = "boss defeat drains and hides the bar"; SetResult("RUNNING: " + activity);
        yield return BarDrainsTrial();

        activity = "no resurrection"; SetResult("RUNNING: " + activity);
        yield return NoResurrectionTrial();

        activity = "wave and portal completion"; SetResult("RUNNING: " + activity);
        yield return CompletionTrial();

        Require(errors.Count == 0, "The run produced runtime errors or exceptions: " + string.Join(" | ", errors));
        Pass("No runtime errors or exceptions. Time.timeScale stayed " + Time.timeScale.ToString("R") + ".");
    }

    // ------------------------------------------------------------------ trials

    private static void WaveDirectorTrial()
    {
        Require(waves != null, "no WaveManager");
        Require(!waves.StartupFailed, "the wave director failed to start.");
        Require(waves.MaxSimultaneousAlive == MaxAlive, "maxSimultaneousAlive is " + waves.MaxSimultaneousAlive + ".");
        Require(waves.TotalWaveCount == ExpectedWaves.Length, "the level has " + waves.TotalWaveCount + " waves.");
        for (int i = 0; i < waves.EnemiesPerWave.Count; i++)
            Require(waves.EnemiesPerWave[i] == ExpectedWaves[i], "wave " + (i + 1) + " is " + waves.EnemiesPerWave[i] + ".");
        Require(waves.HasBossConfigured, "the WaveManager has no boss prefab.");
        Require(waves.BossWaveNumber == BossWave, "the boss wave is " + waves.BossWaveNumber + ".");
        Require(!waves.BossSpawned, "a boss was already spawned before the run started.");
        Require(hud != null && !hud.BossBarVisible, "the boss bar is visible before any boss exists.");
        Require(hud != null && hud.TrackedBoss == null, "the boss bar is tracking something before any boss exists.");
        Pass("Wave director reports waves 5/6/7, maxAlive 7, boss on wave 3, and no boss or bar yet.");

        // Fixture only: collapse the authored pacing so the boss wave arrives in about a second instead of
        // half a minute. Nothing here is saved; the scene keeps its authored delays.
        SetPrivateField(waves, "spawnDelay", .05f);
        SetPrivateField(waves, "interWaveDelay", .05f);
        Pass("Fixture: spawn/inter-wave delays collapsed to 0.05 s for this run only (not saved).");
    }

    private static IEnumerator BossSpawnTrial()
    {
        // Fast-forward: kill every regular enemy the instant it appears, and watch the bar the whole time.
        double deadline = Now + 30;
        while (!waves.BossSpawned && Now < deadline)
        {
            SweepRegulars();
            bool barBoundRegular = hud != null && hud.TrackedBoss != null && (bossObject == null ||
                                   hud.TrackedBoss.gameObject != bossObject);
            if (barBoundRegular) trackedARegularEnemy = true;
            yield return null;
        }

        Require(waves.BossSpawned, "the boss never spawned on wave " + waves.CurrentWaveNumber + ".");
        Require(bossSpawnEvents == 1, "OnBossSpawned fired " + bossSpawnEvents + " times instead of once.");
        Require(waves.CurrentWaveNumber == BossWave, "the boss spawned on wave " + waves.CurrentWaveNumber + ".");

        bossObject = Object.FindObjectsByType<EnemyBoss>(FindObjectsSortMode.None)
            .Select(b => b.gameObject)
            .FirstOrDefault(go => go.scene == SceneManager.GetActiveScene());
        Require(bossObject != null, "no boss instance exists in the active scene after the spawn.");

        boss = bossObject.GetComponent<EnemyHealth>();
        Require(boss != null, "the spawned boss has no EnemyHealth.");

        var marker = bossObject.GetComponent<EnemyBoss>();
        Require(marker != null, "the spawned boss has no EnemyBoss marker.");
        Require(marker.DisplayName == expectedBossName, "the spawned boss is called '" + marker.DisplayName + "'.");
        Require(marker.EncounterTier == expectedTier, "the spawned boss tier is " + marker.EncounterTier + ".");
        Require(Mathf.Abs(boss.MaxHealth - expectedBossHealth) < .01f,
            "the spawned boss has " + boss.MaxHealth.ToString("F0") + " HP instead of " + expectedBossHealth + ".");
        Require(bossObject.name == "Boss_" + expectedBossName.Replace(' ', '_'),
            "the spawned boss object is named '" + bossObject.name + "'.");
        Require(waves.Boss == boss, "the WaveManager is not tracking the spawned boss.");
        Require(waves.AliveEnemies.Contains(boss), "the boss is not counted among the wave's living enemies.");

        var others = Object.FindObjectsByType<EnemyBoss>(FindObjectsSortMode.None);
        Require(others.Length == 1, "the scene holds " + others.Length + " bosses instead of one.");
        Require(EnemyBoss.RegisteredCount == 1, "the boss registry holds " + EnemyBoss.RegisteredCount + " entries.");
        Require(EnemyBoss.Current == marker, "EnemyBoss.Current is not the spawned boss.");

        Pass("Exactly one boss ('" + expectedBossName + "', " + expectedBossHealth.ToString("F0") +
             " HP) joined wave 3 once, is registered, and is counted as a living wave enemy.");
        Pass("The wave has not cleared while the boss stands (alive " + waves.EnemiesAlive + ", spawned " +
             waves.CurrentWaveSpawnedCount + "/" + waves.CurrentWaveTargetCount + ").");
    }

    private static IEnumerator BarAppearsTrial()
    {
        yield return Wait(.5);
        Require(hud.TrackedBoss != null, "the bar did not bind the boss.");
        Require(hud.TrackedBoss.gameObject == bossObject, "the bar bound something other than the boss.");
        Require(hud.TrackedBossHealth == boss, "the bar is not reading the boss's EnemyHealth.");
        Require(hud.BossBarVisible, "the boss bar is not visible while the boss is alive.");
        Require(hud.DisplayedBossName == expectedBossName,
            "the bar shows '" + hud.DisplayedBossName + "' instead of '" + expectedBossName + "'.");
        Require(hud.DisplayedBossPercent == "100%", "the bar shows '" + hud.DisplayedBossPercent + "' at full health.");
        Require(Mathf.Abs(hud.BossBarFraction - 1f) < .01f, "the bar fill is " + hud.BossBarFraction.ToString("F3") + " at full health.");
        Require(Mathf.Abs(hud.BossTargetFraction - 1f) < .001f, "the bar target is " + hud.BossTargetFraction.ToString("F3") + ".");
        Require(ColorDistance(hud.BossBarColor, new Color(.86f, .20f, .30f)) < .12f,
            "the bar is not in its boss accent colour (" + hud.BossBarColor + ").");
        Require(BossPanelCount() == 1, "the HUD holds " + BossPanelCount() + " boss panels instead of one.");

        yield return Capture("Boss_Bar_" + LevelTag() + ".png", "boss alive with the top-centre bar at full health");
        Pass("The single boss bar appeared, bound to the boss only, showing '" + hud.DisplayedBossName + "' at 100%.");
    }

    private static IEnumerator BarFollowsHealthTrial()
    {
        float before = boss.CurrentHealth;
        boss.TakeDamage(25f);
        Require(Mathf.Abs(boss.CurrentHealth - (before - 25f)) < .01f, "the boss did not take 25 damage.");

        yield return Wait(.45);

        string afterHit = Mathf.CeilToInt((before - 25f) / expectedBossHealth * 100f) + "%";
        Require(hud.DisplayedBossPercent == afterHit,
            "the bar shows '" + hud.DisplayedBossPercent + "' after one 25-damage hit on " +
            expectedBossHealth.ToString("F0") + " HP instead of '" + afterHit + "'.");
        Require(Mathf.Abs(hud.BossTargetFraction - (before - 25f) / expectedBossHealth) < .002f,
            "the bar target is " + hud.BossTargetFraction.ToString("F4") + " instead of " +
            ((before - 25f) / expectedBossHealth).ToString("F4") + ".");
        Require(Mathf.Abs(hud.BossBarFraction - hud.BossTargetFraction) < .01f,
            "the bar fill (" + hud.BossBarFraction.ToString("F4") + ") did not settle on the target (" +
            hud.BossTargetFraction.ToString("F4") + ").");
        Require(hud.BossBarVisible, "the boss bar vanished after a hit.");

        // Drain the boss to a sliver so the low-health palette can be observed, without killing it.
        boss.TakeDamage(boss.CurrentHealth - 60f);
        yield return Wait(.45);
        Require(hud.BossBarVisible, "the boss bar vanished near death.");
        string sliverPercent = Mathf.CeilToInt(60f / expectedBossHealth * 100f) + "%";
        Require(hud.DisplayedBossPercent == sliverPercent,
            "the bar shows '" + hud.DisplayedBossPercent + "' at 60 HP on " + expectedBossHealth.ToString("F0") +
            " HP instead of '" + sliverPercent + "'.");
        Require(ColorDistance(hud.BossBarColor, new Color(1f, .38f, .18f)) < .12f,
            "the bar did not switch to its low-health colour (" + hud.BossBarColor + ").");

        Pass("The bar followed the boss's authoritative health (100% -> " + afterHit + " -> " + sliverPercent +
             ") and switched to its low palette.");
    }

    private static void BarIsolationTrial()
    {
        Require(!trackedARegularEnemy, "the bar bound a regular enemy at some point during the run.");

        var regulars = Object.FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None)
            .Where(h => h != null && h.gameObject.scene == SceneManager.GetActiveScene() && h != boss)
            .ToArray();
        int marked = regulars.Count(h => h.GetComponent<EnemyBoss>() != null);
        Require(marked == 0, marked + " regular enemies carry an EnemyBoss marker.");

        Require(EnemyBoss.RegisteredCount == 1, "the registry holds " + EnemyBoss.RegisteredCount + " bosses.");
        Require(hud.TrackedBoss != null && hud.TrackedBoss.gameObject == bossObject, "the bar drifted off the boss.");
        Require(BossPanelCount() == 1, "the HUD holds " + BossPanelCount() + " boss panels.");
        Pass("No regular enemy is ever registered or tracked, and the HUD still builds exactly one boss panel.");
    }

    private static IEnumerator BarDrainsTrial()
    {
        boss.TakeDamage(100000f);
        Require(boss.IsDead, "the boss survived 100000 damage.");
        Require(EnemyBoss.Current == null, "a defeated boss is still the current boss.");
        Require(EnemyBoss.RegisteredCount == 0, "a defeated boss is still registered.");
        Require(hud.TrackedBossHealth == null || !hud.TrackedBoss.IsAlive,
            "the bar is still bound to a dead boss's health.");

        yield return Wait(1.8);

        Require(!hud.BossBarVisible, "the boss bar is still visible 1.8 s after the boss died.");
        Require(hud.TrackedBoss == null, "the bar is still bound to the defeated boss.");
        Require(Mathf.Abs(hud.BossTargetFraction) < .001f,
            "the bar target is " + hud.BossTargetFraction.ToString("F3") + " after the boss died.");
        Require(hud.DisplayedBossPercent == "0%", "the bar reads '" + hud.DisplayedBossPercent + "' after the boss died.");
        Require(BossPanelCount() == 1, "the HUD holds " + BossPanelCount() + " boss panels after the kill.");

        Pass("The bar drained to 0%, released the defeated boss and faded out; no second panel was created.");
    }

    private static IEnumerator NoResurrectionTrial()
    {
        // A stale registry notification must not bring a dead boss back on screen.
        EnemyBoss.NotifyRegistryChangedForValidation();
        hud.RefreshBoss();
        yield return Wait(.4);

        Require(!hud.BossBarVisible, "a registry notification brought the boss bar back after the boss died.");
        Require(hud.TrackedBoss == null, "a registry notification re-bound the defeated boss.");
        Require(EnemyBoss.Current == null, "a registry notification made the defeated boss current again.");
        Pass("Refreshing the registry after the kill cannot resurrect the bar or re-bind the dead boss.");
    }

    private static IEnumerator CompletionTrial()
    {
        double deadline = Now + 25;
        while (!waves.AllWavesCompleted && Now < deadline)
        {
            SweepRegulars();
            yield return null;
        }

        Require(waves.AllWavesCompleted, "the waves never completed after the boss died.");
        Require(waves.EnemiesAlive == 0, waves.EnemiesAlive + " enemies are still alive.");
        Require(waves.TotalSpawnedCount == RegularEnemyTotal + 1,
            "the level spawned " + waves.TotalSpawnedCount + " enemies instead of " + (RegularEnemyTotal + 1) + ".");
        Require(waves.CurrentWaveDefeatedCount == FinalWaveEnemies,
            "the final wave tally reads " + waves.CurrentWaveDefeatedCount + "/" + FinalWaveEnemies +
            " (the boss must not inflate the regular tally).");
        Require(waves.AllWavesCompletedFireCount == 1,
            "OnAllWavesCompleted fired " + waves.AllWavesCompletedFireCount + " times.");

        yield return Wait(.6);

        if (hud.FinalLevel)
        {
            Require(hud.CompletionVisible, "the final level did not present its completion banner.");
            Pass("Level 02 completed: final banner shown after " + waves.TotalSpawnedCount + " spawns.");
        }
        else
        {
            Require(portal != null, "Level 01 has no LevelPortal.");
            Require(portal.IsUnlocked, "the portal did not unlock after the boss wave cleared.");
            Require(portal.EntryTrigger != null && portal.EntryTrigger.enabled,
                "the portal's entry trigger is still disabled after unlocking.");
            Pass("Level 01 completed: the portal unlocked once, after the boss wave cleared.");
        }

        yield return Capture("Boss_After_Death_" + LevelTag() + ".png", "boss defeated, bar gone, level complete");
    }

    // ============================================ fixtures ============================================

    private static void SweepRegulars()
    {
        if (waves == null) return;
        EnemyHealth[] alive = waves.AliveEnemies.ToArray();
        foreach (EnemyHealth enemy in alive)
        {
            if (enemy == null || enemy.IsDead) continue;
            if (waves.Boss != null && ReferenceEquals(enemy, waves.Boss)) continue;   // never touch the boss here
            // Give every freshly spawned enemy one full frame so EnemyController has started before it dies.
            if (seenEnemies.Add(enemy)) continue;
            enemy.TakeDamage(100000f);
        }
    }

    private static void SetPrivateField(object target, string field, float value)
    {
        FieldInfo info = target.GetType().GetField(field, Private);
        Require(info != null, "WaveManager." + field + " not found.");
        info.SetValue(target, value);
    }

    private static string LevelTag()
    {
        return scenePath == Level02Scene ? "Level02" : "Level01";
    }

    private static int BossPanelCount()
    {
        return hud == null ? 0 : hud.GetComponentsInChildren<Transform>(true).Count(t => t.name == "BossPanel");
    }

    private static float ColorDistance(Color a, Color b)
    {
        return Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
    }

    private static IEnumerator Capture(string name, string caption)
    {
        FrameBoss();
        yield return Wait(.25);

        string path = ScreenshotFolder + "/" + name;
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        yield return Wait(.5);

        Require(File.Exists(path) && new FileInfo(path).Length > 1000, "Screenshot was not saved: " + path);
        Pass("Evidence " + path + " (" + caption + ").");
    }

    private static void FrameBoss()
    {
        if (bossObject == null || body == null || camera == null) return;

        Vector3 target = bossObject.transform.position + Vector3.up * 1.1f;
        Vector3 stand = body.transform.position;
        Vector3 flat = stand - bossObject.transform.position; flat.y = 0f;
        if (flat.sqrMagnitude > .01f) stand = bossObject.transform.position + flat.normalized * 6f;
        stand.y = body.transform.position.y;

        body.enabled = false;
        body.transform.position = stand;
        body.enabled = true;

        Vector3 eye = camera.transform.position;
        Vector3 toTarget = target - eye; Vector3 flatTarget = toTarget; flatTarget.y = 0f;
        float yaw = flatTarget.sqrMagnitude < .0001f ? body.transform.eulerAngles.y
            : Mathf.Atan2(flatTarget.x, flatTarget.z) * Mathf.Rad2Deg;
        float pitch = -Mathf.Atan2(target.y - eye.y, flatTarget.magnitude) * Mathf.Rad2Deg;

        body.enabled = false;
        body.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        body.enabled = true;
        if (controller != null) SetPrivate(controller, "pitch", pitch);
        if (camera.transform.parent != null) camera.transform.parent.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        Physics.SyncTransforms();
    }

    private static void SetPrivate(object target, string field, float value)
    {
        if (target == null) return;
        FieldInfo info = target.GetType().GetField(field, Private);
        if (info != null && info.FieldType == typeof(float)) info.SetValue(target, value);
    }

    // ============================================ reporting ============================================

    private static string Check(bool condition, string message) { return (condition ? "PASS: " : "FAIL: ") + message; }

    private static void Pass(string text) { checks.Add("PASS: " + text); }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(activity + ": " + message);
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
        if (text.Contains("Account API did not become accessible")) return;   // unrelated Unity account warning
        if (type == LogType.Error || type == LogType.Exception) errors.Add(text);
        else if (type == LogType.Warning) warnings.Add(text);
    }

    // ============================================ helpers ============================================

    private static Func<bool> Wait(double seconds) { double end = Now + seconds; return () => Now >= end; }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent.name == name) return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), name);
            if (found != null) return found;
        }
        return null;
    }
}
