using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 - diagnostic: Enemy_GrayboxBody.mat keeps _EMISSION across a reimport, the four generated
// EnemyLeaf01_* materials lose it. The one structural difference found so far is that the graybox
// material carries URP's embedded AssetVersion sub-asset (MonoBehaviour, script guid
// d0353a89b1f911e48b9e16bdc9f2e058, version 10) and the generated ones do not - so URP's material
// postprocessor treats them as never-upgraded and rewrites them on every import.
//
// This copies the working material, gives it the bark values, and checks whether _EMISSION survives
// a forced reimport. Nothing outside the temporary probe asset is touched, and it is deleted again.
public static class MarkerHypothesisProbe
{
    private const string Graybox = "Assets/Game/Materials/Enemy_GrayboxBody.mat";
    private const string Temp = "Assets/Game/Materials/__MarkerProbe.mat";
    private const string StatusFile = ".Aura/Automation/MarkerHypothesisProbe.txt";

    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Phase 7 - URP AssetVersion marker hypothesis");
        sb.AppendLine();

        AssetDatabase.DeleteAsset(Temp);
        if (!AssetDatabase.CopyAsset(Graybox, Temp))
        {
            sb.AppendLine("copy failed from " + Graybox + " to " + Temp);
            return Finish(sb);
        }
        sb.AppendLine("copied      : " + Graybox + " -> " + Temp);
        sb.AppendLine("marker      : " + (HasMarker(Temp) ? "present in the copied file" : "ABSENT in the copied file"));

        Material m = AssetDatabase.LoadAssetAtPath<Material>(Temp);
        if (m == null) { sb.AppendLine("the copied material did not load."); return Finish(sb); }

        m.SetColor("_BaseColor", new Color(0.152f, 0.098f, 0.064f, 1f));
        m.SetColor("_EmissionColor", new Color(0.0346f, 0.0503f, 0.0881f, 1f));
        m.SetFloat("_Smoothness", 0.14f);
        m.SetFloat("_Metallic", 0f);
        m.EnableKeyword("_EMISSION");
        EditorUtility.SetDirty(m);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        sb.AppendLine("after save  : " + InMemory(m) + "   base " + Col(m.GetColor("_BaseColor")) +
                      "  emission " + Col(m.GetColor("_EmissionColor")));
        sb.AppendLine("file block  : " + FileBlock(Temp));

        AssetDatabase.ImportAsset(Temp, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
        Material reloaded = AssetDatabase.LoadAssetAtPath<Material>(Temp);
        sb.AppendLine("after import: " + (reloaded == null ? "<null>" : InMemory(reloaded) +
                      "   base " + Col(reloaded.GetColor("_BaseColor")) +
                      "  emission " + Col(reloaded.GetColor("_EmissionColor")) +
                      "  smoothness " + reloaded.GetFloat("_Smoothness").ToString("F2", System.Globalization.CultureInfo.InvariantCulture)));
        sb.AppendLine("file block  : " + FileBlock(Temp));
        sb.AppendLine();

        bool survived = reloaded != null && reloaded.IsKeywordEnabled("_EMISSION");
        sb.AppendLine("conclusion  : " + (survived
            ? "CONFIRMED - a material copied from one that carries the AssetVersion marker keeps _EMISSION through a reimport."
            : "NOT the cause - the copied material lost _EMISSION too."));

        AssetDatabase.DeleteAsset(Temp);
        return Finish(sb);
    }

    private static bool HasMarker(string path)
    {
        if (!File.Exists(path)) return false;
        return File.ReadAllText(path).Contains("d0353a89b1f911e48b9e16bdc9f2e058");
    }

    private static string FileBlock(string path)
    {
        if (!File.Exists(path)) return "<missing>";
        string[] lines = File.ReadAllLines(path);
        var b = new StringBuilder();
        for (int i = 0; i < lines.Length; i++)
        {
            string t = lines[i].Trim();
            if (t.StartsWith("m_ValidKeywords", StringComparison.Ordinal))
            {
                b.Append(t);
                for (int j = i + 1; j < lines.Length && lines[j].TrimStart().StartsWith("-", StringComparison.Ordinal); j++)
                    b.Append(' ').Append(lines[j].Trim());
                return b.ToString();
            }
        }
        return "<no keyword block>";
    }

    private static string InMemory(Material m)
    {
        return "_EMISSION " + (m.IsKeywordEnabled("_EMISSION") ? "ON " : "OFF") +
               "  shaderKeywords [" + string.Join(",", m.shaderKeywords) + "]";
    }

    private static string Col(Color c)
    {
        return "(" + c.r.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "," +
               c.g.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "," +
               c.b.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + ")";
    }

    private static string Finish(StringBuilder sb)
    {
        string final = sb.ToString();
        File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), final);
        return final;
    }
}
