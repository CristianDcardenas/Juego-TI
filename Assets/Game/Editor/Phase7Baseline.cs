using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Phase 7 baseline: hashes every asset Phase 7 must not change, proves whether the active scene's
// dirty flag is stale (0 dirty objects) or a real edit, and only then clears it by reopening the
// scene from disk - the approved Phase 4/6 precedent. The scene file itself is proven unchanged.
public static class Phase7Baseline
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== PHASE 7 BASELINE ===");

        Scene scene = SceneManager.GetActiveScene();
        sb.AppendLine("--- ACTIVE SCENE ---");
        sb.AppendLine("path=" + scene.path + " isDirty=" + scene.isDirty + " roots=" + scene.rootCount);

        int dirtyObjects = 0;
        string firstDirty = "";
        foreach (var go in scene.GetRootGameObjects())
            foreach (var c in go.GetComponentsInChildren<Component>(true))
            {
                if (c == null) continue;
                if (!EditorUtility.IsDirty(c)) continue;
                dirtyObjects++;
                if (firstDirty.Length == 0) firstDirty = PathOf(c.transform) + " : " + c.GetType().Name;
            }
        sb.AppendLine("dirtyComponentCount=" + dirtyObjects + (dirtyObjects > 0 ? "  first=" + firstDirty : ""));

        if (scene.isDirty && dirtyObjects == 0)
        {
            string p = scene.path;
            string before = Sha(p);
            long bytesBefore = new FileInfo(p).Length;
            EditorSceneManager.OpenScene(p, OpenSceneMode.Single);
            Scene after = SceneManager.GetActiveScene();
            sb.AppendLine("STALE_FLAG_CLEARED isDirtyAfter=" + after.isDirty + " diskUnchanged=" + (Sha(p) == before && new FileInfo(p).Length == bytesBefore));
        }

        sb.AppendLine();
        sb.AppendLine("--- BASELINE HASHES (Assets/Game, both scenes, build settings) ---");
        var roots = new List<string> { "Assets/Game", "Assets/Scenes", "Assets/InputSystem_Actions.inputactions", "ProjectSettings/EditorBuildSettings.asset" };
        var paths = new List<string>();
        foreach (string root in roots)
        {
            if (File.Exists(root)) { paths.Add(root); continue; }
            if (!Directory.Exists(root)) continue;
            paths.AddRange(Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => f.Replace('\\', '/'))
                .Where(f => !f.EndsWith(".meta")));
        }
        paths.Sort(StringComparer.Ordinal);
        foreach (string p in paths)
        {
            var fi = new FileInfo(p);
            sb.AppendLine(Sha(p) + "  " + fi.Length.ToString(Inv) + "  " + p);
        }
        sb.AppendLine("fileCount=" + paths.Count);

        string outPath = Path.Combine(Application.dataPath, "../.Aura/Automation/Phase7Baseline.txt");
        File.WriteAllText(outPath, sb.ToString());
        return "wrote " + outPath + "  files=" + paths.Count + "  activeScene=" + SceneManager.GetActiveScene().name + " (was " + scene.name + ")";
    }

    static string PathOf(Transform t)
    {
        var s = t.name;
        var p = t.parent;
        while (p != null) { s = p.name + "/" + s; p = p.parent; }
        return s;
    }

    internal static string Sha(string p)
    {
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-", "");
    }
}
