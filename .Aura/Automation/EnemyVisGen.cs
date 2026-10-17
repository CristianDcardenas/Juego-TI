using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Phase 7 — Level01 enemy visual redesign: procedural geometry + materials + prefab.
//
// Builds a stylized low-poly corrupted-forest humanoid and installs it as a NEW prefab
// (BasicEnemy_Level01.prefab) that Level01's WaveManager points at. BasicEnemy.prefab — the
// prefab Level02 still uses — is never opened for writing.
//
// The gameplay root is copied verbatim from BasicEnemy.prefab (NavMeshAgent, CapsuleCollider,
// EnemyHealth, EnemyController, EnemyConfig reference) and only the 'Visual' child's geometry
// is replaced, so EnemyController's serialized 'visual' reference still points at the same
// GameObject and the death-visual path is untouched.
public static class EnemyVisGen
{
    private const string PrefabSource = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
    private const string PrefabTarget = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string MeshDir = "Assets/Game/Models/EnemyLevel01";
    private const string MatDir = "Assets/Game/Materials/EnemyLevel01";
    private const string ApprovedEmission = "_EmissionColor = (0.034595, 0.050320, 0.088060) is carried over verbatim";
    private const string BarkMat = MatDir + "/EnemyLeaf01_Bark.mat";
    private const string MossMat = MatDir + "/EnemyLeaf01_Moss.mat";
    private const string CorruptMat = MatDir + "/EnemyLeaf01_Corruption.mat";
    private const string EyeMat = MatDir + "/EnemyLeaf01_Eyes.mat";

    // ------------------------------------------------------------------ entry
    public static string Execute()
    {
        var log = new StringBuilder();
        try
        {
            EnsureFolders();
            Material bark = MakeBark();
            Material moss = MakeMoss();
            Material corruption = MakeCorruption();
            Material eyes = MakeEyes();
            Material body = bark;

            Dictionary<string, Mesh> meshes = BuildAllMeshes();
            var inst = (GameObject)UnityEngine.Object.Instantiate(
                AssetDatabase.LoadAssetAtPath<GameObject>(PrefabSource));
            inst.name = "BasicEnemy";

            Transform visual = inst.transform.Find("Visual");
            if (visual == null) { UnityEngine.Object.DestroyImmediate(inst); return "ERROR: source prefab has no 'Visual' child."; }
            StripVisual(visual);

            AddPart(visual, "Body", meshes["Body"], body);
            AddPart(visual, "Legs", meshes["Legs"], body);
            AddPart(visual, "Arms", meshes["Arms"], body);
            AddPart(visual, "Hands", meshes["Hands"], body);
            AddPart(visual, "Branches", meshes["Branches"], body);
            AddPart(visual, "Vegetation", meshes["Vegetation"], moss);
            AddPart(visual, "Corruption", meshes["Corruption"], corruption);
            AddPart(visual, "Eyes", meshes["Eyes"], eyes);

            // Saved over the existing asset path (never deleted first) so the prefab keeps its GUID and
            // the Level01 scene's WaveManager reference stays valid across re-runs.
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(inst, PrefabTarget);
            UnityEngine.Object.DestroyImmediate(inst);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            log.AppendLine("prefab      : " + PrefabTarget + (saved != null ? "  (" + PrefabUtility.GetPrefabAssetType(saved) + ")" : "  SAVE FAILED"));
            log.AppendLine("hierarchy   : " + Hierarchy(saved));
            log.AppendLine();
            log.AppendLine("meshes");
            int v = 0, t = 0;
            foreach (KeyValuePair<string, Mesh> kv in meshes)
            {
                v += kv.Value.vertexCount; t += kv.Value.triangles.Length / 3;
                log.AppendLine("  " + kv.Key.PadRight(11) + " verts " + Pad(kv.Value.vertexCount) + " tris " + Pad(kv.Value.triangles.Length / 3));
            }
            log.AppendLine("  " + "TOTAL".PadRight(11) + " verts " + Pad(v) + " tris " + Pad(t));
            log.AppendLine();
            log.AppendLine("renderers   : " + saved.GetComponentsInChildren<MeshRenderer>(true).Length);
            log.AppendLine("materials   : " + BarkMat + ", " + MossMat + ", " + CorruptMat + ", " + EyeMat);
            log.AppendLine("emission    : " + ApprovedEmission + " (from Enemy_GrayboxBody.mat, which is itself untouched)");
            log.AppendLine("visual bbox : " + BoundsOf(saved));
            log.AppendLine("guard       : " + Guards(saved));
        }
        catch (Exception e)
        {
            log.AppendLine("EXCEPTION: " + e);
        }
        return log.ToString();
    }

    // ------------------------------------------------------------------ materials
    private static Material BaseMat(string path, Color baseColor, float smoothness)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(sh) { name = Path.GetFileNameWithoutExtension(path) };
        m.SetColor("_BaseColor", baseColor);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", 0f);
        m.SetColor("_EmissionColor", Color.black);
        m.DisableKeyword("_EMISSION");
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        return m;
    }

    private static void Emit(Material m, Color emission)
    {
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", emission);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
    }

    private static Material MakeBark()
    {
        // Dark, desaturated bark brown. The emission is the approved Level02-gate value, unchanged, so the
        // night-readability behaviour of the enemy is carried over rather than re-tuned.
        Material m = BaseMat(BarkMat, new Color(0.152f, 0.098f, 0.064f), 0.14f);
        Emit(m, new Color(0.034595f, 0.050320f, 0.088060f));
        return Write(m, BarkMat);
    }

    private static Material MakeMoss()
    {
        // Muted moss green: dark, desaturated, no emission.
        Material m = BaseMat(MossMat, new Color(0.086f, 0.121f, 0.070f), 0.12f);
        return Write(m, MossMat);
    }

    private static Material MakeCorruption()
    {
        // Restrained violet: dark base, modest emission so it reads as a crack, not a lantern.
        Material m = BaseMat(CorruptMat, new Color(0.105f, 0.042f, 0.150f), 0.20f);
        Emit(m, new Color(0.290f, 0.085f, 0.430f));
        return Write(m, CorruptMat);
    }

    private static Material MakeEyes()
    {
        // Eyes are the only deliberately stronger emission on the creature.
        Material m = BaseMat(EyeMat, new Color(0.140f, 0.055f, 0.205f), 0.28f);
        Emit(m, new Color(0.560f, 0.165f, 0.860f));
        return Write(m, EyeMat);
    }

    // Idempotent: an existing material asset is updated in place so its GUID (and every prefab reference
    // to it) survives a re-run.
    private static Material Write(Material built, string path)
    {
        Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(built, path);
            return built;
        }
        existing.shader = built.shader;
        existing.CopyPropertiesFromMaterial(built);
        existing.shaderKeywords = built.shaderKeywords;
        existing.globalIlluminationFlags = built.globalIlluminationFlags;
        EditorUtility.SetDirty(existing);
        UnityEngine.Object.DestroyImmediate(built);
        return existing;
    }

    // ------------------------------------------------------------------ hierarchy
    private static void StripVisual(Transform visual)
    {
        for (int i = visual.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(visual.GetChild(i).gameObject);
        MeshFilter oldFilter = visual.GetComponent<MeshFilter>();
        MeshRenderer oldRenderer = visual.GetComponent<MeshRenderer>();
        if (oldFilter != null) UnityEngine.Object.DestroyImmediate(oldFilter);
        if (oldRenderer != null) UnityEngine.Object.DestroyImmediate(oldRenderer);
    }

    private static void AddPart(Transform parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        go.layer = parent.gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        renderer.receiveShadows = true;
    }

    private static string Hierarchy(GameObject root)
    {
        if (root == null) return "<none>";
        var sb = new StringBuilder();
        sb.AppendLine();
        Walk(root.transform, 0, sb);
        return sb.ToString().TrimEnd();
    }

    private static void Walk(Transform t, int depth, StringBuilder sb)
    {
        var comps = new List<string>();
        foreach (Component c in t.GetComponents<Component>())
            comps.Add(c is MeshFilter ? "MeshFilter" : c is MeshRenderer ? "MeshRenderer" : c.GetType().Name);
        sb.AppendLine("  " + new string(' ', depth * 2) + t.name + "  [" + string.Join(", ", comps) + "]");
        foreach (Transform child in t) Walk(child, depth + 1, sb);
    }

    private static string Guards(GameObject root)
    {
        var sb = new StringBuilder();
        int colliders = 0, rigidbodies = 0, agents = 0, scripts = 0, renderers = 0;
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            colliders += t.GetComponents<Collider>().Length;
            rigidbodies += t.GetComponents<Rigidbody>().Length;
            agents += t.GetComponents<UnityEngine.AI.NavMeshAgent>().Length;
            renderers += t.GetComponents<MeshRenderer>().Length;
            if (t == root.transform) continue;
            foreach (Component c in t.GetComponents<MonoBehaviour>()) if (c != null) scripts++;
        }
        CapsuleCollider cap = root.GetComponent<CapsuleCollider>();
        sb.Append("colliders " + colliders + " (root capsule only)");
        sb.Append(", rigidbodies " + rigidbodies);
        sb.Append(", agents " + agents);
        sb.Append(", scripts on visual children " + scripts);
        sb.Append(", renderers " + renderers);
        sb.Append(", capsule r " + F(cap.radius) + " h " + F(cap.height) + " c " + cap.center.ToString("F2"));
        return sb.ToString();
    }

    private static string BoundsOf(GameObject root)
    {
        Renderer[] rs = root.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return "<none>";
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return "size " + b.size.ToString("F3") + " centre " + b.center.ToString("F3") + " (world, prefab space)";
    }

    private static void EnsureFolders()
    {
        if (!AssetDatabase.IsValidFolder(MeshDir)) AssetDatabase.CreateFolder("Assets/Game/Models", "EnemyLevel01");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Game/Materials", "EnemyLevel01");
    }

    // ------------------------------------------------------------------ geometry library
    private sealed class MB
    {
        private readonly List<Vector3> v = new List<Vector3>();
        private readonly List<Vector2> uv = new List<Vector2>();
        private readonly List<int> t = new List<int>();

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(n, outward) < 0f) { Vector3 tmp = b; b = c; c = tmp; }
            int i0 = Add(a), i1 = Add(b), i2 = Add(c);
            t.Add(i0); t.Add(i1); t.Add(i2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward)
        {
            Tri(a, b, c, outward);
            Tri(a, c, d, outward);
        }

        private int Add(Vector3 p)
        {
            v.Add(p);
            uv.Add(new Vector2(p.x * 1.7f + p.z * .6f, p.y * 1.7f + p.z * .4f));
            return v.Count - 1;
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateNormals();          // flat: every face owns its vertices
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    private static float N(int seed, float x, float y) { return Mathf.PerlinNoise(seed * 11.3f + x, seed * 5.7f + y); }

    private static Vector3[] Ring(Vector3 c, float hx, float hz, int sides, float squareness, float lump, int seed, int ring)
    {
        var pts = new Vector3[sides];
        float p = 2f / squareness;
        for (int s = 0; s < sides; s++)
        {
            float a = (s + .5f) * Mathf.PI * 2f / sides;
            float cs = Mathf.Cos(a), sn = Mathf.Sin(a);
            float x = Mathf.Sign(cs) * Mathf.Pow(Mathf.Abs(cs), p) * hx;
            float z = Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), p) * hz;
            float l = 1f + lump * (N(seed, ring * 2.1f + s * .63f, ring * 1.7f) - .5f);
            pts[s] = c + new Vector3(x * l, 0f, z * l);
        }
        return pts;
    }

    // Vertical loft through explicit rings — torso, pelvis, head, jaw, feet.
    private static void Loft(MB mb, Vector3[] centres, float[] hx, float[] hz, int sides, float squareness,
        float lump, int seed, bool capStart, bool capEnd)
    {
        int rings = centres.Length;
        var grid = new Vector3[rings][];
        for (int r = 0; r < rings; r++) grid[r] = Ring(centres[r], hx[r], hz[r], sides, squareness, lump, seed, r);

        for (int r = 0; r < rings - 1; r++)
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides;
                Vector3 a = grid[r][s], b = grid[r][s1], c = grid[r + 1][s1], d = grid[r + 1][s];
                Vector3 outward = (a + b + c + d) * .25f - (centres[r] + centres[r + 1]) * .5f;
                mb.Quad(a, b, c, d, outward);
            }
        if (capStart)
        {
            Vector3 c = centres[0] + new Vector3(0, -.005f, 0);
            for (int s = 0; s < sides; s++) mb.Tri(c, grid[0][s], grid[0][(s + 1) % sides], centres[0] - centres[1]);
        }
        if (capEnd)
        {
            Vector3 c = centres[rings - 1];
            for (int s = 0; s < sides; s++) mb.Tri(c, grid[rings - 1][(s + 1) % sides], grid[rings - 1][s], centres[rings - 1] - centres[rings - 2]);
        }
    }

    // Tapered tube along a polyline spine with per-ring radius and elliptical cross-section.
    private static void Tube(MB mb, Vector3[] spine, float[] radii, int sides, float sx, float sz,
        float lump, int seed, bool capStart, bool capEnd)
    {
        int rings = spine.Length;
        var grid = new Vector3[rings][];
        var tangents = new Vector3[rings];
        for (int i = 0; i < rings; i++)
        {
            Vector3 a = spine[Mathf.Max(0, i - 1)], b = spine[Mathf.Min(rings - 1, i + 1)];
            Vector3 d = b - a;
            tangents[i] = d.sqrMagnitude < 1e-9f ? Vector3.up : d.normalized;
        }
        for (int i = 0; i < rings; i++)
        {
            Vector3 refUp = Mathf.Abs(Vector3.Dot(tangents[i], Vector3.up)) > .95f ? Vector3.forward : Vector3.up;
            Vector3 up = Vector3.ProjectOnPlane(refUp, tangents[i]).normalized;
            Vector3 side = Vector3.Cross(tangents[i], up).normalized;
            grid[i] = new Vector3[sides];
            for (int s = 0; s < sides; s++)
            {
                float ang = (s + .5f) * Mathf.PI * 2f / sides;
                float l = 1f + lump * (N(seed, i * 1.9f + s * .71f, i * 2.3f) - .5f);
                Vector3 dir = up * (Mathf.Cos(ang) * sx) + side * (Mathf.Sin(ang) * sz);
                grid[i][s] = spine[i] + dir * (radii[i] * l);
            }
        }
        for (int i = 0; i < rings - 1; i++)
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides;
                Vector3 a = grid[i][s], b = grid[i][s1], c = grid[i + 1][s1], d = grid[i + 1][s];
                Vector3 outward = (a + b + c + d) * .25f - (spine[i] + spine[i + 1]) * .5f;
                mb.Quad(a, b, c, d, outward);
            }
        if (capStart)
        {
            for (int s = 0; s < sides; s++) mb.Tri(spine[0], grid[0][s], grid[0][(s + 1) % sides], -tangents[0]);
        }
        if (capEnd)
        {
            for (int s = 0; s < sides; s++) mb.Tri(spine[rings - 1], grid[rings - 1][s], grid[rings - 1][(s + 1) % sides], tangents[rings - 1]);
        }
    }

    // Faceted chunk from a subdivided octahedron: joints, shoulders, palms, skull mass.
    private static void Chunk(MB mb, Vector3 centre, float radius, Vector3 stretch, float jitter, int seed)
    {
        var dirs = new List<Vector3>
        {
            Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.left, Vector3.right
        };
        var faces = new List<int>
        {
            0,2,5, 0,5,3, 0,3,4, 0,4,2,
            1,5,2, 1,3,5, 1,4,3, 1,2,4
        };
        for (int i = 0; i < dirs.Count; i++)
        {
            float j = 1f + jitter * (N(seed + i, dirs[i].x * 2.1f, dirs[i].z * 2.1f + dirs[i].y) - .5f);
            dirs[i] = Vector3.Scale(dirs[i] * j, stretch) * radius;
        }
        for (int i = 0; i < faces.Count; i += 3)
        {
            Vector3 a = centre + dirs[faces[i]], b = centre + dirs[faces[i + 1]], c = centre + dirs[faces[i + 2]];
            mb.Tri(a, b, c, (a + b + c) / 3f - centre);
        }
    }

    // Flat leaf/pod: a flattened octahedron, so it is visible from both sides with 8 triangles.
    private static void Leaf(MB mb, Vector3 at, Vector3 along, Vector3 side, float length, float width, float thickness)
    {
        Vector3 a = along.normalized, s = side.normalized;
        Vector3 normal = Vector3.Cross(a, s).normalized;
        Vector3 tipA = at + a * (length * .55f), tipB = at - a * (length * .45f);
        Vector3 l = at + s * (width * .5f), r = at - s * (width * .5f);
        Vector3 f = at + normal * (thickness * .5f), k = at - normal * (thickness * .5f);
        Vector3 c = at;
        mb.Tri(tipA, l, f, (tipA + l + f) / 3f - c); mb.Tri(tipA, f, r, (tipA + f + r) / 3f - c);
        mb.Tri(tipA, r, k, (tipA + r + k) / 3f - c); mb.Tri(tipA, k, l, (tipA + k + l) / 3f - c);
        mb.Tri(tipB, f, l, (tipB + f + l) / 3f - c); mb.Tri(tipB, r, f, (tipB + r + f) / 3f - c);
        mb.Tri(tipB, k, r, (tipB + k + r) / 3f - c); mb.Tri(tipB, l, k, (tipB + l + k) / 3f - c);
    }

    // A ribbon lying on a surface: a crack rather than a rod. Outward is the surface normal.
    private static void Ribbon(MB mb, List<Vector3> points, float halfWidth, Vector3 outward)
    {
        Vector3 lateral = Vector3.Cross(outward, Vector3.up).normalized;
        if (lateral.sqrMagnitude < .01f) lateral = Vector3.right;
        for (int i = 0; i < points.Count - 1; i++)
        {
            Vector3 a = points[i], b = points[i + 1];
            float wa = halfWidth * (i == 0 ? .65f : 1f);
            float wb = halfWidth * (i == points.Count - 2 ? .25f : 1f);
            Vector3 a0 = a - lateral * wa, a1 = a + lateral * wa;
            Vector3 b0 = b - lateral * wb, b1 = b + lateral * wb;
            mb.Quad(a0, a1, b1, b0, outward);
        }
    }

    // ------------------------------------------------------------------ the creature
    private static Dictionary<string, Mesh> BuildAllMeshes()
    {
        var meshes = new Dictionary<string, Mesh>();
        meshes["Body"] = SaveMesh(BuildBody(), "EnemyLeaf01_Body");
        meshes["Legs"] = SaveMesh(BuildLegs(), "EnemyLeaf01_Legs");
        meshes["Arms"] = SaveMesh(BuildArms(), "EnemyLeaf01_Arms");
        meshes["Hands"] = SaveMesh(BuildHands(), "EnemyLeaf01_Hands");
        meshes["Branches"] = SaveMesh(BuildBranches(), "EnemyLeaf01_Branches");
        meshes["Vegetation"] = SaveMesh(BuildVegetation(), "EnemyLeaf01_Vegetation");
        meshes["Corruption"] = SaveMesh(BuildCorruption(), "EnemyLeaf01_Corruption");
        meshes["Eyes"] = SaveMesh(BuildEyes(), "EnemyLeaf01_Eyes");
        return meshes;
    }

    // Idempotent: writes into the existing mesh asset when there is one, so the GUID is preserved.
    private static Mesh SaveMesh(Mesh built, string name)
    {
        string path = MeshDir + "/" + name + ".asset";
        Mesh target = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (target == null)
        {
            AssetDatabase.CreateAsset(built, path);
            return built;
        }
        target.Clear();
        target.name = name;
        target.indexFormat = built.indexFormat;
        target.SetVertices(new List<Vector3>(built.vertices));
        target.SetUVs(0, new List<Vector2>(built.uv));
        target.SetTriangles(built.triangles, 0);
        target.RecalculateNormals();
        target.RecalculateBounds();
        EditorUtility.SetDirty(target);
        UnityEngine.Object.DestroyImmediate(built);
        return target;
    }

    // Pelvis, torso, neck, skull, jaw, and the two asymmetric shoulder masses.
    private static Mesh BuildBody()
    {
        var mb = new MB();

        // Pelvis -> narrow waist: the two masses read as separate volumes.
        Loft(mb,
            new[] { new Vector3(0f, .92f, 0f), new Vector3(0f, 1.04f, .012f), new Vector3(0f, 1.145f, .022f) },
            new[] { .170f, .180f, .132f },
            new[] { .120f, .132f, .103f },
            10, 2.6f, .09f, 3, true, false);

        // Chest: waist -> wide angular rib cage, leaning forward into a hunch.
        Loft(mb,
            new[]
            {
                new Vector3(0f, 1.145f, .022f), new Vector3(0f, 1.255f, .038f), new Vector3(0f, 1.360f, .052f),
                new Vector3(0f, 1.435f, .058f), new Vector3(0f, 1.495f, .050f)
            },
            new[] { .132f, .186f, .232f, .243f, .188f },
            new[] { .103f, .136f, .150f, .152f, .126f },
            10, 2.9f, .08f, 7, false, true);

        // Neck.
        Tube(mb,
            new[] { new Vector3(0f, 1.455f, .050f), new Vector3(0f, 1.520f, .064f), new Vector3(0f, 1.560f, .074f) },
            new[] { .066f, .060f, .055f }, 6, 1f, 1f, .10f, 11, true, false);

        // Skull: narrow, angular, pushed forward off the neck.
        Loft(mb,
            new[]
            {
                new Vector3(0f, 1.548f, .072f), new Vector3(0f, 1.618f, .095f), new Vector3(0f, 1.700f, .100f),
                new Vector3(0f, 1.762f, .078f), new Vector3(0f, 1.792f, .062f)
            },
            new[] { .072f, .104f, .100f, .070f, .034f },
            new[] { .082f, .114f, .110f, .080f, .040f },
            8, 2.4f, .10f, 13, true, true);

        // Jaw: irregular wedge pointing forward and down.
        Loft(mb,
            new[]
            {
                new Vector3(0f, 1.612f, .128f), new Vector3(0f, 1.588f, .186f), new Vector3(0f, 1.566f, .232f)
            },
            new[] { .072f, .046f, .014f },
            new[] { .052f, .036f, .012f },
            6, 2.2f, .12f, 17, true, true);

        // +X shoulder: restrained bark pauldron.
        Chunk(mb, new Vector3(.252f, 1.436f, .048f), .108f, new Vector3(1.05f, .78f, .92f), .30f, 19);

        // -X shoulder: the larger branch/bark growth (asymmetry).
        Chunk(mb, new Vector3(-.272f, 1.452f, .040f), .140f, new Vector3(1.10f, .86f, .96f), .34f, 23);
        Chunk(mb, new Vector3(-.228f, 1.520f, .012f), .088f, new Vector3(.92f, .74f, 1.02f), .40f, 29);

        return mb.Build("EnemyLeaf01_Body");
    }

    private static Mesh BuildLegs()
    {
        var mb = new MB();
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1f : -1f;
            int seed = 31 + i * 9;

            Vector3 hip = new Vector3(.152f * s, 1.000f, .004f);
            Vector3 knee = new Vector3(.190f * s, .580f, .072f);
            Vector3 ankle = new Vector3(.172f * s, .165f, .014f);

            // Thigh: hip -> knee, heavier at the hip and tapering into the knee.
            Tube(mb,
                new[] { hip, Vector3.Lerp(hip, knee, .45f) + new Vector3(.012f * s, 0f, -.012f), Vector3.Lerp(hip, knee, .78f), knee },
                new[] { .118f, .126f, .108f, .092f }, 6, 1f, .92f, .13f, seed, true, false);

            // Shin: knee -> ankle, narrow at the ankle.
            Tube(mb,
                new[] { knee, Vector3.Lerp(knee, ankle, .42f) + new Vector3(0f, 0f, -.016f), Vector3.Lerp(knee, ankle, .76f), ankle },
                new[] { .094f, .080f, .066f, .054f }, 6, 1f, .94f, .12f, seed + 3, false, false);

            // Foot: root pad, flat sole, ankle flare.
            Loft(mb,
                new[]
                {
                    new Vector3(.172f * s, .170f, .012f), new Vector3(.176f * s, .092f, .034f),
                    new Vector3(.178f * s, .030f, .050f), new Vector3(.178f * s, .011f, .056f)
                },
                new[] { .056f, .078f, .090f, .082f },
                new[] { .062f, .102f, .124f, .118f },
                8, 2.4f, .10f, seed + 7, false, true);

            // Joint plugs. The thigh and shin tubes are generated with independent lump jitter, so their
            // end rings never coincide and the joint shows the background through an open band; a chunk
            // slightly wider than both ring radii closes it and reads as a knuckle of bark.
            Chunk(mb, knee, .096f, new Vector3(1.02f, .80f, .92f), .20f, seed + 11);
            Chunk(mb, ankle, .060f, new Vector3(1.00f, .95f, 1.05f), .18f, seed + 13);

            // Three root toes, fanned.
            float[] fan = { -.052f, .006f, .060f };
            float[] len = { .105f, .128f, .096f };
            for (int k = 0; k < 3; k++)
            {
                Vector3 b = new Vector3((.178f * s) + fan[k] * s, .034f, .118f);
                Vector3 tip = new Vector3((.178f * s) + fan[k] * 1.55f * s, .010f, .118f + len[k]);
                Tube(mb, new[] { b, Vector3.Lerp(b, tip, .6f) + new Vector3(0f, .012f, 0f), tip },
                    new[] { .036f, .024f, .008f }, 4, 1f, 1f, .08f, seed + 20 + k, true, true);
            }
        }
        return mb.Build("EnemyLeaf01_Legs");
    }

    private static Mesh BuildArms()
    {
        var mb = new MB();
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1f : -1f;
            int seed = 61 + i * 7;
            Vector3 shoulder = new Vector3(.262f * s, 1.420f, .046f);
            Vector3 elbow = new Vector3(.330f * s, 1.098f, .112f);
            Vector3 wrist = new Vector3(.292f * s, .842f, .208f);

            // Slightly long, thin, organic: elliptical and lumpy, elbow bent forward.
            Tube(mb,
                new[] { shoulder, Vector3.Lerp(shoulder, elbow, .5f) + new Vector3(.010f * s, 0f, .010f), elbow },
                new[] { .080f, .064f, .056f }, 6, 1f, .90f, .16f, seed, true, false);
            Tube(mb,
                new[] { elbow, Vector3.Lerp(elbow, wrist, .45f) + new Vector3(-.006f * s, 0f, .014f), wrist },
                new[] { .062f, .052f, .043f }, 6, 1f, .92f, .17f, seed + 2, false, false);

            // Elbow plug: the forearm's start ring is wider than the upper arm's end ring and both are
            // open, so the joint otherwise reads as a notch. The chunk covers the wider of the two.
            Chunk(mb, elbow, .068f, new Vector3(1.00f, .92f, 1.00f), .26f, seed + 9);
        }
        return mb.Build("EnemyLeaf01_Arms");
    }

    private static Mesh BuildHands()
    {
        var mb = new MB();
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1f : -1f;
            int seed = 83 + i * 11;
            Vector3 wrist = new Vector3(.292f * s, .842f, .208f);
            Vector3 palm = wrist + new Vector3(-.004f * s, -.045f, .030f);

            Chunk(mb, palm, .062f, new Vector3(.95f, .80f, 1.10f), .34f, seed);

            // Three claws only, splayed forward and down, each curving slightly inward.
            float[] yaw = { -26f, 0f, 26f };
            float[] reach = { .150f, .176f, .148f };
            for (int k = 0; k < 3; k++)
            {
                Quaternion turn = Quaternion.Euler(-34f, yaw[k] * s, 0f);
                Vector3 dir = turn * Vector3.forward;
                Vector3 baseP = palm + new Vector3(.030f * Mathf.Sin(yaw[k] * Mathf.Deg2Rad) * s, -.020f, .034f);
                Vector3 mid = baseP + dir * (reach[k] * .55f) + new Vector3(0f, -.014f, 0f);
                Vector3 tip = baseP + dir * reach[k] + new Vector3(0f, -.034f, .010f);
                Tube(mb, new[] { baseP, mid, tip }, new[] { .030f, .017f, .005f }, 4, 1f, 1f, .09f, seed + 5 + k, true, true);
            }
        }
        return mb.Build("EnemyLeaf01_Hands");
    }

    private static Mesh BuildBranches()
    {
        var mb = new MB();

        // Two main branch structures growing out of the crown, with a few secondaries.
        Tube(mb,
            new[] { new Vector3(.048f, 1.742f, .052f), new Vector3(.104f, 1.876f, .020f), new Vector3(.158f, 1.972f, -.030f) },
            new[] { .040f, .025f, .011f }, 5, 1f, 1f, .16f, 101, true, true);
        Tube(mb,
            new[] { new Vector3(.104f, 1.876f, .020f), new Vector3(.176f, 1.944f, .056f) },
            new[] { .021f, .008f }, 4, 1f, 1f, .14f, 103, true, true);

        Tube(mb,
            new[] { new Vector3(-.058f, 1.744f, .058f), new Vector3(-.114f, 1.898f, .086f), new Vector3(-.156f, 2.020f, .034f) },
            new[] { .038f, .023f, .010f }, 5, 1f, 1f, .16f, 107, true, true);
        Tube(mb,
            new[] { new Vector3(-.114f, 1.898f, .086f), new Vector3(-.200f, 1.952f, .126f) },
            new[] { .019f, .007f }, 4, 1f, 1f, .14f, 109, true, true);

        // One rearward spur so the crown reads as growth rather than antlers.
        Tube(mb,
            new[] { new Vector3(.004f, 1.726f, -.010f), new Vector3(.030f, 1.836f, -.076f) },
            new[] { .021f, .007f }, 4, 1f, 1f, .15f, 113, true, true);

        // Two short growths off the enlarged -X shoulder mass.
        Tube(mb,
            new[] { new Vector3(-.300f, 1.512f, .020f), new Vector3(-.372f, 1.606f, -.014f) },
            new[] { .022f, .007f }, 4, 1f, 1f, .18f, 127, true, true);
        Tube(mb,
            new[] { new Vector3(-.286f, 1.480f, -.012f), new Vector3(-.344f, 1.546f, -.086f) },
            new[] { .018f, .006f }, 4, 1f, 1f, .18f, 131, true, true);

        return mb.Build("EnemyLeaf01_Branches");
    }

    private static Mesh BuildVegetation()
    {
        var mb = new MB();

        // -X shoulder moss: the vegetation sits on the asymmetric side.
        Vector3 shoulder = new Vector3(-.276f, 1.508f, .024f);
        Leaf(mb, shoulder, new Vector3(-.62f, .58f, .52f), new Vector3(.50f, .70f, -.50f), .150f, .062f, .012f);
        Leaf(mb, shoulder + new Vector3(-.030f, -.026f, .048f), new Vector3(-.30f, -.42f, .86f), new Vector3(.78f, .36f, .18f), .132f, .054f, .011f);
        Leaf(mb, shoulder + new Vector3(.028f, .020f, -.040f), new Vector3(.40f, .72f, -.56f), new Vector3(.62f, -.30f, .70f), .124f, .050f, .010f);
        Leaf(mb, shoulder + new Vector3(-.052f, .010f, -.020f), new Vector3(-.86f, .30f, -.40f), new Vector3(.16f, .80f, .40f), .118f, .046f, .010f);

        // Upper back.
        Leaf(mb, new Vector3(.052f, 1.418f, -.115f), new Vector3(.30f, .74f, -.60f), new Vector3(.86f, -.28f, .10f), .146f, .056f, .011f);
        Leaf(mb, new Vector3(-.020f, 1.372f, -.122f), new Vector3(-.24f, .62f, -.74f), new Vector3(.72f, .30f, .12f), .128f, .050f, .010f);
        Leaf(mb, new Vector3(.096f, 1.336f, -.108f), new Vector3(.52f, .34f, -.78f), new Vector3(.60f, -.44f, .14f), .112f, .044f, .009f);

        // Waist.
        Leaf(mb, new Vector3(.128f, 1.196f, .046f), new Vector3(.74f, .52f, .42f), new Vector3(.16f, .60f, -.78f), .116f, .046f, .009f);
        Leaf(mb, new Vector3(-.104f, 1.168f, .062f), new Vector3(-.66f, .46f, .60f), new Vector3(.30f, .64f, -.70f), .104f, .042f, .009f);

        return mb.Build("EnemyLeaf01_Vegetation");
    }

    private static Mesh BuildCorruption()
    {
        var mb = new MB();

        // Chest crack: a ribbon laid just proud of the rib cage. The torso's front surface runs from
        // z≈0.169 at y1.246 to z≈0.204 at y1.446, so these points sit ~8 mm outside it — any closer and
        // the strip is buried inside the chest and the corruption is invisible from the front.
        Ribbon(mb, new List<Vector3>
        {
            new Vector3(.052f, 1.446f, .212f), new Vector3(-.006f, 1.372f, .210f),
            new Vector3(.044f, 1.308f, .197f), new Vector3(-.004f, 1.246f, .178f)
        }, .011f, Vector3.forward);

        // Back fissure, higher and smaller. Torso back surface runs z≈-0.098 to -0.095 here.
        Ribbon(mb, new List<Vector3>
        {
            new Vector3(-.040f, 1.402f, -.106f), new Vector3(.014f, 1.348f, -.114f),
            new Vector3(-.028f, 1.292f, -.106f)
        }, .009f, Vector3.back);

        // -X forearm corruption: a sheath of corrupted growth around the forearm.
        Vector3 elbow = new Vector3(-.330f, 1.098f, .112f);
        Vector3 wrist = new Vector3(-.292f, .842f, .208f);
        Vector3 a = Vector3.Lerp(elbow, wrist, .42f);
        Vector3 b = Vector3.Lerp(elbow, wrist, .78f);
        Tube(mb, new[] { a, Vector3.Lerp(a, b, .5f), b }, new[] { .058f, .055f, .048f }, 5, 1f, 1f, .30f, 151, true, true);
        Tube(mb, new[] { a + new Vector3(-.030f, 0f, .010f), a + new Vector3(-.070f, -.048f, .028f) },
            new[] { .017f, .005f }, 4, 1f, 1f, .2f, 157, true, true);

        return mb.Build("EnemyLeaf01_Corruption");
    }

    private static Mesh BuildEyes()
    {
        var mb = new MB();
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? 1f : -1f;
            Vector3 at = new Vector3(.050f * s, 1.681f, .196f);
            // Flat four-sided pyramid sitting just proud of the face, apex forward.
            Vector3 up = new Vector3(0f, .020f, 0f);
            Vector3 right = new Vector3(.026f * s, 0f, 0f);
            Vector3 apex = at + new Vector3(0f, 0f, .020f);
            mb.Tri(at + up, at + right, apex, Vector3.forward);
            mb.Tri(at + right, at - up, apex, Vector3.forward);
            mb.Tri(at - up, at - right, apex, Vector3.forward);
            mb.Tri(at - right, at + up, apex, Vector3.forward);
        }
        return mb.Build("EnemyLeaf01_Eyes");
    }

    private static string Pad(int n) { return n.ToString(CultureInfo.InvariantCulture).PadLeft(6); }
    private static string F(float v) { return v.ToString("F2", CultureInfo.InvariantCulture); }
}
