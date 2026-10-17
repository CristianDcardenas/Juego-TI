using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class VisualAudit05
{
    const string Out = ".Aura/Automation/VisualAudit05.txt";
    static string F(float v) => v.ToString("0.#", CultureInfo.InvariantCulture);

    static string FullPath(Transform t)
    {
        string s = t.name;
        while (t.parent != null) { t = t.parent; s = t.name + "/" + s; }
        return s;
    }

    public static string Execute()
    {
        var sb = new StringBuilder();

        // --- A. any line / trail / particle components in the scene ---
        sb.AppendLine("=== A. LineRenderer / TrailRenderer / ParticleSystem / VisualEffect IN SCENE ===");
        int found = 0;
        foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var comps = t.GetComponents<Component>();
            foreach (var c in comps)
            {
                if (c == null) continue;
                string tn = c.GetType().Name;
                if (tn.Contains("LineRenderer") || tn.Contains("TrailRenderer") || tn.Contains("ParticleSystem") ||
                    tn.Contains("VisualEffect") || tn.Contains("Projector") || tn.Contains("Decal"))
                {
                    sb.AppendLine("  " + tn + " on " + FullPath(t) + " active=" + t.gameObject.activeInHierarchy);
                    found++;
                }
            }
        }
        sb.AppendLine("  total=" + found);
        sb.AppendLine("  skybox=" + (RenderSettings.skybox != null ? RenderSettings.skybox.name : "<null>"));
        sb.AppendLine();

        // --- B. principal-axis projected elongation ---
        Camera cam = Camera.main;
        if (cam == null) { sb.AppendLine("Camera.main null"); File.WriteAllText(Out, sb.ToString()); return sb.ToString(); }
        float W = 1920f, H = 1080f;
        sb.AppendLine("=== B. PROJECTED SHAPE: PRINCIPAL AXIS ELONGATION (len > 350 px, ratio > 12) ===");
        sb.AppendLine("camera pos=" + cam.transform.position + " euler=" + cam.transform.eulerAngles + " fov=" + cam.fieldOfView);

        var rows = new List<KeyValuePair<float, string>>();
        foreach (var mr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            Vector3[] vs = mf.sharedMesh.vertices;
            Matrix4x4 l2w = mr.transform.localToWorldMatrix;
            var pts = new List<Vector2>(vs.Length);
            for (int i = 0; i < vs.Length; i++)
            {
                Vector3 w = l2w.MultiplyPoint3x4(vs[i]);
                Vector3 sp = cam.WorldToScreenPoint(w);
                if (sp.z <= 0.05f) { pts.Clear(); break; }
                pts.Add(new Vector2(sp.x, sp.y));
            }
            if (pts.Count < 3) continue;

            Vector2 mean = Vector2.zero;
            for (int i = 0; i < pts.Count; i++) mean += pts[i];
            mean /= pts.Count;
            float sxx = 0, syy = 0, sxy = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                float dx = pts[i].x - mean.x, dy = pts[i].y - mean.y;
                sxx += dx * dx; syy += dy * dy; sxy += dx * dy;
            }
            sxx /= pts.Count; syy /= pts.Count; sxy /= pts.Count;
            float tr = sxx + syy;
            float det = sxx * syy - sxy * sxy;
            float disc = Mathf.Sqrt(Mathf.Max(0f, tr * tr / 4f - det));
            float l1 = tr / 2f + disc;
            float l2 = Mathf.Max(0.0001f, tr / 2f - disc);
            float ratio = Mathf.Sqrt(l1 / l2);
            float len = Mathf.Sqrt(l1) * 4f; // approx full extent along major axis
            if (ratio < 12f || len < 350f) continue;

            Material m = mr.sharedMaterial;
            string line = "  " + mr.name.PadRight(22) + " ratio=" + F(ratio) + " lenPx~" + F(len) +
                          " mid(" + F(mean.x) + "," + F(mean.y) + ") mat=" + (m != null ? m.name : "null") +
                          "\n      " + FullPath(mr.transform);
            rows.Add(new KeyValuePair<float, string>(ratio * len, line));
        }
        rows.Sort(delegate (KeyValuePair<float, string> a, KeyValuePair<float, string> b2) { return b2.Key.CompareTo(a.Key); });
        int n = 0;
        foreach (var r in rows) { if (n++ >= 15) break; sb.AppendLine(r.Value); }
        sb.AppendLine("  candidates=" + rows.Count);

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[VisualAudit05] done");
        return sb.ToString();
    }
}
