using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

// Throwaway Phase 6 diagnostic: reports exactly why the Install() dirty-scene guard refused, i.e. which
// components Unity considers unsaved and whether the live arena still matches the approved Phase 5 signature.
public static class Phase6DirtyProbe
{
    public static string Run()
    {
        var sb = new StringBuilder();
        Scene active = SceneManager.GetActiveScene();
        sb.AppendLine("active scene: " + active.path);
        sb.AppendLine("isDirty: " + active.isDirty);
        sb.AppendLine("loaded scenes: " + SceneManager.loadedSceneCount);

        Component[] dirty = active.GetRootGameObjects()
            .SelectMany(r => r.GetComponentsInChildren<Component>(true))
            .Where(c => c != null && EditorUtility.IsDirty(c))
            .ToArray();

        int nonLight = dirty.Count(c => !(c is UniversalAdditionalLightData));
        sb.AppendLine("dirty components: " + dirty.Length + " (non-light: " + nonLight + ")");
        foreach (Component c in dirty.Take(60))
            sb.AppendLine("  " + PathOf(c) + " :: " + c.GetType().FullName);

        GameObject root = active.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (root == null) { sb.AppendLine("LevelRoot: MISSING"); return sb.ToString(); }

        string baseline = ".Aura/Automation/Phase5Geometry_" + Path.GetFileNameWithoutExtension(active.path) + ".txt";
        sb.AppendLine("baseline file exists: " + File.Exists(baseline));
        if (!File.Exists(baseline)) return sb.ToString();

        MethodInfo sig = typeof(Phase6SetupTools).GetMethod("Signature", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo norm = typeof(Phase6SetupTools).GetMethod("Normalize", BindingFlags.NonPublic | BindingFlags.Static);
        MethodInfo diff = typeof(Phase6SetupTools).GetMethod("DescribeDifference", BindingFlags.NonPublic | BindingFlags.Static);

        string expected = (string)norm.Invoke(null, new object[] { File.ReadAllText(baseline) });
        string current = (string)norm.Invoke(null, new object[] { sig.Invoke(null, new object[] { root.transform, false }) });
        sb.AppendLine("arena signature matches approved Phase 5: " + (expected == current));
        if (expected != current)
            sb.AppendLine((string)diff.Invoke(null, new object[] { expected, current, 40 }));

        return sb.ToString();
    }

    private static string PathOf(Component c)
    {
        string path = c.gameObject.name;
        for (Transform t = c.gameObject.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
        return path;
    }
}
