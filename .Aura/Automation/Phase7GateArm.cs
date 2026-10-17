using System;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 driver: arms the AUTHORITATIVE Level02 night-silhouette gate run and reports its progress.
//
// Phase4NightTargetTools.Arm() must be called in Edit Mode. It then enters Play Mode by itself, loads
// Level02, freezes the clock at exactly 21:00 Night, walks the enemy to the targeted sample pose and
// runs the SAME Phase4ValidationTools.NightSilhouette coroutine and the same NightSilhouetteSampler
// that full Phase 4 acceptance used. No threshold, sampler or measurement method is touched here.
//
// ArmFullHD() additionally selects the fixed 1920x1080 Game View preset (index 3), which is the
// condition every archived Phase 4 baseline was captured in. NightSilhouette measures an 8 px margin
// and a 20 px band around the enemy mask, so backgroundMean depends on the frame size: a run at a
// different Game View size is a different measurement and cannot be compared with those baselines.
public static class Phase7GateArm
{
    const string ViewIndexKey = "JuegoTI.Phase7.GameViewIndex";
    const int FullHDIndex = 3;

    static Type ViewType { get { return typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"); } }

    static int SelectedIndex()
    {
        EditorWindow view = EditorWindow.GetWindow(ViewType);
        return (int)ViewType.GetProperty("selectedSizeIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view);
    }

    static void SelectIndex(int index)
    {
        EditorWindow view = EditorWindow.GetWindow(ViewType);
        ViewType.GetProperty("selectedSizeIndex", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).SetValue(view, index);
        view.Focus();
        view.Repaint();
    }

    // Lists the fixed Game View presets so the index actually chosen can be confirmed, not assumed.
    public static string ListSizes()
    {
        Assembly assembly = typeof(EditorWindow).Assembly;
        Type sizesType = assembly.GetType("UnityEditor.GameViewSizes");
        object sizes = sizesType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
        MethodInfo getGroup = sizesType.GetMethod("GetGroup");
        object group = getGroup.Invoke(sizes, new[] { Enum.ToObject(getGroup.GetParameters()[0].ParameterType, 0) });
        Type groupType = group.GetType();
        int count = (int)groupType.GetMethod("GetTotalCount").Invoke(group, null);
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            object size = groupType.GetMethod("GetGameViewSize").Invoke(group, new object[] { i });
            sb.AppendLine(i + " " + size.GetType().GetProperty("width").GetValue(size) + "x" + size.GetType().GetProperty("height").GetValue(size));
        }
        sb.AppendLine("selectedSizeIndex = " + SelectedIndex());
        return sb.ToString();
    }

    public static string Arm()
    {
        SessionState.SetInt(ViewIndexKey, SelectedIndex());
        return Phase4NightTargetTools.Arm();
    }

    public static string ArmFullHD()
    {
        SessionState.SetInt(ViewIndexKey, SelectedIndex());
        SelectIndex(FullHDIndex);
        return "Game View preset index " + FullHDIndex + " selected (was " + SessionState.GetInt(ViewIndexKey, -1) + "); "
            + Phase4NightTargetTools.Arm();
    }

    public static string RestoreView()
    {
        int was = SessionState.GetInt(ViewIndexKey, -1);
        if (was < 0) return "no original Game View index recorded";
        SelectIndex(was);
        return "Game View restored to preset index " + was;
    }

    public static string Result() { return Phase4NightTargetTools.Result(); }
    public static string Stop() { Phase4NightTargetTools.Stop(); return "gate run stopped"; }
}
