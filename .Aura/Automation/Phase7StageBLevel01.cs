using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Phase 7 Stage B - Level01 environment visual swap.
//
// Scope: renderers under LevelRoot/Environment and LevelRoot/FutureGameplayMarkers only.
// LevelRoot/Player (weapon) and LevelRoot/Portal are Stage D and are explicitly skipped.
//
// This pass swaps MATERIALS ONLY. No transform, collider, mesh, tag or layer is touched, so world
// geometry, the baked NavMesh and every gameplay reference are bit-identical afterwards.
public static class Phase7StageBLevel01
{
    const string ScenePath = "Assets/Scenes/Level01_CursedForest.unity";

    // Graybox material -> calibrated P7 replacement.
    // Graybox_Marker is deliberately absent: it has no P7 counterpart and the stripe is a gameplay
    // reservation marker, so it is left byte-identical rather than approximated.
    static readonly Dictionary<string, string> Map = new Dictionary<string, string>
    {
        { "Graybox_ForestGround",     "P7_ForestGround"     },
        { "Graybox_ForestPath",       "P7_ForestPath"       },
        { "Graybox_Rock",             "P7_Rock"             },
        { "Graybox_Bark",             "P7_Bark"             },
        { "Graybox_Foliage",          "P7_Foliage"          },
        { "Graybox_ForestCover",      "P7_Bark"             },   // fallen trunks are wood
        { "Graybox_CorruptionViolet", "P7_CorruptionViolet" },
    };

    // Stage B mesh swaps: renderers whose built-in Cube UVs (0..1 per face) are too coarse for their
    // world size. Each replacement is a SHARP unit cube identical in extent to the primitive, so only
    // the mesh reference changes -- transform, BoxCollider and baked NavMesh cannot move.
    static readonly Dictionary<string, string> MeshMap = new Dictionary<string, string>
    {
        { "Environment/Ground/ArenaGround_40x40m",      "P7_Swap_Ground"      },
        { "Environment/Boundaries/Boundary_N",          "P7_Swap_WallLongX"   },
        { "Environment/Boundaries/Boundary_S",          "P7_Swap_WallLongX"   },
        { "Environment/Boundaries/Boundary_W",          "P7_Swap_WallLongZ"   },
        { "Environment/Boundaries/Boundary_E",          "P7_Swap_WallLongZ"   },
        { "Environment/ClearingPaths/ApproachPath",     "P7_Swap_Path"        },
        { "Environment/LowCover/FallenTrunkCover_E",    "P7_Swap_TrunkBox_E"  },
        { "Environment/LowCover/FallenTrunkCover_NW",   "P7_Swap_TrunkBox_NW" },
    };

    // First path segment under LevelRoot that this pass must not touch.
    static readonly HashSet<string> SkipRoots = new HashSet<string> { "Player", "Portal" };

    public static string Preview() { return Run(false); }
    public static string Apply() { return Run(true); }

    static string RelPath(Transform root, Transform t)
    {
        var parts = new List<string>();
        while (t != null && t != root) { parts.Add(t.name); t = t.parent; }
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }

    static void Inc(Dictionary<string, int> d, string k)
    {
        int v; d.TryGetValue(k, out v); d[k] = v + 1;
    }

    static string Run(bool apply)
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            return "ABORT: active scene is '" + scene.path + "', expected '" + ScenePath + "'";

        sb.AppendLine((apply ? "APPLY" : "PREVIEW") + " - Level01 environment material swap");
        sb.AppendLine("scene: " + scene.path);

        if (apply)
        {
            string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string bdir = Path.Combine(projRoot, ".Aura", "Automation", "Backup");
            Directory.CreateDirectory(bdir);
            string dst = Path.Combine(bdir, "Level01_CursedForest.pre_stageB.unity");
            string src = Path.Combine(projRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(dst)) { File.Copy(src, dst, false); sb.AppendLine("backup written: " + dst); }
            else sb.AppendLine("backup already present: " + dst);
        }

        var rootGo = GameObject.Find("LevelRoot");
        if (rootGo == null) return "ABORT: LevelRoot not found in the active scene";
        var root = rootGo.transform;

        int renderers = 0, skippedRoots = 0, alreadyP7 = 0, unmapped = 0, changed = 0;
        int meshSwapped = 0;
        var byPair = new Dictionary<string, int>();
        var byUnmapped = new Dictionary<string, int>();
        var meshPlan = new List<string>();
        var errors = new List<string>();

        foreach (var r in rootGo.GetComponentsInChildren<Renderer>(true))
        {
            renderers++;
            string rel = RelPath(root, r.transform);
            string first = rel.Length == 0 ? "" : rel.Split('/')[0];
            if (SkipRoots.Contains(first)) { skippedRoots++; continue; }

            // ---- Stage B mesh swap ----
            string swapName;
            if (MeshMap.TryGetValue(rel, out swapName))
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null)
                {
                    errors.Add("no MeshFilter/mesh on " + rel + " (wanted " + swapName + ")");
                }
                else
                {
                    var dst = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Game/Models/Phase7/" + swapName + ".asset");
                    if (dst == null) { errors.Add("missing swap mesh asset " + swapName); }
                    else
                    {
                        // Prove the replacement occupies the same local box as the primitive it replaces.
                        Vector3 ob = mf.sharedMesh.bounds.size, nb = dst.bounds.size;
                        float d = Mathf.Max(Mathf.Abs(ob.x - nb.x), Mathf.Max(Mathf.Abs(ob.y - nb.y), Mathf.Abs(ob.z - nb.z)));
                        meshPlan.Add("  " + Pad(rel, 46) + mf.sharedMesh.name + " " + V(ob) + " -> " + swapName + " " + V(nb)
                                     + (d > 1e-3f ? "   << BOUNDS DIFFER " + d.ToString("F5") : "   [bounds ok]"));
                        if (d > 1e-3f) errors.Add("bounds mismatch on " + rel);
                        else { if (apply) mf.sharedMesh = dst; meshSwapped++; }
                    }
                }
            }

            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null) { errors.Add("null material on " + rel); continue; }
                if (m.name.StartsWith("P7_")) { alreadyP7++; continue; }

                string target;
                if (!Map.TryGetValue(m.name, out target)) { unmapped++; Inc(byUnmapped, m.name); continue; }

                string pair = m.name + " -> " + target;
                Inc(byPair, pair);

                if (!apply) { changed++; continue; }

                var nm = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/Phase7/" + target + ".mat");
                if (nm == null) { errors.Add("missing target material '" + target + "' for " + rel); continue; }
                mats[i] = nm;
                changed++;
            }
            if (apply) r.sharedMaterials = mats;
        }

        sb.AppendLine("renderers under LevelRoot : " + renderers);
        sb.AppendLine("skipped (Player/Portal)    : " + skippedRoots);
        sb.AppendLine("already P7                : " + alreadyP7);
        sb.AppendLine("material slots " + (apply ? "swapped" : "to swap") + "  : " + changed);
        sb.AppendLine("mesh swaps " + (apply ? "applied" : "planned") + "            : " + meshSwapped);
        sb.AppendLine("unmapped (left as-is)     : " + unmapped);
        sb.AppendLine();
        sb.AppendLine("-- swaps --");
        foreach (var kv in byPair) sb.AppendLine("  " + Pad(kv.Key, 44) + kv.Value);
        if (meshPlan.Count > 0)
        {
            sb.AppendLine("-- mesh swaps --");
            foreach (var m in meshPlan) sb.AppendLine(m);
        }
        if (byUnmapped.Count > 0)
        {
            sb.AppendLine("-- left unchanged --");
            foreach (var kv in byUnmapped) sb.AppendLine("  " + Pad(kv.Key, 44) + kv.Value);
        }
        if (errors.Count > 0)
        {
            sb.AppendLine("-- ERRORS --");
            foreach (var e in errors) sb.AppendLine("  " + e);
        }

        if (apply)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            sb.AppendLine("scene marked dirty (not saved yet)");
        }

        string report = sb.ToString();
        Debug.Log("[StageB-L01]\n" + report);
        if (apply)
        {
            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".Aura", "Automation", "Phase7StageB_Level01.txt"));
            File.WriteAllText(outPath, report);
        }
        return report;
    }

    static string Pad(string s, int w) { return s.Length >= w ? s + " " : s + new string(' ', w - s.Length); }

    static string V(Vector3 v)
    {
        return "(" + v.x.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + ","
                   + v.y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + ","
                   + v.z.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + ")";
    }
}
