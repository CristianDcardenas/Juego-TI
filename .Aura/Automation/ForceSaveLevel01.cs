using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Marks the open Level01 scene dirty (the field write above was applied through SerializedObject,
// which does not flag the scene) and saves it, then re-reads the value from the saved file's
// in-memory object to prove it stuck.
public static class ForceSaveLevel01
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        Scene scene = SceneManager.GetActiveScene();
        sb.AppendLine("scene    : " + scene.name + "  path " + scene.path);

        var wm = Object.FindFirstObjectByType<JuegoTI.Waves.WaveManager>();
        if (wm == null) return sb.AppendLine("ERROR: no WaveManager in scene").ToString();
        sb.AppendLine("prefab   : " + (wm.EnemyPrefab != null ? AssetDatabase.GetAssetPath(wm.EnemyPrefab) : "<null>"));

        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        sb.AppendLine("saved    : " + saved + "  dirty after " + scene.isDirty);

        // Confirm by re-reading the serialized property straight off the scene object.
        var so = new SerializedObject(wm);
        SerializedProperty p = so.FindProperty("enemyPrefab");
        Object refObj = p != null ? p.objectReferenceValue : null;
        sb.AppendLine("serialized enemyPrefab: " + (refObj != null ? AssetDatabase.GetAssetPath(refObj) : "<null>"));
        return sb.ToString();
    }
}
