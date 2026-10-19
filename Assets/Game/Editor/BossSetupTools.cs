using System;
using System.IO;
using System.Text;
using JuegoTI.Enemies;
using JuegoTI.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace JuegoTI.EditorTools
{
    /// <summary>
    /// One-shot, idempotent authoring pass for the per-level boss encounter.
    ///
    /// It only *adds* to what already exists: it raises the shared regular-enemy durability, derives two boss
    /// configs from that same asset, derives boss materials from each level's existing palette, derives both
    /// boss prefabs from the existing enemy prefabs, and then points each level's WaveManager at its boss.
    /// Nothing here touches LevelPortal, the portal vortex, global lighting, fog, post-processing or
    /// environment materials.
    /// </summary>
    public static class BossSetupTools
    {
        private const string BasicConfigPath = "Assets/Game/Config/EnemyConfig_BasicEnemy.asset";
        private const string Boss01ConfigPath = "Assets/Game/Config/EnemyConfig_Boss_Level01.asset";
        private const string Boss02ConfigPath = "Assets/Game/Config/EnemyConfig_Boss_Level02.asset";

        private const string Base01PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
        private const string Base02PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
        private const string Boss01PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01_Boss.prefab";
        private const string Boss02PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level02_Boss.prefab";

        private const string BossMatFolder = "Assets/Game/Materials/Boss";

        private const string Level01Scene = "Assets/Scenes/Level01_CursedForest.unity";
        private const string Level02Scene = "Assets/Scenes/Level02_CorruptedRuins.unity";

        private const string ReportPath = ".Aura/Automation/Boss/Setup.txt";

        // Regular enemies get more durability through the single shared config, which is what makes the larger
        // waves readable: 90 HP is four hits at 25 damage instead of three.
        private const float RegularMaxHealth = 90f;

        // Boss numbers. Damage, attack cooldown and move speed deliberately stay at the authored values; the
        // bosses differ only in health, reach, scale and appearance.
        private const float Boss01MaxHealth = 450f;
        private const float Boss02MaxHealth = 650f;

        // Bumped from 3/4/5 so the quantity increase is real, with a matching alive cap. Wave validation
        // requires every enemiesPerWave entry to be less than or equal to maxSimultaneousAlive.
        private static readonly int[] NewWaves = { 5, 6, 7 };
        private const int NewMaxAlive = 7;

        // 1-based. The boss joins the final wave and counts as one of its living enemies.
        private const int BossWave = 3;

        private const string Boss01Name = "GUARDIÁN DEL BOSQUE";
        private const string Boss02Name = "CAMPEÓN DE LAS RUINAS";

        private static readonly StringBuilder Log = new StringBuilder();

        // Armour plate parts: torso shell, pauldrons, limb guards, helmet and the heavy boots.
        private static readonly string[] ArmorParts =
        {
            "Chest", "VestFront", "VestBack", "VestSide_L", "VestSide_R", "ChestPlate",
            "ShoulderPad_L", "ShoulderPad_R", "ElbowPad_L", "ElbowPad_R",
            "KneePad_L", "KneePad_R", "Helmet", "HelmetRim", "Belt",
            "Glove_L", "Glove_R", "Boot_L", "Boot_R", "PackFlap", "SlungRifle", "FaceMask"
        };

        // Glowing corruption marks that identify the boss at a glance.
        private static readonly string[] AccentParts = { "Chevron_L", "Chevron_R", "Optic", "Antenna", "Backpack" };

        private static readonly string[] EyeParts = { "Visor" };

        public static void Run()
        {
            Log.Length = 0;

            try
            {
                EnsureFolder(BossMatFolder);
                Log.AppendLine("=== Boss setup ===");

                ApplyRegularHealth();
                CreateBossConfigs();

                BossPalette level01 = CreateLevel01Materials();
                BossPalette level02 = CreateLevel02Materials();

                GameObject boss01 = BuildBoss01(level01);
                GameObject boss02 = BuildBoss02(level02);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                PatchScene(Level01Scene, boss01, "Level01_CursedForest");
                PatchScene(Level02Scene, boss02, "Level02_CorruptedRuins");

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Log.AppendLine("RESULT OK");
            }
            catch (Exception error)
            {
                Log.AppendLine("RESULT FAILED: " + error);
            }

            WriteReport();
        }

        // ------------------------------------------------------------------ configs

        private static void ApplyRegularHealth()
        {
            var basic = AssetDatabase.LoadAssetAtPath<EnemyConfig>(BasicConfigPath);
            if (basic == null) throw new Exception("Missing " + BasicConfigPath);
            SetFloat(basic, "maxHealth", RegularMaxHealth);
            Log.AppendLine("Regular enemy maxHealth -> " + RegularMaxHealth);
        }

        private static void CreateBossConfigs()
        {
            MakeBossConfig(Boss01ConfigPath, "EnemyConfig_Boss_Level01", Boss01MaxHealth, 2.3f, 2.8f, 1.9f, 1.15f);
            MakeBossConfig(Boss02ConfigPath, "EnemyConfig_Boss_Level02", Boss02MaxHealth, 2.1f, 2.6f, 1.75f, 1.25f);
        }

        private static void MakeBossConfig(string path, string assetName, float health, float meleeRange,
            float releaseRange, float eyeHeight, float deathLifetime)
        {
            if (AssetDatabase.LoadAssetAtPath<EnemyConfig>(path) != null) AssetDatabase.DeleteAsset(path);
            if (!AssetDatabase.CopyAsset(BasicConfigPath, path))
                throw new Exception("Could not clone " + BasicConfigPath + " -> " + path);

            var config = AssetDatabase.LoadAssetAtPath<EnemyConfig>(path);
            if (config == null) throw new Exception("Clone did not produce " + path);

            SetFloat(config, "maxHealth", health);
            SetFloat(config, "meleeRange", meleeRange);
            SetFloat(config, "meleeReleaseRange", releaseRange);
            SetFloat(config, "eyeHeight", eyeHeight);
            SetFloat(config, "deathVisualLifetime", deathLifetime);
            EditorUtility.SetDirty(config);

            Log.AppendLine(string.Format("Boss config {0}: hp {1}, reach {2}/{3}, eye {4}, death {5}",
                assetName, health, meleeRange, releaseRange, eyeHeight, deathLifetime));
        }

        // ------------------------------------------------------------------ materials

        private struct BossPalette
        {
            public Material Body;
            public Material Armor;
            public Material Accent;
            public Material Eyes;
        }

        private static BossPalette CreateLevel01Materials()
        {
            // Violet-magenta: charred bark body, plate pulled toward violet, magenta corruption and hot eyes.
            var palette = new BossPalette
            {
                Body = CloneMaterial("Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
                    BossMatFolder + "/Boss01_Body.mat", new Color(.17f, .09f, .21f, 1f), null),
                Armor = CloneMaterial("Assets/Game/Materials/EnemySoldier/Soldier_Armor_Forest.mat",
                    BossMatFolder + "/Boss01_Armor.mat", new Color(.30f, .13f, .35f, 1f), null),
                Accent = CloneMaterial("Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
                    BossMatFolder + "/Boss01_Accent.mat", new Color(.52f, .12f, .50f, 1f),
                    new Color(.85f * 2.2f, .16f * 2.2f, .82f * 2.2f, 1f)),
                Eyes = CloneMaterial("Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat",
                    BossMatFolder + "/Boss01_Eyes.mat", new Color(1f, .28f, .96f, 1f),
                    new Color(1f * 4f, .20f * 4f, .90f * 4f, 1f))
            };
            Log.AppendLine("Level 01 boss materials created (violet-magenta).");
            return palette;
        }

        private static BossPalette CreateLevel02Materials()
        {
            // Slate-cyan: ashen hide, cold dark plate, cyan corruption and cyan eyes.
            var palette = new BossPalette
            {
                Body = CloneMaterial("Assets/Game/Materials/EnemySoldier/Soldier_Skin.mat",
                    BossMatFolder + "/Boss02_Body.mat", new Color(.30f, .29f, .35f, 1f), null),
                Armor = CloneMaterial("Assets/Game/Materials/EnemySoldier/Soldier_Armor_Ruins.mat",
                    BossMatFolder + "/Boss02_Armor.mat", new Color(.15f, .18f, .25f, 1f), null),
                Accent = CloneMaterial("Assets/Game/Materials/Graybox_CorruptionCyan.mat",
                    BossMatFolder + "/Boss02_Accent.mat", new Color(.09f, .52f, .60f, 1f),
                    new Color(.10f * 2.2f, .82f * 2.2f, 1f * 2.2f, 1f)),
                Eyes = CloneMaterial("Assets/Game/Materials/EnemySoldier/Soldier_Visor.mat",
                    BossMatFolder + "/Boss02_Eyes.mat", new Color(.35f, 1f, 1f, 1f),
                    new Color(.25f * 4f, .95f * 4f, 1f * 4f, 1f))
            };
            Log.AppendLine("Level 02 boss materials created (slate-cyan).");
            return palette;
        }

        private static Material CloneMaterial(string sourcePath, string destPath, Color baseColor, Color? emission)
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(sourcePath) == null)
                throw new Exception("Missing material " + sourcePath);

            if (AssetDatabase.LoadAssetAtPath<Material>(destPath) != null) AssetDatabase.DeleteAsset(destPath);
            if (!AssetDatabase.CopyAsset(sourcePath, destPath))
                throw new Exception("Could not clone " + sourcePath + " -> " + destPath);

            var material = AssetDatabase.LoadAssetAtPath<Material>(destPath);
            if (material == null) throw new Exception("Clone did not produce " + destPath);

            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Color")) material.SetColor("_Color", baseColor);

            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                material.DisableKeyword("_EMISSION");
                if (material.HasProperty("_EmissionColor")) material.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        // ------------------------------------------------------------------ prefabs

        private static GameObject BuildBoss01(BossPalette palette)
        {
            return BuildBoss(Base01PrefabPath, Boss01PrefabPath, Boss01ConfigPath,
                new Vector3(1.45f, 1.45f, 1.45f), Boss01Name, 1, palette, DressForestGuardian);
        }

        private static GameObject BuildBoss02(BossPalette palette)
        {
            return BuildBoss(Base02PrefabPath, Boss02PrefabPath, Boss02ConfigPath,
                new Vector3(1.75f, 1.62f, 1.70f), Boss02Name, 2, palette, DressRuinsChampion);
        }

        private static GameObject BuildBoss(string basePath, string destPath, string configPath, Vector3 visualScale,
            string displayName, int tier, BossPalette palette, Action<Transform, BossPalette> addDetails)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(basePath) == null)
                throw new Exception("Missing prefab " + basePath);

            var config = AssetDatabase.LoadAssetAtPath<EnemyConfig>(configPath);
            if (config == null) throw new Exception("Missing config " + configPath);

            GameObject root = PrefabUtility.LoadPrefabContents(basePath);
            try
            {
                Transform visual = FindDeep(root.transform, "Visual");
                if (visual == null) throw new Exception("Prefab has no Visual child: " + basePath);

                // EnemyVisualRig only ever writes the Visual's local position and the Rig's rotations, never
                // scale, so a scale applied here survives play.
                visual.localScale = visualScale;

                // The capsule and the agent grow with the silhouette. The radius is capped so pathing stays
                // reliable on the arena's baked NavMesh.
                float height = 1.8f * visualScale.y;
                float radius = Mathf.Clamp(.4f * Mathf.Max(visualScale.x, visualScale.z), .4f, .6f);

                var capsule = root.GetComponent<CapsuleCollider>();
                if (capsule != null)
                {
                    capsule.height = height;
                    capsule.radius = radius;
                    capsule.center = new Vector3(0f, height * .5f, 0f);
                }

                var agent = root.GetComponent<NavMeshAgent>();
                if (agent != null) { agent.height = height; agent.radius = radius; }

                // Both components read the same config, exactly like the regular enemy does.
                SetObjectRef(root.GetComponent<EnemyHealth>(), "config", config);
                SetObjectRef(root.GetComponent<EnemyController>(), "config", config);

                DressRenderers(visual, palette);
                addDetails(visual, palette);

                var boss = root.GetComponent<EnemyBoss>();
                if (boss == null) boss = root.AddComponent<EnemyBoss>();
                SetString(boss, "displayName", displayName);
                SetInt(boss, "encounterTier", tier);
                SetObjectRef(boss, "health", root.GetComponent<EnemyHealth>());

                root.name = Path.GetFileNameWithoutExtension(destPath);

                if (AssetDatabase.LoadAssetAtPath<GameObject>(destPath) != null) AssetDatabase.DeleteAsset(destPath);
                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, destPath);
                if (saved == null) throw new Exception("SaveAsPrefabAsset failed for " + destPath);

                Log.AppendLine(string.Format("Prefab {0}: visual {1}, capsule r {2:0.00} h {3:0.00}, tier {4}, boss name '{5}'",
                    destPath, visualScale, radius, height, tier, displayName));
                return saved;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void DressRenderers(Transform visual, BossPalette palette)
        {
            // Every body renderer starts on the boss body material, then the named groups are re-pointed. Any
            // part this pass does not know about still ends up in the boss palette instead of the regular
            // enemy's colours.
            foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>(true))
                renderer.sharedMaterial = palette.Body;

            Paint(visual, ArmorParts, palette.Armor);
            Paint(visual, AccentParts, palette.Accent);
            Paint(visual, EyeParts, palette.Eyes);
        }

        private static void Paint(Transform visual, string[] partNames, Material material)
        {
            foreach (string partName in partNames)
            {
                Transform part = FindDeep(visual, partName);
                if (part == null) continue;
                var renderer = part.GetComponent<MeshRenderer>();
                if (renderer != null) renderer.sharedMaterial = material;
            }
        }

        // ------------------------------------------------------------------ silhouettes

        /// <summary>Level 01 boss: a crown of jagged bark spikes, shoulder spikes and two glowing eyes.</summary>
        private static void DressForestGuardian(Transform visual, BossPalette palette)
        {
            Transform head = FindDeep(visual, "Head");
            if (head == null) return;

            // Crown ring: six spikes of varying height so the head reads as a crown, not a cylinder.
            float[] heights = { .24f, .16f, .21f, .15f, .23f, .17f };
            for (int i = 0; i < heights.Length; i++)
            {
                float angle = i * Mathf.PI * 2f / heights.Length;
                AddCube(visual, head, "BossCrown_" + i,
                    new Vector3(Mathf.Sin(angle) * .15f, .26f, Mathf.Cos(angle) * .15f), Vector3.zero,
                    new Vector3(.05f, heights[i], .05f), palette.Armor);
            }

            AddCube(visual, head, "BossEye_L", new Vector3(-.072f, .115f, .115f), Vector3.zero,
                new Vector3(.05f, .032f, .02f), palette.Eyes);
            AddCube(visual, head, "BossEye_R", new Vector3(.072f, .115f, .115f), Vector3.zero,
                new Vector3(.05f, .032f, .02f), palette.Eyes);

            AddShoulderSpike(visual, "ShoulderPad_L", 18f, palette.Armor);
            AddShoulderSpike(visual, "ShoulderPad_R", -18f, palette.Armor);
        }

        /// <summary>Level 02 boss: splayed horns, an exposed back plate and a glowing chest core.</summary>
        private static void DressRuinsChampion(Transform visual, BossPalette palette)
        {
            Transform head = FindDeep(visual, "Head");
            if (head != null)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    string tag = side < 0 ? "_L" : "_R";
                    AddCube(visual, head, "BossHorn1" + tag, new Vector3(.105f * side, .20f, 0f),
                        new Vector3(0f, 0f, -28f * side), new Vector3(.05f, .16f, .05f), palette.Armor);
                    AddCube(visual, head, "BossHorn2" + tag, new Vector3(.175f * side, .29f, 0f),
                        new Vector3(0f, 0f, -55f * side), new Vector3(.035f, .15f, .035f), palette.Armor);
                    AddCube(visual, head, "BossEye" + tag, new Vector3(.072f * side, .115f, .115f), Vector3.zero,
                        new Vector3(.055f, .03f, .02f), palette.Eyes);
                }
            }

            Transform chestPlate = FindDeep(visual, "ChestPlate");
            if (chestPlate != null)
                AddCube(visual, chestPlate, "BossCore", new Vector3(0f, 0f, .03f), Vector3.zero,
                    new Vector3(.10f, .10f, .06f), palette.Accent);

            Transform backpack = FindDeep(visual, "Backpack");
            if (backpack != null)
            {
                AddCube(visual, backpack, "BossBackPlate", new Vector3(0f, .02f, -.10f), Vector3.zero,
                    new Vector3(.32f, .30f, .06f), palette.Armor);
                AddCube(visual, backpack, "BossBackRidge", new Vector3(0f, .10f, -.14f), Vector3.zero,
                    new Vector3(.20f, .06f, .05f), palette.Accent);
            }
        }

        private static void AddShoulderSpike(Transform visual, string padName, float zTilt, Material material)
        {
            Transform pad = FindDeep(visual, padName);
            if (pad == null) return;
            AddCube(visual, pad, padName + "_Spike", new Vector3(0f, .09f, 0f), new Vector3(0f, 0f, zTilt),
                new Vector3(.06f, .24f, .06f), material);
        }

        /// <summary>
        /// Adds a cube detail under a rig part. The offsets and sizes are expressed in the rig's own units (the
        /// same units the existing parts are authored in), so the parent's non-uniform scale is divided out.
        /// The primitive's collider is destroyed immediately so the boss never gains a stray hit box and its
        /// silhouette stays driven by the single root capsule.
        /// </summary>
        private static void AddCube(Transform visual, Transform parent, string partName, Vector3 offset,
            Vector3 euler, Vector3 size, Material material)
        {
            Vector3 visualScale = visual.lossyScale;
            Vector3 parentScale = parent.lossyScale;
            var relative = new Vector3(
                Mathf.Max(.0001f, parentScale.x / Mathf.Max(.0001f, visualScale.x)),
                Mathf.Max(.0001f, parentScale.y / Mathf.Max(.0001f, visualScale.y)),
                Mathf.Max(.0001f, parentScale.z / Mathf.Max(.0001f, visualScale.z)));

            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = partName;

            var collider = cube.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);

            cube.layer = parent.gameObject.layer;
            cube.transform.SetParent(parent, false);
            cube.transform.localPosition = new Vector3(offset.x / relative.x, offset.y / relative.y, offset.z / relative.z);
            cube.transform.localRotation = Quaternion.Euler(euler);
            cube.transform.localScale = new Vector3(size.x / relative.x, size.y / relative.y, size.z / relative.z);

            var renderer = cube.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.sharedMaterial = material;
        }

        // ------------------------------------------------------------------ scenes

        private static void PatchScene(string scenePath, GameObject bossPrefab, string label)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
            try
            {
                if (!scene.IsValid()) throw new Exception("Could not open " + scenePath);

                WaveManager waveManager = null;
                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    waveManager = root.GetComponentInChildren<WaveManager>(true);
                    if (waveManager != null) break;
                }
                if (waveManager == null) throw new Exception("No WaveManager in " + scenePath);

                var so = new SerializedObject(waveManager);
                SerializedProperty waves = RequireProperty(so, "enemiesPerWave", label);
                waves.arraySize = NewWaves.Length;
                for (int i = 0; i < NewWaves.Length; i++) waves.GetArrayElementAtIndex(i).intValue = NewWaves[i];

                RequireProperty(so, "maxSimultaneousAlive", label).intValue = NewMaxAlive;
                RequireProperty(so, "bossPrefab", label).objectReferenceValue = bossPrefab;
                RequireProperty(so, "bossWaveIndex", label).intValue = BossWave;
                so.ApplyModifiedPropertiesWithoutUndo();

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("SaveScene failed for " + label);

                Log.AppendLine(string.Format("{0}: waves {1}, maxAlive {2}, boss '{3}' at wave {4}",
                    label, string.Join("/", NewWaves), NewMaxAlive, bossPrefab.name, BossWave));
            }
            finally
            {
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static Transform FindDeep(Transform parent, string partName)
        {
            if (parent.name == partName) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDeep(parent.GetChild(i), partName);
                if (found != null) return found;
            }
            return null;
        }

        private static SerializedProperty RequireProperty(SerializedObject so, string field, string label)
        {
            SerializedProperty property = so.FindProperty(field);
            if (property == null) throw new Exception(field + " not found on " + label);
            return property;
        }

        private static void SetFloat(Object target, string field, float value)
        {
            if (target == null) throw new Exception("SetFloat on null target: " + field);
            var so = new SerializedObject(target);
            RequireProperty(so, field, target.name).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetInt(Object target, string field, int value)
        {
            if (target == null) throw new Exception("SetInt on null target: " + field);
            var so = new SerializedObject(target);
            RequireProperty(so, field, target.name).intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetString(Object target, string field, string value)
        {
            if (target == null) throw new Exception("SetString on null target: " + field);
            var so = new SerializedObject(target);
            RequireProperty(so, field, target.name).stringValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObjectRef(Object target, string field, Object value)
        {
            if (target == null) throw new Exception("SetObjectRef on null target: " + field);
            var so = new SerializedObject(target);
            RequireProperty(so, field, target.name).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void WriteReport()
        {
            try
            {
                string full = Path.GetFullPath(ReportPath);
                string directory = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(full, Log.ToString());
            }
            catch (Exception error)
            {
                Debug.LogError("[BossSetup] Could not write report: " + error.Message);
            }
        }
    }
}
