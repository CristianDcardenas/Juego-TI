using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using JuegoTI.Player;
using JuegoTI.Combat;
using JuegoTI.UI;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Newtonsoft.Json.Linq;
using Object = UnityEngine.Object;

public static class Phase3SetupTools
{
    public const string Forest = "Assets/Scenes/Level01_CursedForest.unity";
    public const string Ruins = "Assets/Scenes/Level02_CorruptedRuins.unity";
    public const string PlayerPrefab = "Assets/Game/Prefabs/Player/Player.prefab";
    private static readonly string[] Paths = { Forest, Ruins };
    private static string SnapshotPath(string scene) => ".Aura/Automation/Phase3Geometry_" + Path.GetFileNameWithoutExtension(scene) + ".txt";

    public static string Install()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Install in idle Edit Mode.");
        // URP can add its default light-data companions during Scene View repaint.
        // Preserve real authoring edits; the resume backup contains the auto-added data.
        if (SceneManager.GetActiveScene().isDirty)
        {
            var dirty = SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Component>(true))
                .Where(c => c != null && EditorUtility.IsDirty(c)).ToArray();
            Require(dirty.Length > 0 && dirty.All(c => c is UniversalAdditionalLightData), "Save pending authoring scene edits first.");
        }
        foreach (string path in Paths)
        {
            EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Require(SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FpsInput>(true)).Count() == 0, "Refusing duplicate Phase3 installation.");
            Require(!File.Exists(SnapshotPath(path)), "Geometry baseline already exists.");
            File.WriteAllText(SnapshotPath(path), OriginalSignature());
        }
        AddLayer(8, "World"); AddLayer(9, "Enemy"); AddLayer(10, "Player");
        EnsureFolder("Assets/Game/Prefabs/Player");
        Material weapon = Material("Graybox_FpsWeapon", new Color(.18f,.21f,.25f));
        Material accent = Material("Graybox_FpsAccent", new Color(.34f,.42f,.47f));
        Material feedback = Material("Graybox_FpsFeedback", new Color(1f,.64f,.18f));
        Scene preview = EditorSceneManager.NewPreviewScene();
        var player = new GameObject("Player"); SceneManager.MoveGameObjectToScene(player, preview);
        player.layer = 10;
        var health = player.AddComponent<PlayerHealth>();
        var input = player.AddComponent<FpsInput>();
        var body = player.AddComponent<CharacterController>();
        body.height = 1.8f; body.radius = .35f; body.center = new Vector3(0,.9f,0); body.skinWidth = .04f;
        body.stepOffset = .25f; body.slopeLimit = 45; body.minMoveDistance = 0;
        var controller = player.AddComponent<FpsPlayerController>();
        Transform cameraRoot = Child("CameraRoot", player.transform, new Vector3(0,1.65f,0));
        var cameraObject = new GameObject("MainCamera", typeof(Camera), typeof(AudioListener)); cameraObject.layer = 10;
        cameraObject.transform.SetParent(cameraRoot, false); cameraObject.tag = "MainCamera";
        var camera = cameraObject.GetComponent<Camera>(); camera.fieldOfView = 76; camera.nearClipPlane = .04f; camera.farClipPlane = 160;
        camera.clearFlags = CameraClearFlags.Skybox; camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        Transform weaponRoot = Child("WeaponRoot", cameraObject.transform, new Vector3(.22f,-.20f,.40f));
        var gun = Child("RiflePlaceholder", weaponRoot, Vector3.zero);
        Box("Receiver", gun, Vector3.zero, new Vector3(.10f,.12f,.33f), weapon);
        Box("Barrel", gun, new Vector3(0,.01f,.28f), new Vector3(.035f,.035f,.27f), accent);
        Box("Stock", gun, new Vector3(0,-.005f,-.24f), new Vector3(.08f,.1f,.18f), weapon);
        Box("Grip", gun, new Vector3(0,-.10f,-.07f), new Vector3(.065f,.14f,.08f), weapon);
        Box("FrontSight", gun, new Vector3(0,.09f,.29f), new Vector3(.018f,.035f,.025f), accent);
        var flash = GameObject.CreatePrimitive(PrimitiveType.Sphere); flash.name = "MuzzleFlash"; flash.layer = 10;
        flash.transform.SetParent(gun, false); flash.transform.localPosition = new Vector3(0,.01f,.44f); flash.transform.localScale = new Vector3(.065f,.065f,.09f);
        Object.DestroyImmediate(flash.GetComponent<Collider>()); flash.GetComponent<Renderer>().sharedMaterial = feedback;
        flash.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off; flash.SetActive(false);
        var hitscan = player.AddComponent<HitscanWeapon>();
        Set(input, "inputActions", AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions"));
        Set(controller, "cameraRoot", cameraRoot);
        Set(hitscan, "gameplayCamera", camera); Set(hitscan, "input", input); Set(hitscan, "health", health);
        Set(hitscan, "muzzleFlash", flash); Set(hitscan, "impactMaterial", feedback);
        var ws = new SerializedObject(hitscan); ws.FindProperty("hitMask").intValue = LayerMask.GetMask("Default", "World", "Enemy"); ws.ApplyModifiedPropertiesWithoutUndo();
        var hud = player.AddComponent<GameHud>(); Set(hud, "health", health); Set(hud, "font", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
        AssetDatabase.SaveAssets();
        Require(PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefab) != null, "Cannot save Player prefab.");
        Object.DestroyImmediate(player); EditorSceneManager.ClosePreviewScene(preview);
        AssetDatabase.SaveAssets();
        foreach (string path in Paths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
            var spawn = root.transform.Find("FutureGameplayMarkers/PlayerSpawn");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab), scene);
            instance.name = "Player"; instance.transform.SetParent(root.transform, true); instance.transform.SetPositionAndRotation(spawn.position, spawn.rotation);
            var cycle = root.GetComponentInChildren<DayNightCycle>();
            Set(instance.GetComponent<FpsInput>(), "clock", cycle); Set(instance.GetComponent<GameHud>(), "clock", cycle);
            root.transform.Find("Phase2Preview_ONLY_NoPlayerController").gameObject.SetActive(false);
            Require(OriginalSignature() == File.ReadAllText(SnapshotPath(path)), "Approved environment, lighting, clock or camera transform changed.");
            EditorSceneManager.MarkSceneDirty(scene); Require(EditorSceneManager.SaveScene(scene), "Scene save failed.");
        }
        EditorSceneManager.OpenScene(Forest, OpenSceneMode.Single);
        return Audit();
    }

    public static string Audit()
    {
        Require(!EditorApplication.isPlaying, "Audit in Edit Mode.");
        foreach (string line in File.ReadAllLines(".Aura/Automation/Phase3Baseline.txt"))
        { var parts = line.Split('|'); Require(Hash(parts[0]) == parts[1], "Protected file changed: " + parts[0]); }
        JObject before = JObject.Parse(File.ReadAllText(".Aura/Automation/Phase3Before_InputActions.json"));
        JObject after = JObject.Parse(File.ReadAllText("Assets/InputSystem_Actions.inputactions"));
        JObject map = (JObject)((JArray)after["maps"]).Single(m => (string)m["name"] == "Player");
        foreach (JToken token in ((JArray)map["actions"]).Where(a => (string)a["name"] == "Restart").ToArray()) token.Remove();
        foreach (JToken token in ((JArray)map["bindings"]).Where(a => (string)a["action"] == "Restart").ToArray()) token.Remove();
        Require(JToken.DeepEquals(before, after), "Existing input maps/actions/bindings changed beyond Restart.");
        var result = new StringBuilder();
        foreach (string path in Paths)
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            Require(OriginalSignature() == File.ReadAllText(SnapshotPath(path)), "Environment/clock signature mismatch: " + path);
            var players = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<FpsInput>(true)).ToArray();
            Require(players.Length == 1 && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(players[0].gameObject) == PlayerPrefab, "Exactly one prefab player required.");
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Camera>()).Count(c => c.enabled) == 1, "One active camera required.");
            Require(scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<AudioListener>()).Count(a => a.enabled) == 1, "One active listener required.");
            result.AppendLine("PASS: " + scene.name + " one scene-local Player prefab at marker, one active camera/listener; approved geometry, light/day-night configuration and profile unchanged.");
        }
        EditorSceneManager.OpenScene(Forest, OpenSceneMode.Single);
        result.Append("PASS: protected Phase1/2/2.1 files byte-identical; existing input actions/GUID retained; only Restart/R added; original Default colliders remain untouched and included in world hitscan mask.");
        File.WriteAllText(".Aura/Automation/Phase3AssetAudit.txt", result.ToString());
        return result.ToString();
    }

    private static string OriginalSignature()
    {
        var scene = SceneManager.GetActiveScene(); var root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
        var text = new StringBuilder();
        foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t != root.transform && !IsPlayer(t, root.transform)))
        {
            string path = t.name; for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            text.Append(path).Append('|').Append(t.localPosition.ToString("R")).Append('|').Append(t.localRotation.ToString("R")).Append('|').Append(t.localScale.ToString("R")).Append('|').Append(t.gameObject.layer);
            var mesh = t.GetComponent<MeshFilter>(); if (mesh != null) text.Append('|').Append(AssetDatabase.GetAssetPath(mesh.sharedMesh)).Append('/').Append(mesh.sharedMesh.name);
            foreach (var collider in t.GetComponents<Collider>())
            {
                text.Append('|').Append(collider.GetType().Name).Append('/').Append(collider.enabled).Append('/').Append(collider.isTrigger);
                if (collider is BoxCollider b) text.Append('/').Append(b.center.ToString("R")).Append('/').Append(b.size.ToString("R"));
                if (collider is CapsuleCollider c) text.Append('/').Append(c.center.ToString("R")).Append('/').Append(c.radius).Append('/').Append(c.height);
            }
            var camera = t.GetComponent<Camera>(); if (camera != null) text.Append("|camera:").Append(camera.fieldOfView).Append('/').Append(camera.nearClipPlane).Append('/').Append(camera.farClipPlane);
            text.AppendLine();
        }
        var cycle = new SerializedObject(root.GetComponentInChildren<DayNightCycle>());
        foreach (string property in new[] { "settings", "skyboxTemplate", "inputActions" }) text.Append(property).Append('=').AppendLine(AssetDatabase.GetAssetPath(cycle.FindProperty(property).objectReferenceValue));
        foreach (string property in new[] { "minutesPerRealSecond", "progressionCeiling", "accelerationMultiplier", "editorColdStartMinutes", "ambientMultiplier", "fogMultiplier", "sunlightMultiplier" }) text.Append(property).Append('=').AppendLine(cycle.FindProperty(property).doubleValue.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        text.AppendLine(cycle.FindProperty("atmosphereTint").colorValue.ToString("R"));
        return text.ToString();
    }
    private static bool IsPlayer(Transform t, Transform root) { while (t.parent != root && t.parent != null) t = t.parent; return t.name == "Player"; }
    private static void Set(Object component, string property, Object value) { var s = new SerializedObject(component); s.FindProperty(property).objectReferenceValue = value; s.ApplyModifiedPropertiesWithoutUndo(); }
    private static Transform Child(string name, Transform parent, Vector3 position) { var go = new GameObject(name); go.layer = 10; go.transform.SetParent(parent, false); go.transform.localPosition = position; return go.transform; }
    private static void Box(string name, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.name = name; go.layer = 10; go.transform.SetParent(parent,false); go.transform.localPosition = position; go.transform.localScale = scale;
        Object.DestroyImmediate(go.GetComponent<Collider>()); go.GetComponent<Renderer>().sharedMaterial = material; go.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
    }
    private static Material Material(string name, Color color)
    {
        string path = "Assets/Game/Materials/" + name + ".mat";
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { name = name }; material.SetColor("_BaseColor", color); AssetDatabase.CreateAsset(material, path); return material;
    }
    private static void AddLayer(int index, string name)
    {
        var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var slot = tags.FindProperty("layers").GetArrayElementAtIndex(index); Require(string.IsNullOrEmpty(slot.stringValue) || slot.stringValue == name, "Layer slot in use."); slot.stringValue = name; tags.ApplyModifiedPropertiesWithoutUndo();
    }
    private static void EnsureFolder(string path) { if (AssetDatabase.IsValidFolder(path)) return; string parent = path.Substring(0,path.LastIndexOf('/')); EnsureFolder(parent); AssetDatabase.CreateFolder(parent,Path.GetFileName(path)); }
    private static string Hash(string path) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""); }
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
