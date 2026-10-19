using JuegoTI.Audio;
using JuegoTI.EditorTools;
using UnityEngine;

namespace JuegoTI.EditorTools
{
    /// <summary>Execution shim so the installer can be run from an automation entry point.</summary>
    public static class AudioInstallRun
    {
        public static string Execute()
        {
            AudioSystemSetup.InstallFromMenu();
            Debug.Log("[Audio] install shim: library type reachable = " + (typeof(GameAudioLibrary) != null));
            return "audio install executed";
        }
    }
}
