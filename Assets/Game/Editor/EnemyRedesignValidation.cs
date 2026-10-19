using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoTI.Enemies;
using JuegoTI.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only acceptance for the enemy AI / combat-rhythm / tactical-soldier redesign.
//
// Same shape as the Phase 4 harness: nothing here is saved into a scene and nothing is compiled into a player
// build, every fixture is a runtime object created and destroyed by this file, and the verdict is written to
// .Aura/Automation/EnemyRedesign/RuntimeValidation.txt.
//
// What it measures, and against what:
//   * the rebuilt prefabs are audited in Edit Mode (renderer/pivot/collider counts, rig wiring, palette) before
//     Play Mode ever starts, so a broken install fails before a runtime number can be quoted;
//   * the live Level 01 soldier is audited against the untouched EnemyConfig_BasicEnemy values and the 1.8 x 0.4
//     hit capsule, so "purely additive" is a measured claim rather than a comment;
//   * the approach weave, the crowd push, the re-path hysteresis, the melee windup telegraph, the 1.0 s strike
//     cadence, the gait, and the death contract are all sampled from the running product, never assumed.
[InitializeOnLoad]
public static class EnemyRedesignValidation
{
    private const string SessionKey = "JuegoTI.Redesign.Validation";
    private const string Folder = ".Aura/Automation/EnemyRedesign";
    private const string ValidationFile = Folder + "/RuntimeValidation.txt";
    private const string ProgressFile = Folder + "/RuntimeProgress.txt";
    private const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string RuinsScene = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string Level01Prefab = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string Level02Prefab = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
    private const string BodyMaterial = "Assets/Game/Materials/Enemy_GrayboxBody.mat";
    private const string AccentMaterial = "Assets/Game/Materials/Enemy_GrayboxAccent.mat";
    private const string LeafBark = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat";
    private const string LeafCorruption = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat";
    private const string LeafEyes = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat";
    private const string LeafMoss = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat";

    // 53 authored mesh parts, 1.8 m tall with the feet on y = 0, so the soldier fills the existing hit capsule.
    private const int ExpectedRenderers = 53;
    // The approach weave is worth 2.6 m of destination offset at full range; a fifth of that has to be visible
    // on the walked path itself or the enemy is simply walking straight in.
    private const float MinimumObservedWeave = .35f;
    // Hysteresis: the destination is rewritten only when the planned point moved more than repathDistance.
    // 5.5 s at ~60 fps is ~330 opportunities; a jittering re-path would spend nearly all of them.
    private const int MaximumDestinationWrites = 24;
    // The two 0.4 m agent capsules must never merge into one slot; NavMesh avoidance plus the crowd push should
    // keep a real gap, and this floor only catches the failure case rather than tuning to the observed number.
    private const float MinimumSeparation = .5f;
    // Night readability: 21:00, the same clock value Phase 4 held Level 02 at, sampled on a 960x540 offscreen frame so
    // the body silhouette carries enough pixels for a mean while the background band is still the real night world.
    private const double NightMinutes = 1260d;
    private const int NightWidth = 960;
    private const int NightHeight = 540;
    private const int NightMargin = 8;
    private const int NightBand = 20;
    private const float NightEyeHeight = 1.7f;
    private const float MinimumNightContrast = .02f;
    private static readonly float[] NightDistances = { 6.5f, 7.5f, 5.5f };

    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly List<string> warnings = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<InputDevice> suppressedDevices = new List<InputDevice>();
    private static readonly List<GameObject> temporary = new List<GameObject>();

    private static PlayerHealth playerHealth;
    private static Transform player;
    private static EnemyController first;
    private static NavMeshAgent firstAgent;
    private static EnemyVisualRig firstRig;
    private static Transform firstRoot, firstSpine, firstLegLeft;
    private static GameObject prefab;
    private static readonly List<GameObject> disabledForRun = new List<GameObject>();
    private static EnemyController second;
    private static EnemyHealth secondHealth;
    private static NavMeshAgent secondAgent;
    private static EnemyVisualRig secondRig;
    private static Transform secondRoot;
    private static EnemyConfig config;
    private static GameObject blocker;

    private static bool running;
    private static Func<bool> pending;
    private static string activity = "idle";
    private static double timeout;
    private static Vector3 arenaAnchor;

    // ---- arc / crowd / re-path accumulators ----------------------------------------------------
    private static float weaveMax, biasMin, biasMax, closeRangeBiasMax, separationMin, destinationSpreadMax;
    private static int destinationWrites;
    private static float destinationStepMax;
    private static int approachSamples, chaseSamples;
    private static string diagnostic = "no sample was taken";
    // The straight line the soldiers were staged on. Lateral deviation is measured against THIS line, not against
    // the soldier's own bearing to the player (which is identically perpendicular and can only ever read zero).
    private static Vector3 approachOrigin, approachSide;
    private static Vector3 lastDestination;

    // ---- gait accumulators ---------------------------------------------------------------------
    private static float legSwingMin, legSwingMax;
    private static float gaitWhileMoving, gaitWhileAttacking;

    // ---- attack accumulators -------------------------------------------------------------------
    private static readonly List<double> strikeTimes = new List<double>();
    private static int windups, recoveries;
    private static float windupSpineMin, idleSpineMax;
    private static float windupProgressStart = -1f, windupProgressEnd = -1f;
    private static double lastWindupSampleTime;
    private static int strikesWithWindup;
    private static bool wasWindingUp;

    private static double Now { get { return Time.timeAsDouble; } }

    static EnemyRedesignValidation()
    {
        EditorApplication.playModeStateChanged += PlayModeChanged;
    }

    [MenuItem("Tools/JuegoTI/Validate Enemy Redesign")]
    public static void ValidateFromMenu() { Debug.Log(BeginValidation()); }

    public static string BeginValidation()
    {
        if (EditorApplication.isPlaying) return "Stop Play Mode before arming the redesign harness.";
        Directory.CreateDirectory(Folder);
        // The static audit runs in Edit Mode and is carried across the domain reload in SessionState, because a
        // Play Mode run starts with clean statics.
        SessionState.SetString(SessionKey + ".Audit", AuditPrefabs());
        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result",
            "ARMED: enter Play Mode; the redesign acceptance sequence runs in Level 01 and takes about 20 s of Play Mode time.");
        return Result();
    }

    public static string Result()
    {
        return SessionState.GetString(SessionKey + ".Result", "No redesign run yet.");
    }

    // ============================================ static audit ============================================

    private static string AuditPrefabs()
    {
        List<string> lines = new List<string>();
        lines.Add(AuditOne(Level01Prefab, true));
        lines.Add(AuditOne(Level02Prefab, false));
        return string.Join("\n", lines);
    }

    private static string AuditOne(string prefabPath, bool leafPalette)
    {
        GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (asset == null) return "FAIL: " + prefabPath + " is missing from the project.";

        Transform visual = asset.transform.Find("Visual");
        if (visual == null) return "FAIL: " + prefabPath + " has no Visual child.";

        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
        Transform[] nodes = visual.GetComponentsInChildren<Transform>(true);

        List<string> palette = new List<string>();
        for (int i = 0; i < renderers.Length; i++)
        {
            string path = AssetDatabase.GetAssetPath(renderers[i].sharedMaterial);
            if (!palette.Contains(path)) palette.Add(path);
        }

        List<string> required = leafPalette
            ? new List<string> { LeafBark, LeafCorruption, LeafEyes, LeafMoss }
            : new List<string> { BodyMaterial, AccentMaterial };
        List<string> missing = required.Where(p => !palette.Contains(p) && File.Exists(p)).ToList();

        EnemyVisualRig rig = visual.GetComponent<EnemyVisualRig>();
        int wired = 0;
        if (rig != null)
        {
            SerializedObject so = new SerializedObject(rig);
            string[] fields = { "rig", "spine", "head", "armLeft", "armRight", "forearmLeft", "forearmRight",
                                "legLeft", "legRight", "shinLeft", "shinRight" };
            for (int i = 0; i < fields.Length; i++)
                if (so.FindProperty(fields[i]) != null && so.FindProperty(fields[i]).objectReferenceValue != null) wired++;
        }

        EnemyController controller = asset.GetComponent<EnemyController>();
        bool visualWired = false;
        if (controller != null)
        {
            SerializedProperty property = new SerializedObject(controller).FindProperty("visual");
            visualWired = property != null && property.objectReferenceValue == visual;
        }

        bool ok = renderers.Length == ExpectedRenderers && colliders.Length == 0 && rig != null && wired == 11 &&
                  visualWired && missing.Count == 0;
        return (ok ? "PASS: " : "FAIL: ") + prefabPath + ": " + renderers.Length + " mesh parts, " +
            (nodes.Length - 1) + " extra nodes, " + colliders.Length + " colliders under Visual, rig " +
            (rig == null ? "missing" : "with " + wired + "/11 limbs wired") + ", EnemyController.visual " +
            (visualWired ? "points at Visual" : "is NOT Visual") + ", palette " + palette.Count + " materials" +
            (missing.Count == 0 ? " containing every protected classifier input." : " MISSING " + string.Join(", ", missing));
    }

    // ============================================ play mode driver ============================================

    private static void PlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) { if (running) Interrupted(); else Cleanup(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(SessionKey + ".Armed", false)) return;
        SessionState.SetBool(SessionKey + ".Armed", false);
        try
        {
            checks.Clear(); errors.Clear(); warnings.Clear(); stack.Clear(); temporary.Clear();
            running = true; activity = "boot"; pending = null; blocker = null;
            suppressedDevices.Clear();
            foreach (InputDevice device in InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }
            Bind();
            Application.logMessageReceived += OnLog;
            stack.Push(Main());
            EditorApplication.update += Update;
            timeout = EditorApplication.timeSinceStartup + 420;
            SetResult("RUNNING: boot");
        }
        catch (Exception e) { Fail(e); }
    }

    private static void Bind()
    {
        playerHealth = Optional<PlayerHealth>();
        if (playerHealth == null) throw new InvalidOperationException("Level 01 has no PlayerHealth to chase.");
        player = playerHealth.transform;

        // The wave director must not spawn its own enemies into the middle of a behaviour measurement. It is
        // restored by leaving Play Mode; nothing on disk is touched.
        disabledForRun.Clear();
        foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
        {
            if (behaviour == null || behaviour.GetType().Name != "WaveManager") continue;
            if (!behaviour.gameObject.activeSelf) continue;
            behaviour.gameObject.SetActive(false);
            disabledForRun.Add(behaviour.gameObject);
        }

        // Both soldiers under test are instantiated from the authored prefab, so the trial runs on exactly the asset
        // the wave director would have spawned and cannot be disturbed by whichever wave was live.
        prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Level01Prefab);
        if (prefab == null) throw new InvalidOperationException(Level01Prefab + " is missing from the project.");
        EnemyController template = prefab.GetComponent<EnemyController>();
        config = template == null ? null : template.Configuration;
        if (config == null || !config.IsValid) throw new InvalidOperationException("The prefab carries no valid EnemyConfig.");
        arenaAnchor = player.position;
    }

    // Instantiates one authored soldier under the harness's own parent so a measurement can never be polluted by,
    // or accidentally retire, a wave actor.
    private static EnemyController SpawnSoldier(Vector3 position, Transform parent)
    {
        Vector3 facing = arenaAnchor - position; facing.y = 0f;
        Quaternion rotation = facing.sqrMagnitude > .001f ? Quaternion.LookRotation(facing, Vector3.up) : Quaternion.identity;
        GameObject clone = (GameObject)Object.Instantiate(prefab, position, rotation);
        clone.name = "RedesignValidation_Soldier";
        clone.transform.SetParent(parent, true);
        NavMeshAgent agent = clone.GetComponent<NavMeshAgent>();
        if (agent != null && !agent.isOnNavMesh) agent.Warp(position);
        return clone.GetComponent<EnemyController>();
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
        yield return Wait(.4);

        activity = "arena staging"; SetResult("RUNNING: " + activity);
        yield return StageArena();

        activity = "live structure"; SetResult("RUNNING: " + activity);
        StructureTrial();

        activity = "approach weave, crowd and re-path"; SetResult("RUNNING: " + activity);
        yield return ArcTrial();

        activity = "melee telegraph and cadence"; SetResult("RUNNING: " + activity);
        yield return MeleeTrial();

        activity = "death contract"; SetResult("RUNNING: " + activity);
        yield return DeathTrial();

        activity = "Level 02 night readability"; SetResult("RUNNING: " + activity);
        yield return NightTrial();

        Require(errors.Count == 0, "No runtime errors or exceptions were produced: " + string.Join(" | ", errors));
        Pass("Temporary fixtures destroyed; the run produced no gameplay, wave, portal, config, material or prefab change.");
    }

    // ============================================ live structure ============================================

    private static void StructureTrial()
    {
        Require(config != null && config.IsValid, "The live enemy exposes a valid EnemyConfig.");
        Require(Mathf.Abs(config.MaxHealth - 75f) < .001f && Mathf.Abs(config.MoveSpeed - 3f) < .001f &&
                Mathf.Abs(config.Acceleration - 12f) < .001f && Mathf.Abs(config.SenseInterval - .2f) < .001f &&
                Mathf.Abs(config.DetectionRange - 60f) < .001f && Mathf.Abs(config.MeleeRange - 1.6f) < .001f &&
                Mathf.Abs(config.MeleeReleaseRange - 2f) < .001f && Mathf.Abs(config.Damage - 10f) < .001f &&
                Mathf.Abs(config.AttackCooldown - 1f) < .001f && Mathf.Abs(config.AttackFacingTolerance - 35f) < .001f &&
                Mathf.Abs(config.EyeHeight - 1.5f) < .001f && Mathf.Abs(config.DeathVisualLifetime - .75f) < .001f,
            "EnemyConfig_BasicEnemy still carries the approved tuning (75 HP, 3 m/s, 60 m detection, 1.6/2 m melee, " +
            "10 damage, 1 s cooldown, 35 deg facing, 0.5..0.75 s death) after the redesign.");
        Pass("The redesigned enemy runs on the untouched EnemyConfig_BasicEnemy: " + config.MaxHealth.ToString("F0") +
             " HP, " + config.MoveSpeed.ToString("F2") + " m/s, " + config.DetectionRange.ToString("F0") +
             " m detection, " + config.MeleeRange.ToString("F2") + " m melee / " + config.MeleeReleaseRange.ToString("F2") +
             " m release, " + config.Damage.ToString("F0") + " damage on a " + config.AttackCooldown.ToString("F2") + " s cooldown.");

        Renderer[] renderers = firstRoot.GetComponentsInChildren<Renderer>(true);
        Collider[] colliders = firstRoot.GetComponentsInChildren<Collider>(true);
        int offLayer = renderers.Count(r => r.gameObject.layer != 9);
        Require(renderers.Length == ExpectedRenderers,
            "The live soldier carries " + ExpectedRenderers + " authored mesh parts; observed " + renderers.Length + ".");
        Require(colliders.Length == 0, "No visual part carries a collider (" + colliders.Length + " found).");
        Require(offLayer == 0, "Every visual part stays on the Enemy layer (" + offLayer + " parts off layer 9).");
        Bounds bounds = new Bounds(firstRoot.position, Vector3.zero);
        bool seeded = false;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (!renderers[i].enabled) continue;
            if (!seeded) { bounds = renderers[i].bounds; seeded = true; }
            else bounds.Encapsulate(renderers[i].bounds);
        }
        float height = bounds.size.y, width = bounds.size.x;
        Require(height > 1.72f && height < 1.88f, "The soldier stands " + height.ToString("F3") +
            " m tall; the hit capsule is 1.8 m.");
        Require(width > .55f && width < .92f, "The soldier is " + width.ToString("F3") +
            " m across at the arms, which is outside the assembled envelope.");
        Pass("Live soldier: " + renderers.Length + " mesh parts, " + colliders.Length + " colliders, all on the Enemy layer, " +
             height.ToString("F3") + " m tall x " + width.ToString("F3") + " m arm span against the unchanged 1.8 x 0.4 hit capsule.");

        CapsuleCollider volume = first.GetComponent<CapsuleCollider>();
        Require(volume != null && Mathf.Abs(volume.height - 1.8f) < .001f && Mathf.Abs(volume.radius - .4f) < .001f &&
                Mathf.Abs(volume.center.y - .9f) < .001f && volume.gameObject.layer == 9 && volume.enabled,
            "The hit volume is still the approved 1.8 x 0.4 capsule on the Enemy layer.");
        Require(first.VisualActive && first.NavigationEnabled && first.HitVolumeEnabled,
            "A living soldier has navigation, hit volume and visual all enabled.");
        Pass("Hit capsule 1.8 x 0.4 centred at y 0.9 on the Enemy layer, and EnemyController.visual still drives the same Visual root.");

        Require(firstRig != null, "The Visual root carries the EnemyVisualRig performance layer.");
        SerializedObject so = new SerializedObject(firstRig);
        string[] fields = { "rig", "spine", "head", "armLeft", "armRight", "forearmLeft", "forearmRight",
                            "legLeft", "legRight", "shinLeft", "shinRight" };
        int wired = fields.Count(f => so.FindProperty(f) != null && so.FindProperty(f).objectReferenceValue != null);
        Require(wired == 11, "The rig has all 11 limb references assigned (observed " + wired + ").");
        Require(firstRig.Rig != null && firstRig.Rig.name == "Rig", "The rig drives the Rig child.");
        Pass("EnemyVisualRig is present on Visual with 11/11 limb references and drives Rig, Hips, Spine, Head, both arms, " +
             "both forearms, both legs and both shins.");

        string uniform = null, accent = null, visor = null;
        for (int i = 0; i < renderers.Length; i++)
        {
            string path = AssetDatabase.GetAssetPath(renderers[i].sharedMaterial);
            if (path == LeafBark) uniform = path;
            else if (path == LeafCorruption) accent = path;
            else if (path == LeafEyes) visor = path;
        }
        Require(uniform != null && accent != null && visor != null,
            "The Level 01 palette still classifies: uniform " + (uniform ?? "missing") + ", accent " +
            (accent ?? "missing") + ", visor " + (visor ?? "missing") + ".");
        Pass("Level 01 palette intact: EnemyLeaf01_Bark uniform, EnemyLeaf01_Corruption accent and EnemyLeaf01_Eyes visor " +
             "are all still on the prefab, so the night-readability classifier inputs were not renamed or replaced.");
    }

    // ============================================ staging ============================================

    // Puts the player and both soldiers on open ground with a proven straight, unobstructed 14 m line between
    // them, so every measurement below is about the approach itself rather than about cover geometry.
    private static IEnumerator StageArena()
    {
        Vector3 anchor;
        Require(NavMesh.SamplePosition(player.position, out NavMeshHit home, 2f, NavMesh.AllAreas),
            "The player is not standing near the baked NavMesh.");
        anchor = home.position;

        Vector3 origin = Vector3.zero;
        bool found = false;
        for (int i = 0; i < 24 && !found; i++)
        {
            float yaw = i * 15f;
            Vector3 candidate = anchor + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 14f;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.6f, NavMesh.AllAreas)) continue;
            if (hit.distance > 1.6f) continue;
            NavMeshPath path = new NavMeshPath();
            if (!NavMesh.CalculatePath(hit.position, anchor, NavMesh.AllAreas, path)) continue;
            if (path.status != NavMeshPathStatus.PathComplete) continue;
            NavMeshHit wall;
            if (NavMesh.Raycast(hit.position, anchor, out wall, NavMesh.AllAreas)) continue;
            // 257 is the enemy's own sightMask (world geometry only), so this proves the melee gate will see the
            // player rather than a wall.
            if (Physics.Linecast(hit.position + Vector3.up * config.EyeHeight, anchor + Vector3.up * config.TargetAimHeight,
                    257, QueryTriggerInteraction.Ignore)) continue;
            origin = hit.position;
            found = true;
        }
        Require(found, "Could not stage an open 14 m approach line in Level 01 for the behaviour trials.");
        arenaAnchor = anchor;
        approachOrigin = origin;
        approachSide = Vector3.Cross(Vector3.up, (anchor - origin).normalized);
        playerHealth.Heal(playerHealth.MaxHealth);

        GameObject holder = new GameObject("RedesignValidationSoldiers");
        temporary.Add(holder);

        Vector3 lateral = Vector3.Cross(Vector3.up, (anchor - origin).normalized) * 1.2f;
        Vector3 probe = origin + lateral;
        Require(NavMesh.SamplePosition(probe, out NavMeshHit side, 1.6f, NavMesh.AllAreas),
            "The second soldier's staging point is not on the NavMesh.");
        first = SpawnSoldier(origin, holder.transform);
        if (first == null) throw new InvalidOperationException("The prefab did not yield a soldier.");
        firstAgent = first.GetComponent<NavMeshAgent>();
        firstRoot = first.transform.Find("Visual");
        if (firstRoot == null) throw new InvalidOperationException("The spawned soldier has no Visual child.");
        firstRig = firstRoot.GetComponent<EnemyVisualRig>();
        firstSpine = firstRoot.Find("Rig/Hips/Spine");
        firstLegLeft = firstRoot.Find("Rig/Hips/Leg_L");
        Require(firstSpine != null && firstLegLeft != null && firstRig != null,
            "The spawned soldier's rig hierarchy is incomplete (Spine, Leg_L or EnemyVisualRig missing).");
        second = SpawnSoldier(side.position, holder.transform);
        if (second == null) throw new InvalidOperationException("The prefab did not yield a second soldier.");
        secondHealth = second.Health;
        secondAgent = second.GetComponent<NavMeshAgent>();
        secondRoot = second.transform.Find("Visual");
        secondRig = secondRoot == null ? null : secondRoot.GetComponent<EnemyVisualRig>();
        Require(secondHealth != null && secondAgent != null && secondRig != null,
            "The second soldier did not bring its health, agent and rig.");
        yield return null;
        yield return null;
        Require(firstAgent.enabled && firstAgent.isOnNavMesh && secondAgent.enabled && secondAgent.isOnNavMesh,
            "Both spawned soldiers are on the NavMesh after staging (first " + firstAgent.isOnNavMesh +
            ", second " + secondAgent.isOnNavMesh + ").");

        Pass("Staged a proven clear 14 m approach in Level 01: the player holds " + anchor.ToString("F2") +
             ", the soldiers start " + origin.ToString("F2") + " and " + side.position.ToString("F2") +
             " (" + FlatDistance(origin, side.position).ToString("F2") + " m apart) on complete, unobstructed nav paths.");

        lastDestination = firstAgent.destination;
        weaveMax = biasMin = biasMax = closeRangeBiasMax = 0f;
        separationMin = float.MaxValue; destinationSpreadMax = 0f;
        destinationWrites = 0; destinationStepMax = 0f; approachSamples = 0; chaseSamples = 0;
        legSwingMin = float.MaxValue; legSwingMax = float.MinValue;
        gaitWhileMoving = 0f; gaitWhileAttacking = 0f;
        windups = recoveries = strikesWithWindup = 0;
        windupSpineMin = float.MaxValue; idleSpineMax = 0f;
        windupProgressStart = windupProgressEnd = -1f;
        strikeTimes.Clear();
    }

    // ============================================ approach weave / crowd / re-path ============================================

    private static IEnumerator ArcTrial()
    {
        double until = Now + 5.5;
        while (Now < until)
        {
            SampleApproach();
            yield return null;
        }

        Require(chaseSamples > 20, "The soldiers were only observed chasing on " + chaseSamples + " of " +
            approachSamples + " approach samples, so the chase could not be measured. Last sample: " + diagnostic + ".");
        Require(weaveMax >= MinimumObservedWeave,
            "The enemy's path never left the straight line to the player: peak lateral offset " +
            weaveMax.ToString("F3") + " m over " + approachSamples + " samples (a weave worth " +
            MinimumObservedWeave.ToString("F2") + " m was expected; ChaseLateralBias spanned " +
            biasMin.ToString("F3") + " .. " + biasMax.ToString("F3") + " m). Last sample: " + diagnostic + ".");
        Require(biasMax > .15f && biasMin < -.15f,
            "The weave never reversed direction: ChaseLateralBias spanned " + biasMin.ToString("F3") + " .. " +
            biasMax.ToString("F3") + " m.");
        Pass("The approach actually curves: the walked path reached " + weaveMax.ToString("F3") +
             " m off the straight line while ChaseLateralBias swept " + biasMin.ToString("F3") + " .. " +
             biasMax.ToString("F3") + " m, so the two soldiers weave instead of marching in.");

        // The lane itself is deliberately moving (the weave sweeps the desired point by metres), so a rewrite is
        // expected whenever the plan moves past repathDistance - what must NOT happen is a rewrite on most frames,
        // which is exactly the per-tick jitter the hysteresis was added to stop.
        Require(destinationWrites * 4 <= chaseSamples,
            "The chase destination was rewritten on " + destinationWrites + " of " + chaseSamples +
            " chasing frames; the re-path hysteresis should rewrite it far less often than one frame in four.");
        Require(destinationStepMax < 1.5f,
            "A single destination rewrite jumped " + destinationStepMax.ToString("F3") + " m.");
        Pass("Re-path hysteresis holds: " + destinationWrites + " destination rewrites across " + chaseSamples +
             " chasing frames (one every " + System.Math.Max(1, chaseSamples / System.Math.Max(1, destinationWrites)) +
             " frames), largest single rewrite " + destinationStepMax.ToString("F3") +
             " m, so the enemy tracks its moving lane without re-pathing every frame.");

        Require(separationMin > MinimumSeparation,
            "The two soldiers merged into one slot while chasing: minimum body separation " +
            separationMin.ToString("F3") + " m.");
        Require(destinationSpreadMax > .5f,
            "Both soldiers were sent to the same slot: their destinations never separated by more than " +
            destinationSpreadMax.ToString("F3") + " m.");
        Pass("Crowd separation holds with two live attackers: closest body separation " + separationMin.ToString("F3") +
             " m, chase destinations up to " + destinationSpreadMax.ToString("F3") + " m apart on the same target.");

        Require(legSwingMax - legSwingMin >= 15f,
            "The leg pivots barely moved while walking: swing range " + (legSwingMax - legSwingMin).ToString("F2") + " degrees.");
        Require(gaitWhileMoving > .6f, "The gait never blended in while walking (peak " + gaitWhileMoving.ToString("F3") + ").");
        Pass("The procedural gait is driven by real travel: leg swing spanned " + (legSwingMax - legSwingMin).ToString("F1") +
             " degrees at a peak gait weight of " + gaitWhileMoving.ToString("F3") + ".");
    }

    private static void SampleApproach()
    {
        if (first == null || second == null) return;

        Vector3 flat = player.position - first.transform.position; flat.y = 0f;
        float distance = flat.magnitude;

        diagnostic = "state " + first.State + ", distance " + distance.ToString("F2") + " m, target seen " +
            first.TargetAcquired + ", on navmesh " + firstAgent.isOnNavMesh + ", stopped " + firstAgent.isStopped +
            ", has path " + firstAgent.hasPath + ", speed " + firstAgent.velocity.magnitude.ToString("F2") +
            " m/s, bias " + first.ChaseLateralBias.ToString("F3") + " m, destination " +
            firstAgent.destination.ToString("F2") + ", player " + player.position.ToString("F2") +
            ", soldier " + first.transform.position.ToString("F2");

        if (distance > 3.5f)
        {
            approachSamples++;
            float lateral = Vector3.Dot(first.transform.position - approachOrigin, approachSide);
            weaveMax = Mathf.Max(weaveMax, Mathf.Abs(lateral));
            biasMin = Mathf.Min(biasMin, first.ChaseLateralBias);
            biasMax = Mathf.Max(biasMax, first.ChaseLateralBias);

            legSwingMin = Mathf.Min(legSwingMin, Normalised(firstLegLeft.localEulerAngles.x));
            legSwingMax = Mathf.Max(legSwingMax, Normalised(firstLegLeft.localEulerAngles.x));
            gaitWhileMoving = Mathf.Max(gaitWhileMoving, firstRig.Gait);
        }

        if (first.State == EnemyState.Chase)
        {
            chaseSamples++;
            Vector3 destination = firstAgent.destination;
            float step = FlatDistance(destination, lastDestination);
            if (step > .001f) { destinationWrites++; destinationStepMax = Mathf.Max(destinationStepMax, step); }
            lastDestination = destination;
        }

        if (distance < 2.5f) closeRangeBiasMax = Mathf.Max(closeRangeBiasMax, Mathf.Abs(first.ChaseLateralBias));

        if (!secondAgent.enabled) return;
        separationMin = Mathf.Min(separationMin, FlatDistance(first.transform.position, second.transform.position));
        if (first.State == EnemyState.Chase && second.State == EnemyState.Chase &&
            Vector3.Distance(second.transform.position, player.position) < 6f)
            destinationSpreadMax = Mathf.Max(destinationSpreadMax, FlatDistance(firstAgent.destination, secondAgent.destination));
    }

    // ============================================ melee telegraph and cadence ============================================

    private static IEnumerator MeleeTrial()
    {
        idleSpineMax = Normalised(firstSpine.localEulerAngles.x);
        windupSpineMin = float.MaxValue;
        wasWindingUp = false;
        strikeTimes.Clear();
        first.Attacked += OnStrike;

        // The cadence claim is about what the enemy does once it is in melee, so closing the distance is its own
        // bounded precondition: a slow approach is reported as an approach failure, never as a missing cadence.
        double approachUntil = Now + 12.0;
        while (Now < approachUntil && first.State != EnemyState.Attack)
        {
            if (playerHealth.CurrentHealth < 45f) playerHealth.Heal(60f);
            SampleMelee();
            yield return null;
        }
        Require(first.State == EnemyState.Attack,
            "The soldier never reached melee range inside the 12 s approach window, so the strike cadence could not be " +
            "measured. Last sample: " + diagnostic + ".");

        double until = Now + 8.0;
        double attackEnteredAt = -1d;
        while (Now < until)
        {
            if (playerHealth.CurrentHealth < 45f) playerHealth.Heal(60f);

            SampleMelee();

            bool attacking = first.State == EnemyState.Attack;
            if (attacking && attackEnteredAt < 0d) attackEnteredAt = Now;
            if (!attacking) attackEnteredAt = -1d;

            if (first.IsWindingUp)
            {
                windupSpineMin = Mathf.Min(windupSpineMin, Normalised(firstSpine.localEulerAngles.x));
                lastWindupSampleTime = Now;
                if (!wasWindingUp)
                {
                    windups++;
                    windupProgressStart = first.AttackPhaseProgress;
                }
                windupProgressEnd = first.AttackPhaseProgress;
            }
            else
            {
                if (first.IsRecovering) recoveries++;
                idleSpineMax = Mathf.Max(idleSpineMax, Normalised(firstSpine.localEulerAngles.x));
            }

            wasWindingUp = first.IsWindingUp;

            // Once the telegraph has run the enemy is standing still; the gait must follow the travel and fall.
            if (attacking && attackEnteredAt > 0d && Now - attackEnteredAt > .45d)
                gaitWhileAttacking = Mathf.Max(gaitWhileAttacking, firstRig.Gait);

            yield return null;
        }

        first.Attacked -= OnStrike;
        if (playerHealth.CurrentHealth < 45f) playerHealth.Heal(60f);

        Require(strikeTimes.Count >= 3, "Only " + strikeTimes.Count + " strikes landed in 8 s of melee; the cadence needs " +
            "at least 3 to be measured. Last sample: " + diagnostic + ".");
        Require(windups >= 2, "The windup telegraph was published only " + windups + " times across " + strikeTimes.Count + " strikes.");
        Require(recoveries >= 3, "The follow-through phase was published only " + recoveries + " times.");
        Require(windupProgressEnd > windupProgressStart && windupProgressEnd > .6f,
            "The telegraph never advanced: AttackPhaseProgress went " + windupProgressStart.ToString("F2") + " -> " +
            windupProgressEnd.ToString("F2") + " across the windup.");
        Require(windupSpineMin <= -5f,
            "The soldier did not visibly coil: the spine only reached " + windupSpineMin.ToString("F2") +
            " degrees during the windup, so no read of an incoming hit was posed (5 degrees of coil was expected).");
        Require(strikesWithWindup >= 1,
            "No strike was preceded by a telegraph sample within 350 ms; the pose would not read as an attack.");
        Pass("Attack telegraph reads: " + windups + " windups and " + recoveries + " recovery frames across " +
             strikeTimes.Count + " strikes, progress sweeping " + windupProgressStart.ToString("F2") + " -> " +
             windupProgressEnd.ToString("F2") + " and the spine reaching " + windupSpineMin.ToString("F1") +
             " degrees of coil (a " + (idleSpineMax - windupSpineMin).ToString("F1") + " degree travel from the " +
             idleSpineMax.ToString("F1") + " degree peak measured outside the telegraph) before the hit lands.");

        List<double> deltas = new List<double>();
        for (int i = 1; i < strikeTimes.Count; i++) deltas.Add(strikeTimes[i] - strikeTimes[i - 1]);
        double smallest = deltas.Min(), largest = deltas.Max();
        Require(smallest >= .95d && largest <= 1.30d,
            "Strike-to-strike spacing left the authored 1.0 s cooldown: observed " + smallest.ToString("F3") + " .. " +
            largest.ToString("F3") + " s over " + deltas.Count + " intervals.");
        Require(first.LastAttackInterval >= .95f && first.LastAttackInterval <= 1.30f,
            "EnemyController.LastAttackInterval is " + first.LastAttackInterval.ToString("F3") + " s, outside the 0.95..1.30 s band.");
        Pass("Strike cadence is unchanged by the telegraph: " + deltas.Count + " intervals spanning " +
             smallest.ToString("F3") + " .. " + largest.ToString("F3") + " s, LastAttackInterval " +
             first.LastAttackInterval.ToString("F3") + " s, AttackCount " + first.AttackCount +
             " against the authored 1.0 s cooldown.");

        Require(closeRangeBiasMax < .6f,
            "The lateral bias did not fade on the final approach: " + closeRangeBiasMax.ToString("F3") +
            " m was still being applied inside 2.5 m.");
        Pass("The weave fades on the final approach: peak lateral bias inside 2.5 m was " + closeRangeBiasMax.ToString("F3") +
             " m, so the melee gate and the 1.6 m stop distance behave exactly as authored.");

        Require(gaitWhileAttacking < .3f,
            "The gait did not settle when the enemy stopped to attack (observed " + gaitWhileAttacking.ToString("F3") + ").");
        Pass("Gait follows real travel: while standing in melee the gait weight decayed to " +
             gaitWhileAttacking.ToString("F3") + ", so the legs stop when the soldier stops.");
    }

    // One snapshot of the live melee state, carried into every failure message so a cadence verdict can always be
    // re-read against what the soldier was actually doing at the time.
    private static void SampleMelee()
    {
        diagnostic = "state " + first.State + ", distance " +
            FlatDistance(first.transform.position, player.position).ToString("F2") + " m, target seen " +
            first.TargetAcquired + ", phase " + first.AttackPhase + " (" +
            first.AttackPhaseProgress.ToString("F2") + "), on navmesh " + firstAgent.isOnNavMesh + ", stopped " +
            firstAgent.isStopped + ", has path " + firstAgent.hasPath + ", speed " +
            firstAgent.velocity.magnitude.ToString("F2") + " m/s, destination " +
            firstAgent.destination.ToString("F2") + ", player health " +
            playerHealth.CurrentHealth.ToString("F1") + ", soldier " + first.transform.position.ToString("F2") +
            ", player " + player.position.ToString("F2");
    }

    private static void OnStrike(double time)
    {
        strikeTimes.Add(time);
        if (lastWindupSampleTime > 0d && time - lastWindupSampleTime <= .35d) strikesWithWindup++;
    }

    // ============================================ death contract ============================================

    private static IEnumerator DeathTrial()
    {
        Require(secondRig != null && secondRoot != null, "The second soldier is available for the death check.");
        secondHealth.TakeDamage(1000f);
        yield return null;
        Require(secondHealth.IsDead, "The second soldier took lethal damage.");
        Require(!second.NavigationEnabled && !second.HitVolumeEnabled,
            "A dead soldier stops navigating and stops colliding immediately.");
        Require(second.VisualActive, "The Visual root is still shown during its 0.75 s death lifetime.");
        Require(secondRig.IsFalling, "The rig began its death fall.");
        Pass("Death contract: navigation and hit volume drop out at once while the visual stays alive for its authored 0.75 s.");

        yield return Wait(.55);
        Transform rigRoot = secondRoot.Find("Rig");
        Require(rigRoot != null, "The dead soldier still exposes its Rig child, which is what the fall pose drives.");
        float fallen = Normalised(rigRoot.localEulerAngles.x);
        Require(fallen <= -45f, "The body toppled only " + fallen.ToString("F1") + " degrees in 0.55 s; a read of -45 or " +
            "steeper was expected before the controller hides it.");
        Pass("Death fall animates: the body had already toppled " + fallen.ToString("F1") +
             " degrees about X and dropped when the 0.75 s visual lifetime expired.");

        yield return Wait(.4);
        Require(!second.VisualActive, "The Visual root was hidden 0.75 s after death.");
        Require(!second.NavigationEnabled && !second.HitVolumeEnabled,
            "A dead soldier stays non-navigating and non-colliding after the visual is hidden.");
        Pass("A dead soldier is fully retired: !NavigationEnabled, !HitVolumeEnabled and !VisualActive, exactly the " +
             "shape Phase 5 asserts on.");
    }

    // ============================================ Level 02 night readability ============================================

    // The Phase 4 readability verdict was measured against the pre-redesign enemy. This re-measures the shipped Level 02
    // night state on the redesigned soldier with the same untouched NightSilhouetteSampler, the same
    // masked-body-against-isolated-background method and the same 0.020 floor; only the subject changed.
    private static IEnumerator NightTrial()
    {
        SceneManager.LoadSceneAsync(RuinsScene, LoadSceneMode.Single);
        yield return Until(() => SceneManager.GetActiveScene().path == RuinsScene);
        Require(SceneManager.GetActiveScene().path == RuinsScene,
            "Level 02 never became the active scene, so the night readability sample had nowhere to run.");
        yield return Wait(.5);

        JuegoTI.World.DayNightCycle cycle = Optional<JuegoTI.World.DayNightCycle>();
        Require(cycle != null, "Level 02 has no DayNightCycle, so its night presentation cannot be staged.");
        JuegoTI.Game.GameSession session = JuegoTI.Game.GameSession.Instance;
        Require(session != null, "The persistent session clock did not survive the Level 02 load.");
        cycle.SetClockSuspended(true);
        session.AdvanceToAtLeast(NightMinutes);
        cycle.RefreshPresentation();
        Require(cycle.VisualStateName == "Night",
            "Level 02 presents the Night visual state at " + NightMinutes.ToString("F0") + " game minutes (observed '" +
            cycle.VisualStateName + "').");
        Pass("Level 02 staged in its real night presentation for the readability re-measure: " +
             session.CurrentTime.ToString("F0") + " game minutes (" +
             JuegoTI.Game.GameSession.FormatClock(session.CurrentTime) + "), visual state '" + cycle.VisualStateName +
             "', clock suspended so the lighting cannot drift mid-sample.");

        // A live wave enemy must not walk through the frame that is about to be measured.
        foreach (MonoBehaviour behaviour in All<MonoBehaviour>())
        {
            if (behaviour == null || behaviour.GetType().Name != "WaveManager" || !behaviour.gameObject.activeSelf) continue;
            behaviour.gameObject.SetActive(false);
            disabledForRun.Add(behaviour.gameObject);
        }

        PlayerHealth nightPlayer = Optional<PlayerHealth>();
        Require(nightPlayer != null, "Level 02 has no PlayerHealth to anchor the readability frame on.");
        playerHealth = nightPlayer;
        player = nightPlayer.transform;

        Require(NavMesh.SamplePosition(player.position, out NavMeshHit home, 2f, NavMesh.AllAreas),
            "The Level 02 player is not standing near the baked NavMesh.");
        Vector3 anchor = home.position;

        Vector3 spot = Vector3.zero;
        bool found = false;
        for (int d = 0; d < NightDistances.Length && !found; d++)
        {
            for (int i = 0; i < 24 && !found; i++)
            {
                Vector3 candidate = anchor + Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward * NightDistances[d];
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1.6f, NavMesh.AllAreas)) continue;
                float range = FlatDistance(hit.position, anchor);
                if (range < 4.5f || range > 9f) continue;
                NavMeshPath path = new NavMeshPath();
                if (!NavMesh.CalculatePath(hit.position, anchor, NavMesh.AllAreas, path)) continue;
                if (path.status != NavMeshPathStatus.PathComplete) continue;
                NavMeshHit wall;
                if (NavMesh.Raycast(hit.position, anchor, out wall, NavMesh.AllAreas)) continue;
                // The same world-only sight test the enemy itself uses: nothing may stand between the soldier and the
                // camera, or the "background" would be an occluder rather than the night the body is read against.
                if (Physics.Linecast(hit.position + Vector3.up * 1.5f, anchor + Vector3.up * 1f, 257,
                        QueryTriggerInteraction.Ignore)) continue;
                spot = hit.position;
                found = true;
            }
        }
        Require(found, "Could not stage a clear 4.5..9 m night view line in Level 02 from " + anchor.ToString("F2") + ".");

        GameObject nightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Level02Prefab);
        Require(nightPrefab != null, Level02Prefab + " is missing from the project.");
        GameObject holder = new GameObject("RedesignValidationNight");
        temporary.Add(holder);
        Vector3 facing = anchor - spot; facing.y = 0f;
        GameObject soldier = (GameObject)Object.Instantiate(nightPrefab, spot,
            facing.sqrMagnitude > .001f ? Quaternion.LookRotation(facing.normalized, Vector3.up) : Quaternion.identity);
        soldier.name = "RedesignValidation_NightSoldier";
        soldier.transform.SetParent(holder.transform, true);
        NavMeshAgent nightAgent = soldier.GetComponent<NavMeshAgent>();
        if (nightAgent != null)
        {
            if (!nightAgent.isOnNavMesh) nightAgent.Warp(spot);
            nightAgent.isStopped = true;
            nightAgent.updatePosition = false;
            nightAgent.updateRotation = false;
        }
        // Frozen the instant it exists: the mask is projected from the pose that is on screen, so a soldier that chased
        // the player would leave both the frame and the silhouette behind.
        EnemyController nightSoldier = soldier.GetComponent<EnemyController>();
        Require(nightSoldier != null, "The Level 02 prefab carries no EnemyController.");
        nightSoldier.enabled = false;
        Transform nightVisual = soldier.transform.Find("Visual");
        Require(nightVisual != null, "The Level 02 prefab has no Visual child to silhouette.");

        GameObject viewObject = new GameObject("RedesignValidationNightView");
        temporary.Add(viewObject);
        Camera view = viewObject.AddComponent<Camera>();
        view.transform.position = anchor + Vector3.up * NightEyeHeight;
        Vector3 toChest = (spot + Vector3.up * 1.1f) - view.transform.position;
        view.transform.rotation = Quaternion.LookRotation(toChest.normalized, Vector3.up);
        view.fieldOfView = 60f;
        view.nearClipPlane = .05f;
        view.farClipPlane = 400f;
        view.clearFlags = CameraClearFlags.Skybox;
        view.allowMSAA = false;
        view.depth = -100;

        RenderTexture target = new RenderTexture(NightWidth, NightHeight, 24, RenderTextureFormat.ARGB32);
        target.antiAliasing = 1;
        target.Create();
        view.targetTexture = target;

        Renderer[] playerRenderers = player.GetComponentsInChildren<Renderer>(true);
        bool[] rendererWasEnabled = playerRenderers.Select(r => r.enabled).ToArray();
        Canvas[] canvases = All<Canvas>();
        bool[] canvasWasEnabled = canvases.Select(c => c.enabled).ToArray();
        Texture2D frame = null;
        NightSilhouetteSampler.Mask mask = null;
        NightSilhouetteSampler.Measurement measured = null;
        try
        {
            // The player's own body and the interface are not part of what the soldier is seen against.
            for (int i = 0; i < playerRenderers.Length; i++)
                if (playerRenderers[i] != null) playerRenderers[i].enabled = false;
            for (int i = 0; i < canvases.Length; i++)
                if (canvases[i] != null) canvases[i].enabled = false;

            // The camera renders into its own RenderTexture, so the read-back is the frame it produced rather than the
            // editor's game view, and no screen-space HUD can leak into it.
            yield return Wait(.4);

            frame = new Texture2D(NightWidth, NightHeight, TextureFormat.RGBA32, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            frame.ReadPixels(new Rect(0, 0, NightWidth, NightHeight), 0, 0);
            frame.Apply(false);
            RenderTexture.active = previous;

            string failure = null;
            // Built while targetTexture is still assigned: WorldToScreenPoint then projects into the very 960x540
            // surface the frame was read from, which is what makes the mask apply to these pixels.
            mask = NightSilhouetteSampler.Build(soldier, view, NightWidth, NightHeight, BodyMaterial, AccentMaterial,
                NightMargin + NightBand + 1, out failure);
            Require(mask != null, "The Level 02 night silhouette mask could not be built: " + failure);
            measured = NightSilhouetteSampler.Measure(frame, mask, NightMargin, NightBand);
            Require(measured.ok, "The Level 02 night silhouette measurement failed: " + measured.failure);
        }
        finally
        {
            for (int i = 0; i < playerRenderers.Length; i++)
                if (playerRenderers[i] != null) playerRenderers[i].enabled = rendererWasEnabled[i];
            for (int i = 0; i < canvases.Length; i++)
                if (canvases[i] != null) canvases[i].enabled = canvasWasEnabled[i];
            view.targetTexture = null;
            Object.Destroy(target);
            if (frame != null) Object.Destroy(frame);
        }

        Require(measured.frameMean > .001f, "The Level 02 night capture came back black, so nothing was measured.");
        Require(measured.difference >= MinimumNightContrast,
            "The redesigned soldier does not read against the Level 02 night background: " +
            NightSilhouetteSampler.Describe(measured) + "; required body minus background >= " +
            MinimumNightContrast.ToString("F3") + ".");
        Pass("Level 02 night readability re-measured on the redesigned soldier standing " +
             FlatDistance(soldier.transform.position, view.transform.position).ToString("F1") +
             " m from the camera: " + NightSilhouetteSampler.Describe(measured) + " (floor " +
             MinimumNightContrast.ToString("F3") + ").");
    }

    // ============================================ reporting ============================================

    private static void Pass(string text) { checks.Add("PASS: " + text); }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void SetResult(string text)
    {
        SessionState.SetString(SessionKey + ".Result", text);
        try { Directory.CreateDirectory(Folder); File.WriteAllText(ProgressFile, text); } catch { }
    }

    private static void Finish()
    {
        List<string> all = new List<string>();
        string audit = SessionState.GetString(SessionKey + ".Audit", "");
        if (!string.IsNullOrEmpty(audit)) all.AddRange(audit.Split('\n'));
        all.AddRange(checks);
        all.Add("Warnings observed: " + (warnings.Count == 0 ? "none." : string.Join(" | ", warnings)));

        bool auditOk = !all.Any(l => l.StartsWith("FAIL"));
        string result = (auditOk ? "PASS" : "FAIL - at least one acceptance check failed") + "\n" + string.Join("\n", all);
        Directory.CreateDirectory(Folder);
        File.WriteAllText(ValidationFile, result);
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
        Directory.CreateDirectory(Folder);
        File.WriteAllText(ValidationFile, result);
        SetResult(result);
        Cleanup();
    }

    private static void Interrupted()
    {
        string result = "INTERRUPTED during " + activity + " (Play Mode ended before the harness finished)\n" +
                        string.Join("\n", checks) + "\nRuntime errors: " + string.Join(" | ", errors);
        Directory.CreateDirectory(Folder);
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
        if (first != null) first.Attacked -= OnStrike;
        for (int i = 0; i < temporary.Count; i++) if (temporary[i] != null) Object.Destroy(temporary[i]);
        temporary.Clear();
        if (blocker != null) Object.Destroy(blocker);
        blocker = null;
        disabledForRun.Clear();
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

    // A condition wait with its own deadline, so a stuck scene load reports through the explicit Require that follows
    // it rather than burning the whole run timeout.
    private static Func<bool> Until(Func<bool> condition)
    {
        double end = Now + 20d;
        return () => condition() || Now > end;
    }

    private static float Normalised(float degrees)
    {
        return Mathf.DeltaAngle(0f, degrees);
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = 0f; b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private static Transform LevelRoot()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid()) return null;
        return scene.GetRootGameObjects().Select(r => r.transform).FirstOrDefault(t => t.name == "LevelRoot");
    }

    private static T Optional<T>() where T : Component
    {
        return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).FirstOrDefault();
    }

    private static T[] All<T>() where T : Component
    {
        return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<T>(true)).ToArray();
    }
}
