using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// READ-ONLY: reports the world bounds of the PortalFraming pieces plus any foliage standing in front
// of the gate, so the portal composition can be judged numerically between captures.
public static class Level01PortalProbe
{
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    static string F(float v) { return v.ToString("0.00", CI); }

    public static string Execute()
    {
        var sb = new StringBuilder();
        var env = GameObject.Find("LevelRoot/Environment");
        if (env == null) return "ABORT: no Environment";
        var redo = env.transform.Find("VisualRedo");
        if (redo == null) return "ABORT: no VisualRedo";
        var gate = redo.Find("PortalFraming");
        if (gate == null) return "ABORT: no PortalFraming";

        sb.AppendLine("PORTAL FRAMING pieces (world bounds):");
        foreach (Transform c in gate)
        {
            var r = c.GetComponent<Renderer>();
            if (r == null)
            {
                sb.AppendLine("  " + c.name + "  [no renderer]");
                continue;
            }
            Bounds b = r.bounds;
            var mf = c.GetComponent<MeshFilter>();
            sb.AppendLine("  " + c.name.PadRight(20)
                          + " mesh=" + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "?")
                          + " mat=" + r.sharedMaterial.name
                          + "  c=(" + F(b.center.x) + ", " + F(b.center.y) + ", " + F(b.center.z) + ")"
                          + "  size=(" + F(b.size.x) + ", " + F(b.size.y) + ", " + F(b.size.z) + ")"
                          + "  yMin=" + F(b.min.y) + " yMax=" + F(b.max.y));
        }

        // Anything standing between the arena and the gate flanks (z 10..17.2, |x| 1.5..9) is what the
        // player sees when looking at the portal.
        sb.AppendLine();
        sb.AppendLine("OCCLUDERS in front of the gate (z 10..17.2, |x| 1.4..9.5, top above y 0.35):");
        int n = 0;
        foreach (Renderer r in redo.GetComponentsInChildren<Renderer>(true))
        {
            if (r.sharedMaterial == null) continue;
            Bounds b = r.bounds;
            if (b.center.z < 10f || b.center.z > 17.2f) continue;
            float ax = Mathf.Abs(b.center.x);
            if (ax < 1.4f || ax > 9.5f) continue;
            if (b.max.y < 0.35f) continue;
            string top = "-";
            Transform t = r.transform;
            while (t != null && t.parent != redo) t = t.parent;
            if (t != null) top = t.name;
            sb.AppendLine("  " + top + "/" + r.name + "  mat=" + r.sharedMaterial.name
                          + "  c=(" + F(b.center.x) + ", " + F(b.center.y) + ", " + F(b.center.z) + ")"
                          + "  size=(" + F(b.size.x) + ", " + F(b.size.y) + ", " + F(b.size.z) + ")");
            if (++n > 40) break;
        }
        if (n == 0) sb.AppendLine("  none");

        string report = sb.ToString();
        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        File.WriteAllText(Path.Combine(projRoot, ".Aura", "Automation", "Level01PortalProbe.txt"), report);
        Debug.Log("[L01PortalProbe]\n" + report);
        return report;
    }
}
