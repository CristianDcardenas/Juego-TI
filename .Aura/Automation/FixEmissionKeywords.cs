using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

// Diagnose + repair the _EMISSION keyword on the three emissive Level01 enemy materials.
// Reports the state before, forces the keyword on, saves, forces a reimport, and reports the state
// that actually round-tripped to disk.
public static class FixEmissionKeywords
{
    private static readonly string[] Paths =
    {
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat"
    };

    private static string Keywords(Material m)
    {
        string[] k = m.shaderKeywords;
        return k.Length == 0 ? "<none>" : string.Join(",", k);
    }

    public static string Execute()
    {
        var log = new StringBuilder();
        try
        {
            // ---- before
            log.AppendLine("BEFORE");
            foreach (string p in Paths)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null) { log.AppendLine("  " + p + " MISSING"); continue; }
                log.AppendLine("  " + System.IO.Path.GetFileName(p)
                    + "  keyword " + (m.IsKeywordEnabled("_EMISSION") ? "ON" : "off")
                    + "  keywords [" + Keywords(m) + "]"
                    + "  emis " + m.GetColor("_EmissionColor").ToString("F6"));
            }

            // ---- repair: re-assert the keyword on every material whose shader supports it
            log.AppendLine();
            log.AppendLine("REPAIR (enable + set dirty + save, then force-reimport)");
            foreach (string p in Paths)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null) continue;
                var keywords = new List<string>(m.shaderKeywords);
                if (!keywords.Contains("_EMISSION")) keywords.Add("_EMISSION");
                m.shaderKeywords = keywords.ToArray();
                m.EnableKeyword("_EMISSION");
                EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
            foreach (string p in Paths) AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);

            // ---- after
            log.AppendLine();
            log.AppendLine("AFTER (re-read from disk)");
            foreach (string p in Paths)
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
                if (m == null) { log.AppendLine("  " + p + " MISSING"); continue; }
                Color e = m.GetColor("_EmissionColor");
                log.AppendLine("  " + System.IO.Path.GetFileName(p)
                    + "  keyword " + (m.IsKeywordEnabled("_EMISSION") ? "ON" : "off")
                    + "  keywords [" + Keywords(m) + "]"
                    + "  emis (" + e.r.ToString("F6", CultureInfo.InvariantCulture) + ", " + e.g.ToString("F6", CultureInfo.InvariantCulture) + ", " + e.b.ToString("F6", CultureInfo.InvariantCulture) + ")"
                    + "  gi " + m.globalIlluminationFlags);
            }
        }
        catch (System.Exception e)
        {
            log.AppendLine("EXCEPTION: " + e);
        }
        return log.ToString();
    }
}
