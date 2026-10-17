using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Clears every stale Phase-validation arming flag from the editor's SessionState, so a Play Mode entry is
// driven only by the game. Several archived validation tools suspend the day/night clock from a
// [RuntimeInitializeOnLoadMethod] hook whenever their SessionState flag is set, and those flags survive
// domain reloads for the life of the editor process.
public static class Phase7ClearValidationArming
{
    private static readonly string[] Prefixes =
    {
        "JuegoTI.Phase1.", "JuegoTI.Phase2.Validation", "JuegoTI.Phase3.Validation",
        "JuegoTI.Phase4.Validation", "JuegoTI.Phase4.NightTarget", "JuegoTI.Phase5.Validation",
        "JuegoTI.Phase6.Validation", "JuegoTI.Phase7."
    };

    private static readonly string[] Suffixes =
    {
        "", ".Armed", ".Result", ".BootMinutes", ".SampleHash", ".SampleMetaHash", ".RuntimeResult",
        ".GameViewIndex", ".Stage", ".Progress"
    };

    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("clearing stale validation SessionState flags");
        sb.AppendLine("isPlaying        = " + EditorApplication.isPlaying);
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play Mode first.");

        int cleared = 0;
        var seen = new HashSet<string>();
        foreach (string prefix in Prefixes)
        {
            foreach (string suffix in Suffixes)
            {
                string key = prefix + suffix;
                if (!seen.Add(key)) continue;
                string asString = SessionState.GetString(key, string.Empty);
                string armSuffix = suffix == "" ? "" : suffix;
                if (!string.IsNullOrEmpty(asString))
                {
                    sb.AppendLine("  was string  " + key + " = " + Clip(asString));
                    cleared++;
                }
                SessionState.EraseString(key);
                SessionState.EraseBool(key);
                SessionState.EraseInt(key);
            }
        }

        // Read back: nothing may remain armed.
        var remaining = new StringBuilder();
        foreach (string prefix in Prefixes)
        {
            foreach (string suffix in new[] { ".Armed", "", ".Result", ".BootMinutes" })
            {
                string key = prefix + suffix;
                if (!string.IsNullOrEmpty(SessionState.GetString(key, string.Empty)) || SessionState.GetBool(key, false))
                    remaining.Append(" " + key);
            }
        }

        sb.AppendLine("clearedCount     = " + cleared);
        sb.AppendLine("remainingArmed   = " + (remaining.Length == 0 ? "(none)" : remaining.ToString()));
        sb.AppendLine("phase4NightArmed = " + SessionState.GetBool("JuegoTI.Phase4.NightTarget.Armed", false));
        return sb.ToString();
    }

    private static string Clip(string value)
    {
        string flat = value.Replace("\r", " ").Replace("\n", " / ");
        return flat.Length <= 160 ? flat : flat.Substring(0, 160) + "...";
    }
}
