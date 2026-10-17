using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Level01 art-direction pass.
//
// Goal: take the approved gameplay layout and make it read like a dense cursed forest instead of a
// pastel greybox arena, without touching a single gameplay contract.
//
// SAFETY CONTRACT (enforced by this driver):
//   * No transform is moved, rotated or rescaled on any object that owns a Collider.
//   * No collider is added, removed or resized anywhere; nothing under VisualRedo has a collider.
//   * Player, Portal, WaveManager, Lighting and FutureGameplayMarkers are never touched.
//   * Only VisualRedo (the decoration layer) is deleted and re-authored; RNG is seeded so a re-run
//     produces byte-identical placement.
//   * No material asset is created or edited. Meshes are drawn with the existing calibrated P7_* set.
public static class Level01ArtPass
{
    const string ScenePath = "Assets/Scenes/Level01_CursedForest.unity";
    const string MeshDir = "Assets/Game/Models/Level01Art/";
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
    static readonly List<string> notes = new List<string>();
    static Transform env, redo;
    static int spawned, lights;

    // Gameplay anchors decoration must stay clear of.
    static readonly Vector2[] KeepClear =
    {
        new Vector2(-15f, 13f),  // EnemySpawn_1
        new Vector2(0f, 16f),    // EnemySpawn_2
        new Vector2(15f, 10f),   // EnemySpawn_3
        new Vector2(-16f, -3f),  // EnemySpawn_4
        new Vector2(0f, -13f),   // PlayerSpawn
        new Vector2(0f, 16.7f),  // Portal
    };

    static readonly string[] TreeMesh =
    {
        "L01A_Tree_0", "L01A_Tree_1", "L01A_Tree_2", "L01A_Tree_3", "L01A_Tree_4",
        "L01A_Tree_5", "L01A_Tree_6", "L01A_Tree_7", "L01A_Tree_8"
    };
    // 6..8 are the dead variants and carry no crown mesh.
    static readonly string[] CrownMesh =
    {
        "L01A_TreeCrown_0", "L01A_TreeCrown_1", "L01A_TreeCrown_2",
        "L01A_TreeCrown_3", "L01A_TreeCrown_4", "L01A_TreeCrown_5"
    };
    static readonly string[] SaplingMesh = { "L01A_Sapling_0", "L01A_Sapling_1", "L01A_Sapling_2" };
    static readonly string[] SaplingCrownMesh = { "L01A_SaplingCrown_0", "L01A_SaplingCrown_1", "L01A_SaplingCrown_2" };
    static readonly string[] DomeMesh = { "L01A_Dome_0", "L01A_Dome_1", "L01A_Dome_2", "L01A_Dome_3", "L01A_Dome_4", "L01A_Dome_5" };
    static readonly string[] ShrubMesh = { "L01A_Shrub_0", "L01A_Shrub_1", "L01A_Shrub_2", "L01A_Shrub_3" };
    static readonly string[] FernMesh = { "L01A_Fern_0", "L01A_Fern_1", "L01A_Fern_2", "L01A_Fern_3" };
    static readonly string[] RootMesh = { "L01A_RootSprawl_0", "L01A_RootSprawl_1", "L01A_RootSprawl_2", "L01A_RootSprawl_3" };
    static readonly string[] BridgeMesh = { "L01A_RootBridge_0", "L01A_RootBridge_1" };
    static readonly string[] DebrisMesh = { "L01A_Debris_0", "L01A_Debris_1", "L01A_Debris_2" };
    static readonly string[] BoulderMesh = { "L01A_Boulder_0", "L01A_Boulder_1", "L01A_Boulder_2", "L01A_Boulder_3", "L01A_Boulder_4" };
    static readonly string[] CanopyMesh = { "L01A_Canopy_0", "L01A_Canopy_1", "L01A_Canopy_2", "L01A_Canopy_3" };
    static readonly string[] CoralMesh = { "L01A_CorruptCoral_0", "L01A_CorruptCoral_1", "L01A_CorruptCoral_2" };
    static readonly string[] SplinterMesh = { "L01A_Splinter_0", "L01A_Splinter_1", "L01A_Splinter_2" };
    static readonly string[] MenhirMesh = { "L01A_Menhir_0", "L01A_Menhir_1", "L01A_Menhir_2" };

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

    // A tree: bark body plus an optional crown child (bark and foliage cannot share a renderer).
    static GameObject SpawnTree(Transform parent, string name, Vector3 pos, float rotY, float scale,
                                string barkMesh, string crownMesh, string barkMat, string crownMat)
    {
        var go = Spawn(parent, name, pos, rotY, scale, barkMesh, barkMat);
        if (!string.IsNullOrEmpty(crownMesh))
        {
            Mesh c = MSOpt(crownMesh);
            if (c != null)
            {
                var cr = new GameObject("Crown");
                cr.transform.SetParent(go.transform, false);
                cr.transform.localPosition = Vector3.zero;
                cr.transform.localRotation = Quaternion.identity;
                cr.transform.localScale = Vector3.one;
                cr.AddComponent<MeshFilter>().sharedMesh = c;
                var mr = cr.AddComponent<MeshRenderer>();
                mr.sharedMaterial = M(crownMat);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                mr.receiveShadows = true;
                spawned++;
            }
        }
        return go;
    }

    static bool ClearOf(Vector2 p, float pad)
    {
        for (int i = 0; i < KeepClear.Length; i++)
            if ((p - KeepClear[i]).magnitude < pad) return false;
        return true;
    }

    // Decoration is only allowed outside the combat floor so the central clearing stays readable.
    static bool EdgeOk(Vector3 p, float pad)
    {
        if (Mathf.Abs(p.x) < 7f && p.z > -18f && p.z < 13f) return false;
        return ClearOf(new Vector2(p.x, p.z), pad);
    }

    // Point on a square annulus |x| or |z| in [minC, maxC]. Everything at chebyshev > 19.5 is outside
    // the boundary walls and therefore unreachable, which is how big visual-only trunks are placed
    // without the player ever being able to walk through them.
    static Vector3 ChebPoint(Rng rng, float minC, float maxC)
    {
        int side = rng.Int(0, 3);
        float c = rng.Range(minC, maxC);
        float t = rng.Range(-c, c);
        switch (side)
        {
            case 0: return new Vector3(t, 0f, c);
            case 1: return new Vector3(t, 0f, -c);
            case 2: return new Vector3(c, 0f, t);
            default: return new Vector3(-c, 0f, t);
        }
    }

    // The portal must stay visible from the arena, so the north tree line keeps a window open.
    static bool PortalWindow(Vector3 p)
    {
        return !(p.z > 18.0f && Mathf.Abs(p.x) < 6.5f);
    }

    // Centreline of the trail. Matches the existing ApproachPath meander over its own span and then
    // continues straightening as it converges on the gate.
    static float PathCentre(float z)
    {
        float t = Mathf.Clamp01((z + 19.5f) / 35.7f);
        float x = Mathf.Sin(t * 2.9f + 0.6f) * 1.70f + Mathf.Sin(t * 6.6f + 2.1f) * 0.55f;
        x *= Mathf.Lerp(1f, 0.15f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 1f, t)));
        return x;
    }

    // ------------------------------------------------------------------ entry point

    public static string Execute()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            return "ABORT: active scene is '" + scene.path + "', expected '" + ScenePath + "'";

        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        string bdir = Path.Combine(projRoot, ".Aura", "Automation", "Backup");
        Directory.CreateDirectory(bdir);
        string dst = Path.Combine(bdir, "Level01_CursedForest.pre_artpass.unity");
        string src = Path.Combine(projRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(dst)) { File.Copy(src, dst, false); sb.AppendLine("backup: " + dst); }
        else sb.AppendLine("backup already present: " + dst);

        var lr = GameObject.Find("LevelRoot");
        if (lr == null) return "ABORT: LevelRoot not found";
        env = lr.transform.Find("Environment");
        if (env == null) return "ABORT: Environment not found";

        int boxBefore, capBefore, meshColBefore;
        int colBefore = CountColliders(lr.transform, out boxBefore, out capBefore, out meshColBefore);
        int rdrBefore = lr.GetComponentsInChildren<Renderer>(true).Length;
        sb.AppendLine("BEFORE colliders=" + colBefore + " (box " + boxBefore + " capsule " + capBefore
                      + " mesh " + meshColBefore + ") renderers=" + rdrBefore);

        // Idempotent: drop the previous decoration layer entirely.
        Transform oldRedo = env.Find("VisualRedo");
        if (oldRedo != null) UnityEngine.Object.DestroyImmediate(oldRedo.gameObject);

        var redoGo = new GameObject("VisualRedo");
        redoGo.transform.SetParent(env, false);
        redoGo.transform.position = Vector3.zero;
        redoGo.transform.rotation = Quaternion.identity;
        redoGo.transform.localScale = Vector3.one;
        redo = redoGo.transform;

        var rng = new Rng(20280311);
        int guard = 0; // shared rejection-sampling guard, reset before every loop

        // ================================================================ 1. GROUND CARPET
        // The old flat 11-25 m polygons baked into a quilt. This replaces them with many small organic
        // domes whose perimeter settles onto the ground plane, so a worn trail and soil variation read
        // as growth and wear instead of as pasted decals.
        Transform carpet = Folder("GroundCarpet");

        // (0) packed-earth clearing floor. In the reference the clearing reads as warm trodden dirt with
        //     stones and roots on it, not as lawn. Large low domes that overlap into one continuous
        //     surface give that, while their irregular perimeters keep any single edge from reading.
        int floor = 0; guard = 0;
        while (floor < 22 && guard++ < 900)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = Mathf.Sqrt(rng.Next()) * 13.5f;
            var p = new Vector3(Mathf.Cos(a) * r, 0.008f + (floor % 4) * 0.0025f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 1.4f)) continue;
            Spawn(carpet, "Floor_" + floor.ToString("00"), p, rng.Range(0f, 360f),
                  new Vector3(rng.Range(3.5f, 8.5f), rng.Range(.35f, .70f), rng.Range(3.5f, 8.5f)),
                  DomeMesh[rng.Int(0, DomeMesh.Length - 1)], "P7_ForestPath");
            floor++;
        }

        // (a) the trail itself: the most worn strip of that floor, wandering, widening into the gate apron
        int trail = 0;
        const int trailSteps = 44;
        for (int i = 0; i <= trailSteps; i++)
        {
            float t = (float)i / trailSteps;
            float z = Mathf.Lerp(-19.4f, 16.2f, t);
            float cx = PathCentre(z);
            float w = 2.10f + Mathf.Sin(t * 5.1f + 1.2f) * .45f;
            w *= Mathf.Lerp(0.85f, 2.20f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.74f, 1f, t)));
            var p = new Vector3(cx + rng.Range(-.30f, .30f), 0.020f + (i % 4) * 0.0035f, z);
            Spawn(carpet, "Trail_" + trail.ToString("00"), p, rng.Range(0f, 360f),
                  new Vector3(w * rng.Range(.95f, 1.25f), rng.Range(.55f, .95f), w * rng.Range(.95f, 1.25f)),
                  DomeMesh[rng.Int(0, DomeMesh.Length - 1)], "P7_ForestPath");
            trail++;
            // side lobes break the ribbon edge into bites
            if (rng.Next() > .55f)
            {
                float sx = cx + (rng.Next() > .5f ? 1f : -1f) * w * rng.Range(.70f, 1.15f);
                Spawn(carpet, "TrailLobe_" + trail.ToString("00"),
                      new Vector3(sx, 0.018f + (i % 3) * 0.004f, z + rng.Range(-.5f, .5f)),
                      rng.Range(0f, 360f),
                      new Vector3(rng.Range(.9f, 1.8f), rng.Range(.45f, .8f), rng.Range(.9f, 1.8f)),
                      DomeMesh[rng.Int(0, DomeMesh.Length - 1)], "P7_ForestPath");
                trail++;
            }
        }

        // (b) damp soil / moss: kept out of the clearing centre and pushed out to frame it in shadow
        int soil = 0; guard = 0;
        while (soil < 28 && guard++ < 900)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = 8.5f + Mathf.Sqrt(rng.Next()) * 10.5f;
            var p = new Vector3(Mathf.Cos(a) * r, 0.016f + (soil % 5) * 0.003f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 1.6f)) continue;
            // keep the trail legible: no dark soil straddling its centreline
            if (Mathf.Abs(p.x - PathCentre(p.z)) < 1.5f) continue;
            Spawn(carpet, "Soil_" + soil.ToString("00"), p, rng.Range(0f, 360f),
                  new Vector3(rng.Range(1.5f, 3.6f), rng.Range(.45f, .85f), rng.Range(1.5f, 3.6f)),
                  DomeMesh[rng.Int(0, DomeMesh.Length - 1)], "P7_RuinsGround");
            soil++;
        }

        // (c) a restrained amount of the violet-grey tone, kept small so it never re-forms the quilt
        int damp = 0; guard = 0;
        while (damp < 9 && guard++ < 400)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = rng.Range(10f, 19.0f);
            var p = new Vector3(Mathf.Cos(a) * r, 0.014f + (damp % 4) * 0.003f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 1.6f)) continue;
            Spawn(carpet, "Damp_" + damp.ToString("00"), p, rng.Range(0f, 360f),
                  new Vector3(rng.Range(.9f, 1.9f), rng.Range(.40f, .70f), rng.Range(.9f, 1.9f)),
                  DomeMesh[rng.Int(0, DomeMesh.Length - 1)], "P7_RuinsDark");
            damp++;
        }

        // ================================================================ 2. LITTER AND ROOTS
        Transform litter = Folder("GroundLitter");
        string[] rockMats = { "P7_Rock", "P7_Rock", "P7_RuinsStone", "P7_RuinsDark" };

        int boulders = 0; guard = 0;
        while (boulders < 54 && guard++ < 1400)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            // biased outward: the clearing centre keeps only small stones
            float r = rng.Next() > .35f ? rng.Range(12.5f, 19.3f) : rng.Range(4f, 12.5f);
            var p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 2.2f)) continue;
            float s = r < 12.5f ? rng.Range(.22f, .52f) : rng.Range(.32f, 1.05f);
            Spawn(litter, "Boulder_" + boulders.ToString("00"), new Vector3(p.x, -0.14f * s, p.z),
                  rng.Range(0f, 360f), new Vector3(s * rng.Range(.9f, 1.4f), s, s * rng.Range(.9f, 1.4f)),
                  BoulderMesh[rng.Int(0, BoulderMesh.Length - 1)],
                  rockMats[rng.Int(0, rockMats.Length - 1)]);
            boulders++;
        }

        int roots = 0; guard = 0;
        while (roots < 22 && guard++ < 700)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = rng.Range(6f, 19.2f);
            var p = new Vector3(Mathf.Cos(a) * r, 0.02f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 2.0f)) continue;
            Spawn(litter, "Root_" + roots.ToString("00"), p, rng.Range(0f, 360f), rng.Range(1.3f, 3.5f),
                  RootMesh[rng.Int(0, RootMesh.Length - 1)], "P7_Bark");
            roots++;
        }

        // long roots crossing the ground: the strongest foreground cue
        int bridges = 0; guard = 0;
        while (bridges < 9 && guard++ < 300)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = rng.Range(7f, 18.5f);
            var p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 2.6f)) continue;
            Spawn(litter, "RootBridge_" + bridges.ToString("00"), p, rng.Range(0f, 360f),
                  rng.Range(.75f, 1.15f), BridgeMesh[rng.Int(0, BridgeMesh.Length - 1)], "P7_Bark");
            bridges++;
        }

        int debris = 0; guard = 0;
        while (debris < 32 && guard++ < 900)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = Mathf.Sqrt(rng.Next()) * 19.2f;
            var p = new Vector3(Mathf.Cos(a) * r, 0.02f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 1.4f)) continue;
            Spawn(litter, "Debris_" + debris.ToString("00"), p, rng.Range(0f, 360f),
                  rng.Range(.9f, 2.4f), DebrisMesh[rng.Int(0, DebrisMesh.Length - 1)], "P7_Bark");
            debris++;
        }

        // ================================================================ 3. UNDERSTORY
        // Shrubs and ferns thicken toward the rim. The dark clumps at the very edge are what stop the
        // eye finding the boundary wall.
        Transform under = Folder("Understory");

        int shrubs = 0; guard = 0;
        while (shrubs < 54 && guard++ < 1600)
        {
            var p = ChebPoint(rng, 13.0f, 19.4f);
            if (!PortalWindow(p)) continue;
            if (!ClearOf(new Vector2(p.x, p.z), 2.4f)) continue;
            bool dark = p.magnitude > 17.0f && rng.Next() > .42f;
            Spawn(under, (dark ? "ShrubDark_" : "Shrub_") + shrubs.ToString("00"),
                  new Vector3(p.x, -0.05f, p.z), rng.Range(0f, 360f), rng.Range(.85f, 1.9f),
                  ShrubMesh[rng.Int(0, ShrubMesh.Length - 1)], dark ? "P7_Distant" : "P7_Foliage");
            shrubs++;
        }

        int ferns = 0; guard = 0;
        while (ferns < 62 && guard++ < 1600)
        {
            float a = rng.Range(0f, Mathf.PI * 2f);
            float r = Mathf.Sqrt(rng.Next()) * 19.2f;
            var p = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            if (!ClearOf(new Vector2(p.x, p.z), 1.3f)) continue;
            bool dark = r > 16.5f && rng.Next() > .5f;
            Spawn(under, "Fern_" + ferns.ToString("00"), new Vector3(p.x, 0.02f, p.z),
                  rng.Range(0f, 360f), rng.Range(.9f, 2.1f),
                  FernMesh[rng.Int(0, FernMesh.Length - 1)], dark ? "P7_Distant" : "P7_Foliage");
            ferns++;
        }

        int saps = 0; guard = 0;
        while (saps < 24 && guard++ < 800)
        {
            var p = ChebPoint(rng, 13.2f, 19.3f);
            if (!PortalWindow(p)) continue;
            if (!ClearOf(new Vector2(p.x, p.z), 2.6f)) continue;
            int v = rng.Int(0, 2);
            SpawnTree(under, "Sapling_" + saps.ToString("00"), new Vector3(p.x, -0.05f, p.z),
                      rng.Range(0f, 360f), rng.Range(.8f, 1.5f),
                      SaplingMesh[v], SaplingCrownMesh[v], "P7_Bark", "P7_Foliage");
            saps++;
        }

        // ================================================================ 4. TREE WALL
        // Every big trunk sits at chebyshev > 19.5, i.e. outside the boundary walls, so it can never be
        // walked through. Their crowns overhang the clearing and close the sky.
        Transform forest = Folder("ForestWall");

        int near = 0; guard = 0;
        while (near < 44 && guard++ < 2000)
        {
            var p = ChebPoint(rng, 19.7f, 23.2f);
            if (!PortalWindow(p)) continue;
            int v = rng.Int(0, TreeMesh.Length - 1);
            // Roughly a third of the near crowns go to the near-black Distant tone. That value split is
            // what gives the tree line depth instead of reading as one flat green mass.
            bool darkCrown = rng.Next() > .66f && v < CrownMesh.Length;
            SpawnTree(forest, "Tree_" + near.ToString("00"),
                      new Vector3(p.x, -0.20f, p.z), rng.Range(0f, 360f), rng.Range(.85f, 1.25f),
                      TreeMesh[v], v < CrownMesh.Length ? CrownMesh[v] : null,
                      "P7_Bark", darkCrown ? "P7_Distant" : "P7_Foliage");
            near++;
        }

        int mid = 0; guard = 0;
        while (mid < 26 && guard++ < 1200)
        {
            var p = ChebPoint(rng, 23.5f, 30.0f);
            int v = rng.Int(0, TreeMesh.Length - 1);
            bool darkCrown = rng.Next() > .55f && v < CrownMesh.Length;
            SpawnTree(forest, "TreeMid_" + mid.ToString("00"),
                      new Vector3(p.x, -0.30f, p.z), rng.Range(0f, 360f), rng.Range(.95f, 1.35f),
                      TreeMesh[v], v < CrownMesh.Length ? CrownMesh[v] : null,
                      "P7_Bark", darkCrown ? "P7_Distant" : "P7_Foliage");
            mid++;
        }

        int far = 0; guard = 0;
        while (far < 30 && guard++ < 1200)
        {
            var p = ChebPoint(rng, 30.5f, 46.0f);
            int v = rng.Int(0, TreeMesh.Length - 1);
            SpawnTree(forest, "TreeFar_" + far.ToString("00"),
                      new Vector3(p.x, -0.40f, p.z), rng.Range(0f, 360f), rng.Range(1.05f, 1.50f),
                      TreeMesh[v], v < CrownMesh.Length ? CrownMesh[v] : null, "P7_Distant", "P7_Distant");
            far++;
        }

        // two colossi flanking the gate, rooted in the bank, well outside the wall
        SpawnTree(forest, "GateTree_W", new Vector3(-6.4f, -0.25f, 20.6f), 18f, 1.32f,
                  TreeMesh[2], CrownMesh[2], "P7_Bark", "P7_Foliage");
        SpawnTree(forest, "GateTree_E", new Vector3(6.4f, -0.25f, 20.6f), 342f, 1.26f,
                  TreeMesh[4], CrownMesh[4], "P7_Bark", "P7_Foliage");

        // ================================================================ 5. CANOPY
        // Overhead foliage mass. This is what removes the open sky that made the arena read as a box.
        Transform canopy = Folder("Canopy");
        int cn = 0; guard = 0;
        while (cn < 9 && guard++ < 600)
        {
            var p = ChebPoint(rng, 15.0f, 22.5f);
            if (!PortalWindow(p)) continue;
            Spawn(canopy, "CanopyRim_" + cn.ToString("00"),
                  new Vector3(p.x, rng.Range(10.0f, 14.5f), p.z), rng.Range(0f, 360f),
                  rng.Range(1.00f, 1.65f), CanopyMesh[rng.Int(0, CanopyMesh.Length - 1)], "P7_Foliage");
            cn++;
        }
        // The clearing stays open to the sky (that is what keeps it readable and lit); the canopy only
        // overhangs its edge, framing the top of the FPS view without roofing the combat floor.
        for (int i = 0; i < 3; i++)
        {
            float a = (i / 3f) * Mathf.PI * 2f + .4f;
            float r = rng.Range(15.5f, 19.5f);
            Spawn(canopy, "CanopyOver_" + i.ToString("00"),
                  new Vector3(Mathf.Cos(a) * r, rng.Range(9.5f, 13.5f), Mathf.Sin(a) * r),
                  rng.Range(0f, 360f), rng.Range(1.10f, 1.60f),
                  CanopyMesh[rng.Int(0, CanopyMesh.Length - 1)], "P7_Foliage");
        }
        for (int i = 0; i < 6; i++)
        {
            var p = ChebPoint(rng, 24f, 34f);
            Spawn(canopy, "CanopyFar_" + i.ToString("00"),
                  new Vector3(p.x, rng.Range(13.0f, 19.0f), p.z), rng.Range(0f, 360f),
                  rng.Range(1.40f, 2.10f), CanopyMesh[rng.Int(0, CanopyMesh.Length - 1)], "P7_Distant");
        }

        // ================================================================ 6. BOUNDARY RIDGE
        // The four pale scalloped berms are replaced by a lumpy dark embankment whose crest height and
        // crest line wander, so there is no level top edge to read as a retaining wall. The boundary
        // colliders behind them are untouched.
        Transform ridges = Folder("BoundaryRidge");
        Spawn(ridges, "Ridge_N", new Vector3(0f, 0f, 19.5f), 0f, 1f, "L01A_Ridge_X", "P7_RuinsDark");
        Spawn(ridges, "Ridge_S", new Vector3(0f, 0f, -19.5f), 180f, 1f, "L01A_Ridge_X", "P7_RuinsDark");
        Spawn(ridges, "Ridge_E", new Vector3(19.5f, 0f, 0f), 0f, 1f, "L01A_Ridge_Z", "P7_RuinsDark");
        Spawn(ridges, "Ridge_W", new Vector3(-19.5f, 0f, 0f), 180f, 1f, "L01A_Ridge_Z", "P7_RuinsDark");

        // rock and root spill climbing the inner face so the bank never reads as one smooth surface
        int spill = 0; guard = 0;
        while (spill < 30 && guard++ < 900)
        {
            var p = ChebPoint(rng, 18.6f, 21.0f);
            if (!PortalWindow(p)) continue;
            if (!ClearOf(new Vector2(p.x, p.z), 2.6f)) continue;
            float s = rng.Range(.45f, 1.30f);
            Spawn(ridges, "BankRock_" + spill.ToString("00"),
                  new Vector3(p.x, rng.Range(-.10f, .70f) * s, p.z), rng.Range(0f, 360f),
                  new Vector3(s, s * rng.Range(.7f, 1.1f), s),
                  BoulderMesh[rng.Int(0, BoulderMesh.Length - 1)],
                  rng.Next() > .45f ? "P7_Rock" : "P7_RuinsStone");
            spill++;
        }
        int broot = 0; guard = 0;
        while (broot < 14 && guard++ < 400)
        {
            var p = ChebPoint(rng, 17.0f, 20.0f);
            if (!PortalWindow(p) || !ClearOf(new Vector2(p.x, p.z), 2.2f)) continue;
            Spawn(ridges, "BankRoot_" + broot.ToString("00"),
                  new Vector3(p.x, 0f, p.z), rng.Range(0f, 360f), rng.Range(.8f, 1.6f),
                  RootMesh[rng.Int(0, RootMesh.Length - 1)], "P7_Bark");
            broot++;
        }

        // ================================================================ 7. PORTAL COMPOSITION
        // The gate becomes the focal point: ruined arch, flanking masonry, broken paving, torches and a
        // restrained violet accent. No portal gameplay object is touched: this is all decoration
        // standing around the existing Portal, and nothing occludes the LockedVisual/UnlockedVisual.
        Transform gate = Folder("PortalFraming");

        Spawn(gate, "RuinArch", new Vector3(0f, 0f, 17.0f), 0f, 1f, "L01A_PortalArch", "P7_RuinsStone");

        // flanking masonry, running outward from the arch piers
        Spawn(gate, "RuinWall_W1", new Vector3(-2.90f, 0f, 17.0f), 180f, 1f, "L01A_RuinWall_0", "P7_RuinsDark");
        Spawn(gate, "RuinWall_E1", new Vector3(2.90f, 0f, 17.0f), 0f, 1f, "L01A_RuinWall_1", "P7_RuinsDark");
        Spawn(gate, "RuinWall_W2", new Vector3(-9.20f, 0f, 18.9f), 180f, 1f, "L01A_RuinWall_2", "P7_RuinsDark");
        Spawn(gate, "RuinWall_E2", new Vector3(9.20f, 0f, 18.9f), 0f, 1f, "L01A_RuinWall_2", "P7_RuinsDark");

        // broken paving apron leading in
        string[] paveMat = { "P7_RuinsStone", "P7_RuinsDark", "P7_RuinsGround" };
        for (int i = 0; i < 4; i++)
            Spawn(gate, "Paving_" + i, new Vector3(PathCentre(11.0f + i * 1.9f), 0f, 11.0f + i * 1.9f),
                  rng.Range(0f, 360f), 1f, "L01A_Paving_" + (i % 3), paveMat[i % 3]);

        // menhirs leading the eye
        Spawn(gate, "Menhir_W1", new Vector3(-5.2f, 0f, 18.4f), 14f, new Vector3(.95f, 4.4f, .95f), MenhirMesh[0], "P7_RuinsStone");
        Spawn(gate, "Menhir_E1", new Vector3(5.2f, 0f, 18.4f), 346f, new Vector3(.95f, 4.9f, .95f), MenhirMesh[1], "P7_RuinsStone");
        Spawn(gate, "Menhir_W2", new Vector3(-8.4f, 0f, 16.6f), 22f, new Vector3(.80f, 3.4f, .80f), MenhirMesh[2], "P7_RuinsDark");
        Spawn(gate, "Menhir_E2", new Vector3(8.4f, 0f, 16.6f), 338f, new Vector3(.80f, 3.1f, .80f), MenhirMesh[0], "P7_RuinsDark");

        // roots clawing across the apron: kept on the flanks and low, so nothing crosses the aperture
        for (int i = 0; i < 4; i++)
        {
            float side = (i % 2 == 0) ? -1f : 1f;
            Spawn(gate, "GateRoot_" + i,
                  new Vector3(side * rng.Range(4.6f, 6.6f), -0.20f, rng.Range(11.5f, 16.2f)),
                  rng.Range(0f, 360f), rng.Range(.45f, .70f),
                  BridgeMesh[rng.Int(0, BridgeMesh.Length - 1)], "P7_Bark");
        }

        // braziers: stone bowl, emissive core, small warm local light
        float[,] braz =
        {
            { -3.35f, 15.35f }, { 3.35f, 15.35f },
            { -4.40f, 10.60f }, { 4.40f, 10.60f }
        };
        for (int i = 0; i < 4; i++)
        {
            Vector3 bp = new Vector3(braz[i, 0], 0f, braz[i, 1]);
            Spawn(gate, "Brazier_" + i, bp, rng.Range(0f, 360f), 1f, "L01A_Brazier", "P7_RuinsDark");

            var flame = Spawn(gate, "Flame_" + i, bp + new Vector3(0f, 0.52f, 0f), rng.Range(0f, 360f),
                              new Vector3(.17f, .30f, .17f), "L01A_Splinter_0", "P7_MuzzleFlash");
            flame.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var lg = new GameObject("BrazierLight_" + i);
            lg.transform.SetParent(gate, false);
            lg.transform.localPosition = bp + new Vector3(0f, 0.75f, 0f);
            var lt = lg.AddComponent<Light>();
            lt.type = LightType.Point;
            lt.color = new Color(1.00f, 0.58f, 0.24f);
            lt.intensity = 1.15f;
            lt.range = 4.2f;
            lt.shadows = LightShadows.None;
            lights++;
        }

        // restrained corruption at the gate
        Spawn(gate, "GateCorrupt_W", new Vector3(-2.25f, 0f, 16.2f), 40f, 1.35f, CoralMesh[0], "P7_CorruptionViolet");
        Spawn(gate, "GateCorrupt_E", new Vector3(2.35f, 0f, 16.3f), 200f, 1.20f, CoralMesh[1], "P7_CorruptionViolet");
        Spawn(gate, "GateCorrupt_N", new Vector3(-0.30f, 0f, 18.6f), 300f, 1.05f, CoralMesh[2], "P7_CorruptionViolet");
        Spawn(gate, "GateSplinter_W", new Vector3(-2.55f, 0f, 16.45f), 8f,
              new Vector3(.9f, 2.3f, .9f), SplinterMesh[1], "P7_CorruptionViolet");
        Spawn(gate, "GateSplinter_E", new Vector3(2.62f, 0f, 16.35f), 352f,
              new Vector3(.9f, 1.8f, .9f), SplinterMesh[2], "P7_CorruptionViolet");

        // ================================================================ 8. SECONDARY LANDMARKS
        // (a) the colossal corrupted tree, north-west, rooted behind the bank
        Transform marks = Folder("Landmarks");
        SpawnTree(marks, "Landmark_MegaCorruptedTree", new Vector3(-7.6f, -0.35f, 22.4f), 21f, 1.05f,
                  "L01A_MegaTree", "L01A_MegaCrown", "P7_Bark", "P7_Foliage");
        for (int i = 0; i < 5; i++)
        {
            float a = Mathf.Lerp(150f, 400f, i / 5f) * Mathf.Deg2Rad;
            Spawn(marks, "MegaRootGlow_" + i,
                  new Vector3(-7.6f + Mathf.Cos(a) * 4.2f, 0f, 18.9f + Mathf.Sin(a) * 1.6f),
                  rng.Range(0f, 360f), rng.Range(.85f, 1.45f),
                  CoralMesh[rng.Int(0, 2)], "P7_CorruptionViolet");
        }
        for (int i = 0; i < 3; i++)
            Spawn(marks, "MegaSplinter_" + i,
                  new Vector3(-7.6f + rng.Range(-3.6f, 3.6f), 0f, 18.5f + rng.Range(-1.2f, 1.2f)),
                  rng.Range(0f, 360f), new Vector3(.9f, rng.Range(2.2f, 3.4f), .9f),
                  SplinterMesh[rng.Int(0, 2)], "P7_CorruptionViolet");

        // (b) the corrupted stone formation, south-east, now backed by a tall tree and lit by violet
        Vector3 fbase = new Vector3(13.6f, 0f, -14.2f);
        float[,] fstones =
        {
            { -2.10f, 0.90f, 0.92f, 3.60f }, { -0.40f, -0.70f, 1.10f, 2.90f },
            { 1.40f, 0.50f, 1.00f, 4.40f }, { 2.40f, -1.30f, 0.78f, 2.40f },
            { 0.45f, 1.70f, 0.72f, 3.10f }
        };
        for (int i = 0; i < 5; i++)
        {
            Spawn(marks, "FormStone_" + i,
                  fbase + new Vector3(fstones[i, 0], 0f, fstones[i, 1]), rng.Range(0f, 360f),
                  new Vector3(fstones[i, 2], fstones[i, 3], fstones[i, 2]),
                  MenhirMesh[i % 3], "P7_RuinsStone");
        }
        for (int i = 0; i < 3; i++)
            Spawn(marks, "FormShard_" + i,
                  fbase + new Vector3(-0.25f + i * 0.90f, 0f, -0.25f + (i % 2) * 0.95f),
                  rng.Range(0f, 360f), new Vector3(.95f, 1.9f + i * .45f, .95f),
                  SplinterMesh[i], "P7_CorruptionViolet");
        for (int i = 0; i < 7; i++)
        {
            float s = rng.Range(.35f, .85f);
            Spawn(marks, "FormRubble_" + i,
                  fbase + new Vector3(rng.Range(-3.2f, 3.2f), -0.10f * s, rng.Range(-2.4f, 2.4f)),
                  rng.Range(0f, 360f), new Vector3(s, s * .8f, s),
                  BoulderMesh[rng.Int(0, 4)], i % 2 == 0 ? "P7_RuinsDark" : "P7_RuinsStone");
        }
        Spawn(marks, "FormCoral_0", fbase + new Vector3(-1.30f, 0f, 0.30f), 30f, 1.20f, CoralMesh[0], "P7_CorruptionViolet");
        Spawn(marks, "FormCoral_1", fbase + new Vector3(1.90f, 0f, -0.90f), 210f, 1.00f, CoralMesh[1], "P7_CorruptionViolet");
        SpawnTree(marks, "Landmark_FormTree", new Vector3(15.4f, -0.30f, -20.4f), 200f, 1.15f,
                  TreeMesh[3], CrownMesh[3], "P7_Bark", "P7_Foliage");

        // ================================================================ 9. CORRUPTION ACCENTS
        // Small, deliberate, and off the main sightline: corruption is a guide, not a wash.
        Transform corrupt = Folder("CorruptionAccents");
        int acc = 0; guard = 0;
        while (acc < 7 && guard++ < 400)
        {
            var p = ChebPoint(rng, 13.5f, 19.0f);
            if (!PortalWindow(p) || !ClearOf(new Vector2(p.x, p.z), 2.4f)) continue;
            Spawn(corrupt, "Coral_" + acc.ToString("00"),
                  new Vector3(p.x, 0f, p.z), rng.Range(0f, 360f), rng.Range(.7f, 1.2f),
                  CoralMesh[rng.Int(0, 2)], "P7_CorruptionViolet");
            acc++;
        }

        // ================================================================ 9b. SKY CLOSURE
        // The gate corridor is deliberately kept treeless so the portal stays visible, and that left a
        // bright hole of blue sky directly above the arch. These rows sit behind the gate (z > 21) and
        // high enough (y > 12) that they only ever fill that hole with depth, never the aperture.
        Transform sky = Folder("SkyClosure");
        for (int rear = 0; rear < 18; rear++)
        {
            float row = rear / 6;
            float col = (rear % 6) / 5f;
            int v = rng.Int(0, TreeMesh.Length - 1);
            SpawnTree(sky, "RearTree_" + rear.ToString("00"),
                      new Vector3(Mathf.Lerp(-9.0f, 9.0f, col) + rng.Range(-1.1f, 1.1f), -0.30f,
                                  22.5f + row * 6.0f + rng.Range(-1.4f, 1.4f)),
                      rng.Range(0f, 360f), rng.Range(1.05f, 1.50f),
                      TreeMesh[v], v < CrownMesh.Length ? CrownMesh[v] : null,
                      "P7_Distant", "P7_Distant");
        }
        for (int i = 0; i < 12; i++)
        {
            float col = (i % 6) / 5f;
            Spawn(sky, "RearCanopy_" + i.ToString("00"),
                  new Vector3(Mathf.Lerp(-10.0f, 10.0f, col) + rng.Range(-1.4f, 1.4f),
                              rng.Range(12.0f, 19.5f),
                              20.5f + (i / 6) * 7.0f + rng.Range(-1.5f, 1.5f)),
                  rng.Range(0f, 360f), rng.Range(1.60f, 2.60f),
                  CanopyMesh[rng.Int(0, CanopyMesh.Length - 1)], "P7_Distant");
        }

        // A second, denser backdrop band. The first tree wall leaves long gaps between trunks at
        // mid-height, and through those gaps the sky reads as a flat blue stripe sitting on the
        // embankment. Dark mid-distance silhouettes are what give the tree line a solid value.
        int back = 0; guard = 0;
        while (back < 40 && guard++ < 2000)
        {
            var p = ChebPoint(rng, 25.0f, 34.0f);
            int v = rng.Int(0, TreeMesh.Length - 1);
            SpawnTree(sky, "Backdrop_" + back.ToString("00"),
                      new Vector3(p.x, -0.45f, p.z), rng.Range(0f, 360f), rng.Range(1.10f, 1.60f),
                      TreeMesh[v], v < CrownMesh.Length ? CrownMesh[v] : null,
                      "P7_Distant", "P7_Distant");
            back++;
        }

        // A dark skirt of understory hugging the foot of the embankment. Without it the ridge presents
        // a straight, level crest line straight across the frame, which reads as a retaining wall.
        int skirt = 0; guard = 0;
        while (skirt < 44 && guard++ < 2000)
        {
            var p = ChebPoint(rng, 18.3f, 19.6f);
            if (!PortalWindow(p)) continue;
            Spawn(sky, "WallSkirt_" + skirt.ToString("00"),
                  new Vector3(p.x, 0.25f, p.z), rng.Range(0f, 360f), rng.Range(1.30f, 2.30f),
                  ShrubMesh[rng.Int(0, ShrubMesh.Length - 1)], "P7_Distant");
            skirt++;
        }

        // Distant foliage mass at mid height sits beyond the backdrop band and stays small: a large
        // canopy blob this close to the camera fills half the frame with a black silhouette, which is
        // worse than the sky it replaces. The gaps between trunks are left to read as sky.

        // ---- gate corridor cleanup ------------------------------------------------------------
        // A root sprawl or boulder that lands on the apron stands directly in front of the portal at
        // close range and cuts the hero composition in half. They are pruned here rather than filtered
        // during spawning so the shared RNG stream (and therefore every other placement) is untouched.
        var corridor = new List<GameObject>();
        foreach (Transform child in litter)
        {
            Vector3 lp = child.localPosition;
            if (lp.z > 8.0f && lp.z < 17.6f && Mathf.Abs(lp.x) < 4.6f) corridor.Add(child.gameObject);
        }
        foreach (var go in corridor) UnityEngine.Object.DestroyImmediate(go);

        // ================================================================ 10. VERIFY + REPORT
        int boxAfter, capAfter, meshColAfter;
        int colAfter = CountColliders(lr.transform, out boxAfter, out capAfter, out meshColAfter);
        int rdrAfter = lr.GetComponentsInChildren<Renderer>(true).Length;

        sb.AppendLine();
        sb.AppendLine("AFTER  colliders=" + colAfter + " (box " + boxAfter + " capsule " + capAfter
                      + " mesh " + meshColAfter + ") renderers=" + rdrAfter);
        sb.AppendLine("new renderers created    : " + spawned);
        sb.AppendLine("local brazier lights     : " + lights);
        notes.Add("floor=" + floor + " trail domes=" + trail + " soil=" + soil + " damp=" + damp);
        notes.Add("boulders=" + boulders + " roots=" + roots + " bridges=" + bridges + " debris=" + debris);
        notes.Add("shrubs=" + shrubs + " ferns=" + ferns + " saplings=" + saps);
        notes.Add("trees near=" + near + " mid=" + mid + " far=" + far + " gate=2");
        notes.Add("canopy=" + (cn + 3 + 6) + " skyClosure=18+12 backdrop=" + back
                  + " skirt=" + skirt + " gateLitterPruned=" + corridor.Count
                  + " bankSpill=" + spill + "/" + broot + " coral=" + acc);
        foreach (var n in notes) sb.AppendLine("  " + n);
        sb.AppendLine();

        bool ok = true;
        if (colAfter != colBefore) { problems.Add("COLLIDER COUNT CHANGED " + colBefore + " -> " + colAfter); ok = false; }
        if (boxAfter != boxBefore) { problems.Add("BoxCollider count changed " + boxBefore + " -> " + boxAfter); ok = false; }
        if (capAfter != capBefore) { problems.Add("CapsuleCollider count changed " + capBefore + " -> " + capAfter); ok = false; }
        if (meshColAfter != 0) { problems.Add("MeshColliders present: " + meshColAfter); ok = false; }

        int withCol = 0;
        foreach (var c in redo.GetComponentsInChildren<Collider>(true)) withCol++;
        if (withCol != 0) { problems.Add("VisualRedo contains " + withCol + " colliders (must be 0)"); ok = false; }

        var matSet = new HashSet<string>();
        foreach (var r in lr.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) { problems.Add("null material on " + r.name); ok = false; continue; }
                if (m.shader == null) { problems.Add("null shader on material " + m.name); ok = false; }
                matSet.Add(m.name);
            }
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh == null) { problems.Add("null mesh on " + r.name); ok = false; }
        }
        sb.AppendLine("VisualRedo renderers     : " + redo.GetComponentsInChildren<Renderer>(true).Length
                      + " (colliders: " + withCol + ")");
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
        else sb.AppendLine("NOT SAVED - resolve the problems above");

        string report = sb.ToString();
        Debug.Log("[L01ArtPass]\n" + report);
        File.WriteAllText(Path.Combine(projRoot, ".Aura", "Automation", "Level01ArtPass.txt"), report);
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
