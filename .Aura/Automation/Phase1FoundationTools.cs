using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Phase1FoundationTools
{
    public static string Inspect()
    {
        var requiredTypes = new Dictionary<string, string[]>
        {
            { "UnityEditor.AssetDatabase", new[] { "CreateFolder", "IsValidFolder", "CreateAsset", "LoadAssetAtPath", "SaveAssets", "AssetPathToGUID" } },
            { "UnityEditor.SceneManagement.EditorSceneManager", new[] { "NewScene", "SaveScene", "OpenScene", "CloseScene" } },
            { "UnityEditor.SerializedObject", new[] { "FindProperty", "ApplyModifiedPropertiesWithoutUndo" } },
            { "UnityEditor.SessionState", new[] { "GetString", "SetString" } },
            { "UnityEngine.SceneManagement.SceneManager", new[] { "LoadSceneAsync", "GetActiveScene", "SetActiveScene" } },
            { "UnityEngine.GameObject", new[] { "AddComponent", "GetComponentsInChildren" } },
            { "UnityEngine.Object", new[] { "DontDestroyOnLoad", "FindFirstObjectByType", "FindObjectsByType" } }
        };
        var output = new List<string>();
        foreach (var item in requiredTypes)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType(item.Key, false)).FirstOrDefault(candidate => candidate != null);
            if (type == null)
                throw new InvalidOperationException("Missing required Editor API: " + item.Key);
            var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance);
            foreach (var member in item.Value)
            {
                var matches = methods.Where(method => method.Name == member).ToArray();
                if (matches.Length == 0)
                    throw new InvalidOperationException("Missing required Editor API: " + item.Key + "." + member);
                output.Add(item.Key + "." + member + ": " + matches[0]);
            }
        }
        return string.Join("\n", output);
    }

    private const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    private const string RuinsScene = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string SampleScene = "Assets/Scenes/SampleScene.unity";
    private const string Key = "JuegoTI.Phase1.";

    public static string Install()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Editor must be idle in Edit Mode.");
        FindType("JuegoTI.Game.GameSession");
        var configType = FindType("JuegoTI.Game.LevelConfig");
        var controllerType = FindType("JuegoTI.Game.LevelController");
        var forestConfigPath = "Assets/Game/Config/Level01_CursedForest.asset";
        var ruinsConfigPath = "Assets/Game/Config/Level02_CorruptedRuins.asset";
        foreach (var path in new[] { ForestScene, RuinsScene, forestConfigPath, ruinsConfigPath })
            Require(string.IsNullOrEmpty(AssetDatabase.AssetPathToGUID(path)), "Refusing to overwrite an existing asset: " + path);

        SessionState.SetString(Key + "SampleHash", HashFile(SampleScene));
        SessionState.SetString(Key + "SampleMetaHash", HashFile(SampleScene + ".meta"));
        var folders = new[]
        {
            "Assets/Game/Scripts/Game", "Assets/Game/Scripts/Player", "Assets/Game/Scripts/Combat",
            "Assets/Game/Scripts/Enemies", "Assets/Game/Scripts/Waves", "Assets/Game/Scripts/Portal",
            "Assets/Game/Scripts/World", "Assets/Game/Scripts/UI", "Assets/Game/Config",
            "Assets/Game/Prefabs", "Assets/Game/Materials", "Assets/Game/VFX", "Assets/Game/Models",
            "Assets/Game/Textures", "Assets/Game/UI", "Assets/Game/Input",
            "Assets/Game/Tests/EditMode", "Assets/Game/Tests/PlayMode"
        };
        foreach (var folder in folders)
            EnsureFolder(folder);

        var forest = CreateConfig(configType, "Level01_CursedForest", ForestScene, forestConfigPath);
        var ruins = CreateConfig(configType, "Level02_CorruptedRuins", RuinsScene, ruinsConfigPath);
        CreateFoundationScene(ForestScene, forest, controllerType);
        CreateFoundationScene(RuinsScene, ruins, controllerType);

        var buildScenes = EditorBuildSettings.scenes.ToList();
        foreach (var path in new[] { ForestScene, RuinsScene })
        {
            Require(!buildScenes.Any(entry => entry.path == path), "Unexpected duplicate build scene: " + path);
            buildScenes.Add(new EditorBuildSettingsScene(path, true));
        }
        EditorBuildSettings.scenes = buildScenes.ToArray();
        return ValidateEditorAssets();
    }

    public static string ValidateEditorAssets()
    {
        Require(!EditorApplication.isPlaying, "Asset validation requires Edit Mode.");
        var original = SceneManager.GetActiveScene();
        var controllerType = FindType("JuegoTI.Game.LevelController");
        var summaries = new List<string>();
        try
        {
            foreach (var path in new[] { ForestScene, RuinsScene })
            {
                var scene = SceneManager.GetSceneByPath(path);
                var alreadyLoaded = scene.IsValid() && scene.isLoaded;
                if (!alreadyLoaded)
                    scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    var roots = scene.GetRootGameObjects();
                    Require(roots.Length == 1 && roots[0].name == "LevelRoot", "Unexpected foundation hierarchy: " + path);
                    var controllers = roots[0].GetComponentsInChildren(controllerType, true);
                    Require(controllers.Length == 1, "Expected exactly one LevelController: " + path);
                    var config = new SerializedObject(controllers[0]).FindProperty("levelConfig").objectReferenceValue;
                    Require(config != null, "Missing LevelConfig: " + path);
                    var serialized = new SerializedObject(config);
                    Require(serialized.FindProperty("scenePath").stringValue == path, "LevelConfig path mismatch: " + path);
                    Require(serialized.FindProperty("levelId").stringValue == Path.GetFileNameWithoutExtension(path), "Level ID mismatch: " + path);
                    Require(EditorBuildSettings.scenes.Count(entry => entry.path == path && entry.enabled) == 1, "Build registration mismatch: " + path);
                    summaries.Add(path + ": opens correctly; one LevelRoot/LevelController; valid config; registered once");
                }
                finally
                {
                    if (!alreadyLoaded)
                        EditorSceneManager.CloseScene(scene, true);
                }
            }
        }
        finally
        {
            if (original.IsValid() && original.isLoaded)
                SceneManager.SetActiveScene(original);
        }
        Require(HashFile(SampleScene) == SessionState.GetString(Key + "SampleHash", ""), "SampleScene content changed.");
        Require(HashFile(SampleScene + ".meta") == SessionState.GetString(Key + "SampleMetaHash", ""), "SampleScene metadata changed.");
        summaries.Add("SampleScene.unity and its .meta: SHA-256 unchanged");
        summaries.Add("Build list: " + string.Join(", ", EditorBuildSettings.scenes.Select((entry, index) => index + "=" + entry.path + " enabled=" + entry.enabled)));
        summaries.Add("Active scene preserved: " + SceneManager.GetActiveScene().path);
        return string.Join("\n", summaries);
    }

    private static Component validationOwner;
    private static Scene sceneBeforeLoad;

    public static string BeginRuntimeValidation()
    {
        Require(EditorApplication.isPlaying, "Start Play Mode in Level01 before runtime validation.");
        var session = RequireSession("Level01_CursedForest", 540d);
        validationOwner = session;
        var type = session.GetType();
        Require((bool)type.GetMethod("AdvanceToAtLeast").Invoke(session, new object[] { 630d }), "Forward time update failed.");
        Require(!(bool)type.GetMethod("AdvanceToAtLeast").Invoke(session, new object[] { 600d }), "Backward time update was accepted.");
        Require(!(bool)type.GetMethod("AdvanceTime").Invoke(session, new object[] { 0d }), "Zero time update unexpectedly changed time.");
        foreach (var invalid in new[] { -1d, double.NaN, double.PositiveInfinity })
        {
            var rejected = false;
            try { type.GetMethod("AdvanceTime").Invoke(session, new object[] { invalid }); }
            catch (TargetInvocationException exception) { rejected = exception.InnerException is ArgumentOutOfRangeException; }
            Require(rejected, "Invalid time input was not rejected.");
        }
        new GameObject("Phase1_DuplicateSession_ValidationOnly").AddComponent(type);
        SessionState.SetString(Key + "RuntimeResult", "RUNNING: initialization/time validation passed; duplicate awaiting end-of-frame destruction");
        return SessionState.GetString(Key + "RuntimeResult", "");
    }

    public static string LoadLevel02ForValidation()
    {
        RequireSession("Level01_CursedForest", 630d);
        return BeginLoad(RuinsScene);
    }

    public static string CheckLevel02AndRetry()
    {
        if (!LoadHasCompleted(RuinsScene))
            return "WAIT: Level02 loading";
        var session = RequireSession("Level02_CorruptedRuins", 630d);
        session.GetType().GetMethod("AdvanceTime").Invoke(session, new object[] { 10d });
        return "Level01 -> Level02 preserved owner/time; " + BeginLoad(RuinsScene);
    }

    public static string CheckRetryAndReturnToLevel01()
    {
        if (!LoadHasCompleted(RuinsScene))
            return "WAIT: Level02 retry loading";
        RequireSession("Level02_CorruptedRuins", 640d);
        return "Same-level retry preserved owner/time; " + BeginLoad(ForestScene);
    }

    public static string CompleteRuntimeValidation()
    {
        if (!LoadHasCompleted(ForestScene))
            return "WAIT: Level01 return loading";
        RequireSession("Level01_CursedForest", 640d);
        const string result = "PASS: 540-minute initialization; forward-only/invalid-input time checks; duplicate rejected; one root DontDestroyOnLoad GameSession; identical owner across Level01 -> Level02 -> Level02 retry -> Level01; CurrentLevel correct; CurrentTime preserved at 630 then 640 minutes";
        SessionState.SetString(Key + "RuntimeResult", result);
        Debug.Log("[Phase1] " + result);
        validationOwner = null;
        sceneBeforeLoad = default(Scene);
        return result;
    }

    public static string GetRuntimeValidationResult()
    {
        return SessionState.GetString(Key + "RuntimeResult", "NOT RUN");
    }

    private static Component RequireSession(string levelId, double time)
    {
        Require(EditorApplication.isPlaying, "Runtime checks require Play Mode.");
        var type = FindType("JuegoTI.Game.GameSession");
        var session = type.GetProperty("Instance").GetValue(null, null) as Component;
        Require(session != null, "Missing GameSession singleton.");
        var instances = UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None);
        Require(instances.Length == 1, "Expected exactly one GameSession; found " + instances.Length);
        Require(session.transform.parent == null, "GameSession must be a root object.");
        Require(session.gameObject.scene.name == "DontDestroyOnLoad", "GameSession was not persisted.");
        Require((string)type.GetProperty("CurrentLevel").GetValue(session, null) == levelId, "CurrentLevel mismatch.");
        Require((double)type.GetProperty("CurrentTime").GetValue(session, null) == time, "CurrentTime reset or changed unexpectedly.");
        if (time != 540d && validationOwner != null)
            Require(session == validationOwner, "Original GameSession instance was replaced.");
        return session;
    }

    private static string BeginLoad(string path)
    {
        sceneBeforeLoad = SceneManager.GetActiveScene();
        var operation = SceneManager.LoadSceneAsync(path, LoadSceneMode.Single);
        Require(operation != null, "Scene loading did not start: " + path);
        return "Loading " + path;
    }

    private static bool LoadHasCompleted(string path)
    {
        var scene = SceneManager.GetActiveScene();
        return scene.path == path && scene.isLoaded && !scene.Equals(sceneBeforeLoad);
    }

    private static UnityEngine.Object CreateConfig(Type type, string levelId, string scenePath, string assetPath)
    {
        var config = ScriptableObject.CreateInstance(type);
        var serialized = new SerializedObject(config);
        serialized.FindProperty("levelId").stringValue = levelId;
        serialized.FindProperty("scenePath").stringValue = scenePath;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(config, assetPath);
        return config;
    }

    private static void CreateFoundationScene(string path, UnityEngine.Object config, Type controllerType)
    {
        var original = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try
        {
            var root = new GameObject("LevelRoot");
            SceneManager.MoveGameObjectToScene(root, scene);
            var controller = root.AddComponent(controllerType);
            var serialized = new SerializedObject(controller);
            serialized.FindProperty("levelConfig").objectReferenceValue = config;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Require(EditorSceneManager.SaveScene(scene, path), "Failed to save new scene: " + path);
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
            if (original.IsValid() && original.isLoaded)
                SceneManager.SetActiveScene(original);
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        var parent = path.Substring(0, path.LastIndexOf('/'));
        EnsureFolder(parent);
        Require(!string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path))), "Failed to create folder: " + path);
    }

    private static Type FindType(string name)
    {
        var type = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType(name, false))
            .FirstOrDefault(candidate => candidate != null);
        Require(type != null, "Required compiled type is unavailable: " + name);
        return type;
    }

    private static string HashFile(string path)
    {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath, "..", path)))).Replace("-", "");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
