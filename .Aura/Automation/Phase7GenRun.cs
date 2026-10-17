using UnityEditor;
using UnityEngine;

// Phase 7 driver: invokes the procedural asset generator and reports what it produced.
// Lives outside Assets/, so it is in neither assembly and never ships.
public static class Phase7GenRun
{
    public static string Execute()
    {
        string report = Phase7AssetGen.Execute();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Phase7Gen]\n" + report);
        return report;
    }
}
