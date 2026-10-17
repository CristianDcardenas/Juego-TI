using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Level02 art pass - FINAL ART DIRECTION: ancient corrupted dark-fantasy ruins.
//
// SURGICAL BY DESIGN. It does not touch gameplay:
//   * Player, WaveManager, EnemySpawns, PlayerSpawn, Lighting, DayNightCycle, GameSession, NavMesh
//     are never modified
//   * no collider is added anywhere, and the environment collider count is asserted unchanged
//   * no material asset is created or edited; only the existing calibrated P7_* set is used
//   * all new geometry lives under LevelRoot/Environment/VisualRuins and carries no collider
//   * the NavMesh is never rebaked
//
// Two stages:
//   STAGE B (materials + UV-correct swap meshes) - the live scene is still the PRE-StageB file, so the
//     calibrated P7_* materials and the 2 m-per-tile swap meshes have to be applied first. This part is
//     idempotent: anything already on a P7_ material is counted and skipped.
//   STAGE C (VisualRuins) - the ruin architecture: the world plain beyond the walls, a disguise band
//     of broken masonry standing outside the boundary, the monumental corrupted gate, three secondary
//     landmarks, layered background depth, ground composition, restrained corruption and dead trees.
//
// Composition contract (this is what makes the level stop reading as a square arena):
//   * the PLAYABLE 40x40 stays clear; nothing tall is placed inside it
//   * verticality inside the arena is achieved by STACKING broken masonry on top of the existing
//     collidable walls and columns, which the player can never reach
//   * everything else is outside the boundary walls, where the player cannot walk into it
public static class Level02ArtPass
{
    const string ScenePath = "Assets/Scenes/Level02_CorruptedRuins.unity";
    const string L02Dir = "Assets/Game/Models/Level02Art/";
    const string P7ModelDir = "Assets/Game/Models/Phase7/";
    const string MatDir = "Assets/Game/Materials/Phase7/";
    const string DoneFlagRel = ".Aura/Automation/Level02ArtPass.done";
    const string ReportRel = ".Aura/Automation/Level02ArtPass.txt";
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;

    // ------------------------------------------------------------------ deterministic RNG
    sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = (uint)(seed * 747796405u + 2891336453u); if (s == 0u) s = 2463534242u; }
        public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFFu) / 16777216f; }
        public float Range(float a, float b) { return a + (b - a) * Next(); }
    }

    // ------------------------------------------------------------------ caches / state
    static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
    static readonly Dictionary<string, Mesh> l02Cache = new Dictionary<string, Mesh>();
    static readonly Dictionary<string, Mesh> p7Cache = new Dictionary<string, Mesh>();
    static readonly List<string> problems = new List<string>();
    static readonly StringBuilder notes = new StringBuilder();
    static Transform ruins;
    static int spawned;

    // Gameplay anchors decoration must stay clear of (x, z).
    static readonly Vector2[] KeepClear =
    {
        new Vector2(0f, -13f),       // PlayerSpawn / Player
        new Vector2(-16.75f, 12f),   // EnemySpawn_1
        new Vector2(0f, 16f),        // EnemySpawn_2
        new Vector2(15f, 10f),       // EnemySpawn_3
        new Vector2(-16f, -3f),      // EnemySpawn_4
        new Vector2(12f, 15f),       // reserved portal pad
    };

    // ------------------------------------------------------------------ lookups

    static Material M(string n)
    {
        Material m;
        if (matCache.TryGetValue(n, out m)) return m;
        m = AssetDatabase.LoadAssetAtPath<Material>(MatDir + n + ".mat");
        if (m == null) problems.Add("missing material " + n);
        matCache[n] = m;
        return m;
    }

    static Mesh L02(string n)
    {
        Mesh m;
        if (l02Cache.TryGetValue(n, out m)) return m;
        m = AssetDatabase.LoadAssetAtPath<Mesh>(L02Dir + n + ".asset");
        if (m == null) problems.Add("missing Level02Art mesh " + n);
        l02Cache[n] = m;
        return m;
    }

    static Mesh P7(string n)
    {
        Mesh m;
        if (p7Cache.TryGetValue(n, out m)) return m;
        m = AssetDatabase.LoadAssetAtPath<Mesh>(P7ModelDir + n + ".asset");
        if (m == null) problems.Add("missing Phase7 mesh " + n);
        p7Cache[n] = m;
        return m;
    }

    static int Hash(string s)
    {
        int h = 17;
        for (int i = 0; i < s.Length; i++) h = h * 31 + s[i];
        return h & 0x7FFFFFFF;
    }

    static void Note(string s) { notes.AppendLine(s); }

    // ------------------------------------------------------------------ construction

    // L02 = new Level02 ruin kit; otherwise a Phase7 mesh (which lives in the Phase7 model folder).
    static GameObject Spawn(string folder, string name, Vector3 pos, float yaw, Vector3 scale,
                            string mesh, bool l02, string mat)
    {
        var parent = Folder(folder);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = scale;
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = l02 ? L02(mesh) : P7(mesh);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = M(mat);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        mr.receiveShadows = true;
        spawned++;
        return go;
    }

    static Transform Folder(string name)
    {
        var t = ruins.Find(name);
        if (t != null) return t;
        var go = new GameObject(name);
        go.transform.SetParent(ruins, false);
        return go.transform;
    }

    static bool Clear(Vector2 p, float r)
    {
        for (int i = 0; i < KeepClear.Length; i++)
            if ((KeepClear[i] - p).sqrMagnitude < r * r) return false;
        return true;
    }

    // ================================================================== entry points

    public static string Execute()
    {
        if (File.Exists(DoneFlagRel))
            return "REFUSED: already applied (" + DoneFlagRel + " present). Use Rebuild to iterate, or Revert to undo.";
        return Run(true);
    }

    public static string Rebuild()
    {
        if (!File.Exists(DoneFlagRel))
            return "REFUSED: nothing applied yet. Use Execute first.";
        return Run(false);
    }

    public static string Revert()
    {
        if (EditorApplication.isPlaying) return "ABORT: exit Play Mode first.";
        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string backup = Path.Combine(projRoot, ".Aura", "Automation", "Backup", "Level02_CorruptedRuins.pre_artpass.unity");
        if (!File.Exists(backup)) return "ABORT: no pre_artpass backup at " + backup;
        string live = Path.Combine(projRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar));
        File.Copy(backup, live, true);
        if (File.Exists(DoneFlagRel)) File.Delete(DoneFlagRel);
        AssetDatabase.ImportAsset(ScenePath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.Refresh();
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        return "reverted to the pre-artpass scene; flag cleared.";
    }

    // ================================================================== main

    static string Run(bool firstTime)
    {
        problems.Clear();
        notes.Length = 0;
        matCache.Clear(); l02Cache.Clear(); p7Cache.Clear();
        spawned = 0;

        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath) return "ABORT: active scene is '" + scene.path + "', expected '" + ScenePath + "'";
        if (EditorApplication.isPlaying) return "ABORT: exit Play Mode first.";

        var rootGo = GameObject.Find("LevelRoot");
        if (rootGo == null) return "ABORT: LevelRoot not found";
        var root = rootGo.transform;
        var env = root.Find("Environment");
        if (env == null) return "ABORT: LevelRoot/Environment not found";

        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string backupDir = Path.Combine(projRoot, ".Aura", "Automation", "Backup");
        string backupPath = Path.Combine(backupDir, "Level02_CorruptedRuins.pre_artpass.unity");

        if (firstTime)
        {
            Directory.CreateDirectory(backupDir);
            if (!File.Exists(backupPath))
            {
                File.Copy(Path.Combine(projRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar)), backupPath, false);
                Note("scene backup written: " + backupPath);
            }
            else Note("scene backup already present: " + backupPath);
        }

        // ------------------------------------------------------------- BEFORE census
        int envColsBefore = env.GetComponentsInChildren<Collider>(true).Length;
        int envRendBefore = env.GetComponentsInChildren<Renderer>(true).Length;

        // The VisualRuins layer is the only thing this pass rebuilds, so its renderers are excluded
        // from the "nothing outside VisualRuins changed" comparison.
        int outsideBefore = 0;
        foreach (var r in env.GetComponentsInChildren<Renderer>(true))
            if (!UnderVisualRuins(env, r.transform)) outsideBefore++;

        // ------------------------------------------------------------- STAGE B
        string stageB = StageB(root, env);

        // ------------------------------------------------------------- STAGE C
        var old = env.Find("VisualRuins");
        if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);

        var ruinsGo = new GameObject("VisualRuins");
        ruinsGo.transform.SetParent(env, false);
        ruins = ruinsGo.transform;

        BuildWorld();
        BuildEdgeBand();
        BuildGate();
        BuildInteriorHeight();
        BuildLandmarks();
        BuildBackground();
        BuildGroundDetail();
        BuildCorruption();
        BuildOrganic();

        // ------------------------------------------------------------- AFTER census / invariants
        int visualCols = ruinsGo.GetComponentsInChildren<Collider>(true).Length;
        int visualRend = ruinsGo.GetComponentsInChildren<Renderer>(true).Length;
        int envColsAfter = env.GetComponentsInChildren<Collider>(true).Length;
        int envRendAfter = env.GetComponentsInChildren<Renderer>(true).Length;
        int outsideAfter = 0;
        foreach (var r in env.GetComponentsInChildren<Renderer>(true))
            if (!UnderVisualRuins(env, r.transform)) outsideAfter++;

        if (visualCols != 0) problems.Add("VisualRuins owns " + visualCols + " colliders (must be 0)");
        if (envColsAfter != envColsBefore)
            problems.Add("environment collider count changed: " + envColsBefore + " -> " + envColsAfter);
        if (outsideAfter != outsideBefore)
            problems.Add("renderers outside VisualRuins changed: " + outsideBefore + " -> " + outsideAfter);

        // Every material must be an existing P7_ asset; none created, none edited.
        var matsUsed = new Dictionary<string, int>();
        int nullMats = 0, missingMeshes = 0;
        foreach (var r in ruinsGo.GetComponentsInChildren<Renderer>(true))
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) missingMeshes++;
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) { nullMats++; continue; }
                int c; matsUsed.TryGetValue(m.name, out c); matsUsed[m.name] = c + 1;
                if (!m.name.StartsWith("P7_")) problems.Add("non-P7 material on " + r.name + ": " + m.name);
                if (!AssetDatabase.Contains(m)) problems.Add("material is not a project asset: " + m.name);
            }
        }
        if (nullMats != 0) problems.Add(nullMats + " null material slots under VisualRuins");
        if (missingMeshes != 0) problems.Add(missingMeshes + " renderers with no mesh under VisualRuins");

        // ------------------------------------------------------------- report
        var sb = new StringBuilder();
        sb.AppendLine("APPLY - Level02 art pass (ancient corrupted dark-fantasy ruins)");
        sb.AppendLine("scene: " + scene.path);
        sb.AppendLine();
        sb.AppendLine("STAGE B (materials + UV-correct swap meshes)");
        sb.Append(stageB);
        sb.AppendLine();
        sb.AppendLine("STAGE C (VisualRuins)");
        sb.AppendLine("spawned objects                : " + spawned);
        sb.AppendLine("VisualRuins renderers          : " + visualRend);
        sb.AppendLine("VisualRuins colliders          : " + visualCols + "   (contract: 0)");
        sb.AppendLine("environment renderers          : " + envRendBefore + " -> " + envRendAfter
                      + "   (outside VisualRuins " + outsideBefore + " -> " + outsideAfter + ")");
        sb.AppendLine("environment colliders          : " + envColsBefore + " -> " + envColsAfter + "   (must be equal)");
        sb.AppendLine("materials used (" + matsUsed.Count + "), all existing P7_ assets:");
        var matNames = new List<string>(matsUsed.Keys); matNames.Sort(string.CompareOrdinal);
        foreach (var n in matNames) sb.AppendLine("    " + Pad(n, 26) + matsUsed[n]);
        sb.AppendLine();
        sb.AppendLine(notes.ToString());
        sb.AppendLine("--- CHECKS ---");
        if (problems.Count == 0) sb.AppendLine("  no problems detected");
        else foreach (var p in problems) sb.AppendLine("  PROBLEM " + p);

        bool ok = problems.Count == 0;

        if (ok)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            bool saved = EditorSceneManager.SaveScene(scene);
            sb.AppendLine("scene saved: " + saved);
            if (firstTime) File.WriteAllText(DoneFlagRel, "applied\r\n");
        }
        else sb.AppendLine("scene NOT saved (problems above)");

        string report = sb.ToString();
        Debug.Log("[L02ArtPass]\n" + report);
        File.WriteAllText(Path.Combine(projRoot, ReportRel), report);
        return report;
    }

    static bool UnderVisualRuins(Transform env, Transform t)
    {
        while (t != null && t != env)
        {
            if (t.name == "VisualRuins") return true;
            t = t.parent;
        }
        return false;
    }

    // ================================================================== STAGE B

    static readonly Dictionary<string, string> MatMap = new Dictionary<string, string>
    {
        { "Graybox_RuinsGround",      "P7_RuinsGround"      },
        { "Graybox_RuinsStone",       "P7_RuinsStone"       },
        { "Graybox_RuinsDarkStone",   "P7_RuinsDark"        },
        { "Graybox_CorruptionCyan",   "P7_CorruptionCyan"   },
        { "Graybox_CorruptionViolet", "P7_CorruptionViolet" },
        { "Graybox_Rock",             "P7_Rock"             },
    };

    static string StageB(Transform root, Transform env)
    {
        var sb = new StringBuilder();
        var meshMap = new Dictionary<string, string>
        {
            { "Environment/Ground/ArenaGround_40x40m",   "P7_Swap_Ground"    },
            { "Environment/Boundaries/Boundary_N",       "P7_Swap_WallLongX" },
            { "Environment/Boundaries/Boundary_S",       "P7_Swap_WallLongX" },
            { "Environment/Boundaries/Boundary_W",       "P7_Swap_WallLongZ" },
            { "Environment/Boundaries/Boundary_E",       "P7_Swap_WallLongZ" },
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
            { "FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY/PortalReservationPad", "P7_Swap_L02_PortalPad" },
            { "FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY/ReservedFrame_Left",  "P7_Swap_L02_FrameLeg"  },
            { "FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY/ReservedFrame_Right", "P7_Swap_L02_FrameLeg"  },
            { "FutureGameplayMarkers/FuturePortalLocation_NO_FUNCTIONALITY/ReservedFrame_Top",   "P7_Swap_L02_FrameTop"  },
        };
        for (int i = 0; i < 6; i++) meshMap["Environment/CourtyardPaving/ProcessionalStep_" + i] = "P7_Swap_L02_Step";
        for (int i = 0; i < 6; i++) meshMap["Environment/PillarsAndFragments/Pillar_" + i + "/Plinth"] = "P7_Swap_L02_Plinth";
        foreach (int i in new[] { 0, 1, 3, 4, 5 }) meshMap["Environment/PillarsAndFragments/Pillar_" + i + "/Capital"] = "P7_Swap_L02_Capital";

        int mats = 0, meshes = 0, alreadyP7 = 0, unmapped = 0;
        var unmappedNames = new Dictionary<string, int>();

        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            string rel = RelPath(root, r.transform);
            if (rel.Length == 0) continue;
            string firstSeg = rel.Split('/')[0];
            // Player (weapon) is Stage D. VisualRuins is authored by Stage C.
            if (firstSeg == "Player" || firstSeg == "Portal" || firstSeg == "VisualRuins") continue;

            string swapName;
            if (meshMap.TryGetValue(rel, out swapName))
            {
                var mf = r.GetComponent<MeshFilter>();
                var dst = AssetDatabase.LoadAssetAtPath<Mesh>(P7ModelDir + swapName + ".asset");
                if (mf == null || mf.sharedMesh == null || dst == null)
                    problems.Add("StageB mesh swap failed on " + rel);
                else if (mf.sharedMesh != dst) { mf.sharedMesh = dst; meshes++; }
            }

            var slots = r.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
            {
                var m = slots[i];
                if (m == null) { problems.Add("null material on " + rel); continue; }
                if (m.name.StartsWith("P7_")) { alreadyP7++; continue; }
                string target;
                if (!MatMap.TryGetValue(m.name, out target))
                {
                    unmapped++;
                    int c; unmappedNames.TryGetValue(m.name, out c); unmappedNames[m.name] = c + 1;
                    continue;
                }
                var nm = AssetDatabase.LoadAssetAtPath<Material>(MatDir + target + ".mat");
                if (nm == null) { problems.Add("missing target material " + target + " for " + rel); continue; }
                slots[i] = nm; mats++;
            }
            r.sharedMaterials = slots;
        }

        sb.AppendLine("  material slots swapped : " + mats + "   already P7: " + alreadyP7);
        sb.AppendLine("  mesh swaps applied     : " + meshes);
        sb.AppendLine("  unmapped (left as-is)  : " + unmapped);
        foreach (var kv in unmappedNames) sb.AppendLine("      " + kv.Key + " x" + kv.Value);
        return sb.ToString();
    }

    static string RelPath(Transform root, Transform t)
    {
        var parts = new List<string>();
        while (t != null && t != root) { parts.Add(t.name); t = t.parent; }
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }

    // ================================================================== STAGE C sections

    // ---- the world beyond the walls, and the base ruin band that disguises the boundary
    static void BuildWorld()
    {
        var rng = new Rng(90210);
        Spawn("World", "WorldPlain", new Vector3(0f, 0f, 0f), 0f, Vector3.one,
              "L02A_GroundPlane", true, "P7_RuinsGround");
        Note("world plain: 280 m polar grid, flat under the arena, rolling beyond 42 m");

        // Scattered rock masses out on the plain, so the horizon is not a clean line.
        for (int i = 0; i < 16; i++)
        {
            float a = (float)i / 16f * Mathf.PI * 2f + rng.Range(-.14f, .14f);
            float r = rng.Range(30f, 44f);
            var pos = new Vector3(Mathf.Cos(a) * r, rng.Range(-.6f, 0f), Mathf.Sin(a) * r);
            string mesh = (i % 3 == 0) ? "P7_Outcrop" : (i % 3 == 1 ? "P7_Rock_A" : "P7_Rock_B");
            string mat = (i % 4 == 0) ? "P7_Distant" : "P7_Rock";
            float s = rng.Range(2.2f, 5.4f);
            Spawn("World", "PlainRock_" + i.ToString("00"), pos, rng.Range(0f, 360f),
                  new Vector3(s * rng.Range(.8f, 1.5f), s * rng.Range(.5f, 1.1f), s * rng.Range(.8f, 1.5f)),
                  mesh, false, mat);
        }
    }

    // ---- broken masonry standing OUTSIDE the boundary walls, so the 1.6 m parapet never reads as a box
    static void BuildEdgeBand()
    {
        var rng = new Rng(4242);

        // North (behind the monumental gate; deliberately lower than the gate so it stays dominant)
        Spawn("EdgeRuins", "Edge_N_Wall_A", new Vector3(-14.5f, 0f, 22.4f), 6f, new Vector3(1f, 1f, 1f),
              "L02A_RuinWall_A", true, "P7_RuinsDark");
        Spawn("EdgeRuins", "Edge_N_Wall_B", new Vector3(-4.5f, 0f, 23.0f), -8f, new Vector3(.95f, .92f, 1f),
              "L02A_RuinWall_B", true, "P7_RuinsStone");
        Spawn("EdgeRuins", "Edge_N_Wall_B2", new Vector3(3.5f, 0f, 22.5f), 14f, new Vector3(1f, 1.05f, 1f),
              "L02A_RuinWall_B", true, "P7_RuinsDark");
        Spawn("EdgeRuins", "Edge_N_Buttress_W", new Vector3(6.6f, 0f, 21.4f), 92f, Vector3.one,
              "L02A_Buttress", true, "P7_RuinsStone");
        Spawn("EdgeRuins", "Edge_N_Buttress_E", new Vector3(18.4f, 0f, 21.4f), 88f, Vector3.one,
              "L02A_Buttress", true, "P7_RuinsStone");
        Spawn("EdgeRuins", "Edge_NE_Wall", new Vector3(23.6f, 0f, 20.4f), 96f, new Vector3(.9f, .9f, 1f),
              "L02A_RuinWall_C", true, "P7_RuinsDark");

        // South
        Spawn("EdgeRuins", "Edge_S_Wall_C", new Vector3(-14.0f, 0f, -22.6f), 4f, new Vector3(1f, 1f, 1f),
              "L02A_RuinWall_C", true, "P7_RuinsDark");
        Spawn("EdgeRuins", "Edge_S_Wall_A", new Vector3(-1.0f, 0f, -23.6f), -6f, new Vector3(1f, .95f, 1f),
              "L02A_RuinWall_A", true, "P7_RuinsStone");
        Spawn("EdgeRuins", "Edge_S_Wall_B", new Vector3(9.5f, 0f, -22.2f), 10f, new Vector3(1f, 1.02f, 1f),
              "L02A_RuinWall_B", true, "P7_RuinsDark");
        Spawn("EdgeRuins", "Edge_S_Archway", new Vector3(16.8f, 0f, -23.2f), 4f, Vector3.one,
              "L02A_Archway", true, "P7_RuinsStone");
        Spawn("EdgeRuins", "Edge_SW_Buttress", new Vector3(-19.6f, 0f, -21.6f), -88f, Vector3.one,
              "L02A_Buttress", true, "P7_RuinsDark");

        // West
        Spawn("EdgeRuins", "Edge_W_Wall_B", new Vector3(-22.0f, 0f, -13.0f), 90f, Vector3.one,
              "L02A_RuinWall_B", true, "P7_RuinsDark");
        Spawn("EdgeRuins", "Edge_W_Wall_A", new Vector3(-23.0f, 0f, -3.0f), 84f, new Vector3(1f, 1f, 1f),
              "L02A_RuinWall_A", true, "P7_RuinsStone");
        Spawn("EdgeRuins", "Edge_W_Wall_C", new Vector3(-22.6f, 0f, 15.2f), 96f, new Vector3(.95f, .95f, 1f),
              "L02A_RuinWall_C", true, "P7_RuinsDark");
        Spawn("EdgeRuins", "Edge_W_Buttress", new Vector3(-21.6f, 0f, 20.0f), 2f, Vector3.one,
              "L02A_Buttress", true, "P7_RuinsStone");

        // East
        Spawn("EdgeRuins", "Edge_E_Wall_A", new Vector3(22.0f, 0f, -17.4f), -90f, new Vector3(1f, 1f, 1f),
              "L02A_RuinWall_A", true, "P7_RuinsDark");
        Spawn("EdgeRuins", "Edge_E_Wall_C", new Vector3(23.0f, 0f, -1.0f), -84f, new Vector3(.95f, .92f, 1f),
              "L02A_RuinWall_C", true, "P7_RuinsStone");
        Spawn("EdgeRuins", "Edge_E_Wall_B", new Vector3(22.4f, 0f, 7.4f), -96f, Vector3.one,
              "L02A_RuinWall_B", true, "P7_RuinsDark");
        Spawn("EdgeRuins", "Edge_E_Archway", new Vector3(23.4f, 0f, 18.8f), 92f, Vector3.one,
              "L02A_Archway", true, "P7_RuinsStone");

        // Corner rubble fans, so the ruin band has a base
        for (int i = 0; i < 10; i++)
        {
            float a = (float)i / 10f * Mathf.PI * 2f;
            float r = rng.Range(21.4f, 24.2f);
            Spawn("EdgeRuins", "EdgeRubble_" + i.ToString("00"),
                  new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(rng.Range(.9f, 1.5f), rng.Range(.55f, 1.0f), rng.Range(.9f, 1.5f)),
                  "L02A_Rubble_A", true, i % 2 == 0 ? "P7_RuinsDark" : "P7_RuinsStone");
        }
        Note("edge band: 19 wall/archway/buttress fragments + 10 rubble fans just outside the boundary");
    }

    // ---- PRIMARY LANDMARK: the monumental corrupted ritual gate
    // Stands centred on the north boundary wall, so its piers are entirely outside the walkable area -
    // the player physically cannot walk into it, and no collider or NavMesh change is needed.
    static void BuildGate()
    {
        const float gx = 12f, gz = 20.60f;

        Spawn("Gate", "CorruptedGate", new Vector3(gx, 0f, gz), 0f, Vector3.one,
              "L02A_ArchGate", true, "P7_RuinsStone");

        // The reserved portal frame is the near doorway the player actually faces. Without a panel in it
        // the frame reads as a black hole punched through the gate arch, so it is sealed with a violet
        // slab that sits exactly inside the opening (x 10.53..13.48, y 0.12..3.23, z 14.75..15.25).
        Spawn("Gate", "GateSeal", new Vector3(12f, 0.12f, 15.0f), 0f,
              new Vector3(0.88f, 0.92f, 1f), "L02A_GateSeal", true, "P7_CorruptionViolet");

        // Plinth course along the foot of both piers, outside the parapet.
        for (int s = -1; s <= 1; s += 2)
        {
            float px = gx + s * 4.60f;
            Spawn("Gate", "GateBase" + (s < 0 ? "_W" : "_E"), new Vector3(px, 0f, gz + .10f), 0f,
                  new Vector3(1.35f, 1.35f, 1.05f), "L02A_Plinth", true, "P7_RuinsDark");
            // fallen drums and capital at the foot of each pier
            Spawn("Gate", "GateDrum" + (s < 0 ? "_W" : "_E"), new Vector3(px + s * 1.9f, 0f, gz - 1.55f),
                  s * 26f, new Vector3(1f, 1f, 1f), "L02A_ColumnDrums", true, "P7_RuinsStone");
            Spawn("Gate", "GateCapital" + (s < 0 ? "_W" : "_E"), new Vector3(px + s * 2.9f, 0f, gz - 2.6f),
                  s * 41f, new Vector3(1f, 1f, 1f), "L02A_Capital", true, "P7_RuinsDark");
        }

        // Corruption integrated into the architecture: rune friezes on both piers, each carrying
        // existing P7 rune marks, plus tendrils climbing the pier faces.
        for (int s = -1; s <= 1; s += 2)
        {
            float px = gx + s * 4.60f;
            Spawn("Gate", "GateFrieze" + (s < 0 ? "_W" : "_E"), new Vector3(px, 2.10f, gz - 1.20f), 0f,
                  new Vector3(1.05f, 1.55f, 1f), "L02A_RuneFrieze", true, "P7_RuinsStone");
            for (int k = 0; k < 3; k++)
                Spawn("Gate", "GateRune" + (s < 0 ? "_W" : "_E") + "_" + k,
                      new Vector3(px + (k - 1) * .62f, 2.72f, gz - 1.36f), 0f,
                      new Vector3(1.35f, 1.35f, 1f), "P7_RuneMark", false, "P7_CorruptionViolet");

            for (int k = 0; k < 2; k++)
                Spawn("Gate", "GateTendril" + (s < 0 ? "_W" : "_E") + "_" + k,
                      new Vector3(px + s * .55f + (k - .5f) * .70f, .10f, gz - 1.24f),
                      s * 12f + (k - .5f) * 22f,
                      new Vector3(1.35f, 2.30f + k * .55f, 1.35f), "L02A_Tendril", true, "P7_CorruptionViolet");
        }

        // Crystal outbreak at the gate threshold.
        for (int i = 0; i < 5; i++)
        {
            float a = Mathf.Lerp(196f, 344f, i / 4f) * Mathf.Deg2Rad;
            Spawn("Gate", "GateCrystal_" + i, new Vector3(gx + Mathf.Cos(a) * 7.4f, 0f, gz + Mathf.Sin(a) * .9f),
                  0f, new Vector3(1.25f, 1.4f, 1.25f), "L02A_CrystalSpire", true, "P7_CorruptionViolet");
        }

        // Rubble apron outside the gate, tying it into the ground.
        for (int i = 0; i < 6; i++)
        {
            float t = i / 5f;
            Spawn("Gate", "GateRubble_" + i,
                  new Vector3(gx - 7.2f + t * 14.4f, 0f, gz - 1.9f - (i % 2) * .9f),
                  Hash("GateRubble" + i) % 360, new Vector3(.85f, .62f, .85f),
                  "L02A_Rubble_C", true, i % 2 == 0 ? "P7_RuinsDark" : "P7_RuinsStone");
        }
        Note("gate: L02A_ArchGate 12.2 x 14.85 m at (12, 0, 20.60), outside the north boundary");
        Note("gate seal: L02A_GateSeal sealing the reserved portal frame opening at (12, 0.12, 15.00)");
    }

    // ---- verticality INSIDE the arena, achieved by stacking on existing collidable ruins only:
    // the player can never reach these bases, so nothing new needs a collider.
    static void BuildInteriorHeight()
    {
        // NorthWall_W : centre (-10, 2.6, 18.5), scale (15, 5.2, 1.3) -> top y = 5.2
        Spawn("InteriorHeight", "NW_Column", new Vector3(-14.6f, 5.20f, 18.5f), 12f,
              new Vector3(1.15f, 1.15f, 1.15f), "L02A_ColumnBroken", true, "P7_RuinsStone");
        Spawn("InteriorHeight", "NW_WallFrag", new Vector3(-7.2f, 5.20f, 18.5f), 3f,
              new Vector3(.66f, .74f, .92f), "L02A_RuinWall_B", true, "P7_RuinsDark");
        Spawn("InteriorHeight", "NW_Rubble", new Vector3(-10.6f, 5.20f, 18.5f), 62f,
              new Vector3(.52f, .42f, .58f), "L02A_Rubble_B", true, "P7_RuinsDark");
        Spawn("InteriorHeight", "NW_Capital", new Vector3(-17.0f, 5.20f, 18.5f), 24f,
              new Vector3(1f, 1f, 1f), "L02A_Capital", true, "P7_RuinsStone");

        // NorthBrokenWing : centre (2, 1.5, 18.5), scale (6, 3, 1.3) -> top y = 3.0
        Spawn("InteriorHeight", "NBW_Archway", new Vector3(2.0f, 3.00f, 18.5f), 180f,
              new Vector3(.92f, .82f, .95f), "L02A_Archway", true, "P7_RuinsStone");
        Spawn("InteriorHeight", "NBW_Rubble", new Vector3(-0.4f, 3.00f, 18.4f), 18f,
              new Vector3(.55f, .45f, .60f), "L02A_Rubble_A", true, "P7_RuinsDark");

        // EastWall_N : centre (18.2, 2, 11), scale (1.2, 4, 12) -> top y = 4.0
        Spawn("InteriorHeight", "EN_WallFrag", new Vector3(18.2f, 4.00f, 8.0f), 90f,
              new Vector3(.88f, .92f, .95f), "L02A_RuinWall_B", true, "P7_RuinsDark");
        Spawn("InteriorHeight", "EN_Column", new Vector3(18.2f, 4.00f, 15.4f), 74f,
              new Vector3(1.10f, 1.05f, 1.10f), "L02A_ColumnBroken", true, "P7_RuinsStone");
        Spawn("InteriorHeight", "EN_ArchFrag", new Vector3(18.2f, 4.00f, 12.2f), 90f,
              new Vector3(1.10f, 1.00f, 1.0f), "L02A_ArchFragment", true, "P7_RuinsStone");

        // WestWall_S : centre (-18.2, 2, -6), scale (1.2, 4, 13) -> top y = 4.0
        Spawn("InteriorHeight", "WS_WallFrag", new Vector3(-18.2f, 4.00f, -9.0f), 90f,
              new Vector3(.88f, .82f, 1.0f), "L02A_RuinWall_A", true, "P7_RuinsStone");
        Spawn("InteriorHeight", "WS_Lintel", new Vector3(-18.2f, 4.00f, -1.4f), 90f,
              new Vector3(.92f, 1.0f, 1.0f), "L02A_Lintel", true, "P7_RuinsDark");
        Spawn("InteriorHeight", "WS_Column", new Vector3(-18.2f, 4.00f, -12.0f), 38f,
              new Vector3(1.05f, 1.0f, 1.05f), "L02A_ColumnBroken", true, "P7_RuinsStone");

        // InteriorBrokenScreen : centre (-10, 1.3, 7), scale (1.1, 2.6, 7) -> top y = 2.6
        Spawn("InteriorHeight", "IBS_Rubble", new Vector3(-10.0f, 2.60f, 5.4f), 44f,
              new Vector3(.62f, .50f, .72f), "L02A_Rubble_B", true, "P7_RuinsDark");

        Note("interior height: 12 fragments stacked on the existing collidable walls (unreachable, no colliders)");
    }

    // ---- SECONDARY LANDMARKS
    static void BuildLandmarks()
    {
        var rng = new Rng(1357);

        // A - the shattered watchtower, SW, outside the corner
        Spawn("Landmarks", "Tower_SW", new Vector3(-24.0f, 0f, -24.0f), 24f, Vector3.one,
              "L02A_TowerBroken", true, "P7_RuinsDark");
        Spawn("Landmarks", "TowerSW_Base", new Vector3(-24.0f, 0f, -24.0f), 0f,
              new Vector3(1.30f, .90f, 1.30f), "L02A_Plinth", true, "P7_RuinsStone");
        for (int i = 0; i < 4; i++)
        {
            float a = Mathf.Lerp(20f, 130f, i / 3f) * Mathf.Deg2Rad;
            Spawn("Landmarks", "TowerSW_Drum_" + i,
                  new Vector3(-24.0f + Mathf.Cos(a) * 5.4f, 0f, -24.0f + Mathf.Sin(a) * 5.4f),
                  i * 37f, new Vector3(1f, 1f, 1f), "L02A_ColumnDrums", true, "P7_RuinsStone");
        }
        for (int i = 0; i < 3; i++)
        {
            float a = Mathf.Lerp(200f, 330f, i / 2f) * Mathf.Deg2Rad;
            Spawn("Landmarks", "TowerSW_Rubble_" + i,
                  new Vector3(-24.0f + Mathf.Cos(a) * 5.8f, 0f, -24.0f + Mathf.Sin(a) * 5.8f),
                  rng.Range(0f, 360f), new Vector3(1.1f, .8f, 1.1f), "L02A_Rubble_A", true, "P7_RuinsDark");
        }

        // B - the broken colossus, W, facing the arena
        Spawn("Landmarks", "Colossus", new Vector3(-22.6f, 0f, 6.4f), 90f, Vector3.one,
              "L02A_StatueColossus", true, "P7_RuinsStone");
        Spawn("Landmarks", "Colossus_Terrace", new Vector3(-22.6f, 0f, 6.4f), 0f,
              new Vector3(1.15f, .55f, 1.15f), "L02A_Terrace", true, "P7_RuinsDark");
        for (int i = 0; i < 3; i++)
            Spawn("Landmarks", "Colossus_Rubble_" + i,
                  new Vector3(-20.6f, 0f, 1.2f + i * 3.0f), rng.Range(0f, 360f),
                  new Vector3(.9f, .7f, .9f), "L02A_Rubble_B", true, "P7_RuinsDark");
        // the corruption has taken the colossus
        Spawn("Landmarks", "Colossus_Crystal_0", new Vector3(-21.4f, 1.66f, 5.2f), 0f,
              new Vector3(1.1f, 1.2f, 1.1f), "L02A_CrystalSpire", true, "P7_CorruptionViolet");
        Spawn("Landmarks", "Colossus_Crystal_1", new Vector3(-21.6f, 0f, 7.8f), 0f,
              new Vector3(1.4f, 1.5f, 1.4f), "L02A_CrystalSpire", true, "P7_CorruptionViolet");

        // C - the ruined grand stair and terrace, E
        Spawn("Landmarks", "GrandStair_Terrace", new Vector3(23.2f, 0f, -9.6f), -90f,
              new Vector3(1.05f, 1.0f, 1.05f), "L02A_Terrace", true, "P7_RuinsDark");
        Spawn("Landmarks", "GrandStair_Flight", new Vector3(21.4f, 2.30f, -9.6f), 90f,
              new Vector3(1.0f, 1.0f, 1.0f), "L02A_StairFlight", true, "P7_RuinsStone");
        Spawn("Landmarks", "GrandStair_Archway", new Vector3(23.6f, 1.51f, -13.8f), -90f,
              new Vector3(.95f, .85f, .95f), "L02A_Archway", true, "P7_RuinsStone");
        for (int i = 0; i < 3; i++)
            Spawn("Landmarks", "GrandStair_Block_" + i,
                  new Vector3(21.0f, 0f, -5.4f - i * 2.6f), rng.Range(0f, 360f),
                  new Vector3(.85f, .62f, .85f), "L02A_Rubble_A", true, "P7_RuinsDark");

        Note("secondary landmarks: shattered watchtower (SW), broken colossus (W), grand stair terrace (E)");
    }

    // ---- layered background depth beyond the ruin band
    static void BuildBackground()
    {
        var rng = new Rng(7788);

        // colonnades on all four sides, outside the play space
        Spawn("Background", "Arcade_N", new Vector3(1.0f, 0f, 29.0f), 180f, new Vector3(1.05f, 1.05f, 1f),
              "L02A_Arcade", true, "P7_RuinsStone");
        Spawn("Background", "Arcade_S", new Vector3(-3.0f, 0f, -30.0f), 0f, new Vector3(1.0f, 1f, 1f),
              "L02A_Arcade", true, "P7_RuinsDark");
        Spawn("Background", "Arcade_W", new Vector3(-30.0f, 0f, -4.0f), 94f, new Vector3(1.1f, 1.02f, 1f),
              "L02A_Arcade", true, "P7_RuinsDark");
        Spawn("Background", "Arcade_E", new Vector3(30.0f, 0f, -20.0f), -86f, new Vector3(1.0f, .96f, 1f),
              "L02A_Arcade", true, "P7_RuinsStone");

        // long ruined walls, layer two
        Spawn("Background", "BgWall_0", new Vector3(-19.0f, 0f, 31.0f), 12f, Vector3.one,
              "P7_RuinWall", false, "P7_RuinsDark");
        Spawn("Background", "BgWall_1", new Vector3(16.0f, 0f, 32.5f), -18f, new Vector3(1.1f, .9f, 1f),
              "P7_RuinWall", false, "P7_Distant");
        Spawn("Background", "BgWall_2", new Vector3(-32.0f, 0f, 18.0f), 104f, Vector3.one,
              "P7_RuinWall", false, "P7_Distant");
        Spawn("Background", "BgWall_3", new Vector3(33.0f, 0f, 8.0f), -74f, new Vector3(.95f, 1.05f, 1f),
              "P7_RuinWall", false, "P7_RuinsDark");
        Spawn("Background", "BgWall_4", new Vector3(-28.0f, 0f, -22.0f), 66f, new Vector3(1.05f, 1f, 1f),
              "P7_RuinWall", false, "P7_RuinsDark");
        Spawn("Background", "BgWall_5", new Vector3(12.0f, 0f, -33.0f), -8f, Vector3.one,
              "P7_RuinWall", false, "P7_Distant");

        // layer three: broken towers, then the hazed skyline
        Spawn("Background", "BgTower_NE", new Vector3(31.0f, 0f, 27.0f), -16f, new Vector3(.92f, .88f, .92f),
              "L02A_TowerBroken", true, "P7_RuinsDark");
        Spawn("Background", "BgTower_NW", new Vector3(-31.0f, 0f, 24.0f), 38f, new Vector3(.80f, .74f, .80f),
              "L02A_TowerBroken", true, "P7_Distant");
        Spawn("Background", "BgTower_SE", new Vector3(30.0f, 0f, -30.0f), 12f, new Vector3(.86f, .80f, .86f),
              "L02A_TowerBroken", true, "P7_RuinsDark");
        Spawn("Background", "BgTower_SW2", new Vector3(-40.0f, 0f, -8.0f), 62f, new Vector3(.74f, .68f, .74f),
              "L02A_TowerBroken", true, "P7_Distant");

        for (int i = 0; i < 6; i++)
        {
            float a = (float)i / 6f * Mathf.PI * 2f + .32f;
            float r = rng.Range(38f, 45f);
            Spawn("Background", "SkylineTower_" + i,
                  new Vector3(Mathf.Cos(a) * r, rng.Range(-1.4f, -0.4f), Mathf.Sin(a) * r),
                  rng.Range(0f, 360f),
                  new Vector3(rng.Range(.9f, 1.6f), rng.Range(.85f, 1.5f), rng.Range(.9f, 1.6f)),
                  (i % 2 == 0) ? "P7_Distant_Tower" : "L02A_TowerBroken", i % 2 != 0,
                  (i % 2 == 0) ? "P7_DistantCold" : "P7_Distant");
        }

        // broken arches and detached arc fragments sprinkled through the midground
        for (int i = 0; i < 7; i++)
        {
            float a = (float)i / 7f * Mathf.PI * 2f + 1.05f;
            float r = rng.Range(26f, 34f);
            Spawn("Background", "BgArchFrag_" + i,
                  new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(rng.Range(1.1f, 1.9f), rng.Range(1.0f, 1.8f), rng.Range(1.0f, 1.5f)),
                  "L02A_ArchFragment", true, (i % 3 == 0) ? "P7_Distant" : "P7_RuinsDark");
        }
        for (int i = 0; i < 8; i++)
        {
            float a = (float)i / 8f * Mathf.PI * 2f + .7f;
            float r = rng.Range(25f, 33f);
            Spawn("Background", "BgArchway_" + i,
                  new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(rng.Range(.8f, 1.2f), rng.Range(.8f, 1.15f), rng.Range(.8f, 1.2f)),
                  "L02A_Archway", true, (i % 2 == 0) ? "P7_RuinsDark" : "P7_Distant");
        }
        Note("background: 4 arcades, 6 ruin walls, 10 towers, 7 arch fragments, 8 archways (r 25..45)");
    }

    // ---- ground composition INSIDE the arena: flat overlays and ankle-high debris only
    static void BuildGroundDetail()
    {
        var rng = new Rng(31337);
        int placed = 0, tries = 0;

        // irregular paving overlays, breaking up the uniform floor
        while (placed < 16 && tries < 400)
        {
            tries++;
            float x = rng.Range(-18.4f, 18.4f), z = rng.Range(-18.4f, 18.4f);
            if (Mathf.Abs(x) < 7.0f && z > -6.6f && z < 8.6f) continue;   // central court inset
            if (!Clear(new Vector2(x, z), 2.6f)) continue;
            bool big = placed % 2 == 0;
            string mat = (placed % 3 == 0) ? "P7_RuinsStone" : (placed % 3 == 1 ? "P7_RuinsDark" : "P7_RuinsGround");
            Spawn("GroundDetail", "Paving_" + placed.ToString("00"),
                  new Vector3(x, 0.005f, z), rng.Range(0f, 360f),
                  new Vector3(rng.Range(.85f, 1.5f), 1f, rng.Range(.85f, 1.5f)),
                  big ? "L02A_PavingPatch_A" : "L02A_PavingPatch_B", true, mat);
            placed++;
        }

        // ankle-high masonry debris: wide but flat, so walking over it is unremarkable
        int debris = 0; tries = 0;
        while (debris < 14 && tries < 500)
        {
            tries++;
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = rng.Range(13.5f, 18.6f);
            float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
            if (!Clear(new Vector2(x, z), 3.4f)) continue;
            if (x > -.5f && x < 4.5f && z < -2.5f && z > -16.5f) continue;  // keep the processional steps clear
            Spawn("GroundDetail", "Debris_" + debris.ToString("00"),
                  new Vector3(x, 0f, z), rng.Range(0f, 360f),
                  new Vector3(rng.Range(.75f, 1.25f), rng.Range(.28f, .46f), rng.Range(.75f, 1.25f)),
                  debris % 2 == 0 ? "L02A_Rubble_A" : "L02A_Rubble_B", true,
                  debris % 2 == 0 ? "P7_RuinsDark" : "P7_RuinsStone");
            debris++;
        }
        Note("ground detail: " + placed + " paving overlays, " + debris + " ankle-high debris clusters");
    }

    // ---- restrained corruption: violet only, no lights, no new materials
    static void BuildCorruption()
    {
        var rng = new Rng(600613);

        // violet fissures in the floor, radiating out from the gate threshold
        for (int i = 0; i < 11; i++)
        {
            float a = Mathf.Lerp(-58f, 58f, i / 10f) * Mathf.Deg2Rad + Mathf.PI;
            float r = rng.Range(6.5f, 15.5f);
            Spawn("Corruption", "Fissure_" + i.ToString("00"),
                  new Vector3(12f + Mathf.Cos(a) * r, .045f, 15f + Mathf.Sin(a) * r),
                  Mathf.Atan2(Mathf.Sin(a), Mathf.Cos(a)) * Mathf.Rad2Deg + 90f,
                  new Vector3(rng.Range(2.2f, 4.4f), 1f, 1f), "P7_Vein", false, "P7_CorruptionViolet");
        }

        // crystal clusters at the landmark feet (already partly covered above) and along the edges
        for (int i = 0; i < 8; i++)
        {
            float a = (float)i / 8f * Mathf.PI * 2f + .9f;
            float r = rng.Range(16.5f, 21.5f);
            Spawn("Corruption", "Crystal_" + i.ToString("00"),
                  new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(rng.Range(.9f, 1.6f), rng.Range(1.0f, 1.9f), rng.Range(.9f, 1.6f)),
                  (i % 3 == 0) ? "P7_CrystalCluster" : "L02A_CrystalSpire", i % 3 != 0, "P7_CorruptionViolet");
        }

        // corrupted growth creeping over the ruin band
        for (int i = 0; i < 10; i++)
        {
            float a = (float)i / 10f * Mathf.PI * 2f + .25f;
            float r = rng.Range(20.8f, 23.4f);
            Spawn("Corruption", "Tendril_" + i.ToString("00"),
                  new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(rng.Range(1.0f, 1.7f), rng.Range(1.1f, 2.0f), rng.Range(1.0f, 1.7f)),
                  "L02A_Tendril", true, "P7_CorruptionViolet");
        }
        Note("corruption: 11 floor fissures, 8 crystal clusters, 10 tendrils - violet only, no new lights");
    }

    // ---- organic elements, kept deliberately sparse: this is a ruin, not a forest
    static void BuildOrganic()
    {
        var rng = new Rng(24680);

        // dead trees in the ruin band, never in the arena
        for (int i = 0; i < 7; i++)
        {
            float a = (float)i / 7f * Mathf.PI * 2f + .41f;
            float r = rng.Range(19.8f, 25.5f);
            float s = rng.Range(1.35f, 2.35f);
            Spawn("Organic", "DeadTree_" + i.ToString("00"),
                  new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(s, s * rng.Range(.9f, 1.35f), s), "P7_Trunk_Twisted", false, "P7_Bark");
        }
        // fallen limbs / dead roots at the edges
        for (int i = 0; i < 6; i++)
        {
            float a = (float)i / 6f * Mathf.PI * 2f + 1.4f;
            float r = rng.Range(18.5f, 24.0f);
            Spawn("Organic", "FallenLimb_" + i.ToString("00"),
                  new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(rng.Range(1.2f, 2.0f), rng.Range(.55f, .95f), rng.Range(1.2f, 2.0f)),
                  "P7_Limb_Dead", false, "P7_Bark");
        }
        // sparse bramble in the ruin band
        for (int i = 0; i < 6; i++)
        {
            float a = (float)i / 6f * Mathf.PI * 2f + 2.3f;
            float r = rng.Range(20.5f, 24.5f);
            Spawn("Organic", "Bramble_" + i.ToString("00"),
                  new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(rng.Range(.8f, 1.5f), rng.Range(.8f, 1.4f), rng.Range(.8f, 1.5f)),
                  "P7_Bramble", false, "P7_Foliage");
        }
        // distant dead silhouettes for the skyline
        for (int i = 0; i < 4; i++)
        {
            float a = (float)i / 4f * Mathf.PI * 2f + .95f;
            float r = rng.Range(40f, 45f);
            Spawn("Organic", "DistantDeadTree_" + i,
                  new Vector3(Mathf.Cos(a) * r, rng.Range(-1.2f, -.4f), Mathf.Sin(a) * r), rng.Range(0f, 360f),
                  new Vector3(rng.Range(1.0f, 1.6f), rng.Range(1.0f, 1.6f), rng.Range(1.0f, 1.6f)),
                  "P7_Distant_Tree_A", false, "P7_DistantCold");
        }
        Note("organic: 7 dead trees, 6 fallen limbs, 6 brambles, 4 distant silhouettes (ruin band only)");
    }

    static string Pad(string s, int w) { return s.Length >= w ? s + " " : s + new string(' ', w - s.Length); }
}
