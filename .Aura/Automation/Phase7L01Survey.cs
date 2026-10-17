using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 pass - Level01 visual redo. READ ONLY survey.
// Dumps every transform/material/collider under LevelRoot so the visual pass can be
// planned without guessing at positions, extents or which objects are gameplay-critical.
public static class Phase7L01Survey
{
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;

    static string V(Vector3 v)
    {
        return "(" + v.x.ToString("F3", CI) + "," + v.y.ToString("F3", CI) + "," + v.z.ToString("F3", CI) + ")";
    }

    static string V4(Quaternion q)
    {
        var e = q.eulerAngles;
        return "(" + e.x.ToString("F2", CI) + "," + e.y.ToString("F2", CI) + "," + e.z.ToString("F2", CI) + ")";
    }

    public static string Execute()
    {
        var sb = new StringBuilder();
        var rootGo = GameObject.Find("LevelRoot");
        if (rootGo == null) return "ABORT: LevelRoot not found";

        sb.AppendLine("=== LEVEL01 SURVEY ===");
        sb.AppendLine("scene: " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().path);

        // ---- environment renderers
        sb.AppendLine();
        sb.AppendLine("--- ENVIRONMENT RENDERERS ---");
        var env = rootGo.transform.Find("Environment");
        if (env != null)
        {
            foreach (var r in env.GetComponentsInChildren<Renderer>(true))
            {
                var t = r.transform;
                var mf = r.GetComponent<MeshFilter>();
                string meshInfo = mf != null && mf.sharedMesh != null
                    ? mf.sharedMesh.name + " v=" + mf.sharedMesh.vertexCount + " t=" + (mf.sharedMesh.triangles.Length / 3)
                    : "(no mesh)";
                var cols = new List<string>();
                foreach (var c in r.GetComponents<Collider>())
                    cols.Add(c.GetType().Name + (c.isTrigger ? "*" : "") + (c.enabled ? "" : "(off)"));
                string mats = "[";
                foreach (var m in r.sharedMaterials) mats += (m == null ? "NULL" : m.name) + " ";
                mats += "]";
                var wb = r.bounds;
                sb.AppendLine("REL " + Rel(rootGo.transform, t));
                sb.AppendLine("    world pos " + V(t.position) + " rot " + V4(t.rotation) + " scale " + V(t.lossyScale));
                sb.AppendLine("    mesh " + meshInfo + "  mats " + mats);
                sb.AppendLine("    boundsC " + V(wb.center) + " size " + V(wb.size));
                sb.AppendLine("    colliders " + (cols.Count == 0 ? "(none)" : string.Join(",", cols.ToArray())));
            }
        }

        // ---- trees specifically
        sb.AppendLine();
        sb.AppendLine("--- TREE DETAIL ---");
        var trees = rootGo.transform.Find("Environment/TreeSilhouettes");
        if (trees != null)
        {
            foreach (Transform tree in trees)
            {
                sb.AppendLine("TREE " + tree.name + " pos " + V(tree.position) + " rot " + V4(tree.rotation) + " scale " + V(tree.lossyScale));
                foreach (Transform child in tree)
                {
                    var r = child.GetComponent<Renderer>();
                    var mf = child.GetComponent<MeshFilter>();
                    string m = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + " v=" + mf.sharedMesh.vertexCount : "(nom)";
                    var cols = child.GetComponents<Collider>();
                    sb.AppendLine("   - " + child.name + " localPos " + V(child.localPosition) + " localScale " + V(child.localScale)
                                  + " rot " + V4(child.localRotation) + " mesh " + m
                                  + " mat " + (r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "NULL")
                                  + " colliders " + cols.Length);
                }
            }
        }

        // ---- gameplay markers / critical objects
        sb.AppendLine();
        sb.AppendLine("--- GAMEPLAY CRITICAL ---");
        string[] crit =
        {
            "FutureGameplayMarkers/PlayerSpawn",
            "WaveManager",
            "Portal",
            "Lighting/Sun",
            "Player",
        };
        foreach (var c in crit)
        {
            var t = rootGo.transform.Find(c);
            if (t == null) { sb.AppendLine("MISSING " + c); continue; }
            sb.AppendLine("OK " + c + " pos " + V(t.position));
            foreach (var comp in t.GetComponents<Component>())
                sb.AppendLine("     comp " + comp.GetType().Name);
        }
        var es = rootGo.transform.Find("FutureGameplayMarkers/EnemySpawns");
        if (es != null)
            foreach (Transform t in es)
                sb.AppendLine("SPAWN " + t.name + " pos " + V(t.position));

        // ---- colliders summary on environment (what is gameplay collision?)
        sb.AppendLine();
        sb.AppendLine("--- ENV COLLIDER INVENTORY ---");
        if (env != null)
        {
            var counts = new Dictionary<string, int>();
            foreach (var c in env.GetComponentsInChildren<Collider>(true))
            {
                string k = c.GetType().Name + (c.isTrigger ? "*" : "");
                int v; counts.TryGetValue(k, out v); counts[k] = v + 1;
            }
            foreach (var kv in counts) sb.AppendLine("  " + kv.Key + " x" + kv.Value);
        }

        // ---- material inventory on disk
        sb.AppendLine();
        sb.AppendLine("--- PHASE7 MATERIAL ASSETS ---");
        foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { "Assets/Game/Materials/Phase7" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            sb.AppendLine("  " + Path.GetFileNameWithoutExtension(p));
        }
        sb.AppendLine("--- PHASE7 TEXTURE ASSETS ---");
        foreach (var g in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Game/Textures/Phase7" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            sb.AppendLine("  " + Path.GetFileNameWithoutExtension(p));
        }

        string s = sb.ToString();
        Debug.Log("[L01Survey]\n" + s);
        string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".Aura", "Automation", "Phase7L01Survey.txt"));
        File.WriteAllText(outPath, s);
        return s;
    }

    static string Rel(Transform root, Transform t)
    {
        var parts = new List<string>();
        while (t != null && t != root) { parts.Add(t.name); t = t.parent; }
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }
}
