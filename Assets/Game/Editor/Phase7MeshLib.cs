using System.Collections.Generic;
using UnityEngine;

namespace JuegoTI.EditorTools
{
    // Phase 7 procedural geometry library.
    //
    // Deliberately faceted: every face is emitted with its own vertices so RecalculateNormals produces
    // flat shading. That matches the requested stylized (not photorealistic) direction, and it removes
    // every smooth-shading winding hazard because each face's outward direction is verified explicitly.
    internal sealed class MeshBuilder
    {
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> tris = new List<int>();
        public int FaceCount { get { return tris.Count / 3; } }

        public int Add(Vector3 p, float uvScale)
        {
            verts.Add(p);
            uvs.Add(new Vector2(p.x * uvScale + p.z * uvScale * .37f, p.y * uvScale + p.z * uvScale * .61f));
            return verts.Count - 1;
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, float uvScale)
        {
            int i0 = Add(a, uvScale), i1 = Add(b, uvScale), i2 = Add(c, uvScale);
            tris.Add(i0); tris.Add(i1); tris.Add(i2);
        }

        // Emits a quad whose geometric normal is forced to agree with 'outward'.
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, float uvScale)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, outward) < 0f) { Tri(a, d, c, uvScale); Tri(a, c, b, uvScale); }
            else { Tri(a, b, c, uvScale); Tri(a, c, d, uvScale); }
        }

        // Emits a single triangle whose geometric normal is forced to agree with 'outward'. Needed
        // wherever a quad degenerates into a triangle (fan caps), because building those through
        // Quad() would emit a zero-area second triangle.
        public void OrientedTri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, float uvScale)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, outward) < 0f) Tri(a, c, b, uvScale);
            else Tri(a, b, c, uvScale);
        }

        // ---- explicit-UV variants, added for the Stage B primitive-space replacement meshes ----
        // The position-projected UV above is ONE planar projection, so on an anisotropically scaled
        // renderer it can only ever get a single axis' density right (a 41 x 1.6 x 1 boundary wall
        // would need 20.5 tiles horizontally but only 0.8 vertically). These take the UV directly, so
        // a box can be unwrapped per face with an independent scale on each world axis.

        public int Add(Vector3 p, Vector2 uv)
        {
            verts.Add(p);
            uvs.Add(uv);
            return verts.Count - 1;
        }

        public void TriUv(Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            int i0 = Add(a, ua), i1 = Add(b, ub), i2 = Add(c, uc);
            tris.Add(i0); tris.Add(i1); tris.Add(i2);
        }

        public void QuadUv(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward,
                           Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, outward) < 0f) { TriUv(a, d, c, ua, ud, uc); TriUv(a, c, b, ua, uc, ub); }
            else { TriUv(a, b, c, ua, ub, uc); TriUv(a, c, d, ua, uc, ud); }
        }

        // Sharp (unbevelled) box with a true per-face unwrap: each face is mapped onto the two world
        // axes it spans, scaled by uvPerUnit for that axis. Because it passes through QuadUv the
        // winding is force-corrected per face, so this cannot produce an inverted or degenerate face.
        //
        // 'size' is in the LOCAL primitive space the renderer already uses. uvPerUnit must therefore
        // fold in the renderer's scale:  uvPerUnit[a] = localScale[a] / metresPerTile.
        public void SwapBox(Vector3 size, Vector3 uvPerUnit)
        {
            Vector3 h = size * .5f;
            var c = Corners(h);

            Face(c[0], c[3], c[2], c[1], Vector3.back, uvPerUnit, 0, 1);       // -Z: u=x v=y
            Face(c[4], c[5], c[6], c[7], Vector3.forward, uvPerUnit, 0, 1);    // +Z: u=x v=y
            Face(c[0], c[1], c[5], c[4], Vector3.down, uvPerUnit, 0, 2);       // -Y: u=x v=z
            Face(c[3], c[7], c[6], c[2], Vector3.up, uvPerUnit, 0, 2);         // +Y: u=x v=z
            Face(c[0], c[4], c[7], c[3], Vector3.left, uvPerUnit, 2, 1);       // -X: u=z v=y
            Face(c[1], c[2], c[6], c[5], Vector3.right, uvPerUnit, 2, 1);      // +X: u=z v=y
        }

        void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Vector3 uvPerUnit, int axU, int axV)
        {
            QuadUv(a, b, c, d, outward,
                   FaceUv(a, uvPerUnit, axU, axV), FaceUv(b, uvPerUnit, axU, axV),
                   FaceUv(c, uvPerUnit, axU, axV), FaceUv(d, uvPerUnit, axU, axV));
        }

        static Vector2 FaceUv(Vector3 p, Vector3 uvPerUnit, int axU, int axV)
        {
            return new Vector2(p[axU] * uvPerUnit[axU], p[axV] * uvPerUnit[axV]);
        }

        public void Box(Vector3 centre, Vector3 size, float uvScale)
        {
            Box(centre, size, Quaternion.identity, uvScale);
        }

        // Bevelled box: a slightly shrunken core plus a ring of chamfer faces, which reads as carved
        // stone far better than a raw cube for a handful of extra triangles.
        public void Box(Vector3 centre, Vector3 size, Quaternion rotation, float uvScale, float bevel = .06f)
        {
            Vector3 h = size * .5f;
            float b = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * .45f);
            var core = new Vector3(h.x - b, h.y - b, h.z - b);
            Vector3[] s = Corners(core);
            Vector3[] o = Corners(h);
            for (int i = 0; i < s.Length; i++) { s[i] = rotation * s[i] + centre; o[i] = rotation * o[i] + centre; }
            // index order per Corners(): 0(-,-,-) 1(+,-,-) 2(+,+,-) 3(-,+,-) 4(-,-,+) 5(+,-,+) 6(+,+,+) 7(-,+,+)
            OutQuad(s, o, rotation, centre, 0, 3, 2, 1, Vector3.back, uvScale);
            OutQuad(s, o, rotation, centre, 4, 5, 6, 7, Vector3.forward, uvScale);
            OutQuad(s, o, rotation, centre, 0, 1, 5, 4, Vector3.down, uvScale);
            OutQuad(s, o, rotation, centre, 3, 7, 6, 2, Vector3.up, uvScale);
            OutQuad(s, o, rotation, centre, 0, 4, 7, 3, Vector3.left, uvScale);
            OutQuad(s, o, rotation, centre, 1, 2, 6, 5, Vector3.right, uvScale);
        }

        void OutQuad(Vector3[] core, Vector3[] outer, Quaternion rotation, Vector3 centre, int a, int b, int c, int d, Vector3 dir, float uvScale)
        {
            Vector3 outward = rotation * dir;
            Quad(core[a], core[b], core[c], core[d], outward, uvScale);
            // Each chamfer ring is oriented from its own centroid, which is reliable even when the
            // face reference is nearly perpendicular to the chamfer's true normal.
            Chamfer(core[a], outer[a], outer[b], core[b], centre, uvScale);
            Chamfer(core[b], outer[b], outer[c], core[c], centre, uvScale);
            Chamfer(core[c], outer[c], outer[d], core[d], centre, uvScale);
            Chamfer(core[d], outer[d], outer[a], core[a], centre, uvScale);
        }

        void Chamfer(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 centre, float uvScale)
        {
            Quad(p0, p1, p2, p3, (p0 + p1 + p2 + p3) * .25f - centre, uvScale);
        }

        static Vector3[] Corners(Vector3 h)
        {
            return new[]
            {
                new Vector3(-h.x,-h.y,-h.z), new Vector3(h.x,-h.y,-h.z), new Vector3(h.x,h.y,-h.z), new Vector3(-h.x,h.y,-h.z),
                new Vector3(-h.x,-h.y,h.z), new Vector3(h.x,-h.y,h.z), new Vector3(h.x,h.y,h.z), new Vector3(-h.x,h.y,h.z)
            };
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    internal static class MeshGen
    {
        static float Noise(int seed, float x, float y)
        {
            return Mathf.PerlinNoise(seed * 13.17f + x, seed * 7.31f + y);
        }

        // A tube along an arbitrary spine. 'radial' perturbs each ring's radius per side so the result
        // reads as grown wood, and 'crown' cuts a jagged open end instead of a flat cap (broken stone).
        public static void Tube(MeshBuilder mb, IList<Vector3> spine, IList<float> radii, int sides,
            float uvScale, int seed, float lumpiness, bool capStart, bool capEnd, float crown, float crownSides)
        {
            int rings = spine.Count;
            if (rings < 2) return;

            var tangents = new Vector3[rings];
            for (int i = 0; i < rings; i++)
            {
                Vector3 a = spine[Mathf.Max(0, i - 1)];
                Vector3 b = spine[Mathf.Min(rings - 1, i + 1)];
                Vector3 t = b - a;
                tangents[i] = t.sqrMagnitude < 1e-8f ? Vector3.up : t.normalized;
            }

            var pts = new Vector3[rings][];
            var refUp = Mathf.Abs(Vector3.Dot(tangents[0], Vector3.up)) > .95f ? Vector3.forward : Vector3.up;

            for (int i = 0; i < rings; i++)
            {
                refUp = Vector3.ProjectOnPlane(refUp, tangents[i]);
                if (refUp.sqrMagnitude < 1e-6f) refUp = Vector3.ProjectOnPlane(Vector3.forward, tangents[i]);
                refUp = refUp.normalized;
                Vector3 side = Vector3.Cross(tangents[i], refUp).normalized;

                pts[i] = new Vector3[sides];
                for (int s = 0; s < sides; s++)
                {
                    float ang = (float)s / sides * Mathf.PI * 2f;
                    float lump = 1f + lumpiness * (Noise(seed + i, Mathf.Cos(ang) * 1.9f, Mathf.Sin(ang) * 1.9f) - .5f);
                    Vector3 dir = Mathf.Cos(ang) * refUp + Mathf.Sin(ang) * side;
                    pts[i][s] = spine[i] + dir * (radii[i] * lump);
                }
            }

            for (int i = 0; i < rings - 1; i++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int s1 = (s + 1) % sides;
                    Vector3 a = pts[i][s], b = pts[i][s1], c = pts[i + 1][s1], d = pts[i + 1][s];
                    Vector3 outward = (a + b + c + d) * .25f - (spine[i] + spine[i + 1]) * .5f;
                    mb.Quad(a, b, c, d, outward, uvScale);
                }
            }

            if (capStart)
            {
                Vector3 c = spine[0];
                for (int s = 0; s < sides; s++)
                    mb.Tri(c, pts[0][(s + 1) % sides], pts[0][s], uvScale);
            }

            int last = rings - 1;
            if (crown > 0f)
            {
                // Jagged open crown: a raised jittered point per side, then a fan closing the crown.
                var crownPts = new Vector3[sides];
                Vector3 axis = tangents[last];
                Vector3 centre = spine[last] + axis * crown * .55f;
                for (int s = 0; s < sides; s++)
                {
                    float ang = (float)s / sides * Mathf.PI * 2f;
                    Vector3 dir = (pts[last][s] - spine[last]).normalized;
                    float lift = crown * (.25f + 1.35f * Noise(seed + 91, Mathf.Cos(ang) * 3.3f, Mathf.Sin(ang) * 3.3f));
                    crownPts[s] = pts[last][s] + axis * lift + dir * (crownSides * (Noise(seed + 41, s * 2.1f, 0f) - .5f));
                }
                for (int s = 0; s < sides; s++)
                {
                    int s1 = (s + 1) % sides;
                    Vector3 outward = (pts[last][s] + pts[last][s1] + crownPts[s1] + crownPts[s]) * .25f - spine[last];
                    mb.Quad(pts[last][s], pts[last][s1], crownPts[s1], crownPts[s], outward, uvScale);
                    mb.Tri(centre, crownPts[s], crownPts[s1], uvScale);
                }
            }
            else if (capEnd)
            {
                Vector3 c = spine[last];
                for (int s = 0; s < sides; s++)
                    mb.Tri(c, pts[last][s], pts[last][(s + 1) % sides], uvScale);
            }
        }

        // Lumpy dome/blob used for canopies, torsos and rock masses.
        //
        // Both pole rings collapse to one exact point and are shaded as true triangle fans. Letting
        // the per-side lumpiness displace a pole ring leaves sliver triangles strung along the axis
        // whose normals are ill-conditioned: for a near-flat blob the cross product comes out nearly
        // perpendicular to the outward direction, so the orientation test resolves to numerical noise
        // and the surface can wind inside-out (this is what inverted P7_GroundPatch).
        public static void Blob(MeshBuilder mb, Vector3 centre, float radius, float squash, int rings, int sides,
            float uvScale, int seed, float lumpiness, float flattenBottom, float widenX = 1f, float widenZ = 1f)
        {
            var grid = new Vector3[rings + 1][];
            var isPole = new bool[rings + 1];
            for (int r = 0; r <= rings; r++)
            {
                float phi = Mathf.PI * (float)r / rings;
                float y = Mathf.Cos(phi);
                float rad = Mathf.Sin(phi);
                isPole[r] = rad < 1e-3f;
                grid[r] = new Vector3[sides];
                if (isPole[r])
                {
                    float py = y * radius * squash;
                    if (flattenBottom > 0f && py < -radius * squash * (1f - flattenBottom)) py = -radius * squash * (1f - flattenBottom);
                    Vector3 p = centre + new Vector3(0f, py, 0f);
                    for (int s = 0; s < sides; s++) grid[r][s] = p;
                    continue;
                }
                for (int s = 0; s < sides; s++)
                {
                    float ang = (float)s / sides * Mathf.PI * 2f;
                    float lump = 1f + lumpiness * (Noise(seed + r * 3, Mathf.Cos(ang) * 2.3f, Mathf.Sin(ang) * 2.3f) - .5f);
                    float rr = radius * rad * lump;
                    float yy = y * radius * squash * lump;
                    if (flattenBottom > 0f && yy < -radius * squash * (1f - flattenBottom)) yy = -radius * squash * (1f - flattenBottom);
                    grid[r][s] = centre + new Vector3(Mathf.Cos(ang) * rr * widenX, yy, Mathf.Sin(ang) * rr * widenZ);
                }
            }

            for (int r = 0; r < rings; r++)
                for (int s = 0; s < sides; s++)
                {
                    int s1 = (s + 1) % sides;
                    Vector3 a = grid[r][s], b = grid[r][s1], c = grid[r + 1][s1], d = grid[r + 1][s];
                    if (isPole[r] && isPole[r + 1]) continue;
                    // A pole cap's outward direction is the axis from the centre toward that pole.
                    if (isPole[r]) { mb.OrientedTri(a, c, d, a - centre, uvScale); continue; }
                    if (isPole[r + 1]) { mb.OrientedTri(a, b, c, c - centre, uvScale); continue; }
                    Vector3 outward = (a + b + c + d) * .25f - centre;
                    if (outward.sqrMagnitude < 1e-6f) outward = Vector3.up;
                    mb.Quad(a, b, c, d, outward, uvScale);
                }
            // The collapsed pole ring already closes each end, so no separate cap fan is needed.
        }

        // Irregular convex rock from a subdivided icosahedron with radial jitter.
        public static void Rock(MeshBuilder mb, Vector3 centre, float radius, int subdiv, float uvScale, int seed, float jitter, Vector3 stretch)
        {
            float t = (1f + Mathf.Sqrt(5f)) * .5f;
            var v = new List<Vector3>
            {
                new Vector3(-1,t,0), new Vector3(1,t,0), new Vector3(-1,-t,0), new Vector3(1,-t,0),
                new Vector3(0,-1,t), new Vector3(0,1,t), new Vector3(0,-1,-t), new Vector3(0,1,-t),
                new Vector3(t,0,-1), new Vector3(t,0,1), new Vector3(-t,0,-1), new Vector3(-t,0,1)
            };
            for (int i = 0; i < v.Count; i++) v[i] = v[i].normalized;
            var f = new List<int>
            {
                0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
            };

            for (int pass = 0; pass < subdiv; pass++)
            {
                var nf = new List<int>();
                var cache = new Dictionary<long, int>();
                for (int i = 0; i < f.Count; i += 3)
                {
                    int a = f[i], b = f[i + 1], c = f[i + 2];
                    int ab = Mid(v, cache, a, b), bc = Mid(v, cache, b, c), ca = Mid(v, cache, c, a);
                    nf.Add(a); nf.Add(ab); nf.Add(ca);
                    nf.Add(b); nf.Add(bc); nf.Add(ab);
                    nf.Add(c); nf.Add(ca); nf.Add(bc);
                    nf.Add(ab); nf.Add(bc); nf.Add(ca);
                }
                f = nf;
            }

            for (int i = 0; i < v.Count; i++)
            {
                float j = 1f + jitter * (Noise(seed, v[i].x * 1.7f, v[i].y * 1.7f + v[i].z) - .5f);
                v[i] = Vector3.Scale(v[i] * j, stretch) * radius;
            }

            for (int i = 0; i < f.Count; i += 3)
            {
                Vector3 a = centre + v[f[i]], b = centre + v[f[i + 1]], c = centre + v[f[i + 2]];
                Vector3 outward = (a + b + c) / 3f - centre;
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(n, outward) < 0f)
                {
                    Vector3 tmp = a; a = b; b = tmp;
                }
                mb.Tri(a, b, c, uvScale);
            }
        }

        static int Mid(List<Vector3> v, Dictionary<long, int> cache, int a, int b)
        {
            long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            int idx;
            if (cache.TryGetValue(key, out idx)) return idx;
            v.Add(((v[a] + v[b]) * .5f).normalized);
            idx = v.Count - 1;
            cache[key] = idx;
            return idx;
        }

        // Irregular slab: a bevelled box with jittered corners.
        public static void Slab(MeshBuilder mb, Vector3 centre, Vector3 size, float uvScale, int seed, float jitter)
        {
            Vector3 h = size * .5f;
            var c = new Vector3[8];
            Vector3[] signs =
            {
                new Vector3(-1,-1,-1), new Vector3(1,-1,-1), new Vector3(1,1,-1), new Vector3(-1,1,-1),
                new Vector3(-1,-1,1), new Vector3(1,-1,1), new Vector3(1,1,1), new Vector3(-1,1,1)
            };
            for (int i = 0; i < 8; i++)
                c[i] = centre + Vector3.Scale(signs[i], h) * (1f - jitter * Noise(seed + i, signs[i].x, signs[i].z));
            mb.Quad(c[0], c[3], c[2], c[1], Vector3.back, uvScale);
            mb.Quad(c[4], c[5], c[6], c[7], Vector3.forward, uvScale);
            mb.Quad(c[0], c[1], c[5], c[4], Vector3.down, uvScale);
            mb.Quad(c[3], c[7], c[6], c[2], Vector3.up, uvScale);
            mb.Quad(c[0], c[4], c[7], c[3], Vector3.left, uvScale);
            mb.Quad(c[1], c[2], c[6], c[5], Vector3.right, uvScale);
        }

        // Arch / ring: a tube swept along a circular arc in the XY plane.
        public static void Arc(MeshBuilder mb, Vector3 centre, float radius, float startDeg, float endDeg, int steps,
            float tubeRadius, int sides, float uvScale, int seed, float lumpiness, bool brokenEnds)
        {
            var spine = new List<Vector3>();
            var radii = new List<float>();
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.Lerp(startDeg, endDeg, (float)i / steps) * Mathf.Deg2Rad;
                spine.Add(centre + new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
                float taper = 1f - .28f * Mathf.Abs((float)i / steps - .5f) * 2f;
                radii.Add(tubeRadius * taper);
            }
            if (brokenEnds)
            {
                Tube(mb, spine, radii, sides, uvScale, seed, lumpiness, false, false, tubeRadius * 1.1f, tubeRadius * .5f);
            }
            else
            {
                Tube(mb, spine, radii, sides, uvScale, seed, lumpiness, true, true, 0f, 0f);
            }
        }

        // Perpendicular helper for building a spine with a controlled bend.
        public static List<Vector3> Spine(Vector3 origin, Vector3 axis, float length, int segments, Vector3 bend, int seed, float wobble)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                Vector3 p = origin + axis.normalized * (length * t) + bend * (t * t);
                p.x += (Noise(seed, t * 3.1f, 0f) - .5f) * wobble;
                p.z += (Noise(seed + 17, t * 3.1f, 7f) - .5f) * wobble;
                pts.Add(p);
            }
            return pts;
        }

        public static List<float> Radii(float from, float to, int segments, float ease)
        {
            var r = new List<float>();
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                r.Add(Mathf.Lerp(from, to, Mathf.Pow(t, ease)));
            }
            return r;
        }
    }
}
