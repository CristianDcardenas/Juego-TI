using System.Globalization;
using System.Reflection;
using System.Text;
using JuegoTI.Game;
using JuegoTI.World;
using UnityEngine;

// Resumes the scene-local clock and reports the latches around it, so a frozen clock can be attributed
// to suspension versus an Update that never runs.
public static class FullCycleResume
{
    public static string Execute()
    {
        var inv = CultureInfo.InvariantCulture;
        DayNightCycle cycle = Object.FindFirstObjectByType<DayNightCycle>(FindObjectsInactive.Include);
        if (cycle == null) return "no DayNightCycle";
        var t = typeof(DayNightCycle);
        var sb = new StringBuilder();
        sb.AppendLine("before.suspended = " + t.GetField("suspended", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cycle));
        sb.AppendLine("before.clock     = " + GameSession.GetOrCreate().CurrentTime.ToString("F4", inv));
        sb.AppendLine("before.unscaled  = " + Time.unscaledTimeAsDouble.ToString("F4", inv));
        cycle.SetClockSuspended(false);
        sb.AppendLine("after.suspended  = " + t.GetField("suspended", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cycle));
        sb.AppendLine("after.requireRel = " + t.GetField("requireRelease", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(cycle));
        return sb.ToString();
    }
}
