using System.Collections.Generic;
using System.IO;
using System.Text;
using JuegoTI.EditorTools;
using UnityEditor;
using UnityEngine;

// Phase 7 asset generator: every mesh, texture and material the visual polish uses, created from
// Unity primitives/procedural geometry only. Nothing is downloaded and no existing asset is mutated.
//
// Convention rule that keeps the scene rewiring safe: a replacement mesh for a renderer that currently
// holds a built-in primitive is built in THAT primitive's local space (Cube = 1x1x1 centred,
// Cylinder/Capsule = radius .5, y in [-1,1], Sphere = radius .5). All those renderers keep their exact
// authored transform, so world sizes - and therefore the gameplay colliders and the baked NavMesh -
// cannot shift. Meshes for brand-new props, and for the enemy/weapon rebuilds, are built to final size.
public static class Phase7AssetGen
{
    const string MeshFolder = "Assets/Game/Models/Phase7";
    const string TexFolder = "Assets/Game/Textures/Phase7";
    const string MatFolder = "Assets/Game/Materials/Phase7";

    public static string Execute()
    {
        var sb = new StringBuilder();
        Directory.CreateDirectory(MeshFolder);
        Directory.CreateDirectory(TexFolder);
        Directory.CreateDirectory(MatFolder);

        sb.AppendLine("--- MESHES ---");
        BuildMeshes(sb);
        BuildSwapMeshes(sb);
        AssetDatabase.SaveAssets();

        sb.AppendLine("--- TEXTURES ---");
        BuildTextures(sb);
        AssetDatabase.Refresh();

        sb.AppendLine("--- MATERIALS ---");
        BuildMaterials(sb);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        sb.AppendLine("RESULT: " + MeshCount() + " meshes, " + Count(TexFolder, "*.png") + " textures, " + Count(MatFolder, "*.mat") + " materials.");
        return sb.ToString();
    }

    static int MeshCount() { return AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder }).Length; }
    static int Count(string folder, string pattern)
    {
        return Directory.Exists(folder) ? Directory.GetFiles(folder, pattern).Length : 0;
    }

    // ------------------------------------------------------------------ meshes

    static void BuildMeshes(StringBuilder sb)
    {
        // ===== FOREST: unit-primitive replacements =========================

        // Twisted trunk replacing a Cylinder (y in [-1,1], radius .5) with 3 merged boughs.
        {
            var mb = new MeshBuilder();
            List<Vector3> spine = MeshGen.Spine(new Vector3(0, -1, 0), Vector3.up, 2f, 11, new Vector3(.20f, 0, .30f), 11, .10f);
            MeshGen.Tube(mb, spine, MeshGen.Radii(.5f, .085f, 11, .85f), 9, .55f, 11, .34f, true, true, 0f, 0f);
            for (int b = 0; b < 3; b++)
            {
                float t = .34f + b * .21f;
                Vector3 root = Vector3.Lerp(spine[3], spine[11], t);
                float ang = 40f + b * 118f;
                Vector3 dir = new Vector3(Mathf.Cos(ang * Mathf.Deg2Rad), 2.3f, Mathf.Sin(ang * Mathf.Deg2Rad)).normalized;
                List<Vector3> bs = MeshGen.Spine(root, dir, .62f - b * .07f, 5, dir * .12f, 31 + b, .06f);
                MeshGen.Tube(mb, bs, MeshGen.Radii(.105f, .022f, 5, 1f), 6, .55f, 31 + b, .26f, false, false, .03f, .01f);
            }
            Save(mb, "P7_Trunk_Twisted");
        }

        // Second trunk variant: stronger lean and a fork, same unit-cylinder convention.
        {
            var mb = new MeshBuilder();
            List<Vector3> spine = MeshGen.Spine(new Vector3(0, -1, 0), Vector3.up, 2f, 11, new Vector3(-.34f, 0, .16f), 57, .13f);
            MeshGen.Tube(mb, spine, MeshGen.Radii(.5f, .075f, 11, .8f), 9, .55f, 57, .40f, true, true, 0f, 0f);
            List<Vector3> fork = MeshGen.Spine(spine[8], new Vector3(.5f, 1f, .2f).normalized, .74f, 5, new Vector3(.16f, 0, -.06f), 58, .06f);
            MeshGen.Tube(mb, fork, MeshGen.Radii(.13f, .028f, 5, 1f), 6, .55f, 58, .28f, false, false, .04f, .012f);
            List<Vector3> arm = MeshGen.Spine(spine[6], new Vector3(-1f, .45f, .55f).normalized, .58f, 4, Vector3.zero, 59, .05f);
            MeshGen.Tube(mb, arm, MeshGen.Radii(.10f, .022f, 4, 1f), 6, .55f, 59, .26f, false, false, .03f, .01f);
            Save(mb, "P7_Trunk_Twisted_Lean");
        }

        // Dead branch limb replacing a Cylinder, with two twigs.
        {
            var mb = new MeshBuilder();
            List<Vector3> spine = MeshGen.Spine(new Vector3(0, -1, 0), Vector3.up, 2f, 6, new Vector3(.10f, 0, .07f), 71, .05f);
            MeshGen.Tube(mb, spine, MeshGen.Radii(.5f, .10f, 6, .9f), 7, .5f, 71, .30f, false, false, .06f, .02f);
            for (int i = 0; i < 2; i++)
            {
                Vector3 root = spine[3 + i * 2];
                Vector3 dir = new Vector3(i == 0 ? .8f : -.7f, .5f, i == 0 ? .35f : -.45f).normalized;
                List<Vector3> tw = MeshGen.Spine(root, dir, .42f, 3, Vector3.zero, 80 + i, .03f);
                MeshGen.Tube(mb, tw, MeshGen.Radii(.075f, .012f, 3, 1f), 5, .5f, 80 + i, .25f, false, false, .02f, .008f);
            }
            Save(mb, "P7_Limb_Dead");
        }

        // Canopy blob replacing GrayboxCanopy (bounds 1.90 x 1.00 x 1.95, centred).
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, Vector3.zero, .95f, .53f, 6, 11, .5f, 101, .52f, .60f, 1f, 1.02f);
            Save(mb, "P7_Canopy_Mass");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, Vector3.zero, 1f, .30f, 4, 11, .5f, 102, .55f, .80f, 1.05f, 1f);
            Save(mb, "P7_Canopy_Pad");
        }

        // Rock replacing GrayboxRock (bounds 1.10 x 1.00 x 1.00, centred).
        {
            var mb = new MeshBuilder();
            MeshGen.Rock(mb, Vector3.zero, .5f, 1, .8f, 111, .40f, new Vector3(1.10f, 1f, 1f));
            Save(mb, "P7_Rock_A");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Rock(mb, Vector3.zero, .5f, 1, .8f, 112, .52f, new Vector3(1.28f, 0.62f, 1.14f));
            Save(mb, "P7_Rock_B");
        }

        // Log along X, replacing a Cube used as fallen-trunk cover (keeps the authored scale/rotation).
        {
            var mb = new MeshBuilder();
            List<Vector3> spine = MeshGen.Spine(new Vector3(-.5f, 0, 0), Vector3.right, 1f, 7, new Vector3(0, 0, .06f), 121, .04f);
            MeshGen.Tube(mb, spine, MeshGen.Radii(.5f, .44f, 7, 1f), 9, .5f, 121, .22f, false, false, .07f, .05f);
            Save(mb, "P7_Log_X");
        }

        // ===== FOREST / RUINS: new props at final size =====================

        // Buttress root flare, base at y = 0, ~1.15 m across.
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(Vector3.zero, Vector3.up, .34f, 3, Vector3.zero, 131, .02f),
                MeshGen.Radii(.56f, .30f, 3, 1f), 9, .6f, 131, .30f, true, true, 0f, 0f);
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f + 17f;
                Vector3 dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), .40f, Mathf.Sin(a * Mathf.Deg2Rad)).normalized;
                List<Vector3> rs = MeshGen.Spine(new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * .30f, .02f, Mathf.Sin(a * Mathf.Deg2Rad) * .30f),
                    dir, .80f, 4, new Vector3(0, .10f, 0), 140 + i, .05f);
                MeshGen.Tube(mb, rs, MeshGen.Radii(.15f, .035f, 4, 1f), 5, .7f, 140 + i, .28f, true, false, .03f, .01f);
            }
            Save(mb, "P7_RootFlare");
        }

        // Thorn thicket: merged radiating tubes, ~2.2 m across, 1.4 m tall.
        {
            var mb = new MeshBuilder();
            for (int i = 0; i < 12; i++)
            {
                float a = i * 30f + 11f;
                float lean = .35f + .45f * ((i * 37) % 10) / 10f;
                Vector3 dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad), lean, Mathf.Sin(a * Mathf.Deg2Rad)).normalized;
                float len = 1.0f + .5f * ((i * 53) % 10) / 10f;
                List<Vector3> sp = MeshGen.Spine(Vector3.zero, dir, len, 4, new Vector3(0, .12f, 0), 151 + i, .08f);
                MeshGen.Tube(mb, sp, MeshGen.Radii(.055f, .010f, 4, 1f), 5, .9f, 151 + i, .35f, false, false, .02f, .006f);
            }
            MeshGen.Tube(mb, MeshGen.Spine(Vector3.zero, Vector3.up, 1.0f, 3, Vector3.zero, 199, .04f),
                MeshGen.Radii(.09f, .03f, 3, 1f), 6, .9f, 199, .35f, false, false, .02f, .006f);
            Save(mb, "P7_Bramble");
        }

        // Rock outcrop: four merged chunks, ~2.6 m across.
        {
            var mb = new MeshBuilder();
            MeshGen.Rock(mb, new Vector3(0, .34f, 0), .78f, 1, .8f, 201, .45f, new Vector3(1.25f, .95f, 1.15f));
            MeshGen.Rock(mb, new Vector3(.86f, .20f, .34f), .52f, 1, .8f, 202, .5f, new Vector3(1.1f, .8f, 1.05f));
            MeshGen.Rock(mb, new Vector3(-.72f, .18f, -.44f), .46f, 0, .8f, 203, .5f, new Vector3(1.1f, .75f, 1.1f));
            MeshGen.Rock(mb, new Vector3(-.25f, .82f, -.10f), .34f, 0, .8f, 204, .5f, Vector3.one);
            Save(mb, "P7_Outcrop");
        }

        // Ground variation patch: flat lumpy disc, ~2.0 m across, 6 cm thick.
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, new Vector3(0, .015f, 0), 1f, .035f, 2, 13, .55f, 211, .62f, .90f, 1f, .88f);
            Save(mb, "P7_GroundPatch");
        }

        // Irregular path flagstone.
        {
            var mb = new MeshBuilder();
            MeshGen.Slab(mb, new Vector3(0, 0, 0), new Vector3(1f, .06f, 1f), 1.4f, 221, .22f);
            Save(mb, "P7_PathFlag");
        }

        // Standing stone: rough tapered slab in unit-cube convention (y in [-.5,.5]).
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -.5f, 0), Vector3.up, 1f, 6, new Vector3(.06f, 0, .10f), 231, .03f),
                MeshGen.Radii(.5f, .33f, 6, 1f), 5, .7f, 231, .26f, true, false, .10f, .05f);
            Save(mb, "P7_StandingStone");
        }

        // Emissive rune glyph, ~0.42 m, three bars in a ritual mark.
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, .17f, 0), new Vector3(.34f, .045f, .035f), 1.6f);
            mb.Box(new Vector3(-.11f, .05f, 0), new Vector3(.045f, .30f, .035f), 1.6f);
            mb.Box(new Vector3(.11f, .05f, 0), new Vector3(.045f, .30f, .035f), 1.6f);
            mb.Box(new Vector3(0, -.15f, 0), new Vector3(.20f, .045f, .035f), 1.6f);
            Save(mb, "P7_RuneMark");
        }

        // Corruption crystal cluster, ~0.75 m tall.
        {
            var mb = new MeshBuilder();
            for (int i = 0; i < 7; i++)
            {
                float a = i * 51f;
                float len = .34f + .30f * ((i * 41) % 10) / 10f;
                Vector3 dir = new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * .34f, 1f, Mathf.Sin(a * Mathf.Deg2Rad) * .34f).normalized;
                List<Vector3> sp = MeshGen.Spine(new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * .12f, 0, Mathf.Sin(a * Mathf.Deg2Rad) * .12f), dir, len, 2, Vector3.zero, 241 + i, .02f);
                MeshGen.Tube(mb, sp, MeshGen.Radii(.075f, .006f, 2, 1.1f), 4, 1.1f, 241 + i, .12f, true, false, .05f, .01f);
            }
            Save(mb, "P7_CrystalCluster");
        }

        // Corruption vein: thin twisted tube along X, world length 1 m (stretch by transform).
        {
            var mb = new MeshBuilder();
            List<Vector3> sp = MeshGen.Spine(new Vector3(-.5f, 0, 0), Vector3.right, 1f, 10, new Vector3(0, 0, .09f), 251, .06f);
            MeshGen.Tube(mb, sp, MeshGen.Radii(.030f, .022f, 10, 1f), 5, 1.2f, 251, .30f, true, true, 0f, 0f);
            Save(mb, "P7_Vein");
        }

        // Distant silhouettes: cheap dark shapes for the horizon, no shadows, no colliders.
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(Vector3.zero, Vector3.up, 3.2f, 2, Vector3.zero, 261, .02f), MeshGen.Radii(.28f, .20f, 2, 1f), 5, .3f, 261, .1f, true, true, 0f, 0f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, 2.6f, 0), Vector3.up, 4.6f, 2, Vector3.zero, 262, .02f), MeshGen.Radii(2.6f, .30f, 2, 1f), 6, .12f, 262, .18f, false, true, .30f, .25f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, 6.9f, 0), Vector3.up, 3.6f, 2, Vector3.zero, 263, .02f), MeshGen.Radii(1.5f, .16f, 2, 1f), 6, .12f, 263, .2f, false, true, .35f, .3f);
            Save(mb, "P7_Distant_Tree_A");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(Vector3.zero, Vector3.up, 2.6f, 2, Vector3.zero, 271, .02f), MeshGen.Radii(.30f, .22f, 2, 1f), 5, .3f, 271, .1f, true, true, 0f, 0f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, 2.1f, 0), Vector3.up, 3.4f, 2, Vector3.zero, 272, .02f), MeshGen.Radii(3.0f, .5f, 2, 1f), 7, .1f, 272, .3f, false, true, .45f, .4f);
            Save(mb, "P7_Distant_Tree_B");
        }

        // Forest bank: long rough ridge used as the visual treeline base (world 60 x 6 x 1).
        {
            var mb = new MeshBuilder();
            for (int i = 0; i < 11; i++)
            {
                float x = -30f + i * 6f;
                float h = 2.6f + 2.4f * Noise01(281, i * .7f, 0f);
                MeshGen.Slab(mb, new Vector3(x, h * .5f, 0), new Vector3(6.6f, h, 1.6f), .35f, 281 + i, .18f);
            }
            Save(mb, "P7_Bank");
        }

        // Rough boundary wall cap replacing a Cube: box whose top edge is broken (visual stays inside
        // the authored BoxCollider, so the barrier is unchanged).
        {
            var mb = new MeshBuilder();
            for (int i = 0; i < 5; i++)
            {
                float x0 = -.5f + i * .2f, x1 = x0 + .2f;
                float top = .40f + .10f * Noise01(291, i * 1.3f, 0f);
                Vector3 a = new Vector3(x0, -.5f, -.5f), b = new Vector3(x1, -.5f, -.5f), c = new Vector3(x1, top, -.5f), d = new Vector3(x0, top, -.5f);
                Vector3 e = new Vector3(x0, -.5f, .5f), f = new Vector3(x1, -.5f, .5f), g = new Vector3(x1, top, .5f), h2 = new Vector3(x0, top, .5f);
                mb.Quad(a, d, c, b, Vector3.back, .5f);
                mb.Quad(e, f, g, h2, Vector3.forward, .5f);
                mb.Quad(a, b, f, e, Vector3.down, .5f);
                mb.Quad(d, h2, g, c, Vector3.up, .5f);
                mb.Quad(a, e, h2, d, Vector3.left, .5f);
                mb.Quad(b, c, g, f, Vector3.right, .5f);
            }
            Save(mb, "P7_Wall_Rough");
        }

        // ===== RUINS: unit-primitive replacements ==========================

        // Fluted/eroded column shaft replacing a Cylinder (radius .5, y in [-1,1]) with entasis.
        {
            var mb = new MeshBuilder();
            var r = new List<float>();
            for (int i = 0; i <= 12; i++)
            {
                float t = (float)i / 12;
                r.Add(.5f - .05f * Mathf.Abs(t - .5f) * 2f - .035f * t);
            }
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -1, 0), Vector3.up, 2f, 12, new Vector3(0, 0, 0), 301, .012f),
                r, 14, .7f, 301, .10f, true, true, 0f, 0f);
            Save(mb, "P7_Column_Shaft");
        }

        // Broken column: same convention, jagged crown.
        {
            var mb = new MeshBuilder();
            var r = new List<float>();
            for (int i = 0; i <= 8; i++) r.Add(.5f - .04f * i / 8f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -1, 0), Vector3.up, 2f, 8, new Vector3(.03f, 0, 0), 311, .015f),
                r, 12, .7f, 311, .12f, true, false, .16f, .05f);
            Save(mb, "P7_Column_Broken");
        }

        // Fallen column drum, unit-cylinder convention so it can be scaled flat.
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -1, 0), Vector3.up, 2f, 4, new Vector3(0, 0, .04f), 321, .02f),
                MeshGen.Radii(.5f, .48f, 4, 1f), 12, .7f, 321, .14f, true, false, .09f, .04f);
            Save(mb, "P7_Column_Drum");
        }

        // Moulded plinth and capital replacing Cubes (1x1x1 centred).
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, -.33f, 0), new Vector3(1f, .34f, 1f), .8f);
            mb.Box(new Vector3(0, -.05f, 0), new Vector3(.84f, .22f, .84f), .8f);
            mb.Box(new Vector3(0, .28f, 0), new Vector3(.74f, .44f, .74f), .8f);
            Save(mb, "P7_PillarBase");
        }
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, -.28f, 0), new Vector3(.74f, .44f, .74f), .8f);
            mb.Box(new Vector3(0, .06f, 0), new Vector3(.9f, .24f, .9f), .8f);
            mb.Box(new Vector3(0, .36f, 0), new Vector3(1f, .30f, 1f), .8f);
            Save(mb, "P7_Capital");
        }

        // Irregular slab / lintel / obelisk, all unit-cube convention.
        {
            var mb = new MeshBuilder();
            MeshGen.Slab(mb, Vector3.zero, Vector3.one, .6f, 331, .14f);
            Save(mb, "P7_Slab");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -.5f, 0), Vector3.up, 1f, 5, new Vector3(.04f, 0, .03f), 341, .02f),
                MeshGen.Radii(.42f, .30f, 5, 1f), 4, .9f, 341, .16f, true, false, .07f, .03f);
            Save(mb, "P7_Obelisk");
        }

        // Rune slab: unit-cube convention, a recessed panel on +Z for a RuneMark to sit in.
        {
            var mb = new MeshBuilder();
            MeshGen.Slab(mb, Vector3.zero, new Vector3(1f, 1f, .30f), .7f, 351, .07f);
            mb.Box(new Vector3(0, 0, -.18f), new Vector3(.66f, .70f, .10f), 1.2f);
            Save(mb, "P7_RuneSlab_Base");
        }

        // ===== RUINS / PORTAL: new props at final size =====================

        // Broken arch: 7.6 m span, 3.8 m radius, legs omitted (set into the existing structure).
        {
            var mb = new MeshBuilder();
            MeshGen.Arc(mb, new Vector3(0, 1.1f, 0), 3.8f, 12f, 168f, 18, .46f, 9, .6f, 361, .16f, true);
            Save(mb, "P7_Arch");
        }

        // Ruined wall run with a broken top and a doorway gap (world 24 x 7 x 1.4).
        {
            var mb = new MeshBuilder();
            for (int i = 0; i < 8; i++)
            {
                if (i == 3) continue; // door gap
                float x = -10.5f + i * 3f;
                float h = 3.4f + 3.2f * Noise01(371, i * .9f, 0f);
                MeshGen.Slab(mb, new Vector3(x, h * .5f, 0), new Vector3(3.1f, h, 1.4f), .4f, 371 + i, .12f);
            }
            Save(mb, "P7_RuinWall");
        }

        // Broken tower (world 9 x 17 x 9).
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(Vector3.zero, Vector3.up, 17f, 6, new Vector3(.5f, 0, .3f), 381, .22f),
                MeshGen.Radii(4.2f, 3.0f, 6, 1f), 8, .25f, 381, .18f, true, false, 2.2f, 1.4f);
            Save(mb, "P7_Distant_Tower");
        }

        // Portal surface meshes: both keep the portal GameObject's own renderer, so the validated
        // materials (locked emission < .05, unlocked emission >= .9) and the solid barrier collider stay.
        {
            var mb = new MeshBuilder();
            MeshGen.Slab(mb, new Vector3(0, 0, -.06f), new Vector3(1f, 1f, .34f), .8f, 391, .05f);
            MeshGen.Slab(mb, new Vector3(0, .22f, -.02f), new Vector3(.78f, .18f, .18f), .8f, 392, .06f);
            MeshGen.Slab(mb, new Vector3(0, -.20f, -.02f), new Vector3(.78f, .18f, .18f), .8f, 393, .06f);
            Save(mb, "P7_Portal_SurfaceLocked");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, new Vector3(0, 0, .10f), .62f, .12f, 4, 12, .7f, 401, .35f, .0f, 1.5f, 1.5f);
            Save(mb, "P7_Portal_Energy");
        }
        // Torus ring for the rotating energy layers (radius 1, tube .035, unit scale).
        {
            var mb = new MeshBuilder();
            MeshGen.Arc(mb, Vector3.zero, .92f, 0f, 360f, 28, .045f, 5, .8f, 411, .10f, false);
            Save(mb, "P7_Portal_Ring");
        }
        // Portal stone surround: two legs, a lintel and a moulded arch over a 2.9 x 3.05 opening.
        {
            var mb = new MeshBuilder();
            MeshGen.Slab(mb, new Vector3(-1.86f, 1.75f, 0), new Vector3(.62f, 3.5f, 1.2f), .5f, 421, .07f);
            MeshGen.Slab(mb, new Vector3(1.86f, 1.75f, 0), new Vector3(.62f, 3.5f, 1.2f), .5f, 422, .07f);
            MeshGen.Slab(mb, new Vector3(0, 3.72f, 0), new Vector3(4.4f, .62f, 1.3f), .5f, 423, .07f);
            MeshGen.Slab(mb, new Vector3(0, 4.20f, -.1f), new Vector3(3.4f, .34f, 1.0f), .5f, 424, .08f);
            MeshGen.Slab(mb, new Vector3(-2.30f, .30f, 0), new Vector3(.9f, .6f, 1.5f), .5f, 425, .09f);
            MeshGen.Slab(mb, new Vector3(2.30f, .30f, 0), new Vector3(.9f, .6f, 1.5f), .5f, 426, .09f);
            Save(mb, "P7_Portal_Surround");
        }
        // Floating shard for the unlocked portal.
        {
            var mb = new MeshBuilder();
            MeshGen.Rock(mb, Vector3.zero, .09f, 0, 3f, 431, .55f, new Vector3(1f, 1.5f, .6f));
            Save(mb, "P7_Shard");
        }

        // ===== WEAPON (final size, localScale 1) ===========================
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, 0, -.02f), new Vector3(.105f, .135f, .30f), 3f);
            mb.Box(new Vector3(0, .078f, -.02f), new Vector3(.062f, .024f, .30f), 3f);
            mb.Box(new Vector3(0, -.03f, -.20f), new Vector3(.084f, .07f, .06f), 3f);
            Save(mb, "P7_Wpn_Receiver");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, 0, .1f), Vector3.forward, .34f, 5, Vector3.zero, 441, .004f),
                MeshGen.Radii(.052f, .036f, 5, 1f), 8, 3f, 441, .07f, true, true, 0f, 0f);
            Save(mb, "P7_Wpn_Barrel");
        }
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, -.012f, -.09f), new Vector3(.082f, .105f, .19f), 3f);
            mb.Box(new Vector3(0, .038f, .06f), new Vector3(.06f, .05f, .07f), 3f);
            Save(mb, "P7_Wpn_Stock");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Slab(mb, new Vector3(0, 0, 0), new Vector3(.062f, .145f, .085f), 4f, 451, .10f);
            Save(mb, "P7_Wpn_Grip");
        }
        {
            var mb = new MeshBuilder();
            mb.Box(new Vector3(0, 0, 0), new Vector3(.02f, .046f, .03f), 6f);
            mb.Box(new Vector3(0, -.03f, 0), new Vector3(.034f, .02f, .034f), 6f);
            Save(mb, "P7_Wpn_Sight");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -.08f, 0), Vector3.up, .16f, 3, Vector3.zero, 461, .01f),
                MeshGen.Radii(.036f, .026f, 3, 1.2f), 6, 3f, 461, .16f, true, false, .03f, .01f);
            Save(mb, "P7_Wpn_RuneCore");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Arc(mb, Vector3.zero, .052f, 0f, 360f, 16, .013f, 5, 8f, 471, .06f, false);
            Save(mb, "P7_Wpn_MuzzleRing");
        }
        {
            var mb = new MeshBuilder();
            MeshGen.Slab(mb, new Vector3(0, 0, 0), new Vector3(.052f, .125f, .085f), 4f, 481, .13f);
            Save(mb, "P7_Wpn_Magazine");
        }

        // ===== ENEMY (final size, localScale 1, visual hierarchy only) =====
        // Lower body on the visual root (origin at the feet).
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, new Vector3(0, .30f, -.02f), .40f, 1.10f, 4, 9, 1.1f, 501, .30f, .34f, 1.02f, .78f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(-.17f, .54f, -.02f), new Vector3(-.14f, -1f, .10f).normalized, .56f, 3, Vector3.zero, 502, .02f),
                MeshGen.Radii(.115f, .085f, 3, 1f), 7, 1.1f, 502, .22f, true, false, .05f, .02f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(.17f, .54f, -.02f), new Vector3(.16f, -1f, -.08f).normalized, .56f, 3, Vector3.zero, 503, .02f),
                MeshGen.Radii(.115f, .085f, 3, 1f), 7, 1.1f, 503, .22f, true, false, .05f, .02f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, .30f, -.26f), new Vector3(0, .35f, -1f).normalized, .34f, 3, Vector3.zero, 504, .02f),
                MeshGen.Radii(.085f, .022f, 3, 1f), 6, 1.1f, 504, .25f, true, false, .05f, .02f);
            Save(mb, "P7_E_Lower");
        }
        // Torso: hunched, broad-shouldered, local y in [-.62,.62] (the old capsule's extent).
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, new Vector3(0, .06f, .02f), .31f, 1.82f, 6, 10, 1.1f, 511, .26f, .30f, 1.06f, .84f);
            MeshGen.Blob(mb, new Vector3(0, .42f, .05f), .26f, .85f, 3, 9, 1.2f, 512, .30f, .20f, 1.20f, .78f);
            MeshGen.Slab(mb, new Vector3(0, -.42f, .09f), new Vector3(.30f, .22f, .12f), 1.4f, 513, .10f);
            Save(mb, "P7_E_Torso");
        }
        // Asymmetric shoulder mass, local y in [-.11,.11], x in [-.33,.45].
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, new Vector3(-.06f, 0, 0), .24f, .46f, 3, 8, 1.5f, 521, .26f, .35f, 1.35f, .85f);
            MeshGen.Blob(mb, new Vector3(.26f, .01f, 0), .20f, .55f, 3, 8, 1.5f, 522, .30f, .30f, 1.05f, .95f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(.30f, .05f, -.04f), new Vector3(.6f, 1f, -.4f).normalized, .22f, 2, Vector3.zero, 523, .01f),
                MeshGen.Radii(.055f, .012f, 2, 1f), 5, 2f, 523, .2f, true, false, .03f, .01f);
            Save(mb, "P7_E_Shoulders");
        }
        // Neck, tilted forward like the reference silhouette.
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -.14f, -.02f), new Vector3(0, 1f, .35f).normalized, .28f, 3, Vector3.zero, 531, .01f),
                MeshGen.Radii(.095f, .075f, 3, 1f), 7, 1.6f, 531, .22f, true, true, 0f, 0f);
            Save(mb, "P7_E_Neck");
        }
        // Angular skull: cranium + brow ridge + jutting jaw, local y in [-.22,.22].
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, new Vector3(0, .04f, -.01f), .215f, .82f, 4, 9, 1.4f, 541, .30f, .22f, 1f, 1.12f);
            MeshGen.Slab(mb, new Vector3(0, .01f, -.16f), new Vector3(.38f, .10f, .10f), 1.5f, 542, .12f);
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -.09f, .06f), new Vector3(0, -.55f, .84f).normalized, .24f, 2, Vector3.zero, 543, .01f),
                MeshGen.Radii(.15f, .075f, 2, 1f), 7, 1.4f, 543, .20f, true, true, 0f, 0f);
            Save(mb, "P7_E_Head");
        }
        // Curved horn, local y in [-.13,.17], curving back.
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -.13f, .01f), new Vector3(0, 1f, -.35f).normalized, .30f, 4,
                new Vector3(0, -.04f, .05f), 551, .01f),
                MeshGen.Radii(.038f, .008f, 4, 1.3f), 6, 2.5f, 551, .18f, true, false, .02f, .006f);
            Save(mb, "P7_E_Horn");
        }
        // Emissive eye: faceted lens with a slit, slightly larger than the old sphere for readability.
        {
            var mb = new MeshBuilder();
            MeshGen.Blob(mb, Vector3.zero, .052f, .82f, 3, 8, 2.5f, 561, .25f, .35f, 1f, .75f);
            mb.Box(new Vector3(0, 0, .028f), new Vector3(.052f, .016f, .022f), 4f);
            Save(mb, "P7_E_Eye");
        }
        // Arm: tapered limb with an elbow, local y in [-.33,.33].
        {
            var mb = new MeshBuilder();
            MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, -.33f, 0), Vector3.up, .66f, 4, new Vector3(.02f, 0, .05f), 571, .01f),
                MeshGen.Radii(.093f, .062f, 4, .9f), 7, 1.1f, 571, .22f, true, false, .05f, .02f);
            MeshGen.Blob(mb, new Vector3(0, .31f, 0), .115f, .9f, 3, 7, 1.6f, 572, .24f, .28f, 1f, 1f);
            Save(mb, "P7_E_Arm");
        }
        // Claw cluster: three splayed talons.
        {
            var mb = new MeshBuilder();
            for (int i = 0; i < 3; i++)
            {
                float a = (i - 1) * 34f;
                Vector3 dir = new Vector3(Mathf.Sin(a * Mathf.Deg2Rad) * .5f, -.42f, 1f).normalized;
                MeshGen.Tube(mb, MeshGen.Spine(new Vector3(Mathf.Sin(a * Mathf.Deg2Rad) * .035f, .05f, -.05f), dir, .20f, 3,
                    new Vector3(0, -.03f, .03f), 581 + i, .01f),
                    MeshGen.Radii(.030f, .005f, 3, 1.2f), 5, 4f, 581 + i, .18f, true, false, .02f, .005f);
            }
            Save(mb, "P7_E_Claw");
        }
        // Dorsal ridge (accent material, so the body sample is untouched) -- 5 spikes along the back.
        {
            var mb = new MeshBuilder();
            for (int i = 0; i < 5; i++)
            {
                float t = (float)i / 4;
                float y = -.34f + t * .70f;
                float h = .10f + .07f * (1f - Mathf.Abs(t - .4f) * 1.6f);
                Vector3 dir = new Vector3(0, .42f, -1f).normalized;
                MeshGen.Tube(mb, MeshGen.Spine(new Vector3(0, y, 0), dir, h, 2, Vector3.zero, 591 + i, .005f),
                    MeshGen.Radii(.030f, .006f, 2, 1.1f), 4, 5f, 591 + i, .16f, true, false, .02f, .006f);
            }
            Save(mb, "P7_E_Ridge");
        }
    }

    static float Noise01(int seed, float x, float y) { return Mathf.PerlinNoise(seed * 3.7f + x, seed * 1.9f + y); }

    static void Save(MeshBuilder mb, string name)
    {
        var mesh = mb.Build(name);
        string path = MeshFolder + "/" + name + ".asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
    }

    static string F(float v) { return v.ToString("F3", System.Globalization.CultureInfo.InvariantCulture); }

    static string FV(Vector3 v) { return "(" + F(v.x) + "," + F(v.y) + "," + F(v.z) + ")"; }

    // ------------------------------------------------------------------ Stage B swap meshes
    //
    // Drop-in replacements for the built-in Cube on the Level01 environment renderers that are too
    // large for the Cube's 0..1-per-face UVs. A Unity Cube puts ONE 256px tile across an entire face,
    // so the 40m arena ground ran at 6.4 px/m and the 24m approach path at 11 px/m -- measured as a
    // metre-wide smear in a close Scene View capture.
    //
    // These are SHARP unit cubes (1x1x1, centred) exactly like the primitive they replace, so the
    // renderer's transform, its BoxCollider and the baked NavMesh are all unaffected -- only the
    // mesh reference changes. The difference is a per-face unwrap whose UV scale folds in the
    // renderer's own localScale, landing every face on a uniform 2 metres per texture tile.
    //
    // uvPerUnit[a] = localScale[a] / MetresPerTile, for the transform each mesh is destined for.
    const float MetresPerTile = 2f;

    static void SwapMesh(MeshBuilder mb, string name, Vector3 localScale, float tile = MetresPerTile)
    {
        mb.SwapBox(Vector3.one, localScale / tile);
        Save(mb, name);
    }

    static void BuildSwapMeshes(StringBuilder sb)
    {
        // Arena ground  40 x 0.6 x 40
        SwapMesh(new MeshBuilder(), "P7_Swap_Ground",       new Vector3(40f, 0.6f, 40f));
        // Boundary walls, long axis on X (N/S) and on Z (W/E) -- the visible inner faces differ.
        SwapMesh(new MeshBuilder(), "P7_Swap_WallLongX",    new Vector3(41f, 1.6f, 1f));
        SwapMesh(new MeshBuilder(), "P7_Swap_WallLongZ",    new Vector3(1f, 1.6f, 40f));
        // Approach path 4 x 0.03 x 24
        SwapMesh(new MeshBuilder(), "P7_Swap_Path",         new Vector3(4f, 0.03f, 24f));
        // Fallen trunk covers (two slightly different sizes)
        SwapMesh(new MeshBuilder(), "P7_Swap_TrunkBox_E",   new Vector3(4.5f, 1.1f, 1.2f));
        SwapMesh(new MeshBuilder(), "P7_Swap_TrunkBox_NW",  new Vector3(4f, 1.1f, 1.1f));

        sb.AppendLine("  6 swap meshes written (" + MetresPerTile + " m per tile)");
    }

    // ------------------------------------------------------------------ Stage B swap meshes, Level02
    //
    // Same convention and the same 2 m-per-tile unwrap as the Level01 set, but a SEPARATE entry point:
    // Save() rebuilds an asset through DeleteAsset + CreateAsset, which mints a NEW GUID, so re-running
    // the Level01 list would break the mesh references the already-swapped Level01 scene holds. This
    // method only ever touches Level02 paths and skips any that already exist, so it is safe to re-run.
    //
    // The two levels share three large sizes (arena ground 40x0.6x40, boundary 41x1.6x1 and 1x1.6x40),
    // so those renderers reuse the already-verified P7_Swap_Ground / _WallLongX / _WallLongZ meshes.
    // Only the Level02 ruins geometry below is new.
    public static string BuildLevel02SwapMeshes(bool force = false)
    {
        var sb = new StringBuilder();
        var defs = new (string name, Vector3 scale)[]
        {
            ("P7_Swap_L02_CourtInset",      new Vector3(13f, .05f, 14f)),
            ("P7_Swap_L02_Step",            new Vector3(4f, .09f, 1.8f)),
            ("P7_Swap_L02_WallNorthW",      new Vector3(15f, 5.2f, 1.3f)),
            ("P7_Swap_L02_WallNorthWing",   new Vector3(6f, 3f, 1.3f)),
            ("P7_Swap_L02_WallEastN",       new Vector3(1.2f, 4f, 12f)),
            ("P7_Swap_L02_WallWestS",       new Vector3(1.2f, 4f, 13f)),
            ("P7_Swap_L02_ScreenInterior",  new Vector3(1.1f, 2.6f, 7f)),
            ("P7_Swap_L02_Plinth",          new Vector3(1.9f, .4f, 1.9f)),
            ("P7_Swap_L02_Capital",         new Vector3(1.7f, .35f, 1.7f)),
            ("P7_Swap_L02_Lintel",          new Vector3(13f, .65f, 1.2f)),
            ("P7_Swap_L02_CoverWest",       new Vector3(2.5f, 1.3f, 4f)),
            ("P7_Swap_L02_CoverEast",       new Vector3(5f, 1.2f, 1.3f)),
            ("P7_Swap_L02_CoverNorth",      new Vector3(3.6f, 1.1f, 1.4f)),
            ("P7_Swap_L02_CoverWestRubble", new Vector3(3f, 1f, 2f)),
            ("P7_Swap_L02_PortalPad",       new Vector3(4f, .12f, 3f)),
            ("P7_Swap_L02_FrameLeg",        new Vector3(.45f, 3.4f, .5f)),
            ("P7_Swap_L02_FrameTop",        new Vector3(3.85f, .45f, .5f)),
        };

        int written = 0, kept = 0;
        foreach (var d in defs)
        {
            string path = MeshFolder + "/" + d.name + ".asset";
            if (!force && AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
            {
                kept++;
                sb.AppendLine("  kept   " + d.name + " (already present, GUID left untouched)");
                continue;
            }
            SwapMesh(new MeshBuilder(), d.name, d.scale);
            var got = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (got == null) { sb.AppendLine("  FAILED " + d.name); continue; }
            written++;
            sb.AppendLine("  wrote  " + d.name + "  target " + FV(d.scale) + "  bounds " + FV(got.bounds.size)
                          + "  verts " + got.vertexCount + "  tris " + got.triangles.Length / 3);
        }
        AssetDatabase.SaveAssets();
        sb.AppendLine("Level02 swap meshes: " + written + " written, " + kept + " kept of " + defs.Length
                      + " (" + MetresPerTile + " m per tile)");
        sb.AppendLine("P7_Swap_Ground / _WallLongX / _WallLongZ are shared with Level01 and were NOT touched.");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ textures

    // Mean of each albedo map, measured in the LINEAR domain. URP multiplies _BaseMap by _BaseColor,
    // so a map that already carries the colour applies it twice and roughly squares it. The maps are
    // therefore neutral grey detail only, and each material's _BaseColor is calibrated by this mean
    // so that the *effective* mean albedo lands exactly on the flat colour being replaced.
    // The mean MUST be linear-domain: the PNG imports as an sRGB texture, so the GPU decodes every
    // texel to linear before the multiply. An arithmetic byte mean is ~20% high and under-corrects.
    static readonly Dictionary<string, float> AlbedoMean = new Dictionary<string, float>();

    static void BuildTextures(StringBuilder sb)
    {
        // name, contrast, grit (fine-detail weight), vertical striation, seed
        MakeAlbedo("P7_T_ForestGround", .55f, .30f, 0f, 601);
        MakeAlbedo("P7_T_ForestPath", .60f, .45f, 0f, 611);
        MakeAlbedo("P7_T_Bark", .70f, .35f, .70f, 621);
        MakeAlbedo("P7_T_Foliage", .80f, .40f, 0f, 631);
        MakeAlbedo("P7_T_Rock", .55f, .35f, 0f, 641);
        MakeAlbedo("P7_T_RuinsStone", .55f, .30f, 0f, 651);
        MakeAlbedo("P7_T_RuinsDark", .55f, .30f, 0f, 661);
        MakeAlbedo("P7_T_RuinsGround", .60f, .35f, 0f, 671);

        MakeNormal("P7_T_ForestGround", 601, .55f);
        MakeNormal("P7_T_Bark", 621, 1.20f);
        MakeNormal("P7_T_Rock", 641, .85f);
        MakeNormal("P7_T_RuinsStone", 651, .70f);
        MakeNormal("P7_T_RuinsDark", 661, .70f);
        MakeNormal("P7_T_RuinsGround", 671, .60f);
        sb.AppendLine("  textures written to " + TexFolder);
    }

    const int Size = 256;

    // Tileable fbm over an integer-period lattice.
    static float Fbm(int seed, float u, float v, int basePeriod, int octaves)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        int period = basePeriod;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * Lattice(seed + o * 97, u * period, v * period, period);
            norm += amp;
            amp *= .5f;
            period *= 2;
        }
        return sum / norm;
    }

    static int H(int x, int y, int period, int seed)
    {
        x = ((x % period) + period) % period;
        y = ((y % period) + period) % period;
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + seed * 1274126177;
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) & 0x7fffffff;
        }
    }

    static float Lattice(int seed, float x, float y, int period)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = H(x0, y0, period, seed) / 2147483647f;
        float b = H(x0 + 1, y0, period, seed) / 2147483647f;
        float c = H(x0, y0 + 1, period, seed) / 2147483647f;
        float d = H(x0 + 1, y0 + 1, period, seed) / 2147483647f;
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    static float Height(int seed, int x, int y)
    {
        return Fbm(seed, (float)x / Size, (float)y / Size, 4, 4);
    }

    static void MakeAlbedo(string name, float contrast, float grit, float striation, int seed)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGB24, true);
        var px = new Color32[Size * Size];
        double sum = 0.0;   // accumulated in linear light, matching what the shader samples
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float n = Height(seed, x, y);
                float fine = Fbm(seed + 7, (float)x / Size, (float)y / Size, 32, 2);
                float h = n + (fine - .5f) * grit * .5f;
                if (striation > 0f)
                    h = Mathf.Lerp(h, .5f + .5f * Mathf.Sin((float)x / Size * Mathf.PI * 2f * 9f + n * 6f), striation * .35f);
                // Neutral grey modulation. Hue and absolute level come from the material's _BaseColor.
                float shade = Mathf.Lerp(1f - contrast * .55f, 1f + contrast * .18f, Mathf.Clamp01(h));
                // crevice darkening where the fbm dips, so the surface reads as weathered
                float crevice = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.22f, .48f, h));
                shade *= Mathf.Lerp(.66f, 1f, crevice);
                float v = Mathf.Clamp01(shade);
                sum += SrgbToLinear(v);
                px[y * Size + x] = new Color(v, v, v, 1f);
            }
        AlbedoMean[name] = (float)(sum / (Size * Size));
        tex.SetPixels32(px);
        tex.Apply();
        WritePng(tex, name, false);
    }

    // The albedo map imports as an sRGB texture, so the GPU decodes each texel to linear before
    // multiplying by _BaseColor. Calibration has to be done in that same domain.
    static float SrgbToLinear(float c)
    {
        return c <= .04045f ? c / 12.92f : Mathf.Pow((c + .055f) / 1.055f, 2.4f);
    }

    static void MakeNormal(string albedoName, int seed, float strength)
    {
        var tex = new Texture2D(Size, Size, TextureFormat.RGB24, true);
        var px = new Color32[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                float hL = Height(seed, (x - 1 + Size) % Size, y);
                float hR = Height(seed, (x + 1) % Size, y);
                float hD = Height(seed, x, (y - 1 + Size) % Size);
                float hU = Height(seed, x, (y + 1) % Size);
                Vector3 n = new Vector3((hL - hR) * strength * 4f, (hD - hU) * strength * 4f, 1f).normalized;
                px[y * Size + x] = new Color(n.x * .5f + .5f, n.y * .5f + .5f, n.z * .5f + .5f, 1f);
            }
        tex.SetPixels32(px);
        tex.Apply();
        WritePng(tex, albedoName + "_Nrm", true);
    }

    static void WritePng(Texture2D tex, string name, bool isNormal)
    {
        string path = TexFolder + "/" + name + ".png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return;
        importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !isNormal;
        importer.wrapMode = TextureWrapMode.Repeat;
        importer.mipmapEnabled = true;
        importer.filterMode = FilterMode.Bilinear;
        importer.anisoLevel = 2;
        importer.maxTextureSize = 256;
        importer.SaveAndReimport();
    }

    // ------------------------------------------------------------------ materials

    static void BuildMaterials(StringBuilder sb)
    {
        Lit("P7_ForestGround", new Color(.235f, .275f, .215f), .07f, 0f, "P7_T_ForestGround", "P7_T_ForestGround_Nrm", null);
        Lit("P7_ForestPath", new Color(.360f, .348f, .275f), .09f, 0f, "P7_T_ForestPath", null, null);
        Lit("P7_Bark", new Color(.225f, .188f, .168f), .06f, 0f, "P7_T_Bark", "P7_T_Bark_Nrm", null);
        Lit("P7_Foliage", new Color(.250f, .330f, .262f), .05f, 0f, "P7_T_Foliage", null, null);
        Lit("P7_Rock", new Color(.400f, .428f, .400f), .10f, 0f, "P7_T_Rock", "P7_T_Rock_Nrm", null);
        Lit("P7_RuinsStone", new Color(.462f, .432f, .495f), .11f, 0f, "P7_T_RuinsStone", "P7_T_RuinsStone_Nrm", null);
        Lit("P7_RuinsDark", new Color(.288f, .272f, .345f), .10f, 0f, "P7_T_RuinsDark", "P7_T_RuinsDark_Nrm", null);
        // Deliberately a hair darker on average than the flat graybox ground it replaces: the night
        // readability band sits on this surface, and the ruined-stone direction is darker, not brighter.
        Lit("P7_RuinsGround", new Color(.242f, .242f, .290f), .09f, 0f, "P7_T_RuinsGround", "P7_T_RuinsGround_Nrm", null);
        // Distant silhouettes are intentionally near-black so depth reads without lifting the night floor.
        Lit("P7_Distant", new Color(.055f, .070f, .062f), 0f, 0f, null, null, null);
        Lit("P7_DistantCold", new Color(.052f, .058f, .082f), 0f, 0f, null, null, null);
        Lit("P7_CorruptionCyan", new Color(.095f, .285f, .305f), .26f, 0f, null, null, new Color(.050f, .330f, .370f));
        Lit("P7_CorruptionViolet", new Color(.240f, .110f, .330f), .26f, 0f, null, null, new Color(.255f, .060f, .430f));
        Lit("P7_PortalRune", new Color(.180f, .230f, .360f), .30f, 0f, null, null, new Color(.330f, .620f, .900f));
        Lit("P7_Weapon", new Color(.155f, .168f, .200f), .42f, .35f, null, null, null);
        Lit("P7_WeaponAccent", new Color(.300f, .330f, .380f), .55f, .55f, null, null, null);
        Lit("P7_WeaponRune", new Color(.190f, .250f, .330f), .40f, .20f, null, null, new Color(.300f, .620f, .820f));
        Lit("P7_EnemyPlate", new Color(.140f, .085f, .085f), .30f, .10f, null, null, null);
        Unlit("P7_MuzzleFlash", new Color(1f, .74f, .32f));
        AssetDatabase.SaveAssets();
        sb.AppendLine("  materials written to " + MatFolder);
    }

    static Shader LitShader()
    {
        var s = Shader.Find("Universal Render Pipeline/Lit");
        if (s == null) s = Shader.Find("Standard");
        return s;
    }

    static Material Lit(string name, Color target, float smoothness, float metallic, string albedo, string normal, Color? emission)
    {
        string path = MatFolder + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(LitShader()) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }
        // Divide out the map's mean so texture * colour averages to the flat colour being replaced.
        // This is the knob that keeps the Level 2 night-readability band exactly where Phase 4 set it.
        Color baseColor = target;
        float mean;
        if (!string.IsNullOrEmpty(albedo) && AlbedoMean.TryGetValue(albedo, out mean) && mean > 1e-4f)
            baseColor = new Color(
                Mathf.Clamp01(target.r / mean),
                Mathf.Clamp01(target.g / mean),
                Mathf.Clamp01(target.b / mean));
        mat.shader = LitShader();
        mat.SetColor("_BaseColor", baseColor);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Metallic", metallic);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
        var alb = LoadTex(albedo);
        var nrm = LoadTex(normal);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", alb);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", alb);
        if (mat.HasProperty("_BumpMap")) mat.SetTexture("_BumpMap", nrm);
        if (nrm != null) mat.EnableKeyword("_NORMALMAP"); else mat.DisableKeyword("_NORMALMAP");
        if (emission.HasValue)
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission.Value);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            mat.DisableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", Color.black);
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Unlit(string name, Color color)
    {
        string path = MatFolder + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (mat == null)
        {
            mat = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.shader = shader;
        mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Texture LoadTex(string name)
    {
        return string.IsNullOrEmpty(name) ? null : AssetDatabase.LoadAssetAtPath<Texture>(TexFolder + "/" + name + ".png");
    }
}
