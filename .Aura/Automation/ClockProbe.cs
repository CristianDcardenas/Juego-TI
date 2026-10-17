using System;
using System.Reflection;
using System.Text;
using UnityEngine;

// Diagnostic: prove exactly why the clock advance did not take effect, and confirm which
// DayNightCycle members the rig can legally call.
public static class ClockProbe
{
    public static string Run()
    {
        var sb = new StringBuilder();

        MonoBehaviour session = null;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "GameSession") { session = mb; break; }

        if (session == null) return "no GameSession found";
        Type st = session.GetType();
        sb.AppendLine("session type: " + st.FullName);

        var curP = st.GetProperty("CurrentTime");
        sb.AppendLine("before      : " + curP.GetValue(session));

        var m = st.GetMethod("AdvanceToAtLeast");
        sb.AppendLine("method found: " + (m != null));
        if (m != null)
        {
            sb.AppendLine("  public=" + m.IsPublic + " static=" + m.IsStatic + " params="
                          + string.Join(",", Array.ConvertAll(m.GetParameters(), p => p.ParameterType.Name)));
            try
            {
                object r = m.Invoke(session, new object[] { 1050d });
                sb.AppendLine("  invoke -> " + r);
            }
            catch (Exception e)
            {
                sb.AppendLine("  THREW " + e.GetType().Name + ": " + e.Message
                              + (e.InnerException != null ? " / inner " + e.InnerException.GetType().Name
                                 + ": " + e.InnerException.Message : ""));
            }
        }
        sb.AppendLine("after       : " + curP.GetValue(session));

        MonoBehaviour cycle = null;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "DayNightCycle") { cycle = mb; break; }

        if (cycle == null) { sb.AppendLine("no DayNightCycle"); return sb.ToString(); }
        Type ct = cycle.GetType();
        sb.AppendLine();
        sb.AppendLine("cycle type  : " + ct.FullName);
        foreach (MethodInfo mi in ct.GetMethods(BindingFlags.Instance | BindingFlags.Public
                                                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            sb.AppendLine("  " + (mi.IsPublic ? "public " : "nonpub ") + mi.ReturnType.Name + " " + mi.Name);
        foreach (PropertyInfo pi in ct.GetProperties(BindingFlags.Instance | BindingFlags.Public
                                                     | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            sb.AppendLine("  prop " + pi.PropertyType.Name + " " + pi.Name);
        return sb.ToString();
    }
}
