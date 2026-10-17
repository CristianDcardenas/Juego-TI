using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 - fix: rebuild the four EnemyLeaf01 materials from the project's own working URP material.
//
// Evidence:
//   * the night gate failed at body 0.039 vs background 0.155, and its emission control frame was byte-identical;
//   * BarkEmissionProbe proved the emission path itself works - forcing _EmissionColor to magenta lifted the masked
//     body mean by 0.261 - so the body was dark because the material never emitted;
//   * KeywordPersistenceProbe and MaterialRoundTripProbe showed the keyword is dropped again on import for these
//     four files, while Enemy_GrayboxBody.mat keeps it through save, Refresh and a forced reimport, and a clone of
//     that material keeps it too even after its colours are changed;
//   * hand-injecting URP's AssetVersion document did not hold: Unity re-serialised the file and dropped it.
//
// So each material is built the way the project's working material was built: copy the template, set the values,
// write the result over the existing file. The .meta files are never touched, so every GUID stays put and the
// prefab's renderer references do not move. Each material's authored colours and smoothness are read off the
// current asset before its file is overwritten, so no value drifts.
public static class RebuildMaterialsFromTemplate
{
    private const string Template = "Assets/Game/Materials/Enemy_GrayboxBody.mat";
    private const string TempPath = "Assets/Game/Materials/__TemplateClone.mat";
    private const string StatusFile = ".Aura/Automation/RebuildMaterialsFromTemplate.txt";
    private const string BackupFolder = ".Aura/Automation/Backup";

    private static readonly string[] Paths =
    {
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat"
    };

    private static readonly string[] Names =
    {
        "EnemyLeaf01_Bark", "EnemyLeaf01_Corruption", "EnemyLeaf01_Eyes", "EnemyLeaf01_Moss"
    };

    private static readonly bool[] Emissive = { true, true, true, false };

    private static readonly StringBuilder Log = new StringBuilder();

    public static string Execute()
    {
        Log.AppendLine("Phase 7 - rebuild EnemyLeaf01 materials from the working URP template");
        Log.AppendLine();

        Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), BackupFolder));

        if (AssetDatabase.LoadAssetAtPath<Material>(Template) == null)
            return Finish("ERROR: template missing at " + Template);

        for (int i = 0; i < Paths.Length; i++)
        {
            string path = Paths[i];
            string name = Names[i];
            bool emissive = Emissive[i];

            Log.AppendLine("--- " + name);
            Material current = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (current == null) { Log.AppendLine("  source material missing; skipped"); continue; }

            Color baseColour = current.GetColor("_BaseColor");
            Color emissionColour = current.HasProperty("_EmissionColor") ? current.GetColor("_EmissionColor") : Color.black;
            float smoothness = current.HasProperty("_Smoothness") ? current.GetFloat("_Smoothness") : 0.5f;
            float metallic = current.HasProperty("_Metallic") ? current.GetFloat("_Metallic") : 0f;

            Log.AppendLine("  carried      : base " + Col(baseColour) + "  emission " + Col(emissionColour) +
                           "  smoothness " + F2(smoothness) + "  metallic " + F2(metallic) +
                           "  emissive " + emissive);

            Backup(path);

            AssetDatabase.DeleteAsset(TempPath);
            if (!AssetDatabase.CopyAsset(Template, TempPath))
            {
                Log.AppendLine("  CLONE FAILED from " + Template);
                continue;
            }

            Material clone = AssetDatabase.LoadAssetAtPath<Material>(TempPath);
            if (clone == null) { Log.AppendLine("  clone did not load"); continue; }

            clone.SetColor("_BaseColor", baseColour);
            if (clone.HasProperty("_Color")) clone.SetColor("_Color", baseColour);
            clone.SetColor("_EmissionColor", emissive ? emissionColour : Color.black);
            clone.SetFloat("_Smoothness", smoothness);
            clone.SetFloat("_Metallic", metallic);
            if (emissive) clone.EnableKeyword("_EMISSION"); else clone.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(clone);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Write the cloned bytes over the target file. The .meta beside it is untouched, so the GUID holds.
            string clonedText = File.ReadAllText(TempPath);
            clonedText = Rename(clonedText, "__TemplateClone", name);
            File.WriteAllText(path, clonedText);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

            Material rebuilt = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (rebuilt == null) { Log.AppendLine("  rebuilt material did not load"); continue; }

            Log.AppendLine("  after import : " + InMemory(rebuilt) + "  base " + Col(rebuilt.GetColor("_BaseColor")) +
                           "  emission " + Col(rebuilt.GetColor("_EmissionColor")) +
                           "  smoothness " + F2(rebuilt.GetFloat("_Smoothness")));
            Log.AppendLine("  file block   : " + FileBlock(path));
            Log.AppendLine("  gi flags     : " + rebuilt.globalIlluminationFlags);
            Log.AppendLine();
        }

        AssetDatabase.DeleteAsset(TempPath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Log.AppendLine("after save + refresh:");
        for (int i = 0; i < Paths.Length; i++)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(Paths[i]);
            Log.AppendLine("  " + Names[i] + " : " + (m == null ? "<null>" : InMemory(m)) +
                           "   target " + (Emissive[i] ? "ON (emissive)" : "OFF (no emission)"));
        }

        return Finish(Log.ToString());
    }

    private static string Rename(string text, string from, string to)
    {
        string oldLine = "m_Name: " + from;
        string newLine = "m_Name: " + to;
        int at = text.IndexOf(oldLine, StringComparison.Ordinal);
        if (at < 0) return text;
        return text.Substring(0, at) + newLine + text.Substring(at + oldLine.Length);
    }

    private static void Backup(string path)
    {
        string dest = Path.Combine(Directory.GetCurrentDirectory(), BackupFolder,
            Path.GetFileName(path) + ".pre_template.bak");
        if (File.Exists(dest) || !File.Exists(path)) return;
        File.Copy(path, dest);
    }

    private static string InMemory(Material m)
    {
        return "_EMISSION " + (m.IsKeywordEnabled("_EMISSION") ? "ON " : "OFF") +
               "  shaderKeywords [" + string.Join(",", m.shaderKeywords) + "]";
    }

    private static string FileBlock(string path)
    {
        if (!File.Exists(path)) return "<missing>";
        string[] lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            if (!lines[i].TrimStart().StartsWith("m_ValidKeywords", StringComparison.Ordinal)) continue;
            StringBuilder b = new StringBuilder(lines[i].Trim());
            for (int j = i + 1; j < lines.Length && lines[j].TrimStart().StartsWith("-", StringComparison.Ordinal); j++)
                b.Append(' ').Append(lines[j].Trim());
            return b.ToString();
        }
        return "<no keyword block>";
    }

    private static string Col(Color c)
    {
        return "(" + F3(c.r) + "," + F3(c.g) + "," + F3(c.b) + ")";
    }

    private static string F3(double v) { return v.ToString("F3", CultureInfo.InvariantCulture); }
    private static string F2(double v) { return v.ToString("F2", CultureInfo.InvariantCulture); }

    private static string Finish(string text)
    {
        File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), text);
        return text;
    }
}
