using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Phase 7 pass - Level01 visual redo. READ ONLY environment probe.
public static class Phase7L01EnvProbe
{
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;

    static string C(Color c)
    {
        return "(" + c.r.ToString("F3", CI) + "," + c.g.ToString("F3", CI) + "," + c.b.ToString("F3", CI) + ")";
    }

    public static string Execute()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== LEVEL01 ENV PROBE ===");

        // ---- NavMesh storage. Referenced only by reflection so this compiles whether or not the
        // AI Navigation package namespace is available to the in-memory compiler.
        sb.AppendLine();
        sb.AppendLine("-- NAVMESH --");
        var scene = SceneManager.GetActiveScene();
        int surfaceCount = 0;
        foreach (var go in scene.GetRootGameObjects())
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                string tn = mb.GetType().Name;
                if (tn.IndexOf("NavMesh", StringComparison.Ordinal) < 0) continue;
                surfaceCount++;
                sb.AppendLine("  component '" + tn + "' on '" + mb.gameObject.name + "'");
                foreach (var f in mb.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                {
                    if (f.Name == "useGeometry" || f.Name == "collectObjects" || f.Name == "agentTypeID"
                        || f.Name == "navMeshData")
                    {
                        object v = null;
                        try { v = f.GetValue(mb); } catch { }
                        sb.AppendLine("     " + f.Name + " = " + (v == null ? "null" : v.ToString()));
                    }
                }
            }
        sb.AppendLine("navmesh-related components: " + surfaceCount);

        // ---- render settings that decide whether background silhouettes read
        sb.AppendLine();
        sb.AppendLine("-- RENDER SETTINGS --");
        sb.AppendLine("fog=" + RenderSettings.fog + " mode=" + RenderSettings.fogMode
                      + " color=" + C(RenderSettings.fogColor)
                      + " density=" + RenderSettings.fogDensity.ToString("F5", CI)
                      + " start=" + RenderSettings.fogStartDistance.ToString("F2", CI)
                      + " end=" + RenderSettings.fogEndDistance.ToString("F2", CI));
        sb.AppendLine("ambientMode=" + RenderSettings.ambientMode
                      + " sky=" + C(RenderSettings.ambientSkyColor)
                      + " equator=" + C(RenderSettings.ambientEquatorColor)
                      + " ground=" + C(RenderSettings.ambientGroundColor)
                      + " intensity=" + RenderSettings.ambientIntensity.ToString("F3", CI));
        var cam = Camera.main;
        if (cam != null)
            sb.AppendLine("main camera far=" + cam.farClipPlane.ToString("F1", CI) + " near=" + cam.nearClipPlane.ToString("F2", CI)
                          + " fov=" + cam.fieldOfView.ToString("F1", CI) + " pos=" + cam.transform.position);
        else sb.AppendLine("main camera: none");

        // ---- atmosphere materials
        sb.AppendLine();
        sb.AppendLine("-- MATERIALS --");
        string[] names =
        {
            "P7_ForestGround", "P7_ForestPath", "P7_Rock", "P7_Bark", "P7_Foliage",
            "P7_RuinsGround", "P7_RuinsStone", "P7_RuinsDark",
            "P7_Distant", "P7_DistantCold", "P7_CorruptionCyan", "P7_CorruptionViolet"
        };
        foreach (var n in names)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/Phase7/" + n + ".mat");
            if (m == null) { sb.AppendLine("  MISSING " + n); continue; }
            Color bc = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.black;
            string emis = "(no _EmissionColor)";
            if (m.HasProperty("_EmissionColor"))
            {
                Color e = m.GetColor("_EmissionColor");
                emis = C(e) + (m.IsKeywordEnabled("_EMISSION") ? " ON" : " OFF");
            }
            string tex = "(no _BaseMap)";
            if (m.HasProperty("_BaseMap"))
            {
                var tx = m.GetTexture("_BaseMap");
                tex = tx != null ? tx.name + " " + tx.width + "x" + tx.height : "NULL";
            }
            string nrm = m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") != null ? "nrm" : "-";
            Vector2 ts = m.HasProperty("_BaseMap") ? m.GetTextureScale("_BaseMap") : Vector2.one;
            sb.AppendLine("  " + n + " shader=" + m.shader.name);
            sb.AppendLine("     base=" + C(bc) + " emis=" + emis + " tex=" + tex + " " + nrm
                          + " tiling=" + ts.x.ToString("F2", CI) + "," + ts.y.ToString("F2", CI));
        }

        // ---- sun state (record only, never modified)
        sb.AppendLine();
        sb.AppendLine("-- SUN --");
        var sun = GameObject.Find("LevelRoot/Lighting/Sun");
        if (sun != null)
        {
            var l = sun.GetComponent<Light>();
            if (l != null)
                sb.AppendLine("  rot=" + sun.transform.eulerAngles.ToString() + " intensity=" + l.intensity.ToString("F3", CI)
                              + " color=" + C(l.color) + " shadows=" + l.shadows);
        }

        string s = sb.ToString();
        Debug.Log("[L01EnvProbe]\n" + s);
        File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".Aura", "Automation", "Phase7L01EnvProbe.txt")), s);
        return s;
    }
}
