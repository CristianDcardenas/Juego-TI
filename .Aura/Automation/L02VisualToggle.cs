using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Diagnostic toggle for the Level02 night-silhouette investigation.
// Saves the scene with LevelRoot/Environment/VisualRuins deactivated (or restored) so the authoritative
// night gate can be re-run with the ruin geometry present vs absent. The VisualRuins layer is fully
// reproducible (Level02ArtPass.Rebuild re-authors it deterministically), so this is safely reversible.
public static class L02VisualToggle
{
    const string ScenePath = "Assets/Scenes/Level02_CorruptedRuins.unity";

    static string Set(bool active)
    {
        if (EditorApplication.isPlaying) return "ABORT: exit Play Mode first.";
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) return "ABORT: active scene is '" + scene.path + "'";

        var go = GameObject.Find("LevelRoot/Environment/VisualRuins");
        if (go == null) return "ABORT: VisualRuins not found";

        go.SetActive(active);
        EditorSceneManager.MarkSceneDirty(scene);
        bool saved = EditorSceneManager.SaveScene(scene);
        return "VisualRuins active = " + active + "   renderers " +
               go.GetComponentsInChildren<Renderer>(true).Length + "   saved " + saved
               + "   (colliders still " +
               GameObject.Find("LevelRoot/Environment").GetComponentsInChildren<Collider>(true).Length + ")";
    }

    public static string Off() { return Set(false); }
    public static string On() { return Set(true); }
}
