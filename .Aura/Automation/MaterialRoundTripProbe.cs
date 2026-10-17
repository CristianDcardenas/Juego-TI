using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 - diagnostic: is the dropped _EMISSION a serialization-version mismatch, or does every
// emissive material in this project lose its keyword on load?
//
// Compares the on-disk header of the four generated enemy materials with a material this project
// already ships (Enemy_GrayboxBody) and with one Unity itself creates and writes through the API.
// The fresh material is deleted again at the end, so nothing is left behind.
public static class MaterialRoundTripProbe
{
    private const string Bark = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat";
    private const string Graybox = "Assets/Game/Materials/Enemy_GrayboxBody.mat";
    private const string GrayboxAccent = "Assets/Game/Materials/Enemy_GrayboxAccent.mat";
    private const string TempAsset = "Assets/Game/Materials/__EmissionProbeTemp.mat";
    private const string StatusFile = ".Aura/Automation/MaterialRoundTripProbe.txt";

    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Phase 7 - material round-trip probe");
        sb.AppendLine();

        Header(sb, Bark);
        Header(sb, Graybox);
        Header(sb, GrayboxAccent);
        sb.AppendLine();

        sb.AppendLine("graybox load : " + State(Graybox));
        sb.AppendLine("graybox accent load : " + State(GrayboxAccent));
        sb.AppendLine();

        // A material Unity writes itself, through the same API a script would use.
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) { sb.AppendLine("shader Universal Render Pipeline/Lit not found."); }
        else
        {
            sb.AppendLine("lit shader   : " + lit.name + "  asset path " + AssetDatabase.GetAssetPath(lit));
            AssetDatabase.DeleteAsset(TempAsset);

            Material temp = new Material(lit);
            temp.name = "__EmissionProbeTemp";
            temp.SetColor("_BaseColor", new Color(0.152f, 0.098f, 0.064f, 1f));
            temp.SetColor("_EmissionColor", new Color(0.0346f, 0.0503f, 0.0881f, 1f));
            temp.EnableKeyword("_EMISSION");
            sb.AppendLine("temp in memory: " + InMemory(temp));
            AssetDatabase.CreateAsset(temp, TempAsset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            sb.AppendLine("temp file    : " + FileBlock(TempAsset));

            AssetDatabase.ImportAsset(TempAsset, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Material reloaded = AssetDatabase.LoadAssetAtPath<Material>(TempAsset);
            sb.AppendLine("temp reloaded: " + (reloaded == null ? "<null>" : InMemory(reloaded)));

            // And a second load with no keyword set at all, to see what the writer emits by default.
            AssetDatabase.DeleteAsset(TempAsset);
        }

        string final = sb.ToString();
        File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), final);
        return final;
    }

    private static void Header(StringBuilder sb, string path)
    {
        if (!File.Exists(path)) { sb.AppendLine(Path.GetFileName(path) + " : missing"); return; }
        string[] lines = File.ReadAllLines(path);
        string version = "?", keywords = "?", shader = "?";
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (t.StartsWith("serializedVersion", StringComparison.Ordinal) && version == "?") version = t;
            else if (t.StartsWith("m_Shader:", StringComparison.Ordinal) && shader == "?") shader = t;
            else if (t.StartsWith("m_ValidKeywords", StringComparison.Ordinal))
            {
                keywords = t;
                for (int j = i + 1; j < lines.Length && lines[j].TrimStart().StartsWith("-", StringComparison.Ordinal); j++)
                    keywords += " " + lines[j].Trim();
            }
            else if (t.StartsWith("m_ShaderKeywords", StringComparison.Ordinal)) keywords += "  [legacy] " + t;
        }
        sb.AppendLine(Path.GetFileName(path) + " : " + version + "  " + keywords);
        sb.AppendLine("    " + shader);
    }

    private static string State(string path)
    {
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        return m == null ? "<missing>" : InMemory(m);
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
        var b = new StringBuilder();
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (t.StartsWith("serializedVersion", StringComparison.Ordinal) && b.Length == 0) b.Append(t).Append("  ");
            if (t.StartsWith("m_ValidKeywords", StringComparison.Ordinal))
            {
                b.Append(t);
                for (int j = i + 1; j < lines.Length && lines[j].TrimStart().StartsWith("-", StringComparison.Ordinal); j++)
                    b.Append(' ').Append(lines[j].Trim());
            }
        }
        return b.Length == 0 ? "<no keyword block>" : b.ToString();
    }
}
