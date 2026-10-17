using System.Globalization;
using System.Reflection;
using System.Text;
using JuegoTI.Game;
using JuegoTI.World;
using UnityEngine;

// Diagnoses why the scene-local DayNightCycle may not be advancing the clock between frames.
public static class FullCycleDiag
{
    public static string Execute()
    {
        var inv = CultureInfo.InvariantCulture;
        DayNightCycle cycle = Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        var sb = new StringBuilder();
        sb.AppendLine("cycleFound       = " + (cycle != null));
        if (cycle == null) return sb.ToString();

        sb.AppendLine("enabled          = " + cycle.enabled);
        sb.AppendLine("activeInHierarchy= " + cycle.gameObject.activeInHierarchy);
        sb.AppendLine("isActiveAndEnabled= " + cycle.isActiveAndEnabled);
        sb.AppendLine("scene            = " + cycle.gameObject.scene.name);
        sb.AppendLine("activeScene      = " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);

        var t = typeof(DayNightCycle);
        foreach (string f in new[] { "suspended", "externalInput", "externalHeld", "requireRelease", "hasFocus",
                                     "initialized", "wasAccelerating", "editorColdStartMinutes" })
        {
            FieldInfo fi = t.GetField(f, BindingFlags.Instance | BindingFlags.NonPublic);
            sb.AppendLine((f + " ").PadRight(18) + "= " + (fi != null ? fi.GetValue(cycle) : "(missing)"));
        }

        sb.AppendLine("isAccelerating   = " + cycle.IsAccelerating);
        sb.AppendLine("timeScale        = " + Time.timeScale.ToString("F3", inv));
        sb.AppendLine("unscaledDelta    = " + Time.unscaledDeltaTime.ToString("F6", inv));
        sb.AppendLine("editorPaused     = " + UnityEditor.EditorApplication.isPaused);
        sb.AppendLine("editorPlaying    = " + UnityEditor.EditorApplication.isPlaying);
        sb.AppendLine("sessionTime      = " + GameSession.GetOrCreate().CurrentTime.ToString("F4", inv));
        return sb.ToString();
    }
}
