using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace JuegoTI.EditorTools
{
    // Phase 7 visual redo - Level01 cursed-forest geometry.
    //
    // Every mesh here is NEW and lives under its own folder, so nothing that already ships can be
    // re-GUIDed. Materials are NOT touched: each mesh is drawn with an existing calibrated P7_*
    // material by the scene driver, so the approved Stage A calibration is preserved exactly.
    //
    // Two coordinate conventions are used deliberately:
    //   * "unit" meshes are authored inside a 1x1x1 box and normalised with Fit(), so they can replace
    //     a built-in primitive mesh while leaving transform, BoxCollider and baked NavMesh untouched.
    //   * "world" meshes are authored in real metres with their base at y = 0, for new collider-free
    //     decoration that is placed by transform.
    public static class Phase7L01AssetGen
    {
        public const string Dir = "Assets/Game/Models/Phase7/L01";

        // 2 m per texture tile, matching the Stage B swap-mesh convention.
        const float UV = 0.5f;
        // Bark is stretched by the trunk's anisotropic scale; ~1.2 keeps it near 1 tile / 2 m vertically.
        const float BARK_UV = 1.2f;

        // ------------------------------------------------------------------ deterministic RNG
        // Not UnityEngine.Random: this generator must produce byte-identical output on a re-run.
        sealed class Rng
        {
            uint s;
            public Rng(int seed) { s = (uint)(seed * 747796405u + 2891336453u); if (s == 0u) s = 2463534242u; }
            public float Next()
            {
                s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                return (s & 0xFFFFFFu) / 16777216f;
            }
            public float Range(float a, float b) { return a + (b - a) * Next(); }
            public int Int(int a, int b) { int v = a + (int)(Next() * (b - a + 1)); return v > b ? b : v; }
        }

        static int written, kept;
        static readonly StringBuilder log = new StringBuilder();

        // ------------------------------------------------------------------ mesh utilities

        static void Fit(Mesh mesh, Vector3 size, Vector3 centre)
        {
            Bounds b = mesh.bounds;
            Vector3[] vs = mesh.vertices;
            Vector3 s = new Vector3(
                b.size.x > 1e-5f ? size.x / b.size.x : 1f,
                b.size.y > 1e-5f ? size.y / b.size.y : 1f,
                b.size.z > 1e-5f ? size.z / b.size.z : 1f);
            for (int i = 0; i < vs.Length; i++)
                vs[i] = Vector3.Scale(vs[i] - b.center, s) + centre;
            mesh.vertices = vs;
            mesh.RecalculateBounds();
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
        }

        static void Save(string name, Mesh mesh, bool force)
        {
            if (!AssetDatabase.IsValidFolder(Dir)) Directory.CreateDirectory(Dir);
            string path = Dir + "/" + name + ".asset";
            if (!force && AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) { kept++; return; }
            mesh.name = name;
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            written++;
        }

        // A tapered limb along a curved spine. 'broken' cuts a jagged open tip, which is what reads as
        // dead wood rather than a rounded plastic stick.
        static void Limb(MeshBuilder mb, Vector3 origin, Vector3 dir, float length,
                         float r0, float r1, int segs, int seed, Vector3 bend, int sides, float uvScale, bool broken)
        {
            List<Vector3> spine = MeshGen.Spine(origin, dir.normalized, length, segs, bend, seed, length * .07f);
            List<float> radii = MeshGen.Radii(r0, r1, segs, 1.25f);
            if (broken) MeshGen.Tube(mb, spine, radii, sides, uvScale, seed, .38f, true, false, Mathf.Max(.02f, r1 * 2.2f), Mathf.Max(.008f, r1 * .9f));
            else MeshGen.Tube(mb, spine, radii, sides, uvScale, seed, .38f, true, true, 0f, 0f);
        }

        // ------------------------------------------------------------------ in-arena trunk mapping
        // The 13 in-arena trees keep their existing Trunk GameObject, its transform and its
        // CapsuleCollider. The trunk mesh therefore has to be authored in the SAME space as the
        // built-in Cylinder: radius <= 0.5, y in [-1, 1], centred on the origin.

        public static float LocalR(float t)
        {
            float flare = 1f + .60f * Mathf.Pow(1f - Mathf.Clamp01(t / .18f), 2f);
            return Mathf.Lerp(.30f, .15f, Mathf.Pow(t, .85f)) * flare;
        }

        // Local-space offset of the trunk axis at parameter t (used to attach branches in world space).
        static Vector2 LocalAxis(float t, float lx, float lz)
        {
            float k = Mathf.Pow(t, 1.7f);
            return new Vector2(lx * k, lz * k);
        }

        // World-space trunk axis and radius at parameter t, for a tree whose Trunk has localScale
        // (0.65, h, 0.65) and therefore spans world y = 0 .. 2h with XZ radius scaled by 0.65.
        static Vector3 WorldAxis(float t, float lx, float lz, float h)
        {
            Vector2 o = LocalAxis(t, lx, lz);
            return new Vector3(o.x * .65f, t * 2f * h, o.y * .65f);
        }

        static float WorldR(float t) { return LocalR(t) * .65f; }

        // ------------------------------------------------------------------ in-arena trunk mesh
        static Mesh BuildTrunk(int seed, float lx, float lz)
        {
            var mb = new MeshBuilder();
            const int segs = 10;
            var spine = new List<Vector3>();
            var radii = new List<float>();
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                Vector2 o = LocalAxis(t, lx, lz);
                spine.Add(new Vector3(
                    o.x + (Mathf.PerlinNoise(seed * .371f + 3.1f, t * 2.4f) - .5f) * .09f,
                    Mathf.Lerp(-1f, 1f, t),
                    o.y + (Mathf.PerlinNoise(seed * .533f + 8.7f, t * 2.4f) - .5f) * .09f));
                radii.Add(LocalR(t));
            }
            MeshGen.Tube(mb, spine, radii, 9, BARK_UV, seed, .34f, true, false, .05f, .02f);
            return mb.Build("P7_L01_Trunk_" + seed);
        }

        // ------------------------------------------------------------------ in-arena upper tree
        // Branches, dead twigs, splayed roots and (optionally) sparse foliage, all in real metres with
        // the base of the tree at the origin. Split across two MeshBuilders because a renderer carries
        // exactly one material: bark and foliage cannot share a mesh.
        static void BuildUpper(int seed, float h, float lx, float lz, bool leafy,
                               MeshBuilder bark, MeshBuilder foliage)
        {
            var rng = new Rng(seed * 7919 + 13);
            float height = 2f * h;

            // ---- roots: splayed at ground level, the single strongest "grown, not built" cue
            int roots = leafy ? 5 : 6;
            for (int i = 0; i < roots; i++)
            {
                float a = (i / (float)roots) * Mathf.PI * 2f + rng.Range(-.45f, .45f);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float len = rng.Range(1.0f, 2.3f);
                Limb(bark, radial * .20f + Vector3.up * .10f,
                     (radial + Vector3.up * .05f).normalized, len,
                     rng.Range(.10f, .17f), .015f, 4, seed + i * 31,
                     Vector3.Cross(radial, Vector3.up).normalized * len * .30f + Vector3.down * len * .12f,
                     5, UV, true);
            }

            // ---- primary branches, each with an optional secondary fork
            var tips = new List<Vector3>();
            int prim = leafy ? 6 : 4;
            for (int b = 0; b < prim; b++)
            {
                float t = rng.Range(.50f, .94f);
                float a = (b / (float)prim) * Mathf.PI * 2f + rng.Range(-.60f, .60f);
                Vector3 baseP = WorldAxis(t, lx, lz, h);
                float tr = WorldR(t);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 origin = baseP + radial * tr * .70f;
                float up = leafy ? rng.Range(.55f, 1.15f) : rng.Range(.30f, .75f);
                Vector3 dir = (radial + Vector3.up * up).normalized;
                float len = height * rng.Range(.14f, .27f);
                float r0 = Mathf.Max(.035f, tr * rng.Range(.45f, .75f));
                Vector3 side = Vector3.Cross(dir, Vector3.up);
                if (side.sqrMagnitude < 1e-5f) side = Vector3.right;
                side = side.normalized;
                Vector3 bend = side * (len * rng.Range(.12f, .30f)) + Vector3.down * (len * .10f);
                Limb(bark, origin, dir, len, r0, .012f, 5, seed + b * 17, bend, 6, UV, true);
                tips.Add(origin + dir * len + bend);

                if (rng.Next() > .34f)
                {
                    Vector3 d2 = (dir + radial * rng.Range(.40f, .90f) + Vector3.up * rng.Range(-.25f, .30f)).normalized;
                    float l2 = len * rng.Range(.45f, .72f);
                    Vector3 o2 = origin + dir * (len * rng.Range(.45f, .72f));
                    Vector3 s2 = Vector3.Cross(d2, Vector3.up);
                    if (s2.sqrMagnitude < 1e-5f) s2 = Vector3.right;
                    Limb(bark, o2, d2, l2, r0 * .55f, .008f, 4, seed + b * 17 + 5,
                         s2.normalized * (l2 * .20f), 5, UV, true);
                    tips.Add(o2 + d2 * l2);
                }
            }

            // ---- bare twigs: thin angular spikes. These are what stop the silhouette reading as a
            //      cone on a stick even where a crown is present.
            int twigs = leafy ? 5 : 8;
            for (int i = 0; i < twigs; i++)
            {
                float t = rng.Range(.32f, .90f);
                float a = rng.Range(0f, Mathf.PI * 2f);
                Vector3 baseP = WorldAxis(t, lx, lz, h);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 dir = (radial + Vector3.up * rng.Range(.60f, 1.70f)).normalized;
                float len = rng.Range(.6f, 2.0f);
                Vector3 side = Vector3.Cross(dir, Vector3.up);
                if (side.sqrMagnitude < 1e-5f) side = Vector3.right;
                Limb(bark, baseP + radial * (WorldR(t) * .45f), dir, len,
                     rng.Range(.020f, .048f), .006f, 3, seed + i * 53,
                     side.normalized * (len * .18f), 4, UV, true);
            }

            // ---- crown: sparse, asymmetric, hung off actual branch tips
            if (leafy && tips.Count > 0)
            {
                int clusters = rng.Int(3, 5);
                for (int c = 0; c < clusters; c++)
                {
                    Vector3 ctr = tips[rng.Int(0, tips.Count - 1)]
                                  + Vector3.up * rng.Range(-.35f, .60f)
                                  + new Vector3(rng.Range(-.55f, .55f), 0f, rng.Range(-.55f, .55f));
                    MeshGen.Blob(foliage, ctr, rng.Range(.60f, 1.30f), rng.Range(.50f, .78f),
                                 4, 8, UV, seed + c * 91, .58f, .12f,
                                 rng.Range(.85f, 1.30f), rng.Range(.85f, 1.30f));
                }
                // one low clinging cluster so the crown never reads as a clean cap
                float lt = rng.Range(.52f, .80f);
                float la = rng.Range(0f, Mathf.PI * 2f);
                Vector3 lc = WorldAxis(lt, lx, lz, h)
                             + new Vector3(Mathf.Cos(la), 0f, Mathf.Sin(la)) * rng.Range(.55f, 1.15f);
                MeshGen.Blob(foliage, lc, rng.Range(.42f, .85f), .60f, 3, 7, UV, seed + 501, .60f, .10f, 1f, 1f);
            }
        }

        // ------------------------------------------------------------------ world-space whole tree
        // Used for background / midground / landmark trees: authored in metres, base at y = 0.
        static void WorldTrunk(MeshBuilder mb, int seed, float height, float r0, float r1,
                               float leanX, float leanZ)
        {
            const int segs = 9;
            var spine = new List<Vector3>();
            var radii = new List<float>();
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float k = Mathf.Pow(t, 1.7f);
                spine.Add(new Vector3(
                    leanX * k + (Mathf.PerlinNoise(seed * .37f + 3.1f, t * 2.4f) - .5f) * height * .035f,
                    height * t,
                    leanZ * k + (Mathf.PerlinNoise(seed * .53f + 8.7f, t * 2.4f) - .5f) * height * .035f));
                float flare = 1f + .55f * Mathf.Pow(1f - Mathf.Clamp01(t / .16f), 2f);
                radii.Add(Mathf.Lerp(r0, r1, Mathf.Pow(t, .90f)) * flare);
            }
            MeshGen.Tube(mb, spine, radii, 9, UV, seed, .34f, true, false, Mathf.Max(.03f, r1 * 1.4f), Mathf.Max(.01f, r1 * .6f));
        }

        static Mesh BuildBgTree(int seed, float height, float r0, bool leafy, bool mega, out Mesh crown)
        {
            var bark = new MeshBuilder();
            var fol = new MeshBuilder();
            var rng = new Rng(seed * 3571 + 5);

            float leanX = rng.Range(-height * .16f, height * .16f);
            float leanZ = rng.Range(-height * .16f, height * .16f);
            WorldTrunk(bark, seed, height, r0, r0 * .40f, leanX, leanZ);

            // roots
            int roots = mega ? 10 : 6;
            for (int i = 0; i < roots; i++)
            {
                float a = (i / (float)roots) * Mathf.PI * 2f + rng.Range(-.40f, .40f);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float len = mega ? rng.Range(2.6f, 5.5f) : rng.Range(.9f, 2.1f);
                Limb(bark, radial * r0 * .70f + Vector3.up * .12f, (radial + Vector3.up * .05f).normalized,
                     len, r0 * rng.Range(.35f, .60f), .02f, 4, seed + i * 37,
                     Vector3.Cross(radial, Vector3.up).normalized * len * .28f + Vector3.down * len * .12f,
                     5, UV, true);
            }

            var tips = new List<Vector3>();
            int prim = mega ? 9 : (leafy ? 7 : 5);
            for (int b = 0; b < prim; b++)
            {
                float t = rng.Range(.42f, .93f);
                float a = (b / (float)prim) * Mathf.PI * 2f + rng.Range(-.65f, .65f);
                Vector3 origin = new Vector3(leanX * Mathf.Pow(t, 1.7f), height * t, leanZ * Mathf.Pow(t, 1.7f));
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float up = leafy ? rng.Range(.50f, 1.20f) : rng.Range(.25f, .80f);
                Vector3 dir = (radial + Vector3.up * up).normalized;
                float len = height * rng.Range(.16f, .34f);
                float rb = Mathf.Max(.04f, r0 * (1f - t * .7f) * rng.Range(.45f, .80f));
                Vector3 side = Vector3.Cross(dir, Vector3.up);
                if (side.sqrMagnitude < 1e-5f) side = Vector3.right;
                Limb(bark, origin + radial * r0 * .5f, dir, len, rb, .012f, 5, seed + b * 19,
                     side.normalized * (len * rng.Range(.15f, .35f)), 6, UV, true);
                Vector3 tip = origin + dir * len;
                tips.Add(tip);

                if (rng.Next() > .30f)
                {
                    Vector3 d2 = (dir + radial * rng.Range(.35f, .85f) + Vector3.up * rng.Range(-.30f, .35f)).normalized;
                    float l2 = len * rng.Range(.45f, .75f);
                    Limb(bark, origin + dir * (len * rng.Range(.45f, .70f)), d2, l2, rb * .55f, .008f,
                         4, seed + b * 19 + 7, Vector3.Cross(d2, Vector3.up).normalized * (l2 * .20f), 5, UV, true);
                    tips.Add(origin + dir * len * .6f + d2 * l2);
                }
            }

            // bare upper twigs
            int tw = mega ? 14 : (leafy ? 5 : 9);
            for (int i = 0; i < tw; i++)
            {
                float t = rng.Range(.30f, .92f);
                float a = rng.Range(0f, Mathf.PI * 2f);
                Vector3 origin = new Vector3(leanX * Mathf.Pow(t, 1.7f), height * t, leanZ * Mathf.Pow(t, 1.7f));
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 dir = (radial + Vector3.up * rng.Range(.7f, 2.0f)).normalized;
                float len = height * rng.Range(.08f, .22f);
                Vector3 side = Vector3.Cross(dir, Vector3.up);
                if (side.sqrMagnitude < 1e-5f) side = Vector3.right;
                Limb(bark, origin + radial * r0 * .4f, dir, len, rng.Range(.03f, .07f), .008f, 3,
                     seed + i * 61, side.normalized * (len * .20f), 4, UV, true);
            }

            if (leafy && tips.Count > 0)
            {
                int clusters = rng.Int(4, 7);
                for (int c = 0; c < clusters; c++)
                {
                    Vector3 ctr = tips[rng.Int(0, tips.Count - 1)]
                                  + Vector3.up * rng.Range(-.4f, .8f)
                                  + new Vector3(rng.Range(-.9f, .9f), 0f, rng.Range(-.9f, .9f));
                    MeshGen.Blob(fol, ctr, rng.Range(.9f, 2.1f), rng.Range(.45f, .72f), 4, 8, UV,
                                 seed + c * 97, .60f, .14f, rng.Range(.85f, 1.35f), rng.Range(.85f, 1.35f));
                }
            }

            crown = fol.FaceCount > 0 ? fol.Build("P7_L01_BgCrown_" + seed) : null;
            return bark.Build("P7_L01_BgTree_" + seed);
        }

        // ------------------------------------------------------------------ rocks / stones / logs

        static Mesh BuildRockUnit(int seed, float jag, float subdiv)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 131 + 3);
            MeshGen.Rock(mb, Vector3.zero, .5f, (int)subdiv, UV, seed, jag,
                         new Vector3(rng.Range(.9f, 1.2f), rng.Range(.75f, 1.0f), rng.Range(.85f, 1.15f)));
            Mesh m = mb.Build("P7_L01_Rock_" + seed);
            // Match the built-in GrayboxRock footprint exactly so the scaled renderer keeps its size.
            Fit(m, new Vector3(1.10f, 1.00f, 1.00f), Vector3.zero);
            return m;
        }

        static Mesh BuildStoneUnit(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 211 + 9);
            // A leaning, chipped monolith: a tube with a narrow base and a broken crown.
            var spine = new List<Vector3>();
            var radii = new List<float>();
            const int segs = 5;
            float lx = rng.Range(-.10f, .10f), lz = rng.Range(-.10f, .10f);
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                spine.Add(new Vector3(lx * t * t, Mathf.Lerp(-.5f, .5f, t), lz * t * t));
                radii.Add(Mathf.Lerp(.30f, .22f, t) * rng.Range(.92f, 1.08f));
            }
            MeshGen.Tube(mb, spine, radii, 6, UV, seed, .30f, true, false, .10f, .05f);
            Mesh m = mb.Build("P7_L01_StoneUnit_" + seed);
            Fit(m, Vector3.one, Vector3.zero);
            return m;
        }

        static Mesh BuildLogUnit(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 307 + 11);
            // Authored along X inside the unit box, so it can replace the FallenTrunk cubes.
            var spine = new List<Vector3>();
            var radii = new List<float>();
            const int segs = 7;
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                spine.Add(new Vector3(Mathf.Lerp(-.5f, .5f, t), rng.Range(-.04f, .04f), rng.Range(-.05f, .05f)));
                float flare = 1f + .22f * Mathf.Pow(1f - Mathf.Clamp01(t / .12f), 2f);
                radii.Add(Mathf.Lerp(.30f, .24f, t) * flare);
            }
            MeshGen.Tube(mb, spine, radii, 8, UV, seed, .30f, true, true, 0f, 0f);
            // A couple of broken stubs so it does not read as a clean pipe.
            for (int s = 0; s < 3; s++)
            {
                float t = rng.Range(.25f, .85f);
                Vector3 o = new Vector3(Mathf.Lerp(-.5f, .5f, t), 0f, 0f);
                Vector3 d = new Vector3(rng.Range(-.3f, .3f), rng.Range(.5f, 1f), rng.Range(-.6f, .6f)).normalized;
                Limb(mb, o, d, rng.Range(.10f, .22f), .055f, .012f, 2, seed + s * 23, Vector3.zero, 4, UV, true);
            }
            Mesh m = mb.Build("P7_L01_Log_" + seed);
            Fit(m, Vector3.one, Vector3.zero);
            return m;
        }

        // ------------------------------------------------------------------ ground

        // The arena ground is one 40 x 40 box drawn with a 2 m/tile texture, i.e. a perfectly aligned
        // 20 x 20 grid of identical cells. Patches alone cannot hide that. This replacement subdivides
        // the top face and WARPS the UVs, so the tiling no longer lines up with itself and the eye has
        // no grid to lock onto. Authored in unit-cube space and normalised to exactly 1x1x1, so the
        // renderer's transform, its BoxCollider and the baked NavMesh are all untouched.
        static Vector2 WarpUv(Vector3 p, int seed)
        {
            const float tilesPerUnit = 20f; // 40 m face / 2 m per tile
            float u = p.x * tilesPerUnit;
            float v = p.z * tilesPerUnit;
            u += (Mathf.PerlinNoise(p.x * 3.7f + seed * .013f, p.z * 3.7f) - .5f) * 1.15f;
            v += (Mathf.PerlinNoise(p.x * 3.7f, p.z * 3.7f + seed * .019f + 20f) - .5f) * 1.15f;
            return new Vector2(u, v);
        }

        static Mesh BuildGroundUnit(int seed)
        {
            var mb = new MeshBuilder();
            const int n = 40;

            // top face, subdivided, warped UVs. Shared corners get identical UVs because the warp is
            // a pure function of position, so there are no seams.
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                {
                    float x0 = -.5f + (float)i / n, x1 = -.5f + (float)(i + 1) / n;
                    float z0 = -.5f + (float)j / n, z1 = -.5f + (float)(j + 1) / n;
                    Vector3 a = new Vector3(x0, .5f, z0), b = new Vector3(x1, .5f, z0);
                    Vector3 c = new Vector3(x1, .5f, z1), d = new Vector3(x0, .5f, z1);
                    mb.QuadUv(a, b, c, d, Vector3.up,
                              WarpUv(a, seed), WarpUv(b, seed), WarpUv(c, seed), WarpUv(d, seed));
                }

            // sides and bottom: plain faces, never the subject but they must exist so the box stays
            // closed under any grazing angle.
            Vector3[] sx0 = { new Vector3(-.5f, -.5f, -.5f), new Vector3(-.5f, -.5f, .5f), new Vector3(-.5f, .5f, .5f), new Vector3(-.5f, .5f, -.5f) };
            Vector3[] sx1 = { new Vector3(.5f, -.5f, -.5f), new Vector3(.5f, -.5f, .5f), new Vector3(.5f, .5f, .5f), new Vector3(.5f, .5f, -.5f) };
            mb.Quad(sx0[0], sx0[1], sx0[2], sx0[3], Vector3.left, 4f);
            mb.Quad(sx1[0], sx1[1], sx1[2], sx1[3], Vector3.right, 4f);
            mb.Quad(sx0[0], sx1[0], sx1[3], sx0[3], Vector3.back, 4f);
            mb.Quad(sx0[1], sx0[2], sx1[2], sx1[1], Vector3.forward, 4f);
            mb.Quad(sx0[0], sx0[3], sx1[3], sx1[0], Vector3.down, 4f);

            Mesh m = mb.Build("P7_L01_GroundWarp");
            Fit(m, Vector3.one, Vector3.zero);
            return m;
        }

        static Mesh BuildPatch(int seed, float size, float jag, float depth)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 419 + 17);
            const int n = 16;
            var edge = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = (i / (float)n) * Mathf.PI * 2f;
                float r = size * .5f * (1f - jag * .45f + jag * Mathf.PerlinNoise(
                    seed * .13f + Mathf.Cos(a) * 2.3f, Mathf.Sin(a) * 2.3f + seed * .07f));
                edge[i] = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r * rng.Range(.75f, 1.25f));
            }
            // top fan
            for (int i = 0; i < n; i++)
                mb.OrientedTri(Vector3.zero, edge[i], edge[(i + 1) % n], Vector3.up, UV);
            // skirt down so the raised edge never shows a floating gap at grazing angles
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector3 a = edge[i], b = edge[j];
                Vector3 a2 = a + Vector3.down * depth, b2 = b + Vector3.down * depth;
                Vector3 outward = (a + b) * .5f;
                mb.Quad(a, b, b2, a2, outward, UV);
            }
            return mb.Build("P7_L01_Patch_" + seed);
        }

        // Organic path ribbon: a meandering, width-varying strip authored in world metres on y = 0.
        static Mesh BuildPath(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 523 + 7);
            const int steps = 26;
            float z0 = -19.5f, z1 = 5.5f;
            var left = new Vector3[steps + 1];
            var right = new Vector3[steps + 1];

            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                float z = Mathf.Lerp(z0, z1, t);
                // Lateral meander: two octaves, so it drifts and also wobbles.
                float cx = Mathf.Sin(t * 2.6f + .8f) * 1.55f
                         + Mathf.Sin(t * 6.1f + 2.3f) * .55f
                         + (Mathf.PerlinNoise(seed * .11f, t * 3.4f) - .5f) * 1.1f;
                // Width varies organically, tapering slightly at both ends.
                float w = (2.05f
                         + Mathf.Sin(t * 4.3f + 1.1f) * .62f
                         + (Mathf.PerlinNoise(seed * .29f + 5.5f, t * 2.7f) - .5f) * .95f)
                         * Mathf.Lerp(.72f, 1f, Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * .5f + .5f);
                float jl = rng.Range(-.28f, .28f), jr = rng.Range(-.28f, .28f);
                left[i] = new Vector3(cx - w * .5f + jl, 0f, z);
                right[i] = new Vector3(cx + w * .5f + jr, 0f, z);
            }

            for (int i = 0; i < steps; i++)
            {
                Vector3 a = left[i], b = right[i], c = right[i + 1], d = left[i + 1];
                mb.Quad(a, b, c, d, Vector3.up, UV);
            }
            // Shallow skirt so the ribbon reads as worn ground, not a decal floating on the terrain.
            for (int i = 0; i < steps; i++)
            {
                Vector3 a = left[i], d = left[i + 1];
                mb.Quad(a, d, d + Vector3.down * .05f, a + Vector3.down * .05f, Vector3.left, UV);
                Vector3 b = right[i], c = right[i + 1];
                mb.Quad(b, b + Vector3.down * .05f, c + Vector3.down * .05f, c, Vector3.right, UV);
            }
            return mb.Build("P7_L01_Path");
        }

        // ------------------------------------------------------------------ boundary / framing

        // Scalloped earth bank that sits on and behind an invisible boundary wall, in world metres.
        static Mesh BuildBerm(int seed, float length, float height, float depth, bool alongX)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 601 + 13);
            const int steps = 30;
            var top = new Vector3[steps + 1];
            var outer = new Vector3[steps + 1];

            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                float along = Mathf.Lerp(-length * .5f, length * .5f, t);
                float h = height * (.62f + .38f * Mathf.PerlinNoise(seed * .17f + 2.2f, t * 5.0f))
                          * (1f - .35f * Mathf.Pow(Mathf.Abs(t - .5f) * 2f, 3f));
                float d = depth * (.55f + .45f * Mathf.PerlinNoise(seed * .23f + 7.7f, t * 3.8f));
                if (alongX)
                {
                    top[i] = new Vector3(along, h, 0f);
                    outer[i] = new Vector3(along + rng.Range(-.6f, .6f), h * .15f, -d);
                }
                else
                {
                    top[i] = new Vector3(0f, h, along);
                    outer[i] = new Vector3(-d, h * .15f, along + rng.Range(-.6f, .6f));
                }
            }

            for (int i = 0; i < steps; i++)
            {
                Vector3 a = top[i], b = top[i + 1], c = outer[i + 1], d = outer[i];
                Vector3 outward = alongX ? Vector3.back : Vector3.left;
                mb.Quad(a, b, c, d, outward, UV);
                // inner face, facing the arena
                Vector3 a2 = a; a2.y = -.4f;
                Vector3 b2 = b; b2.y = -.4f;
                Vector3 inward = alongX ? Vector3.forward : Vector3.right;
                mb.Quad(a2, b2, b, a, inward, UV);
                // crest ridge so the top is not a razor edge
                Vector3 ca = a + (alongX ? Vector3.back : Vector3.left) * .35f + Vector3.up * .12f;
                Vector3 cb = b + (alongX ? Vector3.back : Vector3.left) * .35f + Vector3.up * .12f;
                mb.Quad(a, b, cb, ca, Vector3.up, UV);
            }
            return mb.Build("P7_L01_Berm_" + seed);
        }

        // ------------------------------------------------------------------ portal dressing

        static Mesh BuildShrine(int seed, float radius, int count)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 733 + 3);
            // Ring of broken standing stones plus a fallen lintel: a ruined shrine, no gameplay.
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.Lerp(200f, 340f, (i + .5f) / count) * Mathf.Deg2Rad;
                // skip the slab where the portal body sits
                if (Mathf.Abs(Mathf.Cos(a) - 0f) < .001f) { }
                Vector3 p = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                float hgt = rng.Range(1.6f, 3.4f);
                var spine = new List<Vector3>();
                var radii = new List<float>();
                const int segs = 4;
                float lx = rng.Range(-.14f, .14f), lz = rng.Range(-.14f, .14f);
                for (int s = 0; s <= segs; s++)
                {
                    float t = (float)s / segs;
                    spine.Add(p + new Vector3(lx * t * t, hgt * t, lz * t * t));
                    radii.Add(Mathf.Lerp(.24f, .17f, t) * rng.Range(.9f, 1.1f));
                }
                MeshGen.Tube(mb, spine, radii, 6, UV, seed + i * 41, .34f, true, false, .12f, .06f);
            }
            // fallen lintel
            Vector3 lp = new Vector3(-radius * .55f, .28f, radius * .78f);
            Limb(mb, lp, new Vector3(1f, .05f, .12f).normalized, radius * 1.5f, .26f, .22f, 5, seed + 900,
                 Vector3.zero, 6, UV, true);
            return mb.Build("P7_L01_Shrine");
        }

        static Mesh BuildPortalRoots(int seed, float radius)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 811 + 5);
            // Twisted roots clawing up and around the portal frame.
            for (int i = 0; i < 9; i++)
            {
                float a = Mathf.Lerp(120f, 420f, i / 9f) * Mathf.Deg2Rad;
                Vector3 ground = new Vector3(Mathf.Cos(a) * (radius + rng.Range(.1f, .9f)), .05f,
                                             Mathf.Sin(a) * (radius * .35f + rng.Range(.1f, .7f)));
                Vector3 dir = (-new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .35f + Vector3.up * 1.0f).normalized;
                float len = rng.Range(1.4f, 3.2f);
                Limb(mb, ground, dir, len, rng.Range(.10f, .18f), .02f, 5, seed + i * 29,
                     Vector3.Cross(dir, Vector3.up).normalized * (len * rng.Range(.10f, .34f)),
                     5, UV, true);
            }
            return mb.Build("P7_L01_PortalRoots");
        }

        // ------------------------------------------------------------------ ground scatter
        // Low surface roots: they wander outward and hug the ground, so they read as the forest
        // growing through the floor rather than as props dropped on it.
        static Mesh BuildRootSprawl(int seed, float radius, int count)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 941 + 11);
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f + rng.Range(-.5f, .5f);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 origin = radial * rng.Range(.05f, .35f) + Vector3.up * .04f;
                Vector3 dir = (radial + Vector3.up * rng.Range(.02f, .16f)).normalized;
                float len = radius * rng.Range(.55f, 1.0f);
                Vector3 side = Vector3.Cross(radial, Vector3.up).normalized;
                Limb(mb, origin, dir, len, rng.Range(.055f, .115f), .012f, 4, seed + i * 19,
                     side * (len * rng.Range(.14f, .40f)) + Vector3.down * (len * .08f), 5, UV, true);
                // a forked offshoot
                if (rng.Next() > .4f)
                {
                    Vector3 d2 = (radial + side * rng.Range(-.7f, .7f) + Vector3.up * .05f).normalized;
                    Limb(mb, origin + dir * (len * rng.Range(.35f, .65f)), d2, len * rng.Range(.30f, .55f),
                         rng.Range(.03f, .06f), .008f, 3, seed + i * 19 + 3,
                         Vector3.down * (len * .06f), 4, UV, true);
                }
            }
            return mb.Build("P7_L01_Roots_" + seed);
        }

        // Dead twig litter: criss-crossed broken branches lying flat.
        static Mesh BuildDebris(int seed, float radius, int twigs)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 1031 + 7);
            for (int i = 0; i < twigs; i++)
            {
                Vector3 p = new Vector3(rng.Range(-radius, radius), rng.Range(.02f, .10f), rng.Range(-radius, radius));
                Vector3 dir = new Vector3(rng.Range(-1f, 1f), rng.Range(-.12f, .22f), rng.Range(-1f, 1f)).normalized;
                float len = rng.Range(.35f, 1.35f);
                Limb(mb, p, dir, len, rng.Range(.018f, .052f), .008f, 3, seed + i * 13,
                     Vector3.down * (len * .10f), 4, UV, true);
            }
            return mb.Build("P7_L01_Debris_" + seed);
        }

        // Low corrupted growth: squat clumps of unnatural foliage hugging the ground.
        static Mesh BuildGrowth(int seed, float radius, int blobs)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 1103 + 3);
            for (int i = 0; i < blobs; i++)
            {
                Vector3 c = new Vector3(rng.Range(-radius, radius), rng.Range(.05f, .30f), rng.Range(-radius, radius));
                MeshGen.Blob(mb, c, rng.Range(.30f, .78f), rng.Range(.35f, .60f), 3, 7, UV,
                             seed + i * 71, .68f, .30f, rng.Range(.9f, 1.4f), rng.Range(.9f, 1.4f));
            }
            return mb.Build("P7_L01_Growth_" + seed);
        }

        // ------------------------------------------------------------------ entry point

        public static string BuildAll(bool force = false)
        {
            written = 0; kept = 0;
            log.Length = 0;
            log.AppendLine("=== Phase7 L01 geometry build ===");

            // ---- the 13 in-arena trees.
            // h is the existing Trunk localScale.y, so the mesh drops straight onto the untouched
            // transform and CapsuleCollider. Leans are in Cylinder-local units.
            float[] hh = { 2.9f, 3.3f, 3.7f, 4.1f, 2.9f, 3.3f, 3.7f, 4.1f, 2.9f, 3.3f, 3.7f, 4.1f, 2.9f };
            float[] lx = { -0.90f, 0.40f, 1.10f, -0.50f, 0.80f, -1.20f, 0.30f, 1.00f, -0.70f, 0.60f, -1.10f, 0.90f, -0.40f };
            float[] lz = { 0.30f, -1.00f, 0.50f, -0.80f, 0.90f, -0.20f, 1.10f, -0.60f, 0.90f, -1.20f, 0.40f, 0.80f, -1.00f };
            // 1,4,7,10,13 were already crownless before this pass, so they stay the dead ones.
            bool[] leafy = { false, true, true, false, true, true, false, true, true, true, false, true, false };

            for (int i = 0; i < hh.Length; i++)
            {
                int seed = 101 + i * 7;
                Mesh trunk = BuildTrunk(seed, lx[i], lz[i]);
                Save("P7_L01_Trunk_" + (i + 1), trunk, force);

                var bark = new MeshBuilder();
                var fol = new MeshBuilder();
                BuildUpper(seed, hh[i], lx[i], lz[i], leafy[i], bark, fol);
                Mesh bm = bark.Build("P7_L01_UpperBark_" + (i + 1));
                Save("P7_L01_UpperBark_" + (i + 1), bm, force);
                if (fol.FaceCount > 0)
                {
                    Mesh fm = fol.Build("P7_L01_UpperLeaf_" + (i + 1));
                    Save("P7_L01_UpperLeaf_" + (i + 1), fm, force);
                }
            }

            // ---- background tree library: 8 dead silhouettes + 4 crowned
            for (int i = 0; i < 8; i++)
            {
                int seed = 900 + i * 13;
                Mesh crown;
                Mesh bark = BuildBgTree(seed, 9f + (i % 4) * 2.6f, .26f + (i % 3) * .07f, false, false, out crown);
                Save("P7_L01_BgTree_" + i, bark, force);
            }
            for (int i = 0; i < 4; i++)
            {
                int seed = 1300 + i * 17;
                Mesh crown;
                Mesh bark = BuildBgTree(seed, 10f + i * 1.9f, .30f + i * .05f, true, false, out crown);
                Save("P7_L01_BgLeaf_" + i, bark, force);
                if (crown != null) Save("P7_L01_BgLeafCrown_" + i, crown, force);
            }
            {
                Mesh crown;
                Mesh bark = BuildBgTree(4242, 21f, .95f, false, true, out crown);
                Save("P7_L01_MegaTree", bark, force);
                if (crown != null) Save("P7_L01_MegaCrown", crown, force);
            }

            // ---- unit-space replacements
            for (int i = 0; i < 6; i++) Save("P7_L01_Rock_" + i, BuildRockUnit(700 + i * 11, .55f, i < 3 ? 1f : 2f), force);
            for (int i = 0; i < 3; i++) Save("P7_L01_StoneUnit_" + i, BuildStoneUnit(760 + i * 7), force);
            for (int i = 0; i < 3; i++) Save("P7_L01_Log_" + i, BuildLogUnit(780 + i * 9), force);

            // ---- ground
            Save("P7_L01_GroundWarp", BuildGroundUnit(4711), force);
            for (int i = 0; i < 4; i++) Save("P7_L01_Patch_" + i, BuildPatch(310 + i * 23, 7.5f + i * 2.2f, .85f, .06f), force);
            Save("P7_L01_Path", BuildPath(555), force);

            // ---- boundary banks
            Save("P7_L01_Berm_X", BuildBerm(410, 44f, 2.6f, 2.2f, true), force);
            Save("P7_L01_Berm_Z", BuildBerm(430, 44f, 2.6f, 2.2f, false), force);

            // ---- ground scatter library
            for (int i = 0; i < 4; i++) Save("P7_L01_Roots_" + i, BuildRootSprawl(1200 + i * 29, 1.6f + i * .55f, 5 + i), force);
            for (int i = 0; i < 4; i++) Save("P7_L01_Debris_" + i, BuildDebris(1400 + i * 31, 1.0f + i * .30f, 7 + i * 3), force);
            for (int i = 0; i < 3; i++) Save("P7_L01_Growth_" + i, BuildGrowth(1600 + i * 37, .9f + i * .35f, 3 + i), force);

            // ---- portal dressing
            Save("P7_L01_Shrine", BuildShrine(880, 4.6f, 7), force);
            Save("P7_L01_PortalRoots", BuildPortalRoots(890, 2.2f), force);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            log.AppendLine("written=" + written + " kept=" + kept);
            string report = log.ToString();
            Debug.Log("[L01Gen] " + report);
            return report;
        }
    }
}
