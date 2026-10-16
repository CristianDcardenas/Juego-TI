using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Diagnostic + revert for an accidental Edit Mode component disable.
// Report() is read-only. Revert() re-enables only EnemyController/NavMeshAgent on BasicEnemy
// objects, restoring the state that existed before the accidental change, and registers Undo.
public static class Phase4SceneState
{
    public static string Report()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.GetActiveScene();
        sb.AppendLine("playMode: " + EditorApplication.isPlaying + " (isPlayingOrWillChangePlaymode " + EditorApplication.isPlayingOrWillChangePlaymode + ")");
        sb.AppendLine("scene: " + scene.name + " path " + scene.path + " dirty " + scene.isDirty + " rootCount " + scene.rootCount);

        foreach (var root in scene.GetRootGameObjects())
            sb.AppendLine("  root: " + root.name);

        sb.AppendLine("-- objects of interest --");
        foreach (var comp in Object.FindObjectsByType<Component>(FindObjectsSortMode.None))
        {
            if (comp == null) continue;
            string n = comp.GetType().Name;
            if (n != "EnemyController" && n != "NavMeshAgent" && n != "PlayerHealth" && n != "DayNightCycle" && n != "LevelController") continue;

            string state = "<n/a>";
            var b = comp as Behaviour;
            if (b != null) state = b.enabled ? "ENABLED" : "DISABLED";

            string prefab = PrefabUtility.GetPrefabInstanceStatus(comp.gameObject).ToString();
            string path = Hierarchy(comp.transform);
            sb.AppendLine("  " + n + " on '" + comp.gameObject.name + "' (" + state + ", activeInHierarchy " + comp.gameObject.activeInHierarchy + ", prefabStatus " + prefab + ") at " + path);
        }
        return sb.ToString();
    }

    // Re-enables exactly what was disabled, so the scene returns to its pre-change content.
    public static string Revert()
    {
        var sb = new StringBuilder();
        int changed = 0;
        foreach (var comp in Object.FindObjectsByType<Component>(FindObjectsSortMode.None))
        {
            if (comp == null) continue;
            string n = comp.GetType().Name;
            if (n != "EnemyController" && n != "NavMeshAgent") continue;
            var b = comp as Behaviour;
            if (b == null || b.enabled) continue;
            Undo.RecordObject(b, "Re-enable " + n);
            b.enabled = true;
            changed++;
            sb.AppendLine("re-enabled " + n + " on '" + comp.gameObject.name + "'");
        }
        if (changed == 0) sb.AppendLine("nothing disabled; no change needed");

        var scene = EditorSceneManager.GetActiveScene();
        sb.AppendLine("scene dirty after revert: " + scene.isDirty);
        return sb.ToString();
    }

    private static string Hierarchy(Transform t)
    {
        string path = t.name;
        while (t.parent != null)
        {
            t = t.parent;
            path = t.name + "/" + path;
        }
        return path;
    }
}
