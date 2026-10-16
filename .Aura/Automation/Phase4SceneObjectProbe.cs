using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Read-only: the first probe only scanned Components. Scene-level objects (RenderSettings,
// LightmapSettings, OcclusionCullingSettings, NavMeshSettings, embedded LightingSettings) are
// NOT Components, so a stale dirty flag on one of those is invisible to that scan. Enumerate them.
public static class Phase4SceneObjectProbe
{
    public static string Execute()
    {
        Scene scene = SceneManager.GetActiveScene();
        var sb = new StringBuilder();
        sb.AppendLine("scene=" + scene.path + " isDirty=" + scene.isDirty);

        sb.AppendLine("--- every non-persistent, non-Component scene object ---");
        int dirtyCount = 0;
        foreach (Object o in Resources.FindObjectsOfTypeAll<Object>())
        {
            if (o == null) continue;
            if (o is Component || o is GameObject) continue;
            if (EditorUtility.IsPersistent(o)) continue;
            bool dirty = EditorUtility.IsDirty(o);
            if (dirty) dirtyCount++;
            sb.AppendLine("  " + o.GetType().FullName + " name='" + o.name + "' dirty=" + dirty +
                          " assetPath='" + AssetDatabase.GetAssetPath(o) + "'");
        }
        sb.AppendLine("dirty non-Component scene objects = " + dirtyCount);

        // Lighting settings can live embedded in the scene (not a Component, not a separate asset).
        LightingSettings ls = Lightmapping.lightingSettings;
        sb.AppendLine("Lightmapping.lightingSettings = " + (ls == null ? "<null>" :
            ls.name + " assetPath='" + AssetDatabase.GetAssetPath(ls) + "' dirty=" + EditorUtility.IsDirty(ls)));

        // Any dirty object at all that is referenced from this scene, persistent or not.
        sb.AppendLine("--- dirty objects of any kind that are not persistent assets ---");
        foreach (Object o in Resources.FindObjectsOfTypeAll<Object>())
        {
            if (o == null || EditorUtility.IsPersistent(o)) continue;
            if (EditorUtility.IsDirty(o))
            {
                var c = o as Component;
                var g = o as GameObject;
                sb.AppendLine("  DIRTY " + o.GetType().FullName + " name='" + o.name + "'" +
                              (c != null ? " on sceneObject='" + c.gameObject.scene.name + "'" : "") +
                              (g != null ? " scene='" + g.scene.name + "'" : ""));
            }
        }

        sb.AppendLine("--- disk scene-level blocks ---");
        Dump(sb, scene.path, "LightmapSettings:");
        Dump(sb, scene.path, "OcclusionCullingSettings:");
        Dump(sb, scene.path, "NavMeshSettings:");
        return sb.ToString();
    }

    private static void Dump(StringBuilder sb, string path, string header)
    {
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimEnd() != header && lines[i] != header) continue;
            sb.AppendLine("block " + header);
            for (int j = i; j < lines.Length && j < i + 24; j++)
            {
                if (j > i && !lines[j].StartsWith("  ")) break;
                sb.AppendLine("  " + lines[j]);
            }
            return;
        }
        sb.AppendLine("block " + header + " <not present on disk>");
    }
}
