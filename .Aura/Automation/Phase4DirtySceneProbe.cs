using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Read-only diagnostic for the Phase 4 dirty-scene guard failure.
// Reports the active scene, the scene-manager setup, every dirty component, and the
// scene-level settings that can dirty a scene without dirtying any component.
public static class Phase4DirtySceneProbe
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        Scene scene = SceneManager.GetActiveScene();
        sb.AppendLine("active scene name=" + scene.name + " path=" + scene.path +
                      " isLoaded=" + scene.isLoaded + " isDirty=" + scene.isDirty +
                      " rootCount=" + scene.rootCount);
        sb.AppendLine("isPlaying=" + EditorApplication.isPlaying + " isCompiling=" + EditorApplication.isCompiling +
                      " isUpdating=" + EditorApplication.isUpdating);

        foreach (SceneSetup s in EditorSceneManager.GetSceneManagerSetup())
            sb.AppendLine("  setup: path='" + s.path + "' loaded=" + s.isLoaded + " active=" + s.isActive);

        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
        sb.AppendLine("prefabStage=" + (stage == null ? "<none>" : stage.prefabAssetPath));

        var dirty = new List<string>();
        var lights = new List<string>();
        int total = 0;
        foreach (GameObject r in scene.GetRootGameObjects())
        {
            foreach (Component c in r.GetComponentsInChildren<Component>(true))
            {
                if (c == null) { sb.AppendLine("  NULL_MISSING_SCRIPT under root " + r.name); continue; }
                total++;
                string path = Path(c.transform, r.transform);
                if (c is UniversalAdditionalLightData) lights.Add(path);
                if (EditorUtility.IsDirty(c)) dirty.Add(path + "  <" + c.GetType().FullName + ">");
            }
        }
        sb.AppendLine("components scanned=" + total);
        sb.AppendLine("UniversalAdditionalLightData count=" + lights.Count);
        sb.AppendLine("dirty component count=" + dirty.Count);
        foreach (string d in dirty) sb.AppendLine("  DIRTY " + d);

        // Scene-level state that dirties a scene without dirtying any component.
        // DayNightCycle writes these in edit mode if it is [ExecuteAlways].
        sb.AppendLine("renderSettings ambientMode=" + RenderSettings.ambientMode +
                      " ambientLight=" + RenderSettings.ambientLight.ToString("R") +
                      " fog=" + RenderSettings.fog + " fogColor=" + RenderSettings.fogColor.ToString("R") +
                      " skybox=" + (RenderSettings.skybox == null ? "<null>" : RenderSettings.skybox.name));
        sb.AppendLine("lightmapSettings bakedGI=" + Lightmapping.bakedGI + " realtimeGI=" + Lightmapping.realtimeGI);
        sb.AppendLine("navSettingsCount=" + UnityEngine.AI.NavMesh.GetSettingsCount() + " pathToDisk=");
        sb.AppendLine("sceneFileOnDiskBytes=" + new System.IO.FileInfo(scene.path).Length);

        sb.AppendLine(dirty.Count == 0
            ? "DIAGNOSIS: scene dirty with ZERO dirty components -> a scene-level (non-component) edit is pending."
            : "DIAGNOSIS: " + dirty.Count + " dirty components listed above.");
        return sb.ToString();
    }

    private static string Path(Transform t, Transform stopAt)
    {
        string path = t.name;
        for (Transform p = t.parent; p != null && p != stopAt; p = p.parent) path = p.name + "/" + path;
        return path;
    }
}
