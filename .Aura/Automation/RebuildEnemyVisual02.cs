using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class RebuildEnemyVisual02
{
    const string MeshDir = "Assets/Game/Models/EnemyLevel01/";
    const string MatDir = "Assets/Game/Materials/EnemyLevel01/";
    const string Out = ".Aura/Automation/RebuildEnemyVisual02.txt";

    static string F(float v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }
    static Vector3 P(float x, float y, float z) { return new Vector3(x, y, z); }
    static Vector2 SZ(float w, float d) { return new Vector2(w, d); }

    class MeshData
    {
        public List<Vector3> v = new List<Vector3>();
        public List<Vector3> n = new List<Vector3>();
        public List<Vector2> uv = new List<Vector2>();
        public List<int> t = new List<int>();
        uint seed;

        public MeshData(uint s) { seed = (s == 0u) ? 1u : s; }

        float Rand() { seed = seed * 1664525u + 1013904223u; return ((seed >> 8) & 0xFFFF) / 65535f; }
        float RandS() { return Rand() * 2f - 1f; }

        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
        {
            Vector3 nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-12f) return;
            Vector3 cen = (a + b + c) / 3f;
            if (Vector3.Dot(nn, cen - inside) < 0f)
            {
                Vector3 tmp = b; b = c; c = tmp; nn = -nn;
            }
            nn.Normalize();
            int i0 = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nn); n.Add(nn); n.Add(nn);
            uv.Add(Vector2.zero); uv.Add(Vector2.zero); uv.Add(Vector2.zero);
            t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2);
        }

        public void Frustum(Vector3 a, Vector3 b, Vector2 sa, Vector2 sb, Vector3 refUp, float jitter)
        {
            Vector3 d = b - a;
            if (d.sqrMagnitude < 1e-10f) return;
            d.Normalize();
            Vector3 up0 = refUp;
            if (up0.sqrMagnitude < 1e-6f || Mathf.Abs(Vector3.Dot(up0, d)) > 0.9f)
                up0 = (Mathf.Abs(Vector3.Dot(Vector3.forward, d)) > 0.9f) ? Vector3.up : Vector3.forward;
            Vector3 right = Vector3.Cross(d, up0).normalized;
            Vector3 up = Vector3.Cross(right, d).normalized;

            Vector3[] A = new Vector3[4];
            Vector3[] B = new Vector3[4];
            A[0] = a - right * (sa.x * 0.5f) - up * (sa.y * 0.5f);
            A[1] = a + right * (sa.x * 0.5f) - up * (sa.y * 0.5f);
            A[2] = a + right * (sa.x * 0.5f) + up * (sa.y * 0.5f);
            A[3] = a - right * (sa.x * 0.5f) + up * (sa.y * 0.5f);
            B[0] = b - right * (sb.x * 0.5f) - up * (sb.y * 0.5f);
            B[1] = b + right * (sb.x * 0.5f) - up * (sb.y * 0.5f);
            B[2] = b + right * (sb.x * 0.5f) + up * (sb.y * 0.5f);
            B[3] = b - right * (sb.x * 0.5f) + up * (sb.y * 0.5f);

            if (jitter > 0f)
            {
                float amp = Mathf.Min(Mathf.Min(sa.x, sa.y), Mathf.Min(sb.x, sb.y)) * 0.5f * jitter;
                for (int i = 0; i < 4; i++)
                {
                    A[i] += new Vector3(RandS(), RandS(), RandS()) * amp;
                    B[i] += new Vector3(RandS(), RandS(), RandS()) * amp;
                }
            }

            Vector3 inside = (a + b) * 0.5f;
            Tri(A[0], A[1], B[1], inside); Tri(A[0], B[1], B[0], inside);
            Tri(A[1], A[2], B[2], inside); Tri(A[1], B[2], B[1], inside);
            Tri(A[2], A[3], B[3], inside); Tri(A[2], B[3], B[2], inside);
            Tri(A[3], A[0], B[0], inside); Tri(A[3], B[0], B[3], inside);
            Tri(A[0], A[1], A[2], inside); Tri(A[0], A[2], A[3], inside);
            Tri(B[0], B[1], B[2], inside); Tri(B[0], B[2], B[3], inside);
        }

        public void Chain(Vector3[] pts, Vector2[] sizes, Vector3 refUp, float jitter)
        {
            for (int i = 0; i < pts.Length - 1; i++)
                Frustum(pts[i], pts[i + 1], sizes[i], sizes[i + 1], refUp, jitter);
        }

        public Mesh ToMesh(string name)
        {
            Mesh m = new Mesh();
            m.name = name;
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            return m;
        }
    }

    // ---------------------------------------------------------------- BODY
    static void BuildBody(MeshData md)
    {
        // pelvis -> narrow waist -> broad hunched chest (leaning +Z)
        md.Frustum(P(0f, 0.90f, 0.020f), P(0f, 1.02f, 0.040f), SZ(0.30f, 0.22f), SZ(0.245f, 0.19f), Vector3.forward, 0.10f);
        md.Frustum(P(0f, 1.02f, 0.040f), P(0f, 1.16f, 0.080f), SZ(0.245f, 0.19f), SZ(0.40f, 0.255f), Vector3.forward, 0.14f);

        // three large overlapping angular bark plates instead of one tube
        md.Frustum(P(-0.010f, 1.12f, 0.085f), P(-0.005f, 1.44f, 0.130f), SZ(0.44f, 0.255f), SZ(0.56f, 0.295f), Vector3.forward, 0.17f);
        md.Frustum(P(-0.055f, 1.02f, 0.070f), P(-0.020f, 1.22f, 0.115f), SZ(0.34f, 0.235f), SZ(0.40f, 0.26f), Vector3.forward, 0.21f);
        md.Frustum(P(0.115f, 1.15f, 0.120f), P(0.150f, 1.35f, 0.160f), SZ(0.255f, 0.16f), SZ(0.29f, 0.175f), Vector3.forward, 0.22f);

        // back hunch slab
        md.Frustum(P(0f, 1.06f, -0.100f), P(0f, 1.46f, -0.075f), SZ(0.40f, 0.215f), SZ(0.50f, 0.26f), Vector3.forward, 0.16f);

        // asymmetric shoulders: right larger + growth nub, left smaller
        md.Frustum(P(0.290f, 1.345f, 0.020f), P(0.445f, 1.505f, 0.045f), SZ(0.245f, 0.265f), SZ(0.145f, 0.165f), Vector3.forward, 0.17f);
        md.Frustum(P(-0.270f, 1.345f, 0.020f), P(-0.355f, 1.450f, 0.035f), SZ(0.200f, 0.225f), SZ(0.115f, 0.140f), Vector3.forward, 0.17f);

        // short neck, angled forward (hunch)
        md.Frustum(P(0f, 1.400f, 0.085f), P(0f, 1.500f, 0.140f), SZ(0.150f, 0.150f), SZ(0.135f, 0.135f), Vector3.forward, 0.12f);

        // ---- wooden mask / skull ----
        // narrow pointed lower face (chin) widening up to the brow
        md.Frustum(P(0f, 1.470f, 0.120f), P(0f, 1.560f, 0.185f), SZ(0.070f, 0.070f), SZ(0.185f, 0.165f), Vector3.forward, 0.15f);
        // angular upper skull, leaning back
        md.Frustum(P(0f, 1.560f, 0.185f), P(0f, 1.715f, 0.150f), SZ(0.185f, 0.165f), SZ(0.245f, 0.195f), Vector3.forward, 0.14f);
        // heavy overhanging brow bar (axis along X -> size = (heightZ, depthZ))
        md.Frustum(P(-0.135f, 1.652f, 0.245f), P(0.135f, 1.664f, 0.245f), SZ(0.078f, 0.088f), SZ(0.072f, 0.082f), Vector3.forward, 0.10f);
        // cheek plates flanking the jaw
        md.Frustum(P(-0.100f, 1.495f, 0.160f), P(-0.140f, 1.600f, 0.180f), SZ(0.055f, 0.090f), SZ(0.060f, 0.080f), Vector3.forward, 0.14f);
        md.Frustum(P(0.098f, 1.495f, 0.158f), P(0.138f, 1.598f, 0.178f), SZ(0.055f, 0.090f), SZ(0.058f, 0.078f), Vector3.forward, 0.14f);
    }

    // ---------------------------------------------------------------- BRANCHES
    static void BuildBranches(MeshData md)
    {
        // main left
        md.Chain(new Vector3[] { P(-0.090f, 1.680f, 0.100f), P(-0.170f, 1.840f, 0.040f), P(-0.260f, 1.985f, -0.020f), P(-0.320f, 2.110f, -0.095f) },
                 new Vector2[] { SZ(0.078f, 0.078f), SZ(0.060f, 0.060f), SZ(0.042f, 0.042f), SZ(0.016f, 0.016f) },
                 Vector3.zero, 0.08f);
        // main right (larger)
        md.Chain(new Vector3[] { P(0.092f, 1.680f, 0.098f), P(0.190f, 1.855f, 0.030f), P(0.280f, 2.015f, -0.030f), P(0.345f, 2.145f, -0.115f) },
                 new Vector2[] { SZ(0.086f, 0.086f), SZ(0.066f, 0.066f), SZ(0.046f, 0.046f), SZ(0.017f, 0.017f) },
                 Vector3.zero, 0.08f);
        // secondary left
        md.Chain(new Vector3[] { P(-0.188f, 1.860f, 0.022f), P(-0.295f, 1.950f, 0.060f), P(-0.360f, 2.005f, 0.100f) },
                 new Vector2[] { SZ(0.042f, 0.042f), SZ(0.028f, 0.028f), SZ(0.010f, 0.010f) },
                 Vector3.zero, 0.06f);
        // secondary right A
        md.Chain(new Vector3[] { P(0.212f, 1.885f, 0.010f), P(0.330f, 1.980f, 0.000f), P(0.400f, 2.035f, -0.020f) },
                 new Vector2[] { SZ(0.046f, 0.046f), SZ(0.030f, 0.030f), SZ(0.011f, 0.011f) },
                 Vector3.zero, 0.06f);
        // secondary right B (asymmetry: two on the larger side)
        md.Chain(new Vector3[] { P(0.262f, 2.000f, -0.020f), P(0.300f, 2.085f, 0.045f), P(0.315f, 2.130f, 0.085f) },
                 new Vector2[] { SZ(0.026f, 0.026f), SZ(0.017f, 0.017f), SZ(0.007f, 0.007f) },
                 Vector3.zero, 0.05f);
        // shoulder growth on the larger shoulder
        md.Chain(new Vector3[] { P(0.410f, 1.480f, 0.020f), P(0.495f, 1.615f, -0.020f), P(0.540f, 1.700f, -0.070f) },
                 new Vector2[] { SZ(0.090f, 0.090f), SZ(0.050f, 0.050f), SZ(0.016f, 0.016f) },
                 Vector3.zero, 0.08f);
    }

    // ---------------------------------------------------------------- ARMS
    static void BuildArm(MeshData md, float sx, float upperW, float foreW)
    {
        // shoulder -> elbow -> wrist, slight outward then forward bend
        Vector3 sh = P(0.300f * sx, 1.360f, 0.020f);
        Vector3 el = P(0.375f * sx, 1.045f, 0.060f);
        Vector3 wr = P(0.405f * sx, 0.735f, 0.150f);

        md.Frustum(sh, el, SZ(upperW, upperW), SZ(upperW * 0.66f, upperW * 0.66f), Vector3.zero, 0.13f);
        md.Frustum(el, Vector3.Lerp(el, wr, 0.10f), SZ(upperW * 0.68f, upperW * 0.68f), SZ(upperW * 0.62f, upperW * 0.62f), Vector3.zero, 0.22f);
        md.Frustum(Vector3.Lerp(el, wr, 0.10f), wr, SZ(foreW, foreW), SZ(foreW * 0.62f, foreW * 0.62f), Vector3.zero, 0.12f);
    }

    static void BuildArms(MeshData md)
    {
        BuildArm(md, 1f, 0.205f, 0.125f);   // right slightly heavier
        BuildArm(md, -1f, 0.185f, 0.112f);  // left slimmer
    }

    // ---------------------------------------------------------------- HANDS
    static void BuildHand(MeshData md, float sx, float spread, float drop)
    {
        Vector3 palmTop = P(0.405f * sx, 0.735f, 0.150f);
        Vector3 palmBot = P(0.415f * sx, 0.650f, 0.175f);
        md.Frustum(palmTop, palmBot, SZ(0.105f, 0.095f), SZ(0.125f, 0.105f), Vector3.zero, 0.18f);

        // three large tapered claws splayed forward/down
        float[] offs = new float[] { 0.075f * sx, 0.000f, -0.070f * sx };
        float[] fwd = new float[] { 0.055f, 0.115f, 0.070f };
        float[] len = new float[] { 0.170f, 0.215f, 0.185f };
        float[] wide = new float[] { 0.048f, 0.052f, 0.045f };
        for (int i = 0; i < 3; i++)
        {
            Vector3 root = P(palmBot.x + offs[i] * spread, 0.660f, 0.185f + fwd[i] * 0.25f);
            Vector3 mid = P(root.x + offs[i] * 0.55f, 0.660f - len[i] * 0.55f - drop, 0.185f + fwd[i]);
            Vector3 tip = P(mid.x + offs[i] * 0.35f, mid.y - len[i] * 0.45f, mid.z + fwd[i] * 0.55f);
            md.Chain(new Vector3[] { root, mid, tip },
                     new Vector2[] { SZ(wide[i], wide[i] * 0.90f), SZ(wide[i] * 0.62f, wide[i] * 0.58f), SZ(0.009f, 0.008f) },
                     Vector3.zero, 0.10f);
        }
    }

    static void BuildHands(MeshData md)
    {
        BuildHand(md, 1f, 1.00f, 0.000f);
        BuildHand(md, -1f, 0.92f, 0.015f);
    }

    // ---------------------------------------------------------------- LEGS + FEET
    static void BuildLeg(MeshData md, float sx, float tw, float sw)
    {
        Vector3 hip = P(0.155f * sx, 0.960f, 0.020f);
        Vector3 kneeTop = P(0.175f * sx, 0.530f, -0.010f);
        Vector3 kneeBot = P(0.180f * sx, 0.455f, 0.015f);
        Vector3 ankle = P(0.190f * sx, 0.095f, 0.020f);

        md.Frustum(hip, kneeTop, SZ(tw, tw * 1.08f), SZ(tw * 0.62f, tw * 0.70f), Vector3.forward, 0.14f);
        md.Frustum(kneeTop, kneeBot, SZ(tw * 0.66f, tw * 0.74f), SZ(tw * 0.60f, tw * 0.68f), Vector3.forward, 0.22f);
        md.Frustum(kneeBot, ankle, SZ(sw, sw * 1.14f), SZ(sw * 0.58f, sw * 0.68f), Vector3.forward, 0.10f);

        // root foot mass
        Vector3 f0 = P(0.190f * sx, 0.095f, 0.020f);
        Vector3 f1 = P(0.195f * sx, 0.035f, 0.095f);
        md.Frustum(f0, f1, SZ(0.120f, 0.140f), SZ(0.150f, 0.200f), Vector3.forward, 0.14f);

        // three splayed root toes + a heel spur
        md.Frustum(P(0.125f * sx, 0.046f, 0.150f), P(0.098f * sx, 0.016f, 0.250f), SZ(0.055f, 0.048f), SZ(0.018f, 0.016f), Vector3.forward, 0.08f);
        md.Frustum(P(0.195f * sx, 0.046f, 0.165f), P(0.195f * sx, 0.016f, 0.285f), SZ(0.060f, 0.052f), SZ(0.020f, 0.018f), Vector3.forward, 0.08f);
        md.Frustum(P(0.262f * sx, 0.046f, 0.148f), P(0.300f * sx, 0.016f, 0.232f), SZ(0.055f, 0.048f), SZ(0.018f, 0.016f), Vector3.forward, 0.08f);
        md.Frustum(P(0.190f * sx, 0.050f, -0.020f), P(0.190f * sx, 0.018f, -0.095f), SZ(0.055f, 0.055f), SZ(0.020f, 0.020f), Vector3.forward, 0.08f);
    }

    static void BuildLegs(MeshData md)
    {
        BuildLeg(md, 1f, 0.235f, 0.140f);
        BuildLeg(md, -1f, 0.225f, 0.135f);
    }

    // ---------------------------------------------------------------- VEGETATION
    static void BuildVegetation(MeshData md)
    {
        // left shoulder cluster
        md.Frustum(P(-0.335f, 1.455f, 0.030f), P(-0.400f, 1.510f, 0.020f), SZ(0.130f, 0.125f), SZ(0.060f, 0.090f), Vector3.forward, 0.30f);
        md.Frustum(P(-0.300f, 1.490f, 0.065f), P(-0.345f, 1.540f, 0.050f), SZ(0.090f, 0.085f), SZ(0.030f, 0.050f), Vector3.forward, 0.30f);
        // waist / back cluster
        md.Frustum(P(0.020f, 1.050f, -0.100f), P(0.100f, 1.090f, -0.130f), SZ(0.160f, 0.100f), SZ(0.070f, 0.060f), Vector3.forward, 0.30f);
        md.Frustum(P(-0.060f, 1.020f, -0.090f), P(-0.120f, 1.055f, -0.110f), SZ(0.120f, 0.090f), SZ(0.050f, 0.050f), Vector3.forward, 0.30f);
        // near the branch crown
        md.Frustum(P(-0.120f, 1.720f, 0.100f), P(-0.200f, 1.780f, 0.130f), SZ(0.100f, 0.080f), SZ(0.040f, 0.050f), Vector3.forward, 0.30f);
        md.Frustum(P(0.130f, 1.730f, 0.090f), P(0.190f, 1.790f, 0.110f), SZ(0.090f, 0.070f), SZ(0.035f, 0.040f), Vector3.forward, 0.30f);
    }

    // ---------------------------------------------------------------- CORRUPTION
    static void BuildCorruption(MeshData md)
    {
        // ONE restrained fissure through the chest
        md.Chain(new Vector3[] { P(-0.060f, 1.340f, 0.262f), P(0.030f, 1.240f, 0.238f), P(-0.020f, 1.150f, 0.215f), P(0.050f, 1.070f, 0.182f) },
                 new Vector2[] { SZ(0.036f, 0.012f), SZ(0.030f, 0.012f), SZ(0.026f, 0.012f), SZ(0.014f, 0.010f) },
                 Vector3.forward, 0.0f);
        // one forearm crack (right arm only)
        md.Chain(new Vector3[] { P(0.492f, 0.930f, 0.100f), P(0.484f, 0.860f, 0.115f), P(0.478f, 0.780f, 0.130f) },
                 new Vector2[] { SZ(0.030f, 0.010f), SZ(0.024f, 0.010f), SZ(0.012f, 0.008f) },
                 Vector3.forward, 0.0f);
        // one small shoulder crack (left, smaller shoulder)
        md.Frustum(P(-0.392f, 1.385f, 0.035f), P(-0.410f, 1.437f, 0.046f), SZ(0.026f, 0.010f), SZ(0.010f, 0.008f), Vector3.forward, 0.0f);
    }

    // ---------------------------------------------------------------- EYES
    static void BuildEyes(MeshData md)
    {
        md.Frustum(P(0.030f, 1.594f, 0.257f), P(0.100f, 1.640f, 0.267f), SZ(0.055f, 0.030f), SZ(0.014f, 0.010f), Vector3.forward, 0f);
        md.Frustum(P(-0.030f, 1.594f, 0.257f), P(-0.100f, 1.640f, 0.267f), SZ(0.055f, 0.030f), SZ(0.014f, 0.010f), Vector3.forward, 0f);
    }

    // ---------------------------------------------------------------- MAIN
    public static string Execute()
    {
        var sb = new StringBuilder();
        var report = new List<string>();

        // file-level backup of the originals before touching them
        string bakDir = Path.Combine(Application.dataPath, "../.Aura/Automation/Backup");
        bakDir = Path.GetFullPath(bakDir);
        Directory.CreateDirectory(bakDir);
        foreach (var g0 in new string[] { "Body", "Branches", "Arms", "Hands", "Legs", "Vegetation", "Corruption", "Eyes" })
        {
            string src = MeshDir + "EnemyLeaf01_" + g0 + ".asset";
            if (File.Exists(src))
            {
                string dst = Path.Combine(bakDir, "EnemyLeaf01_" + g0 + ".pre_visual02.bak");
                if (!File.Exists(dst)) File.Copy(src, dst, false);
            }
        }

        string[] groups = new string[] { "Body", "Branches", "Arms", "Hands", "Legs", "Vegetation", "Corruption", "Eyes" };
        uint seedBase = 1000u;
        int totalTri = 0, totalVert = 0;

        for (int g = 0; g < groups.Length; g++)
        {
            MeshData md = new MeshData(seedBase + (uint)(g * 37));
            switch (groups[g])
            {
                case "Body": BuildBody(md); break;
                case "Branches": BuildBranches(md); break;
                case "Arms": BuildArms(md); break;
                case "Hands": BuildHands(md); break;
                case "Legs": BuildLegs(md); break;
                case "Vegetation": BuildVegetation(md); break;
                case "Corruption": BuildCorruption(md); break;
                case "Eyes": BuildEyes(md); break;
            }

            string path = MeshDir + "EnemyLeaf01_" + groups[g] + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                report.Add("  " + groups[g] + " : MISSING ASSET " + path);
                continue;
            }

            int tris = md.t.Count / 3;
            existing.Clear();
            existing.name = "EnemyLeaf01_" + groups[g];
            existing.SetVertices(md.v);
            existing.SetNormals(md.n);
            existing.SetUVs(0, md.uv);
            existing.SetTriangles(md.t, 0);
            existing.RecalculateBounds();
            EditorUtility.SetDirty(existing);

            totalTri += tris;
            totalVert += md.v.Count;

            Vector3 mn = new Vector3(9999, 9999, 9999), mx = new Vector3(-9999, -9999, -9999);
            for (int i = 0; i < md.v.Count; i++) { mn = Vector3.Min(mn, md.v[i]); mx = Vector3.Max(mx, md.v[i]); }
            report.Add("  " + groups[g].PadRight(12) + " tris=" + tris.ToString().PadRight(5) + " verts=" + md.v.Count.ToString().PadRight(5) +
                       " min(" + F(mn.x) + "," + F(mn.y) + "," + F(mn.z) + ") max(" + F(mx.x) + "," + F(mx.y) + "," + F(mx.z) + ")");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // ---- verify meshes persisted, and report bounds ----
        sb.AppendLine("=== MESHES REBUILT IN PLACE (same asset paths, same GUIDs) ===");
        foreach (var r in report) sb.AppendLine(r);
        sb.AppendLine("  TOTAL tris=" + totalTri + "  verts=" + totalVert);
        sb.AppendLine();

        sb.AppendLine("=== RE-READ AFTER REFRESH ===");
        int reTri = 0, reVert = 0;
        Vector3 gmin = new Vector3(9999, 9999, 9999), gmax = new Vector3(-9999, -9999, -9999);
        foreach (var g in groups)
        {
            Mesh m = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "EnemyLeaf01_" + g + ".asset");
            if (m == null) { sb.AppendLine("  " + g + " : MISSING"); continue; }
            Vector3[] vs = m.vertices;
            Vector3 mn = new Vector3(9999, 9999, 9999), mx = new Vector3(-9999, -9999, -9999);
            for (int i = 0; i < vs.Length; i++) { mn = Vector3.Min(mn, vs[i]); mx = Vector3.Max(mx, vs[i]); }
            gmin = Vector3.Min(gmin, mn); gmax = Vector3.Max(gmax, mx);
            reTri += m.triangles.Length / 3;
            reVert += vs.Length;
            sb.AppendLine("  " + g.PadRight(12) + " tris=" + (m.triangles.Length / 3) + " verts=" + vs.Length +
                          " normals=" + m.normals.Length + " uv=" + (m.uv != null ? m.uv.Length : 0));
        }
        sb.AppendLine("  TOTAL tris=" + reTri + " verts=" + reVert);
        sb.AppendLine("  combined bounds min(" + F(gmin.x) + "," + F(gmin.y) + "," + F(gmin.z) + ") max(" + F(gmax.x) + "," + F(gmax.y) + "," + F(gmax.z) + ")");
        sb.AppendLine("  height=" + F(gmax.y - gmin.y) + "  width=" + F(gmax.x - gmin.x) + "  depth=" + F(gmax.z - gmin.z));
        sb.AppendLine();

        // ---------------- BARK MATERIAL: warm the emission, deepen the albedo ----------------
        sb.AppendLine("=== BARK MATERIAL ===");
        string barkPath = MatDir + "EnemyLeaf01_Bark.mat";
        Material bark = AssetDatabase.LoadAssetAtPath<Material>(barkPath);
        if (bark == null)
        {
            sb.AppendLine("  MISSING " + barkPath);
        }
        else
        {
            Color oldBase = bark.GetColor("_BaseColor");
            Color oldEmis = bark.GetColor("_EmissionColor");
            sb.AppendLine("  before base(" + F(oldBase.r) + "," + F(oldBase.g) + "," + F(oldBase.b) + ") emiss(" + F(oldEmis.r) + "," + F(oldEmis.g) + "," + F(oldEmis.b) + ") luma=" + F(Luma(oldEmis)));

            Color newBase = new Color(0.128f, 0.074f, 0.042f, 1f);
            Color newEmis = new Color(0.062f, 0.034f, 0.014f, 1f);
            bark.SetColor("_BaseColor", newBase);
            bark.SetColor("_EmissionColor", newEmis);
            bark.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(bark);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Material re = AssetDatabase.LoadAssetAtPath<Material>(barkPath);
            Color rb = re.GetColor("_BaseColor");
            Color rc = re.GetColor("_EmissionColor");
            sb.AppendLine("  after  base(" + F(rb.r) + "," + F(rb.g) + "," + F(rb.b) + ") emiss(" + F(rc.r) + "," + F(rc.g) + "," + F(rc.b) + ") luma=" + F(Luma(rc)));
            sb.AppendLine("  _EMISSION=" + (re.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF") +
                          "  smooth=" + F(re.GetFloat("_Smoothness")) + "  metal=" + F(re.GetFloat("_Metallic")));
        }
        sb.AppendLine();

        // ---------------- guard: protected assets untouched ----------------
        sb.AppendLine("=== PROTECTED ASSET CHECK ===");
        Material gb = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/Enemy_GrayboxBody.mat");
        if (gb != null)
        {
            Color b = gb.GetColor("_BaseColor");
            Color e = gb.GetColor("_EmissionColor");
            sb.AppendLine("  Enemy_GrayboxBody base(" + F(b.r) + "," + F(b.g) + "," + F(b.b) + ") emiss(" + F(e.r) + "," + F(e.g) + "," + F(e.b) + ") _EMISSION=" + (gb.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF"));
        }
        Material acc = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/Enemy_GrayboxAccent.mat");
        if (acc != null)
        {
            Color b = acc.GetColor("_BaseColor");
            Color e = acc.GetColor("_EmissionColor");
            sb.AppendLine("  Enemy_GrayboxAccent base(" + F(b.r) + "," + F(b.g) + "," + F(b.b) + ") emiss(" + F(e.r) + "," + F(e.g) + "," + F(e.b) + ") _EMISSION=" + (acc.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF"));
        }

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[RebuildEnemyVisual02] done");
        return sb.ToString();
    }

    static float Luma(Color c) { return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b; }
}
