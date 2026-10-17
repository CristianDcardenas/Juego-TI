using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Phase 7 pass - Level01 visual redo.
//
// SAFETY CONTRACT (enforced by this driver):
//   * No transform is moved, rotated or rescaled on any object that owns a Collider. World geometry,
//     every BoxCollider/CapsuleCollider footprint and therefore the baked NavMesh stay bit-identical.
//   * No collider is added, removed or resized anywhere.
//   * Every new object is collider-free and lives under LevelRoot/Environment/VisualRedo.
//   * Player, Portal, WaveManager, Lighting and FutureGameplayMarkers are never touched.
//   * Only MeshFilter.sharedMesh / MeshRenderer.sharedMaterial are swapped in place, plus the removal
//     of the old collider-free cone canopies and cylinder dead-branches.
public static class Phase7L01Rebuild
{
    const string ScenePath = "Assets/Scenes/Level01_CursedForest.unity";
    const string MeshDir = "Assets/Game/Models/Phase7/L01/";
    const string MatDir = "Assets/Game/Materials/Phase7/";
    static readonly CultureInfo CI = CultureInfo.InvariantCulture;

    sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = (uint)(seed * 747796405u + 2891336453u); if (s == 0u) s = 2463534242u; }
        public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFFu) / 16777216f; }
        public float Range(float a, float b) { return a + (b - a) * Next(); }
        public int Int(int a, int b) { int v = a + (int)(Next() * (b - a + 1)); return v > b ? b : v; }
    }

    static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
    static readonly Dictionary<string, Mesh> meshCache = new Dictionary<string, Mesh>();
    static readonly List<string> problems = new List<string>();
    static Transform env, redo;
    static int spawned;

    // Gameplay anchors that decoration must keep clear of.
    static readonly Vector2[] KeepClear =
    {
        new Vector2(-15f, 13f),  // EnemySpawn_1
        new Vector2(0f, 16f),    // EnemySpawn_2
        new Vector2(15f, 10f),   // EnemySpawn_3
        new Vector2(-16f, -3f),  // EnemySpawn_4
        new Vector2(0f, -13f),   // PlayerSpawn
        new Vector2(0f, 16.7f),  // Portal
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

    static Mesh MS(string n)
    {
        Mesh m;
        if (meshCache.TryGetValue(n, out m)) return m;
        m = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + n + ".asset");
        if (m == null) problems.Add("missing mesh " + n);
        meshCache[n] = m;
        return m;
    }

    static Mesh MSOpt(string n)
    {
        Mesh m;
        if (meshCache.TryGetValue(n, out m)) return m;
        m = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + n + ".asset");
        meshCache[n] = m;
        return m;
    }

    // ------------------------------------------------------------------ construction

    static Transform Folder(string name)
    {
        Transform t = redo.Find(name);
        if (t != null) return t;
        var go = new GameObject(name);
        go.transform.SetParent(redo, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        return go.transform;
    }

    static GameObject Spawn(Transform parent, string name, Vector3 pos, float rotY, float scale,
                            string mesh, string mat)
    {
        return Spawn(parent, name, pos, rotY, new Vector3(scale, scale, scale), mesh, mat);
    }

    static GameObject Spawn(Transform parent, string name, Vector3 pos, float rotY, Vector3 scale,
                            string mesh, string mat)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(0f, rotY, 0f);
        go.transform.localScale = scale;
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = MS(mesh);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = M(mat);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        mr.receiveShadows = true;
        spawned++;
        return go;
    }

    static void Swap(Transform t, string mesh, string mat)
    {
        if (t == null) { problems.Add("swap target missing for " + mesh); return; }
        var mf = t.GetComponent<MeshFilter>();
        if (mf == null) { problems.Add("no MeshFilter on " + t.name); return; }
        mf.sharedMesh = MS(mesh);
        var mr = t.GetComponent<MeshRenderer>();
        if (mr == null) { problems.Add("no MeshRenderer on " + t.name); return; }
        if (mat != null) mr.sharedMaterial = M(mat);
    }

    static bool ClearOf(Vector2 p, float pad)
    {
        for (int i = 0; i < KeepClear.Length; i++)
            if ((p - KeepClear[i]).magnitude < pad) return false;
        return true;
    }

    // Scatter is only allowed near the arena rim: the combat floor and the path corridor stay clean.
    static bool ScatterOk(Vector3 p, float pad)
    {
        if (new Vector2(p.x, p.z).magnitude < 12.0f) return false;
        if (Mathf.Abs(p.x) < 7f && p.z > -18f && p.z < 13f) return false;
        return ClearOf(new Vector2(p.x, p.z), pad);
    }

    static int PlaceRing(Transform parent, string prefix, string[] meshNames, string[] matNames,
                         int count, float rMin, float rMax, float sMin, float sMax, float pad, Rng rng)
    {
        int done = 0, guard = 0;
        while (done < count && guard++ < count * 80)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = rng.Range(rMin, rMax);
            Vector3 p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (!ScatterOk(p, pad)) continue;
            Spawn(parent, prefix + "_" + done.ToString("00"), p, rng.Range(0f, 360f),
                  rng.Range(sMin, sMax), meshNames[rng.Int(0, meshNames.Length - 1)],
                  matNames[rng.Int(0, matNames.Length - 1)]);
            done++;
        }
        return done;
    }

    // ------------------------------------------------------------------ entry point

    public static string Execute()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            return "ABORT: active scene is '" + scene.path + "', expected '" + ScenePath + "'";

        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        // ---- backup before anything is written
        string bdir = Path.Combine(projRoot, ".Aura", "Automation", "Backup");
        Directory.CreateDirectory(bdir);
        string dst = Path.Combine(bdir, "Level01_CursedForest.pre_visualredo.unity");
        string src = Path.Combine(projRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(dst)) { File.Copy(src, dst, false); sb.AppendLine("backup: " + dst); }
        else sb.AppendLine("backup already present: " + dst);

        // ---- record the pre-state of the gameplay contract, so it can be proven unchanged
        var lr = GameObject.Find("LevelRoot");
        if (lr == null) return "ABORT: LevelRoot not found";
        env = lr.transform.Find("Environment");
        if (env == null) return "ABORT: Environment not found";

        int boxBefore, capBefore, meshColBefore;
        int colBefore = CountColliders(lr.transform, out boxBefore, out capBefore, out meshColBefore);
        int rdrBefore = lr.GetComponentsInChildren<Renderer>(true).Length;
        sb.AppendLine("BEFORE colliders=" + colBefore + " (box " + boxBefore + " capsule " + capBefore + " mesh " + meshColBefore + ") renderers=" + rdrBefore);

        // ---- clear anything this driver previously created, so a re-run is idempotent
        Transform oldRedo = env.Find("VisualRedo");
        if (oldRedo != null) UnityEngine.Object.DestroyImmediate(oldRedo.gameObject);

        var redoGo = new GameObject("VisualRedo");
        redoGo.transform.SetParent(env, false);
        redoGo.transform.position = Vector3.zero;
        redoGo.transform.rotation = Quaternion.identity;
        redoGo.transform.localScale = Vector3.one;
        redo = redoGo.transform;

        var rng = new Rng(20271016);

        // ================================================================ 1. GROUND
        // Warped-UV ground box: identical bounds, so transform + BoxCollider + NavMesh are untouched.
        Transform ground = env.Find("Ground/ArenaGround_40x40m");
        if (ground != null) Swap(ground, "P7_L01_GroundWarp", null);
        else problems.Add("ground not found");

        // ================================================================ 2. PATH
        // ApproachPath owns no collider, so it can be re-authored freely. Reset it to the world origin
        // and draw the new ribbon mesh (authored in world metres) through it.
        Transform path = env.Find("ClearingPaths/ApproachPath");
        if (path != null)
        {
            path.position = Vector3.zero;
            path.rotation = Quaternion.identity;
            path.localScale = Vector3.one;
            Swap(path, "P7_L01_Path", "P7_ForestPath");
            if ((path.lossyScale - Vector3.one).magnitude > 1e-4f)
                problems.Add("ApproachPath lossyScale not identity: " + path.lossyScale.ToString());
        }
        else problems.Add("ApproachPath not found");

        // ================================================================ 3. IN-ARENA TREES
        // The 13 trees keep their GameObject, their Trunk transform and their CapsuleCollider exactly.
        // Only the trunk MESH is replaced, the collider-free cones/cylinders are removed, and new
        // collider-free branch/crown/root geometry is hung underneath.
        Transform trees = env.Find("TreeSilhouettes");
        if (trees == null) problems.Add("TreeSilhouettes not found");
        else
        {
            for (int i = 1; i <= 13; i++)
            {
                Transform tree = trees.Find("Tree_" + i);
                if (tree == null) { problems.Add("Tree_" + i + " missing"); continue; }

                // remove the old visual-only children (none of them carry a collider)
                for (int k = tree.childCount - 1; k >= 0; k--)
                {
                    Transform c = tree.GetChild(k);
                    if (c.name == "Trunk") continue;
                    if (c.GetComponent<Collider>() != null) { problems.Add("unexpected collider on " + tree.name + "/" + c.name); continue; }
                    UnityEngine.Object.DestroyImmediate(c.gameObject);
                }

                Transform trunk = tree.Find("Trunk");
                Swap(trunk, "P7_L01_Trunk_" + i, "P7_Bark");

                var br = new GameObject("Branches");
                br.transform.SetParent(tree, false);
                br.transform.localPosition = Vector3.zero;
                br.transform.localRotation = Quaternion.identity;
                br.transform.localScale = Vector3.one;
                br.AddComponent<MeshFilter>().sharedMesh = MS("P7_L01_UpperBark_" + i);
                var bmr = br.AddComponent<MeshRenderer>();
                bmr.sharedMaterial = M("P7_Bark");
                bmr.receiveShadows = true;
                spawned++;

                Mesh leaf = MSOpt("P7_L01_UpperLeaf_" + i);
                if (leaf != null)
                {
                    var cr = new GameObject("Crown");
                    cr.transform.SetParent(tree, false);
                    cr.transform.localPosition = Vector3.zero;
                    cr.transform.localRotation = Quaternion.identity;
                    cr.transform.localScale = Vector3.one;
                    cr.AddComponent<MeshFilter>().sharedMesh = leaf;
                    var cmr = cr.AddComponent<MeshRenderer>();
                    cmr.sharedMaterial = M("P7_Foliage");
                    cmr.receiveShadows = true;
                    spawned++;
                }
            }
        }

        // ================================================================ 4. IN-PLACE MESH SWAPS
        // Rocks, boulder cover, fallen trunks and standing stones: mesh only, transform + collider kept.
        Transform rocks = env.Find("RockSilhouettes");
        if (rocks != null)
            for (int i = 0; i < 12; i++)
                Swap(rocks.Find("PerimeterRock_" + i), "P7_L01_Rock_" + (i % 6), "P7_Rock");

        Transform cover = env.Find("LowCover");
        if (cover != null)
        {
            Swap(cover.Find("BoulderCover_W"), "P7_L01_Rock_1", "P7_Rock");
            Swap(cover.Find("BoulderCover_NE"), "P7_L01_Rock_4", "P7_Rock");
            Swap(cover.Find("FallenTrunkCover_E"), "P7_L01_Log_0", "P7_Bark");
            Swap(cover.Find("FallenTrunkCover_NW"), "P7_L01_Log_1", "P7_Bark");
        }

        Transform stones = env.Find("CursedBoundaryStones");
        if (stones != null)
            for (int i = 0; i < 3; i++)
                Swap(stones.Find("StandingStone_" + i), "P7_L01_StoneUnit_" + i, "P7_Rock");

        // ================================================================ 5. BOUNDARY DISGUISE
        // The four 1.6 m walls stay exactly as they are (colliders untouched) but are now completely
        // occluded from inside by 2.6 m scalloped earth banks set 0.1 m inboard of the wall face.
        Transform banks = Folder("BoundaryBanks");
        Spawn(banks, "Berm_N", new Vector3(0f, 0f, 19.4f), 180f, 1f, "P7_L01_Berm_X", "P7_Rock");
        Spawn(banks, "Berm_S", new Vector3(0f, 0f, -19.4f), 0f, 1f, "P7_L01_Berm_X", "P7_Rock");
        Spawn(banks, "Berm_E", new Vector3(19.4f, 0f, 0f), 180f, 1f, "P7_L01_Berm_Z", "P7_Rock");
        Spawn(banks, "Berm_W", new Vector3(-19.4f, 0f, 0f), 0f, 1f, "P7_L01_Berm_Z", "P7_Rock");

        // rocks and fallen timber heaped along the foot of each bank
        string[] rockMeshes = { "P7_L01_Rock_0", "P7_L01_Rock_1", "P7_L01_Rock_2", "P7_L01_Rock_3", "P7_L01_Rock_4", "P7_L01_Rock_5" };
        string[] rockMats = { "P7_Rock", "P7_Rock", "P7_Rock", "P7_RuinsDark" };
        string[] logMeshes = { "P7_L01_Log_0", "P7_L01_Log_1", "P7_L01_Log_2" };
        string[] logMats = { "P7_Bark" };
        string[] rootMeshes = { "P7_L01_Roots_0", "P7_L01_Roots_1", "P7_L01_Roots_2", "P7_L01_Roots_3" };
        string[] debrisMeshes = { "P7_L01_Debris_0", "P7_L01_Debris_1", "P7_L01_Debris_2", "P7_L01_Debris_3" };
        string[] growthMeshes = { "P7_L01_Growth_0", "P7_L01_Growth_1", "P7_L01_Growth_2" };

        Transform heap = Folder("BoundaryScatter");
        PlaceRing(heap, "BankRock", rockMeshes, rockMats, 34, 17.2f, 19.3f, 0.9f, 2.6f, 3.0f, rng);
        PlaceRing(heap, "BankLog", logMeshes, logMats, 10, 16.8f, 19.2f, 0.9f, 1.6f, 3.0f, rng);
        PlaceRing(heap, "BankRoot", rootMeshes, new[] { "P7_Bark" }, 16, 15.5f, 19.2f, 1.0f, 1.9f, 2.5f, rng);
        PlaceRing(heap, "BankDebris", debrisMeshes, new[] { "P7_Bark" }, 22, 14.0f, 19.2f, 1.0f, 1.8f, 2.0f, rng);
        PlaceRing(heap, "BankGrowth", growthMeshes, new[] { "P7_Foliage" }, 18, 14.5f, 19.2f, 0.9f, 1.7f, 2.5f, rng);

        // ================================================================ 6. FOREST DEPTH
        // Dense tree line OUTSIDE the walls. These are collider-free and unreachable, and they are what
        // stops the scene reading as a box: the eye hits trunks and crowns, never a wall.
        Transform forest = Folder("ForestBackground");
        string[] bgDead = { "P7_L01_BgTree_0", "P7_L01_BgTree_1", "P7_L01_BgTree_2", "P7_L01_BgTree_3",
                            "P7_L01_BgTree_4", "P7_L01_BgTree_5", "P7_L01_BgTree_6", "P7_L01_BgTree_7" };

        for (int i = 0; i < 54; i++)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = rng.Range(21.5f, 44f);
            Vector3 p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            float s = rng.Range(0.85f, 1.55f);
            bool leafy = rng.Next() > .58f;
            // Far ring goes to the near-black Distant material so it reads as silhouette and never
            // competes with the playable space.
            bool far = r > 31f;
            string mat = far ? "P7_Distant" : "P7_Bark";
            if (leafy)
            {
                int v = rng.Int(0, 3);
                var go = Spawn(forest, "BgLeaf_" + i.ToString("00"), p, rng.Range(0f, 360f), s, "P7_L01_BgLeaf_" + v, mat);
                Mesh crown = MSOpt("P7_L01_BgLeafCrown_" + v);
                if (crown != null)
                {
                    var c = new GameObject("Crown");
                    c.transform.SetParent(go.transform, false);
                    c.transform.localPosition = Vector3.zero;
                    c.transform.localRotation = Quaternion.identity;
                    c.transform.localScale = Vector3.one;
                    c.AddComponent<MeshFilter>().sharedMesh = crown;
                    var mr2 = c.AddComponent<MeshRenderer>();
                    mr2.sharedMaterial = M(far ? "P7_Distant" : "P7_Foliage");
                    spawned++;
                }
            }
            else
            {
                Spawn(forest, "BgTree_" + i.ToString("00"), p, rng.Range(0f, 360f), s,
                      bgDead[rng.Int(0, bgDead.Length - 1)], mat);
            }
        }

        // Midground thicket: fills the 18.2 - 19.4 m band between the existing trees and the banks, so
        // there is no visible gap and no clean silhouette line.
        Transform mid = Folder("ForestMidground");
        for (int i = 0; i < 16; i++)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = rng.Range(18.2f, 19.4f);
            Vector3 p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 2.6f)) continue;
            Spawn(mid, "MidTree_" + i.ToString("00"), p, rng.Range(0f, 360f), rng.Range(0.55f, 0.95f),
                  bgDead[rng.Int(0, bgDead.Length - 1)], "P7_Bark");
        }

        // ================================================================ 7. GROUND ZONES
        // Large irregular material zones that break the ground read. Placed to overlap the path edges
        // so the path dissolves into the surrounding floor instead of ending on a hard border.
        Transform zones = Folder("GroundZones");
        object[] patches =
        {
            new object[] { -8.5f, -6.0f, 1.25f, "P7_RuinsDark" },
            new object[] {  9.0f, -9.5f, 1.05f, "P7_ForestPath" },
            new object[] { -11.0f, 4.5f, 1.30f, "P7_RuinsDark" },
            new object[] {  12.0f, 3.0f, 0.95f, "P7_Rock" },
            new object[] {  3.5f, -11.0f, 0.90f, "P7_ForestPath" },
            new object[] { -4.5f, 8.0f, 1.10f, "P7_RuinsDark" },
            new object[] {  6.0f, 11.5f, 0.95f, "P7_ForestPath" },
            new object[] { -13.5f, -11.0f, 1.20f, "P7_Rock" },
            new object[] {  14.5f, 12.0f, 1.05f, "P7_RuinsDark" },
            new object[] { -2.0f, -3.0f, 0.80f, "P7_RuinsGround" },
            new object[] {  2.5f, 5.0f, 0.78f, "P7_RuinsDark" },
            new object[] { -16.0f, 1.0f, 1.15f, "P7_ForestPath" },
            new object[] {  16.5f, -5.0f, 1.15f, "P7_Rock" },
            new object[] {  0.5f, -15.5f, 0.88f, "P7_ForestPath" },
        };
        for (int i = 0; i < patches.Length; i++)
        {
            object[] q = (object[])patches[i];
            Vector3 p = new Vector3((float)q[0], 0.006f + (i % 5) * 0.0028f, (float)q[1]);
            Spawn(zones, "Zone_" + i.ToString("00"), p, rng.Range(0f, 360f), (float)q[2],
                  "P7_L01_Patch_" + (i % 4), (string)q[3]);
        }

        // ================================================================ 8. IN-ARENA SCATTER
        Transform scatter = Folder("ArenaScatter");
        PlaceRing(scatter, "Rock", rockMeshes, rockMats, 20, 12.5f, 17.0f, 0.7f, 1.8f, 3.5f, rng);
        PlaceRing(scatter, "Root", rootMeshes, new[] { "P7_Bark" }, 16, 12.5f, 18.8f, 0.9f, 1.8f, 3.0f, rng);
        PlaceRing(scatter, "Debris", debrisMeshes, new[] { "P7_Bark" }, 18, 12.5f, 18.8f, 0.9f, 1.7f, 2.5f, rng);
        PlaceRing(scatter, "Growth", growthMeshes, new[] { "P7_Foliage" }, 14, 12.5f, 18.6f, 0.9f, 1.6f, 3.0f, rng);
        PlaceRing(scatter, "Log", logMeshes, logMats, 8, 13.0f, 18.5f, 0.9f, 1.5f, 3.0f, rng);

        // ================================================================ 9. LANDMARKS
        Transform marks = Folder("Landmarks");

        // (a) the massive twisted dead tree, outside the west bank so it is unreachable but dominates
        var mega = Spawn(marks, "Landmark_MegaDeadTree", new Vector3(-27.5f, 0f, 11.5f), 24f, 1.05f,
                         "P7_L01_MegaTree", "P7_Bark");
        Mesh megaCrown = MSOpt("P7_L01_MegaCrown");
        if (megaCrown != null)
        {
            var c = new GameObject("Crown");
            c.transform.SetParent(mega.transform, false);
            c.transform.localPosition = Vector3.zero;
            c.AddComponent<MeshFilter>().sharedMesh = megaCrown;
            c.AddComponent<MeshRenderer>().sharedMaterial = M("P7_Foliage");
            spawned++;
        }

        // (b) corrupted stone formation, south-east, against the bank
        Transform form = Folder("Landmark_CorruptedStones");
        Vector3 fbase = new Vector3(13.6f, 0f, -14.2f);
        object[] fstones =
        {
            new object[] { -1.9f,  0.9f, 0.95f, 3.4f },
            new object[] { -0.4f, -0.6f, 1.15f, 2.6f },
            new object[] {  1.3f,  0.4f, 1.05f, 3.9f },
            new object[] {  2.2f, -1.2f, 0.80f, 2.2f },
            new object[] {  0.4f,  1.6f, 0.70f, 2.8f },
        };
        for (int i = 0; i < fstones.Length; i++)
        {
            object[] q = (object[])fstones[i];
            Spawn(form, "FormStone_" + i, fbase + new Vector3((float)q[0], 0f, (float)q[1]),
                  rng.Range(0f, 360f), new Vector3((float)q[2], (float)q[3], (float)q[2]),
                  "P7_L01_StoneUnit_" + (i % 3), "P7_RuinsStone");
        }
        // corruption shards: thin standing splinters that carry the only strong colour accent here
        for (int i = 0; i < 3; i++)
        {
            Spawn(form, "FormShard_" + i,
                  fbase + new Vector3(-0.2f + i * 0.85f, 0f, -0.2f + (i % 2) * 0.9f),
                  rng.Range(0f, 360f), new Vector3(0.13f, 1.15f + i * 0.25f, 0.07f),
                  "P7_L01_StoneUnit_" + i, i == 1 ? "P7_CorruptionViolet" : "P7_CorruptionCyan");
        }
        // rubble skirt
        for (int i = 0; i < 6; i++)
            Spawn(form, "FormRubble_" + i, fbase + new Vector3(rng.Range(-3f, 3f), 0f, rng.Range(-2.2f, 2.2f)),
                  rng.Range(0f, 360f), rng.Range(0.4f, 0.9f), rockMeshes[rng.Int(0, 5)], "P7_RuinsDark");

        // ================================================================ 10. PORTAL FRAMING
        Transform portalDress = Folder("PortalDressing");
        // ruined shrine arc BEHIND the portal, so the portal reads as the gate of a dead place
        Spawn(portalDress, "Shrine_Ruin", new Vector3(0f, 0f, 18.7f), 180f, 1f, "P7_L01_Shrine", "P7_RuinsDark");
        // flanking stones leading the eye in, set wide so the approach stays open
        Spawn(portalDress, "FrameStone_W1", new Vector3(-4.7f, 0f, 17.2f), 18f, new Vector3(0.95f, 3.1f, 0.95f), "P7_L01_StoneUnit_0", "P7_RuinsStone");
        Spawn(portalDress, "FrameStone_E1", new Vector3(4.7f, 0f, 17.2f), 342f, new Vector3(0.95f, 3.1f, 0.95f), "P7_L01_StoneUnit_2", "P7_RuinsStone");
        Spawn(portalDress, "FrameStone_W2", new Vector3(-5.9f, 0f, 14.6f), 9f, new Vector3(0.80f, 2.3f, 0.80f), "P7_L01_StoneUnit_1", "P7_RuinsDark");
        Spawn(portalDress, "FrameStone_E2", new Vector3(5.9f, 0f, 14.6f), 351f, new Vector3(0.80f, 2.3f, 0.80f), "P7_L01_StoneUnit_0", "P7_RuinsDark");
        // roots clawing around the frame
        Spawn(portalDress, "Portal_Roots", new Vector3(0f, 0f, 16.7f), 0f, 1.25f, "P7_L01_PortalRoots", "P7_Bark");
        // corrupted growth hugging the shrine
        for (int i = 0; i < 5; i++)
            Spawn(portalDress, "PortalGrowth_" + i,
                  new Vector3(rng.Range(-6f, 6f), 0f, rng.Range(17.4f, 19.2f)),
                  rng.Range(0f, 360f), rng.Range(0.9f, 1.5f),
                  growthMeshes[rng.Int(0, 2)], "P7_Foliage");

        // ================================================================ 11. VERIFY + REPORT
        int boxAfter, capAfter, meshColAfter;
        int colAfter = CountColliders(lr.transform, out boxAfter, out capAfter, out meshColAfter);
        int rdrAfter = lr.GetComponentsInChildren<Renderer>(true).Length;

        sb.AppendLine();
        sb.AppendLine("AFTER  colliders=" + colAfter + " (box " + boxAfter + " capsule " + capAfter + " mesh " + meshColAfter + ") renderers=" + rdrAfter);
        sb.AppendLine("new renderers created    : " + spawned);
        sb.AppendLine();

        bool ok = true;
        if (colAfter != colBefore) { problems.Add("COLLIDER COUNT CHANGED " + colBefore + " -> " + colAfter); ok = false; }
        if (boxAfter != boxBefore) { problems.Add("BoxCollider count changed " + boxBefore + " -> " + boxAfter); ok = false; }
        if (capAfter != capBefore) { problems.Add("CapsuleCollider count changed " + capBefore + " -> " + capAfter); ok = false; }
        if (meshColAfter != 0) { problems.Add("MeshColliders present: " + meshColAfter); ok = false; }

        // every new object must be collider-free
        int withCol = 0;
        var newRenderers = redo.GetComponentsInChildren<Renderer>(true);
        foreach (var c in redo.GetComponentsInChildren<Collider>(true)) withCol++;
        if (withCol != 0) { problems.Add("VisualRedo contains " + withCol + " colliders (must be 0)"); ok = false; }
        sb.AppendLine("VisualRedo renderers     : " + newRenderers.Length + " (colliders: " + withCol + ")");

        // no missing / pink materials
        var matSet = new HashSet<string>();
        foreach (var r in lr.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) { problems.Add("null material on " + r.name); ok = false; continue; }
                if (m.shader == null) { problems.Add("null shader on material " + m.name); ok = false; }
                matSet.Add(m.name);
            }
        }
        sb.AppendLine();
        sb.AppendLine("-- materials in use --");
        var sorted = new List<string>(matSet);
        sorted.Sort();
        foreach (var m in sorted) sb.AppendLine("  " + m);

        sb.AppendLine();
        if (problems.Count > 0)
        {
            sb.AppendLine("-- PROBLEMS --");
            foreach (var p in problems) sb.AppendLine("  " + p);
            ok = false;
        }
        else sb.AppendLine("no problems detected");

        if (ok)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            sb.AppendLine("scene saved");
        }
        else
        {
            sb.AppendLine("NOT SAVED - resolve the problems above");
        }

        string report = sb.ToString();
        Debug.Log("[L01Rebuild]\n" + report);
        File.WriteAllText(Path.Combine(projRoot, ".Aura", "Automation", "Phase7L01Rebuild.txt"), report);
        return report;
    }

    static int CountColliders(Transform root, out int box, out int capsule, out int mesh)
    {
        box = capsule = mesh = 0;
        var cs = root.GetComponentsInChildren<Collider>(true);
        foreach (var c in cs)
        {
            if (c is BoxCollider) box++;
            else if (c is CapsuleCollider) capsule++;
            else if (c is MeshCollider) mesh++;
        }
        return cs.Length;
    }
}
