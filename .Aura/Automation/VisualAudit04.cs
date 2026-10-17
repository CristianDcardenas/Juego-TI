using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class VisualAudit04
{
    const string Out = ".Aura/Automation/VisualAudit04.txt";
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
        Camera cam = Camera.main;
        if (cam == null) { return "Camera.main is null"; }

        sb.AppendLine("camera: " + FullPath(cam.transform) + " pos=" + cam.transform.position +
                      " euler=" + cam.transform.eulerAngles + " fov=" + cam.fieldOfView + " aspect=" + cam.aspect);
        sb.AppendLine("=== RENDERERS WITH LONG THIN SCREEN FOOTPRINT (screen elong > 6, bbox diag > 250 px @1080p) ===");

        float H = 1080f, W = 1920f;
        var rows = new List<KeyValuePair<float, string>>();
        var all = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        foreach (var mr in all)
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;

            Vector3[] vs = mf.sharedMesh.vertices;
            Matrix4x4 l2w = mr.transform.localToWorldMatrix;
            float minX = 1e9f, maxX = -1e9f, minY = 1e9f, maxY = -1e9f;
            int onScreen = 0;
            bool anyInFront = false;
            for (int i = 0; i < vs.Length; i++)
            {
                Vector3 w = l2w.MultiplyPoint3x4(vs[i]);
                Vector3 sp = cam.WorldToScreenPoint(w);
                if (sp.z <= 0f) continue;
                anyInFront = true;
                if (sp.x < -4000f || sp.x > W + 4000f || sp.y < -4000f || sp.y > H + 4000f) continue;
                onScreen++;
                if (sp.x < minX) minX = sp.x;
                if (sp.x > maxX) maxX = sp.x;
                if (sp.y < minY) minY = sp.y;
                if (sp.y > maxY) maxY = sp.y;
            }
            if (!anyInFront || onScreen < 2) continue;

            float dx = maxX - minX, dy = maxY - minY;
            float diag = Mathf.Sqrt(dx * dx + dy * dy);
            float thin = Mathf.Min(dx, dy);
            float elong = Mathf.Max(dx, dy) / Mathf.Max(0.5f, thin);
            if (elong < 6f || diag < 250f) continue;

            Material m = mr.sharedMaterial;
            string line = "  " + mr.name.PadRight(22) +
                          " screenBBox " + F(dx) + " x " + F(dy) + " px  diag=" + F(diag) + "  elong=" + F(elong) +
                          "  mat=" + (m != null ? m.name : "null") +
                          "\n      from (" + F(minX) + "," + F(minY) + ") to (" + F(maxX) + "," + F(maxY) + ")" +
                          "\n      " + FullPath(mr.transform);
            rows.Add(new KeyValuePair<float, string>(diag * elong, line));
        }
        rows.Sort(delegate (KeyValuePair<float, string> a, KeyValuePair<float, string> b2) { return b2.Key.CompareTo(a.Key); });
        int n = 0;
        foreach (var r in rows) { if (n++ >= 18) break; sb.AppendLine(r.Value); }
        sb.AppendLine("  total candidates=" + rows.Count);

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[VisualAudit04] done");
        return sb.ToString();
    }
}
