using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace JuegoTI.EditorTools
{
    // Level02 art-direction geometry library.
    //
    // Level02 is ANCIENT CORRUPTED DARK-FANTASY RUINS, not a forest. The kit is therefore a masonry
    // kit: broken columns, ruined walls, archways, arcades, a monumental ritual gate, stairs,
    // terraces, rubble, a broken colossus, a shattered tower, and a small set of corruption pieces.
    //
    // Every mesh is NEW (own folder, own L02A_ prefix) so nothing that already ships can be re-GUIDed.
    // Materials are never authored or edited: the scene driver draws each mesh with an existing
    // calibrated P7_* material.
    //
    // All meshes are authored in real metres with their base at y = 0 and centred on the origin in
    // XZ, so the driver only has to position / rotate / scale them.
    //
    // SaveInPlace() never calls DeleteAsset+CreateAsset on an existing mesh: it rewrites the vertex
    // and index buffers of the mesh already on disk, which preserves the GUID. That is what makes it
    // safe to iterate on this file while the scene already references its output.
    public static class Level02ArtGen
    {
        public const string Dir = "Assets/Game/Models/Level02Art";

        const float UV = 0.5f;      // 2 m per texture tile, the project convention
        const float FINE = 0.85f;   // small pieces read better with a finer tile

        // ------------------------------------------------------------------ deterministic RNG
        sealed class Rng
        {
            uint s;
            public Rng(int seed) { s = (uint)(seed * 747796405u + 2891336453u); if (s == 0u) s = 2463534242u; }
            public float Next() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return (s & 0xFFFFFFu) / 16777216f; }
            public float Range(float a, float b) { return a + (b - a) * Next(); }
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

        // ------------------------------------------------------------------ primitives

        static float Nz(int seed, float x, float y) { return Mathf.PerlinNoise(seed * .37f + x, seed * .11f + y); }

        static Vector3 Pt(float[] xs, int i, float y, float z) { return new Vector3(xs[i], y, z); }

        // Six faces of an arbitrary (possibly non-planar-cornered) hexahedron.
        static void Hex(MeshBuilder mb, Vector3[] c, float uv)
        {
            mb.Quad(c[0], c[3], c[2], c[1], Vector3.back, uv);
            mb.Quad(c[4], c[5], c[6], c[7], Vector3.forward, uv);
            mb.Quad(c[0], c[1], c[5], c[4], Vector3.down, uv);
            mb.Quad(c[3], c[7], c[6], c[2], Vector3.up, uv);
            mb.Quad(c[0], c[4], c[7], c[3], Vector3.left, uv);
            mb.Quad(c[1], c[2], c[6], c[5], Vector3.right, uv);
        }

        // Square-section masonry arch swept over an arc in the XY plane, extruded along Z.
        // Only the intrados, extrados and the two side faces are emitted: adjacent voussoirs share
        // their joint faces, so emitting those would leave hidden interior geometry behind.
        static void ArchRing(MeshBuilder mb, float cx, float cy, float rin, float rout, float depth,
                             int steps, int seed, float aFromDeg, float aToDeg, float uv, float lump)
        {
            float hz = depth * .5f;
            for (int i = 0; i < steps; i++)
            {
                float t0 = (float)i / steps, t1 = (float)(i + 1) / steps;
                float a0 = Mathf.Lerp(aFromDeg, aToDeg, t0) * Mathf.Deg2Rad;
                float a1 = Mathf.Lerp(aFromDeg, aToDeg, t1) * Mathf.Deg2Rad;
                float j0 = 1f + lump * (Nz(seed + i, 0f, 3.1f) - .5f);
                float j1 = 1f + lump * (Nz(seed + i + 1, 0f, 3.1f) - .5f);

                Vector3 in0 = new Vector3(cx + Mathf.Cos(a0) * rin, cy + Mathf.Sin(a0) * rin, 0f);
                Vector3 in1 = new Vector3(cx + Mathf.Cos(a1) * rin, cy + Mathf.Sin(a1) * rin, 0f);
                Vector3 ou0 = new Vector3(cx + Mathf.Cos(a0) * rout * j0, cy + Mathf.Sin(a0) * rout * j0, 0f);
                Vector3 ou1 = new Vector3(cx + Mathf.Cos(a1) * rout * j1, cy + Mathf.Sin(a1) * rout * j1, 0f);

                Vector3 mid = new Vector3(cx + Mathf.Cos((a0 + a1) * .5f) * rin, cy + Mathf.Sin((a0 + a1) * .5f) * rin, 0f);
                Vector3 inward = new Vector3(cx, cy, 0f) - mid;
                Vector3 outward = -inward;

                // intrados
                mb.Quad(in0 + Vector3.back * hz, in1 + Vector3.back * hz, in1 + Vector3.forward * hz,
                        in0 + Vector3.forward * hz, inward, uv);
                // extrados
                mb.Quad(ou0 + Vector3.back * hz, ou0 + Vector3.forward * hz, ou1 + Vector3.forward * hz,
                        ou1 + Vector3.back * hz, outward, uv);
                // side faces
                mb.Quad(in0 + Vector3.back * hz, ou0 + Vector3.back * hz, ou1 + Vector3.back * hz,
                        in1 + Vector3.back * hz, Vector3.back, uv);
                mb.Quad(in0 + Vector3.forward * hz, in1 + Vector3.forward * hz, ou1 + Vector3.forward * hz,
                        ou0 + Vector3.forward * hz, Vector3.forward, uv);
            }
        }

        // Battered (tapering) masonry block: rectangle at y0 shrinking to a rectangle at y1.
        static void TaperBox(MeshBuilder mb, float y0, float y1, float sx0, float sz0, float sx1, float sz1,
                             Vector3 offset, float uv, int seed, float rough)
        {
            Vector3[] c = new Vector3[8];
            float[] ax = { -1f, 1f, 1f, -1f, -1f, 1f, 1f, -1f };
            float[] ay = { 0f, 0f, 0f, 0f, 1f, 1f, 1f, 1f };
            float[] az = { -1f, -1f, 1f, 1f, -1f, -1f, 1f, 1f };
            for (int i = 0; i < 8; i++)
            {
                float t = ay[i];
                float r = 1f + rough * (Nz(seed + i, ax[i] * 1.7f, az[i] * 1.7f) - .5f);
                float sx = Mathf.Lerp(sx0, sx1, t) * .5f * r;
                float sz = Mathf.Lerp(sz0, sz1, t) * .5f * r;
                c[i] = offset + new Vector3(ax[i] * sx, Mathf.Lerp(y0, y1, t), az[i] * sz);
            }
            Hex(mb, c, uv);
        }

        // Column shaft with a flared foot and a very slight entasis.
        static void Shaft(MeshBuilder mb, int seed, float h, float r0, float r1, int sides, int segs,
                          float uv, bool brokenTop)
        {
            var spine = new List<Vector3>();
            var radii = new List<float>();
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                spine.Add(new Vector3((Nz(seed, t * 2.3f, 0f) - .5f) * h * .004f,
                                      h * t,
                                      (Nz(seed + 9, t * 2.3f, 0f) - .5f) * h * .004f));
                float flare = 1f + .20f * Mathf.Pow(1f - t, 3.2f);
                float entasis = 1f + .05f * Mathf.Sin(t * Mathf.PI);
                radii.Add(Mathf.Lerp(r0, r1, Mathf.Pow(t, 1.15f)) * flare * entasis);
            }
            if (brokenTop)
                MeshGen.Tube(mb, spine, radii, sides, uv, seed, .16f, true, false,
                             Mathf.Max(.06f, h * .10f), Mathf.Max(.02f, r1 * .55f));
            else
                MeshGen.Tube(mb, spine, radii, sides, uv, seed, .16f, true, true, 0f, 0f);
        }

        // ------------------------------------------------------------------ builders

        static Mesh BuildColumnShaft(int seed, float h, float r0, float r1)
        {
            var mb = new MeshBuilder();
            Shaft(mb, seed, h, r0, r1, 12, 9, UV, false);
            return mb.Build("x");
        }

        static Mesh BuildColumnBroken(int seed, float h, float r0, float r1)
        {
            var mb = new MeshBuilder();
            Shaft(mb, seed, h, r0, r1, 12, 7, UV, true);
            return mb.Build("x");
        }

        static Mesh BuildColumnDrums(int seed)
        {
            // A collapsed column: three drums, each tipped off-axis and stacked short.
            var mb = new MeshBuilder();
            var rng = new Rng(seed);
            float y = 0f;
            for (int d = 0; d < 3; d++)
            {
                float h = rng.Range(.62f, .82f);
                float r = .52f * rng.Range(.94f, 1.04f);
                var spine = new List<Vector3>();
                var radii = new List<float>();
                for (int i = 0; i <= 3; i++)
                {
                    float t = (float)i / 3;
                    spine.Add(new Vector3(rng.Range(-.05f, .05f), y + h * t, rng.Range(-.05f, .05f)));
                    radii.Add(r * (1f - .03f * t));
                }
                MeshGen.Tube(mb, spine, radii, 12, UV, seed + d, .18f, true, true, 0f, 0f);
                y += h;
            }
            return mb.Build("x");
        }

        static Mesh BuildCapital(int seed)
        {
            var mb = new MeshBuilder();
            // echinus: a short flaring block, then the square abacus on top
            TaperBox(mb, 0f, .26f, 1.34f, 1.34f, 1.72f, 1.72f, Vector3.zero, UV, seed, .06f);
            mb.Box(new Vector3(0f, .40f, 0f), new Vector3(1.98f, .28f, 1.98f), UV);
            return mb.Build("x");
        }

        static Mesh BuildPlinth(int seed)
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, .14f, 0f), new Vector3(2.34f, .28f, 2.34f), UV);
            mb.Box(new Vector3(0f, .38f, 0f), new Vector3(1.98f, .20f, 1.98f), UV);
            return mb.Build("x");
        }

        // ---- ruined wall with a broken (jagged) top edge and a ragged footprint
        static Mesh BuildRuinWall(int seed, float w, float h, float d, int segs, float jag)
        {
            var mb = new MeshBuilder();
            float hx = w * .5f, hz = d * .5f;
            var xs = new float[segs + 1];
            var top = new float[segs + 1];
            var zf = new float[segs + 1];
            var zb = new float[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                xs[i] = Mathf.Lerp(-hx, hx, t);
                float n = Nz(seed, t * 4.1f, 2.7f);
                float n2 = Nz(seed + 31, t * 9.3f, 5.1f);
                top[i] = Mathf.Max(h * .18f, h * (1f - jag * (.62f * n + .38f * n2)));
                zf[i] = -hz - (Nz(seed + 5, t * 3.3f, 0f) - .5f) * d * .30f;
                zb[i] = hz + (Nz(seed + 7, t * 3.3f, 0f) - .5f) * d * .30f;
            }
            for (int i = 0; i < segs; i++)
            {
                mb.Quad(new Vector3(xs[i], 0f, zf[i]), new Vector3(xs[i + 1], 0f, zf[i + 1]),
                        new Vector3(xs[i + 1], top[i + 1], zf[i + 1]), new Vector3(xs[i], top[i], zf[i]),
                        Vector3.back, UV);
                mb.Quad(new Vector3(xs[i], 0f, zb[i]), new Vector3(xs[i], top[i], zb[i]),
                        new Vector3(xs[i + 1], top[i + 1], zb[i + 1]), new Vector3(xs[i + 1], 0f, zb[i + 1]),
                        Vector3.forward, UV);
                mb.Quad(new Vector3(xs[i], top[i], zf[i]), new Vector3(xs[i], top[i], zb[i]),
                        new Vector3(xs[i + 1], top[i + 1], zb[i + 1]), new Vector3(xs[i + 1], top[i + 1], zf[i + 1]),
                        Vector3.up, UV);
            }
            mb.Quad(new Vector3(xs[0], 0f, zb[0]), new Vector3(xs[0], 0f, zf[0]),
                    new Vector3(xs[0], top[0], zf[0]), new Vector3(xs[0], top[0], zb[0]), Vector3.left, UV);
            mb.Quad(new Vector3(xs[segs], 0f, zf[segs]), new Vector3(xs[segs], 0f, zb[segs]),
                    new Vector3(xs[segs], top[segs], zb[segs]), new Vector3(xs[segs], top[segs], zf[segs]),
                    Vector3.right, UV);
            return mb.Build("x");
        }

        // ---- the primary landmark: a monumental corrupted ritual gate
        // Two battered piers, a square-section arch, and a broken attic. The opening is 6.6 m wide and
        // 9.5 m to the crown so a smaller sealed doorway reads inside it.
        static Mesh BuildArchGate(int seed)
        {
            var mb = new MeshBuilder();
            const float springing = 6.20f;
            const float rin = 3.30f;
            const float rout = 4.55f;
            const float pierW = 2.60f;
            const float pierX = 4.60f;
            const float depth = 2.00f;

            // piers, each with a battered face and a jagged shoulder
            for (int s = -1; s <= 1; s += 2)
            {
                float cx = s * pierX;
                TaperBox(mb, 0f, springing, pierW * 1.10f, depth, pierW, depth, new Vector3(cx, 0f, 0f),
                         UV, seed + s, .035f);
                // abacus course at the springing
                mb.Box(new Vector3(cx, springing + .16f, 0f), new Vector3(pierW + .34f, .32f, depth + .26f), UV);
                // ragged shoulder above the abacus, breaking outward
                mb.Box(new Vector3(cx + s * .12f, springing + .78f, 0f),
                       new Vector3(pierW + .12f, 1.02f, depth + .10f), UV);
                mb.Box(new Vector3(cx + s * .34f, springing + 1.62f, 0f),
                       new Vector3(pierW - .34f, .74f, depth), UV);
            }

            // arch
            ArchRing(mb, 0f, springing, rin, rout, depth, 16, seed, 180f, 0f, UV, .035f);

            // attic / tympanum, deliberately broken and stepped
            float archTop = springing + rout;
            mb.Box(new Vector3(0f, archTop + .62f, 0f), new Vector3(pierX * 2f + pierW + .30f, 1.24f, depth), UV);
            mb.Box(new Vector3(-1.90f, archTop + 1.92f, 0f), new Vector3(4.90f, 1.36f, depth * .96f), UV);
            mb.Box(new Vector3(-4.30f, archTop + 2.70f, 0f), new Vector3(1.90f, .90f, depth * .90f), UV);
            mb.Box(new Vector3(2.70f, archTop + 2.42f, 0f), new Vector3(3.70f, .98f, depth * .94f), UV);
            mb.Box(new Vector3(.55f, archTop + 3.05f, 0f), new Vector3(2.20f, .78f, depth * .80f), UV);
            // one surviving pediment horn
            mb.Box(new Vector3(-4.90f, archTop + 3.55f, 0f), new Vector3(1.30f, 1.10f, depth * .70f), UV);
            return mb.Build("x");
        }

        // ---- a smaller ruined archway: two ragged piers and an arch, no attic
        static Mesh BuildArchway(int seed)
        {
            var mb = new MeshBuilder();
            const float springing = 3.90f;
            const float rin = 1.95f;
            const float rout = 2.85f;
            const float pierX = 2.90f;
            const float depth = 1.50f;

            for (int s = -1; s <= 1; s += 2)
            {
                float cx = s * pierX;
                TaperBox(mb, 0f, springing, 1.70f, depth, 1.42f, depth, new Vector3(cx, 0f, 0f),
                         UV, seed + s * 3, .05f);
                mb.Box(new Vector3(cx, springing + .14f, 0f), new Vector3(1.70f, .28f, depth + .18f), UV);
            }
            ArchRing(mb, 0f, springing, rin, rout, depth, 12, seed, 180f, 0f, UV, .05f);
            mb.Box(new Vector3(-.70f, springing + rout + .70f, 0f),
                   new Vector3(pierX * 2f + 1.70f + .20f, .98f, depth * .92f), UV);
            mb.Box(new Vector3(-2.10f, springing + rout + 1.60f, 0f),
                   new Vector3(2.10f, .82f, depth * .80f), UV);
            return mb.Build("x");
        }

        // ---- a detached broken arc: what is left of a collapsed arch
        static Mesh BuildArchFragment(int seed)
        {
            var mb = new MeshBuilder();
            ArchRing(mb, 0f, 0f, 3.10f, 4.10f, 1.30f, 7, seed, 8f, 78f, UV, .07f);
            return mb.Build("x");
        }

        // ---- colonnade: four shafts carrying three arches under a broken entablature
        static Mesh BuildArcade(int seed)
        {
            var mb = new MeshBuilder();
            const float springing = 5.30f;
            const float bay = 3.70f;
            const int bays = 3;
            float[] cx = new float[bays + 1];
            for (int i = 0; i <= bays; i++) cx[i] = (i - bays * .5f) * bay;
            float[] hgt = new float[bays + 1];
            var rng = new Rng(seed);
            for (int i = 0; i <= bays; i++) hgt[i] = springing * rng.Range(.72f, 1.0f);

            for (int i = 0; i <= bays; i++)
            {
                var spine = new List<Vector3>();
                var radii = new List<float>();
                for (int k = 0; k <= 6; k++)
                {
                    float t = (float)k / 6;
                    spine.Add(new Vector3(cx[i], hgt[i] * t, 0f));
                    radii.Add(.46f * (1f + .16f * Mathf.Pow(1f - t, 3f)) * (1f - .04f * t));
                }
                MeshGen.Tube(mb, spine, radii, 10, UV, seed + i, .15f, true, true, 0f, 0f);
                mb.Box(new Vector3(cx[i], hgt[i] + .14f, 0f), new Vector3(1.18f, .28f, 1.18f), UV);
            }
            // arches only over the bays whose flanking shafts both reach full height
            for (int i = 0; i < bays; i++)
            {
                if (hgt[i] < springing * .93f || hgt[i + 1] < springing * .93f) continue;
                ArchRing(mb, (cx[i] + cx[i + 1]) * .5f, springing, bay * .5f - .46f, bay * .5f + .30f,
                         1.20f, 9, seed + i * 11, 180f, 0f, UV, .04f);
            }
            // entablature over the intact bays only, so one end reads as collapsed
            mb.Box(new Vector3(cx[0] * .5f, springing + 2.30f, 0f), new Vector3(bay * 2f + 1.0f, .90f, 1.30f), UV);
            mb.Box(new Vector3(cx[bays] * .5f, springing + 2.05f, 0f), new Vector3(bay + .5f, .62f, 1.20f), UV);
            mb.Box(new Vector3(cx[0], springing + 3.00f, 0f), new Vector3(1.60f, .70f, 1.10f), UV);
            return mb.Build("x");
        }

        // ---- ruined stair flight, broken away on one side
        static Mesh BuildStairs(int seed)
        {
            var mb = new MeshBuilder();
            const int steps = 7;
            const float width = 5.20f;
            const float depth = 4.60f;
            const float rise = 2.80f;
            var rng = new Rng(seed);
            for (int i = 0; i < steps; i++)
            {
                float y = rise * (i + 1) / steps;
                float z0 = -depth * .5f + depth * i / steps;
                float d = depth / steps;
                // the right-hand third of the flight has sheared away on the upper steps
                float w = width * (i >= 4 ? rng.Range(.52f, .74f) : rng.Range(.94f, 1.06f));
                mb.Box(new Vector3(-width * .5f + w * .5f, y - (rise / steps) * .5f, z0 + d * .5f),
                       new Vector3(w, rise / steps, d * .98f), UV);
            }
            // cheek walls
            mb.Box(new Vector3(-width * .5f - .28f, rise * .5f + .2f, 0f), new Vector3(.56f, rise + .4f, depth), UV);
            return mb.Build("x");
        }

        // ---- wide stone terrace platform with a ruined lip
        static Mesh BuildTerrace(int seed)
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, .26f, 0f), new Vector3(8.00f, .52f, 6.00f), UV);
            mb.Box(new Vector3(0f, .60f, 0f), new Vector3(7.30f, .24f, 5.30f), UV);
            var rng = new Rng(seed);
            for (int i = 0; i < 7; i++)
            {
                float a = (float)i / 7f * Mathf.PI * 2f;
                float sx = Mathf.Cos(a) * 3.70f, sz = Mathf.Sin(a) * 2.80f;
                float h = rng.Range(.30f, .86f);
                mb.Box(new Vector3(sx, .72f + h * .5f, sz),
                       new Vector3(rng.Range(.60f, 1.30f), h, rng.Range(.60f, 1.20f)), UV);
            }
            return mb.Build("x");
        }

        // ---- masonry debris clusters
        static Mesh BuildRubble(int seed, float scale, int pieces)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed);
            for (int i = 0; i < pieces; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float r = rng.Range(0f, scale * .5f);
                float s = rng.Range(.22f, .72f) * scale;
                Vector3 c = new Vector3(Mathf.Cos(a) * r, s * rng.Range(.28f, .52f), Mathf.Sin(a) * r);
                Quaternion rot = Quaternion.Euler(rng.Range(-28f, 28f), rng.Range(0f, 360f), rng.Range(-28f, 28f));
                mb.Box(c, new Vector3(s * rng.Range(.7f, 1.5f), s * rng.Range(.38f, .82f), s * rng.Range(.7f, 1.5f)),
                       rot, FINE, .05f);
            }
            // a couple of loose rounded stones to break the box read
            for (int i = 0; i < 2; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float r = rng.Range(scale * .35f, scale * .80f);
                MeshGen.Rock(mb, new Vector3(Mathf.Cos(a) * r, scale * .10f, Mathf.Sin(a) * r),
                             scale * rng.Range(.14f, .24f), 0, FINE, seed + i * 7, .5f,
                             new Vector3(1.2f, .8f, 1.1f));
            }
            return mb.Build("x");
        }

        // ---- broken colossus on a stepped pedestal
        static Mesh BuildColossus(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed);

            // pedestal
            mb.Box(new Vector3(0f, .22f, 0f), new Vector3(3.60f, .44f, 3.60f), UV);
            mb.Box(new Vector3(0f, .72f, 0f), new Vector3(3.10f, .56f, 3.10f), UV);
            mb.Box(new Vector3(0f, 1.16f, 0f), new Vector3(2.80f, .32f, 2.80f), UV);

            // legs (one snapped short)
            for (int s = -1; s <= 1; s += 2)
            {
                float h = s < 0 ? 2.85f : 2.10f;
                var spine = new List<Vector3>();
                var radii = new List<float>();
                for (int i = 0; i <= 4; i++)
                {
                    float t = (float)i / 4;
                    spine.Add(new Vector3(s * .48f + s * t * .10f, 1.32f + h * t, t * .06f));
                    radii.Add(Mathf.Lerp(.46f, .34f, t));
                }
                MeshGen.Tube(mb, spine, radii, 9, FINE, seed + s * 5, .20f, true, s > 0, 0f, .10f);
            }

            // hips / torso, leaning and broken at the shoulders
            mb.Box(new Vector3(0f, 4.35f, 0f), new Vector3(1.70f, 1.10f, 1.20f),
                   Quaternion.Euler(0f, 0f, 2.5f), FINE, .06f);
            TaperBox(mb, 4.85f, 6.55f, 1.55f, 1.05f, 2.30f, 1.35f, new Vector3(0f, 0f, 0f), FINE, seed + 3, .04f);
            mb.Box(new Vector3(0f, 6.62f, 0f), new Vector3(2.55f, .46f, 1.42f), UV);

            // surviving arm, hanging forward
            {
                var spine = new List<Vector3>();
                var radii = new List<float>();
                for (int i = 0; i <= 4; i++)
                {
                    float t = (float)i / 4;
                    spine.Add(new Vector3(-1.24f - t * .18f, 6.48f - t * 2.55f, t * .48f));
                    radii.Add(Mathf.Lerp(.30f, .21f, t));
                }
                MeshGen.Tube(mb, spine, radii, 8, FINE, seed + 11, .22f, true, false, .12f, .06f);
            }

            // shattered head: an off-axis lump, no face
            MeshGen.Rock(mb, new Vector3(.16f, 7.30f, .04f), .44f, 0, FINE, seed + 17, .55f,
                         new Vector3(1.0f, .82f, 1.0f));

            // fallen fragments at the feet
            for (int i = 0; i < 4; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float r = rng.Range(1.7f, 2.9f);
                mb.Box(new Vector3(Mathf.Cos(a) * r, rng.Range(.14f, .40f), Mathf.Sin(a) * r),
                       new Vector3(rng.Range(.35f, .95f), rng.Range(.22f, .62f), rng.Range(.35f, .90f)),
                       Quaternion.Euler(rng.Range(-20f, 20f), rng.Range(0f, 360f), rng.Range(-20f, 20f)), FINE, .05f);
            }
            return mb.Build("x");
        }

        // ---- shattered watchtower: a battered shaft with a shattered crown and corner ribs
        static Mesh BuildTower(int seed)
        {
            var mb = new MeshBuilder();
            const float baseY = 0f;
            const float topY = 15.60f;
            const float s0 = 4.60f;
            const float s1 = 3.50f;

            TaperBox(mb, baseY, 4.60f, s0, s0, s0 * .93f, s0 * .93f, Vector3.zero, UV, seed, .03f);
            TaperBox(mb, 4.60f, 9.40f, s0 * .93f, s0 * .93f, s0 * .84f, s0 * .84f, Vector3.zero, UV, seed + 1, .03f);
            TaperBox(mb, 9.40f, 13.00f, s0 * .84f, s0 * .84f, s0 * .76f, s0 * .76f, Vector3.zero, UV, seed + 2, .03f);
            TaperBox(mb, 13.00f, topY, s0 * .76f, s0 * .76f, s1, s1, Vector3.zero, UV, seed + 3, .04f);

            // string courses
            mb.Box(new Vector3(0f, 4.60f, 0f), new Vector3(s0 * .96f, .34f, s0 * .96f), UV);
            mb.Box(new Vector3(0f, 9.40f, 0f), new Vector3(s0 * .87f, .32f, s0 * .87f), UV);
            mb.Box(new Vector3(0f, 13.00f, 0f), new Vector3(s0 * .79f, .30f, s0 * .79f), UV);

            // corner buttress ribs, broken at different heights
            var rng = new Rng(seed);
            for (int i = 0; i < 4; i++)
            {
                float sx = (i == 0 || i == 3) ? -1f : 1f;
                float sz = (i < 2) ? -1f : 1f;
                float h = rng.Range(5.0f, 12.5f);
                float rad = s0 * .5f * .94f;
                mb.Box(new Vector3(sx * rad, h * .5f, sz * rad), new Vector3(.78f, h, .78f),
                       Quaternion.Euler(0f, 0f, 0f), UV, .04f);
            }

            // shattered crown: irregular blocks standing above the top course
            for (int i = 0; i < 9; i++)
            {
                float a = (float)i / 9f * Mathf.PI * 2f;
                float r = s1 * rng.Range(.24f, .46f);
                float h = rng.Range(.55f, 2.35f);
                mb.Box(new Vector3(Mathf.Cos(a) * r, topY + h * .5f, Mathf.Sin(a) * r),
                       new Vector3(rng.Range(.65f, 1.35f), h, rng.Range(.65f, 1.30f)),
                       Quaternion.Euler(rng.Range(-9f, 9f), rng.Range(0f, 90f), rng.Range(-9f, 9f)), UV, .05f);
            }

            // one deep arrow-slit recess on the -Z face
            mb.Box(new Vector3(0f, 7.40f, -s0 * .46f), new Vector3(.46f, 2.60f, .30f), UV);
            return mb.Build("x");
        }

        static Mesh BuildLintel(int seed)
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, .34f, 0f), new Vector3(6.50f, .68f, 1.10f), UV);
            mb.Box(new Vector3(0f, .82f, 0f), new Vector3(6.10f, .30f, 1.30f), UV);
            // broken end
            var rng = new Rng(seed);
            for (int i = 0; i < 3; i++)
            {
                mb.Box(new Vector3(3.10f + i * .28f, rng.Range(.30f, .78f), rng.Range(-.24f, .24f)),
                       new Vector3(rng.Range(.32f, .52f), rng.Range(.26f, .62f), rng.Range(.30f, .62f)),
                       Quaternion.Euler(rng.Range(-25f, 25f), rng.Range(0f, 360f), rng.Range(-25f, 25f)), FINE, .05f);
            }
            return mb.Build("x");
        }

        static Mesh BuildButtress(int seed)
        {
            var mb = new MeshBuilder();
            // a sloping wall-support: wide at the foot, thin at the top
            Vector3[] c = new Vector3[8];
            c[0] = new Vector3(-1.90f, 0f, -.62f); c[1] = new Vector3(1.90f, 0f, -.62f);
            c[2] = new Vector3(1.90f, 0f, .62f); c[3] = new Vector3(-1.90f, 0f, .62f);
            c[4] = new Vector3(-.95f, 6.00f, -.42f); c[5] = new Vector3(.95f, 6.00f, -.42f);
            c[6] = new Vector3(.95f, 6.00f, .42f); c[7] = new Vector3(-.95f, 6.00f, .42f);
            Hex(mb, c, UV);
            // a surviving course near the top
            mb.Box(new Vector3(0f, 5.20f, 0f), new Vector3(2.30f, .40f, 1.00f), UV);
            mb.Box(new Vector3(.35f, 6.30f, 0f), new Vector3(1.50f, .55f, .80f), UV);
            return mb.Build("x");
        }

        // ---- corruption pieces
        static Mesh BuildCrystalSpire(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed);
            for (int i = 0; i < 6; i++)
            {
                float a = (float)i / 6f * Mathf.PI * 2f + rng.Range(-.4f, .4f);
                float lean = rng.Range(.10f, .40f);
                float h = rng.Range(.55f, 1.90f);
                float r = rng.Range(.055f, .130f);
                var spine = new List<Vector3>();
                var radii = new List<float>();
                for (int k = 0; k <= 3; k++)
                {
                    float t = (float)k / 3;
                    spine.Add(new Vector3(Mathf.Cos(a) * lean * h * t, h * t, Mathf.Sin(a) * lean * h * t));
                    radii.Add(Mathf.Lerp(r, .006f, Mathf.Pow(t, .7f)));
                }
                MeshGen.Tube(mb, spine, radii, 6, FINE, seed + i, .18f, true, false, 0f, 0f);
            }
            return mb.Build("x");
        }

        static Mesh BuildTendril(int seed)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed);
            var spine = new List<Vector3>();
            var radii = new List<float>();
            const int segs = 9;
            float len = 3.60f;
            for (int i = 0; i <= segs; i++)
            {
                float t = (float)i / segs;
                float curl = Mathf.Sin(t * Mathf.PI * 1.4f) * .95f;
                spine.Add(new Vector3(curl * rng.Range(.85f, 1.15f), len * t * .82f, Mathf.Sin(t * 5.1f) * .42f));
                radii.Add(Mathf.Lerp(.155f, .028f, Mathf.Pow(t, .8f)));
            }
            MeshGen.Tube(mb, spine, radii, 7, FINE, seed, .34f, true, false, 0f, 0f);
            return mb.Build("x");
        }

        static Mesh BuildRuneFrieze(int seed)
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0f, .70f, 0f), new Vector3(2.60f, 1.40f, .22f), FINE);
            // recessed field
            mb.Box(new Vector3(0f, .70f, -.10f), new Vector3(2.16f, 1.00f, .10f), FINE);
            return mb.Build("x");
        }

        // ---- a flat emissive plane filling a doorway opening (NOT a portal: no trigger, no script)
        static Mesh BuildGateSeal(int seed)
        {
            var mb = new MeshBuilder();
            MeshGen.Slab(mb, new Vector3(0f, 1.70f, 0f), new Vector3(3.30f, 3.30f, .20f), FINE, seed, .06f);
            return mb.Build("x");
        }

        // ---- thin irregular paving patch, laid just above the arena floor
        static Mesh BuildPavingPatch(int seed, float sx, float sz)
        {
            var mb = new MeshBuilder();
            var rng = new Rng(seed);
            int pieces = 3;
            for (int i = 0; i < pieces; i++)
            {
                Vector3 c = new Vector3(rng.Range(-sx, sx) * .22f, .015f, rng.Range(-sz, sz) * .22f);
                Vector3 size = new Vector3(sx * rng.Range(.42f, .78f), .05f, sz * rng.Range(.42f, .78f));
                MeshGen.Slab(mb, c, size, FINE, seed + i * 13, .10f);
            }
            return mb.Build("x");
        }

        // ---- the world beyond the boundary walls: a large, gently undulating stone plain
        //
        // POLAR grid, not a square one. A square grid's cell corners land at irregular radii, so a
        // height ramp driven by radius would tilt the cells that overlap the 40x40 arena and lift the
        // plain up through the arena floor. Ring vertices sit at exact, increasing radii, and every
        // ring inside 42 m is pinned flat, so the plain is guaranteed to stay under the arena and
        // only start rolling well beyond the boundary walls.
        static readonly float[] GroundRings = { 2f, 9f, 18f, 27f, 36f, 42f, 50f, 62f, 78f, 98f, 120f, 140f };

        static Mesh BuildGroundPlane(int seed)
        {
            var mb = new MeshBuilder();
            const int segs = 48;
            int rings = GroundRings.Length;
            var g = new Vector3[rings, segs];
            for (int i = 0; i < rings; i++)
            {
                float r = GroundRings[i];
                float ramp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(42f, 78f, r));
                for (int s = 0; s < segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                    float h = (Nz(seed, x * .015f, z * .015f) - .45f) * 13f
                            + (Nz(seed + 5, x * .048f, z * .048f) - .45f) * 4.2f;
                    g[i, s] = new Vector3(x, -.05f + ramp * h, z);
                }
            }
            for (int i = 0; i < rings - 1; i++)
                for (int s = 0; s < segs; s++)
                {
                    int s1 = (s + 1) % segs;
                    mb.Quad(g[i, s], g[i, s1], g[i + 1, s1], g[i + 1, s], Vector3.up, UV * .5f);
                }
            return mb.Build("x");
        }

        // ------------------------------------------------------------------ entry point

        public static string BuildAll(bool force)
        {
            log.Length = 0; written = kept = 0;

            SaveInPlace("L02A_ColumnShaft_Tall", BuildColumnShaft(5301, 7.60f, .52f, .44f), force);
            SaveInPlace("L02A_ColumnShaft_Mid",  BuildColumnShaft(5302, 5.20f, .50f, .44f), force);
            SaveInPlace("L02A_ColumnBroken",     BuildColumnBroken(5303, 3.40f, .52f, .48f), force);
            SaveInPlace("L02A_ColumnDrums",      BuildColumnDrums(5304), force);
            SaveInPlace("L02A_Capital",          BuildCapital(5305), force);
            SaveInPlace("L02A_Plinth",           BuildPlinth(5306), force);
            SaveInPlace("L02A_ArchGate",         BuildArchGate(5307), force);
            SaveInPlace("L02A_Archway",          BuildArchway(5308), force);
            SaveInPlace("L02A_ArchFragment",     BuildArchFragment(5309), force);
            SaveInPlace("L02A_RuinWall_A",       BuildRuinWall(5310,  9.00f, 5.50f, 1.10f, 26, .62f), force);
            SaveInPlace("L02A_RuinWall_B",       BuildRuinWall(5311,  7.00f, 4.00f, 1.00f, 22, .70f), force);
            SaveInPlace("L02A_RuinWall_C",       BuildRuinWall(5312, 11.00f, 6.80f, 1.30f, 30, .55f), force);
            SaveInPlace("L02A_Arcade",           BuildArcade(5313), force);
            SaveInPlace("L02A_StairFlight",      BuildStairs(5314), force);
            SaveInPlace("L02A_Terrace",          BuildTerrace(5315), force);
            SaveInPlace("L02A_Rubble_A",         BuildRubble(5316, 2.40f, 5), force);
            SaveInPlace("L02A_Rubble_B",         BuildRubble(5317, 1.55f, 4), force);
            SaveInPlace("L02A_Rubble_C",         BuildRubble(5318, 3.40f, 7), force);
            SaveInPlace("L02A_StatueColossus",   BuildColossus(5319), force);
            SaveInPlace("L02A_TowerBroken",      BuildTower(5320), force);
            SaveInPlace("L02A_Lintel",           BuildLintel(5321), force);
            SaveInPlace("L02A_Buttress",         BuildButtress(5322), force);
            SaveInPlace("L02A_CrystalSpire",     BuildCrystalSpire(5323), force);
            SaveInPlace("L02A_Tendril",          BuildTendril(5324), force);
            SaveInPlace("L02A_RuneFrieze",       BuildRuneFrieze(5325), force);
            SaveInPlace("L02A_GateSeal",         BuildGateSeal(5326), force);
            SaveInPlace("L02A_PavingPatch_A",    BuildPavingPatch(5327, 6.00f, 4.00f), force);
            SaveInPlace("L02A_PavingPatch_B",    BuildPavingPatch(5328, 3.60f, 3.20f), force);
            SaveInPlace("L02A_GroundPlane",      BuildGroundPlane(5329), force);

            log.AppendLine("written = " + written + "   kept = " + kept);
            if (AssetDatabase.IsValidFolder(Dir))
            {
                foreach (string g in AssetDatabase.FindAssets("t:Mesh", new[] { Dir }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(g);
                    Mesh m = AssetDatabase.LoadAssetAtPath<Mesh>(p);
                    if (m == null) { log.AppendLine("  MISSING " + p); continue; }
                    log.AppendLine("  " + Path.GetFileNameWithoutExtension(p) + "  v=" + m.vertexCount
                                   + " t=" + (m.triangles.Length / 3)
                                   + " b=" + m.bounds.size.ToString("F2"));
                }
            }
            string s = log.ToString();
            Debug.Log("[L02A_Gen]\n" + s);
            File.WriteAllText(Path.GetFullPath(Path.Combine(Application.dataPath, "..",
                ".Aura", "Automation", "Level02ArtGen.txt")), s);
            return s;
        }
    }
}
