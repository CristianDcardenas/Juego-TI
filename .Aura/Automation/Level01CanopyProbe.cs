using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// READ-ONLY inventory of the Level01 overhead foliage mass.
// Reports which renderers hang over the playable arena, at what height, and how big they are,
// so the canopy can be thinned from measurements instead of guesswork.
public static class Level01CanopyProbe
{
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;

    static string F(float v) { return v.ToString("0.00", CI); }

    public static string Execute()
    {
        var sb = new StringBuilder();
        var env = GameObject.Find("LevelRoot/Environment");
        if (env == null) return "ABORT: LevelRoot/Environment not found";
        var redo = env.transform.Find("VisualRedo");
        if (redo == null) return "ABORT: VisualRedo not found";

        sb.AppendLine("VisualRedo renderers total: "
                      + redo.GetComponentsInChildren<Renderer>(true).Length);
        foreach (Transform folder in redo)
        {
            int n = folder.GetComponentsInChildren<Renderer>(true).Length;
            sb.AppendLine("  " + folder.name + " = " + n);
        }
        sb.AppendLine();

        // ---- every foliage renderer: does it hang over the arena disc? ----
        // Arena disc = horizontal distance from origin <= ArenaR, at the height band a player can see.
        const float ArenaR = 14.0f;

        var rows = new List<string>();
        int overArena = 0, outside = 0;
        var yBins = new int[16];           // 0..16 -> y = bin*2
        float minY = 999f, maxY = -999f;
        int[] perFolderOver = new int[16];
        string[] folderNames = new string[16];
        int nf = 0;

        foreach (Renderer r in redo.GetComponentsInChildren<Renderer>(true))
        {
            Material m = r.sharedMaterial;
            if (m == null) continue;
            bool foliage = m.name == "P7_Foliage" || m.name == "P7_Distant" || m.name == "P7_DistantCold";
            if (!foliage) continue;

            Bounds b = r.bounds;
            // horizontal distance from origin to the closest point of the footprint (x/z plane)
            float cx = Mathf.Max(0f, Mathf.Abs(b.center.x) - b.extents.x);
            float cz = Mathf.Max(0f, Mathf.Abs(b.center.z) - b.extents.z);
            float nearest = Mathf.Sqrt(cx * cx + cz * cz);

            // classify by the folder the piece belongs to
            string folder = "-";
            Transform t = r.transform;
            while (t != null && t.parent != redo) t = t.parent;
            if (t != null)
            {
                folder = t.name;
                int idx = -1;
                for (int i = 0; i < nf; i++) if (folderNames[i] == folder) idx = i;
                if (idx < 0 && nf < 16) { folderNames[nf] = folder; idx = nf; nf++; }
            }

            bool over = nearest <= ArenaR && b.max.y > 3.0f;
            if (over)
            {
                overArena++;
                if (t != null)
                {
                    for (int i = 0; i < nf; i++) if (folderNames[i] == folder) perFolderOver[i]++;
                }
                int bin = Mathf.Clamp((int)(b.center.y / 2f), 0, 15);
                yBins[bin]++;
                if (b.center.y < minY) minY = b.center.y;
                if (b.center.y > maxY) maxY = b.center.y;
                if (rows.Count < 90)
                    rows.Add("  " + folder + "/" + r.name
                             + "  c=(" + F(b.center.x) + ", " + F(b.center.y) + ", " + F(b.center.z) + ")"
                             + "  size=(" + F(b.size.x) + ", " + F(b.size.y) + ", " + F(b.size.z) + ")"
                             + "  nearest=" + F(nearest));
            }
            else outside++;
        }

        sb.AppendLine("FOLIAGE (P7_Foliage/P7_Distant) renderers overhanging arena r<=14, above y3: "
                      + overArena + "   not overhanging: " + outside);
        sb.AppendLine("  per folder (overhanging):");
        for (int i = 0; i < nf; i++)
        {
            int c = 0;
            for (int j = 0; j < nf; j++) if (folderNames[j] == folderNames[i]) c = perFolderOver[j];
            sb.AppendLine("    " + folderNames[i] + " = " + c);
        }
        sb.AppendLine("  height histogram of overhanging pieces (2 m bins, bounds centre Y):");
        for (int i = 0; i < 16; i++)
            if (yBins[i] > 0) sb.AppendLine("    y " + (i * 2) + "-" + (i * 2 + 2) + " : " + yBins[i]);
        sb.AppendLine("  overhanging centre Y range: " + F(minY) + " .. " + F(maxY));
        sb.AppendLine();
        sb.AppendLine("OVERHANGING DETAIL (first 90):");
        foreach (var s in rows) sb.AppendLine(s);

        // ---- biggest canopy pieces overall, for the "artificial ceiling" read ----
        sb.AppendLine();
        sb.AppendLine("CANOPY FOLDER DETAIL:");
        var can = redo.Find("Canopy");
        if (can != null)
        {
            foreach (Transform c in can)
            {
                var r = c.GetComponent<Renderer>();
                if (r == null) continue;
                Bounds b = r.bounds;
                float hd = Mathf.Sqrt(b.center.x * b.center.x + b.center.z * b.center.z);
                sb.AppendLine("  " + c.name + " pos=(" + F(c.localPosition.x) + ", " + F(c.localPosition.y)
                              + ", " + F(c.localPosition.z) + ") scale=" + F(c.localScale.x)
                              + " mesh=" + (c.GetComponent<MeshFilter>() != null
                                            ? c.GetComponent<MeshFilter>().sharedMesh.name : "?")
                              + " mat=" + r.sharedMaterial.name
                              + " bcenter=(" + F(b.center.x) + ", " + F(b.center.y) + ", " + F(b.center.z) + ")"
                              + " bsize=(" + F(b.size.x) + ", " + F(b.size.y) + ", " + F(b.size.z) + ")"
                              + " hDist=" + F(hd));
            }
        }

        string report = sb.ToString();
        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        File.WriteAllText(Path.Combine(projRoot, ".Aura", "Automation", "Level01CanopyProbe.txt"), report);
        Debug.Log("[L01CanopyProbe]\n" + report);
        return report;
    }
}
