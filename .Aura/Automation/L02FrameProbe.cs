using System.Text;
using UnityEngine;

// READ-ONLY probe: reports the world-space bounds of the reserved portal frame in Level02, so the
// sealed-doorway panel can be placed exactly inside the frame opening.
public static class L02FrameProbe
{
    public static string Execute()
    {
        var root = GameObject.Find("LevelRoot/FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY");
        if (root == null) return "ABORT: FuturePortalLocation not found";

        var sb = new StringBuilder();
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            var b = r.bounds;
            var mf = r.GetComponent<MeshFilter>();
            sb.AppendLine(r.name);
            sb.AppendLine("   mesh     : " + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "<none>"));
            sb.AppendLine("   material : " + r.sharedMaterial.name);
            sb.AppendLine("   center   : " + b.center.ToString("F2"));
            sb.AppendLine("   size     : " + b.size.ToString("F2"));
            sb.AppendLine("   min      : " + b.min.ToString("F2"));
            sb.AppendLine("   max      : " + b.max.ToString("F2"));
        }
        return sb.ToString();
    }
}
