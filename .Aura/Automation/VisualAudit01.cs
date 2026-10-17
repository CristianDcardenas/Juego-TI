using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class VisualAudit01
{
    const string Out = ".Aura/Automation/VisualAudit01.txt";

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

        sb.AppendLine("=== STRETCHED / OVERSIZED SCENE RENDERERS (longest > 8 m AND thinnest < 0.75 m) ===");
        var all = UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        int flagged = 0;
        var rows = new List<KeyValuePair<float, string>>();
        foreach (var mr in all)
        {
            var mf = mr.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var b = mr.bounds;
            var s = b.size;
            float max = Mathf.Max(s.x, Mathf.Max(s.y, s.z));
            float min = Mathf.Min(s.x, Mathf.Min(s.y, s.z));
            if (max > 8f && min < 0.75f)
            {
                Material m = mr.sharedMaterial;
                string matName = m != null ? m.name : "<null>";
                string matPath = m != null ? AssetDatabase.GetAssetPath(m) : "<null>";
                string line = "  " + mr.name.PadRight(26) +
                              " size(" + F(s.x) + ", " + F(s.y) + ", " + F(s.z) + ")" +
                              " ctr(" + F(b.center.x) + ", " + F(b.center.y) + ", " + F(b.center.z) + ")" +
                              " mat=" + matName + " [" + matPath + "]" +
                              " tris=" + (mf.sharedMesh.triangles.Length / 3) +
                              " path=" + FullPath(mr.transform);
                rows.Add(new KeyValuePair<float, string>(max / Mathf.Max(0.0001f, min), line));
                flagged++;
            }
        }
        rows.Sort(delegate (KeyValuePair<float, string> a, KeyValuePair<float, string> b2) { return b2.Key.CompareTo(a.Key); });
        sb.AppendLine("flagged: " + flagged);
        foreach (var r in rows) sb.AppendLine(r.Value);
        sb.AppendLine();

        const string prefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
        sb.AppendLine("=== PREFAB " + prefabPath + " ===");
        var root = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (root == null)
        {
            sb.AppendLine("  MISSING PREFAB");
        }
        else
        {
            Transform visual = root.transform.Find("Visual");
            sb.AppendLine("  visual root: " + (visual == null ? "<none>" : visual.name));
            if (visual != null)
            {
                var renderers = visual.GetComponentsInChildren<MeshRenderer>(true);
                sb.AppendLine("  visual renderers: " + renderers.Length);
                foreach (var mr in renderers)
                {
                    var mf = mr.GetComponent<MeshFilter>();
                    int tris = (mf != null && mf.sharedMesh != null) ? mf.sharedMesh.triangles.Length / 3 : 0;
                    int verts = (mf != null && mf.sharedMesh != null) ? mf.sharedMesh.vertexCount : 0;
                    Material m = mr.sharedMaterial;
                    string matPath = m != null ? AssetDatabase.GetAssetPath(m) : "<null>";
                    string basec = "n/a", emisc = "n/a", kw = "n/a", smooth = "n/a", metal = "n/a";
                    if (m != null)
                    {
                        if (m.HasProperty("_BaseColor")) { Color c = m.GetColor("_BaseColor"); basec = F(c.r) + "," + F(c.g) + "," + F(c.b); }
                        if (m.HasProperty("_EmissionColor")) { Color c = m.GetColor("_EmissionColor"); emisc = F(c.r) + "," + F(c.g) + "," + F(c.b); }
                        if (m.HasProperty("_Smoothness")) smooth = F(m.GetFloat("_Smoothness"));
                        if (m.HasProperty("_Metallic")) metal = F(m.GetFloat("_Metallic"));
                        kw = m.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF";
                    }
                    sb.AppendLine("  - " + FullPath(mr.transform));
                    sb.AppendLine("      mesh=" + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "<null>") +
                                  "  tris=" + tris + "  verts=" + verts);
                    sb.AppendLine("      mat=" + (m != null ? m.name : "<null>") + "  path=" + matPath);
                    sb.AppendLine("      base=(" + basec + ")  emiss=(" + emisc + ")  _EMISSION=" + kw +
                                  "  smooth=" + smooth + "  metal=" + metal);
                }
            }

            var cols = root.GetComponents<Collider>();
            sb.AppendLine("  root colliders: " + cols.Length);
            foreach (var c in cols)
            {
                CapsuleCollider cap = c as CapsuleCollider;
                if (cap != null)
                    sb.AppendLine("    CapsuleCollider r=" + F(cap.radius) + " h=" + F(cap.height) + " c=" + cap.center);
            }
            sb.AppendLine("  root rigidbodies: " + root.GetComponents<Rigidbody>().Length);
            sb.AppendLine("  root navmesh agents: " + root.GetComponents<UnityEngine.AI.NavMeshAgent>().Length);
            var comps = root.GetComponents<Component>();
            var names = new string[comps.Length];
            for (int i = 0; i < comps.Length; i++) names[i] = comps[i].GetType().Name;
            sb.AppendLine("  root component types: " + string.Join(", ", names));
        }

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[VisualAudit01] wrote " + Out + " flagged=" + flagged);
        return sb.ToString();
    }
}
