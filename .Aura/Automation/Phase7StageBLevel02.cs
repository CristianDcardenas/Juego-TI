using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Phase 7 Stage B - Level02_CorruptedRuins environment visual swap.
//
// Scope: renderers under LevelRoot/Environment and LevelRoot/FutureGameplayMarkers only.
// LevelRoot/Player (weapon) and a LevelRoot/Portal (if present) are Stage D and are skipped.
//
// Two independent passes:
//   1. MATERIAL swap  - Graybox_* -> calibrated P7_*; nothing else about the renderer changes.
//   2. MESH swap      - the built-in Cube's 0..1-per-face UVs put ONE 256px tile across an entire
//                       face, so a 40 m floor runs at 6.4 px/m and a 15 m wall at 17 px/m. Each
//                       replacement is a SHARP unit cube (1x1x1, centred) identical in extent to the
//                       primitive, so the authored transform, the BoxCollider and the baked NavMesh
//                       are all untouched - only the mesh reference changes. Per-face unwrap at 2 m
//                       per tile.
//
// Mesh swaps are applied only to renderers whose swapped material actually carries a base map
// (P7_RuinsGround / P7_RuinsStone / P7_RuinsDark). A flat-colour P7 material (the corruption pair,
// P7_Marker's absence) is UV-independent, so those renderers are left on their existing mesh.
public static class Phase7StageBLevel02
{
    const string ScenePath = "Assets/Scenes/Level02_CorruptedRuins.unity";

    // Graybox material -> calibrated P7 replacement.
    // Graybox_Marker is deliberately absent: it has no P7 counterpart and the stripe is a gameplay
    // reservation marker, so it is left byte-identical rather than approximated.
    // Graybox_Rock is absent because Level02 uses no Graybox_Rock at all (its rubble runs on
    // Graybox_RuinsDarkStone) - listed as an unused map entry in the report to prove that is checked.
    static readonly Dictionary<string, string> Map = new Dictionary<string, string>
    {
        { "Graybox_RuinsGround",      "P7_RuinsGround"      },
        { "Graybox_RuinsStone",       "P7_RuinsStone"       },
        { "Graybox_RuinsDarkStone",   "P7_RuinsDark"        },
        { "Graybox_CorruptionCyan",   "P7_CorruptionCyan"   },
        { "Graybox_CorruptionViolet", "P7_CorruptionViolet" },
        { "Graybox_Rock",             "P7_Rock"             },
    };

    static readonly Dictionary<string, string> MeshMap = BuildMeshMap();

    static Dictionary<string, string> BuildMeshMap()
    {
        var d = new Dictionary<string, string>
        {
            // Shared with Level01 - identical sizes, already-verified meshes.
            { "Environment/Ground/ArenaGround_40x40m",   "P7_Swap_Ground"     },
            { "Environment/Boundaries/Boundary_N",       "P7_Swap_WallLongX"  },
            { "Environment/Boundaries/Boundary_S",       "P7_Swap_WallLongX"  },
            { "Environment/Boundaries/Boundary_W",       "P7_Swap_WallLongZ"  },
            { "Environment/Boundaries/Boundary_E",       "P7_Swap_WallLongZ"  },
            // Level02-only geometry.
            { "Environment/CourtyardPaving/CentralCourtInset", "P7_Swap_L02_CourtInset"     },
            { "Environment/BrokenWalls/NorthWall_W",           "P7_Swap_L02_WallNorthW"     },
            { "Environment/BrokenWalls/NorthBrokenWing",       "P7_Swap_L02_WallNorthWing"  },
            { "Environment/BrokenWalls/EastWall_N",            "P7_Swap_L02_WallEastN"      },
            { "Environment/BrokenWalls/WestWall_S",            "P7_Swap_L02_WallWestS"      },
            { "Environment/BrokenWalls/InteriorBrokenScreen",  "P7_Swap_L02_ScreenInterior" },
            { "Environment/PillarsAndFragments/BrokenLintel",  "P7_Swap_L02_Lintel"         },
            { "Environment/LowCover/Cover_WestSarcophagus",    "P7_Swap_L02_CoverWest"      },
            { "Environment/LowCover/Cover_EastBrokenWall",     "P7_Swap_L02_CoverEast"      },
            { "Environment/LowCover/Cover_NorthRubbleBlock",   "P7_Swap_L02_CoverNorth"     },
            { "Environment/LowCover/Cover_WestRubbleBlock",    "P7_Swap_L02_CoverWestRubble"},
            // Reservation marker for the future-expansion portal.
            { "FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY/PortalReservationPad",  "P7_Swap_L02_PortalPad" },
            { "FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY/ReservedFrame_Left",    "P7_Swap_L02_FrameLeg"  },
            { "FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY/ReservedFrame_Right",   "P7_Swap_L02_FrameLeg"  },
            { "FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY/ReservedFrame_Top",     "P7_Swap_L02_FrameTop"  },
        };
        for (int i = 0; i < 6; i++) d["Environment/CourtyardPaving/ProcessionalStep_" + i] = "P7_Swap_L02_Step";
        for (int i = 0; i < 6; i++) d["Environment/PillarsAndFragments/Pillar_" + i + "/Plinth"] = "P7_Swap_L02_Plinth";
        // Pillar_2 is a broken stub with no capital (probe line 27).
        foreach (int i in new[] { 0, 1, 3, 4, 5 }) d["Environment/PillarsAndFragments/Pillar_" + i + "/Capital"] = "P7_Swap_L02_Capital";
        return d;
    }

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

        sb.AppendLine((apply ? "APPLY" : "PREVIEW") + " - Level02 environment swap (materials + swap meshes)");
        sb.AppendLine("scene: " + scene.path);

        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string bdir = Path.Combine(projRoot, ".Aura", "Automation", "Backup");

        if (apply)
        {
            Directory.CreateDirectory(bdir);
            // Scene revert point.
            string dst = Path.Combine(bdir, "Level02_CorruptedRuins.pre_stageB.unity");
            string src = Path.Combine(projRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(dst)) { File.Copy(src, dst, false); sb.AppendLine("scene backup written: " + dst); }
            else sb.AppendLine("scene backup already present: " + dst);
            // Phase7Probe.Execute() OVERWRITES Phase7Probe_Level02_CorruptedRuins.txt, so preserve the
            // pre-swap reference before the post-swap probe runs.
            string pDst = Path.Combine(bdir, "Phase7Probe_Level02_CorruptedRuins.pre_stageB.txt");
            string pSrc = Path.Combine(projRoot, ".Aura", "Automation", "Phase7Probe_Level02_CorruptedRuins.txt");
            if (File.Exists(pSrc) && !File.Exists(pDst)) { File.Copy(pSrc, pDst, false); sb.AppendLine("probe reference backup written: " + pDst); }
        }

        var rootGo = GameObject.Find("LevelRoot");
        if (rootGo == null) return "ABORT: LevelRoot not found in the active scene";
        var root = rootGo.transform;

        int renderers = 0, skippedRoots = 0, alreadyP7 = 0, unmapped = 0, changed = 0;
        int meshSwapped = 0, meshNotFound = 0;
        var byPair = new Dictionary<string, int>();
        var byUnmapped = new Dictionary<string, int>();
        var meshPlan = new List<string>();
        var errors = new List<string>();
        var meshMatched = new HashSet<string>();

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
                meshMatched.Add(rel);
                if (meshNotFound == 0) { /* keep counting independently */ }
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null)
                {
                    meshNotFound++;
                    errors.Add("no MeshFilter/mesh on " + rel + " (wanted " + swapName + ")");
                }
                else
                {
                    var dstMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Game/Models/Phase7/" + swapName + ".asset");
                    if (dstMesh == null) { meshNotFound++; errors.Add("missing swap mesh asset " + swapName); }
                    else
                    {
                        // Prove the replacement occupies the same local box as the primitive it replaces.
                        Vector3 ob = mf.sharedMesh.bounds.size, nb = dstMesh.bounds.size;
                        float d = Mathf.Max(Mathf.Abs(ob.x - nb.x), Mathf.Max(Mathf.Abs(ob.y - nb.y), Mathf.Abs(ob.z - nb.z)));
                        meshPlan.Add("  " + Pad(rel, 66) + Pad(mf.sharedMesh.name + " " + V(ob), 24) + " -> " + Pad(swapName, 28) + V(nb)
                                     + (d > 1e-3f ? "   << BOUNDS DIFFER " + d.ToString("F5") : "   [bounds ok]"));
                        if (d > 1e-3f) { meshNotFound++; errors.Add("bounds mismatch on " + rel); }
                        else { if (apply) mf.sharedMesh = dstMesh; meshSwapped++; }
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
        foreach (var kv in byPair) sb.AppendLine("  " + Pad(kv.Key, 46) + kv.Value);
        if (meshPlan.Count > 0)
        {
            sb.AppendLine("-- mesh swaps --");
            foreach (var m in meshPlan) sb.AppendLine(m);
        }
        if (byUnmapped.Count > 0)
        {
            sb.AppendLine("-- left unchanged --");
            foreach (var kv in byUnmapped) sb.AppendLine("  " + Pad(kv.Key, 46) + kv.Value);
        }

        // Any planned entry that never matched a renderer is a stale path and must be visible, not silent.
        var strayMesh = new List<string>();
        foreach (var k in MeshMap.Keys) if (!meshMatched.Contains(k)) strayMesh.Add(k);
        if (strayMesh.Count > 0)
        {
            sb.AppendLine("-- mesh map entries that matched no renderer (" + strayMesh.Count + ") --");
            foreach (var k in strayMesh) sb.AppendLine("  " + k);
        }
        var strayMat = new List<string>();
        foreach (var k in Map.Keys)
        {
            bool used = false;
            foreach (var kv in byPair) if (kv.Key.StartsWith(k + " -> ")) { used = true; break; }
            if (!used) strayMat.Add(k);
        }
        if (strayMat.Count > 0)
        {
            sb.AppendLine("-- material map entries unused on this scene (" + strayMat.Count + ") --");
            foreach (var k in strayMat) sb.AppendLine("  " + k);
        }

        if (errors.Count > 0)
        {
            sb.AppendLine("-- ERRORS --");
            foreach (var e in errors) sb.AppendLine("  " + e);
        }
        else sb.AppendLine("-- ERRORS -- none --");

        if (apply)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            sb.AppendLine("scene marked dirty (not saved yet)");
        }

        string report = sb.ToString();
        Debug.Log("[StageB-L02]\n" + report);
        if (apply)
        {
            string outPath = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".Aura", "Automation", "Phase7StageB_Level02.txt"));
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
