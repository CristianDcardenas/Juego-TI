using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using JuegoTI.Enemies;
using JuegoTI.Player;
using JuegoTI.UI;
using JuegoTI.Waves;
using JuegoTI.World;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// One-shot Phase 5 installer: removes the temporary Phase4TestEnemies placeholder from both scenes,
// installs one configured WaveManager under LevelRoot in both scenes referencing BasicEnemy.prefab
// and the four existing EnemySpawn_1..4 markers, wires GameHud.waveManager, and proves pre-Phase-5
// arena geometry / lighting / NavMesh / Phase3Baseline are untouched.
public static class Phase5SetupTools
{
    public const string BasicEnemyPrefab = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
    public const string WaveManagerName = "WaveManager";
    private const string LogPath = ".Aura/Automation/Phase5SetupLog.txt";
    private static readonly string[] Paths = { Phase3SetupTools.Forest, Phase3SetupTools.Ruins };
    private static readonly int[] ExpectedWaves = { 3, 4, 5 };

    private static readonly StringBuilder log = new StringBuilder();

    private static string Phase3Signature(string scenePath) =>
        ".Aura/Automation/Phase3Geometry_" + Path.GetFileNameWithoutExtension(scenePath) + ".txt";
    private static string Phase5Signature(string scenePath) =>
        ".Aura/Automation/Phase5Geometry_" + Path.GetFileNameWithoutExtension(scenePath) + ".txt";

    public static string Install()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Install in idle Edit Mode.");

        Scene active = SceneManager.GetActiveScene();
        if (active.isDirty)
        {
            var dirty = active.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Component>(true))
                .Where(c => c != null && EditorUtility.IsDirty(c)).ToArray();
            bool approved = MatchesApprovedPhase3(active);
            Require(dirty.All(c => c is UniversalAdditionalLightData) && approved,
                "Save pending authoring scene edits first.");
        }

        log.Clear();
        log.AppendLine("Phase 5 install");

        GameObject enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BasicEnemyPrefab);
        Require(enemyPrefab != null, "BasicEnemy prefab must exist at " + BasicEnemyPrefab);

        foreach (string path in Paths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            GameObject root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");

            string expected = ExpectedBaseline(path);
            string actual = Normalize(Signature(root.transform));
            Require(actual == expected,
                "Pre-Phase-5 geometry signature changed for " + scene.name + ": " +
                DescribeDifference(expected, actual, 20));

            // Remove temporary Phase4TestEnemies group if present
            Transform testGroup = root.transform.Find(Phase4SetupTools.TestEnemyRoot);
            if (testGroup != null)
            {
                Object.DestroyImmediate(testGroup.gameObject);
                log.AppendLine("scene " + scene.name + ": removed temporary " + Phase4SetupTools.TestEnemyRoot + ".");
            }

            // Remove any existing WaveManager so Install is idempotent if re-run safely
            Transform existingWave = root.transform.Find(WaveManagerName);
            if (existingWave != null)
            {
                Object.DestroyImmediate(existingWave.gameObject);
            }

            Transform spawnsRoot = root.transform.Find("FutureGameplayMarkers/EnemySpawns");
            Require(spawnsRoot != null && spawnsRoot.childCount == 4,
                "Four EnemySpawn markers are required under FutureGameplayMarkers/EnemySpawns in " + scene.name);

            Transform[] markers = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                markers[i] = spawnsRoot.Find("EnemySpawn_" + (i + 1));
                Require(markers[i] != null, "Missing EnemySpawn_" + (i + 1) + " in " + scene.name);
            }

            // Created inactive so WaveManager.Awake() cannot run (and cannot log a validation error) before
            // its prefab / marker / wave-count fields have been written below.
            GameObject waveGo = new GameObject(WaveManagerName);
            waveGo.SetActive(false);
            waveGo.transform.SetParent(root.transform, false);
            WaveManager manager = waveGo.AddComponent<WaveManager>();

            var so = new SerializedObject(manager);
            so.FindProperty("enemyPrefab").objectReferenceValue = enemyPrefab;
            SerializedProperty pointsProp = so.FindProperty("spawnPoints");
            pointsProp.arraySize = markers.Length;
            for (int i = 0; i < markers.Length; i++)
            {
                pointsProp.GetArrayElementAtIndex(i).objectReferenceValue = markers[i];
            }

            SerializedProperty wavesProp = so.FindProperty("enemiesPerWave");
            wavesProp.arraySize = ExpectedWaves.Length;
            for (int i = 0; i < ExpectedWaves.Length; i++)
            {
                wavesProp.GetArrayElementAtIndex(i).intValue = ExpectedWaves[i];
            }

            so.FindProperty("spawnDelay").floatValue = 1.5f;
            so.FindProperty("interWaveDelay").floatValue = 6f;
            so.FindProperty("maxSimultaneousAlive").intValue = 5;
            so.ApplyModifiedPropertiesWithoutUndo();
            waveGo.SetActive(true);

            GameHud hud = root.GetComponentInChildren<GameHud>(true);
            Require(hud != null, "GameHud must exist on Player in " + scene.name);
            var hudSo = new SerializedObject(hud);
            hudSo.FindProperty("waveManager").objectReferenceValue = manager;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            string postInstallSig = Normalize(Signature(root.transform));
            Require(postInstallSig == expected,
                "Post-Phase-5 geometry signature changed for " + scene.name + ": " +
                DescribeDifference(expected, postInstallSig, 20));

            File.WriteAllText(Phase5Signature(path), postInstallSig);
            EditorSceneManager.MarkSceneDirty(scene);
            Require(EditorSceneManager.SaveScene(scene), "Scene save failed: " + scene.name);
            log.AppendLine("scene " + scene.name + ": WaveManager installed (waves 3/4/5, spawnDelay 1.5s, interWaveDelay 6.0s, maxAlive 5), 4 markers wired, HUD wired, saved.");
        }

        EditorSceneManager.OpenScene(Phase3SetupTools.Forest, OpenSceneMode.Single);
        Directory.CreateDirectory(".Aura/Automation");
        File.WriteAllText(LogPath, log.ToString());
        return Audit();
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
        Require(prefab != null && prefab.GetComponent<EnemyController>() != null && prefab.GetComponent<EnemyHealth>() != null,
            "BasicEnemy prefab is intact.");
        var cfg = AssetDatabase.LoadAssetAtPath<EnemyConfig>(Phase4SetupTools.EnemyConfigAsset);
        Require(cfg != null && cfg.IsValid && Mathf.Abs(cfg.MaxHealth - 75f) < .001f && Mathf.Abs(cfg.MoveSpeed - 3f) < .001f &&
                Mathf.Abs(cfg.DetectionRange - 60f) < .001f && Mathf.Abs(cfg.MeleeRange - 1.6f) < .001f &&
                Mathf.Abs(cfg.Damage - 10f) < .001f && Mathf.Abs(cfg.AttackCooldown - 1f) < .001f,
            "EnemyConfig_BasicEnemy approved values unchanged.");
        result.AppendLine("PASS: BasicEnemy prefab and EnemyConfig_BasicEnemy (75 HP, 3 m/s, 60 m, 1.6 m, 10 dmg, 1 s) unchanged.");

        foreach (string path in Paths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
            var surfaces = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<NavMeshSurface>(true)).ToArray();
            Require(surfaces.Length == 1 && surfaces[0].navMeshData != null &&
                    AssetDatabase.GetAssetPath(surfaces[0].navMeshData) == Phase4SetupTools.NavMeshAsset(path),
                "Exactly one baked NavMeshSurface required: " + scene.name);

            var managers = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<WaveManager>(true)).ToArray();
            Require(managers.Length == 1, "Exactly one WaveManager required in " + scene.name);
            WaveManager wm = managers[0];
            Require(wm.EnemyPrefab == prefab, "WaveManager must reference BasicEnemy prefab in " + scene.name);
            Require(wm.SpawnPoints != null && wm.SpawnPoints.Count == 4 && wm.SpawnPoints.All(p => p != null),
                "WaveManager must reference all 4 EnemySpawn markers in " + scene.name);
            Require(wm.EnemiesPerWave != null && wm.EnemiesPerWave.SequenceEqual(ExpectedWaves),
                "WaveManager must have wave counts 3, 4, 5 in " + scene.name);
            Require(Mathf.Abs(wm.SpawnDelay - 1.5f) < .001f && Mathf.Abs(wm.InterWaveDelay - 6f) < .001f && wm.MaxSimultaneousAlive == 5,
                "WaveManager delays/maxAlive must be 1.5s / 6s / 5 in " + scene.name);

            var preplacedEnemies = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<EnemyHealth>(true)).ToArray();
            Require(preplacedEnemies.Length == 0, "No pre-placed test enemies should remain in " + scene.name + " (WaveManager spawns them at runtime).");

            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FpsInput>(true)).Count() == 1,
                "Exactly one scene-local player required: " + scene.name);
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>()).Count(c => c.enabled) == 1,
                "One active camera required: " + scene.name);
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AudioListener>()).Count(a => a.enabled) == 1,
                "One active AudioListener required: " + scene.name);
            Require(Normalize(Signature(root.transform)) == ExpectedBaseline(path),
                "Arena geometry/clock signature mismatch in " + scene.name + ": " +
                DescribeDifference(ExpectedBaseline(path), Normalize(Signature(root.transform)), 20));

            result.AppendLine("PASS: " + scene.name + " one WaveManager (3/4/5, 1.5s/6s, max 5, 4 markers), no stale test enemy, one player/camera/listener, baked NavMesh and arena signature intact.");
        }

        EditorSceneManager.OpenScene(Phase3SetupTools.Forest, OpenSceneMode.Single);
        File.WriteAllText(".Aura/Automation/Phase5AssetAudit.txt", result.ToString());
        return result.ToString();
    }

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
        return t.name == "Player" || t.name == Phase4SetupTools.TestEnemyRoot || t.name == WaveManagerName;
    }

    private static bool MatchesApprovedPhase3(Scene scene)
    {
        if (string.IsNullOrEmpty(scene.path) || !File.Exists(Phase3Signature(scene.path))) return false;
        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (root == null) return false;
        try { return Normalize(Signature(root.transform)) == ExpectedBaseline(scene.path); }
        catch { return false; }
    }

    // StringBuilder.AppendLine emits CRLF on Windows while the approved Phase 3 snapshot is stored with LF,
    // so signatures are compared with line endings normalised. Field order and every value are unchanged.
    private static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

    // The approved Phase 3 snapshot predates exactly one deliberately approved Phase 4 change: Phase 4 ran
    // Phase4NavDiagnostic.ApplySpawn1Fix(), which moved Level 02's EnemySpawn_1 off the rubble block its markers
    // were authored under and onto ground-level NavMesh at local (-16.75, 0, 12) (from (-15, 0, 13)). That single
    // documented marker delta is the ONLY difference tolerated; every other transform / layer / mesh / collider /
    // camera / DayNightCycle value must still match the approved Phase 3 snapshot exactly, so any other edit
    // still fails this check.
    private static string ExpectedBaseline(string scenePath)
    {
        string text = Normalize(File.ReadAllText(Phase3Signature(scenePath)));
        if (Path.GetFileNameWithoutExtension(scenePath) == "Level02_CorruptedRuins")
        {
            text = text.Replace(
                "LevelRoot/FutureGameplayMarkers/EnemySpawns/EnemySpawn_1|(-15, 0, 13)|",
                "LevelRoot/FutureGameplayMarkers/EnemySpawns/EnemySpawn_1|(-16.75, 0, 12)|");
        }
        return text;
    }

    // Reports every differing line (capped) rather than only the first, so a mismatch is fully evidenced
    // instead of hiding any additional divergence behind the initial one.
    private static string DescribeDifference(string expected, string actual, int maxLines)
    {
        string[] a = expected.Split('\n');
        string[] b = actual.Split('\n');
        var sb = new StringBuilder();
        int reported = 0;
        for (int i = 0; i < Mathf.Max(a.Length, b.Length); i++)
        {
            string left = i < a.Length ? a[i] : "<missing>";
            string right = i < b.Length ? b[i] : "<missing>";
            if (left == right) continue;
            sb.Append(" [line ").Append(i + 1).Append(" expected '").Append(left).Append("' got '").Append(right).Append("']");
            if (++reported >= maxLines)
            {
                sb.Append(" ...");
                break;
            }
        }
        if (reported == 0) sb.Append(" [line counts differ only: ").Append(a.Length).Append(" vs ").Append(b.Length).Append(']');
        return reported + " differing line(s):" + sb;
    }

    private static string Hash(string path)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
    }

    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
