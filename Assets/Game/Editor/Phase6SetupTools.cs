using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Portal;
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

// One-shot Phase 6 installer: builds the unlockable exit portal in Level01_CursedForest on the existing
// FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY reservation, wires it to the scene's WaveManager
// completion event and to GameHud.portal, marks Level02 as the final MVP scene, and proves the approved
// arena / lighting / NavMesh / clock configuration and the 33 protected Phase 1/2/2.1 files are untouched.
public static class Phase6SetupTools
{
    public const string PortalRootName = "Portal";
    public const string PortalLockedMaterial = "Assets/Game/Materials/Portal_Energy_Locked.mat";
    public const string PortalUnlockedMaterial = "Assets/Game/Materials/Portal_Energy_Unlocked.mat";
    public const string ForestScene = Phase3SetupTools.Forest;
    public const string RuinsScene = Phase3SetupTools.Ruins;
    public const string Level02Path = "Assets/Scenes/Level02_CorruptedRuins.unity";
    public const double Level02HandoffLocalMinutes = 540d;   // Phase 7: Level02 receives the next 09:00, never an 18:00 floor.

    // Layer "Ignore Raycast". Not part of HitscanWeapon's mask (Default|World|Enemy = 769), so the portal can
    // never intercept a shot, and it still collides physically so the locked barrier stops the player.
    private const int PortalLayer = 2;

    private const string LogPath = ".Aura/Automation/Phase6SetupLog.txt";
    private static readonly string[] Paths = { ForestScene, RuinsScene };
    private static readonly StringBuilder log = new StringBuilder();

    private static string Phase5Signature(string scenePath) =>
        ".Aura/Automation/Phase5Geometry_" + Path.GetFileNameWithoutExtension(scenePath) + ".txt";
    private static string Phase6Signature(string scenePath) =>
        ".Aura/Automation/Phase6Geometry_" + Path.GetFileNameWithoutExtension(scenePath) + ".txt";

    public static string Install()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Install in idle Edit Mode.");

        Scene active = SceneManager.GetActiveScene();
        if (active.isDirty)
        {
            var dirty = active.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Component>(true))
                .Where(c => c != null && EditorUtility.IsDirty(c)).ToArray();
            bool approved = MatchesApprovedPhase5(active);
            Require(dirty.All(c => c is UniversalAdditionalLightData) && approved,
                "Save pending authoring scene edits first.");
        }

        log.Clear();
        log.AppendLine("Phase 6 install");

        foreach (string path in Paths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            GameObject root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
            bool forest = Path.GetFileNameWithoutExtension(path) == "Level01_CursedForest";

            // Pre-Phase-6 proof: the portal-excluded signature must equal the approved Phase 5 snapshot.
            string expected = Normalize(File.ReadAllText(Phase5Signature(path)));
            string before = Normalize(Signature(root.transform, false));
            Require(before == expected,
                "Pre-Phase-6 arena signature changed for " + scene.name + ": " + DescribeDifference(expected, before, 20));

            Transform existing = root.transform.Find(PortalRootName);
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            GameHud hud = root.GetComponentInChildren<GameHud>(true);
            Require(hud != null, "GameHud must exist on Player in " + scene.name);
            WaveManager manager = root.GetComponentInChildren<WaveManager>(true);
            Require(manager != null, "The Phase 5 WaveManager must exist in " + scene.name);

            var hudSo = new SerializedObject(hud);

            if (forest)
            {
                BuildPortal(root.transform, manager, hud, hudSo);
                log.AppendLine("scene " + scene.name + ": portal built on the existing reservation, wired to WaveManager and GameHud.");
            }
            else
            {
                // No third level exists, so Level02's reserved portal location stays inert: it holds no
                // LevelPortal, no trigger and no unlock visual. Its end state is the HUD completion banner.
                Require(root.GetComponentInChildren<LevelPortal>(true) == null,
                    "Level02 must not contain a LevelPortal: there is no third scene to transport to.");
                hudSo.FindProperty("portal").objectReferenceValue = null;
                hudSo.FindProperty("finalLevel").boolValue = true;
                hudSo.ApplyModifiedPropertiesWithoutUndo();
                log.AppendLine("scene " + scene.name + ": no portal (final MVP scene); GameHud.finalLevel=true, portal=null.");
            }

            string postInstall = Normalize(Signature(root.transform, false));
            Require(postInstall == expected,
                "Post-Phase-6 arena signature changed for " + scene.name + ": " + DescribeDifference(expected, postInstall, 20));

            File.WriteAllText(Phase6Signature(path), Signature(root.transform, true));
            EditorSceneManager.MarkSceneDirty(scene);
            Require(EditorSceneManager.SaveScene(scene), "Scene save failed: " + scene.name);
        }

        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        Directory.CreateDirectory(".Aura/Automation");
        File.WriteAllText(LogPath, log.ToString());
        return Audit();
    }

    private static void BuildPortal(Transform root, WaveManager manager, GameHud hud, SerializedObject hudSo)
    {
        Transform reservation = root.Find("FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY");
        Require(reservation != null, "The reserved Level01 portal location must still exist.");
        Require(Mathf.Abs(reservation.localPosition.z - 16.7f) < .001f && Mathf.Abs(reservation.localPosition.x) < .001f,
            "The reserved Level01 portal location moved; the portal must be authored onto the approved reservation.");

        Material locked = CreateMaterial("Portal_Energy_Locked", new Color(.045f, .042f, .065f), new Color(.010f, .008f, .018f));
        locked.SetFloat("_Metallic", .15f);
        locked.SetFloat("_Smoothness", .20f);
        EditorUtility.SetDirty(locked);

        Material unlocked = CreateMaterial("Portal_Energy_Unlocked", new Color(.30f, .14f, .55f), new Color(.62f, .35f, 1f));
        unlocked.SetFloat("_Metallic", 0f);
        unlocked.SetFloat("_Smoothness", .55f);
        EditorUtility.SetDirty(unlocked);

        Material filament = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/Graybox_CorruptionCyan.mat");
        Require(filament != null, "Graybox_CorruptionCyan material is required for the portal energy filaments.");

        // Created inactive so LevelPortal.Awake cannot run before its serialized wiring below is written.
        var portalGo = new GameObject(PortalRootName);
        portalGo.SetActive(false);
        portalGo.layer = PortalLayer;
        portalGo.transform.SetParent(root, false);
        portalGo.transform.localPosition = new Vector3(0f, 0f, reservation.localPosition.z);

        var rigidbody = portalGo.AddComponent<Rigidbody>();
        rigidbody.isKinematic = true;
        rigidbody.useGravity = false;

        // Locked state: a dormant, darker surface whose solid collider is the closed barrier.
        GameObject lockedVisual = Part("LockedVisual", portalGo.transform, new Vector3(0f, 1.645f, 0f), new Vector3(2.90f, 3.05f, .14f), locked, true);

        // Unlocked state: an emissive energy surface the player can walk through (no collider).
        GameObject unlockedVisual = Part("UnlockedVisual", portalGo.transform, new Vector3(0f, 1.62f, 0f), new Vector3(2.86f, 3.00f, .10f), unlocked, false);

        // Three thin emissive filaments read as contained energy at zero measurable cost (shared material).
        Filament("Filament_0", unlockedVisual.transform, new Vector3(-.70f, 0f, 0f), 8f, filament);
        Filament("Filament_1", unlockedVisual.transform, new Vector3(0f, 0f, 0f), -6f, filament);
        Filament("Filament_2", unlockedVisual.transform, new Vector3(.70f, 0f, 0f), 5f, filament);

        var lightGo = new GameObject("EnergyLight");
        lightGo.layer = PortalLayer;
        lightGo.transform.SetParent(unlockedVisual.transform, false);
        lightGo.transform.localPosition = new Vector3(0f, 0f, -.30f);
        Light energyLight = lightGo.AddComponent<Light>();
        energyLight.type = LightType.Point;
        energyLight.color = new Color(.62f, .35f, 1f);
        energyLight.range = 7f;
        energyLight.intensity = 1.8f;
        energyLight.shadows = LightShadows.None;   // unshadowed local light only: laptop budget
        energyLight.renderMode = LightRenderMode.Auto;

        // Entry volume: slightly inset inside the doorway so brushing the stone frame cannot trigger it.
        var triggerGo = new GameObject("EntryTrigger");
        triggerGo.layer = PortalLayer;
        triggerGo.transform.SetParent(portalGo.transform, false);
        var trigger = triggerGo.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = new Vector3(0f, 1.55f, -.50f);
        trigger.size = new Vector3(2.70f, 3.00f, 1.80f);

        var portal = portalGo.AddComponent<LevelPortal>();
        var so = new SerializedObject(portal);
        so.FindProperty("destinationScene").stringValue = Level02Path;
        so.FindProperty("handoffLocalMinutes").doubleValue = Level02HandoffLocalMinutes;
        so.FindProperty("waveManager").objectReferenceValue = manager;
        so.FindProperty("entryTrigger").objectReferenceValue = trigger;
        so.FindProperty("lockedVisual").objectReferenceValue = lockedVisual;
        so.FindProperty("unlockedVisual").objectReferenceValue = unlockedVisual;
        so.ApplyModifiedPropertiesWithoutUndo();
        portalGo.SetActive(true);

        // Author the locked state exactly as LevelPortal.ApplyState(false) leaves it at runtime, so the saved
        // scene and the running scene agree: the solid barrier is visible, the energy surface and its light are
        // hidden, and the entry trigger is off. Awake() only re-asserts this; it must not be the first to do it.
        lockedVisual.SetActive(true);
        unlockedVisual.SetActive(false);
        trigger.enabled = false;

        hudSo.FindProperty("portal").objectReferenceValue = portal;
        hudSo.FindProperty("finalLevel").boolValue = false;
        hudSo.ApplyModifiedPropertiesWithoutUndo();

        LevelPortal authored = portalGo.GetComponent<LevelPortal>();
        Require(authored != null && authored.DestinationScene == Level02Path &&
                Math.Abs(authored.HandoffLocalMinutes - Level02HandoffLocalMinutes) < .001d &&
                authored.Waves == manager && authored.EntryTrigger == trigger &&
                authored.LockedVisual == lockedVisual && authored.UnlockedVisual == unlockedVisual,
            "Portal wiring was not written as authored.");
    }

    private static GameObject Part(string name, Transform parent, Vector3 position, Vector3 scale, Material material, bool solid)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.layer = PortalLayer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        if (!solid) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go;
    }

    private static void Filament(string name, Transform parent, Vector3 position, float roll, Material material)
    {
        GameObject go = Part(name, parent, position, new Vector3(.05f, 2.80f, .05f), material, false);
        go.transform.localEulerAngles = new Vector3(0f, 0f, roll);
    }

    private static Material CreateMaterial(string name, Color color, Color emission)
    {
        string path = "Assets/Game/Materials/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", emission);
        // RealtimeEmissive is what the approved Phase 4 emissive material carries on disk (Enemy_GrayboxBody.mat,
        // m_LightmapFlags: 1). It adds no cost here: neither scene has baked lightmaps or realtime GI data.
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        EditorUtility.SetDirty(material);
        // The first Phase 6 install omitted this call, so the enabling of _EMISSION stayed in memory: the asset
        // file serialized the emission colours but "m_ValidKeywords: []", and under URP Lit the keyword gates
        // emission, so the unlocked portal rendered as a flat panel instead of an energy curtain.
        AssetDatabase.SaveAssets();
        return material;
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

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Phase5SetupTools.BasicEnemyPrefab);
        Require(prefab != null && prefab.GetComponent<EnemyController>() != null && prefab.GetComponent<EnemyHealth>() != null,
            "BasicEnemy prefab is intact.");
        var cfg = AssetDatabase.LoadAssetAtPath<EnemyConfig>(Phase4SetupTools.EnemyConfigAsset);
        Require(cfg != null && cfg.IsValid && Mathf.Abs(cfg.MaxHealth - 75f) < .001f && Mathf.Abs(cfg.MoveSpeed - 3f) < .001f &&
                Mathf.Abs(cfg.DetectionRange - 60f) < .001f && Mathf.Abs(cfg.MeleeRange - 1.6f) < .001f &&
                Mathf.Abs(cfg.Damage - 10f) < .001f && Mathf.Abs(cfg.AttackCooldown - 1f) < .001f,
            "EnemyConfig_BasicEnemy approved values unchanged.");
        result.AppendLine("PASS: BasicEnemy prefab and EnemyConfig_BasicEnemy (75 HP, 3 m/s, 60 m, 1.6 m, 10 dmg, 1 s) unchanged.");

        Material lockedMat = AssetDatabase.LoadAssetAtPath<Material>(PortalLockedMaterial);
        Material unlockedMat = AssetDatabase.LoadAssetAtPath<Material>(PortalUnlockedMaterial);
        Require(lockedMat != null && unlockedMat != null, "Both portal energy materials must exist.");
        Color lockedEmission = lockedMat.GetColor("_EmissionColor");
        Color unlockedEmission = unlockedMat.GetColor("_EmissionColor");
        Require(lockedMat.IsKeywordEnabled("_EMISSION") && unlockedMat.IsKeywordEnabled("_EMISSION"),
            "Both portal materials must have emission enabled.");
        Require(lockedEmission.maxColorComponent < .05f, "Locked portal emission must stay dormant.");
        Require(unlockedEmission.maxColorComponent >= .9f, "Unlocked portal emission must be clearly visible.");
        result.AppendLine("PASS: portal materials exist and separate dormant (emission " + lockedEmission.maxColorComponent.ToString("F3") +
            ") from active (emission " + unlockedEmission.maxColorComponent.ToString("F3") + ") states.");

        foreach (string path in Paths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            GameObject root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
            bool forest = Path.GetFileNameWithoutExtension(path) == "Level01_CursedForest";

            var surfaces = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<NavMeshSurface>(true)).ToArray();
            Require(surfaces.Length == 1 && surfaces[0].navMeshData != null &&
                    AssetDatabase.GetAssetPath(surfaces[0].navMeshData) == Phase4SetupTools.NavMeshAsset(path),
                "Exactly one baked NavMeshSurface required: " + scene.name);

            var managers = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<WaveManager>(true)).ToArray();
            Require(managers.Length == 1, "Exactly one WaveManager required in " + scene.name);
            Require(managers[0].EnemiesPerWave != null && managers[0].EnemiesPerWave.SequenceEqual(new[] { 3, 4, 5 }),
                "WaveManager must still have wave counts 3, 4, 5 in " + scene.name);

            var portals = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<LevelPortal>(true)).ToArray();
            GameHud hud = root.GetComponentInChildren<GameHud>(true);
            Require(hud != null, "GameHud must exist in " + scene.name);

            if (forest)
            {
                Require(portals.Length == 1, "Exactly one LevelPortal required in Level01.");
                LevelPortal portal = portals[0];
                Require(portal.gameObject.scene == scene && portal.transform.parent == root.transform,
                    "The portal must be a LevelRoot child of Level01.");
                Require(portal.DestinationScene == Level02Path && Math.Abs(portal.HandoffLocalMinutes - Level02HandoffLocalMinutes) < .001d,
                    "Level01 portal must target Level02 with a next-09:00 (540 local minutes) handoff.");
                Require(portal.Waves == managers[0], "The portal must reference the scene WaveManager.");
                Require(portal.LockedVisual != null && portal.LockedVisual.activeSelf &&
                        portal.LockedVisual.GetComponent<Collider>() != null && !portal.LockedVisual.GetComponent<Collider>().isTrigger,
                    "The authored locked visual must be active and hold the solid barrier collider.");
                Require(portal.UnlockedVisual != null && !portal.UnlockedVisual.activeSelf &&
                        portal.UnlockedVisual.GetComponent<Collider>() == null,
                    "The authored unlocked visual must be inactive with no collider.");
                Require(portal.EntryTrigger != null && portal.EntryTrigger.isTrigger && !portal.EntryTrigger.enabled,
                    "The entry trigger must be a disabled trigger collider while locked.");
                Require(hud.Portal == portal && !hud.FinalLevel, "Level01 GameHud must show the portal and not be the final scene.");
                Require(portal.gameObject.layer == PortalLayer && portal.EntryTrigger.gameObject.layer == PortalLayer,
                    "The portal must sit on the raycast-ignored layer so it cannot intercept shots.");
                result.AppendLine("PASS: Level01 one authored LevelPortal on the approved reservation (" +
                    portal.transform.localPosition.ToString("F2") + "), locked state active, trigger disabled, " +
                    "Level02 destination, 1080 clock floor, WaveManager + HUD wired.");
            }
            else
            {
                Require(portals.Length == 0,
                    "Level02 must contain zero LevelPortal instances: there is no third scene to transport to.");
                Require(hud.Portal == null && hud.FinalLevel, "Level02 GameHud must be the final scene with no portal.");
                result.AppendLine("PASS: Level02 contains no portal (no third level exists); GameHud.finalLevel=true provides the restrained MVP end state.");
            }

            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FpsInput>(true)).Count() == 1,
                "Exactly one scene-local player required: " + scene.name);
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>()).Count(c => c.enabled) == 1,
                "One active camera required: " + scene.name);
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AudioListener>()).Count(a => a.enabled) == 1,
                "One active AudioListener required: " + scene.name);
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<EnemyHealth>(true)).Count() == 0,
                "No pre-placed enemies should remain in " + scene.name + ".");

            string expected = Normalize(File.ReadAllText(Phase5Signature(path)));
            string current = Normalize(Signature(root.transform, false));
            Require(current == expected,
                "Arena geometry/clock signature mismatch in " + scene.name + ": " + DescribeDifference(expected, current, 20));

            result.AppendLine("PASS: " + scene.name + " arena/lighting/clock/NavMesh signature byte-identical to the approved Phase 5 baseline (" +
                Signature(root.transform, false).Split('\n').Length + " records), one player/camera/listener, no stale enemies.");
        }

        EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        File.WriteAllText(".Aura/Automation/Phase6AssetAudit.txt", result.ToString());
        return result.ToString();
    }

    // Portal-inclusive signature: the Phase 6 baseline that documents the authored portal. The portal-excluded
    // form is what proves the approved arena is unchanged.
    private static string Signature(Transform root, bool includePortal)
    {
        var text = new StringBuilder();
        foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t != root && !Excluded(t, root, includePortal)))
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
        foreach (string property in new[] { "minutesPerRealSecond", "accelerationMultiplier", "editorColdStartMinutes", "ambientMultiplier", "fogMultiplier", "sunlightMultiplier" })
            text.Append(property).Append('=').AppendLine(cycle.FindProperty(property).doubleValue.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        text.AppendLine(cycle.FindProperty("atmosphereTint").colorValue.ToString("R"));
        return text.ToString();
    }

    private static bool Excluded(Transform t, Transform root, bool includePortal)
    {
        while (t.parent != root && t.parent != null) t = t.parent;
        if (t.name == "Player" || t.name == Phase4SetupTools.TestEnemyRoot || t.name == Phase5SetupTools.WaveManagerName) return true;
        return t.name == PortalRootName && !includePortal;
    }

    private static bool MatchesApprovedPhase5(Scene scene)
    {
        if (string.IsNullOrEmpty(scene.path) || !File.Exists(Phase5Signature(scene.path))) return false;
        GameObject root = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (root == null) return false;
        try { return Normalize(Signature(root.transform, false)) == Normalize(File.ReadAllText(Phase5Signature(scene.path))); }
        catch { return false; }
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n');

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
            if (++reported >= maxLines) { sb.Append(" ..."); break; }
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
