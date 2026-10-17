using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

// Phase 7 - Level01 enemy FINAL refinement pass (Visual03 -> Visual04).
//
// This is the same builder as RebuildEnemyVisual03, with the same group structure and the SAME
// frustum count per group (78 frustums -> 936 triangles, unchanged). Only coordinates, angles,
// cross-section sizes and per-side asymmetry differ. No new pieces, no new fingers, no new branches.
//
// Sections of the brief and where they are applied:
//   1 TORSO        BuildBody  - upper chest wider, waist narrower, lower torso tapered, plates angled
//   2 POSTURE      BuildBody / arms / hands - chest top forward, head thrust forward, elbows bent,
//                  hands forward and inward
//   3 ARMS         BuildArm   - real elbow bend, forearm taper 1.00 -> 0.50, left/right asymmetry
//   4 LEGS         BuildLegRight/Left - one knee more bent, tilted plate cross-section on the left,
//                  different foot/root orientation
//   5 BRANCH CROWN BuildBranches - same 6 chains / 14 frustums, lengths and angles de-symmetrised
//   6 FEET         longer, more splayed 3-toe fan, all inside the 0.40 m capsule footprint
//   7 VEGETATION   same 6 clumps, repositioned for asymmetry, waist moss moved off the front
//   8 CORRUPTION   chest fissure re-projected onto the new chest plane, limb cracks re-projected onto
//                  the new limb surfaces, SAME sizes and SAME emission coverage
//   9 MATERIALS    never touched - dumped read-only at the end to prove it
//  10 GAMEPLAY     never touched - prefab root / collider / agent / config dumped read-only
public static class RefineEnemyVisual04
{
    const string MeshDir = "Assets/Game/Models/EnemyLevel01/";
    const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    const string BackupDir = ".Aura/Automation/Backup/";
    const string Out = ".Aura/Automation/RefineEnemyVisual04.txt";
    const int ExpectedTris = 936;   // Visual03 total; must not change

    static string F(float v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }
    static Vector3 P(float x, float y, float z) { return new Vector3(x, y, z); }
    static Vector2 SZ(float w, float d) { return new Vector2(w, d); }
    static string V(Vector3 v) { return "(" + F(v.x) + ", " + F(v.y) + ", " + F(v.z) + ")"; }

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

        public void ClampFloor(float ymin)
        {
            for (int i = 0; i < v.Count; i++)
            {
                Vector3 p = v[i];
                if (p.y < ymin) { p.y = ymin; v[i] = p; }
            }
        }
    }

    // ------------------------------------------------------------ shared arm joint positions
    // Declared once so arms, hands and the forearm corruption crack can never drift apart again
    // (the previous pass had the crack floating ~0.05 m off the forearm).
    static readonly Vector3 R_Shoulder = P(0.300f, 1.360f, 0.030f);
    static readonly Vector3 R_Elbow = P(0.380f, 1.030f, 0.000f);
    static readonly Vector3 R_Wrist = P(0.356f, 0.735f, 0.150f);
    static readonly Vector3 L_Shoulder = P(-0.290f, 1.360f, 0.025f);
    static readonly Vector3 L_Elbow = P(-0.358f, 1.058f, 0.028f);
    static readonly Vector3 L_Wrist = P(-0.336f, 0.748f, 0.138f);

    // ------------------------------------------------------------ BODY (14 frustums)
    static void BuildBody(MeshData md)
    {
        // 1 TORSO - lower torso tapered and waist narrowed (was 0.245/0.40 wide)
        md.Frustum(P(0f, 0.895f, 0.022f), P(0f, 1.020f, 0.048f), SZ(0.268f, 0.198f), SZ(0.232f, 0.180f), Vector3.forward, 0.10f);
        md.Frustum(P(0f, 1.020f, 0.048f), P(0f, 1.170f, 0.092f), SZ(0.232f, 0.180f), SZ(0.352f, 0.232f), Vector3.forward, 0.14f);

        // 1 TORSO - upper chest widened (0.56 -> 0.60) and pushed forward with the lean (z 0.130 -> 0.172)
        md.Frustum(P(-0.008f, 1.115f, 0.090f), P(-0.004f, 1.445f, 0.172f), SZ(0.440f, 0.252f), SZ(0.600f, 0.315f), Vector3.forward, 0.17f);

        // 1 TORSO - two bark plates, now clearly angled (both endpoints moved in X and Z)
        md.Frustum(P(-0.060f, 1.015f, 0.078f), P(-0.030f, 1.240f, 0.152f), SZ(0.330f, 0.205f), SZ(0.375f, 0.225f), Vector3.forward, 0.21f);
        md.Frustum(P(0.120f, 1.140f, 0.132f), P(0.178f, 1.372f, 0.188f), SZ(0.250f, 0.160f), SZ(0.278f, 0.172f), Vector3.forward, 0.22f);

        // back hunch slab - top follows the forward lean
        md.Frustum(P(0f, 1.055f, -0.095f), P(0f, 1.455f, -0.058f), SZ(0.392f, 0.208f), SZ(0.492f, 0.254f), Vector3.forward, 0.16f);

        // shoulders - carried slightly forward, right one still the larger
        md.Frustum(P(0.290f, 1.345f, 0.030f), P(0.445f, 1.505f, 0.062f), SZ(0.245f, 0.265f), SZ(0.145f, 0.165f), Vector3.forward, 0.17f);
        md.Frustum(P(-0.270f, 1.345f, 0.028f), P(-0.355f, 1.450f, 0.052f), SZ(0.200f, 0.225f), SZ(0.115f, 0.140f), Vector3.forward, 0.17f);

        // 2 POSTURE - neck and head thrust forward (+0.03 .. +0.04 z), skull top tucked back so the
        // head reads as lowered and hostile rather than upright
        md.Frustum(P(0f, 1.400f, 0.092f), P(0f, 1.500f, 0.156f), SZ(0.150f, 0.150f), SZ(0.135f, 0.135f), Vector3.forward, 0.12f);
        md.Frustum(P(0f, 1.470f, 0.132f), P(0f, 1.560f, 0.206f), SZ(0.070f, 0.070f), SZ(0.185f, 0.165f), Vector3.forward, 0.15f);
        md.Frustum(P(0f, 1.560f, 0.206f), P(0f, 1.715f, 0.176f), SZ(0.185f, 0.165f), SZ(0.245f, 0.195f), Vector3.forward, 0.14f);

        // brow, cheeks and eyes all follow the head forward so the brow still overhangs the eyes
        md.Frustum(P(-0.135f, 1.664f, 0.266f), P(0.135f, 1.676f, 0.266f), SZ(0.078f, 0.088f), SZ(0.072f, 0.082f), Vector3.forward, 0.10f);
        md.Frustum(P(-0.100f, 1.495f, 0.176f), P(-0.142f, 1.600f, 0.198f), SZ(0.055f, 0.090f), SZ(0.060f, 0.080f), Vector3.forward, 0.14f);
        md.Frustum(P(0.098f, 1.495f, 0.174f), P(0.140f, 1.598f, 0.196f), SZ(0.055f, 0.090f), SZ(0.058f, 0.078f), Vector3.forward, 0.14f);
    }

    // ------------------------------------------------------------ BRANCHES (14 frustums, unchanged count)
    static void BuildBranches(MeshData md)
    {
        // 5 BRANCH CROWN - left main is now shorter (tip y 2.11 -> 2.02) and tilts further outward
        md.Chain(new Vector3[] { P(-0.088f, 1.680f, 0.105f), P(-0.180f, 1.815f, 0.055f), P(-0.290f, 1.925f, 0.005f), P(-0.385f, 2.020f, -0.070f) },
                 new Vector2[] { SZ(0.078f, 0.078f), SZ(0.060f, 0.060f), SZ(0.042f, 0.042f), SZ(0.016f, 0.016f) },
                 Vector3.zero, 0.08f);
        // right main is now taller and wider (tip y 2.145 -> 2.160, x 0.345 -> 0.380)
        md.Chain(new Vector3[] { P(0.090f, 1.680f, 0.102f), P(0.195f, 1.860f, 0.030f), P(0.300f, 2.030f, -0.038f), P(0.380f, 2.160f, -0.125f) },
                 new Vector2[] { SZ(0.086f, 0.086f), SZ(0.066f, 0.066f), SZ(0.046f, 0.046f), SZ(0.017f, 0.017f) },
                 Vector3.zero, 0.08f);
        // left secondary swings forward and down instead of up and out
        md.Chain(new Vector3[] { P(-0.178f, 1.845f, 0.035f), P(-0.290f, 1.930f, 0.075f), P(-0.365f, 1.980f, 0.120f) },
                 new Vector2[] { SZ(0.042f, 0.042f), SZ(0.028f, 0.028f), SZ(0.010f, 0.010f) },
                 Vector3.zero, 0.06f);
        // right secondary 1 lies much more horizontal
        md.Chain(new Vector3[] { P(0.205f, 1.888f, 0.012f), P(0.340f, 1.970f, -0.010f), P(0.415f, 2.010f, -0.045f) },
                 new Vector2[] { SZ(0.046f, 0.046f), SZ(0.030f, 0.030f), SZ(0.011f, 0.011f) },
                 Vector3.zero, 0.06f);
        // right secondary 2 at a different angle again (forward instead of backward)
        md.Chain(new Vector3[] { P(0.270f, 2.010f, -0.030f), P(0.320f, 2.080f, 0.040f), P(0.345f, 2.120f, 0.095f) },
                 new Vector2[] { SZ(0.026f, 0.026f), SZ(0.017f, 0.017f), SZ(0.007f, 0.007f) },
                 Vector3.zero, 0.05f);
        // right shoulder growth tilted further back so it reads as a branch, not a shield
        md.Chain(new Vector3[] { P(0.410f, 1.480f, 0.015f), P(0.500f, 1.600f, -0.045f), P(0.545f, 1.680f, -0.105f) },
                 new Vector2[] { SZ(0.090f, 0.090f), SZ(0.050f, 0.050f), SZ(0.016f, 0.016f) },
                 Vector3.zero, 0.08f);
    }

    // ------------------------------------------------------------ ARMS (3 frustums each)
    static void BuildArm(MeshData md, Vector3 sh, Vector3 el, Vector3 wr, float upperW, float foreW)
    {
        // 2 POSTURE / 3 ARMS - the elbow joint is created by the bend between sh->el and el->wr;
        // the plug frustum blends the upper-arm end into the forearm start so the taper is continuous.
        Vector3 joint = Vector3.Lerp(el, wr, 0.14f);

        md.Frustum(sh, el, SZ(upperW, upperW), SZ(upperW * 0.60f, upperW * 0.60f), Vector3.zero, 0.13f);
        md.Frustum(el, joint, SZ(upperW * 0.62f, upperW * 0.62f), SZ(foreW * 1.02f, foreW * 1.02f), Vector3.zero, 0.22f);
        // forearm tapers to 0.50 instead of 0.62 - a more natural wrist
        md.Frustum(joint, wr, SZ(foreW, foreW), SZ(foreW * 0.50f, foreW * 0.50f), Vector3.zero, 0.12f);
    }

    static void BuildArms(MeshData md)
    {
        // 3 ARMS - very small left/right asymmetry in mass (right is still the heavier arm)
        BuildArm(md, R_Shoulder, R_Elbow, R_Wrist, 0.200f, 0.120f);
        BuildArm(md, L_Shoulder, L_Elbow, L_Wrist, 0.178f, 0.108f);
    }

    // ------------------------------------------------------------ HANDS (7 frustums each)
    static void BuildHand(MeshData md, Vector3 wrist, Vector3 palm, float sx, float spread, float drop, float[] lens)
    {
        md.Frustum(wrist, palm, SZ(0.100f, 0.092f), SZ(0.118f, 0.100f), Vector3.zero, 0.18f);

        float[] offs = new float[] { 0.050f * sx, 0.000f, -0.048f * sx };
        float[] fwd = new float[] { 0.055f, 0.115f, 0.070f };
        float[] wide = new float[] { 0.048f, 0.052f, 0.045f };
        for (int i = 0; i < 3; i++)
        {
            // 2 POSTURE - claws are carried forward and slightly inward off the palm
            Vector3 root = P(palm.x + offs[i] * spread, palm.y + 0.008f, palm.z + 0.010f + fwd[i] * 0.25f);
            Vector3 mid = P(root.x + offs[i] * 0.45f, root.y - lens[i] * 0.55f - drop, root.z + fwd[i]);
            Vector3 tip = P(mid.x + offs[i] * 0.22f, mid.y - lens[i] * 0.45f, mid.z + fwd[i] * 0.55f);
            md.Chain(new Vector3[] { root, mid, tip },
                     new Vector2[] { SZ(wide[i], wide[i] * 0.90f), SZ(wide[i] * 0.62f, wide[i] * 0.58f), SZ(0.009f, 0.008f) },
                     Vector3.zero, 0.10f);
        }
    }

    static void BuildHands(MeshData md)
    {
        BuildHand(md, R_Wrist, P(0.362f, 0.650f, 0.178f), 1f, 1.00f, 0.000f, new float[] { 0.170f, 0.212f, 0.180f });
        BuildHand(md, L_Wrist, P(-0.342f, 0.664f, 0.166f), -1f, 0.94f, 0.012f, new float[] { 0.166f, 0.204f, 0.174f });
    }

    // ------------------------------------------------------------ LEGS (8 frustums each)
    static void BuildLegSegments(MeshData md, Vector3 hip, Vector3 kneeTop, Vector3 kneeBot, Vector3 ankle,
                                 float tw, float sw, Vector3 refUp)
    {
        md.Frustum(hip, kneeTop, SZ(tw, tw * 1.08f), SZ(tw * 0.62f, tw * 0.70f), refUp, 0.14f);
        md.Frustum(kneeTop, kneeBot, SZ(tw * 0.66f, tw * 0.74f), SZ(tw * 0.60f, tw * 0.68f), refUp, 0.22f);
        md.Frustum(kneeBot, ankle, SZ(sw, sw * 1.14f), SZ(sw * 0.58f, sw * 0.68f), refUp, 0.10f);
    }

    static void BuildLegRight(MeshData md)
    {
        // 4 LEGS - right knee is the more bent one: it is carried forward (knee z +0.060 vs hip 0.035)
        Vector3 hip = P(0.155f, 0.960f, 0.035f);
        Vector3 kneeTop = P(0.185f, 0.520f, 0.060f);
        Vector3 kneeBot = P(0.188f, 0.450f, 0.050f);
        Vector3 ankle = P(0.190f, 0.095f, 0.015f);
        BuildLegSegments(md, hip, kneeTop, kneeBot, ankle, 0.235f, 0.140f, Vector3.forward);

        // 6 FEET - flatter, wider root mass with a readable 3-toe fan
        md.Frustum(P(0.190f, 0.092f, 0.055f), P(0.195f, 0.030f, 0.080f),
                   SZ(0.130f, 0.150f), SZ(0.165f, 0.215f), Vector3.forward, 0.12f);
        md.Frustum(P(0.120f, 0.052f, 0.148f), P(0.078f, 0.024f, 0.272f), SZ(0.062f, 0.056f), SZ(0.018f, 0.016f), Vector3.up, 0.06f);
        md.Frustum(P(0.195f, 0.052f, 0.165f), P(0.196f, 0.024f, 0.315f), SZ(0.066f, 0.058f), SZ(0.020f, 0.018f), Vector3.up, 0.06f);
        md.Frustum(P(0.268f, 0.052f, 0.145f), P(0.315f, 0.024f, 0.245f), SZ(0.060f, 0.054f), SZ(0.018f, 0.016f), Vector3.up, 0.06f);
        md.Frustum(P(0.190f, 0.052f, 0.038f), P(0.190f, 0.030f, -0.068f), SZ(0.058f, 0.058f), SZ(0.022f, 0.022f), Vector3.up, 0.06f);
    }

    static void BuildLegLeft(MeshData md)
    {
        // 4 LEGS - left knee is straighter and carried back (knee z -0.032 vs hip 0.008), and the whole
        // leg's cross-section is rotated ~10 deg by the tilted refUp so the bark plates sit differently
        Vector3 hip = P(-0.155f, 0.960f, 0.008f);
        Vector3 kneeTop = P(-0.172f, 0.548f, -0.032f);
        Vector3 kneeBot = P(-0.176f, 0.478f, -0.022f);
        Vector3 ankle = P(-0.186f, 0.095f, 0.035f);
        Vector3 tiltedForward = new Vector3(0.18f, 0f, 1f);
        BuildLegSegments(md, hip, kneeTop, kneeBot, ankle, 0.225f, 0.135f, tiltedForward);

        // 6 FEET - same footprint, different root orientation: the fan is yawed outward and the heel
        // spur points slightly inward
        md.Frustum(P(-0.186f, 0.092f, 0.060f), P(-0.192f, 0.030f, 0.075f),
                   SZ(0.128f, 0.148f), SZ(0.160f, 0.205f), Vector3.forward, 0.12f);
        md.Frustum(P(-0.240f, 0.052f, 0.140f), P(-0.292f, 0.024f, 0.222f), SZ(0.060f, 0.054f), SZ(0.018f, 0.016f), Vector3.up, 0.06f);
        md.Frustum(P(-0.190f, 0.052f, 0.170f), P(-0.212f, 0.024f, 0.300f), SZ(0.064f, 0.056f), SZ(0.020f, 0.018f), Vector3.up, 0.06f);
        md.Frustum(P(-0.128f, 0.052f, 0.155f), P(-0.092f, 0.024f, 0.258f), SZ(0.058f, 0.052f), SZ(0.018f, 0.016f), Vector3.up, 0.06f);
        md.Frustum(P(-0.186f, 0.052f, 0.040f), P(-0.176f, 0.030f, -0.062f), SZ(0.056f, 0.056f), SZ(0.022f, 0.022f), Vector3.up, 0.06f);
    }

    // ------------------------------------------------------------ VEGETATION (6 clumps, unchanged count)
    static void BuildVegetation(MeshData md)
    {
        // 7 VEGETATION - same six clumps, repositioned: the two left-shoulder accents stay on the
        // front-left, the two waist clumps move off the front (they read as a green loincloth there)
        // onto the right flank and the left hip, and the two crown clumps sit at different heights.
        md.Frustum(P(-0.335f, 1.455f, 0.030f), P(-0.400f, 1.512f, 0.018f), SZ(0.130f, 0.125f), SZ(0.060f, 0.090f), Vector3.forward, 0.30f);
        md.Frustum(P(-0.300f, 1.492f, 0.068f), P(-0.348f, 1.545f, 0.052f), SZ(0.090f, 0.085f), SZ(0.030f, 0.050f), Vector3.forward, 0.30f);
        md.Frustum(P(0.120f, 1.075f, -0.180f), P(0.190f, 1.120f, -0.215f), SZ(0.160f, 0.100f), SZ(0.070f, 0.060f), Vector3.forward, 0.30f);
        md.Frustum(P(-0.185f, 1.040f, 0.010f), P(-0.245f, 1.085f, -0.020f), SZ(0.120f, 0.090f), SZ(0.050f, 0.050f), Vector3.forward, 0.30f);
        md.Frustum(P(-0.115f, 1.725f, 0.105f), P(-0.190f, 1.782f, 0.136f), SZ(0.100f, 0.080f), SZ(0.040f, 0.050f), Vector3.forward, 0.30f);
        md.Frustum(P(0.142f, 1.735f, 0.086f), P(0.206f, 1.796f, 0.106f), SZ(0.090f, 0.070f), SZ(0.035f, 0.040f), Vector3.forward, 0.30f);
    }

    // ------------------------------------------------------------ CORRUPTION (6 frustums, same coverage)
    static void BuildCorruption(MeshData md)
    {
        // 8 CORRUPTION - chest fissure re-projected onto the new (wider, more forward) chest plane.
        // Chest front runs 0.2125 at y 1.115 to 0.3275 at y 1.445; each point sits ~0.010 proud of the
        // chest and ~0.021 proud of the angled bark plate in front of it, so the full zigzag stays
        // visible instead of being clipped by the plate.
        md.Chain(new Vector3[] { P(-0.060f, 1.340f, 0.322f), P(0.030f, 1.240f, 0.286f), P(-0.020f, 1.150f, 0.254f), P(0.050f, 1.070f, 0.190f) },
                 new Vector2[] { SZ(0.036f, 0.012f), SZ(0.030f, 0.012f), SZ(0.026f, 0.012f), SZ(0.014f, 0.010f) },
                 Vector3.forward, 0.0f);

        // right forearm crack, re-projected onto the NEW forearm axis so it is embedded in the
        // surface instead of floating beside it (the approved defect): centre sits on the +X face
        // at 0.5 * local width, so the 0.014-thick strip is half inside the arm.
        Vector3 foreDir = R_Wrist - Vector3.Lerp(R_Elbow, R_Wrist, 0.14f);
        float foreLen = foreDir.magnitude;
        Vector3 foreOrigin = Vector3.Lerp(R_Elbow, R_Wrist, 0.14f);
        Vector3 u = foreDir / foreLen;
        Vector3 crackA = foreOrigin + u * (foreLen * 0.20f);
        Vector3 crackB = foreOrigin + u * (foreLen * 0.50f);
        Vector3 crackC = foreOrigin + u * (foreLen * 0.80f);
        float halfA = Mathf.Lerp(0.120f, 0.060f, 0.20f) * 0.5f;
        float halfB = Mathf.Lerp(0.120f, 0.060f, 0.50f) * 0.5f;
        float halfC = Mathf.Lerp(0.120f, 0.060f, 0.80f) * 0.5f;
        md.Chain(new Vector3[] { P(crackA.x + halfA, crackA.y, crackA.z), P(crackB.x + halfB, crackB.y, crackB.z), P(crackC.x + halfC, crackC.y, crackC.z) },
                 new Vector2[] { SZ(0.014f, 0.030f), SZ(0.014f, 0.024f), SZ(0.012f, 0.012f) },
                 Vector3.forward, 0.0f);

        // left shoulder crack, likewise embedded on the -X face of the smaller left shoulder
        md.Frustum(P(-0.386f, 1.387f, 0.026f), P(-0.399f, 1.418f, 0.031f),
                   SZ(0.014f, 0.030f), SZ(0.012f, 0.014f), Vector3.forward, 0.0f);
    }

    // ------------------------------------------------------------ EYES (2 frustums, unchanged)
    static void BuildEyes(MeshData md)
    {
        md.Frustum(P(0.026f, 1.588f, 0.280f), P(0.104f, 1.630f, 0.290f), SZ(0.046f, 0.026f), SZ(0.012f, 0.008f), Vector3.forward, 0f);
        md.Frustum(P(-0.026f, 1.588f, 0.280f), P(-0.104f, 1.630f, 0.290f), SZ(0.046f, 0.026f), SZ(0.012f, 0.008f), Vector3.forward, 0f);
    }

    // ------------------------------------------------------------ MAIN
    public static string Execute()
    {
        var sb = new StringBuilder();
        var report = new List<string>();
        Directory.CreateDirectory(BackupDir);

        string[] groups = new string[] { "Body", "Branches", "Arms", "Hands", "Legs", "Vegetation", "Corruption", "Eyes" };
        int totalTri = 0, totalVert = 0;

        for (int g = 0; g < groups.Length; g++)
        {
            MeshData md = new MeshData(1000u + (uint)(g * 37));
            switch (groups[g])
            {
                case "Body": BuildBody(md); break;
                case "Branches": BuildBranches(md); break;
                case "Arms": BuildArms(md); break;
                case "Hands": BuildHands(md); break;
                case "Legs": BuildLegRight(md); BuildLegLeft(md); break;
                case "Vegetation": BuildVegetation(md); break;
                case "Corruption": BuildCorruption(md); break;
                case "Eyes": BuildEyes(md); break;
            }
            if (groups[g] == "Legs") md.ClampFloor(0.003f);

            string relPath = MeshDir + "EnemyLeaf01_" + groups[g] + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(relPath);
            if (existing == null) { report.Add("  " + groups[g] + " : MISSING " + relPath); continue; }

            // back up the pre-pass asset before it is rewritten in place
            string absAsset = Path.Combine(Directory.GetCurrentDirectory(), relPath);
            string absBak = Path.Combine(Directory.GetCurrentDirectory(), BackupDir + "EnemyLeaf01_" + groups[g] + ".pre_visual04.bak");
            try { File.Copy(absAsset, absBak, true); }
            catch (Exception e) { report.Add("  " + groups[g] + " : BACKUP FAILED " + e.Message); }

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

        sb.AppendLine("=== VISUAL04 REFINEMENT - MESHES REWRITTEN IN PLACE ===");
        foreach (var r in report) sb.AppendLine(r);
        sb.AppendLine("  TOTAL tris=" + totalTri + " verts=" + totalVert +
                      "   (Visual03 total was tris=" + ExpectedTris + " -> " +
                      (totalTri == ExpectedTris ? "UNCHANGED" : "CHANGED") + ")");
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
        sb.AppendLine("  combined min(" + F(gmin.x) + "," + F(gmin.y) + "," + F(gmin.z) + ") max(" + F(gmax.x) + "," + F(gmax.y) + "," + F(gmax.z) + ")");
        sb.AppendLine("  height=" + F(gmax.y - gmin.y) + " width=" + F(gmax.x - gmin.x) + " depth=" + F(gmax.z - gmin.z));
        sb.AppendLine("  feetFloorOK=" + (gmin.y >= -0.001f));
        sb.AppendLine("  maxAbsX=" + F(Mathf.Max(Mathf.Abs(gmin.x), Mathf.Abs(gmax.x))) +
                      "  (capsule radius 0.40 - feet must stay inside, claws may overhang slightly)");
        sb.AppendLine("  maxZ=" + F(gmax.z) + " minZ=" + F(gmin.z));
        sb.AppendLine("  backInsideCapsuleX=" + (Mathf.Max(Mathf.Abs(gmin.x), Mathf.Abs(gmax.x)) <= 0.48f));
        sb.AppendLine();

        sb.AppendLine("=== MATERIALS (read only, must be unchanged) ===");
        string[] mats = new string[]
        {
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat",
            "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat",
            "Assets/Game/Materials/Enemy_GrayboxBody.mat",
            "Assets/Game/Materials/Enemy_GrayboxAccent.mat"
        };
        foreach (var mp in mats)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { sb.AppendLine("  MISSING " + mp); continue; }
            Color b = m.GetColor("_BaseColor");
            Color e = m.GetColor("_EmissionColor");
            sb.AppendLine("  " + m.name.PadRight(26) + " base(" + F(b.r) + "," + F(b.g) + "," + F(b.b) + ")" +
                          " emiss(" + F(e.r) + "," + F(e.g) + "," + F(e.b) + ") luma=" + F(0.2126f * e.r + 0.7152f * e.g + 0.0722f * e.b) +
                          " _EMISSION=" + (m.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF") +
                          " smooth=" + F(m.GetFloat("_Smoothness")));
        }
        sb.AppendLine();

        sb.AppendLine("=== GAMEPLAY ROOT (read only, must be unchanged) ===");
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) sb.AppendLine("  MISSING " + PrefabPath);
        else
        {
            var comps = prefab.GetComponents<Component>();
            sb.AppendLine("  root components: " + comps.Length);
            foreach (var c in comps) sb.AppendLine("    " + (c == null ? "<missing>" : c.GetType().Name));

            CapsuleCollider cap = prefab.GetComponent<CapsuleCollider>();
            if (cap != null) sb.AppendLine("  CapsuleCollider radius=" + F(cap.radius) + " height=" + F(cap.height) +
                                           " center=" + V(cap.center) + " direction=" + cap.direction + " isTrigger=" + cap.isTrigger);
            else sb.AppendLine("  CapsuleCollider MISSING");

            NavMeshAgent agent = prefab.GetComponent<NavMeshAgent>();
            if (agent != null) sb.AppendLine("  NavMeshAgent speed=" + F(agent.speed) + " accel=" + F(agent.acceleration) +
                                             " radius=" + F(agent.radius) + " height=" + F(agent.height) +
                                             " stopDist=" + F(agent.stoppingDistance) + " angularSpeed=" + F(agent.angularSpeed));
            else sb.AppendLine("  NavMeshAgent MISSING");

            Rigidbody[] rbs = prefab.GetComponentsInChildren<Rigidbody>(true);
            sb.AppendLine("  rigidbodies=" + rbs.Length);

            Transform visual = prefab.transform.Find("Visual");
            if (visual == null) sb.AppendLine("  Visual child MISSING");
            else
            {
                int kids = 0, rends = 0, colls = 0, scripts = 0;
                var matPaths = new List<string>();
                foreach (Transform t in visual.GetComponentsInChildren<Transform>(true))
                {
                    if (t == visual) continue;
                    kids++;
                    colls += t.GetComponents<Collider>().Length;
                    foreach (var mb in t.GetComponents<MonoBehaviour>()) if (mb != null) scripts++;
                }
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                {
                    rends++;
                    foreach (var mm in r.sharedMaterials)
                        if (mm != null) { string p = AssetDatabase.GetAssetPath(mm); if (!matPaths.Contains(p)) matPaths.Add(p); }
                }
                sb.AppendLine("  Visual: children=" + kids + " renderers=" + rends + " colliders=" + colls +
                              " monoBehaviours=" + scripts + " materials=" + matPaths.Count);
                foreach (var p in matPaths) sb.AppendLine("    " + p);
            }

            // EnemyConfig values, read through serialization so the protected numbers are on record
            foreach (var mb in prefab.GetComponents<MonoBehaviour>())
            {
                if (mb == null || mb.GetType().Name != "EnemyController") continue;
                var so = new SerializedObject(mb);
                SerializedProperty sp = so.GetIterator();
                while (sp.NextVisible(true))
                {
                    if (sp.propertyType != SerializedPropertyType.ObjectReference) continue;
                    if (sp.objectReferenceValue == null) continue;
                    if (sp.name.IndexOf("config", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    sb.AppendLine("  EnemyController." + sp.name + " -> " + AssetDatabase.GetAssetPath(sp.objectReferenceValue));
                    var cfgSo = new SerializedObject(sp.objectReferenceValue);
                    SerializedProperty cp = cfgSo.GetIterator();
                    bool enter = true;
                    while (cp.NextVisible(enter))
                    {
                        enter = false;
                        if (cp.depth > 0) continue;
                        switch (cp.propertyType)
                        {
                            case SerializedPropertyType.Float:
                                sb.AppendLine("    " + cp.name + " = " + cp.floatValue.ToString("0.####", CultureInfo.InvariantCulture));
                                break;
                            case SerializedPropertyType.Integer:
                                sb.AppendLine("    " + cp.name + " = " + cp.intValue);
                                break;
                            case SerializedPropertyType.Boolean:
                                sb.AppendLine("    " + cp.name + " = " + cp.boolValue);
                                break;
                            case SerializedPropertyType.String:
                                sb.AppendLine("    " + cp.name + " = \"" + cp.stringValue + "\"");
                                break;
                        }
                    }
                }
            }
        }

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[RefineEnemyVisual04] done");
        return sb.ToString();
    }
}
