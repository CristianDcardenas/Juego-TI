using UnityEngine;

// Phase 7 pass - Level01 visual redo. Generates the new Level01 geometry library.
public static class Phase7L01GenRun
{
    public static string Execute()
    {
        return JuegoTI.EditorTools.Phase7L01AssetGen.BuildAll(true);
    }
}
