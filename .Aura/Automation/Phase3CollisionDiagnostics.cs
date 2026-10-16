using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

// Read-only Phase 3 diagnostic: replicates Phase3ValidationTools.CollisionTrial's geometry query
// for every trial in the CURRENTLY OPEN scene and reports what actually blocks the capsule.
public static class Phase3CollisionDiagnostics
{
    private sealed class Trial
    {
        public string Label;
        public Vector3 Start;
        public Vector3 Direction;
        public string ExpectedTarget;
    }

    public static string Execute()
    {
        var sb = new StringBuilder();
        Scene scene = SceneManager.GetActiveScene();
        sb.AppendLine("activeScene=" + scene.path + " loaded=" + scene.isLoaded);
        GameObject levelRoot = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "LevelRoot");
        if (levelRoot == null) { sb.AppendLine("No LevelRoot in active scene."); return sb.ToString(); }

        int mask = LayerMask.GetMask("Default", "World");
        sb.AppendLine("query mask = Default|World (" + mask + ")");
        Physics.SyncTransforms();

        string level = scene.name.Contains("Level01") ? "Level01" : "Level02";
        var trials = new List<Trial>
        {
            new Trial { Label = "Boundary_N", Start = new Vector3(10, .05f, 18), Direction = Vector3.forward, ExpectedTarget = "Boundary_N" },
            new Trial { Label = "Boundary_S", Start = new Vector3(0, .05f, -18), Direction = Vector3.back, ExpectedTarget = "Boundary_S" },
            new Trial { Label = "Boundary_W", Start = new Vector3(-18, .05f, 6), Direction = Vector3.left, ExpectedTarget = "Boundary_W" },
            new Trial { Label = "Boundary_E", Start = new Vector3(18, .05f, 0), Direction = Vector3.right, ExpectedTarget = "Boundary_E" },
        };
        if (level == "Level01") trials.Add(new Trial { Label = "FallenTrunkCover_E", Start = new Vector3(7, .05f, -10), Direction = Vector3.forward, ExpectedTarget = "FallenTrunkCover_E" });
        else
        {
            trials.Add(new Trial { Label = "Cover_WestSarcophagus", Start = new Vector3(-8, .05f, -11.5f), Direction = Vector3.forward, ExpectedTarget = "Cover_WestSarcophagus" });
            trials.Add(new Trial { Label = "InteriorBrokenScreen", Start = new Vector3(-7, .05f, 7), Direction = Vector3.left, ExpectedTarget = "InteriorBrokenScreen" });
            trials.Add(new Trial { Label = "Pillar_2/Plinth", Start = new Vector3(-4, .05f, -4), Direction = Vector3.left, ExpectedTarget = "Plinth" });
        }

        const float controllerRadius = .35f;
        foreach (Trial t in trials)
        {
            sb.AppendLine();
            sb.AppendLine("=== " + t.Label + " | start=" + F(t.Start) + " | dir=" + F(t.Direction) + " | controller radius=" + controllerRadius.ToString("F2"));
            Vector3 origin = t.Start + Vector3.up * .5f; // exactly what CollisionTrial uses

            RaycastHit[] rays = Physics.RaycastAll(new Ray(origin, t.Direction), 12f, mask, QueryTriggerInteraction.Ignore);
            Array.Sort(rays, (a, b) => a.distance.CompareTo(b.distance));
            sb.AppendLine("  RaycastAll from " + F(origin) + " (harness uses maxDistance 5):");
            if (rays.Length == 0) sb.AppendLine("    <no hit within 12 m>");
            foreach (RaycastHit h in rays)
                sb.AppendLine("    " + h.distance.ToString("F3") + " m  " + Describe(h.collider)
                    + "  layer=" + LayerMask.LayerToName(h.collider.gameObject.layer)
                    + (h.distance <= 5f ? "   <=5m  HARNESS RANGE" : "   beyond harness range"));

            RaycastHit[] spheres = Physics.SphereCastAll(new Ray(origin, t.Direction), controllerRadius, 12f, mask, QueryTriggerInteraction.Ignore);
            Array.Sort(spheres, (a, b) => a.distance.CompareTo(b.distance));
            sb.AppendLine("  SphereCastAll r=" + controllerRadius.ToString("F2") + " (distance = capsule-centre stopping distance):");
            if (spheres.Length == 0) sb.AppendLine("    <no hit within 12 m>");
            foreach (RaycastHit h in spheres)
                sb.AppendLine("    " + h.distance.ToString("F3") + " m  " + Describe(h.collider));

            Collider[] all = levelRoot.GetComponentsInChildren<Collider>(true);
            Collider target = all.FirstOrDefault(c => c.enabled && (c.name == t.ExpectedTarget || (c.transform.parent != null && c.transform.parent.name == t.ExpectedTarget)));
            if (target != null)
            {
                Bounds b = target.bounds;
                float flatFace = FlatFaceDistance(b, t.Start, t.Direction);
                sb.AppendLine("  intended target '" + t.ExpectedTarget + "' = " + Describe(target) + " worldBounds center=" + F(b.center) + " size=" + F(b.size));
                sb.AppendLine("    flat distance capsule-centre -> its facing face = " + (flatFace < 0f ? "n/a" : flatFace.ToString("F3") + " m  (harness budget = that + 0.15)") );
            }
            else sb.AppendLine("  intended target '" + t.ExpectedTarget + "' : NO ENABLED COLLIDER FOUND in LevelRoot");
        }
        return sb.ToString();
    }

    private static float FlatFaceDistance(Bounds b, Vector3 origin, Vector3 dir)
    {
        bool alongX = Mathf.Abs(dir.x) >= Mathf.Abs(dir.z);
        if (Mathf.Abs(dir.x) < .001f && Mathf.Abs(dir.z) < .001f) return -1f;
        float sign = alongX ? Mathf.Sign(dir.x) : Mathf.Sign(dir.z);
        float face = alongX ? (sign > 0 ? b.min.x : b.max.x) : (sign > 0 ? b.min.z : b.max.z);
        float o = alongX ? origin.x : origin.z;
        return (face - o) * sign;
    }

    private static string Describe(Collider c)
    {
        string path = c.transform.name;
        Transform p = c.transform.parent;
        int guard = 0;
        while (p != null && p.name != "LevelRoot" && guard++ < 8) { path = p.name + "/" + path; p = p.parent; }
        return c.GetType().Name + " on " + path;
    }

    private static string F(Vector3 v) { return "(" + v.x.ToString("F3") + "," + v.y.ToString("F3") + "," + v.z.ToString("F3") + ")"; }
}
