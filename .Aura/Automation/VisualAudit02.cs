using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class VisualAudit02
{
    const string Out = ".Aura/Automation/VisualAudit02.txt";
    static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    static string FullPath(Transform t)
    {
        string s = t.name;
        while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }

    public static string Execute()
    {
        var sb = new StringBuilder();

        // ---- A. Very long renderers (any thinness) ----
        sb.AppendLine("=== A. RENDERERS WITH LONGEST WORLD DIMENSION > 16 m ===");
        var all = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var rows = new List<KeyValuePair<float, string>>();
        foreach (var mr in all)
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds b = mr.bounds;
            Vector3 s = b.size;
            float max = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            if (max <= 16f) continue;
            Material m = mr.sharedMaterial;
            string line = "  " + mr.name.PadRight(24) + " size(" + F(s.x) + ", " + F(s.y) + ", " + F(s.z) + ")" +
                          " ratio=" + F(max / Mathf.Max(0.0001f, Mathf.Min(s.x, Mathf.Min(s.y, s.z)))) +
                          " mat=" + (m != null ? m.name : "<null>") +
                          " active=" + mr.gameObject.activeInHierarchy +
                          " path=" + FullPath(mr.transform);
            rows.Add(new KeyValuePair<float, string>(max, line));
        }
        rows.Sort(delegate (KeyValuePair<float, string> a, KeyValuePair<float, string> b2) { return b2.Key.CompareTo(a.Key); });
        foreach (var r in rows) sb.AppendLine(r.Value);
        sb.AppendLine("  count=" + rows.Count);
        sb.AppendLine();

        // ---- B. Every renderer using a green/foliage material ----
        sb.AppendLine("=== B. RENDERERS USING FOLIAGE-LIKE MATERIALS ===");
        string[] greenNames = { "P7_Foliage", "Graybox_Foliage", "EnemyLeaf01_Moss" };
        foreach (var mr in all)
        {
            Material m = mr.sharedMaterial;
            if (m == null) continue;
            bool isGreen = false;
            foreach (var gn in greenNames) if (m.name == gn) isGreen = true;
            if (!isGreen) continue;
            Bounds b = mr.bounds;
            Vector3 s = b.size;
            float max = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            if (max < 3f) continue;
            sb.AppendLine("  " + mr.name.PadRight(24) + " size(" + F(s.x) + ", " + F(s.y) + ", " + F(s.z) + ")" +
                          " ctr(" + F(b.center.x) + ", " + F(b.center.y) + ", " + F(b.center.z) + ")" +
                          " mat=" + m.name + " active=" + mr.gameObject.activeInHierarchy +
                          " path=" + FullPath(mr.transform));
        }
        sb.AppendLine();

        // ---- C. Portal visual state ----
        sb.AppendLine("=== C. PORTAL VISUAL STATE ===");
        var portal = GameObject.Find("LevelRoot/Portal");
        if (portal == null) sb.AppendLine("  Portal not found by path; scanning...");
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (t.name != "LockedVisual" && t.name != "UnlockedVisual" && t.name != "Portal") continue;
            int rends = t.GetComponentsInChildren<MeshRenderer>(true).Length;
            sb.AppendLine("  " + FullPath(t) + "  activeSelf=" + t.gameObject.activeSelf +
                          " activeInHierarchy=" + t.gameObject.activeInHierarchy + "  renderers=" + rends);
            foreach (Transform ch in t)
            {
                if (ch.name.StartsWith("Filament"))
                    sb.AppendLine("      " + ch.name + " localPos=" + ch.localPosition +
                                  " localEuler=" + ch.localEulerAngles + " localScale=" + ch.localScale +
                                  " activeSelf=" + ch.gameObject.activeSelf);
            }
        }
        sb.AppendLine();

        // ---- D. Facing determination from the old mesh ----
        sb.AppendLine("=== D. OLD MESH ANALYSIS (facing + extents) ===");
        string[] names = { "Body", "Legs", "Arms", "Hands", "Branches", "Vegetation", "Corruption", "Eyes" };
        foreach (var n in names)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Game/Models/EnemyLevel01/EnemyLeaf01_" + n + ".asset");
            if (mesh == null) { sb.AppendLine("  " + n + " : MISSING"); continue; }
            Vector3[] vs = mesh.vertices;
            Vector3 min = new Vector3(999, 999, 999), max = new Vector3(-999, -999, -999);
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < vs.Length; i++)
            {
                min = Vector3.Min(min, vs[i]);
                max = Vector3.Max(max, vs[i]);
                sum += vs[i];
            }
            Vector3 c = sum / Mathf.Max(1, vs.Length);
            sb.AppendLine("  " + n.PadRight(12) + " verts=" + vs.Length +
                          " min(" + F(min.x) + ", " + F(min.y) + ", " + F(min.z) + ")" +
                          " max(" + F(max.x) + ", " + F(max.y) + ", " + F(max.z) + ")" +
                          " centroid(" + F(c.x) + ", " + F(c.y) + ", " + F(c.z) + ")");
        }
        sb.AppendLine();

        // ---- E. Material colours of the green/violet materials ----
        sb.AppendLine("=== E. MATERIAL COLOURS ===");
        string[] mats = {
            "Assets/Game/Materials/Phase7/P7_Foliage.mat",
            "Assets/Game/Materials/Graybox_CorruptionCyan.mat",
            "Assets/Game/Materials/Graybox_CorruptionViolet.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat"
        };
        foreach (var p in mats)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (m == null) { sb.AppendLine("  " + p + " : MISSING"); continue; }
            Color bc = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.black;
            Color ec = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;
            float luma = 0.2126f * ec.r + 0.7152f * ec.g + 0.0722f * ec.b;
            sb.AppendLine("  " + m.name.PadRight(30) + " base(" + F(bc.r) + "," + F(bc.g) + "," + F(bc.b) + ")" +
                          " emiss(" + F(ec.r) + "," + F(ec.g) + "," + F(ec.b) + ")" +
                          " emissLuma=" + F(luma) +
                          " _EMISSION=" + (m.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF"));
        }

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[VisualAudit02] wrote " + Out);
        return sb.ToString();
    }
}
