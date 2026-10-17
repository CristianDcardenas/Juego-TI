using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 - diagnostic: why does EnemyLeaf01_Bark load with _EMISSION off while its .mat on disk
// lists the keyword under m_ValidKeywords?
//
// It separates the two possible causes:
//   * a WRITE problem - EnableKeyword + SaveAssets does not persist the keyword to the file;
//   * a LOAD problem  - the file carries the keyword but the imported Material does not.
//
// It also checks whether the shader accepts the keyword at all (EnableKeyword followed by
// IsKeywordEnabled inside one call), which distinguishes "the shader rejects it" from
// "the serializer loses it".
public static class KeywordPersistenceProbe
{
    private const string Bark = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat";
    private const string Corruption = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat";
    private const string Eyes = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat";
    private const string Moss = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat";
    private const string StatusFile = ".Aura/Automation/KeywordPersistenceProbe.txt";

    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Phase 7 - _EMISSION keyword persistence probe");
        sb.AppendLine();

        string[] paths = { Bark, Corruption, Eyes, Moss };
        foreach (string path in paths) sb.AppendLine("load         " + Path.GetFileName(path) + " : " + State(path));
        sb.AppendLine();

        foreach (string path in paths)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { sb.AppendLine(Path.GetFileName(path) + " : missing"); continue; }

            sb.AppendLine("--- " + Path.GetFileName(path));
            sb.AppendLine("  before save : " + InMemory(m));

            m.EnableKeyword("_EMISSION");
            sb.AppendLine("  after enable: " + InMemory(m));

            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            sb.AppendLine("  file block  : " + FileBlock(path));

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Material reloaded = AssetDatabase.LoadAssetAtPath<Material>(path);
            sb.AppendLine("  after import: " + (reloaded == null ? "<null>" : InMemory(reloaded)));
            sb.AppendLine();
        }

        string final = sb.ToString();
        File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), final);
        return final;
    }

    private static string State(string path)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        return m == null ? "<missing>" : InMemory(m);
    }

    private static string InMemory(Material m)
    {
        Color e = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
        return "_EMISSION " + (m.IsKeywordEnabled("_EMISSION") ? "ON " : "OFF") +
               "  shaderKeywords [" + string.Join(",", m.shaderKeywords) + "]" +
               "  emission (" + C(e) + ")" +
               "  shader " + (m.shader == null ? "<null>" : m.shader.name);
    }

    // Reads the m_ValidKeywords block straight out of the file on disk.
    private static string FileBlock(string path)
    {
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("m_ValidKeywords", StringComparison.Ordinal))
            {
                var b = new StringBuilder();
                for (int j = i; j < lines.Length && j < i + 4; j++)
                {
                    b.Append(lines[j].Trim());
                    if (j + 1 < lines.Length && !lines[j + 1].TrimStart().StartsWith("-", StringComparison.Ordinal)) break;
                    b.Append(' ');
                }
                return b.ToString();
            }
        }
        return "<m_ValidKeywords not found>";
    }

    private static string C(Color c)
    {
        return c.r.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "," +
               c.g.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "," +
               c.b.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
    }
}
