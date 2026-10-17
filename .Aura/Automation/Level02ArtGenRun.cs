using UnityEngine;

// Phase 7 pass - Level02 visual redo. Generates the Level02 ruin geometry library.
public static class Level02GenRun
{
    public static string Execute()
    {
        return JuegoTI.EditorTools.Level02ArtGen.BuildAll(true);
    }
}
