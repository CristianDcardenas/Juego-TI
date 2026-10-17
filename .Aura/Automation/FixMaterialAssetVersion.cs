using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 - fix: give the four generated enemy materials the URP AssetVersion marker.
//
// Evidence chain that led here:
//   * the night gate measured body mean 0.039 against a background band of 0.155 (fail, -0.116);
//   * its emission control came back byte-identical, so the control could not prove the mask was
//     measuring the creature;
//   * BarkEmissionProbe then showed the emission PATH works (forcing _EmissionColor to magenta lifted
//     the masked body mean by 0.261), but the Assets' _EMISSION keyword reads OFF in memory while the
//     file on disk lists it;
//   * KeywordPersistenceProbe showed a write does persist, and a forced reimport drops it again;
//   * MaterialRoundTripProbe showed Enemy_GrayboxBody.mat keeps _EMISSION, and that Unity writes
//     m_ValidKeywords: [] for any material that lacks URP's embedded AssetVersion sub-asset;
//   * MarkerHypothesisProbe confirmed a material carrying that marker survives save + forced reimport
//     with _EMISSION intact.
//
// So each EnemyLeaf01_* file gets the same AssetVersion document URP writes into its own materials.
// The .mat files keep their GUIDs and their .meta files are untouched, so the prefab's renderer
// references do not move and no gameplay-visible identifier changes.
//
// Backups of the four original files are written to .Aura/Automation/Backup/ before anything is
// modified. The marker is inserted only when it is missing, so the script is idempotent.
public static class FixMaterialAssetVersion
{
    private const string MarkerGuid = "d0353a89b1f911e48b9e16bdc9f2e058";
    private const string StatusFile = ".Aura/Automation/FixMaterialAssetVersion.txt";
    private const string BackupFolder = ".Aura/Automation/Backup";

    // Bark, Corruption and Eyes are the emissive ones; Moss ships emission black and stays off.
    private static readonly string[] Emissive =
    {
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat"
    };

    private static readonly string[] All =
    {
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat",
        "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat"
    };

    private static readonly StringBuilder log = new StringBuilder();

    public static string Execute()
    {
        log.AppendLine("Phase 7 - URP AssetVersion marker fix");
        log.AppendLine();

        Directory.CreateDirectory(Path.Combine(Directory.GetCurrentDirectory(), BackupFolder));

        foreach (string path in All)
        {
            log.AppendLine("--- " + Path.GetFileName(path));
            if (!File.Exists(path)) { log.AppendLine("  missing"); continue; }

            Backup(path);

            bool hadMarker = File.ReadAllText(path).Contains(MarkerGuid);
            log.AppendLine("  marker before : " + (hadMarker ? "present" : "absent"));
            if (hadMarker) log.AppendLine("  keyword now   : " + InMemory(AssetDatabase.LoadAssetAtPath<Material>(path)));

            if (!hadMarker)
            {
                string original = File.ReadAllText(path);
                string patched = Insert(original, MarkerId(path));
                if (patched == null) { log.AppendLine("  PATCH FAILED - no Material document header found."); continue; }
                File.WriteAllText(path, patched);
                log.AppendLine("  marker after  : " + (File.ReadAllText(path).Contains(MarkerGuid) ? "present" : "ABSENT"));
            }

            // Reimport with the marker in place, so URP's postprocessor leaves the keyword block alone.
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);

            bool emissive = Array.IndexOf(Emissive, path) >= 0;
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { log.AppendLine("  load failed"); continue; }

            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                EditorUtility.SetDirty(m);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
            }

            log.AppendLine("  keyword final : " + (m == null ? "<null>" : InMemory(m)));
            log.AppendLine("  marker on disk: " + (File.ReadAllText(path).Contains(MarkerGuid) ? "present" : "ABSENT"));
            log.AppendLine("  file block    : " + FileBlock(path));
            log.AppendLine();
        }

        // A last forced reimport of everything, then a re-read: this is the state the next session sees.
        AssetDatabase.Refresh();
        log.AppendLine("after a full refresh:");
        foreach (string path in All)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            log.AppendLine("  " + Path.GetFileName(path) + " : " + (m == null ? "<null>" : InMemory(m)));
        }

        string final = log.ToString();
        File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), final);
        return final;
    }

    private static void Backup(string path)
    {
        string dest = Path.Combine(Directory.GetCurrentDirectory(), BackupFolder,
            Path.GetFileName(path) + ".pre_marker.bak");
        if (File.Exists(dest)) return;
        File.Copy(path, dest);
    }

    // One deterministic id per file, so the four assets never share a sub-asset id by accident.
    private static long MarkerId(string path)
    {
        return -7000000000000000L - Math.Abs(path.GetHashCode() % 1000000);
    }

    private static string Insert(string text, long id)
    {
        const string header = "--- !u!21 &2100000";
        int at = text.IndexOf(header, StringComparison.Ordinal);
        if (at < 0) return null;

        var block = new StringBuilder();
        block.Append("--- !u!114 &").Append(id.ToString(CultureInfo.InvariantCulture)).Append('\n');
        block.Append("MonoBehaviour:\n");
        block.Append("  m_ObjectHideFlags: 11\n");
        block.Append("  m_CorrespondingSourceObject: {fileID: 0}\n");
        block.Append("  m_PrefabInstance: {fileID: 0}\n");
        block.Append("  m_PrefabAsset: {fileID: 0}\n");
        block.Append("  m_GameObject: {fileID: 0}\n");
        block.Append("  m_Enabled: 1\n");
        block.Append("  m_EditorHideFlags: 0\n");
        block.Append("  m_Script: {fileID: 11500000, guid: ").Append(MarkerGuid).Append(", type: 3}\n");
        block.Append("  m_Name: \n");
        block.Append("  m_EditorClassIdentifier: Unity.RenderPipelines.Universal.Editor::UnityEditor.Rendering.Universal.AssetVersion\n");
        block.Append("  version: 10\n");

        return text.Substring(0, at) + block + text.Substring(at);
    }

    private static string InMemory(Material m)
    {
        if (m == null) return "<null>";
        return "_EMISSION " + (m.IsKeywordEnabled("_EMISSION") ? "ON " : "OFF") +
               "  shaderKeywords [" + string.Join(",", m.shaderKeywords) + "]" +
               "  emission (" + m.GetColor("_EmissionColor").r.ToString("F3", CultureInfo.InvariantCulture) + "," +
               m.GetColor("_EmissionColor").g.ToString("F3", CultureInfo.InvariantCulture) + "," +
               m.GetColor("_EmissionColor").b.ToString("F3", CultureInfo.InvariantCulture) + ")";
    }

    private static string FileBlock(string path)
    {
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
}
