using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class DeleteStaleResumeBackup
{
    const string AssetPath = "Assets/Game/Editor/Phase3ResumeUnsavedBackup.unity";
    const string Guid = "5797dfdbb8a56af439ec9aacd266465f";

    public static string Execute()
    {
        var report = new List<string>();

        // 1. Confirm the asset still exists as expected.
        if (!System.IO.File.Exists(AssetPath))
        {
            report.Add("ASSET MISSING: " + AssetPath + " (nothing to delete)");
            return string.Join("\n", report);
        }

        var meta = System.IO.File.Exists(AssetPath + ".meta");
        report.Add("target=" + AssetPath);
        report.Add("bytes=" + new System.IO.FileInfo(AssetPath).Length);
        report.Add("meta_present=" + meta);

        // 2. Re-verify unreferenced: scan every non-meta text file under Assets for the guid/path.
        var hits = new List<string>();
        var root = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "Assets");
        foreach (var file in System.IO.Directory.GetFiles(root, "*", System.IO.SearchOption.AllDirectories))
        {
            if (file.EndsWith(".meta") || file.EndsWith(".unity") && file.Replace('\\', '/').EndsWith(AssetPath))
            {
                // still inspect meta files of OTHER assets; skip only the target's own meta
                if (file.Replace('\\', '/').EndsWith(AssetPath + ".meta"))
                {
                    continue;
                }
            }
            string text;
            try { text = System.IO.File.ReadAllText(file); }
            catch { continue; }
            if (text.Contains(Guid) || text.Contains("Phase3ResumeUnsavedBackup"))
            {
                hits.Add(file.Replace('\\', '/').Substring(root.Length - "Assets".Length));
            }
        }

        report.Add("references_found=" + hits.Count);
        foreach (var h in hits) report.Add("  ref -> " + h);

        var blocking = hits.Where(h => !h.EndsWith("Phase3ResumeUnsavedBackup.unity") && !h.EndsWith("Phase3ResumeUnsavedBackup.unity.meta")).ToArray();
        if (blocking.Length > 0)
        {
            report.Add("ABORT: external references exist, not deleting.");
            return string.Join("\n", report);
        }

        // 3. Build settings must not list it.
        var inBuild = EditorBuildSettings.scenes.Any(s => s.path == AssetPath);
        report.Add("in_build_settings=" + inBuild);
        if (inBuild)
        {
            report.Add("ABORT: asset is in build settings, not deleting.");
            return string.Join("\n", report);
        }

        // 4. Clean delete (asset + meta) through the AssetDatabase.
        bool deleted = AssetDatabase.DeleteAsset(AssetPath);
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        report.Add("DeleteAsset_returned=" + deleted);
        report.Add("asset_exists_after=" + System.IO.File.Exists(AssetPath));
        report.Add("meta_exists_after=" + System.IO.File.Exists(AssetPath + ".meta"));
        report.Add("loadable_after=" + (AssetDatabase.LoadAssetAtPath<Object>(AssetPath) != null));
        report.Add("guid_index_hit=" + (AssetDatabase.AssetPathToGUID(AssetPath) ?? "<none>"));

        report.Add(deleted && !System.IO.File.Exists(AssetPath) && !System.IO.File.Exists(AssetPath + ".meta")
            ? "RESULT: PASS - stale asset and metadata deleted cleanly."
            : "RESULT: FAIL - asset or metadata remains.");

        return string.Join("\n", report);
    }
}
