using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class VisualAudit03
{
    const string Out = ".Aura/Automation/VisualAudit03.txt";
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
        var all = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        // --- 1. CorruptionAccents contents ---
        sb.AppendLine("=== CorruptionAccents ===");
        foreach (var mr in all)
        {
            if (!FullPath(mr.transform).Contains("CorruptionAccents")) continue;
            Bounds b = mr.bounds; Vector3 s = b.size;
            Material m = mr.sharedMaterial;
            sb.AppendLine("  " + mr.name.PadRight(12) + " size(" + F(s.x) + ", " + F(s.y) + ", " + F(s.z) + ")" +
                          " ctr(" + F(b.center.x) + ", " + F(b.center.y) + ", " + F(b.center.z) + ")" +
                          " mat=" + (m != null ? m.name : "null") + " active=" + mr.gameObject.activeInHierarchy);
        }
        sb.AppendLine();

        // --- 2. Longest/most-elongated renderers in the whole scene (top 22) ---
        sb.AppendLine("=== TOP ELONGATED RENDERERS (elongation = maxdim/mindim, maxdim > 4) ===");
        var rows = new List<KeyValuePair<float, string>>();
        foreach (var mr in all)
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Bounds b = mr.bounds; Vector3 s = b.size;
            float mx = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            float mn = Mathf.Min(s.x, Mathf.Min(s.y, s.z));
            if (mx <= 4f) continue;
            float el = mx / Mathf.Max(0.0001f, mn);
            Material m = mr.sharedMaterial;
            string line = "  " + mr.name.PadRight(22) + " size(" + F(s.x) + ", " + F(s.y) + ", " + F(s.z) + ")" +
                          " elong=" + F(el) + " mat=" + (m != null ? m.name : "null") +
                          " act=" + mr.gameObject.activeInHierarchy + " " + FullPath(mr.transform);
            rows.Add(new KeyValuePair<float, string>(el, line));
        }
        rows.Sort(delegate (KeyValuePair<float, string> a, KeyValuePair<float, string> b2) { return b2.Key.CompareTo(a.Key); });
        int n = 0;
        foreach (var r in rows) { if (n++ >= 22) break; sb.AppendLine(r.Value); }
        sb.AppendLine();

        // --- 3. Cyan/violet-material renderers only, with bounds ---
        sb.AppendLine("=== CYAN/VIOLET MATERIAL RENDERERS ===");
        foreach (var mr in all)
        {
            Material m = mr.sharedMaterial;
            if (m == null) continue;
            if (!(m.name.Contains("Cyan") || m.name.Contains("Violet") || m.name.Contains("Corruption") || m.name.Contains("Portal_Energy"))) continue;
            Bounds b = mr.bounds; Vector3 s = b.size;
            sb.AppendLine("  " + mr.name.PadRight(18) + " mat=" + m.name.PadRight(26) +
                          " size(" + F(s.x) + ", " + F(s.y) + ", " + F(s.z) + ")" +
                          " act=" + mr.gameObject.activeInHierarchy + " " + FullPath(mr.transform));
        }

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[VisualAudit03] done");
        return sb.ToString();
    }
}
