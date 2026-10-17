using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Level01 refinement pass: canopy openness, height variation, vegetation clustering, portal integration.
//
// SURGICAL BY DESIGN. This does NOT re-run Level01ArtPass and does NOT rebuild any mesh.
// It edits the already-authored VisualRedo in place:
//   * canopy blobs that roof the arena are pushed outward, shrunk and raised into an uneven band
//   * a subset of the tree wall is scaled into emergent giants (crowns compensated so their world
//     size is preserved and they ride up on the taller trunk)
//   * understory is pulled off the uniform area distribution into 7 rim clusters, which also empties
//     the combat clearing without deleting plants
//   * the portal gets roots over the arch crown, rubble, a toppled menhir and a little more violet
//
// SAFETY CONTRACT (identical to the art pass):
//   * no collider is added, removed or resized; nothing under VisualRedo owns a collider
//   * no material asset is created or edited; only the existing calibrated P7_* set is used
//   * Player, Portal, WaveManager, Lighting, DayNightCycle, GameSession, NavMesh untouched
//   * nothing is added inside the portal aperture (x +-1.45, y 0.12..3.17)
//   * nothing is added to the trail lane or the combat clearing
//   * only VisualRedo is modified, and only when every safety check passes
public static class Level01CanopyRefine
{
    const string ScenePath = "Assets/Scenes/Level01_CursedForest.unity";
    const string MeshDir = "Assets/Game/Models/Level01Art/";
    const string MatDir = "Assets/Game/Materials/Phase7/";
    const string DoneFlagRel = ".Aura/Automation/Level01CanopyRefine.done";
    const string ReportRel = ".Aura/Automation/Level01CanopyRefine.txt";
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
    static Transform redo;
    static int spawned, deleted, movedVeg, stretchedTrees, raisedCanopy;

    static readonly string[] CanopyMesh = { "L01A_Canopy_0", "L01A_Canopy_1", "L01A_Canopy_2", "L01A_Canopy_3" };
    static readonly string[] BoulderMesh = { "L01A_Boulder_0", "L01A_Boulder_1", "L01A_Boulder_2", "L01A_Boulder_3", "L01A_Boulder_4" };
    static readonly string[] BridgeMesh = { "L01A_RootBridge_0", "L01A_RootBridge_1" };
    static readonly string[] RootMesh = { "L01A_RootSprawl_0", "L01A_RootSprawl_1", "L01A_RootSprawl_2", "L01A_RootSprawl_3" };
    static readonly string[] CoralMesh = { "L01A_CorruptCoral_0", "L01A_CorruptCoral_1", "L01A_CorruptCoral_2" };
    static readonly string[] SplinterMesh = { "L01A_Splinter_0", "L01A_Splinter_1", "L01A_Splinter_2" };
    static readonly string[] MenhirMesh = { "L01A_Menhir_0", "L01A_Menhir_1", "L01A_Menhir_2" };

    // Gameplay anchors decoration must stay clear of (same list the art pass used).
    static readonly Vector2[] KeepClear =
    {
        new Vector2(-15f, 13f), new Vector2(0f, 16f), new Vector2(15f, 10f),
        new Vector2(-16f, -3f), new Vector2(0f, -13f), new Vector2(0f, 16.7f)
    };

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

    static float PathCentre(float z)
    {
        float t = Mathf.Clamp01((z + 19.5f) / 35.7f);
        float x = Mathf.Sin(t * 2.9f + 0.6f) * 1.70f + Mathf.Sin(t * 6.6f + 2.1f) * 0.55f;
        x *= Mathf.Lerp(1f, 0.15f, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 1f, t)));
        return x;
    }

    static int Hash(string s)
    {
        int h = 17;
        for (int i = 0; i < s.Length; i++) h = h * 31 + s[i];
        return h & 0x7FFFFFFF;
    }

    // ---------------------------------------------------------------- construction

    static GameObject SpawnE(Transform parent, string name, Vector3 pos, Vector3 euler, Vector3 scale,
                             string meshName, string matName)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        var mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = MS(meshName);
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = M(matName);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        mr.receiveShadows = true;
        spawned++;
        return go;
    }

    static GameObject SpawnE(Transform parent, string name, Vector3 pos, Vector3 euler, float scale,
                             string meshName, string matName)
    {
        return SpawnE(parent, name, pos, euler, new Vector3(scale, scale, scale), meshName, matName);
    }

    // ---------------------------------------------------------------- measurement

    sealed class OverhangStats
    {
        public int count;
        public float worstNearest = 999f;
        public float minY = 999f;
        public float maxY = -999f;
        public int under15;      // pieces whose centre sits below 15 m
    }

    // A foliage piece "roofs the arena" when its footprint reaches inside r<=14 while sitting above
    // head height. Same metric the probe used, so before/after numbers are comparable.
    static OverhangStats MeasureOverhang(Transform root)
    {
        var st = new OverhangStats();
        if (root == null) return st;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            Material m = r.sharedMaterial;
            if (m == null) continue;
            if (m.name != "P7_Foliage" && m.name != "P7_Distant" && m.name != "P7_DistantCold") continue;
            Bounds b = r.bounds;
            float cx = Mathf.Max(0f, Mathf.Abs(b.center.x) - b.extents.x);
            float cz = Mathf.Max(0f, Mathf.Abs(b.center.z) - b.extents.z);
            float nearest = Mathf.Sqrt(cx * cx + cz * cz);
            if (nearest > 14.0f || b.max.y <= 3.0f) continue;
            st.count++;
            if (nearest < st.worstNearest) st.worstNearest = nearest;
            if (b.center.y < st.minY) st.minY = b.center.y;
            if (b.center.y > st.maxY) st.maxY = b.center.y;
            if (b.center.y < 15.0f) st.under15++;
        }
        return st;
    }

    // ---------------------------------------------------------------- entry point

    public static string Execute()
    {
        var sb = new StringBuilder();
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            return "ABORT: active scene is '" + scene.path + "', expected '" + ScenePath + "'";

        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string doneFlag = Path.Combine(projRoot, DoneFlagRel.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(doneFlag))
            return "ABORT: refinement already applied (" + DoneFlagRel + ").\n"
                 + "Re-run Level01ArtPass first to regenerate VisualRedo, then this pass again.";

        var lr = GameObject.Find("LevelRoot");
        if (lr == null) return "ABORT: LevelRoot not found";
        var env = lr.transform.Find("Environment");
        if (env == null) return "ABORT: Environment not found";
        redo = env.Find("VisualRedo");
        if (redo == null) return "ABORT: VisualRedo not found (run Level01ArtPass first)";

        int boxB, capB, meshB;
        int colBefore = CountColliders(lr.transform, out boxB, out capB, out meshB);
        int rdrBefore = lr.GetComponentsInChildren<Renderer>(true).Length;
        sb.AppendLine("BEFORE colliders=" + colBefore + " (box " + boxB + " capsule " + capB
                      + " mesh " + meshB + ") renderers=" + rdrBefore);

        // one-shot revert point: the state of the scene as the approved art pass left it
        string bdir = Path.Combine(projRoot, ".Aura", "Automation", "Backup");
        Directory.CreateDirectory(bdir);
        string bak = Path.Combine(bdir, "Level01_CursedForest.pre_refine.unity");
        string src = Path.Combine(projRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(bak)) { File.Copy(src, bak, false); sb.AppendLine("revert point written: " + bak); }
        else sb.AppendLine("revert point already present: " + bak);

        OverhangStats before = MeasureOverhang(redo);
        sb.AppendLine("BEFORE overhead foliage over arena r<=14: " + before.count
                      + "  (worst nearest " + F(before.worstNearest) + ", centre Y "
                      + F(before.minY) + ".." + F(before.maxY) + ", below y15: " + before.under15 + ")");

        // ============================================================ 1. CANOPY OVER THE ARENA
        // The blobs that roof the clearing are enormous (16-45 m across) and sit in a flat band at
        // 10-15 m, which is what reads as an artificial ceiling. Each one is pushed outward so its
        // near edge clears the arena, shrunk so it cannot span it, and lifted into an uneven band.
        Transform canopy = redo.Find("Canopy");
        if (canopy == null) return "ABORT: VisualRedo/Canopy not found";

        var pieceList = new List<Transform>();
        foreach (Transform c in canopy) pieceList.Add(c);
        // delete the two blobs that sit closest to the centre: they are the ceiling itself and no
        // amount of nudging keeps them out of the sightline
        var doomed = new HashSet<string> { "CanopyOver_01", "CanopyRim_02" };

        foreach (Transform c in pieceList)
        {
            if (doomed.Contains(c.name))
            {
                UnityEngine.Object.DestroyImmediate(c.gameObject);
                deleted++;
                continue;
            }
            var r = new Rng(Hash(c.name) ^ 0x5A5A5A);
            Vector3 p = c.position;
            float hd = new Vector2(p.x, p.z).magnitude;
            Vector2 u = hd > 0.01f ? new Vector2(p.x / hd, p.z / hd) : new Vector2(1f, 0f);

            float push = hd < 18f ? r.Range(5.5f, 9.5f) : r.Range(0.5f, 3.0f);
            float nhd = hd + push;
            float sMul = r.Range(0.60f, 0.78f);
            Vector3 sc = c.localScale * sMul;

            // Nearer pieces are lifted higher: a low blob close to the arena is exactly the ceiling
            // being removed, while a high one at the rim still frames the top of the FPS view.
            float y = (nhd < 23f ? 18.0f : 14.5f) + r.Range(-1.8f, 3.6f);

            c.position = new Vector3(u.x * nhd, y, u.y * nhd);
            c.localScale = sc;
            c.localRotation = Quaternion.Euler(0f, r.Range(0f, 360f), 0f);
            raisedCanopy++;
        }

        // The sky-closure band behind the gate is what fills the hole above the arch, but its blobs
        // are 40-50 m wide and their footprints reach right across the arena. Pushing them back and
        // shrinking them keeps the arch's sky closed while opening the arena roof.
        Transform sky = redo.Find("SkyClosure");
        int rearMoved = 0;
        if (sky != null)
        {
            var rear = new List<Transform>();
            foreach (Transform c in sky) if (c.name.StartsWith("RearCanopy_")) rear.Add(c);
            foreach (Transform c in rear)
            {
                var r = new Rng(Hash(c.name) ^ 0x33CC);
                Vector3 p = c.position;
                p.z += r.Range(4.0f, 8.0f);
                p.y += r.Range(0.8f, 2.6f);
                c.position = p;
                c.localScale = c.localScale * r.Range(0.60f, 0.74f);
                rearMoved++;
            }
        }
        notes.Add("canopy reworked=" + raisedCanopy + " deleted=" + deleted
                  + " rearCanopy pushed back/shrunk=" + rearMoved);

        // ============================================================ 2. TREE HEIGHT VARIATION
        // A forest whose crowns all land at the same height reads as a plane. Every fourth near trunk
        // becomes an emergent giant: the trunk is scaled up and the crown is compensated so it keeps
        // its world size and rides up on top of it. Nothing floats - the taller trunk supports it.
        Transform forest = redo.Find("ForestWall");
        if (forest != null)
        {
            var nearTrees = new List<Transform>();
            foreach (Transform t in forest) if (t.name.StartsWith("Tree_")) nearTrees.Add(t);
            nearTrees.Sort(delegate (Transform a, Transform b) { return string.CompareOrdinal(a.name, b.name); });
            for (int i = 0; i < nearTrees.Count; i++)
            {
                float k = 1f;
                if (i % 7 == 3) k = 1.66f;
                else if (i % 7 == 6) k = 1.34f;
                else if (i % 11 == 8) k = 0.80f;
                if (Mathf.Abs(k - 1f) < 0.001f) continue;
                if (StretchTree(nearTrees[i], k)) stretchedTrees++;
            }

            var midTrees = new List<Transform>();
            foreach (Transform t in forest) if (t.name.StartsWith("TreeMid_")) midTrees.Add(t);
            midTrees.Sort(delegate (Transform a, Transform b) { return string.CompareOrdinal(a.name, b.name); });
            for (int i = 0; i < midTrees.Count; i++)
            {
                float k = (i % 5 == 2) ? 1.38f : ((i % 9 == 6) ? 0.84f : 1f);
                if (Mathf.Abs(k - 1f) < 0.001f) continue;
                if (StretchTree(midTrees[i], k)) stretchedTrees++;
            }
        }
        notes.Add("trees re-scaled for height variation=" + stretchedTrees);

        // ============================================================ 3. MAJOR BRANCHES
        // A handful of limbs reaching in over the rim. They give the overhead band structure to read
        // against instead of one continuous mass, and they are why the raised canopy does not float.
        if (canopy != null)
        {
            float[] branchAz = { 28f, 104f, 196f, 268f, 332f };
            for (int i = 0; i < branchAz.Length; i++)
            {
                var r = new Rng(9100 + i * 977);
                float a = branchAz[i] * Mathf.Deg2Rad;
                float hd = r.Range(19.0f, 23.0f);
                // the mesh runs along +X; yaw it so it points at the arena centre
                float yaw = Mathf.Atan2(Mathf.Sin(a), -Mathf.Cos(a)) * Mathf.Rad2Deg;
                SpawnE(canopy, "MajorBranch_" + i,
                       new Vector3(Mathf.Cos(a) * hd, r.Range(13.5f, 18.5f), Mathf.Sin(a) * hd),
                       new Vector3(0f, yaw, r.Range(-9f, 9f)),
                       r.Range(1.75f, 2.40f),
                       BridgeMesh[r.Int(0, 1)], "P7_Bark");
            }
            notes.Add("major branches added=" + branchAz.Length);
        }

        // ============================================================ 4. VEGETATION CLUSTERING
        // Understory was spread uniformly over the whole arena by area, which reads as wallpaper and
        // also put ferns in the middle of the fight. Plants are pulled into 7 rim clusters instead:
        // dense patches, medium transitions, and genuinely clear ground between them.
        Transform under = redo.Find("Understory");
        if (under != null)
        {
            var centres = new List<Vector2>();
            var cr = new Rng(47110417);
            for (int i = 0; i < 7; i++)
            {
                float a = i * (Mathf.PI * 2f / 7f) + 0.35f;
                float rad = cr.Range(12.8f, 17.6f);
                centres.Add(new Vector2(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad));
            }

            var veg = new List<Transform>();
            foreach (Transform t in under)
            {
                if (t.name.StartsWith("Fern_") || t.name.StartsWith("Shrub_") || t.name.StartsWith("ShrubDark_"))
                    veg.Add(t);
            }
            foreach (Transform t in veg)
            {
                Vector3 p = t.position;
                var pos = new Vector2(p.x, p.z);
                int best = 0;
                float bestD = 9999f;
                for (int i = 0; i < centres.Count; i++)
                {
                    float d = (pos - centres[i]).magnitude;
                    if (d < bestD) { bestD = d; best = i; }
                }
                var r = new Rng(Hash(t.name) ^ 0x777);

                // already in a patch -> leave it alone, that is the dense core
                if (bestD <= 4.0f) continue;

                // keep one plant in five where it is: the medium-density transition band
                bool inClearing = pos.magnitude < 9.5f;
                if (!inClearing && r.Next() < 0.20f) continue;

                Vector2 target = pos;
                bool placed = false;
                for (int attempt = 0; attempt < 6 && !placed; attempt++)
                {
                    float blend = 0.90f - attempt * 0.13f;
                    var cand = Vector2.Lerp(pos, centres[best], blend)
                               + new Vector2(r.Range(-1.10f, 1.10f), r.Range(-1.10f, 1.10f));
                    if (!ValidVegGround(cand)) continue;
                    target = cand;
                    placed = true;
                }
                if (!placed) continue;
                t.position = new Vector3(target.x, p.y, target.y);
                movedVeg++;
            }
            notes.Add("understory clustered=" + movedVeg + "  clusters=7");
        }

        // ============================================================ 5. PORTAL INTEGRATION
        // The arch is re-read as something the forest has been eating for centuries: roots laid over
        // its crown, rubble and root flares at the pier feet, a toppled menhir, and a little more
        // violet. Nothing enters the aperture (x +-1.45, y 0.12..3.17) and nothing sits in the lane.
        Transform gate = redo.Find("PortalFraming");
        if (gate != null)
        {
            var gr = new Rng(77123);

            // Roots across the arch crown. The arch tops out at y 6.39, so all of this sits above the
            // aperture (which ends at y 3.17) and can cross the centre line safely.
            SpawnE(gate, "ArchCapRoot_0", new Vector3(-0.30f, 6.30f, 16.85f),
                   new Vector3(0f, gr.Range(-6f, 6f), gr.Range(-6f, -3f)), gr.Range(1.10f, 1.25f),
                   BridgeMesh[0], "P7_Bark");
            SpawnE(gate, "ArchCapRoot_1", new Vector3(0.35f, 6.55f, 17.05f),
                   new Vector3(0f, gr.Range(-8f, 8f), gr.Range(3f, 7f)), gr.Range(0.95f, 1.10f),
                   BridgeMesh[1], "P7_Bark");
            SpawnE(gate, "ArchCapRoot_2", new Vector3(0.05f, 5.95f, 16.60f),
                   new Vector3(0f, gr.Range(-10f, 10f), gr.Range(-3f, 3f)), gr.Range(0.70f, 0.85f),
                   BridgeMesh[0], "P7_Bark");

            // Roots gripping the arch ring itself. At |x| ~1.2 the ring sits at y ~5.3, so these lie on
            // the masonry and never drop into the aperture.
            SpawnE(gate, "ArchGrip_W", new Vector3(-1.18f, 5.28f, 16.32f),
                   new Vector3(0f, gr.Range(5f, 12f), gr.Range(72f, 80f)), gr.Range(0.46f, 0.54f),
                   BridgeMesh[0], "P7_Bark");
            SpawnE(gate, "ArchGrip_E", new Vector3(1.22f, 5.34f, 16.30f),
                   new Vector3(0f, gr.Range(-12f, -5f), gr.Range(100f, 108f)), gr.Range(0.44f, 0.52f),
                   BridgeMesh[0], "P7_Bark");

            // Roots climbing the pier faces: the portal should look like the forest took hold of it
            SpawnE(gate, "PierClimbRoot_W", new Vector3(-2.56f, 2.05f, 16.34f),
                   new Vector3(0f, gr.Range(8f, 20f), gr.Range(78f, 86f)), gr.Range(0.72f, 0.88f),
                   BridgeMesh[0], "P7_Bark");
            SpawnE(gate, "PierClimbRoot_E", new Vector3(2.60f, 2.20f, 16.32f),
                   new Vector3(0f, gr.Range(-20f, -8f), gr.Range(94f, 102f)), gr.Range(0.70f, 0.86f),
                   BridgeMesh[0], "P7_Bark");

            // root flares hugging the outer faces of the piers
            var gateCandidates = new List<GameObject>();
            gateCandidates.Add(SpawnE(gate, "ArchPierRoot_W", new Vector3(-2.95f, 0.06f, 17.15f),
                   new Vector3(gr.Range(-5f, 5f), gr.Range(10f, 40f), gr.Range(-8f, -3f)),
                   gr.Range(1.15f, 1.45f), RootMesh[1], "P7_Bark"));
            gateCandidates.Add(SpawnE(gate, "ArchPierRoot_E", new Vector3(2.95f, 0.06f, 17.10f),
                   new Vector3(gr.Range(-5f, 5f), gr.Range(-40f, -10f), gr.Range(3f, 8f)),
                   gr.Range(1.10f, 1.40f), RootMesh[2], "P7_Bark"));

            // broken stone spilled onto the apron ahead of the piers, flank only so the lane stays open
            for (int i = 0; i < 6; i++)
            {
                float side = (i % 2 == 0) ? -1f : 1f;
                float s = gr.Range(0.42f, 0.90f);
                gateCandidates.Add(SpawnE(gate, "ArchRubble_" + i,
                       new Vector3(side * gr.Range(2.20f, 3.60f), -0.18f * s, gr.Range(15.10f, 16.70f)),
                       new Vector3(gr.Range(-14f, 14f), gr.Range(0f, 360f), gr.Range(-14f, 14f)),
                       new Vector3(s * gr.Range(0.9f, 1.5f), s * gr.Range(0.7f, 1.1f), s),
                       BoulderMesh[gr.Int(0, 4)],
                       (i % 3 == 0) ? "P7_RuinsStone" : ((i % 3 == 1) ? "P7_RuinsDark" : "P7_Rock")));
            }

            // Nothing here may stand in front of the portal plane: a boulder that reaches into the
            // aperture cuts the glowing rectangle in half. Push any offender sideways until clear.
            int pushed = 0;
            foreach (var go in gateCandidates) if (ClearOfAperture(go)) pushed++;
            if (pushed > 0) notes.Add("portal pieces nudged clear of the aperture=" + pushed);

            // fallen columns lying across both flanks: masonry the forest took down, clear of the lane
            SpawnE(gate, "FallenMenhir_W", new Vector3(-4.10f, 0.42f, 15.10f),
                   new Vector3(gr.Range(-6f, 6f), gr.Range(20f, 32f), gr.Range(74f, 82f)),
                   new Vector3(0.85f, 3.50f, 0.85f), MenhirMesh[1], "P7_RuinsStone");
            SpawnE(gate, "FallenMenhir_E", new Vector3(4.25f, 0.40f, 14.55f),
                   new Vector3(gr.Range(-6f, 6f), gr.Range(-32f, -20f), gr.Range(-82f, -74f)),
                   new Vector3(0.80f, 3.20f, 0.80f), MenhirMesh[2], "P7_RuinsStone");
            SpawnE(gate, "BrokenDrum_E", new Vector3(3.70f, 0.30f, 16.20f),
                   new Vector3(gr.Range(-8f, 8f), gr.Range(30f, 50f), gr.Range(82f, 88f)),
                   new Vector3(0.70f, 1.40f, 0.70f), MenhirMesh[2], "P7_RuinsDark");

            // corruption climbing the pier faces, hard against the aperture edge but never across it
            SpawnE(gate, "ArchCoral_W", new Vector3(-2.16f, 1.85f, 16.72f),
                   new Vector3(gr.Range(-10f, 10f), gr.Range(0f, 360f), gr.Range(-10f, 10f)),
                   gr.Range(0.52f, 0.66f), CoralMesh[0], "P7_CorruptionViolet");
            SpawnE(gate, "ArchCoral_E", new Vector3(2.22f, 2.55f, 16.74f),
                   new Vector3(gr.Range(-10f, 10f), gr.Range(0f, 360f), gr.Range(-10f, 10f)),
                   gr.Range(0.48f, 0.62f), CoralMesh[1], "P7_CorruptionViolet");
            SpawnE(gate, "ArchSplinter_E", new Vector3(2.55f, 0f, 17.30f),
                   new Vector3(0f, gr.Range(0f, 360f), gr.Range(-8f, 8f)),
                   new Vector3(0.75f, 2.05f, 0.75f), SplinterMesh[2], "P7_CorruptionViolet");

            // the two flanking menhirs lean a few degrees: ancient, not placed
            Transform mw = gate.Find("Menhir_W1");
            if (mw != null) mw.localRotation = Quaternion.Euler(2.2f, 14f, -3.4f);
            Transform me = gate.Find("Menhir_E1");
            if (me != null) me.localRotation = Quaternion.Euler(-1.8f, 346f, 3.0f);

            notes.Add("portal integration: arch roots=3 grip=2 pierClimb=2 pierFlares=2 rubble=6"
                      + " fallenColumns=3 violet=3");
        }

        // ============================================================ 6. VERIFY + REPORT
        int boxA, capA, meshA;
        int colAfter = CountColliders(lr.transform, out boxA, out capA, out meshA);
        int rdrAfter = lr.GetComponentsInChildren<Renderer>(true).Length;
        OverhangStats after = MeasureOverhang(redo);

        sb.AppendLine();
        sb.AppendLine("AFTER  colliders=" + colAfter + " (box " + boxA + " capsule " + capA
                      + " mesh " + meshA + ") renderers=" + rdrAfter);
        sb.AppendLine("AFTER  overhead foliage over arena r<=14: " + after.count
                      + "  (worst nearest " + F(after.worstNearest) + ", centre Y "
                      + F(after.minY) + ".." + F(after.maxY) + ", below y15: " + after.under15 + ")");
        if (before.count > 0)
        {
            float drop = 100f * (before.count - after.count) / before.count;
            sb.AppendLine("measured reduction in overhanging canopy pieces: " + F(drop) + "%");
            if (drop < 30f) notes.Add("WARNING: overhang reduction only " + F(drop) + "%, target 35-45%");
        }
        sb.AppendLine("new renderers created    : " + spawned + "   deleted: " + deleted);
        foreach (var n in notes) sb.AppendLine("  " + n);
        sb.AppendLine();

        bool ok = true;
        if (colAfter != colBefore || boxA != boxB || capA != capB || meshA != meshB)
        {
            problems.Add("COLLIDER COUNT CHANGED " + colBefore + "->" + colAfter
                         + " (box " + boxB + "->" + boxA + " cap " + capB + "->" + capA + " mesh " + meshB + "->" + meshA + ")");
            ok = false;
        }
        if (meshA != 0) { problems.Add("MeshColliders present: " + meshA); ok = false; }

        int withCol = 0;
        foreach (var c in redo.GetComponentsInChildren<Collider>(true)) withCol++;
        if (withCol != 0) { problems.Add("VisualRedo contains " + withCol + " colliders"); ok = false; }

        var matSet = new HashSet<string>();
        foreach (var r in lr.GetComponentsInChildren<Renderer>(true))
        {
            foreach (var m in r.sharedMaterials)
            {
                if (m == null) { problems.Add("null material on " + r.name); ok = false; continue; }
                matSet.Add(m.name);
            }
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh == null) { problems.Add("null mesh on " + r.name); ok = false; }
        }
        sb.AppendLine("VisualRedo renderers     : " + redo.GetComponentsInChildren<Renderer>(true).Length
                      + " (colliders: " + withCol + ")");
        sb.AppendLine("materials in use: " + matSet.Count);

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
            File.WriteAllText(doneFlag, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CI) + "\n");
            sb.AppendLine("scene saved");
        }
        else sb.AppendLine("NOT SAVED - resolve the problems above");

        string report = sb.ToString();
        Debug.Log("[L01CanopyRefine]\n" + report);
        File.WriteAllText(Path.Combine(projRoot, ReportRel.Replace('/', Path.DirectorySeparatorChar)), report);
        return report;
    }

    // Restores the pre-refinement scene and clears the one-shot flag, so the pass can be re-tuned.
    public static string Revert()
    {
        string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string bak = Path.Combine(projRoot, ".Aura", "Automation", "Backup", "Level01_CursedForest.pre_refine.unity");
        string dst = Path.Combine(projRoot, ScenePath.Replace('/', Path.DirectorySeparatorChar));
        string flag = Path.Combine(projRoot, DoneFlagRel.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(bak)) return "ABORT: no revert point at " + bak;
        File.Copy(bak, dst, true);
        if (File.Exists(flag)) File.Delete(flag);
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        return "reverted to pre-refine scene; flag cleared";
    }

    // The portal plane: |x| <= 1.45, y 0.12..3.17, z 16.7. Ground decoration at the pier feet can reach
    // into that box because boulders are wider than they look, so anything that does is slid outward
    // along X until its nearest edge clears the aperture with margin.
    static bool ClearOfAperture(GameObject go)
    {
        if (go == null) return false;
        var r = go.GetComponent<Renderer>();
        if (r == null) return false;
        const float need = 1.62f;
        Bounds b = r.bounds;
        if (b.min.z > 17.9f || b.max.z < 15.6f) return false;   // does not stand in the portal plane
        if (b.max.y < 0.12f || b.min.y > 3.30f) return false;   // does not cross the aperture height
        if (b.max.x <= -need || b.min.x >= need) return false;  // already outside the aperture width
        Vector3 p = go.transform.position;
        if (b.center.x < 0f) p.x -= (b.max.x + need);
        else p.x += (need - b.min.x);
        go.transform.position = p;
        return true;
    }

    // Pulls one tree up (or down) and re-seats its crown so the crown keeps its world size and moves
    // with the new trunk height. crownWorldScale = c  =>  crownLocal = c / P, and the crown's mesh-space
    // height h must land at h*P, so crownLocal.y = h*(P - c).
    static bool StretchTree(Transform tr, float k)
    {
        if (tr == null) return false;
        Vector3 s0 = tr.localScale;
        Vector3 ns = s0 * k;
        tr.localScale = ns;
        Transform crown = tr.Find("Crown");
        if (crown == null) return true;
        var mf = crown.GetComponent<MeshFilter>();
        if (mf == null || mf.sharedMesh == null) return true;
        float h = mf.sharedMesh.bounds.center.y;
        float P = ns.x;
        float c = 1.05f;
        crown.localScale = new Vector3(c / P, c / P, c / P);
        crown.localPosition = new Vector3(0f, h * (P - c), 0f);
        return true;
    }

    // A legal spot for a relocated plant: inside the walls, off the trail lane, out of the combat
    // clearing, off every gameplay anchor, and outside the gate corridor.
    static bool ValidVegGround(Vector2 p)
    {
        if (Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) > 19.2f) return false;
        if (p.magnitude < 9.0f) return false;
        if (p.y > 18.0f && Mathf.Abs(p.x) < 6.5f) return false;
        for (int i = 0; i < KeepClear.Length; i++)
            if ((p - KeepClear[i]).magnitude < 1.9f) return false;
        if (Mathf.Abs(p.x - PathCentre(p.y)) < 2.8f) return false;
        return true;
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

    static string F(float v) { return v.ToString("0.00", CI); }
}
