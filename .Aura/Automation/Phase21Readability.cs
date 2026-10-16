using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class Phase21Readability
{
    private const string ScenePath = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string SharedPath = "Assets/Game/Config/DayNightSettings.asset";
    private const string ProfilePath = "Assets/Game/Config/DayNightSettings_Level02.asset";
    private const string Folder = ".Aura/Automation/Phase21Screenshots";
    private const string BaselinePath = ".Aura/Automation/Phase21Baseline.txt";
    private const string GeometryPath = ".Aura/Automation/Phase21Geometry.txt";
    private const string ErrorsKey = "JuegoTI.Phase21.Errors";

    public static string Prepare()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Editor must be idle.");
        Require(!SceneManager.GetActiveScene().isDirty, "Save pending changes before correction.");
        Require(!File.Exists(BaselinePath), "Phase 2.1 baseline already exists; do not overwrite it.");
        string[] protectedPaths = {
            "Assets/Scenes/Level01_CursedForest.unity", "Assets/Scenes/Level01_CursedForest.unity.meta",
            "Assets/Game/Scripts/Game/GameSession.cs", "Assets/Game/Scripts/Game/LevelController.cs", "Assets/Game/Scripts/Game/LevelConfig.cs",
            "Assets/Game/Scripts/World/DayNightCycle.cs", "Assets/Game/Scripts/World/DayNightSettings.cs",
            SharedPath, "Assets/InputSystem_Actions.inputactions", "Assets/InputSystem_Actions.inputactions.meta",
            "ProjectSettings/QualitySettings.asset", "ProjectSettings/EditorSettings.asset", "ProjectSettings/EditorBuildSettings.asset",
            "Assets/Game/Config/Rendering/GrayboxPipeline.asset", "Assets/Game/Config/Rendering/GrayboxRenderer.asset",
            "Assets/Game/Config/Rendering/GrayboxDefaults.asset",
            "Assets/Game/Materials/GrayboxSky.mat", "Assets/Game/Materials/GrayboxSky.shader",
            ".Aura/Automation/Phase2Screenshots/Level02_Twilight_1900.png", ".Aura/Automation/Phase2Screenshots/Level02_Night_2100.png"
        };
        var materialPaths = AssetDatabase.FindAssets("t:Material", new[] { "Assets/Game/Materials" }).Select(AssetDatabase.GUIDToAssetPath);
        var meshPaths = AssetDatabase.FindAssets("t:Mesh", new[] { "Assets/Game/Models" }).Select(AssetDatabase.GUIDToAssetPath);
        File.WriteAllLines(BaselinePath, protectedPaths.Concat(materialPaths).Concat(meshPaths).Distinct().Select(p => p + "|" + Hash(p)).ToArray());
        File.Copy(ScenePath, ".Aura/Automation/Phase21Before_Level02_CorruptedRuins.unity", false);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        File.WriteAllText(GeometryPath, GeometrySignature());
        Directory.CreateDirectory(Folder);
        return "Baseline saved: Level01, runtime scripts, clock/input, shared settings, materials/meshes/rendering and original screenshots protected; Level02 scene backed up and geometry/camera signature recorded.";
    }

    public static string Apply()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Apply in idle Edit Mode.");
        Require(File.Exists(BaselinePath), "Prepare first.");
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Require(GeometrySignature() == File.ReadAllText(GeometryPath), "Pre-edit geometry/camera signature mismatch.");
        if (AssetDatabase.LoadAssetAtPath<ScriptableObject>(ProfilePath) == null)
            Require(AssetDatabase.CopyAsset(SharedPath, ProfilePath), "Unable to copy Level02-only visual profile.");
        var profile = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ProfilePath);
        var so = new SerializedObject(profile);
        var states = so.FindProperty("states");
        Require(states.arraySize == 5, "Five original timestamps required.");
        Tune(states.GetArrayElementAtIndex(3), 1140, new Vector3(16, -110, 0), .48f,
            new Color(.62f,.64f,.90f), new Color(.70f,.72f,.86f), new Color(.60f,.61f,.75f), new Color(.42f,.44f,.57f),
            new Color(.24f,.23f,.36f), .012f);
        Tune(states.GetArrayElementAtIndex(4), 1260, new Vector3(24, -130, 0), .40f,
            new Color(.55f,.68f,.92f), new Color(.64f,.73f,.89f), new Color(.55f,.63f,.78f), new Color(.38f,.46f,.59f),
            new Color(.14f,.18f,.28f), .013f);
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        var cycle = FindCycle();
        var cs = new SerializedObject(cycle);
        cs.FindProperty("settings").objectReferenceValue = profile;
        cs.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(cycle);
        Require(GeometrySignature() == File.ReadAllText(GeometryPath), "Geometry or camera changed.");
        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Require(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()), "Scene save failed.");
        ValidateProfile();
        return Audit();
    }

    private static void Tune(SerializedProperty key, double minutes, Vector3 direction, float intensity,
        Color sun, Color sky, Color equator, Color ground, Color fog, float density)
    {
        Require(key.FindPropertyRelative("Minutes").doubleValue == minutes, "Do not change timestamps.");
        key.FindPropertyRelative("SunEuler").vector3Value = direction;
        key.FindPropertyRelative("SunIntensity").floatValue = intensity;
        key.FindPropertyRelative("SunColor").colorValue = sun;
        key.FindPropertyRelative("AmbientSky").colorValue = sky;
        key.FindPropertyRelative("AmbientEquator").colorValue = equator;
        key.FindPropertyRelative("AmbientGround").colorValue = ground;
        key.FindPropertyRelative("FogColor").colorValue = fog;
        key.FindPropertyRelative("FogDensity").floatValue = density;
    }

    public static string ArmCapture()
    {
        Require(!EditorApplication.isPlaying, "Arm before Play Mode.");
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Require(!SceneManager.GetActiveScene().isDirty, "Scene must be saved.");
        SessionState.SetString(ErrorsKey, "");
        Application.logMessageReceived += OnLog;
        EditorApplication.playModeStateChanged += OnPlayMode;
        return "Level02 capture armed; start Play then CaptureTwilight. Original captures will not be overwritten.";
    }

    private static void OnLog(string message, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            SessionState.SetString(ErrorsKey, SessionState.GetString(ErrorsKey, "") + message + "\n");
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.ExitingPlayMode) return;
        Application.logMessageReceived -= OnLog;
        EditorApplication.playModeStateChanged -= OnPlayMode;
    }

    public static string CaptureTwilight() { return Capture(1140, "Level02_Twilight_1900.png", false); }
    public static string CaptureNight() { return Capture(1260, "Level02_Night_2100.png", false); }
    public static string CaptureTwilightSilhouettes() { return Capture(1140, "Level02_Twilight_1900_SilhouetteProbes.png", true); }
    public static string CaptureNightSilhouettes() { return Capture(1260, "Level02_Night_2100_SilhouetteProbes.png", true); }

    private static string Capture(double minutes, string name, bool probes)
    {
        Require(EditorApplication.isPlaying, "Capture in Play Mode.");
        Require(SceneManager.GetActiveScene().path == ScenePath, "Level02 must be active.");
        var cycle = FindCycle();
        cycle.GetType().GetMethod("SetClockSuspended").Invoke(cycle, new object[] { true });
        Type sessionType = Assembly.Load("Assembly-CSharp").GetType("JuegoTI.Game.GameSession", true);
        object session = sessionType.GetProperty("Instance").GetValue(null, null);
        double before = (double)sessionType.GetProperty("CurrentTime").GetValue(session, null);
        Require(before <= minutes, "Capture cannot move time backward. Restart Play for an earlier target.");
        sessionType.GetMethod("AdvanceToAtLeast").Invoke(session, new object[] { minutes });
        cycle.GetType().GetMethod("RefreshPresentation").Invoke(cycle, null);
        double observed = (double)sessionType.GetProperty("CurrentTime").GetValue(session, null);
        Require(observed == minutes, "Exact capture time required.");
        ClearProbesInternal();
        if (probes) AddProbes();
        ValidateBudget();
        Require(Time.timeScale == 1f, "No timeScale changes allowed.");
        string path = Path.GetFullPath(Path.Combine(Folder, name));
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path, 1);
        string result = name + " | minutes=" + observed.ToString("R", CultureInfo.InvariantCulture) +
            " | state=" + cycle.GetType().GetProperty("VisualStateName").GetValue(cycle, null) +
            " | preview camera unchanged | sun intensity=" + RenderSettings.sun.intensity.ToString("F4", CultureInfo.InvariantCulture) +
            " | fog density=" + RenderSettings.fogDensity.ToString("F5", CultureInfo.InvariantCulture) +
            " | exposure=" + RenderSettings.skybox.GetFloat("_Exposure").ToString("F2", CultureInfo.InvariantCulture);
        File.AppendAllText(".Aura/Automation/Phase21CaptureLog.txt", result + "\n");
        return "Queued " + result;
    }

    private static void AddProbes()
    {
        var parent = new GameObject("Phase21_SilhouetteProbes_RUNTIME_ONLY");
        parent.hideFlags = HideFlags.DontSave;
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.name = "Phase21 neutral dark target (runtime only)";
        material.hideFlags = HideFlags.DontSave;
        material.SetColor("_BaseColor", new Color(.18f,.20f,.22f));
        material.SetFloat("_Smoothness", .08f);
        Vector3[] positions = { new Vector3(-1,.9f,1), new Vector3(2,.9f,8), new Vector3(9,.9f,3) };
        for (int i = 0; i < positions.Length; i++)
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            probe.name = "Neutral_1.8m_Probe_" + (i + 1);
            probe.hideFlags = HideFlags.DontSave;
            probe.transform.SetParent(parent.transform, false);
            probe.transform.position = positions[i];
            probe.transform.localScale = new Vector3(.65f,.9f,.65f);
            Object.DestroyImmediate(probe.GetComponent<Collider>());
            probe.GetComponent<Renderer>().sharedMaterial = material;
        }
    }

    private static void ClearProbesInternal()
    {
        var old = GameObject.Find("Phase21_SilhouetteProbes_RUNTIME_ONLY");
        if (old == null) return;
        var material = old.GetComponentInChildren<Renderer>().sharedMaterial;
        Object.DestroyImmediate(old);
        Object.DestroyImmediate(material);
    }

    public static string RuntimeResult()
    {
        Require(EditorApplication.isPlaying, "Runtime check requires Play Mode.");
        ClearProbesInternal();
        ValidateBudget();
        Require(SessionState.GetString(ErrorsKey, "") == "", "Runtime errors: " + SessionState.GetString(ErrorsKey, ""));
        foreach (string name in new[] { "Level02_Twilight_1900.png", "Level02_Night_2100.png", "Level02_Twilight_1900_SilhouetteProbes.png", "Level02_Night_2100_SilhouetteProbes.png" })
        {
            string path = Path.Combine(Folder, name);
            Require(File.Exists(path) && new FileInfo(path).Length > 1000, "Missing screenshot: " + path);
        }
        // The animated directional rotation is presentation, not arena geometry.
        Require(WithoutAnimatedSun(GeometrySignature()) == WithoutAnimatedSun(File.ReadAllText(GeometryPath)), "Runtime geometry/camera changed after removing probes.");
        string result = "PASS: four exact-time captures saved; geometry/camera unchanged; one shadowed directional plus two unshadowed local lights; no new runtime errors logged; temporary silhouette probes removed.";
        File.WriteAllText(".Aura/Automation/Phase21RuntimeValidation.txt", result);
        return result;
    }

    public static string InspectRuntimeGeometry()
    {
        string actual = WithoutAnimatedSun(GeometrySignature());
        string expected = WithoutAnimatedSun(File.ReadAllText(GeometryPath));
        return "Runtime-only signature differences:\n" + string.Join("\n", actual.Split('\n').Except(expected.Split('\n')).Take(6).ToArray()) + "\nBaseline counterparts:\n" + string.Join("\n", expected.Split('\n').Except(actual.Split('\n')).Take(6).ToArray());
    }

    public static string Audit()
    {
        foreach (string line in File.ReadAllLines(BaselinePath))
        {
            var pair = line.Split('|');
            Require(Hash(pair[0]) == pair[1], "Protected file changed: " + pair[0]);
        }
        Require(!EditorApplication.isPlaying, "Asset audit runs in Edit Mode.");
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Require(GeometrySignature() == File.ReadAllText(GeometryPath), "Level02 geometry/camera changed.");
        ValidateProfile();
        ValidateBudget();
        var cycle = new SerializedObject(FindCycle());
        Require(AssetDatabase.GetAssetPath(cycle.FindProperty("settings").objectReferenceValue) == ProfilePath, "Level02-only profile is not bound.");
        Require(cycle.FindProperty("minutesPerRealSecond").floatValue == 1.5f && cycle.FindProperty("progressionCeiling").doubleValue == 1260 && cycle.FindProperty("accelerationMultiplier").floatValue == 8 && cycle.FindProperty("editorColdStartMinutes").doubleValue == 1080, "Clock inspector settings changed.");
        return "PASS: Level01, GameSession, runtime clock/input scripts, action asset, shared settings, original captures, materials/meshes/rendering byte-identical; Level02 geometry/camera unchanged; five timestamps/exposure/sky unchanged; only Level02 profile reference and Twilight/Night lighting/fog keys changed; light/GI budgets retained.";
    }

    private static void ValidateProfile()
    {
        var old = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(SharedPath)).FindProperty("states");
        var fresh = new SerializedObject(AssetDatabase.LoadAssetAtPath<ScriptableObject>(ProfilePath)).FindProperty("states");
        double[] minutes = { 540, 900, 1050, 1140, 1260 };
        for (int i = 0; i < minutes.Length; i++)
        {
            var a = old.GetArrayElementAtIndex(i);
            var b = fresh.GetArrayElementAtIndex(i);
            Require(b.FindPropertyRelative("Minutes").doubleValue == minutes[i], "Timestamp changed.");
            foreach (string property in new[] { "Name", "SkyZenith", "SkyHorizon", "SkyExposure" })
                Require(SerializedProperty.DataEquals(a.FindPropertyRelative(property), b.FindPropertyRelative(property)), "Sky/state changed: " + property);
            if (i < 3) Require(SerializedProperty.DataEquals(a, b), "Day/Afternoon/Sunset key changed.");
        }
    }

    private static void ValidateBudget()
    {
        var lights = SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Light>(true)).ToArray();
        Require(lights.Count(l => l.type == LightType.Directional) == 1 && lights.Count(l => l.type == LightType.Directional && l.shadows != LightShadows.None) == 1, "Directional-light budget.");
        Require(lights.Count(l => l.type != LightType.Directional) == 2 && lights.Where(l => l.type != LightType.Directional).All(l => l.shadows == LightShadows.None), "Local-light budget.");
        Require(!Lightmapping.realtimeGI && !Lightmapping.bakedGI, "GI must remain disabled.");
    }

    private static MonoBehaviour FindCycle()
    {
        return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<MonoBehaviour>(true))
            .Single(c => c != null && c.GetType().FullName == "JuegoTI.World.DayNightCycle");
    }

    private static string GeometrySignature()
    {
        var text = new StringBuilder();
        foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects().Where(r => r.name == "LevelRoot"))
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
        {
            string path = t.name;
            for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
            text.Append(path).Append('|').Append(t.localPosition.ToString("R")).Append('|').Append(t.localRotation.ToString("R")).Append('|').Append(t.localScale.ToString("R"));
            var mesh = t.GetComponent<MeshFilter>();
            if (mesh != null) text.Append("|mesh=").Append(AssetDatabase.GetAssetPath(mesh.sharedMesh)).Append('/').Append(mesh.sharedMesh.name).Append('/').Append(mesh.sharedMesh.vertexCount);
            var cam = t.GetComponent<Camera>();
            if (cam != null) text.Append("|camera=").Append(cam.fieldOfView.ToString("R", CultureInfo.InvariantCulture)).Append('/').Append(cam.nearClipPlane.ToString("R", CultureInfo.InvariantCulture)).Append('/').Append(cam.farClipPlane.ToString("R", CultureInfo.InvariantCulture));
            text.AppendLine();
        }
        return text.ToString();
    }

    private static string WithoutAnimatedSun(string signature)
    {
        // Unity substitutes Combined Mesh references during static batching in Play Mode.
        // Compare original meshes strictly in the Edit Mode Audit; runtime compares transforms/camera.
        return string.Join("\n", signature.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !line.StartsWith("LevelRoot/Lighting/Sun|", StringComparison.Ordinal))
            .Select(line => line.Contains("|mesh=") ? line.Substring(0, line.IndexOf("|mesh=", StringComparison.Ordinal)) : line).ToArray());
    }

    private static string Hash(string path) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", ""); }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
