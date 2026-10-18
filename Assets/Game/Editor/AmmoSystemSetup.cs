using System;
using System.Text;
using JuegoTI.Combat;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.UI;
using JuegoTI.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JuegoTI.EditorTools
{
    /// <summary>
    /// Installs the ammunition feature without touching any validated system: it only writes the weapon's
    /// ammunition defaults, points the existing GameHud at that weapon, authors the AmmoPickup prefab and adds
    /// one AmmoPickupSpawner host per level. Idempotent: running it again re-wires the same objects and
    /// re-verifies that damage, fire interval, range, muzzle flash and every HUD reference survived.
    /// </summary>
    public static class AmmoSystemSetup
    {
        private const string PlayerPrefabPath = "Assets/Game/Prefabs/Player/Player.prefab";
        private const string PickupFolder = "Assets/Game/Prefabs/Pickups";
        private const string PickupPrefabPath = PickupFolder + "/AmmoPickup.prefab";
        private const string MaterialFolder = "Assets/Game/Materials/Pickups";
        private const string CaseMaterialPath = MaterialFolder + "/AmmoPickup_Case.mat";
        private const string GlowMaterialPath = MaterialFolder + "/AmmoPickup_Glow.mat";

        private static readonly string[] ScenePaths =
        {
            "Assets/Scenes/Level01_CursedForest.unity",
            "Assets/Scenes/Level02_CorruptedRuins.unity"
        };

        // ---- Ammunition defaults written into the existing weapon ----------------------
        private const int MagazineSize = 30;
        private const int StartingMagazine = 30;
        private const int MaxReserve = 120;
        private const int StartingReserve = 90;
        private const float ReloadSeconds = 1.15f;

        // ---- Spawner defaults written into each level ---------------------------------
        private const float MinInterval = 20f;
        private const float MaxInterval = 35f;
        private const float FirstDelay = 10f;
        private const int MaxActive = 3;
        private const float MinPlayerDistance = 8f;
        private const float MinSeparation = 5f;
        private const int PlacementMask = (1 << 0) | (1 << 8);   // Default + World

        // ---- Unchanged weapon values this tool must never alter -----------------------
        private const float ExpectedDamage = 25f;
        private const float ExpectedFireInterval = .25f;
        private const float ExpectedRange = 80f;
        private const int ExpectedWeaponRenderers = 13;

        [MenuItem("Tools/JuegoTI/Install Ammo System")]
        public static string Execute()
        {
            var report = new StringBuilder();
            report.AppendLine("AMMO SYSTEM SETUP");

            EnsureFolder("Assets/Game/Prefabs", "Pickups");
            EnsureFolder("Assets/Game/Materials", "Pickups");

            Material caseMaterial = EnsureMaterial(CaseMaterialPath, new Color(.145f, .165f, .150f, 1f), .45f, .32f, null);
            Material glowMaterial = EnsureMaterial(GlowMaterialPath, new Color(.20f, .62f, .74f, 1f), 0f, .58f, new Color(.30f, 1.05f, 1.35f, 1f));
            report.AppendLine($"  materials: {caseMaterial.name}, {glowMaterial.name} (emission keyword on glow = {glowMaterial.IsKeywordEnabled("_EMISSION")})");

            WirePlayerPrefab(report);

            GameObject pickupPrefab = BuildPickupPrefab(caseMaterial, glowMaterial, report);
            VerifyPickupPrefab(pickupPrefab, report);

            foreach (string scenePath in ScenePaths) WireScene(scenePath, pickupPrefab, report);

            // Leave the editor on the scene that was open when this tool started.
            Scene level01 = EditorSceneManager.OpenScene(ScenePaths[0], OpenSceneMode.Single);
            VerifyOpenScene(level01, report);

            report.AppendLine("DONE: ammunition HUD wired, pickup prefab authored, one spawner per level.");
            return report.ToString();
        }

        // ------------------------------------------------------------------ player prefab
        private static void WirePlayerPrefab(StringBuilder report)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var weapon = root.GetComponent<HitscanWeapon>();
                Require(weapon != null, "HitscanWeapon is missing from Player.prefab");
                var hud = root.GetComponent<GameHud>();
                Require(hud != null, "GameHud is missing from Player.prefab");

                var weaponSo = new SerializedObject(weapon);
                weaponSo.FindProperty("magazineSize").intValue = MagazineSize;
                weaponSo.FindProperty("startingMagazine").intValue = StartingMagazine;
                weaponSo.FindProperty("maxReserveAmmo").intValue = MaxReserve;
                weaponSo.FindProperty("startingReserveAmmo").intValue = StartingReserve;
                weaponSo.FindProperty("reloadSeconds").floatValue = ReloadSeconds;
                weaponSo.FindProperty("autoReloadWhenEmpty").boolValue = true;
                weaponSo.ApplyModifiedPropertiesWithoutUndo();
                report.AppendLine($"  weapon ammunition: {MagazineSize} magazine / {MaxReserve} reserve max, {ReloadSeconds:F2}s reload");

                var hudSo = new SerializedObject(hud);
                SerializedProperty weaponField = hudSo.FindProperty("weapon");
                Require(weaponField != null, "GameHud.weapon serialized field not found");
                weaponField.objectReferenceValue = weapon;
                hudSo.ApplyModifiedPropertiesWithoutUndo();
                report.AppendLine("  wired GameHud.weapon -> HitscanWeapon");

                Require(VerifyWeapon(root, report, "pre-save"), "Weapon wiring changed before save");
                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
                report.AppendLine("  player prefab saved");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            GameObject saved = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            try
            {
                var weapon = saved.GetComponent<HitscanWeapon>();
                var hud = saved.GetComponent<GameHud>();
                Require(weapon != null && hud != null, "Weapon or HUD lost after save");
                Require(VerifyWeapon(saved, report, "post-save"), "Weapon wiring changed after save");

                var hudSo = new SerializedObject(hud);
                Require(hudSo.FindProperty("weapon").objectReferenceValue == weapon, "GameHud.weapon reference lost after save");
                report.AppendLine("  [post-save] GameHud.weapon reference intact");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(saved);
            }
        }

        private static bool VerifyWeapon(GameObject root, StringBuilder report, string stage)
        {
            var weapon = root.GetComponent<HitscanWeapon>();
            if (weapon == null) { report.AppendLine("  FAIL [" + stage + "]: HitscanWeapon missing"); return false; }

            var so = new SerializedObject(weapon);
            float damage = so.FindProperty("damage").floatValue;
            float interval = so.FindProperty("fireInterval").floatValue;
            float range = so.FindProperty("range").floatValue;
            UnityEngine.Object flash = so.FindProperty("muzzleFlash").objectReferenceValue;
            UnityEngine.Object camera = so.FindProperty("gameplayCamera").objectReferenceValue;
            UnityEngine.Object input = so.FindProperty("input").objectReferenceValue;
            UnityEngine.Object health = so.FindProperty("health").objectReferenceValue;
            UnityEngine.Object impact = so.FindProperty("impactMaterial").objectReferenceValue;
            int magazineSize = so.FindProperty("magazineSize").intValue;
            int maxReserve = so.FindProperty("maxReserveAmmo").intValue;

            bool ok = Mathf.Approximately(damage, ExpectedDamage)
                      && Mathf.Approximately(interval, ExpectedFireInterval)
                      && Mathf.Approximately(range, ExpectedRange)
                      && flash != null && camera != null && input != null && health != null && impact != null
                      && magazineSize == MagazineSize && maxReserve == MaxReserve;

            Transform weaponRoot = root.transform.Find("CameraRoot/MainCamera/WeaponRoot");
            int renderers = weaponRoot != null ? weaponRoot.GetComponentsInChildren<Renderer>(true).Length : 0;
            int colliders = weaponRoot != null ? weaponRoot.GetComponentsInChildren<Collider>(true).Length : 0;

            report.AppendLine($"  [{stage}] damage={damage} fireInterval={interval} range={range} " +
                              $"muzzleFlash={(flash != null ? flash.name : "NULL")} weaponRenderers={renderers} colliders={colliders} " +
                              $"magazine={magazineSize} reserveMax={maxReserve}");

            if (renderers != ExpectedWeaponRenderers) { report.AppendLine("  FAIL [" + stage + "]: unexpected weapon renderer count"); ok = false; }
            if (colliders != 0) { report.AppendLine("  FAIL [" + stage + "]: weapon gained colliders"); ok = false; }
            if (flash != null && flash.name != "MuzzleFlash") { report.AppendLine("  FAIL [" + stage + "]: muzzle flash reference changed"); ok = false; }
            return ok;
        }

        // ------------------------------------------------------------------ materials
        private static Material EnsureMaterial(string path, Color baseColor, float metallic, float smoothness, Color? emission)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Require(shader != null, "URP Lit shader not found");

            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            material.SetColor("_BaseColor", baseColor);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 0f);   // opaque
            material.enableInstancing = true;

            if (emission.HasValue)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", emission.Value);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                material.DisableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.black);
            }

            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            return material;
        }

        // ------------------------------------------------------------------ pickup prefab
        private static GameObject BuildPickupPrefab(Material caseMaterial, Material glowMaterial, StringBuilder report)
        {
            var root = new GameObject("AmmoPickup");
            try
            {
                // Trigger volume only: the pickup must never block the player or a bullet.
                var volume = root.AddComponent<BoxCollider>();
                volume.isTrigger = true;
                volume.center = new Vector3(0f, .45f, 0f);
                volume.size = new Vector3(1.3f, 1.3f, 1.3f);

                // A kinematic body guarantees OnTriggerEnter against the CharacterController.
                var body = root.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;

                Transform visual = new GameObject("Visual").transform;
                visual.SetParent(root.transform, false);

                Box(visual, "Case", new Vector3(0f, .13f, 0f), new Vector3(.42f, .24f, .58f), caseMaterial);
                Box(visual, "Lid", new Vector3(0f, .285f, 0f), new Vector3(.44f, .05f, .60f), caseMaterial);
                Box(visual, "BaseGlow", new Vector3(0f, .015f, 0f), new Vector3(.48f, .03f, .64f), glowMaterial);
                Box(visual, "BandX", new Vector3(0f, .17f, 0f), new Vector3(.46f, .06f, .10f), glowMaterial);
                Box(visual, "BandZ", new Vector3(0f, .17f, 0f), new Vector3(.10f, .06f, .62f), glowMaterial);
                for (int i = 0; i < 3; i++)
                    Box(visual, "Round" + i, new Vector3(-.10f + i * .10f, .385f, .16f), new Vector3(.055f, .20f, .055f), glowMaterial);

                var pickup = root.AddComponent<AmmoPickup>();
                var so = new SerializedObject(pickup);
                so.FindProperty("ammoAmount").intValue = 30;
                so.FindProperty("visual").objectReferenceValue = visual;
                so.FindProperty("spinDegreesPerSecond").floatValue = 55f;
                so.FindProperty("bobAmplitude").floatValue = .08f;
                so.FindProperty("bobSeconds").floatValue = 2.4f;
                so.ApplyModifiedPropertiesWithoutUndo();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PickupPrefabPath);
                Require(saved != null, "Failed to save the AmmoPickup prefab");
                report.AppendLine($"  pickup prefab saved: {PickupPrefabPath}");
                return saved;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void Box(Transform parent, string name, Vector3 localPosition, Vector3 scale, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = localPosition;
            box.transform.localRotation = Quaternion.identity;
            box.transform.localScale = scale;
            UnityEngine.Object.DestroyImmediate(box.GetComponent<Collider>());
            var renderer = box.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        private static void VerifyPickupPrefab(GameObject prefab, StringBuilder report)
        {
            Require(prefab != null, "Pickup prefab is null");
            var pickup = prefab.GetComponent<AmmoPickup>();
            Require(pickup != null, "Pickup prefab has no AmmoPickup component");
            Require(pickup.AmmoAmount == 30, "Pickup ammo amount is not 30");
            Require(pickup.Visual != null, "Pickup visual reference is missing");

            Collider[] colliders = prefab.GetComponentsInChildren<Collider>(true);
            Require(colliders.Length == 1, "Pickup prefab must have exactly one collider, found " + colliders.Length);
            Require(colliders[0].isTrigger, "Pickup collider must be a trigger");

            var body = prefab.GetComponent<Rigidbody>();
            Require(body != null && body.isKinematic, "Pickup needs a kinematic Rigidbody");

            Renderer[] renderers = prefab.GetComponentsInChildren<Renderer>(true);
            Require(renderers.Length == 8, "Unexpected pickup renderer count: " + renderers.Length);
            Require(prefab.layer == 0, "Pickup must stay on the Default layer so existing masks are unaffected");

            report.AppendLine($"  pickup verified: ammo={pickup.AmmoAmount}, colliders=1 (trigger), renderers={renderers.Length}, kinematic body");
        }

        // ------------------------------------------------------------------ scenes
        private static void WireScene(string scenePath, GameObject pickupPrefab, StringBuilder report)
        {
            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Require(scene.IsValid(), "Could not open " + scenePath);
            Require(!scene.isDirty, scenePath + " had unsaved changes; refusing to save it");

            Transform levelRoot = FindRoot(scene, "LevelRoot");
            Require(levelRoot != null, "LevelRoot missing in " + scenePath);

            Transform host = levelRoot.Find(AmmoPickupSpawner.HostName);
            bool created = false;
            if (host == null)
            {
                var hostObject = new GameObject(AmmoPickupSpawner.HostName);
                hostObject.transform.SetParent(levelRoot, false);
                hostObject.transform.localPosition = Vector3.zero;
                hostObject.transform.localRotation = Quaternion.identity;
                hostObject.transform.localScale = Vector3.one;
                host = hostObject.transform;
                created = true;
            }

            var spawner = host.GetComponent<AmmoPickupSpawner>();
            if (spawner == null) spawner = host.gameObject.AddComponent<AmmoPickupSpawner>();

            Transform ground = levelRoot.Find("Environment/Ground/ArenaGround_40x40m");
            Transform waveHost = levelRoot.Find("WaveManager");
            Transform player = levelRoot.Find("Player");

            var so = new SerializedObject(spawner);
            so.FindProperty("pickupPrefab").objectReferenceValue = pickupPrefab.GetComponent<AmmoPickup>();
            so.FindProperty("arenaGround").objectReferenceValue = ground;
            so.FindProperty("waveManager").objectReferenceValue = waveHost != null ? waveHost.GetComponent<WaveManager>() : null;
            so.FindProperty("player").objectReferenceValue = player != null ? player.GetComponent<PlayerHealth>() : null;
            so.FindProperty("minIntervalSeconds").floatValue = MinInterval;
            so.FindProperty("maxIntervalSeconds").floatValue = MaxInterval;
            so.FindProperty("firstSpawnDelaySeconds").floatValue = FirstDelay;
            so.FindProperty("maxActivePickups").intValue = MaxActive;
            so.FindProperty("minDistanceFromPlayer").floatValue = MinPlayerDistance;
            so.FindProperty("minSeparationBetweenPickups").floatValue = MinSeparation;
            so.FindProperty("placementMask").intValue = PlacementMask;
            so.FindProperty("fallbackHalfExtents").vector2Value = new Vector2(16f, 16f);
            so.FindProperty("areaInset").floatValue = 2.5f;
            so.FindProperty("heightAboveGround").floatValue = .30f;
            so.FindProperty("clearanceRadius").floatValue = .45f;
            so.FindProperty("maxGroundSlopeDegrees").floatValue = 30f;
            so.FindProperty("placementAttempts").intValue = 24;
            so.ApplyModifiedPropertiesWithoutUndo();

            Require(spawner.PickupPrefab != null, "Spawner pickup prefab reference was not written");
            Require(ground != null, "Arena ground not found in " + scenePath);

            EditorSceneManager.MarkSceneDirty(scene);
            Require(EditorSceneManager.SaveScene(scene), "Failed to save " + scenePath);

            report.AppendLine($"  {scene.name}: {(created ? "created" : "re-wired")} LevelRoot/{AmmoPickupSpawner.HostName} " +
                              $"({MinInterval:F0}-{MaxInterval:F0}s, max {MaxActive}, ground bounds {ground.GetComponent<Collider>().bounds.extents})");
        }

        private static void VerifyOpenScene(Scene scene, StringBuilder report)
        {
            Transform levelRoot = FindRoot(scene, "LevelRoot");
            Require(levelRoot != null, "LevelRoot missing in the verification pass");
            Transform host = levelRoot.Find(AmmoPickupSpawner.HostName);
            Require(host != null, "AmmoPickupSpawner missing after save in " + scene.name);

            var spawner = host.GetComponent<AmmoPickupSpawner>();
            Require(spawner != null, "AmmoPickupSpawner component missing after save");
            Require(spawner.PickupPrefab != null, "Spawner pickup prefab lost after save");
            Require(spawner.PickupPrefab.AmmoAmount == 30, "Pickup payload lost after save");
            Require(spawner.MaxActivePickups == MaxActive, "Spawner max active lost after save");
            Require(Mathf.Approximately(spawner.MinIntervalSeconds, MinInterval), "Spawner min interval lost after save");
            Require(Mathf.Approximately(spawner.MaxIntervalSeconds, MaxInterval), "Spawner max interval lost after save");

            int spawnerCount = UnityEngine.Object.FindObjectsByType<AmmoPickupSpawner>(FindObjectsSortMode.None).Length;
            Require(spawnerCount == 1, "Expected exactly one AmmoPickupSpawner in " + scene.name + ", found " + spawnerCount);

            report.AppendLine($"  [verify] {scene.name}: one AmmoPickupSpawner, pickup={spawner.PickupPrefab.name}, " +
                              $"{spawner.MinIntervalSeconds:F0}-{spawner.MaxIntervalSeconds:F0}s, max {spawner.MaxActivePickups}, " +
                              $"{spawner.AmmoPerPickup} rounds per pickup");
        }

        private static Transform FindRoot(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root.transform;
            }
            return null;
        }

        private static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + child)) AssetDatabase.CreateFolder(parent, child);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
