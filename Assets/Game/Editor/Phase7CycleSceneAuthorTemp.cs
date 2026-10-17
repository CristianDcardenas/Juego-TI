using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using JuegoTI.Portal;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Phase 7 one-shot scene author: removes the Phase 2/2.1 time-ceiling era values from the two gameplay
// scenes and re-authors the full-day-cycle clock configuration. It changes ONLY the DayNightCycle cold-start
// alignment and the Level01 portal handoff target; lighting, geometry, gameplay wiring and materials are
// left exactly as they are. Re-runnable: it writes the same values every time.
public static class Phase7CycleSceneAuthor
{
    private const string Forest = "Assets/Scenes/Level01_CursedForest.unity";
    private const string Ruins = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string Report = ".Aura/Automation/Phase7CycleSceneAuthor.txt";

    public static string Execute()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Run in idle Edit Mode, not Play Mode.");
        if (EditorApplication.isCompiling) throw new InvalidOperationException("Wait for compilation to finish.");

        Scene active = SceneManager.GetActiveScene();
        if (active.isDirty) throw new InvalidOperationException("The open scene has unsaved changes: " + active.path);

        var sb = new StringBuilder();
        sb.AppendLine("Phase 7 full-day-cycle scene authoring");
        sb.AppendLine("======================================");

        Author(Forest, false, sb);
        Author(Ruins, true, sb);

        sb.AppendLine();
        sb.AppendLine("done");
        Directory.CreateDirectory(".Aura/Automation");
        File.WriteAllText(Report, sb.ToString());
        Debug.Log(sb.ToString());
        return sb.ToString();
    }

    private static void Author(string path, bool ruins, StringBuilder sb)
    {
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        sb.AppendLine();
        sb.AppendLine("[" + Path.GetFileNameWithoutExtension(path) + "]");

        DayNightCycle[] cycles = UnityEngine.Object.FindObjectsByType<DayNightCycle>(FindObjectsSortMode.None);
        if (cycles.Length != 1) throw new InvalidOperationException("Expected exactly one DayNightCycle in " + path + ", found " + cycles.Length + ".");
        DayNightCycle cycle = cycles[0];

        var cycleSo = new SerializedObject(cycle);
        Require(cycleSo, "minutesPerRealSecond");
        Require(cycleSo, "accelerationMultiplier");
        Require(cycleSo, "editorColdStartMinutes");

        // Cold start inside daylight (09:00 local) on a direct Editor entry for BOTH scenes.
        cycleSo.FindProperty("editorColdStartMinutes").doubleValue = 540d;
        cycleSo.ApplyModifiedPropertiesWithoutUndo();

        sb.AppendLine("  DayNightCycle (Sun)");
        sb.AppendLine("    minutesPerRealSecond  = " + cycle.MinutesPerRealSecond.ToString("R"));
        sb.AppendLine("    accelerationMultiplier= " + cycle.AccelerationMultiplier.ToString("R"));
        sb.AppendLine("    editorColdStartMinutes = 540 (09:00 local)");
        sb.AppendLine("    settings              = " + AssetDatabase.GetAssetPath(cycle.GetType()
            .GetField("settings", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .GetValue(cycle) as UnityEngine.Object));

        LevelPortal[] portals = UnityEngine.Object.FindObjectsByType<LevelPortal>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        sb.AppendLine("  LevelPortal count = " + portals.Length);
        foreach (LevelPortal portal in portals)
        {
            var portalSo = new SerializedObject(portal);
            Require(portalSo, "handoffLocalMinutes");
            Require(portalSo, "destinationScene");
            // Phase 7: Level02 is entered at the next local 09:00 (540), not at an 18:00 clock floor.
            portalSo.FindProperty("handoffLocalMinutes").doubleValue = 540d;
            portalSo.ApplyModifiedPropertiesWithoutUndo();
            sb.AppendLine("    " + portal.name + " -> '" + portal.DestinationScene + "' handoffLocalMinutes=" + portal.HandoffLocalMinutes.ToString("R"));
        }

        // Verify the asset references and the authored values survive a reserialize.
        EditorSceneManager.MarkSceneDirty(scene);
        Require(EditorSceneManager.SaveScene(scene, path), "Unable to save " + path);

        Scene reopened = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        DayNightCycle check = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>();
        var checkSo = new SerializedObject(check);
        double coldStart = checkSo.FindProperty("editorColdStartMinutes").doubleValue;
        if (Math.Abs(coldStart - 540d) > 1e-9d) throw new InvalidOperationException("Cold start not persisted in " + path);
        foreach (LevelPortal portal in UnityEngine.Object.FindObjectsByType<LevelPortal>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var so = new SerializedObject(portal);
            double handoff = so.FindProperty("handoffLocalMinutes").doubleValue;
            if (Math.Abs(handoff - 540d) > 1e-9d) throw new InvalidOperationException("Handoff not persisted in " + path + " (" + handoff + ")");
        }
        if (reopened.isDirty) throw new InvalidOperationException("Scene still dirty after save: " + path);
        sb.AppendLine("  verified + saved (" + (ruins ? "Level02" : "Level01") + ")");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Require(SerializedObject so, string property)
    {
        if (so.FindProperty(property) == null)
            throw new InvalidOperationException("Serialized field '" + property + "' is missing on " + so.targetObject.GetType().Name + ".");
    }
}
