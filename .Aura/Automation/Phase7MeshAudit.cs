using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 mesh audit: proves the generated geometry is wound outward and contains no inverted or
// degenerate faces, which is the one thing the procedural generator cannot show on its own.
//
// Three independent signals, all computed from the asset on disk:
//  * signed volume   - divergence theorem. Positive => the closed surface is wound outward overall.
//                      A globally inverted mesh shows up immediately as a large negative number.
//  * degenerate tris - zero-area triangles (collapsed rings, duplicated vertices).
//  * unmatched edges - after welding coincident vertices, every directed edge of a consistently
//                      wound face must have exactly one reverse partner. A single inverted face
//                      leaves its 3 edges unmatched, so local flips are caught even when the
//                      overall volume still looks sane. Open meshes legitimately show their
//                      boundary loops here, so the count is reported, not asserted.
public static class Phase7MeshAudit
{
    const string Folder = "Assets/Game/Models/Phase7";
    const string OutPath = ".Aura/Automation/Phase7MeshAudit.txt";

    public static string Execute()
    {
        var sb = new StringBuilder();
        var paths = new List<string>();
        foreach (var g in AssetDatabase.FindAssets("t:Mesh", new[] { Folder }))
            paths.Add(AssetDatabase.GUIDToAssetPath(g));
        paths.Sort(StringComparer.Ordinal);

        sb.AppendLine("mesh\tverts\ttris\tboundsX\tboundsY\tboundsZ\tvolume\tdegenerate\tunmatchedEdges\tdetail");

        int invertedVolume = 0, degenerateMeshes = 0, openMeshes = 0, clean = 0;
        var problems = new List<string>();

        foreach (var path in paths)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh == null) { problems.Add(path + " : could not load"); continue; }

            Vector3[] verts = mesh.vertices;
            int[] tris = mesh.triangles;
            Vector3 size = mesh.bounds.size;

            // --- weld coincident positions (the builder deliberately splits every face's vertices)
            var map = new Dictionary<(long, long, long), int>();
            var welded = new int[verts.Length];
            for (int i = 0; i < verts.Length; i++)
            {
                var v = verts[i];
                var key = ((long)Math.Round(v.x * 10000f), (long)Math.Round(v.y * 10000f), (long)Math.Round(v.z * 10000f));
                int id;
                if (!map.TryGetValue(key, out id)) { id = map.Count; map[key] = id; }
                welded[i] = id;
            }

            int degenerate = 0;
            double volume = 0.0;
            var edges = new HashSet<(int, int)>();

            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                Vector3 pa = verts[a], pb = verts[b], pc = verts[c];
                volume += Vector3.Dot(pa, Vector3.Cross(pb, pc)) / 6.0;

                if (Vector3.Cross(pb - pa, pc - pa).sqrMagnitude < 1e-12f) { degenerate++; continue; }

                int wa = welded[a], wb = welded[b], wc = welded[c];
                edges.Add((wa, wb)); edges.Add((wb, wc)); edges.Add((wc, wa));
            }

            int matched = 0;
            foreach (var e in edges)
                if (edges.Contains((e.Item2, e.Item1))) matched++;

            int unmatched = edges.Count - matched;

            if (volume < 0.0) { invertedVolume++; problems.Add(path + " : INVERTED (volume " + volume.ToString("F5", CultureInfo.InvariantCulture) + ")"); }
            if (degenerate > 0) { degenerateMeshes++; problems.Add(path + " : " + degenerate + " degenerate triangles"); }
            if (unmatched > 0) openMeshes++;
            if (volume >= 0.0 && degenerate == 0 && unmatched == 0) clean++;

            sb.Append(mesh.name).Append('\t')
              .Append(mesh.vertexCount).Append('\t')
              .Append(tris.Length / 3).Append('\t')
              .Append(size.x.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
              .Append(size.y.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
              .Append(size.z.ToString("F4", CultureInfo.InvariantCulture)).Append('\t')
              .Append(volume.ToString("F5", CultureInfo.InvariantCulture)).Append('\t')
              .Append(degenerate).Append('\t')
              .Append(unmatched).Append('\t')
              .Append(unmatched > 0 ? "open/boundary" : "closed")
              .AppendLine();
        }

        sb.AppendLine();
        sb.AppendLine("meshes            : " + paths.Count);
        sb.AppendLine("closed && clean   : " + clean);
        sb.AppendLine("inverted volume   : " + invertedVolume);
        sb.AppendLine("with degenerates  : " + degenerateMeshes);
        sb.AppendLine("open (boundary)   : " + openMeshes);
        sb.AppendLine();
        sb.AppendLine(problems.Count == 0 ? "PROBLEMS: none" : "PROBLEMS:\n  " + string.Join("\n  ", problems.ToArray()));

        File.WriteAllText(OutPath, sb.ToString());
        return sb.ToString();
    }
}
