using JuegoTI.EditorTools;
using UnityEngine;

/// <summary>
/// Thin execute_script entry point. It exists only so the authoring pass in
/// <see cref="BossSetupTools"/> can be invoked from an in-editor script; it returns a short string on
/// purpose, because long return values break the editor bridge. The full log is written to
/// .Aura/Automation/Boss/Setup.txt.
/// </summary>
public static class BossSetupRun
{
    public static string Execute()
    {
        BossSetupTools.Run();
        Debug.Log("[BossSetup] finished; see " + ".Aura/Automation/Boss/Setup.txt");
        return "ok";
    }
}
