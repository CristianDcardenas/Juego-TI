using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using JuegoTI.Enemies;
using JuegoTI.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace JuegoTI.EditorTools
{
    /// <summary>
    /// Read-only authoring check for the boss encounter. Writes a compact report to
    /// .Aura/Automation/Boss/Verify.txt so nothing large travels back through the editor bridge.
    /// </summary>
    public static class BossVerifyTools
    {
        private const string ReportPath = ".Aura/Automation/Boss/Verify.txt";

        private static readonly string[] Levels =
        {
            "Assets/Scenes/Level01_CursedForest.unity",
            "Assets/Scenes/Level02_CorruptedRuins.unity"
        };

        private static readonly StringBuilder Log = new StringBuilder();

        public static void Run()
        {
            Log.Length = 0;

            try
            {
                DumpPrefab("Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab", "REGULAR L01");
                DumpPrefab("Assets/Game/Prefabs/Enemies/BasicEnemy.prefab", "REGULAR L02");
                DumpPrefab("Assets/Game/Prefabs/Enemies/BasicEnemy_Level01_Boss.prefab", "BOSS L01");
                DumpPrefab("Assets/Game/Prefabs/Enemies/BasicEnemy_Level02_Boss.prefab", "BOSS L02");
                DumpConfig("Assets/Game/Config/EnemyConfig_BasicEnemy.asset");
                DumpConfig("Assets/Game/Config/EnemyConfig_Boss_Level01.asset");
                DumpConfig("Assets/Game/Config/EnemyConfig_Boss_Level02.asset");
                DumpScenes();
            }
            catch (Exception error)
            {
                Log.AppendLine("VERIFY FAILED: " + error);
            }

            try
            {
                string full = Path.GetFullPath(ReportPath);
                Directory.CreateDirectory(Path.GetDirectoryName(full) ?? ".");
                File.WriteAllText(full, Log.ToString());
            }
            catch (Exception error)
            {
                Debug.LogError("[BossVerify] " + error.Message);
            }
        }

        private static void DumpPrefab(string path, string label)
        {
            Log.AppendLine("=== " + label + " " + path + " ===");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) { Log.AppendLine("  MISSING"); return; }

            Transform visual = FindDeep(prefab.transform, "Visual");
            Log.AppendLine("  visual localScale " + (visual != null ? visual.localScale.ToString("0.00") : "MISSING"));

            var capsule = prefab.GetComponent<CapsuleCollider>();
            Log.AppendLine("  capsule " + (capsule != null
                ? string.Format("r {0:0.00} h {1:0.00} center {2}", capsule.radius, capsule.height, capsule.center.ToString("0.00"))
                : "MISSING"));

            var agent = prefab.GetComponent<NavMeshAgent>();
            Log.AppendLine("  agent " + (agent != null
                ? string.Format("r {0:0.00} h {1:0.00} speed {2} stop {3}", agent.radius, agent.height, agent.speed, agent.stoppingDistance)
                : "MISSING"));

            var health = prefab.GetComponent<EnemyHealth>();
            var controller = prefab.GetComponent<EnemyController>();
            Log.AppendLine("  health.config " + ConfigName(health != null ? health.Configuration : null) +
                           " | controller.config " + ConfigName(controller != null ? controller.Configuration : null));

            var boss = prefab.GetComponent<EnemyBoss>();
            if (boss == null) Log.AppendLine("  EnemyBoss ABSENT (expected on regular enemies only)");
            else
            {
                Log.AppendLine(string.Format("  EnemyBoss name '{0}' tier {1} health wired {2} alive {3}",
                    boss.DisplayName, boss.EncounterTier, boss.Health != null, boss.IsAlive));
            }

            if (visual == null) return;

            var renderers = visual.GetComponentsInChildren<MeshRenderer>(true);
            var materials = new List<string>();
            foreach (var renderer in renderers)
            {
                string name = renderer.sharedMaterial != null ? renderer.sharedMaterial.name : "<none>";
                if (!materials.Contains(name)) materials.Add(name);
            }
            Log.AppendLine("  renderers " + renderers.Length + " | distinct materials " + materials.Count +
                           " | " + string.Join(", ", materials));

            int details = 0;
            var detailNames = new List<string>();
            foreach (var transform in visual.GetComponentsInChildren<Transform>(true))
            {
                if (!transform.name.StartsWith("Boss")) continue;
                details++;
                if (detailNames.Count < 8) detailNames.Add(transform.name);
            }
            Log.AppendLine("  boss detail parts " + details + (details > 0 ? " | " + string.Join(", ", detailNames) : ""));

            int strayColliders = 0;
            foreach (var collider in visual.GetComponentsInChildren<Collider>(true)) strayColliders++;
            Log.AppendLine("  colliders inside Visual " + strayColliders + (strayColliders == 0 ? " (clean)" : " (LEAK)"));
        }

        private static void DumpConfig(string path)
        {
            var config = AssetDatabase.LoadAssetAtPath<EnemyConfig>(path);
            Log.AppendLine("=== CONFIG " + path + " ===");
            if (config == null) { Log.AppendLine("  MISSING"); return; }
            Log.AppendLine(string.Format("  hp {0} speed {1} damage {2} cooldown {3} reach {4}/{5} eye {6} death {7} valid {8}",
                config.MaxHealth, config.MoveSpeed, config.Damage, config.AttackCooldown,
                config.MeleeRange, config.MeleeReleaseRange, config.EyeHeight, config.DeathVisualLifetime, config.IsValid));
        }

        private static void DumpScenes()
        {
            foreach (string path in Levels)
            {
                Log.AppendLine("=== SCENE " + path + " ===");
                Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    if (!scene.IsValid()) { Log.AppendLine("  could not open"); continue; }

                    WaveManager waveManager = null;
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        waveManager = root.GetComponentInChildren<WaveManager>(true);
                        if (waveManager != null) break;
                    }
                    if (waveManager == null) { Log.AppendLine("  WaveManager MISSING"); continue; }

                    var so = new SerializedObject(waveManager);
                    var waves = so.FindProperty("enemiesPerWave");
                    var values = new List<string>();
                    for (int i = 0; i < waves.arraySize; i++) values.Add(waves.GetArrayElementAtIndex(i).intValue.ToString());

                    Log.AppendLine("  waves [" + string.Join(", ", values) + "] maxAlive " +
                                   so.FindProperty("maxSimultaneousAlive").intValue +
                                   " enemyPrefab " +
                                   (so.FindProperty("enemyPrefab").objectReferenceValue as GameObject)?.name);
                    SerializedProperty bossProp = so.FindProperty("bossPrefab");
                    Log.AppendLine("  bossPrefab " + (bossProp == null ? "FIELD ABSENT"
                        : bossProp.objectReferenceValue != null ? ((GameObject)bossProp.objectReferenceValue).name : "NULL") +
                        " bossWaveIndex " + (so.FindProperty("bossWaveIndex") == null ? "FIELD ABSENT" : so.FindProperty("bossWaveIndex").intValue.ToString()));

                    Log.AppendLine("  HasBossConfigured " + waveManager.HasBossConfigured +
                                   " BossWaveNumber " + waveManager.BossWaveNumber +
                                   " TotalWaveCount " + waveManager.TotalWaveCount);
                }
                finally
                {
                    if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                }
            }
        }

        private static string ConfigName(EnemyConfig config) => config == null ? "NULL" : config.name;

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
}
