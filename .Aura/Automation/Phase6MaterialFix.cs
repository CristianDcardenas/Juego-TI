using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 6 repair: both portal energy materials serialized "m_ValidKeywords: []" on disk - no _EMISSION -
// even though Phase6SetupTools.CreateMaterial called Material.EnableKeyword("_EMISSION"). The approved
// Phase 4 emissive material (Enemy_GrayboxBody.mat) carries m_ValidKeywords: [_EMISSION] and
// m_LightmapFlags: 1, so the keyword does persist for that asset.
//
// This script decides empirically which mechanism actually reaches disk:
//   1. Material.EnableKeyword + MaterialGlobalIlluminationFlags.RealtimeEmissive + AssetDatabase.SaveAssets,
//      then a forced reimport so any material postprocessor runs and the asset is re-read from disk;
//   2. if (1) does not survive the round trip, a direct SerializedObject write to m_ValidKeywords, which is
//      the material's enabled LOCAL keyword set and is the same field the approved material serializes.
//
// Read-only with respect to every scene, prefab and protected asset: only the two portal materials change.
public static class Phase6MaterialFix
{
    private const string ReportPath = ".Aura/Automation/Phase6MaterialFix.txt";

    private static readonly string[] Paths =
    {
        "Assets/Game/Materials/Portal_Energy_Locked.mat",
        "Assets/Game/Materials/Portal_Energy_Unlocked.mat"
    };

    public static string Run()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Phase 6 portal material emission repair");
        sb.AppendLine("editor playing: " + EditorApplication.isPlaying + " | compiling: " + EditorApplication.isCompiling);
        sb.AppendLine();

        foreach (string path in Paths) Fix(path, sb);

        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, sb.ToString());
        return sb.ToString();
    }

    private static void Fix(string path, StringBuilder sb)
    {
        sb.AppendLine(Path.GetFileName(path));

        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null) { sb.AppendLine("  MISSING - cannot repair."); return; }

        Color emission = material.GetColor("_EmissionColor");
        Color baseColor = material.GetColor("_BaseColor");
        sb.AppendLine("  before: " + State(material));

        material.EnableKeyword("_EMISSION");
        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        material.SetColor("_EmissionColor", emission);
        material.SetColor("_BaseColor", baseColor);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        sb.AppendLine("  step 1 in memory: " + State(material));

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        Material reloaded = AssetDatabase.LoadAssetAtPath<Material>(path);
        sb.AppendLine("  step 1 after disk round trip: " + State(reloaded));
        if (reloaded != null && reloaded.IsKeywordEnabled("_EMISSION"))
        {
            sb.AppendLine("  RESULT: _EMISSION persists via EnableKeyword + SaveAssets + reimport.");
            sb.AppendLine();
            return;
        }

        var so = new SerializedObject(reloaded);
        SerializedProperty valid = so.FindProperty("m_ValidKeywords");
        sb.AppendLine("  m_ValidKeywords isArray=" + (valid != null && valid.isArray) +
                      " size=" + (valid != null && valid.isArray ? valid.arraySize.ToString() : "n/a"));
        if (valid != null && valid.isArray)
        {
            bool present = false;
            for (int i = 0; i < valid.arraySize; i++)
                if (valid.GetArrayElementAtIndex(i).stringValue == "_EMISSION") present = true;

            if (!present)
            {
                valid.InsertArrayElementAtIndex(valid.arraySize);
                valid.GetArrayElementAtIndex(valid.arraySize - 1).stringValue = "_EMISSION";
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(reloaded);
            AssetDatabase.SaveAssets();
        }

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        Material final = AssetDatabase.LoadAssetAtPath<Material>(path);
        sb.AppendLine("  step 2 after disk round trip: " + State(final));
        sb.AppendLine(final != null && final.IsKeywordEnabled("_EMISSION")
            ? "  RESULT: _EMISSION persists via a direct m_ValidKeywords write."
            : "  RESULT: FAILED - _EMISSION is still off on disk.");
        sb.AppendLine();
    }

    private static string State(Material m)
    {
        if (m == null) return "<null>";
        return "IsKeywordEnabled(_EMISSION)=" + m.IsKeywordEnabled("_EMISSION") +
               " shaderKeywords=[" + string.Join(", ", m.shaderKeywords) + "]" +
               " giFlags=" + (int)m.globalIlluminationFlags +
               " base=" + m.GetColor("_BaseColor").ToString("F3") +
               " emission=" + m.GetColor("_EmissionColor").ToString("F3") +
               " shader=" + (m.shader != null ? m.shader.name : "<null>");
    }
}
