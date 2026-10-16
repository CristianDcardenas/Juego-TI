using System.Text;
using UnityEditor;
using UnityEngine;

// Minimal, inspector-equivalent material fix: enable the URP/Lit _EMISSION keyword and the emissive
// GI flag that BaseShaderGUI.SetMaterialKeywords (line 950/957) derives it from.
// Only the keyword + GI flag change; no colour, texture, float or other keyword is touched.
public static class Phase4MaterialFix
{
    private const string Path = "Assets/Game/Materials/Enemy_GrayboxBody.mat";

    public static string Apply()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Path);
        if (mat == null) return "ERROR: material not found at " + Path;

        var sb = new StringBuilder();
        sb.AppendLine("path: " + Path);
        sb.AppendLine("shader: " + mat.shader.name);
        sb.AppendLine("BEFORE m_ValidKeywords-equivalent: [" + Keywords(mat) + "]");
        sb.AppendLine("BEFORE IsKeywordEnabled(_EMISSION): " + mat.IsKeywordEnabled("_EMISSION"));
        sb.AppendLine("BEFORE globalIlluminationFlags: " + mat.globalIlluminationFlags + " = " + (int)mat.globalIlluminationFlags);
        sb.AppendLine("BEFORE _EmissionColor: " + Colour(mat, "_EmissionColor"));
        sb.AppendLine("BEFORE _BaseColor: " + Colour(mat, "_BaseColor"));
        sb.AppendLine("BEFORE _Color: " + Colour(mat, "_Color"));

        // Exactly what the URP Lit inspector does when the Emission toggle is ticked.
        mat.EnableKeyword("_EMISSION");
        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        sb.AppendLine("AFTER m_ValidKeywords-equivalent: [" + Keywords(mat) + "]");
        sb.AppendLine("AFTER IsKeywordEnabled(_EMISSION): " + mat.IsKeywordEnabled("_EMISSION"));
        sb.AppendLine("AFTER globalIlluminationFlags: " + mat.globalIlluminationFlags + " = " + (int)mat.globalIlluminationFlags);
        sb.AppendLine("AFTER AnyEmissive bit set: " + ((mat.globalIlluminationFlags & MaterialGlobalIlluminationFlags.AnyEmissive) != 0));
        sb.AppendLine("AFTER _EmissionColor: " + Colour(mat, "_EmissionColor"));
        sb.AppendLine("AFTER _BaseColor: " + Colour(mat, "_BaseColor"));
        sb.AppendLine("AFTER _Color: " + Colour(mat, "_Color"));
        return sb.ToString();
    }

    // Re-reads the saved asset so the reported state is the serialized state, not the in-memory object.
    public static string Inspect()
    {
        AssetDatabase.Refresh();
        var mat = AssetDatabase.LoadAssetAtPath<Material>(Path);
        if (mat == null) return "ERROR: material not found at " + Path;

        var sb = new StringBuilder();
        sb.AppendLine("reloaded from disk: " + Path);
        sb.AppendLine("shader: " + mat.shader.name);
        sb.AppendLine("keywords: [" + Keywords(mat) + "]");
        sb.AppendLine("IsKeywordEnabled(_EMISSION): " + mat.IsKeywordEnabled("_EMISSION"));
        sb.AppendLine("globalIlluminationFlags: " + mat.globalIlluminationFlags + " = " + (int)mat.globalIlluminationFlags);
        sb.AppendLine("_EmissionColor: " + Colour(mat, "_EmissionColor"));
        sb.AppendLine("_BaseColor: " + Colour(mat, "_BaseColor"));
        sb.AppendLine("_Color: " + Colour(mat, "_Color"));
        sb.AppendLine("renderQueue: " + mat.renderQueue);
        sb.AppendLine("passCount: " + mat.passCount);
        return sb.ToString();
    }

    private static string Keywords(Material mat)
    {
        var names = new StringBuilder();
        var kws = mat.enabledKeywords;
        for (int i = 0; i < kws.Length; i++)
        {
            if (i > 0) names.Append(", ");
            names.Append(kws[i].name);
        }
        return names.ToString();
    }

    private static string Colour(Material mat, string property)
    {
        if (!mat.HasProperty(property)) return "<absent>";
        Color c = mat.GetColor(property);
        return "(" + c.r.ToString("F4") + ", " + c.g.ToString("F4") + ", " + c.b.ToString("F4") + ", " + c.a.ToString("F4") + ")";
    }
}
