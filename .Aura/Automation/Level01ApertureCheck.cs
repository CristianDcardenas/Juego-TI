using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

// READ-ONLY. Confirms nothing in VisualRedo/PortalFraming intersects the portal aperture box.
// Aperture: |x| <= 1.45, y 0.12..3.17, plane at z 16.7.
public static class Level01ApertureCheck
{
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;
    static string F(float v) { return v.ToString("0.00", CI); }

    public static string Execute()
    {
        var sb = new StringBuilder();
        var lr = GameObject.Find("LevelRoot");
        if (lr == null) return "ABORT: LevelRoot not found";
        var redo = lr.transform.Find("Environment/VisualRedo");
        if (redo == null) return "ABORT: VisualRedo not found";
        var gate = redo.Find("PortalFraming");
        if (gate == null) return "ABORT: PortalFraming not found";

        const float ax = 1.45f, ay0 = 0.12f, ay1 = 3.17f, az0 = 16.0f, az1 = 17.6f;

        sb.AppendLine("APERTURE CHECK  |x|<=" + F(ax) + " y " + F(ay0) + ".." + F(ay1) + " z " + F(az0) + ".." + F(az1));
        int hits = 0, total = 0;
        foreach (Renderer r in gate.GetComponentsInChildren<Renderer>(true))
        {
            total++;
            Bounds b = r.bounds;
            bool ox = b.max.x > -ax && b.min.x < ax;
            bool oy = b.max.y > ay0 && b.min.y < ay1;
            bool oz = b.max.z > az0 && b.min.z < az1;
            if (ox && oy && oz)
            {
                hits++;
                sb.AppendLine("  INTRUDER " + r.name
                              + "  x " + F(b.min.x) + ".." + F(b.max.x)
                              + "  y " + F(b.min.y) + ".." + F(b.max.y)
                              + "  z " + F(b.min.z) + ".." + F(b.max.z));
            }
        }
        sb.AppendLine("renderers in PortalFraming=" + total + "  intersecting aperture=" + hits);

        // whole-scene sweep as well, in case anything else drifted in
        int sceneHits = 0;
        foreach (Renderer r in redo.GetComponentsInChildren<Renderer>(true))
        {
            Bounds b = r.bounds;
            if (b.max.x > -ax && b.min.x < ax && b.max.y > ay0 && b.min.y < ay1 && b.max.z > az0 && b.min.z < az1)
            {
                sceneHits++;
                if (sceneHits <= 20) sb.AppendLine("  SCENE INTRUDER " + r.name);
            }
        }
        sb.AppendLine("VisualRedo intersecting aperture=" + sceneHits);

        int box, cap, mesh;
        var cs = lr.GetComponentsInChildren<Collider>(true);
        box = cap = mesh = 0;
        foreach (var c in cs)
        {
            if (c is BoxCollider) box++;
            else if (c is CapsuleCollider) cap++;
            else if (c is MeshCollider) mesh++;
        }
        sb.AppendLine("colliders total=" + cs.Length + " (box " + box + " capsule " + cap + " mesh " + mesh + ")");
        sb.AppendLine("VisualRedo renderers=" + redo.GetComponentsInChildren<Renderer>(true).Length
                      + "  colliders=" + redo.GetComponentsInChildren<Collider>(true).Length);
        return sb.ToString();
    }
}
