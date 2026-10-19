using UnityEditor;
using UnityEngine;

// One-shot driver so the HUD polish acceptance harness can be armed and read through execute_script.
public static class DriveHudValidation
{
    public static string Begin()
    {
        return HudPolishValidationTools.BeginValidation();
    }

    public static string Progress()
    {
        return HudPolishValidationTools.Result();
    }

    public static string Stop()
    {
        if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
        return "stop requested; playing=" + EditorApplication.isPlaying;
    }
}
