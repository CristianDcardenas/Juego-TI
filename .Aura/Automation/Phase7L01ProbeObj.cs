using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// Read-only diagnostic: lists every large renderer in the Level01 arena region so the
// oversized dark foreground slab seen in the Day overview can be named.
public static class Phase7L01ProbeObj
{
    public static string Execute()
    {
        var sb = new StringBuilder();
        var root = GameObject.Find("LevelRoot");
        if (root == null) return "ERROR: LevelRoot missing";

        var cameraObject = new GameObject("Phase7ProbeCam");
        var cam = cameraObject.AddComponent<Camera>();
        cam.fieldOfView = 76f;
        cam.transform.position = new Vector3(0f, 9f, -17.5f);
        cam.transform.rotation = Quaternion.Euler(25f, 0f, 0f);

        var samples = new List<Vector2>();
        samples.Add(new Vector2(0.78f, 0.22f));  // bottom-right slab
        samples.Add(new Vector2(0.55f, 0.30f));  // just left of it
        samples.Add(new Vector2(0.30f, 0.35f));  // pale area, centre-left

        var renderers = root.GetComponentsInChildren<MeshRenderer>(true);
        sb.AppendLine("renderers total: " + renderers.Length);
        for (int s = 0; s < samples.Count; s++)
        {
            Vector2 vp = samples[s];
            sb.AppendLine("");
            sb.AppendLine("--- sample " + s + "  viewport " + vp.ToString("F2"));
            Ray ray = cam.ViewportPointToRay(new Vector3(vp.x, vp.y, 0f));
            var hits = new List<string>();
            foreach (MeshRenderer r in renderers)
            {
                if (r == null) continue;
                Bounds b = r.bounds;
                float t;
                if (!RayHitsBounds(ray, b, out t)) continue;
                MeshFilter mf = r.GetComponent<MeshFilter>();
                string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "<none>";
                string mat = r.sharedMaterial != null ? r.sharedMaterial.name : "<none>";
                hits.Add(t.ToString("F2", CultureInfo.InvariantCulture) + " m  " + Path(r.transform) + "  mesh " + mesh
                         + "  mat " + mat + "  size " + b.size.ToString("F2"));
            }
            hits.Sort();
            for (int i = 0; i < hits.Count && i < 8; i++) sb.AppendLine("   " + hits[i]);
        }

        Object.DestroyImmediate(cameraObject);

        // Also dump every renderer in the arena whose bounds are unusually large.
        sb.AppendLine("");
        sb.AppendLine("--- renderers with any bounds axis > 5 m, centre inside |x|<22 |z|<22");
        var big = new List<string>();
        foreach (MeshRenderer r in renderers)
        {
            if (r == null) continue;
            Bounds b = r.bounds;
            if (b.size.x <= 5f && b.size.z <= 5f && b.size.y <= 5f) continue;
            if (Mathf.Abs(b.center.x) > 22f || Mathf.Abs(b.center.z) > 22f) continue;
            MeshFilter mf = r.GetComponent<MeshFilter>();
            string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "<none>";
            string mat = r.sharedMaterial != null ? r.sharedMaterial.name : "<none>";
            big.Add(Path(r.transform) + "  mesh " + mesh + "  mat " + mat
                    + "  centre " + b.center.ToString("F2") + "  size " + b.size.ToString("F2"));
        }
        big.Sort();
        foreach (string line in big) sb.AppendLine("   " + line);
        sb.AppendLine("big count: " + big.Count);
        return sb.ToString();
    }

    private static bool RayHitsBounds(Ray ray, Bounds b, out float distance)
    {
        distance = 0f;
        float tMin = 0f;
        float tMax = 1000f;
        for (int a = 0; a < 3; a++)
        {
            float origin = ray.origin[a];
            float dir = ray.direction[a];
            float min = b.min[a];
            float max = b.max[a];
            if (Mathf.Abs(dir) < 1e-6f)
            {
                if (origin < min || origin > max) return false;
                continue;
            }
            float t1 = (min - origin) / dir;
            float t2 = (max - origin) / dir;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            if (t1 > tMin) tMin = t1;
            if (t2 < tMax) tMax = t2;
            if (tMin > tMax) return false;
        }
        distance = tMin;
        return true;
    }

    private static string Path(Transform t)
    {
        string p = t.name;
        Transform cur = t.parent;
        while (cur != null && cur.name != "LevelRoot")
        {
            p = cur.name + "/" + p;
            cur = cur.parent;
        }
        return p;
    }
}
