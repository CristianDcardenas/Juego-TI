using System.IO;
using System.Linq;
using System.Text;
using JuegoTI.Portal;
using UnityEditor;
using UnityEngine;

// Throwaway Phase 6 diagnostic: compares the portal energy materials against the approved Phase 4 emissive
// body material, and reports how much of the portal install actually reached disk.
public static class Phase6MaterialProbe
{
    public static string Run()
    {
        var sb = new StringBuilder();

        foreach (string path in new[]
                 {
                     "Assets/Game/Materials/Portal_Energy_Locked.mat",
                     "Assets/Game/Materials/Portal_Energy_Unlocked.mat",
                     "Assets/Game/Materials/Enemy_GrayboxBody.mat",
                     "Assets/Game/Materials/Enemy_GrayboxAccent.mat",
                     "Assets/Game/Materials/Graybox_CorruptionCyan.mat"
                 })
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { sb.AppendLine(path + " -> MISSING"); continue; }
            sb.AppendLine(Path.GetFileName(path));
            sb.AppendLine("  shader: " + (m.shader != null ? m.shader.name : "<null>"));
            sb.AppendLine("  IsKeywordEnabled(_EMISSION): " + m.IsKeywordEnabled("_EMISSION"));
            sb.AppendLine("  shaderKeywords: [" + string.Join(", ", m.shaderKeywords) + "]");
            sb.AppendLine("  globalIlluminationFlags: " + m.globalIlluminationFlags + " (" + (int)m.globalIlluminationFlags + ")");
            sb.AppendLine("  HasProperty(_EmissionColor): " + m.HasProperty("_EmissionColor"));
            sb.AppendLine("  _EmissionColor: " + (m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor").ToString("F3") : "n/a"));
            sb.AppendLine("  _BaseColor: " + (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString("F3") : "n/a"));
            sb.AppendLine("  asset sub-objects: " + string.Join(", ",
                AssetDatabase.LoadAllAssetsAtPath(path).Select(a => a.GetType().Name)));
        }

        sb.AppendLine();
        sb.AppendLine("--- install artefacts ---");
        foreach (string f in new[]
                 {
                     ".Aura/Automation/Phase6SetupLog.txt",
                     ".Aura/Automation/Phase6AssetAudit.txt",
                     ".Aura/Automation/Phase6Geometry_Level01_CursedForest.txt",
                     ".Aura/Automation/Phase6Geometry_Level02_CorruptedRuins.txt"
                 })
            sb.AppendLine("  " + f + " -> " + File.Exists(f));

        sb.AppendLine();
        sb.AppendLine("--- active scene (Level01) portal ---");
        LevelPortal portal = Object.FindAnyObjectByType<LevelPortal>(FindObjectsInactive.Include);
        if (portal == null) { sb.AppendLine("  no LevelPortal in the open scene"); return sb.ToString(); }
        sb.AppendLine("  path: " + portal.transform.parent.name + "/" + portal.name);
        sb.AppendLine("  isUnlocked: " + portal.IsUnlocked + " | consumed: " + portal.HasConsumedEntry);
        sb.AppendLine("  destination: " + portal.DestinationScene + " | handoffLocalMinutes: " + portal.HandoffLocalMinutes);
        sb.AppendLine("  waves wired: " + (portal.Waves != null) + " | trigger: " + (portal.EntryTrigger != null) +
                      " (enabled=" + (portal.EntryTrigger != null && portal.EntryTrigger.enabled) + ")");
        sb.AppendLine("  lockedVisual: " + (portal.LockedVisual != null ? portal.LockedVisual.name + " active=" + portal.LockedVisual.activeSelf : "NULL"));
        sb.AppendLine("  unlockedVisual: " + (portal.UnlockedVisual != null ? portal.UnlockedVisual.name + " active=" + portal.UnlockedVisual.activeSelf : "NULL"));
        sb.AppendLine("  children: " + string.Join(", ",
            portal.GetComponentsInChildren<Transform>(true).Where(t => t != portal.transform).Select(t => t.name)));

        return sb.ToString();
    }
}
