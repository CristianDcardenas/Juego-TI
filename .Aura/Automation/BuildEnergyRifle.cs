using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Phase 7 — Level01/02 player weapon VISUAL pass.
//
// Replaces the 5-cube graybox rifle inside Player.prefab with a procedurally generated stylized
// futuristic energy rifle. Gameplay is untouched: no script in the protected list is edited, the
// WeaponRoot transform is unchanged, and HitscanWeapon keeps firing from the camera centre.
//
// Two mesh assets (so the emissive parts can be pulsed separately), 2 renderers, 4 materials
// (+1 muzzle flash material), ~1500 triangles.
public static class BuildEnergyRifle
{
    const string MeshDir = "Assets/Game/Models/Weapon/";
    const string MatDir = "Assets/Game/Materials/Weapon/";
    const string PrefabPath = "Assets/Game/Prefabs/Player/Player.prefab";
    const string Out = ".Aura/Automation/BuildEnergyRifle.txt";
    const string BackupDir = ".Aura/Automation/Backup/";

    // material slots
    const int DARK = 0;   // near-black metal
    const int MID = 1;    // lighter panel metal
    const int GRIP = 2;   // rubberised grip

    static string F(float v) { return v.ToString("0.####", CultureInfo.InvariantCulture); }
    static Vector3 P(float x, float y, float z) { return new Vector3(x, y, z); }
    static Vector2 V2(float x, float y) { return new Vector2(x, y); }

    // ------------------------------------------------------------------ polygon cross sections
    static Vector2[] Chamfer(float w, float h, float c)
    {
        float x = w * 0.5f, y = h * 0.5f;
        return new Vector2[]
        {
            V2(-x + c, -y), V2(x - c, -y), V2(x, -y + c), V2(x, y - c),
            V2(x - c, y), V2(-x + c, y), V2(-x, y - c), V2(-x, -y + c)
        };
    }

    static Vector2[] NGon(int sides, float phaseDeg)
    {
        var p = new Vector2[sides];
        float ph = phaseDeg * Mathf.Deg2Rad;
        for (int i = 0; i < sides; i++)
        {
            float a = ph + (Mathf.PI * 2f * i) / sides;
            p[i] = V2(Mathf.Cos(a), Mathf.Sin(a));
        }
        return p;
    }

    // ------------------------------------------------------------------ sweep mesh builder
    class Wpn
    {
        public List<Vector3> v = new List<Vector3>();
        public List<Vector3> n = new List<Vector3>();
        public List<Vector2> uv = new List<Vector2>();
        public List<int>[] sub;

        public Wpn(int subCount)
        {
            sub = new List<int>[subCount];
            for (int i = 0; i < subCount; i++) sub[i] = new List<int>();
        }

        void Tri(int m, Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
        {
            Vector3 nn = Vector3.Cross(b - a, c - a);
            if (nn.sqrMagnitude < 1e-12f) return;
            Vector3 cen = (a + b + c) / 3f;
            if (Vector3.Dot(nn, cen - inside) < 0f) { Vector3 t = b; b = c; c = t; nn = -nn; }
            nn.Normalize();
            int i0 = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(nn); n.Add(nn); n.Add(nn);
            uv.Add(Vector2.zero); uv.Add(Vector2.zero); uv.Add(Vector2.zero);
            sub[m].Add(i0); sub[m].Add(i0 + 1); sub[m].Add(i0 + 2);
        }

        /// Sweeps a convex/star-shaped polygon along a ring path.
        /// frame == identity  -> cross-section lies in the weapon's XY plane, sections walk along Z.
        /// frame == flat      -> cross-section lies in the weapon's XZ plane (grips).
        public void Sweep(int m, Vector2[] poly, Vector3[] centers, Vector2[] scales, Quaternion frame,
                          bool capStart, bool capEnd)
        {
            int K = poly.Length;
            var rings = new Vector3[centers.Length][];
            for (int i = 0; i < centers.Length; i++)
            {
                rings[i] = new Vector3[K];
                for (int j = 0; j < K; j++)
                {
                    Vector3 local = new Vector3(poly[j].x * scales[i].x, poly[j].y * scales[i].y, 0f);
                    rings[i][j] = centers[i] + frame * local;
                }
            }

            for (int i = 0; i + 1 < centers.Length; i++)
            {
                Vector3 inside = (centers[i] + centers[i + 1]) * 0.5f;
                for (int j = 0; j < K; j++)
                {
                    int j2 = (j + 1) % K;
                    Vector3 a = rings[i][j], b = rings[i][j2], c = rings[i + 1][j2], d = rings[i + 1][j];
                    Tri(m, a, b, c, inside);
                    Tri(m, a, c, d, inside);
                }
            }

            if (capStart && centers.Length > 1)
            {
                Vector3 inside = centers[1];
                for (int j = 0; j < K; j++)
                {
                    int j2 = (j + 1) % K;
                    Tri(m, centers[0], rings[0][j], rings[0][j2], inside);
                }
            }
            if (capEnd && centers.Length > 1)
            {
                int last = centers.Length - 1;
                Vector3 inside = centers[last - 1];
                for (int j = 0; j < K; j++)
                {
                    int j2 = (j + 1) % K;
                    Tri(m, centers[last], rings[last][j], rings[last][j2], inside);
                }
            }
        }

        public Mesh Build(string name, int subCount)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            mesh.subMeshCount = subCount;
            for (int i = 0; i < subCount; i++) mesh.SetTriangles(sub[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    static readonly Quaternion Flat = Quaternion.Euler(90f, 0f, 0f);

    // ------------------------------------------------------------------ BODY MESH
    // submeshes: 0 dark, 1 mid, 2 grip
    static Wpn BuildBody(List<string> report)
    {
        var w = new Wpn(3);
        var ch = Chamfer(1f, 1f, 0.26f);
        var chNarrow = Chamfer(1f, 1f, 0.32f);
        var chThin = Chamfer(1f, 1f, 0.22f);

        int before;

        // --- receiver (main body): 6 rings, chamfered, heaviest at the centre-rear
        before = w.v.Count;
        w.Sweep(DARK, ch, new Vector3[] { P(0, 0, -0.200f), P(0, 0, -0.140f), P(0, 0, -0.070f), P(0, 0, 0.000f), P(0, 0, 0.045f), P(0, 0, 0.070f) },
                new Vector2[] { V2(0.056f, 0.088f), V2(0.078f, 0.112f), V2(0.086f, 0.120f), V2(0.084f, 0.116f), V2(0.070f, 0.098f), V2(0.058f, 0.086f) },
                Quaternion.identity, true, true);
        report.Add("  receiver        " + (w.v.Count - before) / 3 * 1 + " tris");

        // --- upper receiver rail
        before = w.v.Count;
        w.Sweep(MID, chNarrow, new Vector3[] { P(0, 0.056f, -0.190f), P(0, 0.062f, -0.120f), P(0, 0.064f, -0.040f), P(0, 0.058f, 0.020f) },
                new Vector2[] { V2(0.044f, 0.022f), V2(0.052f, 0.028f), V2(0.054f, 0.030f), V2(0.048f, 0.026f) },
                Quaternion.identity, true, true);
        report.Add("  upper rail      " + (w.v.Count - before) / 3 + " tris");

        // --- lower receiver housing
        before = w.v.Count;
        w.Sweep(DARK, ch, new Vector3[] { P(0, -0.068f, -0.155f), P(0, -0.074f, -0.070f), P(0, -0.070f, 0.000f), P(0, -0.066f, 0.030f) },
                new Vector2[] { V2(0.060f, 0.040f), V2(0.070f, 0.048f), V2(0.062f, 0.040f), V2(0.050f, 0.032f) },
                Quaternion.identity, true, true);
        report.Add("  lower housing   " + (w.v.Count - before) / 3 + " tris");

        // --- left armour panel (the side the FPS camera sees)
        before = w.v.Count;
        w.Sweep(MID, chThin, new Vector3[] { P(-0.042f, 0.002f, -0.170f), P(-0.047f, 0.006f, -0.080f), P(-0.045f, 0.002f, 0.010f), P(-0.038f, -0.002f, 0.060f) },
                new Vector2[] { V2(0.016f, 0.066f), V2(0.018f, 0.088f), V2(0.016f, 0.072f), V2(0.012f, 0.052f) },
                Quaternion.identity, true, true);
        report.Add("  left panel      " + (w.v.Count - before) / 3 + " tris");

        // --- right armour panel
        before = w.v.Count;
        w.Sweep(DARK, chThin, new Vector3[] { P(0.042f, 0.000f, -0.160f), P(0.045f, 0.002f, -0.070f), P(0.040f, -0.002f, 0.020f) },
                new Vector2[] { V2(0.014f, 0.058f), V2(0.016f, 0.076f), V2(0.012f, 0.056f) },
                Quaternion.identity, true, true);
        report.Add("  right panel     " + (w.v.Count - before) / 3 + " tris");

        // --- energy-core bottom tray
        before = w.v.Count;
        w.Sweep(DARK, ch, new Vector3[] { P(0, -0.028f, 0.055f), P(0, -0.032f, 0.150f), P(0, -0.028f, 0.245f), P(0, -0.024f, 0.285f) },
                new Vector2[] { V2(0.066f, 0.028f), V2(0.076f, 0.032f), V2(0.064f, 0.026f), V2(0.050f, 0.020f) },
                Quaternion.identity, true, true);
        report.Add("  core tray       " + (w.v.Count - before) / 3 + " tris");

        // --- energy-core top rail
        before = w.v.Count;
        w.Sweep(MID, chNarrow, new Vector3[] { P(0, 0.052f, 0.080f), P(0, 0.056f, 0.170f), P(0, 0.050f, 0.270f) },
                new Vector2[] { V2(0.042f, 0.018f), V2(0.046f, 0.022f), V2(0.036f, 0.016f) },
                Quaternion.identity, true, true);
        report.Add("  core top rail   " + (w.v.Count - before) / 3 + " tris");

        // --- three dark collars framing the exposed energy tube
        float[] cz = { 0.058f, 0.160f, 0.262f };
        for (int i = 0; i < cz.Length; i++)
        {
            before = w.v.Count;
            w.Sweep(DARK, ch, new Vector3[] { P(0, 0.012f, cz[i]), P(0, 0.012f, cz[i] + 0.014f) },
                    new Vector2[] { V2(0.062f, 0.062f), V2(0.062f, 0.062f) },
                    Quaternion.identity, true, true);
            report.Add("  collar " + i + "        " + (w.v.Count - before) / 3 + " tris");
        }

        // --- barrel
        before = w.v.Count;
        w.Sweep(DARK, chNarrow, new Vector3[] { P(0, 0.012f, 0.276f), P(0, 0.012f, 0.330f), P(0, 0.012f, 0.390f), P(0, 0.012f, 0.430f), P(0, 0.012f, 0.448f) },
                new Vector2[] { V2(0.052f, 0.052f), V2(0.046f, 0.046f), V2(0.040f, 0.040f), V2(0.038f, 0.038f), V2(0.044f, 0.044f) },
                Quaternion.identity, true, true);
        report.Add("  barrel          " + (w.v.Count - before) / 3 + " tris");

        // --- muzzle crown (open at the front so the glow reads)
        before = w.v.Count;
        w.Sweep(MID, chNarrow, new Vector3[] { P(0, 0.012f, 0.448f), P(0, 0.012f, 0.472f), P(0, 0.012f, 0.486f) },
                new Vector2[] { V2(0.050f, 0.050f), V2(0.056f, 0.056f), V2(0.046f, 0.046f) },
                Quaternion.identity, true, false);
        report.Add("  muzzle crown    " + (w.v.Count - before) / 3 + " tris");

        // --- two muzzle prongs
        for (int s = 0; s < 2; s++)
        {
            before = w.v.Count;
            float sx = s == 0 ? -1f : 1f;
            w.Sweep(DARK, chThin, new Vector3[] { P(0.031f * sx, 0.012f, 0.455f), P(0.031f * sx, 0.012f, 0.487f) },
                    new Vector2[] { V2(0.014f, 0.028f), V2(0.010f, 0.020f) },
                    Quaternion.identity, true, true);
            report.Add("  muzzle prong " + s + "  " + (w.v.Count - before) / 3 + " tris");
        }

        // --- foregrip (angled down-forward)
        before = w.v.Count;
        w.Sweep(GRIP, Chamfer(1f, 1f, 0.30f), new Vector3[] { P(0, -0.048f, 0.152f), P(0, -0.108f, 0.174f), P(0, -0.156f, 0.190f) },
                new Vector2[] { V2(0.030f, 0.038f), V2(0.032f, 0.042f), V2(0.026f, 0.032f) },
                Flat, true, true);
        report.Add("  foregrip        " + (w.v.Count - before) / 3 + " tris");

        // --- pistol grip (raked back ~17 deg)
        before = w.v.Count;
        w.Sweep(GRIP, Chamfer(1f, 1f, 0.30f), new Vector3[] { P(0, -0.072f, -0.048f), P(0, -0.128f, -0.064f), P(0, -0.190f, -0.082f) },
                new Vector2[] { V2(0.032f, 0.046f), V2(0.034f, 0.052f), V2(0.030f, 0.044f) },
                Flat, true, true);
        report.Add("  pistol grip     " + (w.v.Count - before) / 3 + " tris");

        // --- lower front block, gives the receiver real mass
        before = w.v.Count;
        w.Sweep(MID, chThin, new Vector3[] { P(0, -0.060f, 0.062f), P(0, -0.064f, 0.115f), P(0, -0.058f, 0.145f) },
                new Vector2[] { V2(0.058f, 0.030f), V2(0.062f, 0.036f), V2(0.048f, 0.024f) },
                Quaternion.identity, true, true);
        report.Add("  front block     " + (w.v.Count - before) / 3 + " tris");

        // --- trigger block in front of the grip
        before = w.v.Count;
        w.Sweep(DARK, chThin, new Vector3[] { P(0, -0.096f, -0.034f), P(0, -0.098f, 0.004f) },
                new Vector2[] { V2(0.030f, 0.020f), V2(0.026f, 0.016f) },
                Quaternion.identity, true, true);
        report.Add("  trigger block   " + (w.v.Count - before) / 3 + " tris");

        // --- stock: top strut, bottom strut, rear plate -> open cutout between them
        before = w.v.Count;
        w.Sweep(DARK, ch, new Vector3[] { P(0, 0.050f, -0.330f), P(0, 0.052f, -0.260f), P(0, 0.048f, -0.190f), P(0, 0.046f, -0.170f) },
                new Vector2[] { V2(0.048f, 0.028f), V2(0.054f, 0.032f), V2(0.056f, 0.034f), V2(0.052f, 0.032f) },
                Quaternion.identity, true, true);
        report.Add("  stock top       " + (w.v.Count - before) / 3 + " tris");

        before = w.v.Count;
        w.Sweep(DARK, ch, new Vector3[] { P(0, -0.028f, -0.310f), P(0, -0.034f, -0.240f), P(0, -0.038f, -0.180f) },
                new Vector2[] { V2(0.044f, 0.024f), V2(0.050f, 0.028f), V2(0.054f, 0.032f) },
                Quaternion.identity, true, true);
        report.Add("  stock bottom    " + (w.v.Count - before) / 3 + " tris");

        before = w.v.Count;
        w.Sweep(MID, chNarrow, new Vector3[] { P(0, 0.010f, -0.340f), P(0, 0.010f, -0.318f) },
                new Vector2[] { V2(0.050f, 0.096f), V2(0.054f, 0.100f) },
                Quaternion.identity, true, true);
        report.Add("  stock rear      " + (w.v.Count - before) / 3 + " tris");

        before = w.v.Count;
        w.Sweep(MID, chNarrow, new Vector3[] { P(0, 0.070f, -0.300f), P(0, 0.068f, -0.210f) },
                new Vector2[] { V2(0.038f, 0.014f), V2(0.042f, 0.016f) },
                Quaternion.identity, true, true);
        report.Add("  stock comb      " + (w.v.Count - before) / 3 + " tris");

        // --- reflex sight: base + two posts + top bridge (open window)
        before = w.v.Count;
        w.Sweep(MID, chNarrow, new Vector3[] { P(0, 0.072f, -0.010f), P(0, 0.075f, 0.014f), P(0, 0.070f, 0.098f) },
                new Vector2[] { V2(0.050f, 0.020f), V2(0.054f, 0.022f), V2(0.048f, 0.018f) },
                Quaternion.identity, true, true);
        report.Add("  sight base      " + (w.v.Count - before) / 3 + " tris");

        for (int s = 0; s < 2; s++)
        {
            before = w.v.Count;
            float sx = s == 0 ? -1f : 1f;
            w.Sweep(DARK, chThin, new Vector3[] { P(0.029f * sx, 0.100f, 0.028f), P(0.029f * sx, 0.100f, 0.080f) },
                    new Vector2[] { V2(0.014f, 0.052f), V2(0.012f, 0.050f) },
                    Quaternion.identity, true, true);
            report.Add("  sight post " + s + "    " + (w.v.Count - before) / 3 + " tris");
        }

        before = w.v.Count;
        w.Sweep(DARK, chThin, new Vector3[] { P(0, 0.128f, 0.028f), P(0, 0.126f, 0.080f) },
                new Vector2[] { V2(0.072f, 0.012f), V2(0.068f, 0.012f) },
                Quaternion.identity, true, true);
        report.Add("  sight bridge    " + (w.v.Count - before) / 3 + " tris");

        // --- two raised panel seams on the top rail
        for (int s = 0; s < 2; s++)
        {
            before = w.v.Count;
            float z0 = s == 0 ? -0.150f : -0.062f;
            w.Sweep(MID, chThin, new Vector3[] { P(0, 0.081f, z0), P(0, 0.080f, z0 + 0.048f) },
                    new Vector2[] { V2(0.036f, 0.008f), V2(0.034f, 0.007f) },
                    Quaternion.identity, true, true);
            report.Add("  seam " + s + "          " + (w.v.Count - before) / 3 + " tris");
        }

        return w;
    }

    // ------------------------------------------------------------------ ENERGY MESH
    static Wpn BuildEnergy(List<string> report)
    {
        var w = new Wpn(1);
        var coreN = NGon(10, 18f);
        var ch = Chamfer(1f, 1f, 0.30f);
        int before;

        // --- exposed energy core tube
        before = w.v.Count;
        w.Sweep(0, coreN, new Vector3[] { P(0, 0.012f, 0.062f), P(0, 0.012f, 0.100f), P(0, 0.012f, 0.160f), P(0, 0.012f, 0.220f), P(0, 0.012f, 0.270f) },
                new Vector2[] { V2(0.044f, 0.044f), V2(0.052f, 0.052f), V2(0.054f, 0.054f), V2(0.052f, 0.052f), V2(0.044f, 0.044f) },
                Quaternion.identity, true, true);
        report.Add("  core tube       " + (w.v.Count - before) / 3 + " tris");

        // --- muzzle energy insert
        before = w.v.Count;
        w.Sweep(0, coreN, new Vector3[] { P(0, 0.012f, 0.450f), P(0, 0.012f, 0.464f) },
                new Vector2[] { V2(0.030f, 0.030f), V2(0.032f, 0.032f) },
                Quaternion.identity, true, true);
        report.Add("  muzzle insert   " + (w.v.Count - before) / 3 + " tris");

        // --- energy strips
        before = w.v.Count;
        w.Sweep(0, ch, new Vector3[] { P(-0.056f, 0.022f, -0.150f), P(-0.056f, 0.024f, -0.020f) },
                new Vector2[] { V2(0.008f, 0.012f), V2(0.008f, 0.012f) },
                Quaternion.identity, true, true);
        report.Add("  strip left      " + (w.v.Count - before) / 3 + " tris");

        before = w.v.Count;
        w.Sweep(0, ch, new Vector3[] { P(0.052f, 0.020f, -0.130f), P(0.052f, 0.020f, -0.030f) },
                new Vector2[] { V2(0.008f, 0.010f), V2(0.008f, 0.010f) },
                Quaternion.identity, true, true);
        report.Add("  strip right     " + (w.v.Count - before) / 3 + " tris");

        before = w.v.Count;
        w.Sweep(0, ch, new Vector3[] { P(0, 0.082f, -0.100f), P(0, 0.082f, -0.060f) },
                new Vector2[] { V2(0.024f, 0.008f), V2(0.022f, 0.008f) },
                Quaternion.identity, true, true);
        report.Add("  strip top       " + (w.v.Count - before) / 3 + " tris");

        before = w.v.Count;
        w.Sweep(0, ch, new Vector3[] { P(-0.028f, 0.056f, -0.290f), P(-0.028f, 0.056f, -0.200f) },
                new Vector2[] { V2(0.008f, 0.012f), V2(0.008f, 0.012f) },
                Quaternion.identity, true, true);
        report.Add("  strip stock     " + (w.v.Count - before) / 3 + " tris");

        before = w.v.Count;
        w.Sweep(0, ch, new Vector3[] { P(-0.026f, 0.012f, 0.300f), P(-0.026f, 0.012f, 0.390f) },
                new Vector2[] { V2(0.008f, 0.010f), V2(0.008f, 0.010f) },
                Quaternion.identity, true, true);
        report.Add("  strip barrel    " + (w.v.Count - before) / 3 + " tris");

        // --- sight reticle bar
        before = w.v.Count;
        w.Sweep(0, ch, new Vector3[] { P(0, 0.100f, 0.046f), P(0, 0.100f, 0.052f) },
                new Vector2[] { V2(0.020f, 0.007f), V2(0.018f, 0.006f) },
                Quaternion.identity, true, true);
        report.Add("  reticle         " + (w.v.Count - before) / 3 + " tris");

        return w;
    }

    // ------------------------------------------------------------------ materials
    static Material MakeMat(string name, Color baseColor, float metallic, float smoothness,
                            Color emission, bool emissive)
    {
        string path = MatDir + name + ".mat";
        Shader sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh == null) sh = Shader.Find("Standard");
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(sh);
            AssetDatabase.CreateAsset(m, path);
        }
        else if (m.shader != sh) m.shader = sh;

        m.SetColor("_BaseColor", baseColor);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        m.SetColor("_EmissionColor", emission);
        if (emissive) m.EnableKeyword("_EMISSION");
        else { m.DisableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black); }
        EditorUtility.SetDirty(m);
        return m;
    }

    // ------------------------------------------------------------------ main
    public static string Execute()
    {
        var sb = new StringBuilder();
        var report = new List<string>();
        Directory.CreateDirectory(BackupDir);
        Directory.CreateDirectory(MeshDir);
        Directory.CreateDirectory(MatDir);

        // ---------- backup the current prefab
        string absPrefab = Path.Combine(Directory.GetCurrentDirectory(), PrefabPath);
        try { File.Copy(absPrefab, Path.Combine(Directory.GetCurrentDirectory(), BackupDir + "Player.pre_weaponrifle.prefab"), true); }
        catch (Exception e) { sb.AppendLine("prefab backup failed: " + e.Message); }

        // ---------- meshes
        Wpn body = BuildBody(report);
        Mesh bodyMesh = body.Build("EnergyRifle01_Body", 3);
        string bodyPath = MeshDir + "EnergyRifle01_Body.asset";
        Mesh existingBody = AssetDatabase.LoadAssetAtPath<Mesh>(bodyPath);
        if (existingBody != null) { existingBody.Clear(); EditorUtility.CopySerialized(bodyMesh, existingBody); UnityEngine.Object.DestroyImmediate(bodyMesh); bodyMesh = existingBody; }
        else AssetDatabase.CreateAsset(bodyMesh, bodyPath);
        EditorUtility.SetDirty(bodyMesh);

        Wpn energy = BuildEnergy(report);
        Mesh energyMesh = energy.Build("EnergyRifle01_Energy", 1);
        string energyPath = MeshDir + "EnergyRifle01_Energy.asset";
        Mesh existingEnergy = AssetDatabase.LoadAssetAtPath<Mesh>(energyPath);
        if (existingEnergy != null) { existingEnergy.Clear(); EditorUtility.CopySerialized(energyMesh, existingEnergy); UnityEngine.Object.DestroyImmediate(energyMesh); energyMesh = existingEnergy; }
        else AssetDatabase.CreateAsset(energyMesh, energyPath);
        EditorUtility.SetDirty(energyMesh);

        AssetDatabase.SaveAssets();

        // ---------- materials
        Material darkMetal = MakeMat("Wpn_DarkMetal", new Color(0.045f, 0.048f, 0.056f), 0.85f, 0.62f, Color.black, false);
        Material midMetal = MakeMat("Wpn_MidMetal", new Color(0.118f, 0.124f, 0.140f), 0.90f, 0.68f, Color.black, false);
        Material grip = MakeMat("Wpn_DarkGrip", new Color(0.028f, 0.028f, 0.032f), 0.25f, 0.42f, Color.black, false);
        Material energyPurple = MakeMat("Wpn_EnergyPurple", new Color(0.085f, 0.020f, 0.155f), 0.30f, 0.55f,
                                       new Color(0.55f, 0.14f, 0.95f), true);
        Material flashMat = MakeMat("Wpn_MuzzleFlash", new Color(0.20f, 0.06f, 0.35f), 0.10f, 0.50f,
                                    new Color(0.85f, 0.30f, 1.0f), true);
        AssetDatabase.SaveAssets();

        // ---------- prefab surgery
        GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
        string err = null;
        try
        {
            Transform mainCam = contents.transform.Find("CameraRoot/MainCamera");
            if (mainCam == null) throw new Exception("CameraRoot/MainCamera not found");
            Transform weaponRoot = mainCam.Find("WeaponRoot");
            if (weaponRoot == null) throw new Exception("WeaponRoot not found");

            Transform oldRifle = weaponRoot.Find("RiflePlaceholder");
            Transform flash = oldRifle != null ? oldRifle.Find("MuzzleFlash") : null;

            // keep the existing MuzzleFlash GameObject (HitscanWeapon holds a reference to it)
            if (flash != null) flash.SetParent(weaponRoot, false);

            if (oldRifle != null)
            {
                for (int i = oldRifle.childCount - 1; i >= 0; i--)
                    UnityEngine.Object.DestroyImmediate(oldRifle.GetChild(i).gameObject);
                UnityEngine.Object.DestroyImmediate(oldRifle.gameObject);
            }

            // body renderer (3 material slots)
            Transform existing = weaponRoot.Find("EnergyRifle01_Body");
            if (existing != null) UnityEngine.Object.DestroyImmediate(existing.gameObject);
            var bodyGo = new GameObject("EnergyRifle01_Body");
            bodyGo.transform.SetParent(weaponRoot, false);
            bodyGo.AddComponent<MeshFilter>().sharedMesh = bodyMesh;
            var bodyR = bodyGo.AddComponent<MeshRenderer>();
            bodyR.sharedMaterials = new Material[] { darkMetal, midMetal, grip };
            bodyR.shadowCastingMode = ShadowCastingMode.Off;
            bodyR.receiveShadows = false;

            // energy renderer (pulsed when firing)
            Transform existingE = weaponRoot.Find("EnergyRifle01_Energy");
            if (existingE != null) UnityEngine.Object.DestroyImmediate(existingE.gameObject);
            var energyGo = new GameObject("EnergyRifle01_Energy");
            energyGo.transform.SetParent(weaponRoot, false);
            energyGo.AddComponent<MeshFilter>().sharedMesh = energyMesh;
            var energyR = energyGo.AddComponent<MeshRenderer>();
            energyR.sharedMaterials = new Material[] { energyPurple };
            energyR.shadowCastingMode = ShadowCastingMode.Off;
            energyR.receiveShadows = false;

            var pulse = energyGo.AddComponent<JuegoTI.Combat.WeaponEnergyPulse>();
            var pulseSo = new SerializedObject(pulse);
            pulseSo.FindProperty("restEmission").colorValue = new Color(0.55f, 0.14f, 0.95f);
            pulseSo.FindProperty("peakEmission").colorValue = new Color(1.30f, 0.52f, 2.10f);
            pulseSo.FindProperty("duration").floatValue = 0.09f;
            pulseSo.ApplyModifiedPropertiesWithoutUndo();

            // muzzle flash: keep the object, move it to the new muzzle tip, give it a purple flash
            if (flash != null)
            {
                flash.localPosition = new Vector3(0f, 0.012f, 0.472f);
                flash.localRotation = Quaternion.identity;
                flash.localScale = new Vector3(0.050f, 0.050f, 0.070f);
                var fr = flash.GetComponent<MeshRenderer>();
                if (fr != null)
                {
                    fr.sharedMaterials = new Material[] { flashMat };
                    fr.shadowCastingMode = ShadowCastingMode.Off;
                    fr.receiveShadows = false;
                }
                flash.SetSiblingIndex(2);
            }

            PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath);
        }
        catch (Exception e)
        {
            err = e.Message;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(contents);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // ---------- verification read-back
        GameObject check = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        var v1 = check != null ? check.GetComponentsInChildren<MeshRenderer>(true) : new MeshRenderer[0];
        int tris = 0, verts = 0;
        var matSet = new List<string>();
        foreach (var r in v1)
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                verts += mf.sharedMesh.vertexCount;
                for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += mf.sharedMesh.GetTriangles(s).Length / 3;
            }
            foreach (var m in r.sharedMaterials) if (m != null) matSet.Add(AssetDatabase.GetAssetPath(m));
        }

        sb.AppendLine("=== ENERGY RIFLE BUILT ===");
        sb.AppendLine("prefab edit: " + (err == null ? "OK" : "ERROR " + err));
        sb.AppendLine();
        sb.AppendLine("--- body mesh submesh triangles ---");
        foreach (var r in report) sb.AppendLine(r);
        sb.AppendLine();
        sb.AppendLine("body   mesh tris=" + (bodyMesh.vertexCount > 0 ? CountTris(bodyMesh) : 0) + " verts=" + bodyMesh.vertexCount + " submeshes=" + bodyMesh.subMeshCount);
        sb.AppendLine("energy mesh tris=" + CountTris(energyMesh) + " verts=" + energyMesh.vertexCount + " submeshes=" + energyMesh.subMeshCount);
        sb.AppendLine("combined tris=" + (CountTris(bodyMesh) + CountTris(energyMesh)));
        sb.AppendLine("bounds body   " + bodyMesh.bounds.min.ToString("F3") + " .. " + bodyMesh.bounds.max.ToString("F3") + "  size " + bodyMesh.bounds.size.ToString("F3"));
        sb.AppendLine();
        sb.AppendLine("--- prefab weapon renderers ---");
        sb.AppendLine("renderers(path) = " + v1.Length + "   total tris=" + tris + " verts=" + verts + "   materials=" + matSet.Count);
        foreach (var r in v1)
        {
            var mf = r.GetComponent<MeshFilter>();
            sb.AppendLine("  " + Path(r.transform) + "  mesh=" + (mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "null") +
                          " tris=" + (mf != null && mf.sharedMesh != null ? CountTris(mf.sharedMesh) : 0) +
                          " mats=" + r.sharedMaterials.Length + " shadows=" + r.shadowCastingMode +
                          " active=" + r.gameObject.activeSelf);
        }
        var hierarchy = new List<string>();
        BuildPaths(check.transform, "", hierarchy);
        sb.AppendLine();
        sb.AppendLine("--- weapon hierarchy ---");
        foreach (var p in hierarchy) sb.AppendLine("  " + p);

        sb.AppendLine();
        sb.AppendLine("--- materials ---");
        foreach (var mp in new string[] { MatDir + "Wpn_DarkMetal.mat", MatDir + "Wpn_MidMetal.mat", MatDir + "Wpn_DarkGrip.mat", MatDir + "Wpn_EnergyPurple.mat", MatDir + "Wpn_MuzzleFlash.mat" })
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { sb.AppendLine("  MISSING " + mp); continue; }
            Color b = m.GetColor("_BaseColor");
            Color e = m.GetColor("_EmissionColor");
            sb.AppendLine("  " + m.name.PadRight(18) + " shader=" + m.shader.name +
                          " base(" + F(b.r) + "," + F(b.g) + "," + F(b.b) + ")" +
                          " metal=" + F(m.GetFloat("_Metallic")) + " smooth=" + F(m.GetFloat("_Smoothness")) +
                          " emiss(" + F(e.r) + "," + F(e.g) + "," + F(e.b) + ") luma=" + F(0.2126f * e.r + 0.7152f * e.g + 0.0722f * e.b) +
                          " _EMISSION=" + (m.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF"));
        }

        File.WriteAllText(Out, sb.ToString());
        Debug.Log("[BuildEnergyRifle] " + (err == null ? "done" : "FAILED"));
        return sb.ToString();
    }

    static int CountTris(Mesh m)
    {
        int t = 0;
        for (int i = 0; i < m.subMeshCount; i++) t += m.GetTriangles(i).Length / 3;
        return t;
    }

    static string Path(Transform t)
    {
        var s = t.name;
        var p = t.parent;
        while (p != null) { s = p.name + "/" + s; p = p.parent; }
        return s;
    }

    static void BuildPaths(Transform t, string prefix, List<string> outList)
    {
        string here = prefix.Length == 0 ? t.name : prefix + "/" + t.name;
        var mr = t.GetComponent<MeshRenderer>();
        if (mr != null || t.name.StartsWith("Weapon") || t.name.StartsWith("Energy") || t.name.StartsWith("Muzzle"))
            outList.Add(here);
        for (int i = 0; i < t.childCount; i++) BuildPaths(t.GetChild(i), here, outList);
    }
}
