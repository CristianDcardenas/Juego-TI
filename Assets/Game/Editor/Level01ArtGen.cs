using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace JuegoTI.EditorTools
{
    // Level01 art-direction geometry library.
    //
    // Every mesh here is NEW (own folder, own name prefix) so nothing that already ships can be
    // re-GUIDed. Materials are never authored or edited: the scene driver draws each mesh with an
    // existing calibrated P7_* material.
    //
    // All meshes are authored in real metres with their base at y = 0, so the driver only has to
    // position / rotate / scale them.
    //
    // IMPORTANT: SaveInPlace() never calls DeleteAsset+CreateAsset on an existing mesh. It rewrites
    // the vertex/index buffers of the asset that is already on disk, which preserves the GUID. That is
    // what makes it safe to iterate on this file while the scene already references its output.
    public static class Level01ArtGen
    {
        public const string Dir = "Assets/Game/Models/Level01Art";

        const float UV = 0.5f;      // 2 m per texture tile, the project convention
        const float FOL_UV = 0.7f;  // foliage reads better at a slightly finer tile

        // ------------------------------------------------------------------ deterministic RNG
        sealed class Rng
        {
            uint s;
            public Rng(int seed) { s = (uint)(seed * 747796405u + 2891336453u); if (s == 0u) s = 2463534242u; }
            public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFFu) / 16777216f; }
            public float Range(float a, float b) { return a + (b - a) * Next(); }
            public int Int(int a, int b) { int v = a + (int)(Next() * (b - a + 1)); return v > b ? b : v; }
        }

        static int written, kept;
        static readonly StringBuilder log = new StringBuilder();

        // ------------------------------------------------------------------ saving

        static void SaveInPlace(string name, Mesh built, bool force)
        {
            if (!AssetDatabase.IsValidFolder(Dir)) Directory.CreateDirectory(Dir);
            string path = Dir + "/" + name + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);

            if (existing != null && !force) { kept++; return; }

            if (existing == null)
            {
                built.name = name;
                AssetDatabase.CreateAsset(built, path);
                written++;
                return;
            }

            // Rewrite in place: same asset object, same GUID, same fileID.
            existing.Clear();
            if (built.vertexCount > 65000)
                existing.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            existing.SetVertices(new List<Vector3>(built.vertices));
            existing.SetUVs(0, new List<Vector2>(built.uv));
            existing.SetTriangles(built.triangles, 0, true);
            existing.RecalculateNormals();
            existing.RecalculateTangents();
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);
            written++;
        }

        // ------------------------------------------------------------------ shared bits

        static float Nz(float seed, float x, float y) { return Mathf.PerlinNoise(seed + x, y); }

        // A tapered limb along a curved spine. 'broken' cuts a jagged open tip (dead wood).
        static void Limb(MeshBuilder mb, Vector3 origin, Vector3 dir, float length,
                         float r0, float r1, int segs, int seed, Vector3 bend, int sides, bool broken)
        {
            Vector3 d = dir.sqrMagnitude > 1e-8f ? dir.normalized : Vector3.up;
            List<Vector3> spine = MeshGen.Spine(origin, d, length, segs, bend, seed, length * .06f);
            List<float> radii = MeshGen.Radii(r0, r1, segs, 1.25f);
            if (broken)
                MeshGen.Tube(mb, spine, radii, sides, UV, seed, .40f, true, false,
                             Mathf.Max(.02f, r1 * 2.2f), Mathf.Max(.008f, r1 * .9f));
            else
                MeshGen.Tube(mb, spine, radii, sides, UV, seed, .40f, true, true, 0f, 0f);
        }

        static Vector3 Perp(Vector3 dir)
        {
            Vector3 side = Vector3.Cross(dir, Vector3.up);
            if (side.sqrMagnitude < 1e-5f) side = Vector3.right;
            return side.normalized;
        }

        // ------------------------------------------------------------------ trees

        // Big twisted tree. Two meshes because a renderer carries one material: bark + foliage.
        static Mesh BuildTree(int seed, float height, float r0, bool leafy, bool mega, out Mesh foliage)
        {
            var bark = new MeshBuilder();
            var fol = new MeshBuilder();
            var rng = new Rng(seed * 7919 + 17);

            float leanX = rng.Range(-.22f, .22f) * height;
            float leanZ = rng.Range(-.22f, .22f) * height;
            float twist = rng.Range(-2.4f, 2.4f);
            int segs = mega ? 16 : 12;
            const float footY = -0.8f;

            // ---- trunk: tapered, flared at the base, helically twisted, wobbled
            var spine = new List<Vector3>();
            var radii = new List<float>();
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float k = Mathf.Pow(t, 1.65f);
                float tw = twist * t * t;
                float br = r0 * .95f * Mathf.Pow(t, 1.30f);
                float px = leanX * k + Mathf.Cos(tw) * br;
                float pz = leanZ * k + Mathf.Sin(tw) * br;
                px += (Nz(seed * .37f + 3.1f, 0f, t * 3.1f) - .5f) * height * .032f;
                pz += (Nz(seed * .53f + 8.7f, 0f, t * 3.1f) - .5f) * height * .032f;
                spine.Add(new Vector3(px, Mathf.Lerp(footY, height, t), pz));
                float flare = 1f + .85f * Mathf.Pow(1f - Mathf.Clamp01(t / .13f), 2.5f);
                radii.Add(Mathf.Lerp(r0, r0 * .26f, Mathf.Pow(t, .80f)) * flare);
            }
            MeshGen.Tube(bark, spine, radii, 10, UV, seed, .44f, true, false,
                         Mathf.Max(.06f, r0 * .95f), Mathf.Max(.02f, r0 * .42f));

            // ---- buttress roots: the single strongest "grown, not built" cue
            int roots = mega ? 11 : rng.Int(6, 9);
            for (int i = 0; i < roots; i++)
            {
                float a = (i / (float)roots) * Mathf.PI * 2f + rng.Range(-.40f, .40f);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float len = mega ? rng.Range(3.4f, 6.8f) : rng.Range(1.5f, 3.4f);
                Limb(bark, radial * r0 * .85f + new Vector3(0f, -.1f, 0f),
                     (radial + Vector3.up * rng.Range(.02f, .10f)).normalized, len,
                     r0 * rng.Range(.30f, .52f), .03f, 4, seed + i * 37,
                     Perp(radial) * len * rng.Range(.16f, .34f) + Vector3.down * len * .16f,
                     6, false);
            }

            // ---- branches: two tiers, each with a secondary fork
            var tips = new List<Vector3>();
            int prim = mega ? 12 : (leafy ? 8 : 6);
            for (int b = 0; b < prim; b++)
            {
                float t = rng.Range(.34f, .92f);
                float a = (b / (float)prim) * Mathf.PI * 2f + rng.Range(-.70f, .70f);
                float k = Mathf.Pow(t, 1.65f);
                float tw = twist * t * t;
                float br = r0 * .95f * Mathf.Pow(t, 1.30f);
                Vector3 axis = new Vector3(leanX * k + Mathf.Cos(tw) * br, Mathf.Lerp(footY, height, t),
                                           leanZ * k + Mathf.Sin(tw) * br);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float up = leafy ? rng.Range(.55f, 1.30f) : rng.Range(.30f, .85f);
                Vector3 dir = (radial + Vector3.up * up).normalized;
                float len = height * rng.Range(.20f, .40f);
                float rb = Mathf.Max(.06f, r0 * (1f - t * .55f) * rng.Range(.35f, .62f));
                Vector3 side = Perp(dir);
                Limb(bark, axis + radial * r0 * .35f, dir, len, rb, .015f, 5, seed + b * 19,
                     side * (len * rng.Range(.12f, .34f)) + Vector3.down * (len * .07f), 6, true);
                Vector3 tip = axis + dir * len;
                tips.Add(tip);

                if (rng.Next() > .25f)
                {
                    Vector3 d2 = (dir + radial * rng.Range(.35f, .90f)
                                      + Vector3.up * rng.Range(-.35f, .40f)).normalized;
                    float l2 = len * rng.Range(.42f, .74f);
                    Vector3 o2 = axis + dir * (len * rng.Range(.42f, .70f));
                    Limb(bark, o2, d2, l2, rb * .52f, .010f, 4, seed + b * 19 + 7,
                         Perp(d2) * (l2 * .18f), 5, true);
                    tips.Add(o2 + d2 * l2);
                }
            }

            // ---- bare upper twigs: what stops the silhouette reading as a cone on a stick
            int tw2 = mega ? 20 : (leafy ? 9 : 14);
            for (int i = 0; i < tw2; i++)
            {
                float t = rng.Range(.30f, .94f);
                float a = rng.Range(0f, Mathf.PI * 2f);
                float k = Mathf.Pow(t, 1.65f);
                float tw = twist * t * t;
                float br = r0 * .95f * Mathf.Pow(t, 1.30f);
                Vector3 axis = new Vector3(leanX * k + Mathf.Cos(tw) * br, Mathf.Lerp(footY, height, t),
                                           leanZ * k + Mathf.Sin(tw) * br);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 dir = (radial + Vector3.up * rng.Range(.7f, 2.2f)).normalized;
                float len = height * rng.Range(.07f, .20f);
                Limb(bark, axis + radial * r0 * .30f, dir, len, rng.Range(.025f, .060f), .007f, 3,
                     seed + i * 61, Perp(dir) * (len * .20f), 4, true);
            }

            // ---- crown: sparse clusters hung off real branch tips. Deliberately few and small so the
            //      canopy reads as separated leaf masses with gaps, never as one solid blob.
            if (leafy && tips.Count > 0)
            {
                int clusters = mega ? rng.Int(13, 18) : rng.Int(7, 11);
                for (int c = 0; c < clusters; c++)
                {
                    Vector3 ctr = tips[rng.Int(0, tips.Count - 1)]
                                  + Vector3.up * rng.Range(-.6f, 1.4f)
                                  + new Vector3(rng.Range(-1.6f, 1.6f), 0f, rng.Range(-1.6f, 1.6f));
                    float rad = mega ? rng.Range(.85f, 2.00f) : rng.Range(.42f, 1.10f);
                    MeshGen.Blob(fol, ctr, rad, rng.Range(.40f, .66f), 3, 6, FOL_UV,
                                 seed + c * 97, .74f, .16f,
                                 rng.Range(.80f, 1.45f), rng.Range(.80f, 1.45f));
                }
                // one low clinging cluster so the crown never reads as a clean cap
                Vector3 lc = tips[rng.Int(0, tips.Count - 1)] + Vector3.down * rng.Range(.6f, 1.8f);
                MeshGen.Blob(fol, lc, rng.Range(.38f, .85f) * (mega ? 1.7f : 1f), .52f, 3, 6, FOL_UV,
                             seed + 733, .66f, .14f, 1f, 1f);
            }

            foliage = fol.FaceCount > 0 ? fol.Build("L01A_TreeCrown_" + seed) : null;
            return bark.Build("L01A_Tree_" + seed);
        }

        // Small crooked understory tree.
        static Mesh BuildSapling(int seed, float height, out Mesh foliage)
        {
            var bark = new MeshBuilder();
            var fol = new MeshBuilder();
            var rng = new Rng(seed * 4409 + 7);
            float leanX = rng.Range(-.30f, .30f) * height;
            float leanZ = rng.Range(-.30f, .30f) * height;

            var spine = new List<Vector3>();
            var radii = new List<float>();
            int segs = 8;
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float k = Mathf.Pow(t, 1.5f);
                spine.Add(new Vector3(
                    leanX * k + Mathf.Sin(t * 4.2f) * height * .035f,
                    Mathf.Lerp(-0.3f, height, t),
                    leanZ * k + Mathf.Cos(t * 3.7f) * height * .035f));
                float flare = 1f + .70f * Mathf.Pow(1f - Mathf.Clamp01(t / .16f), 2.2f);
                radii.Add(Mathf.Lerp(.075f, .022f, Mathf.Pow(t, .85f)) * flare);
            }
            MeshGen.Tube(bark, spine, radii, 7, UV, seed, .40f, true, false, .035f, .016f);

            var tips = new List<Vector3>();
            int br = rng.Int(4, 6);
            for (int b = 0; b < br; b++)
            {
                float t = rng.Range(.45f, .92f);
                Vector3 ax = spine[Mathf.Clamp(Mathf.RoundToInt(t * segs), 0, segs)];
                float a = (b / (float)br) * Mathf.PI * 2f + rng.Range(-.6f, .6f);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 dir = (radial + Vector3.up * rng.Range(.7f, 1.6f)).normalized;
                float len = height * rng.Range(.20f, .36f);
                Limb(bark, ax, dir, len, .045f, .012f, 4, seed + b * 23,
                     Perp(dir) * (len * .22f), 5, true);
                tips.Add(ax + dir * len);
            }

            int cl = rng.Int(4, 7);
            for (int c = 0; c < cl; c++)
            {
                Vector3 ctr = tips[rng.Int(0, tips.Count - 1)]
                              + Vector3.up * rng.Range(-.30f, .45f)
                              + new Vector3(rng.Range(-.5f, .5f), 0f, rng.Range(-.5f, .5f));
                MeshGen.Blob(fol, ctr, rng.Range(.38f, .95f), rng.Range(.50f, .78f), 3, 6, FOL_UV,
                             seed + c * 71, .70f, .16f, rng.Range(.9f, 1.3f), rng.Range(.9f, 1.3f));
            }

            foliage = fol.Build("L01A_SaplingCrown_" + seed);
            return bark.Build("L01A_Sapling_" + seed);
        }

        // Overhead foliage mass: a ragged horizontal sheet of blobs that frames the sky.
        static Mesh BuildCanopy(int seed, float radius, float height)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 1327 + 3);
            int n = rng.Int(9, 14);
            for (int i = 0; i < n; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float r = Mathf.Sqrt(rng.Next()) * radius;
                Vector3 c = new Vector3(Mathf.Cos(a) * r, height + rng.Range(-1.4f, 1.4f), Mathf.Sin(a) * r);
                MeshGen.Blob(mb, c, rng.Range(.75f, 1.75f), rng.Range(.26f, .48f), 3, 6, FOL_UV,
                             seed + i * 37, .74f, .16f, rng.Range(.9f, 1.4f), rng.Range(.9f, 1.4f));
            }
            return mb.Build("L01A_Canopy_" + seed);
        }

        // ------------------------------------------------------------------ ground cover

        // Shallow organic dome with an irregular perimeter. Used as a ground "material brea" -
        // because the perimeter drops to the ground plane there is no straight edge to read as a decal.
        static Mesh BuildDome(int seed, int sides)
        {
            var mb = new MeshBuilder();
            const float rimY = 0.004f;
            const float height = 0.10f;
            var rim = new Vector3[sides];
            var mid = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                float k = 1f + .62f * (Nz(seed * .17f, Mathf.Cos(a) * 1.9f, Mathf.Sin(a) * 1.9f) - .5f);
                float r = Mathf.Clamp(k, .42f, 1.34f);
                rim[i] = new Vector3(Mathf.Cos(a) * r, rimY, Mathf.Sin(a) * r);
                mid[i] = new Vector3(Mathf.Cos(a) * r * .58f, height * .70f, Mathf.Sin(a) * r * .58f);
            }
            Vector3 c = new Vector3(0f, height, 0f);
            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                mb.OrientedTri(c, mid[i], mid[j], Vector3.up, UV);
                mb.Quad(mid[i], mid[j], rim[j], rim[i], (mid[i] + mid[j]) * .5f - new Vector3(0f, height, 0f), UV);
            }
            return mb.Build("L01A_Dome_" + seed);
        }

        // Low bush: a handful of foliage blobs on short stems.
        static Mesh BuildShrub(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 2333 + 11);
            int stems = rng.Int(2, 4);
            for (int s = 0; s < stems; s++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                Vector3 o = new Vector3(Mathf.Cos(a) * rng.Range(.05f, .30f), 0f, Mathf.Sin(a) * rng.Range(.05f, .30f));
                Vector3 d = (new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * .4f + Vector3.up).normalized;
                Limb(mb, o, d, rng.Range(.35f, .75f), .035f, .012f, 3, seed + s * 13, Vector3.zero, 4, true);
            }
            int blobs = rng.Int(4, 7);
            for (int i = 0; i < blobs; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float r = Mathf.Sqrt(rng.Next()) * .55f;
                Vector3 c = new Vector3(Mathf.Cos(a) * r, rng.Range(.20f, .78f), Mathf.Sin(a) * r);
                MeshGen.Blob(mb, c, rng.Range(.28f, .62f), rng.Range(.55f, .85f), 3, 6, FOL_UV,
                             seed + i * 47, .72f, .18f, rng.Range(.9f, 1.3f), rng.Range(.9f, 1.3f));
            }
            return mb.Build("L01A_Shrub_" + seed);
        }

        // Grass / fern tuft: splayed tapered blades.
        static Mesh BuildFern(int seed, float height, int blades)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 3517 + 5);
            for (int i = 0; i < blades; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float len = height * rng.Range(.55f, 1.05f);
                Vector3 dir = (radial * rng.Range(.20f, .65f) + Vector3.up).normalized;
                var spine = MeshGen.Spine(Vector3.zero, dir, len, 3,
                                          radial * (len * .36f) + Vector3.down * (len * .10f),
                                          seed + i * 9, len * .05f);
                var radii = MeshGen.Radii(rng.Range(.016f, .030f), .004f, 3, 1.1f);
                MeshGen.Tube(mb, spine, radii, 3, UV * 2f, seed + i * 9, .22f, true, true, 0f, 0f);
            }
            return mb.Build("L01A_Fern_" + seed);
        }

        // Ground-hugging root sprawl, radius-normalised so the driver scales it.
        static Mesh BuildRootSprawl(int seed, int count)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 941 + 11);
            for (int i = 0; i < count; i++)
            {
                float a = (i / (float)count) * Mathf.PI * 2f + rng.Range(-.5f, .5f);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 origin = radial * rng.Range(.04f, .26f) + Vector3.up * .05f;
                Vector3 dir = (radial + Vector3.up * rng.Range(.02f, .14f)).normalized;
                float len = rng.Range(.55f, 1.0f);
                Limb(mb, origin, dir, len, rng.Range(.055f, .120f), .010f, 4, seed + i * 19,
                     Perp(radial) * (len * rng.Range(.16f, .42f)) + Vector3.down * (len * .10f), 5, false);
                if (rng.Next() > .35f)
                {
                    Vector3 d2 = (radial + Perp(radial) * rng.Range(-.8f, .8f) + Vector3.up * .05f).normalized;
                    Limb(mb, origin + dir * (len * rng.Range(.35f, .65f)), d2, len * rng.Range(.30f, .58f),
                         rng.Range(.028f, .060f), .007f, 3, seed + i * 19 + 3,
                         Vector3.down * (len * .06f), 4, true);
                }
            }
            return mb.Build("L01A_RootSprawl_" + seed);
        }

        // A long thick root crossing the ground: strong foreground interest.
        static Mesh BuildRootBridge(int seed, float length)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 2081 + 13);
            var spine = new List<Vector3>();
            var radii = new List<float>();
            int segs = 10;
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float hump = Mathf.Sin(t * Mathf.PI) * length * rng.Range(.03f, .07f);
                spine.Add(new Vector3(
                    Mathf.Lerp(-length * .5f, length * .5f, t),
                    hump + (Nz(seed * .21f, 0f, t * 4f) - .5f) * .16f,
                    Mathf.Sin(t * 5.1f + seed) * length * .08f));
                float flare = 1f + .35f * Mathf.Pow(1f - Mathf.Clamp01(t / .10f), 2f);
                radii.Add(Mathf.Lerp(.24f, .07f, Mathf.Pow(t, .9f)) * rng.Range(.85f, 1.2f) * flare);
            }
            MeshGen.Tube(mb, spine, radii, 6, UV, seed, .42f, true, false, .06f, .03f);
            for (int i = 0; i < 3; i++)
            {
                float t = rng.Range(.2f, .8f);
                Vector3 o = spine[Mathf.Clamp(Mathf.RoundToInt(t * segs), 0, segs)];
                Vector3 d = (new Vector3(rng.Range(-1f, 1f), rng.Range(-.1f, .2f), rng.Range(-1f, 1f))).normalized;
                Limb(mb, o, d, rng.Range(.6f, 1.6f), .075f, .015f, 4, seed + i * 31, Perp(d) * .2f, 4, true);
            }
            return mb.Build("L01A_RootBridge_" + seed);
        }

        // Dieback litter: criss-crossed broken branches lying flat.
        static Mesh BuildDebris(int seed, int twigs)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 1031 + 7);
            for (int i = 0; i < twigs; i++)
            {
                Vector3 p = new Vector3(rng.Range(-.5f, .5f), rng.Range(.02f, .09f), rng.Range(-.5f, .5f));
                Vector3 dir = new Vector3(rng.Range(-1f, 1f), rng.Range(-.12f, .22f), rng.Range(-1f, 1f)).normalized;
                float len = rng.Range(.22f, .78f);
                Limb(mb, p, dir, len, rng.Range(.018f, .048f), .008f, 3, seed + i * 13,
                     Vector3.down * (len * .10f), 4, true);
            }
            return mb.Build("L01A_Debris_" + seed);
        }

        static Mesh BuildBoulder(int seed, float jag, int subdiv)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 131 + 3);
            MeshGen.Rock(mb, Vector3.zero, 1f, subdiv, UV, seed, jag,
                         new Vector3(rng.Range(.85f, 1.25f), rng.Range(.62f, .95f), rng.Range(.80f, 1.20f)));
            return mb.Build("L01A_Boulder_" + seed);
        }

        // ------------------------------------------------------------------ boundary ridge

        // A lumpy embankment, not a wall: the crest height and the crest line wander along the length
        // and the cross-section is rounded, so there is no level top edge to read as masonry.
        static Mesh BuildRidge(int seed, float length, float depth, float baseH, bool alongX)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 601 + 13);
            const int steps = 46;
            // cross-section: (depth fraction, height fraction)
            float[] pd = { 0.00f, 0.09f, 0.20f, 0.34f, 0.52f, 0.80f, 1.16f, 1.58f };
            float[] ph = { -0.30f, 0.34f, 0.70f, 0.94f, 1.00f, 0.82f, 0.44f, -0.30f };
            int np = pd.Length;

            var grid = new Vector3[steps + 1][];
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                float along = Mathf.Lerp(-length * .5f, length * .5f, t);
                // crest height: broad variation plus occasional deep notches (gaps a player can see through)
                float h = baseH * (.52f + .48f * Nz(seed * .17f, 0f, t * 5.2f));
                float notch = Nz(seed * .41f + 11f, 0f, t * 2.3f);
                if (notch < .30f) h *= Mathf.Lerp(.34f, 1f, notch / .30f);
                float dScale = depth * (.80f + .40f * Nz(seed * .23f + 7f, 0f, t * 3.4f));
                float shift = (Nz(seed * .31f + 3f, 0f, t * 6f) - .5f) * dScale * .40f;

                grid[i] = new Vector3[np];
                for (int j = 0; j < np; j++)
                {
                    float d = pd[j] * dScale + shift * pd[j];
                    float y = ph[j] * h + (Nz(seed * .07f + j * 3f, 0f, t * 7f) - .5f) * h * .16f;
                    grid[i][j] = alongX ? new Vector3(along + rng.Range(-.15f, .15f), y, d)
                                        : new Vector3(d, y, along + rng.Range(-.15f, .15f));
                }
            }

            for (int i = 0; i < steps; i++)
                for (int j = 0; j < np - 1; j++)
                {
                    Vector3 a = grid[i][j], b = grid[i][j + 1], c = grid[i + 1][j + 1], d2 = grid[i + 1][j];
                    // Outward is measured from the ridge's foot line, so the inner face points at the
                    // arena and the crest points up without any per-face case analysis.
                    Vector3 core = alongX ? new Vector3((a.x + d2.x) * .5f, -baseH * .30f, depth * .42f)
                                          : new Vector3(depth * .42f, -baseH * .30f, (a.z + d2.z) * .5f);
                    Vector3 outward = (a + b + c + d2) * .25f - core;
                    if (outward.sqrMagnitude < 1e-6f) outward = Vector3.up;
                    mb.Quad(a, b, c, d2, outward, UV);
                }

            return mb.Build(alongX ? "L01A_Ridge_X" : "L01A_Ridge_Z");
        }

        // ------------------------------------------------------------------ portal composition

        // A ruined gate: two stacked-block piers, an arch ring, a keystone and broken coping.
        static Mesh BuildPortalArch(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 1237 + 5);
            const float half = 1.85f;   // inner clear half-width
            const float pierH = 3.60f;  // springing line
            const float pierW = 1.05f;

            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (half + pierW * .5f);
                int n = 4;
                float y = -0.5f;
                for (int i = 0; i < n; i++)
                {
                    float bh = (pierH - y) / (n - i);
                    Vector3 c = new Vector3(x + rng.Range(-.05f, .05f), y + bh * .5f, rng.Range(-.05f, .05f));
                    Vector3 sz = new Vector3(pierW * rng.Range(.94f, 1.06f), bh * 1.02f, 1.00f * rng.Range(.92f, 1.06f));
                    Quaternion rot = Quaternion.Euler(rng.Range(-1.4f, 1.4f), rng.Range(-3.0f, 3.0f), rng.Range(-1.2f, 1.2f));
                    mb.Box(c, sz, rot, UV, .10f);
                    y += bh;
                }
                // capital
                mb.Box(new Vector3(x, pierH + .16f, 0f),
                       new Vector3(pierW * 1.28f, .34f, 1.16f),
                       Quaternion.Euler(0f, rng.Range(-4f, 4f), 0f), UV, .08f);
            }

            // arch ring
            MeshGen.Arc(mb, new Vector3(0f, pierH, 0f), half + .18f, 0f, 180f, 20,
                        .40f, 7, UV, seed + 3, .30f, true);

            // keystone + broken coping
            mb.Box(new Vector3(0f, pierH + half + .52f, 0f), new Vector3(.66f, .84f, .98f),
                   Quaternion.Euler(0f, 0f, 0f), UV, .10f);
            for (int i = 0; i < 6; i++)
            {
                float a = Mathf.Lerp(196f, 344f, i / 5f) * Mathf.Deg2Rad;
                float rr = half + .78f;
                float px = Mathf.Cos(a) * rr;
                float py = pierH + Mathf.Sin(a) * rr;
                if (py < pierH + .30f) py = pierH + .30f + Mathf.Abs(px) * .10f;
                mb.Box(new Vector3(px, py + .10f, rng.Range(-.10f, .10f)),
                       new Vector3(rng.Range(.42f, .82f), rng.Range(.30f, .68f), rng.Range(.50f, .92f)),
                       Quaternion.Euler(rng.Range(-7f, 7f), rng.Range(0f, 45f), rng.Range(-9f, 9f)), UV, .08f);
            }

            return mb.Build("L01A_PortalArch");
        }

        // A run of stacked, partly missing masonry. Authored along +X from 0 to length.
        static Mesh BuildRuinWall(int seed, float length, float height)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 1553 + 9);
            float x = 0f;
            while (x < length)
            {
                float bw = rng.Range(.55f, 1.15f);
                if (x + bw > length) bw = length - x;
                if (bw < .12f) break;
                float hh = height * (.34f + .66f * Nz(seed * .19f, 0f, (x / length) * 4.6f));
                int courses = Mathf.Max(1, Mathf.RoundToInt(hh / .42f));
                for (int c = 0; c < courses; c++)
                {
                    if (c > 0 && rng.Next() < .22f) break; // missing block
                    float cy = .21f + c * .42f;
                    mb.Box(new Vector3(x + bw * .5f + rng.Range(-.03f, .03f), cy, rng.Range(-.05f, .05f)),
                           new Vector3(bw * rng.Range(.92f, 1.02f), .40f, rng.Range(.72f, .95f)),
                           Quaternion.Euler(rng.Range(-2f, 2f), rng.Range(-4f, 4f), rng.Range(-3f, 3f)),
                           UV, .07f);
                }
                x += bw;
            }
            return mb.Build("L01A_RuinWall_" + seed);
        }

        // Broken flagstone apron.
        static Mesh BuildPaving(int seed, float radiusX, float radiusZ, int slabs)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 1777 + 3);
            for (int i = 0; i < slabs; i++)
            {
                float u = rng.Range(-1f, 1f), v = rng.Range(-1f, 1f);
                if (u * u + v * v > 1f) { i--; continue; }
                Vector3 c = new Vector3(u * radiusX, rng.Range(.015f, .055f), v * radiusZ);
                Vector3 sz = new Vector3(rng.Range(.55f, 1.35f), .10f, rng.Range(.45f, 1.10f));
                MeshGen.Slab(mb, c, sz, UV, seed + i * 17, .16f);
            }
            return mb.Build("L01A_Paving_" + seed);
        }

        // Leaning chipped menhir, base at origin, height 1 (driver scales Y).
        static Mesh BuildMenhir(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 1999 + 7);
            var spine = new List<Vector3>();
            var radii = new List<float>();
            int segs = 6;
            float lx = rng.Range(-.14f, .14f), lz = rng.Range(-.14f, .14f);
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float k = t * t;
                spine.Add(new Vector3(lx * k, Mathf.Lerp(-.10f, 1f, t), lz * k));
                float flare = 1f + .30f * Mathf.Pow(1f - Mathf.Clamp01(t / .15f), 2f);
                radii.Add(Mathf.Lerp(.150f, .085f, t) * flare * rng.Range(.92f, 1.08f));
            }
            MeshGen.Tube(mb, spine, radii, 6, UV, seed, .34f, true, false, .10f, .05f);
            return mb.Build("L01A_Menhir_" + seed);
        }

        // Squat stone brazier bowl.
        static Mesh BuildBrazier(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 2113 + 11);
            var spine = new List<Vector3>();
            var radii = new List<float>();
            int segs = 4;
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                spine.Add(new Vector3(0f, Mathf.Lerp(-.06f, .40f, t), 0f));
                radii.Add(t < .55f ? Mathf.Lerp(.16f, .13f, t / .55f) : Mathf.Lerp(.13f, .30f, (t - .55f) / .45f));
            }
            MeshGen.Tube(mb, spine, radii, 8, UV, seed, .20f, true, false, .10f, .05f);
            for (int i = 0; i < 5; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                mb.Box(new Vector3(Mathf.Cos(a) * .30f, rng.Range(.02f, .12f), Mathf.Sin(a) * .30f),
                       new Vector3(rng.Range(.14f, .26f), rng.Range(.10f, .20f), rng.Range(.14f, .26f)),
                       Quaternion.Euler(rng.Range(-12f, 12f), rng.Range(0f, 90f), rng.Range(-12f, 12f)), UV, .06f);
            }
            return mb.Build("L01A_Brazier");
        }

        // Corrupted growth cluster: violet spires and swollen blobs.
        static Mesh BuildCorruptCoral(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 2311 + 5);
            int spires = rng.Int(4, 8);
            for (int i = 0; i < spires; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float r = rng.Range(.02f, .38f);
                Vector3 o = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                Vector3 d = (new Vector3(Mathf.Cos(a) * .35f, 1f, Mathf.Sin(a) * .35f)).normalized;
                float len = rng.Range(.30f, 1.05f);
                Limb(mb, o, d, len, rng.Range(.045f, .095f), .010f, 4, seed + i * 23,
                     Perp(d) * (len * rng.Range(.10f, .30f)), 5, true);
            }
            int blobs = rng.Int(2, 4);
            for (int i = 0; i < blobs; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float r = rng.Range(0f, .45f);
                MeshGen.Blob(mb, new Vector3(Mathf.Cos(a) * r, rng.Range(.06f, .26f), Mathf.Sin(a) * r),
                             rng.Range(.14f, .32f), rng.Range(.55f, .85f), 3, 6, FOL_UV,
                             seed + i * 59, .70f, .20f, 1f, 1f);
            }
            return mb.Build("L01A_CorruptCoral_" + seed);
        }

        // Thin emissive splinter: the violet "crack" accent.
        static Mesh BuildSplinter(int seed, float height)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed * 2473 + 13);
            var spine = new List<Vector3>();
            var radii = new List<float>();
            int segs = 4;
            float lx = rng.Range(-.10f, .10f), lz = rng.Range(-.10f, .10f);
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                spine.Add(new Vector3(lx * t * t, height * t, lz * t * t));
                radii.Add(Mathf.Lerp(.055f, .012f, t) * rng.Range(.85f, 1.15f));
            }
            MeshGen.Tube(mb, spine, radii, 5, FOL_UV, seed, .30f, true, false, .05f, .02f);
            return mb.Build("L01A_Splinter_" + seed);
        }

        // ------------------------------------------------------------------ entry point

        public static string BuildAll(bool force)
        {
            written = 0; kept = 0;
            log.Length = 0;
            log.AppendLine("=== Level01 art-direction geometry ===");

            // ---- big trees: 6 crowned, 3 dead
            float[] th = { 15.5f, 13.0f, 18.0f, 14.5f, 16.5f, 12.5f, 17.0f, 14.0f, 19.0f };
            float[] tr = { 0.72f, 0.55f, 0.95f, 0.62f, 0.85f, 0.50f, 0.78f, 0.60f, 0.90f };
            bool[] tl = { true, true, true, true, true, true, false, false, false };
            for (int i = 0; i < th.Length; i++)
            {
                int seed = 2100 + i * 37;
                Mesh crown;
                Mesh bark = BuildTree(seed, th[i], tr[i], tl[i], false, out crown);
                SaveInPlace("L01A_Tree_" + i, bark, force);
                if (crown != null) SaveInPlace("L01A_TreeCrown_" + i, crown, force);
            }

            // ---- the colossal corrupted tree (secondary landmark)
            {
                Mesh crown;
                Mesh bark = BuildTree(3301, 24.0f, 1.38f, true, true, out crown);
                SaveInPlace("L01A_MegaTree", bark, force);
                if (crown != null) SaveInPlace("L01A_MegaCrown", crown, force);
            }

            // ---- understory saplings
            for (int i = 0; i < 3; i++)
            {
                Mesh crown;
                Mesh bark = BuildSapling(4200 + i * 29, 4.2f + i * 1.5f, out crown);
                SaveInPlace("L01A_Sapling_" + i, bark, force);
                if (crown != null) SaveInPlace("L01A_SaplingCrown_" + i, crown, force);
            }

            // ---- overhead canopy frames
            for (int i = 0; i < 4; i++)
                SaveInPlace("L01A_Canopy_" + i, BuildCanopy(5100 + i * 41, 6.5f + i * 1.8f, 0f), force);

            // ---- ground cover
            for (int i = 0; i < 6; i++) SaveInPlace("L01A_Dome_" + i, BuildDome(6100 + i * 19, 18 + i * 2), force);
            for (int i = 0; i < 4; i++) SaveInPlace("L01A_Shrub_" + i, BuildShrub(6200 + i * 23), force);
            for (int i = 0; i < 4; i++) SaveInPlace("L01A_Fern_" + i, BuildFern(6300 + i * 31, .55f + i * .16f, 9 + i * 2), force);
            for (int i = 0; i < 4; i++) SaveInPlace("L01A_RootSprawl_" + i, BuildRootSprawl(6400 + i * 29, 6 + i), force);
            for (int i = 0; i < 2; i++) SaveInPlace("L01A_RootBridge_" + i, BuildRootBridge(6500 + i * 17, 7.5f + i * 3f), force);
            for (int i = 0; i < 3; i++) SaveInPlace("L01A_Debris_" + i, BuildDebris(6600 + i * 37, 8 + i * 3), force);
            for (int i = 0; i < 5; i++) SaveInPlace("L01A_Boulder_" + i, BuildBoulder(6700 + i * 13, .58f, i < 3 ? 2 : 1), force);

            // ---- boundary ridge
            SaveInPlace("L01A_Ridge_X", BuildRidge(7100, 48f, 2.1f, 2.9f, true), force);
            SaveInPlace("L01A_Ridge_Z", BuildRidge(7200, 48f, 2.1f, 2.9f, false), force);

            // ---- portal composition
            SaveInPlace("L01A_PortalArch", BuildPortalArch(7300), force);
            for (int i = 0; i < 3; i++) SaveInPlace("L01A_RuinWall_" + i, BuildRuinWall(7400 + i * 11, 6.5f + i * 1.5f, 1.5f + i * .45f), force);
            for (int i = 0; i < 3; i++) SaveInPlace("L01A_Paving_" + i, BuildPaving(7500 + i * 19, 3.4f + i * .8f, 2.6f + i * .6f, 16 + i * 4), force);
            for (int i = 0; i < 3; i++) SaveInPlace("L01A_Menhir_" + i, BuildMenhir(7600 + i * 7), force);
            SaveInPlace("L01A_Brazier", BuildBrazier(7700), force);
            for (int i = 0; i < 3; i++) SaveInPlace("L01A_CorruptCoral_" + i, BuildCorruptCoral(7800 + i * 31), force);
            for (int i = 0; i < 3; i++) SaveInPlace("L01A_Splinter_" + i, BuildSplinter(7900 + i * 13, .55f + i * .30f), force);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            log.AppendLine("written=" + written + " kept=" + kept);
            string report = log.ToString();
            Debug.Log("[L01ArtGen] " + report);
            return report;
        }
    }
}
