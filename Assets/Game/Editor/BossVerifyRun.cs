using JuegoTI.EditorTools;
using UnityEditor;

/// <summary>execute_script entry point for the read-only boss authoring check and the temp-shim cleanup.</summary>
public static class BossVerifyRun
{
    public static string Execute()
    {
        BossVerifyTools.Run();
        return "ok";
    }

    // Removes the throwaway inspection shim now that BossVerifyTools covers the same ground.
    public static string Cleanup()
    {
        bool removed = AssetDatabase.DeleteAsset("Assets/Game/Editor/BossAudit.cs");
        return removed ? "BossAudit.cs deleted" : "BossAudit.cs not found";
    }
}
