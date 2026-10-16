using System;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
public static class Phase3ResumeProbe
{
    public static string Inspect()
    {
        var scene = SceneManager.GetActiveScene();
        return "Scene=" + scene.path + "; dirty=" + scene.isDirty + "\n" + string.Join("\n", scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Component>(true)).Where(c => c != null && EditorUtility.IsDirty(c)).Select(c => c.gameObject.name + ":" + c.GetType().Name));
    }
    public static string PreserveAndReload()
    {
        var scene = SceneManager.GetActiveScene(); string path = scene.path;
        const string backup = "Assets/Game/Editor/Phase3ResumeUnsavedBackup.unity";
        if (File.Exists(backup)) throw new InvalidOperationException("Backup already exists.");
        if (!EditorSceneManager.SaveScene(scene, backup, true)) throw new Exception("Cannot preserve unsaved scene.");
        EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        return "Unsaved state preserved as a separate backup; reopened the approved saved scene without overwriting it.";
    }
    public static string CompareBackup()
    {
        string a = File.ReadAllText("Assets/Scenes/Level02_CorruptedRuins.unity"), b = File.ReadAllText("Assets/Game/Editor/Phase3ResumeUnsavedBackup.unity");
        var oldLines = a.Split('\n'); var newLines = b.Split('\n');
        var changes = oldLines.Except(newLines).Take(24).Select(s => "Saved-only: " + s).Concat(newLines.Except(oldLines).Take(24).Select(s => "Unsaved-only: " + s));
        return string.Join("\n", changes);
    }
}
