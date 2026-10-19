using JuegoTI.EditorTools;
using UnityEngine;

/// <summary>
/// Thin execute_script entry point for <see cref="ArcaneFloorSetupTools"/>, matching the project's
/// existing *Run convention. It returns a short string on purpose, because long return values break
/// the editor bridge; the full log is written to .Aura/Automation/ArcaneFloor/Setup.txt.
/// </summary>
public static class ArcaneFloorSetupRun
{
    public static string Execute()
    {
        ArcaneFloorSetupTools.Run();
        Debug.Log("[ArcaneFloorSetup] finished; see .Aura/Automation/ArcaneFloor/Setup.txt");
        return "ok";
    }
}
