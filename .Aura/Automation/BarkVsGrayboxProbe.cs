using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 - diagnostic: what does Enemy_GrayboxBody.mat have that the generated EnemyLeaf01_* files
// do not, such that the graybox keeps _EMISSION through a refresh and the others lose it?
//
// Two measurements:
//   1. a structural diff of the two files - header fields, and the float / colour property lists;
//   2. an experiment on a copy of the graybox material: clear its globalIlluminationFlags, save,
//      force a reimport, and see whether the keyword survives. The generated files are the only
//      materials in this group with m_LightmapFlags: 0 (a fresh Material() default); the graybox
//      carries 1 (RealtimeEmissive).
//
// Temporary copies are deleted; nothing else is written.
public static class BarkVsGrayboxProbe
{
    private const string Graybox = "Assets/Game/Materials/Enemy_GrayboxBody.mat";
    private const string Bark = "Assets/Game/Materials/EnemyLeaf01/EnemyLeaf01_Bark.mat";
    private const string Temp = "Assets/Game/Materials/__FlagsProbe.mat";
    private const string StatusFile = ".Aura/Automation/BarkVsGrayboxProbe.txt";

    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Phase 7 - Bark vs GrayboxBody structural probe");
        sb.AppendLine();

        var graybox = Parse(Graybox);
        var bark = Parse(Bark);

        sb.AppendLine("--- header fields (graybox vs bark)");
        Diff(sb, graybox.Header, bark.Header);

        sb.AppendLine();
        sb.AppendLine("--- float properties (graybox vs bark)");
        Diff(sb, graybox.Floats, bark.Floats);

        sb.AppendLine();
        sb.AppendLine("--- colour properties (graybox vs bark)");
        Diff(sb, graybox.Colors, bark.Colors);

        sb.AppendLine();
        sb.AppendLine("--- lightmap flags on disk");
        sb.AppendLine("  graybox : " + graybox.Header.GetValueOrDefault("m_LightmapFlags", "?"));
        sb.AppendLine("  bark    : " + bark.Header.GetValueOrDefault("m_LightmapFlags", "?"));
        sb.AppendLine();

        // Experiment: take the working material, clear its GI flags, and reimport.
        AssetDatabase.DeleteAsset(Temp);
        if (!AssetDatabase.CopyAsset(Graybox, Temp)) { sb.AppendLine("copy failed"); return Finish(sb); }
        Material m = AssetDatabase.LoadAssetAtPath<Material>(Temp);
        if (m == null) { sb.AppendLine("copied material did not load"); return Finish(sb); }

        sb.AppendLine("control  : " + InMemory(m) + "  GI flags " + m.globalIlluminationFlags);
        AssetDatabase.ImportAsset(Temp, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        Material control = AssetDatabase.LoadAssetAtPath<Material>(Temp);
        sb.AppendLine("control after reimport : " + (control == null ? "<null>" : InMemory(control)));
        sb.AppendLine();

        m = AssetDatabase.LoadAssetAtPath<Material>(Temp);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        AssetDatabase.ImportAsset(Temp, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        Material cleared = AssetDatabase.LoadAssetAtPath<Material>(Temp);
        sb.AppendLine("flags = None after reimport : " + (cleared == null ? "<null>" : InMemory(cleared) +
                      "  GI flags " + cleared.globalIlluminationFlags));
        sb.AppendLine("file block : " + FileBlock(Temp));

        bool lost = cleared == null || !cleared.IsKeywordEnabled("_EMISSION");
        sb.AppendLine();
        sb.AppendLine("conclusion : " + (lost
            ? "CONFIRMED - m_LightmapFlags: 0 (globalIlluminationFlags None) is what makes the importer drop _EMISSION."
            : "NOT the cause - the graybox material kept _EMISSION even with flags cleared."));

        AssetDatabase.DeleteAsset(Temp);
        return Finish(sb);
    }

    private class Mat
    {
        public readonly Dictionary<string, string> Header = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Floats = new Dictionary<string, string>();
        public readonly Dictionary<string, string> Colors = new Dictionary<string, string>();
    }

    private static Mat Parse(string path)
    {
        var mat = new Mat();
        if (!File.Exists(path)) return mat;
        string[] lines = File.ReadAllLines(path);
        string section = null;

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            string t = raw.Trim();
            if (t.StartsWith("m_Floats", StringComparison.Ordinal)) { section = "float"; continue; }
            if (t.StartsWith("m_Colors", StringComparison.Ordinal)) { section = "color"; continue; }
            if (t.StartsWith("m_Ints", StringComparison.Ordinal)) { section = "int"; continue; }
            if (t.StartsWith("m_TexEnvs", StringComparison.Ordinal)) { section = "tex"; continue; }

            if (section == null)
            {
                int colon = t.IndexOf(':');
                if (colon > 0 && !t.StartsWith("-", StringComparison.Ordinal) && !t.StartsWith("---", StringComparison.Ordinal))
                    mat.Header[t.Substring(0, colon)] = t.Substring(colon + 1).Trim();
            }
            else if (section == "float" && t.StartsWith("- _", StringComparison.Ordinal))
            {
                int colon = t.IndexOf(':');
                if (colon > 0) mat.Floats[t.Substring(2, colon - 2)] = t.Substring(colon + 1).Trim();
            }
            else if (section == "color" && t.StartsWith("- _", StringComparison.Ordinal))
            {
                int colon = t.IndexOf(':');
                if (colon > 0) mat.Colors[t.Substring(2, colon - 2)] = t.Substring(colon + 1).Trim();
            }
        }
        return mat;
    }

    private static void Diff(StringBuilder sb, Dictionary<string, string> a, Dictionary<string, string> b)
    {
        var keys = new SortedSet<string>(a.Keys);
        foreach (string k in b.Keys) keys.Add(k);
        foreach (string key in keys)
        {
            bool inA = a.ContainsKey(key), inB = b.ContainsKey(key);
            string va = inA ? a[key] : "<absent>";
            string vb = inB ? b[key] : "<absent>";
            if (va == vb) continue;
            sb.AppendLine("  " + key + " : graybox=" + va + "   bark=" + vb);
        }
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
            var b = new StringBuilder(lines[i].Trim());
            for (int j = i + 1; j < lines.Length && lines[j].TrimStart().StartsWith("-", StringComparison.Ordinal); j++)
                b.Append(' ').Append(lines[j].Trim());
            return b.ToString();
        }
        return "<no keyword block>";
    }

    private static string Finish(StringBuilder sb)
    {
        string final = sb.ToString();
        File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), final);
        return final;
    }
}
