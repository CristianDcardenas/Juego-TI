using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Temporary read-only probe for Level02's environment layout. Opens the scene additively, records
/// hierarchy and floor bounds, then closes it without saving. Changes nothing.
/// </summary>
public static class ArcaneFloorProbe02
{
    private const string ReportPath = ".Aura/Automation/ArcaneFloor/Probe02.txt";
    private const string Level02 = "Assets/Scenes/Level02_CorruptedRuins.unity";

    public static string Execute()
    {
        var sb = new StringBuilder();
        Scene scene = default;
        try
        {
            scene = EditorSceneManager.OpenScene(Level02, OpenSceneMode.Additive);
            sb.AppendLine("opened=" + scene.path + " valid=" + scene.IsValid());

            GameObject levelRoot = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                sb.AppendLine("root=" + root.name);
                if (root.name == "LevelRoot") levelRoot = root;
            }
            if (levelRoot == null) { sb.AppendLine("LevelRoot=NOT FOUND"); }

            Transform environment = levelRoot != null ? levelRoot.transform.Find("Environment") : null;
            if (environment == null) sb.AppendLine("Environment=NOT FOUND");
            else
            {
                sb.AppendLine("Environment children=" + environment.childCount);
                foreach (Transform child in environment)
                {
                    sb.AppendLine("  " + child.name + " renderers=" + child.GetComponentsInChildren<Renderer>(true).Length);
                }
            }

            foreach (string groundName in new[] { "LevelRoot/Environment/Ground/ArenaGround_40x40m" })
            {
                Transform ground = FindInScene(scene, groundName);
                if (ground == null) { sb.AppendLine("ground '" + groundName + "' NOT FOUND"); continue; }
                var renderer = ground.GetComponent<Renderer>();
                Bounds b = renderer != null ? renderer.bounds : new Bounds();
                sb.AppendLine($"ground '{groundName}' boundsMin={V(b.min)} boundsMax={V(b.max)} size={V(b.size)}");
                sb.AppendLine($"ground localScale={V(ground.localScale)} pos={V(ground.position)} hasCollider={ground.GetComponent<Collider>() != null}");
                var filter = ground.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null)
                {
                    sb.AppendLine($"ground mesh={filter.sharedMesh.name} verts={filter.sharedMesh.vertexCount}");
                }
                if (renderer != null && renderer.sharedMaterial != null)
                    sb.AppendLine($"ground material={renderer.sharedMaterial.name} shader={renderer.sharedMaterial.shader.name}");
            }

            // Any other ground-like top-level object names worth knowing about.
            var names = new HashSet<string>();
            foreach (GameObject root in scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf("Ground", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.name.IndexOf("Floor", StringComparison.OrdinalIgnoreCase) >= 0)
                    names.Add(PathOf(t, root.transform));
            }
            sb.AppendLine("groundOrFloorObjects=" + names.Count);
            foreach (string n in names) sb.AppendLine("  " + n);

            // Floor height extremes across every renderer under Environment.
            if (environment != null)
            {
                float minY = float.MaxValue, maxY = float.MinValue;
                foreach (Renderer r in environment.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.bounds.max.y > maxY) maxY = r.bounds.max.y;
                }
                sb.AppendLine($"environment maxRendererY={F(maxY)}");

                // Only near-floor objects (thin, low) matter for overlay height.
                var low = new List<string>();
                foreach (Renderer r in environment.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.bounds.max.y < 0.6f) low.Add($"{r.transform.name}@y[{F(r.bounds.min.y)},{F(r.bounds.max.y)}]");
                }
                sb.AppendLine("lowObjects=" + low.Count);
                for (int i = 0; i < low.Count && i < 40; i++) sb.AppendLine("  " + low[i]);
            }

            Transform player = FindInScene(scene, "LevelRoot/Player");
            if (player != null) sb.AppendLine("playerPos=" + V(player.position));

            sb.AppendLine("RESULT OK");
        }
        catch (Exception error)
        {
            sb.AppendLine("RESULT FAILED: " + error);
        }
        finally
        {
            if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, sb.ToString());
        return "ok";
    }

    private static Transform FindInScene(Scene scene, string path)
    {
        string[] parts = path.Split('/');
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name != parts[0]) continue;
            Transform current = root.transform;
            for (int i = 1; i < parts.Length && current != null; i++) current = current.Find(parts[i]);
            return current;
        }
        return null;
    }

    private static string PathOf(Transform t, Transform root)
    {
        var stack = new List<string>();
        Transform current = t;
        while (current != null && current != root)
        {
            stack.Add(current.name);
            current = current.parent;
        }
        stack.Reverse();
        return string.Join("/", stack);
    }

    private static string V(Vector3 v) => $"({F(v.x)},{F(v.y)},{F(v.z)})";
    private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
