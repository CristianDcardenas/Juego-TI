using UnityEngine;

// Probe 2: is the project's editor assembly visible to an in-memory automation script?
// NightSilhouetteSampler is a PUBLIC type, unlike the internal MeshBuilder that failed the first probe.
public static class ProbePublicEditorType
{
    public static string Execute()
    {
        return "luma(128,128,128)=" + NightSilhouetteSampler.Luma(new Color32(128, 128, 128, 255))
               + " Body=" + NightSilhouetteSampler.Body;
    }
}
