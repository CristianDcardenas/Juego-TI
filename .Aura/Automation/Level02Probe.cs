using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Level02 art pass - READ ONLY probe.
//
// Dumps what the Level02 visual pass needs to be planned without guessing:
//   * every environment renderer with world bounds, mesh and material name
//   * the gameplay anchors decoration must stay clear of (player spawn, enemy spawns,
//     the reserved portal pad, the wave manager)
//   * collider inventory, so the "visual only" contract can be stated as a number
//   * which materials are still Graybox_* (i.e. Stage B never reached the live scene)
public static class Level02Probe
{
    const string ScenePath = "Assets/Scenes/Level02_CorruptedRuins.unity";
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;

    static string V(Vector3 v)
    {
        return "(" + v.x.ToString("F2", CI) + "," + v.y.ToString("F2", CI) + "," + v.z.ToString("F2", CI) + ")";
    }

    static string C(Color c)
    {
        return "RGBA(" + c.r.ToString("F3", CI) + "," + c.g.ToString("F3", CI) + ","
             + c.b.ToString("F3", CI) + "," + c.a.ToString("F3", CI) + ")";
    }

    static string Rel(Transform root, Transform t)
    {
        var parts = new List<string>();
        while (t != null && t != root) { parts.Add(t.name); t = t.parent; }
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }

    public static string Execute()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.GetActiveScene();
        sb.AppendLine("=== LEVEL02 PROBE ===");
        sb.AppendLine("active scene: " + scene.path);
        if (scene.path != ScenePath) sb.AppendLine("WARNING: expected " + ScenePath);

        var rootGo = GameObject.Find("LevelRoot");
        if (rootGo == null) { Debug.Log(sb.ToString()); return "ABORT: LevelRoot not found"; }
        var root = rootGo.transform;

        // ---------------------------------------------------------------- environment renderers
        int renderers = 0, colliders = 0, grayboxMats = 0, p7Mats = 0;
        var matNames = new Dictionary<string, int>();
        var meshNames = new Dictionary<string, int>();
        sb.AppendLine();
        sb.AppendLine("--- ENVIRONMENT RENDERERS ---");
        var env = root.Find("Environment");
        if (env != null)
        {
            foreach (var r in env.GetComponentsInChildren<Renderer>(true))
            {
                renderers++;
                var mf = r.GetComponent<MeshFilter>();
                string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "(none)";
                string mat = r.sharedMaterial != null ? r.sharedMaterial.name : "NULL";
                Inc(matNames, mat); Inc(meshNames, mesh);
                if (mat.StartsWith("Graybox_")) grayboxMats++; else if (mat.StartsWith("P7_")) p7Mats++;
                var b = r.bounds;
                sb.AppendLine(Pad(Rel(root, r.transform), 62) + Pad(mesh, 20) + Pad(mat, 26)
                              + " c" + V(b.center) + " s" + V(b.size));
                foreach (var c in r.GetComponents<Collider>()) { colliders++; }
            }
            foreach (var c in env.GetComponentsInChildren<Collider>(true)) { }
        }
        int envCols = env != null ? env.GetComponentsInChildren<Collider>(true).Length : 0;

        // ---------------------------------------------------------------- gameplay anchors
        sb.AppendLine();
        sb.AppendLine("--- GAMEPLAY ANCHORS (must stay clear) ---");
        string[] anchors = { "FutureGameplayMarkers/PlayerSpawn", "WaveManager", "Player", "Lighting/Sun" };
        foreach (var a in anchors)
        {
            var t = root.Find(a);
            sb.AppendLine(t == null ? "MISSING " + a : "OK " + Pad(a, 44) + "pos " + V(t.position));
        }
        var es = root.Find("FutureGameplayMarkers/EnemySpawns");
        if (es != null) foreach (Transform t in es) sb.AppendLine("SPAWN " + Pad(t.name, 39) + "pos " + V(t.position));
        var pad = root.Find("FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY");
        if (pad != null)
        {
            var rb = pad.GetComponentsInChildren<Renderer>(true);
            if (rb.Length > 0)
            {
                var wb = rb[0].bounds;
                for (int i = 1; i < rb.Length; i++) wb.Encapsulate(rb[i].bounds);
                sb.AppendLine("RESERVED-FRAME world bounds c" + V(wb.center) + " s" + V(wb.size)
                              + "  x " + wb.min.x.ToString("F2", CI) + ".." + wb.max.x.ToString("F2", CI)
                              + "  y " + wb.min.y.ToString("F2", CI) + ".." + wb.max.y.ToString("F2", CI)
                              + "  z " + wb.min.z.ToString("F2", CI) + ".." + wb.max.z.ToString("F2", CI));
            }
        }

        // ---------------------------------------------------------------- serialized gameplay config
        sb.AppendLine();
        sb.AppendLine("--- SERIALIZED CONFIG (read only) ---");
        DumpSerialized(sb, root.Find("WaveManager"), "WaveManager");
        DumpSerialized(sb, root.Find("Lighting/Sun"), "DayNightCycle");

        // ---------------------------------------------------------------- camera
        var cam = Camera.main;
        sb.AppendLine();
        sb.AppendLine("--- CAMERA ---");
        if (cam != null) sb.AppendLine("Camera.main " + cam.name + " fov=" + cam.fieldOfView.ToString("F2", CI)
                                       + " pos " + V(cam.transform.position) + " near=" + cam.nearClipPlane.ToString("F2", CI)
                                       + " far=" + cam.farClipPlane.ToString("F2", CI));
        else sb.AppendLine("Camera.main = null");

        // ---------------------------------------------------------------- render / fog
        sb.AppendLine();
        sb.AppendLine("--- RENDER SETTINGS ---");
        sb.AppendLine("fog=" + RenderSettings.fog + " mode=" + RenderSettings.fogMode
                      + " color=" + C(RenderSettings.fogColor) + " density=" + RenderSettings.fogDensity.ToString("F5", CI)
                      + " start=" + RenderSettings.fogStartDistance.ToString("F2", CI)
                      + " end=" + RenderSettings.fogEndDistance.ToString("F2", CI));
        sb.AppendLine("ambient mode=" + RenderSettings.ambientMode);
        sb.AppendLine("skybox=" + (RenderSettings.skybox == null ? "null" : RenderSettings.skybox.name));
        sb.AppendLine("defaultRenderPipeline=" + (UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline == null
            ? "NULL" : UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline.name));

        // ---------------------------------------------------------------- summary
        sb.AppendLine();
        sb.AppendLine("--- SUMMARY ---");
        sb.AppendLine("environment renderers = " + renderers);
        sb.AppendLine("environment colliders = " + envCols);
        sb.AppendLine("materials: Graybox_* = " + grayboxMats + "   P7_* = " + p7Mats);
        sb.AppendLine("distinct materials (" + matNames.Count + "):");
        foreach (var kv in matNames) sb.AppendLine("    " + Pad(kv.Key, 34) + kv.Value);
        sb.AppendLine("distinct meshes (" + meshNames.Count + "):");
        foreach (var kv in meshNames) sb.AppendLine("    " + Pad(kv.Key, 34) + kv.Value);

        string s = sb.ToString();
        Debug.Log("[L02Probe]\n" + s);
        File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".Aura", "Automation", "Level02Probe.txt")), s);
        return s;
    }

    static void DumpSerialized(StringBuilder sb, Transform t, string label)
    {
        if (t == null) { sb.AppendLine(label + ": MISSING"); return; }
        foreach (var comp in t.GetComponents<Component>())
        {
            if (comp == null) continue;
            if (comp is Transform) continue;
            sb.AppendLine(label + " component " + comp.GetType().FullName);
            try
            {
                var so = new SerializedObject(comp);
                var p = so.GetIterator();
                while (p.NextVisible(true))
                {
                    if (p.propertyType == SerializedPropertyType.ObjectReference)
                        sb.AppendLine("    " + p.propertyPath + " = " + (p.objectReferenceValue == null ? "null" : p.objectReferenceValue.name));
                    else if (p.propertyType == SerializedPropertyType.Float) sb.AppendLine("    " + p.propertyPath + " = " + p.floatValue.ToString("F3", CI));
                    else if (p.propertyType == SerializedPropertyType.Integer) sb.AppendLine("    " + p.propertyPath + " = " + p.intValue);
                    else if (p.propertyType == SerializedPropertyType.Boolean) sb.AppendLine("    " + p.propertyPath + " = " + p.boolValue);
                    else if (p.propertyType == SerializedPropertyType.String) sb.AppendLine("    " + p.propertyPath + " = \"" + p.stringValue + "\"");
                    else if (p.propertyType == SerializedPropertyType.Enum) sb.AppendLine("    " + p.propertyPath + " = " + p.enumValueIndex);
                    else if (p.propertyType == SerializedPropertyType.Vector3) sb.AppendLine("    " + p.propertyPath + " = " + V(p.vector3Value));
                    else if (p.propertyType == SerializedPropertyType.Color) sb.AppendLine("    " + p.propertyPath + " = " + p.colorValue);
                }
            }
            catch (Exception e) { sb.AppendLine("    (serialized dump failed: " + e.Message + ")"); }
        }
    }

    static void Inc(Dictionary<string, int> d, string k)
    {
        if (k == null) k = "NULL";
        int v; d.TryGetValue(k, out v); d[k] = v + 1;
    }

    static string Pad(string s, int w) { return s.Length >= w ? s + " " : s + new string(' ', w - s.Length); }
}
