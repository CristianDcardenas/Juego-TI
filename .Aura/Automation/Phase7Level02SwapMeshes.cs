using UnityEditor;
using UnityEngine;

// Phase 7 driver: creates ONLY the Level02 Stage B swap meshes.
// Deliberately not Phase7AssetGen.Execute() -- that path re-creates all 61 existing meshes through
// DeleteAsset + CreateAsset, which mints new GUIDs and would break the mesh references the
// already-swapped Level01 scene holds.
public static class Phase7Level02SwapMeshes
{
    public static string Execute()
    {
        string report = Phase7AssetGen.BuildLevel02SwapMeshes(false);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Phase7-L02SwapMeshes]\n" + report);
        return report;
    }
}
