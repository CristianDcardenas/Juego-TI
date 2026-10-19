using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Temporary read-only probe used while authoring the arcane floor overlay. It writes measured
/// floor/carpet geometry to .Aura/Automation/ArcaneFloor/Probe.txt and changes nothing.
/// </summary>
public static class ArcaneFloorProbe
{
    private const string ReportPath = ".Aura/Automation/ArcaneFloor/Probe.txt";

    public static string Execute()
    {
        var sb = new StringBuilder();
        try
        {
            Scene scene = SceneManager.GetActiveScene();
            sb.AppendLine("scene=" + scene.path);

            GameObject ground = GameObject.Find("LevelRoot/Environment/Ground/ArenaGround_40x40m");
            if (ground == null) { sb.AppendLine("ground=NOT FOUND"); }
            else ProbeGround(ground, sb);
            ProbeCarpet(sb);
            ProbeCamera(sb);
            ProbeShaderInventory(sb);
            sb.AppendLine("RESULT OK");
        }
        catch (Exception error)
        {
            sb.AppendLine("RESULT FAILED: " + error);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
        File.WriteAllText(ReportPath, sb.ToString());
        return "ok";
    }

    private static void ProbeGround(GameObject ground, StringBuilder sb)
    {
        var filter = ground.GetComponent<MeshFilter>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh == null) { sb.AppendLine("ground mesh=null"); return; }

        Vector3[] verts = mesh.vertices;
        Vector3[] normals = mesh.normals;
        Matrix4x4 m = ground.transform.localToWorldMatrix;

        float upMin = float.MaxValue, upMax = float.MinValue, upSum = 0f;
        int upCount = 0, above05 = 0, above10 = 0, above20 = 0;
        var buckets = new SortedDictionary<int, int>();
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 w = m.MultiplyPoint3x4(verts[i]);
            Vector3 n = m.MultiplyVector(normals.Length > i ? normals[i] : Vector3.up).normalized;
            if (n.y < .6f) continue;
            upCount++; upSum += w.y;
            if (w.y < upMin) upMin = w.y;
            if (w.y > upMax) upMax = w.y;
            if (w.y > .05f) above05++;
            if (w.y > .10f) above10++;
            if (w.y > .20f) above20++;
            int key = Mathf.FloorToInt(w.y * 20f);
            buckets[key] = buckets.TryGetValue(key, out int c) ? c + 1 : 1;
        }

        sb.AppendLine($"ground upFacing={upCount} yMin={F(upMin)} yMax={F(upMax)} yMean={F(upCount > 0 ? upSum / upCount : 0f)}");
        sb.AppendLine($"ground above0.05={above05} above0.10={above10} above0.20={above20}");
        sb.Append("ground yHistogram(0.05 steps)=");
        foreach (var kv in buckets) sb.Append($"[{F(kv.Key * .05f)}:{kv.Value}]");
        sb.AppendLine();
        Bounds b = mesh.bounds;
        sb.AppendLine($"ground localMeshBounds centre={b.center} size={b.size} verts={verts.Length}");
        sb.AppendLine($"ground worldPos={ground.transform.position} lossyScale={ground.transform.lossyScale}");
        sb.AppendLine($"ground hasCollider={ground.GetComponent<Collider>() != null} renderersUnderRoot={ground.GetComponentsInChildren<Renderer>(true).Length}");

        // Visible top-surface height sampled through the mesh: nearest up-facing vertex to a grid point.
        var upVerts = new List<Vector3>();
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 w = m.MultiplyPoint3x4(verts[i]);
            Vector3 n = m.MultiplyVector(normals.Length > i ? normals[i] : Vector3.up).normalized;
            if (n.y >= .6f) upVerts.Add(w);
        }
        float nearMin = float.MaxValue, nearMax = float.MinValue;
        for (int gx = -18; gx <= 18; gx += 3)
        {
            for (int gz = -18; gz <= 18; gz += 3)
            {
                float best = float.MaxValue; float hy = 0f;
                for (int i = 0; i < upVerts.Count; i++)
                {
                    float dx = upVerts[i].x - gx, dz = upVerts[i].z - gz;
                    float d = dx * dx + dz * dz;
                    if (d < best) { best = d; hy = upVerts[i].y; }
                }
                if (best > 4f) continue;
                if (hy < nearMin) nearMin = hy;
                if (hy > nearMax) nearMax = hy;
            }
        }
        sb.AppendLine($"ground sampledTopHeight min={F(nearMin)} max={F(nearMax)}");
    }

    private static void ProbeCarpet(StringBuilder sb)
    {
        GameObject carpet = GameObject.Find("LevelRoot/Environment/VisualRedo/GroundCarpet");
        if (carpet == null) { sb.AppendLine("carpet=NOT FOUND"); return; }
        Renderer[] renderers = carpet.GetComponentsInChildren<Renderer>(true);
        float maxY = float.MinValue, minY = float.MaxValue;
        var materialUse = new Dictionary<string, int>();
        var probeHeights = new List<float>();
        foreach (Renderer r in renderers)
        {
            Bounds b = r.bounds;
            if (b.max.y > maxY) maxY = b.max.y;
            if (b.min.y < minY) minY = b.min.y;
            string key = r.sharedMaterial != null ? r.sharedMaterial.name : "(none)";
            materialUse[key] = materialUse.TryGetValue(key, out int c) ? c + 1 : 1;
            probeHeights.Add(r.transform.position.y);
        }
        sb.AppendLine($"carpet renderers={renderers.Length} yMin={F(minY)} yMax={F(maxY)}");
        sb.Append("carpet materials=");
        foreach (var kv in materialUse) sb.Append($"{kv.Key}x{kv.Value} ");
        sb.AppendLine();

        // Coverage estimate on a 1 m grid using renderer bounds.
        int covered = 0, total = 0;
        for (float x = -19.5f; x <= 19.5f; x += 1f)
        {
            for (float z = -19.5f; z <= 19.5f; z += 1f)
            {
                total++;
                var p = new Vector3(x, .05f, z);
                bool hit = false;
                for (int i = 0; i < renderers.Length && !hit; i++)
                {
                    Bounds b = renderers[i].bounds;
                    if (p.x >= b.min.x && p.x <= b.max.x && p.z >= b.min.z && p.z <= b.max.z) hit = true;
                }
                if (hit) covered++;
            }
        }
        sb.AppendLine($"carpetCoverage={covered}/{total} ({F(100f * covered / Mathf.Max(1, total))}%)");
    }

    private static void ProbeCamera(StringBuilder sb)
    {
        Camera cam = Camera.main;
        if (cam == null) { sb.AppendLine("mainCamera=null"); return; }
        sb.AppendLine($"mainCamera pos={cam.transform.position} fov={cam.fieldOfView} near={cam.nearClipPlane} far={cam.farClipPlane}");
        GameObject player = GameObject.Find("LevelRoot/Player");
        if (player != null) sb.AppendLine($"player pos={player.transform.position}");
    }

    private static void ProbeShaderInventory(StringBuilder sb)
    {
        foreach (string name in new[]
        {
            "Universal Render Pipeline/Particles/Unlit",
            "Universal Render Pipeline/Particles/Lit",
            "Particles/Standard Unlit",
            "JuegoTI/PortalVortex",
            "Universal Render Pipeline/Lit"
        })
        {
            Shader s = Shader.Find(name);
            sb.AppendLine($"shader '{name}' = {(s == null ? "MISSING" : s.name)}");
        }
    }

    private static string F(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);
}
