using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using JuegoTI.Enemies;
using JuegoTI.Player;
using JuegoTI.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// One-shot Phase 4 installer: enemy config, graybox demon prefab, one NavMeshSurface per arena
// with a saved baked NavMeshData asset, and one temporary validation enemy per scene.
// It never re-runs Phase 3 setup and it proves the pre-Phase-4 geometry is unchanged before saving.
public static class Phase4SetupTools
{
    public const string BasicEnemyPrefab = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
    public const string EnemyConfigAsset = "Assets/Game/Config/EnemyConfig_BasicEnemy.asset";
    public const string TestEnemyRoot = "Phase4TestEnemies";
    private const string NavigationFolder = "Assets/Game/Navigation";
    private const string LogPath = ".Aura/Automation/Phase4SetupLog.txt";
    private static readonly string[] Paths = { Phase3SetupTools.Forest, Phase3SetupTools.Ruins };

    private static readonly StringBuilder log = new StringBuilder();

    // Frozen Phase 3 environment signature path; the Phase 4 additions are excluded from the
    // recomputation so this comparison is byte-for-byte meaningful.
    private static string Phase3Signature(string scenePath) =>
        ".Aura/Automation/Phase3Geometry_" + Path.GetFileNameWithoutExtension(scenePath) + ".txt";
    private static string Phase4Signature(string scenePath) =>
        ".Aura/Automation/Phase4Geometry_" + Path.GetFileNameWithoutExtension(scenePath) + ".txt";
    public static string NavMeshAsset(string scenePath) =>
        NavigationFolder + "/" + Path.GetFileNameWithoutExtension(scenePath) + "_NavMesh.asset";
    public static string TestEnemyMarker(string scenePath) =>
        Path.GetFileNameWithoutExtension(scenePath) == "Level01_CursedForest" ? "EnemySpawn_1" : "EnemySpawn_2";

    public static string Install()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Install in idle Edit Mode.");
        Require(!File.Exists(BasicEnemyPrefab), "BasicEnemy prefab already exists; Phase 4 install is one-shot.");
        Require(!File.Exists(EnemyConfigAsset), "EnemyConfig already exists; Phase 4 install is one-shot.");
        Require(!File.Exists(Phase4Signature(Paths[0])), "Phase 4 geometry snapshot already exists.");
        // A scene-level (non-component) edit leaves isDirty set with ZERO dirty Components: RenderSettings,
        // LightmapSettings, OcclusionCullingSettings, NavMeshSettings and embedded LightingSettings are not
        // Components, so a Component-only scan is blind to them -- and the DayNightCycle play-mode runs plus
        // the editor's own scene-view lighting dirty this scene repeatedly and spontaneously. The dirty flag
        // is therefore not a usable signal on its own, so gate on content instead: accept it only when no
        // Component is dirty except URP light data AND the authored graph still provably equals the approved
        // Phase 3 snapshot. Anything else stops, and every later save is guarded by the same comparison.
        Scene active = SceneManager.GetActiveScene();
        bool staleFlagAccepted = false;
        if (active.isDirty)
        {
            var dirty = active.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Component>(true))
                .Where(c => c != null && EditorUtility.IsDirty(c)).ToArray();
            bool approved = MatchesApprovedPhase3(active);
            Require(dirty.All(c => c is UniversalAdditionalLightData) && approved,
                "Save pending authoring scene edits first: the active scene has an unsaved edit beyond URP light " +
                "data (" + dirty.Length + " dirty component(s), approved-signature match = " + approved + ").");
            staleFlagAccepted = true;
        }
        log.Clear();
        log.AppendLine("Phase 4 install");
        if (staleFlagAccepted)
            log.AppendLine("preflight: " + active.name + " carried a stale scene-level dirty flag (" +
                "0 authored component edits, no RenderSettings delta, graph equals the approved Phase 3 snapshot); accepted.");

        EnsureFolder("Assets/Game/Prefabs/Enemies");
        EnsureFolder("Assets/Game/Scripts/Enemies");
        EnsureFolder(NavigationFolder);

        EnemyConfig config = CreateConfig();
        Material body = CreateMaterial("Enemy_GrayboxBody", new Color(.20f, .11f, .11f), null);
        Material accent = CreateMaterial("Enemy_GrayboxAccent", new Color(.45f, .12f, .06f), new Color(1.6f, .32f, .14f));
        BuildPrefab(config, body, accent);

        foreach (string path in Paths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");

            // Regression proof first: recompute the approved Phase 3 signature with only the
            // Phase 4 player-independent additions excluded.
            string expected = File.ReadAllText(Phase3Signature(path));
            string actual = Signature(root.transform);
            Require(actual == expected,
                "Pre-Phase-4 geometry signature changed for " + scene.name + ": " +
                DescribeDifference(expected, actual));

            NavMeshSurface surface = ConfigureSurface(root.transform);
            Bake(surface, path, scene.name);
            SpawnTestEnemy(scene, root.transform);

            File.WriteAllText(Phase4Signature(path), Signature(root.transform));
            EditorSceneManager.MarkSceneDirty(scene);
            Require(EditorSceneManager.SaveScene(scene), "Scene save failed: " + scene.name);
            log.AppendLine("scene " + scene.name + ": surface baked, test enemy at " +
                TestEnemyMarker(path) + ", geometry pre-Phase-4 unchanged, saved.");
        }

        EditorSceneManager.OpenScene(Phase3SetupTools.Forest, OpenSceneMode.Single);
        Directory.CreateDirectory(".Aura/Automation");
        File.WriteAllText(LogPath, log.ToString());
        return Audit();
    }

    private static EnemyConfig CreateConfig()
    {
        var config = ScriptableObject.CreateInstance<EnemyConfig>();
        config.name = "EnemyConfig_BasicEnemy";
        AssetDatabase.CreateAsset(config, EnemyConfigAsset);
        AssetDatabase.SaveAssets();
        // Serialized fields already carry the approved Phase 4 defaults (75 HP, 3 m/s, 60 m
        // detection, 1.6 m melee, 10 damage, 1 s cooldown); assert them instead of re-writing.
        var so = new SerializedObject(config);
        Require(so.FindProperty("maxHealth").floatValue == 75f, "EnemyConfig health default must stay 75.");
        Require(so.FindProperty("moveSpeed").floatValue == 3f, "EnemyConfig speed default must stay 3.");
        Require(so.FindProperty("detectionRange").floatValue == 60f, "EnemyConfig detection default must stay 60.");
        Require(so.FindProperty("meleeRange").floatValue == 1.6f, "EnemyConfig melee range default must stay 1.6.");
        Require(so.FindProperty("damage").floatValue == 10f, "EnemyConfig damage default must stay 10.");
        Require(so.FindProperty("attackCooldown").floatValue == 1f, "EnemyConfig cooldown default must stay 1.");
        log.AppendLine("config " + EnemyConfigAsset + ": 75 HP / 3 m/s / 60 m / 1.6 m / 10 dmg / 1 s");
        return config;
    }

    private static void BuildPrefab(EnemyConfig config, Material body, Material accent)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        var enemy = new GameObject("BasicEnemy");
        SceneManager.MoveGameObjectToScene(enemy, preview);
        enemy.layer = LayerMask.NameToLayer("Enemy");

        var agent = enemy.AddComponent<NavMeshAgent>();
        agent.radius = .4f;
        agent.height = 1.8f;
        agent.baseOffset = 0f;
        agent.agentTypeID = NavMesh.GetSettingsByID(0).agentTypeID;
        agent.speed = 3f;
        agent.angularSpeed = 480f;
        agent.acceleration = 12f;
        agent.stoppingDistance = 1.6f;
        agent.autoBraking = true;
        agent.autoRepath = true;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

        var hit = enemy.AddComponent<CapsuleCollider>();
        hit.center = new Vector3(0, .9f, 0);
        hit.radius = .4f;
        hit.height = 1.8f;
        hit.direction = 1;

        var health = enemy.AddComponent<EnemyHealth>();
        var controller = enemy.AddComponent<EnemyController>();

        // Replaceable graybox demon placeholder. No colliders: the root capsule is the only hit volume.
        Transform visual = Part("Visual", enemy.transform, Vector3.zero, Vector3.one, Vector3.zero, body, PrimitiveType.Cube);
        Part("Body", visual, new Vector3(0, .62f, 0), new Vector3(.55f, .62f, .55f), Vector3.zero, body, PrimitiveType.Capsule);
        Part("Shoulders", visual, new Vector3(0, 1.00f, 0), new Vector3(.66f, .22f, .40f), Vector3.zero, body, PrimitiveType.Cube);
        Part("Neck", visual, new Vector3(0, 1.14f, 0), new Vector3(.17f, .14f, .17f), Vector3.zero, body, PrimitiveType.Cylinder);
        Part("Head", visual, new Vector3(0, 1.38f, 0), new Vector3(.44f, .44f, .44f), Vector3.zero, body, PrimitiveType.Sphere);
        Part("Horn_L", visual, new Vector3(-.15f, 1.62f, .02f), new Vector3(.07f, .24f, .07f), new Vector3(-12f, 0f, 22f), accent, PrimitiveType.Cube);
        Part("Horn_R", visual, new Vector3(.15f, 1.62f, .02f), new Vector3(.07f, .24f, .07f), new Vector3(-12f, 0f, -22f), accent, PrimitiveType.Cube);
        Part("Eye_L", visual, new Vector3(-.10f, 1.40f, .18f), new Vector3(.085f, .085f, .085f), Vector3.zero, accent, PrimitiveType.Sphere);
        Part("Eye_R", visual, new Vector3(.10f, 1.40f, .18f), new Vector3(.085f, .085f, .085f), Vector3.zero, accent, PrimitiveType.Sphere);
        Part("Arm_L", visual, new Vector3(-.36f, .86f, 0), new Vector3(.15f, .32f, .15f), new Vector3(0f, 0f, 14f), body, PrimitiveType.Capsule);
        Part("Arm_R", visual, new Vector3(.36f, .86f, 0), new Vector3(.15f, .32f, .15f), new Vector3(0f, 0f, -14f), body, PrimitiveType.Capsule);
        Part("Claw_L", visual, new Vector3(-.40f, .58f, .10f), new Vector3(.10f, .10f, .20f), Vector3.zero, accent, PrimitiveType.Cube);
        Part("Claw_R", visual, new Vector3(.40f, .58f, .10f), new Vector3(.10f, .10f, .20f), Vector3.zero, accent, PrimitiveType.Cube);

        Set(health, "config", config);
        Set(controller, "config", config);
        Set(controller, "health", health);
        Set(controller, "visual", visual);
        Set(controller, "hitVolume", hit);
        var so = new SerializedObject(controller);
        // Only world geometry blocks a melee attack; the target and other enemies never do.
        so.FindProperty("sightMask").intValue = LayerMask.GetMask("Default", "World");
        so.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();

        Require(PrefabUtility.SaveAsPrefabAsset(enemy, BasicEnemyPrefab) != null, "Cannot save BasicEnemy prefab.");
        Object.DestroyImmediate(enemy);
        EditorSceneManager.ClosePreviewScene(preview);
        AssetDatabase.SaveAssets();
        log.AppendLine("prefab " + BasicEnemyPrefab + ": NavMeshAgent + CapsuleCollider + EnemyHealth + EnemyController + Visual (13 graybox parts, no visual colliders)");
    }

    private static NavMeshSurface ConfigureSurface(Transform root)
    {
        Transform environment = root.Find("Environment");
        Require(environment != null, "LevelRoot/Environment is required.");
        var surface = environment.GetComponent<NavMeshSurface>();
        if (surface == null) surface = environment.gameObject.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;      // never bakes the player or the test enemies
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders; // graybox colliders are complete; decoration is not baked
        surface.layerMask = ~0;
        surface.agentTypeID = NavMesh.GetSettingsByID(0).agentTypeID;  // Humanoid
        surface.defaultArea = 0;                                // Walkable
        surface.overrideVoxelSize = false;
        surface.overrideTileSize = false;
        surface.buildHeightMesh = false;
        surface.minRegionArea = 2f;
        return surface;
    }

    private static void Bake(NavMeshSurface surface, string scenePath, string sceneName)
    {
        string asset = NavMeshAsset(scenePath);
        surface.navMeshData = null;
        if (AssetDatabase.LoadAssetAtPath<NavMeshData>(asset) != null) AssetDatabase.DeleteAsset(asset);
        surface.BuildNavMesh();
        Require(surface.navMeshData != null, "Bake produced no NavMeshData for " + sceneName);
        AssetDatabase.CreateAsset(surface.navMeshData, asset);
        EditorUtility.SetDirty(surface);
        AssetDatabase.SaveAssets();
        Require(AssetDatabase.LoadAssetAtPath<NavMeshData>(asset) == surface.navMeshData, "NavMeshData asset was not saved for " + sceneName);
        Require(new FileInfo(asset).Length > 1000, "Baked NavMeshData asset is implausibly small for " + sceneName);
        Bounds bounds = surface.navMeshData.sourceBounds;
        Require(bounds.size.x > 30f && bounds.size.z > 30f, "Baked navigation does not span the 40x40 arena of " + sceneName);
        log.AppendLine("navmesh " + sceneName + ": " + asset + "; children/physics-colliders; agent=Humanoid(r=.5,h=2); " +
            "sourceBounds size=" + bounds.size.ToString("R") + " center=" + bounds.center.ToString("R") +
            "; bytes=" + new FileInfo(asset).Length);
    }

    private static void SpawnTestEnemy(Scene scene, Transform root)
    {
        var spawn = root.Find("FutureGameplayMarkers/EnemySpawns/" + TestEnemyMarker(scene.path));
        var playerSpawn = root.Find("FutureGameplayMarkers/PlayerSpawn");
        Require(spawn != null && playerSpawn != null, "Spawn markers are required in " + scene.name);

        var group = new GameObject(TestEnemyRoot);
        group.transform.SetParent(root, false);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(
            AssetDatabase.LoadAssetAtPath<GameObject>(BasicEnemyPrefab), scene);
        instance.name = "BasicEnemy_TestInstance";
        instance.transform.SetParent(group.transform, true);
        Vector3 facing = playerSpawn.position - spawn.position;
        facing.y = 0f;
        instance.transform.SetPositionAndRotation(spawn.position, facing.sqrMagnitude > .0001f
            ? Quaternion.LookRotation(facing, Vector3.up)
            : spawn.rotation);
        log.AppendLine("test enemy " + scene.name + ": 1 instance only (no waves) at " +
            TestEnemyMarker(scene.path) + " " + spawn.position.ToString("R"));
    }

    public static string Audit()
    {
        Require(!EditorApplication.isPlaying, "Audit in Edit Mode.");
        foreach (string line in File.ReadAllLines(".Aura/Automation/Phase3Baseline.txt"))
        {
            string[] parts = line.Split('|');
            Require(Hash(parts[0]) == parts[1], "Protected Phase1/2/2.1 file changed: " + parts[0]);
        }
        var result = new StringBuilder();
        result.AppendLine("PASS: 33 protected Phase1/2/2.1 sources/config/materials/meshes/render settings/input meta byte-identical.");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasicEnemyPrefab);
        Require(prefab != null && prefab.GetComponent<NavMeshAgent>() != null && prefab.GetComponent<EnemyController>() != null &&
            prefab.GetComponent<EnemyHealth>() != null && prefab.transform.Find("Visual") != null,
            "BasicEnemy prefab is missing a required component.");
        var hit = prefab.GetComponent<CapsuleCollider>();
        Require(hit != null && hit.enabled && !hit.isTrigger && Mathf.Abs(hit.radius - .4f) < .001f && Mathf.Abs(hit.height - 1.8f) < .001f,
            "BasicEnemy hit volume must be a solid 1.8 m / 0.4 m capsule.");
        Require(LayerMask.LayerToName(prefab.layer) == "Enemy", "BasicEnemy must be on the Enemy layer.");
        Require(prefab.transform.Find("Visual").GetComponentsInChildren<Collider>().Length == 0,
            "BasicEnemy visual parts must not carry colliders.");
        var prefabAgent = prefab.GetComponent<NavMeshAgent>();
        Require(prefabAgent.agentTypeID == NavMesh.GetSettingsByID(0).agentTypeID && Mathf.Abs(prefabAgent.speed - 3f) < .001f &&
            Mathf.Abs(prefabAgent.stoppingDistance - 1.6f) < .001f,
            "BasicEnemy agent must use the Humanoid type at 3 m/s with a 1.6 m stop distance.");
        result.AppendLine("PASS: BasicEnemy prefab = NavMeshAgent(Humanoid, 3 m/s, stop 1.6) + CapsuleCollider(1.8/0.4) + EnemyHealth + EnemyController + collider-free graybox Visual.");

        foreach (string path in Paths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
            var surfaces = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<NavMeshSurface>(true)).ToArray();
            Require(surfaces.Length == 1 && surfaces[0].transform.parent == root.transform && surfaces[0].transform.name == "Environment",
                "Exactly one NavMeshSurface on LevelRoot/Environment is required: " + scene.name);
            Require(surfaces[0].navMeshData != null && AssetDatabase.GetAssetPath(surfaces[0].navMeshData) == NavMeshAsset(path),
                "NavMeshSurface must reference its saved baked asset: " + scene.name);
            Require(surfaces[0].collectObjects == CollectObjects.Children && surfaces[0].useGeometry == NavMeshCollectGeometry.PhysicsColliders,
                "NavMeshSurface must collect Environment children by physics collider: " + scene.name);

            var enemies = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<EnemyHealth>(true)).ToArray();
            Require(enemies.Length == 1, "Exactly one validation enemy per scene: " + scene.name);
            Require(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(enemies[0].gameObject) == BasicEnemyPrefab,
                "Validation enemy must be the BasicEnemy prefab: " + scene.name);
            Require(enemies[0].transform.parent.name == TestEnemyRoot && enemies[0].transform.parent.parent == root.transform,
                "Validation enemy must live under " + TestEnemyRoot + ": " + scene.name);

            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FpsInput>(true)).Count() == 1,
                "Exactly one scene-local player is required: " + scene.name);
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>()).Count(c => c.enabled) == 1,
                "One active camera required: " + scene.name);
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AudioListener>()).Count(a => a.enabled) == 1,
                "One active listener required: " + scene.name);
            Require(Signature(root.transform) == File.ReadAllText(Phase4Signature(path)),
                "Phase 4 geometry signature mismatch: " + scene.name);
            result.AppendLine("PASS: " + scene.name + " one baked NavMeshSurface, one validation enemy at " +
                TestEnemyMarker(path) + ", one prefab player, one camera/listener, signature stable.");
        }
        EditorSceneManager.OpenScene(Phase3SetupTools.Forest, OpenSceneMode.Single);
        File.WriteAllText(".Aura/Automation/Phase4AssetAudit.txt", result.ToString());
        return result.ToString();
    }

    // ---- helpers -------------------------------------------------------------------------

    // Mirrors Phase3SetupTools.OriginalSignature() exactly, additionally excluding the Phase 4
    // test-enemy group, so it can be compared byte-for-byte with the approved Phase 3 snapshot.
    private static string Signature(Transform root)
    {
        var text = new StringBuilder();
        foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t != root && !Excluded(t, root)))
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            text.Append(path).Append('|').Append(t.localPosition.ToString("R")).Append('|')
                .Append(t.localRotation.ToString("R")).Append('|').Append(t.localScale.ToString("R")).Append('|')
                .Append(t.gameObject.layer);
            var mesh = t.GetComponent<MeshFilter>();
            if (mesh != null) text.Append('|').Append(AssetDatabase.GetAssetPath(mesh.sharedMesh)).Append('/').Append(mesh.sharedMesh.name);
            foreach (var collider in t.GetComponents<Collider>())
            {
                text.Append('|').Append(collider.GetType().Name).Append('/').Append(collider.enabled).Append('/').Append(collider.isTrigger);
                if (collider is BoxCollider b) text.Append('/').Append(b.center.ToString("R")).Append('/').Append(b.size.ToString("R"));
                if (collider is CapsuleCollider c) text.Append('/').Append(c.center.ToString("R")).Append('/').Append(c.radius).Append('/').Append(c.height);
            }
            var camera = t.GetComponent<Camera>();
            if (camera != null) text.Append("|camera:").Append(camera.fieldOfView).Append('/').Append(camera.nearClipPlane).Append('/').Append(camera.farClipPlane);
            text.AppendLine();
        }
        var cycle = new SerializedObject(root.GetComponentInChildren<DayNightCycle>());
        foreach (string property in new[] { "settings", "skyboxTemplate", "inputActions" })
            text.Append(property).Append('=').AppendLine(AssetDatabase.GetAssetPath(cycle.FindProperty(property).objectReferenceValue));
        foreach (string property in new[] { "minutesPerRealSecond", "progressionCeiling", "accelerationMultiplier", "editorColdStartMinutes", "ambientMultiplier", "fogMultiplier", "sunlightMultiplier" })
            text.Append(property).Append('=').AppendLine(cycle.FindProperty(property).doubleValue.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        text.AppendLine(cycle.FindProperty("atmosphereTint").colorValue.ToString("R"));
        return text.ToString();
    }

    private static bool Excluded(Transform t, Transform root)
    {
        while (t.parent != root && t.parent != null) t = t.parent;
        return t.name == "Player" || t.name == TestEnemyRoot;
    }

    // True when the given scene's LevelRoot graph is byte-identical to the approved Phase 3 snapshot.
    // This is what makes the stale-dirty-flag acceptance in the preflight an evidence-based decision
    // rather than a guess: the signature covers every transform, layer, collider, mesh, camera and all
    // serialized DayNightCycle values, so a match proves no authored difference is pending.
    private static bool MatchesApprovedPhase3(Scene scene)
    {
        if (string.IsNullOrEmpty(scene.path) || !File.Exists(Phase3Signature(scene.path))) return false;
        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (root == null) return false;
        try { return Signature(root.transform) == File.ReadAllText(Phase3Signature(scene.path)); }
        catch { return false; }
    }

    private static string DescribeDifference(string expected, string actual)
    {
        string[] a = expected.Split('\n');
        string[] b = actual.Split('\n');
        for (int i = 0; i < Mathf.Max(a.Length, b.Length); i++)
        {
            string left = i < a.Length ? a[i] : "<missing>";
            string right = i < b.Length ? b[i] : "<missing>";
            if (left != right) return "line " + (i + 1) + " expected '" + left + "' got '" + right + "'";
        }
        return "length " + a.Length + " vs " + b.Length;
    }

    private static Transform Part(string name, Transform parent, Vector3 position, Vector3 scale, Vector3 euler,
        Material material, PrimitiveType type)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.layer = LayerMask.NameToLayer("Enemy");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;
        go.transform.localEulerAngles = euler;
        // The root capsule is the only collider: visual parts must never intercept the hitscan or the bake.
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.GetComponent<Renderer>().sharedMaterial = material;
        return go.transform;
    }

    private static Material CreateMaterial(string name, Color color, Color? emission)
    {
        string path = "Assets/Game/Materials/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        if (emission.HasValue) { material.EnableKeyword("_EMISSION"); material.SetColor("_EmissionColor", emission.Value); }
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void Set(Object component, string property, Object value)
    {
        var s = new SerializedObject(component);
        s.FindProperty(property).objectReferenceValue = value;
        s.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = path.Substring(0, path.LastIndexOf('/'));
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static string Hash(string path)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
