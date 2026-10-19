using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace JuegoTI.EditorTools
{
    /// <summary>
    /// Idempotent authoring pass for the animated arcane floor overlay.
    ///
    /// It only *adds* to what already exists. No floor mesh, collider, material, light, fog value or
    /// post-processing setting is modified: the enhancement is a set of separate overlay meshes that
    /// sit a few millimetres above the authored carpet, so the walkable surface, its collision and
    /// its silhouette stay exactly as they were.
    ///
    /// All motion lives in four unlit shaders driven from _Time. The only per-frame CPU work is the
    /// floating-rune choreography in ArcaneFloorAnimator.
    /// </summary>
    public static class ArcaneFloorSetupTools
    {
        private const string ShaderFolder = "Assets/Game/VFX";
        private const string MeshFolder = "Assets/Game/Models/ArcaneFloor";
        private const string TextureFolder = "Assets/Game/Textures/Arcane";
        private const string MaterialFolder = "Assets/Game/Materials/Arcane";

        private const string QuadMeshPath = MeshFolder + "/ArcaneQuad.asset";
        private const string DiscMeshPath = MeshFolder + "/ArcaneDisc.asset";
        private const string MoteTexturePath = TextureFolder + "/ArcaneMote.png";

        private const string Level01Scene = "Assets/Scenes/Level01_CursedForest.unity";
        private const string Level02Scene = "Assets/Scenes/Level02_CorruptedRuins.unity";

        private const string ReportPath = ".Aura/Automation/ArcaneFloor/Setup.txt";
        private const string GroupName = "ArcaneFloor";

        // Measured with ArcaneFloorProbe: the Level01 ground top is exactly y = 0 and its decorative
        // carpet tops out at y = 0.1179; the Level02 paving tops out at y = 0.045 and its processional
        // steps at y = 0.09. 0.123 therefore clears everything authored on the floor in both levels
        // while staying low enough to read as a surface treatment rather than a floating platform.
        private const float EngravingY = 0.123f;
        private const float RuneY = 0.127f;
        private const float FlowY = 0.1265f;
        private const float PulseY = 0.1245f;

        private const int DiscSegments = 96;

        private static readonly StringBuilder Log = new StringBuilder();

        // Shared across both levels: the arena is 40 x 40 with its walkable surface centred on the
        // world origin in both scenes.
        private const float ArenaHalf = 20f;

        private struct Palette
        {
            public Color Rune;
            public Color Glow;
            public Color Flow;
            public Color Hot;
            public Color Mote;
        }

        private static readonly Palette Level01Palette = new Palette
        {
            // Amethyst arcana with a pale cyan highlight, taken from the existing corruption palette.
            Rune = new Color(0.66f, 0.34f, 1.00f, 1f),
            Glow = new Color(0.62f, 0.90f, 1.00f, 1f),
            Flow = new Color(0.48f, 0.26f, 1.00f, 1f),
            Hot = new Color(0.75f, 0.95f, 1.00f, 1f),
            Mote = new Color(0.72f, 0.55f, 1.00f, 1f)
        };

        private static readonly Palette Level02Palette = new Palette
        {
            // Ruins read cold: steel cyan with a near-white core, matching the level's corruption tones.
            Rune = new Color(0.32f, 0.80f, 1.00f, 1f),
            Glow = new Color(0.86f, 0.96f, 1.00f, 1f),
            Flow = new Color(0.24f, 0.62f, 1.00f, 1f),
            Hot = new Color(0.88f, 0.98f, 1.00f, 1f),
            Mote = new Color(0.58f, 0.86f, 1.00f, 1f)
        };

        public static void Run()
        {
            Log.Length = 0;
            Log.AppendLine("=== Arcane floor setup ===");

            try
            {
                EnsureFolder(MeshFolder);
                EnsureFolder(TextureFolder);
                EnsureFolder(MaterialFolder + "/Level01");
                EnsureFolder(MaterialFolder + "/Level02");

                ImportShaders();

                Shader runeShader = RequireShader("JuegoTI/ArcaneRune");
                Shader flowShader = RequireShader("JuegoTI/GroundEnergyFlow");
                Shader engravingShader = RequireShader("JuegoTI/GroundEngraving");
                Shader moteShader = RequireShader("JuegoTI/ArcaneMote");
                Log.AppendLine("shaders: ArcaneRune, GroundEnergyFlow, GroundEngraving, ArcaneMote resolved.");

                Mesh quad = EnsureQuadMesh();
                Mesh disc = EnsureDiscMesh();
                Texture2D moteTexture = EnsureMoteTexture();
                Log.AppendLine($"meshes: {quad.name} (4 verts), {disc.name} ({disc.vertexCount} verts); mote texture {moteTexture.width}x{moteTexture.height}.");

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                var level01 = BuildMaterials("Level01", Level01Palette, runeShader, flowShader, engravingShader, moteShader);
                var level02 = BuildMaterials("Level02", Level02Palette, runeShader, flowShader, engravingShader, moteShader);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                PatchScene(Level01Scene, level01, quad, disc, moteTexture, addBoundaryStoneRunes: true);
                PatchScene(Level02Scene, level02, quad, disc, moteTexture, addBoundaryStoneRunes: false);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Log.AppendLine("RESULT OK");
            }
            catch (Exception error)
            {
                Log.AppendLine("RESULT FAILED: " + error);
            }

            WriteReport();
        }

        // ------------------------------------------------------------------ shaders

        private static void ImportShaders()
        {
            foreach (string file in new[] { "ArcaneRune", "GroundEnergyFlow", "GroundEngraving", "ArcaneMote" })
            {
                string path = ShaderFolder + "/" + file + ".shader";
                if (!File.Exists(path)) throw new Exception("Missing shader source " + path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            AssetDatabase.Refresh();
        }

        private static Shader RequireShader(string name)
        {
            Shader shader = Shader.Find(name);
            if (shader == null) throw new Exception("Shader.Find failed for " + name);
            return shader;
        }

        // ------------------------------------------------------------------ meshes

        private static Mesh EnsureQuadMesh()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(QuadMeshPath);
            if (existing != null) return existing;

            var mesh = new Mesh { name = "ArcaneQuad" };
            mesh.SetVertices(new List<Vector3>
            {
                new Vector3(-.5f, 0f, -.5f),
                new Vector3(-.5f, 0f, .5f),
                new Vector3(.5f, 0f, .5f),
                new Vector3(.5f, 0f, -.5f)
            });
            // Wound clockwise when seen from above so the face points up.
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.SetUVs(0, new List<Vector2>
            {
                new Vector2(0f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f),
                new Vector2(1f, 0f)
            });
            mesh.SetNormals(new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up });
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, QuadMeshPath);
            Log.AppendLine("created " + QuadMeshPath);
            return mesh;
        }

        private static Mesh EnsureDiscMesh()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(DiscMeshPath);
            if (existing != null) return existing;

            var mesh = new Mesh { name = "ArcaneDisc" };
            var vertices = new List<Vector3>(DiscSegments + 2) { new Vector3(0f, 0f, 0f) };
            var uvs = new List<Vector2>(DiscSegments + 2) { new Vector2(.5f, .5f) };
            var normals = new List<Vector3>(DiscSegments + 2) { Vector3.up };
            var triangles = new List<int>(DiscSegments * 3);

            // One extra rim vertex closes the fan so the disc's UV seam does not stretch the pattern.
            for (int i = 0; i <= DiscSegments; i++)
            {
                float angle = (i / (float)DiscSegments) * Mathf.PI * 2f;
                float x = Mathf.Cos(angle) * .5f;
                float z = Mathf.Sin(angle) * .5f;
                vertices.Add(new Vector3(x, 0f, z));
                uvs.Add(new Vector2(x + .5f, z + .5f));
                normals.Add(Vector3.up);
            }

            for (int i = 1; i <= DiscSegments; i++) triangles.AddRange(new[] { 0, i, i + 1 });

            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, DiscMeshPath);
            Log.AppendLine("created " + DiscMeshPath);
            return mesh;
        }

        // ------------------------------------------------------------------ mote texture

        private static Texture2D EnsureMoteTexture()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(MoteTexturePath);
            if (existing != null) return existing;

            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + .5f) / size * 2f - 1f;
                    float dy = (y + .5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    // Soft gaussian core with a hard zero at the border so no sprite edge shows.
                    float a = Mathf.Exp(-d * d * 4.2f) * Mathf.Clamp01(1f - d * d);
                    byte alpha = (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f);
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            File.WriteAllBytes(MoteTexturePath, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(MoteTexturePath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(MoteTexturePath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            Log.AppendLine("created " + MoteTexturePath);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(MoteTexturePath);
        }

        // ------------------------------------------------------------------ materials

        private sealed class LevelMaterials
        {
            public Material RuneGreat;
            public Material RuneSigil;
            public Material RuneRingInner;
            public Material RuneRingOuter;
            public Material RuneHover;
            public Material FlowLane;
            public Material FlowCrack;
            public Material PulseRingA;
            public Material PulseRingB;
            public Material Engraving;
            public Material Mote;
        }

        private static LevelMaterials BuildMaterials(string level, Palette palette, Shader runeShader,
            Shader flowShader, Shader engravingShader, Shader moteShader)
        {
            string folder = MaterialFolder + "/" + level;
            var result = new LevelMaterials();

            // ---- big central sigil
            result.RuneGreat = EnsureMaterial(folder, "RuneGreat", runeShader);
            ApplyRune(result.RuneGreat, palette.Rune, palette.Glow, new RuneSettings
            {
                RingCount = 6f, RingSharp = .045f, SpinSpeed = .045f,
                TickCount = 36f, TickSharp = .05f, TickInner = .30f, TickOuter = .40f,
                GlyphCount = 26f, GlyphBand = .62f, GlyphBandWidth = .10f,
                SeqSpeed = .9f, SeqStep = .45f, PulseSpeed = .7f, PulseDepth = .22f,
                WaveSpeed = .085f, WaveWidth = 1.8f,
                Fade = .96f, CutInner = 0f,
                Intensity = .6f, Opacity = .5f, NoiseScale = 3.4f, Wind = .04f
            });

            // ---- four quadrant sigils
            result.RuneSigil = EnsureMaterial(folder, "RuneSigil", runeShader);
            ApplyRune(result.RuneSigil, palette.Rune, palette.Glow, new RuneSettings
            {
                RingCount = 4f, RingSharp = .06f, SpinSpeed = -.07f,
                TickCount = 16f, TickSharp = .06f, TickInner = .34f, TickOuter = .48f,
                GlyphCount = 12f, GlyphBand = .62f, GlyphBandWidth = .14f,
                SeqSpeed = 1.3f, SeqStep = .7f, PulseSpeed = .55f, PulseDepth = .26f,
                WaveSpeed = .085f, WaveWidth = 1.2f,
                Fade = .95f, CutInner = 0f,
                Intensity = .55f, Opacity = .5f, NoiseScale = 4.1f, Wind = .06f
            });

            // ---- outer ring: counter-rotating band of ticks and glyphs
            result.RuneRingOuter = EnsureMaterial(folder, "RuneRingOuter", runeShader);
            ApplyRune(result.RuneRingOuter, palette.Rune, palette.Glow, new RuneSettings
            {
                RingCount = 3f, RingSharp = .05f, SpinSpeed = -.035f,
                TickCount = 64f, TickSharp = .05f, TickInner = .90f, TickOuter = .97f,
                GlyphCount = 44f, GlyphBand = .935f, GlyphBandWidth = .022f,
                SeqSpeed = .7f, SeqStep = .22f, PulseSpeed = .45f, PulseDepth = .18f,
                WaveSpeed = .085f, WaveWidth = 2.6f,
                Fade = .99f, CutInner = .86f,
                Intensity = .5f, Opacity = .45f, NoiseScale = 3.0f, Wind = .03f
            });

            // ---- inner ring: same idea, faster and the other way round
            result.RuneRingInner = EnsureMaterial(folder, "RuneRingInner", runeShader);
            ApplyRune(result.RuneRingInner, palette.Rune, palette.Glow, new RuneSettings
            {
                RingCount = 2f, RingSharp = .055f, SpinSpeed = .055f,
                TickCount = 40f, TickSharp = .055f, TickInner = .90f, TickOuter = .97f,
                GlyphCount = 30f, GlyphBand = .94f, GlyphBandWidth = .022f,
                SeqSpeed = 1.05f, SeqStep = .3f, PulseSpeed = .62f, PulseDepth = .2f,
                WaveSpeed = .085f, WaveWidth = 1.6f,
                Fade = .99f, CutInner = .88f,
                Intensity = .5f, Opacity = .45f, NoiseScale = 3.6f, Wind = .05f
            });

            // ---- floating glyphs: sparse, faster spin, brighter core, tight circular mask
            result.RuneHover = EnsureMaterial(folder, "RuneHover", runeShader);
            ApplyRune(result.RuneHover, palette.Rune, palette.Glow, new RuneSettings
            {
                RingCount = 3f, RingSharp = .09f, SpinSpeed = .22f,
                TickCount = 10f, TickSharp = .1f, TickInner = .40f, TickOuter = .62f,
                GlyphCount = 6f, GlyphBand = .54f, GlyphBandWidth = .2f,
                SeqSpeed = 1.7f, SeqStep = 1.1f, PulseSpeed = 1.1f, PulseDepth = .3f,
                WaveSpeed = .085f, WaveWidth = .9f,
                Fade = .62f, CutInner = .12f,
                Intensity = 1.1f, Opacity = .6f, NoiseScale = 5.0f, Wind = .12f
            });

            // ---- flowing energy lanes
            result.FlowLane = EnsureMaterial(folder, "FlowLane", flowShader);
            ApplyFlow(result.FlowLane, palette.Flow, palette.Hot, new FlowSettings
            {
                Mode = 0f, Lanes = 2f, LaneWidth = .05f, Wobble = .1f,
                FlowSpeed = .17f, PacketDensity = 1.6f, BaseGlow = .1f,
                NoiseScale = 2.4f, EndFade = .16f,
                RingSpeed = .1f, RingWidth = .07f,
                Intensity = .85f, Opacity = .8f
            });

            // ---- thinner, slower crack glow
            result.FlowCrack = EnsureMaterial(folder, "FlowCrack", flowShader);
            ApplyFlow(result.FlowCrack, palette.Flow, palette.Hot, new FlowSettings
            {
                Mode = 0f, Lanes = 3f, LaneWidth = .032f, Wobble = .18f,
                FlowSpeed = .085f, PacketDensity = 2.8f, BaseGlow = .18f,
                NoiseScale = 3.8f, EndFade = .1f,
                RingSpeed = .1f, RingWidth = .07f,
                Intensity = .8f, Opacity = .8f
            });

            // ---- expanding ground pulses, two speeds so they never beat in unison
            result.PulseRingA = EnsureMaterial(folder, "PulseRingA", flowShader);
            ApplyFlow(result.PulseRingA, palette.Flow, palette.Hot, new FlowSettings
            {
                Mode = 1f, Lanes = 3f, LaneWidth = .05f, Wobble = .1f,
                FlowSpeed = .15f, PacketDensity = 2f, BaseGlow = .2f,
                NoiseScale = 2.6f, EndFade = .12f,
                RingSpeed = .085f, RingWidth = .055f,
                Intensity = .9f, Opacity = .7f
            });

            result.PulseRingB = EnsureMaterial(folder, "PulseRingB", flowShader);
            ApplyFlow(result.PulseRingB, palette.Flow, palette.Hot, new FlowSettings
            {
                Mode = 1f, Lanes = 3f, LaneWidth = .05f, Wobble = .1f,
                FlowSpeed = .15f, PacketDensity = 2f, BaseGlow = .2f,
                NoiseScale = 2.6f, EndFade = .12f,
                RingSpeed = .125f, RingWidth = .04f,
                Intensity = .8f, Opacity = .65f
            });

            // ---- static engraved detail (multiply)
            result.Engraving = EnsureMaterial(folder, "Engraving", engravingShader);
            SetFloat(result.Engraving, "_Strength", .8f);
            SetFloat(result.Engraving, "_TileScale", .45f);
            SetFloat(result.Engraving, "_JointWidth", .012f);
            SetFloat(result.Engraving, "_JointStrength", .5f);
            SetFloat(result.Engraving, "_CrackScale", .85f);
            SetFloat(result.Engraving, "_CrackWarp", .7f);
            SetFloat(result.Engraving, "_CrackSharp", .9f);
            SetFloat(result.Engraving, "_CrackStrength", .75f);
            SetFloat(result.Engraving, "_GrimeScale", .16f);
            SetFloat(result.Engraving, "_Grime", .16f);
            SetFloat(result.Engraving, "_EdgeFade", .92f);

            // ---- mote material
            result.Mote = EnsureMaterial(folder, "Mote", moteShader);
            SetFloat(result.Mote, "_Intensity", 1.6f);
            SetFloat(result.Mote, "_Softness", .6f);
            SetColor(result.Mote, "_Tint", palette.Mote);
            if (result.Mote.HasProperty("_MainTex")) result.Mote.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(MoteTexturePath));

            Log.AppendLine($"{level} palette: rune {C(palette.Rune)} glow {C(palette.Glow)} flow {C(palette.Flow)} mote {C(palette.Mote)}");
            Log.AppendLine($"{level} materials: 11 authored from 4 shaders.");
            return result;
        }

        private struct RuneSettings
        {
            public float RingCount, RingSharp, SpinSpeed;
            public float TickCount, TickSharp, TickInner, TickOuter;
            public float GlyphCount, GlyphBand, GlyphBandWidth;
            public float SeqSpeed, SeqStep, PulseSpeed, PulseDepth;
            public float WaveSpeed, WaveWidth;
            public float Fade, CutInner;
            public float Intensity, Opacity, NoiseScale, Wind;
        }

        private static void ApplyRune(Material material, Color rune, Color glow, RuneSettings s)
        {
            SetColor(material, "_RuneColor", rune);
            SetColor(material, "_GlowColor", glow);
            SetFloat(material, "_RingCount", s.RingCount);
            SetFloat(material, "_RingSharp", s.RingSharp);
            SetFloat(material, "_SpinSpeed", s.SpinSpeed);
            SetFloat(material, "_TickCount", s.TickCount);
            SetFloat(material, "_TickSharp", s.TickSharp);
            SetFloat(material, "_TickInner", s.TickInner);
            SetFloat(material, "_TickOuter", s.TickOuter);
            SetFloat(material, "_GlyphCount", s.GlyphCount);
            SetFloat(material, "_GlyphBand", s.GlyphBand);
            SetFloat(material, "_GlyphBandWidth", s.GlyphBandWidth);
            SetFloat(material, "_SeqSpeed", s.SeqSpeed);
            SetFloat(material, "_SeqStep", s.SeqStep);
            SetFloat(material, "_PulseSpeed", s.PulseSpeed);
            SetFloat(material, "_PulseDepth", s.PulseDepth);
            SetFloat(material, "_WaveSpeed", s.WaveSpeed);
            SetFloat(material, "_WaveWidth", s.WaveWidth);
            SetFloat(material, "_Fade", s.Fade);
            SetFloat(material, "_CutInner", s.CutInner);
            SetFloat(material, "_Intensity", s.Intensity);
            SetFloat(material, "_Opacity", s.Opacity);
            SetFloat(material, "_NoiseScale", s.NoiseScale);
            SetFloat(material, "_Wind", s.Wind);
            SetFloat(material, "_Reveal", 1f);
        }

        private struct FlowSettings
        {
            public float Mode, Lanes, LaneWidth, Wobble;
            public float FlowSpeed, PacketDensity, BaseGlow, NoiseScale, EndFade;
            public float RingSpeed, RingWidth;
            public float Intensity, Opacity;
        }

        private static void ApplyFlow(Material material, Color flow, Color hot, FlowSettings s)
        {
            SetColor(material, "_FlowColor", flow);
            SetColor(material, "_HotColor", hot);
            SetFloat(material, "_Mode", s.Mode);
            SetFloat(material, "_Lanes", s.Lanes);
            SetFloat(material, "_LaneWidth", s.LaneWidth);
            SetFloat(material, "_Wobble", s.Wobble);
            SetFloat(material, "_FlowSpeed", s.FlowSpeed);
            SetFloat(material, "_PacketDensity", s.PacketDensity);
            SetFloat(material, "_BaseGlow", s.BaseGlow);
            SetFloat(material, "_NoiseScale", s.NoiseScale);
            SetFloat(material, "_EndFade", s.EndFade);
            SetFloat(material, "_RingSpeed", s.RingSpeed);
            SetFloat(material, "_RingWidth", s.RingWidth);
            SetFloat(material, "_Intensity", s.Intensity);
            SetFloat(material, "_Opacity", s.Opacity);
            SetFloat(material, "_Reveal", 1f);
        }

        private static Material EnsureMaterial(string folder, string name, Shader shader)
        {
            string path = folder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
            }

            return material;
        }

        // ------------------------------------------------------------------ scenes

        private static void PatchScene(string scenePath, LevelMaterials materials, Mesh quad, Mesh disc,
            Texture2D moteTexture, bool addBoundaryStoneRunes)
        {
            bool alreadyLoaded = SceneManager.GetSceneByPath(scenePath).isLoaded;
            Scene previousActive = SceneManager.GetActiveScene();
            Scene scene = alreadyLoaded
                ? SceneManager.GetSceneByPath(scenePath)
                : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);

            try
            {
                if (!scene.IsValid() || !scene.isLoaded) throw new Exception("Could not load " + scenePath);

                Transform environment = FindInScene(scene, "LevelRoot/Environment");
                if (environment == null) throw new Exception("LevelRoot/Environment missing in " + scenePath);

                Transform existing = environment.Find(GroupName);
                if (existing != null) Object.DestroyImmediate(existing.gameObject);

                var group = new GameObject(GroupName);
                SceneManager.MoveGameObjectToScene(group, scene);
                group.transform.SetParent(environment, false);
                group.transform.localPosition = Vector3.zero;
                group.transform.localRotation = Quaternion.identity;
                group.transform.localScale = Vector3.one;

                if (group.transform.rotation != Quaternion.identity || (group.transform.lossyScale - Vector3.one).sqrMagnitude > 1e-6f)
                {
                    Log.AppendLine("WARNING " + Path.GetFileName(scenePath) + ": Environment is rotated or scaled (" +
                        group.transform.rotation.eulerAngles + " / " + group.transform.lossyScale + "); overlay may be offset.");
                }

                // Everything is authored in world space, then converted through the group's world
                // position so a non-origin Environment cannot shift the layout.
                Vector3 origin = group.transform.position;
                Log.AppendLine(Path.GetFileName(scenePath) + ": Environment world position " + V(origin) + ".");

                int added = 0;
                added += AddQuad(group.transform, "Engraving", materials.Engraving, origin, quad,
                    new Vector3(0f, EngravingY, 0f), new Vector3(ArenaHalf * 2f, 1f, ArenaHalf * 2f), 0f);

                added += AddQuad(group.transform, "Rune_Centre", materials.RuneGreat, origin, disc,
                    new Vector3(0f, RuneY, 0f), new Vector3(19f, 1f, 19f), 0f);
                added += AddQuad(group.transform, "Rune_Ring_Outer", materials.RuneRingOuter, origin, disc,
                    new Vector3(0f, RuneY + .0004f, 0f), new Vector3(25f, 1f, 25f), 18f);
                added += AddQuad(group.transform, "Rune_Ring_Inner", materials.RuneRingInner, origin, disc,
                    new Vector3(0f, RuneY + .0008f, 0f), new Vector3(14.6f, 1f, 14.6f), 47f);

                float[] sigilAngles = { 15f, 41f, 68f, 94f };
                Vector2[] sigilCentres =
                {
                    new Vector2(8.6f, 8.6f), new Vector2(-8.6f, 8.6f),
                    new Vector2(8.6f, -8.6f), new Vector2(-8.6f, -8.6f)
                };
                string[] sigilNames = { "Rune_Sigil_NE", "Rune_Sigil_NW", "Rune_Sigil_SE", "Rune_Sigil_SW" };
                for (int i = 0; i < sigilCentres.Length; i++)
                {
                    added += AddQuad(group.transform, sigilNames[i], materials.RuneSigil, origin, disc,
                        new Vector3(sigilCentres[i].x, RuneY + .0002f, sigilCentres[i].y),
                        new Vector3(6.2f, 1f, 6.2f), sigilAngles[i]);
                }

                // Eight radial energy lanes: four on the axes, four on the diagonals.
                for (int i = 0; i < 8; i++)
                {
                    float angle = i * 45f;
                    float radians = angle * Mathf.Deg2Rad;
                    float radius = 11.5f;
                    var position = new Vector3(Mathf.Cos(radians) * radius, FlowY, Mathf.Sin(radians) * radius);
                    Material laneMaterial = i % 2 == 0 ? materials.FlowLane : materials.FlowCrack;
                    float length = i % 2 == 0 ? 15f : 12.5f;
                    added += AddQuad(group.transform, "Flow_Lane_" + i, laneMaterial, origin, quad,
                        position, new Vector3(1.2f, 1f, length), 90f - angle);
                }

                added += AddQuad(group.transform, "Pulse_Ring_A", materials.PulseRingA, origin, quad,
                    new Vector3(0f, PulseY, 0f), new Vector3(ArenaHalf * 1.7f, 1f, ArenaHalf * 1.7f), 0f);
                added += AddQuad(group.transform, "Pulse_Ring_B", materials.PulseRingB, origin, quad,
                    new Vector3(5.2f, PulseY + .0005f, -4.4f), new Vector3(ArenaHalf * 1.1f, 1f, ArenaHalf * 1.1f), 0f);

                // Floating runes: authored height, tilt and yaw; the animator only oscillates them.
                var hovers = new List<ArcaneFloorAnimator.HoverElement>();
                Vector2[] hoverSpots =
                {
                    new Vector2(4.6f, 2.2f), new Vector2(-3.9f, 5.1f), new Vector2(-5.4f, -2.6f),
                    new Vector2(2.9f, -5.8f), new Vector2(7.4f, -1.2f), new Vector2(-1.6f, 8.6f)
                };
                for (int i = 0; i < hoverSpots.Length; i++)
                {
                    float height = .2f + .075f * i;
                    float tilt = 14f + 4f * (i % 3);
                    float scale = 1.25f + .12f * (i % 4);
                    GameObject hover = CreateQuad(group.transform, "Hover_Rune_" + i, materials.RuneHover, origin, quad,
                        new Vector3(hoverSpots[i].x, height, hoverSpots[i].y), new Vector3(scale, 1f, scale), i * 37f);
                    hover.transform.localRotation = Quaternion.Euler(tilt, i * 37f, 0f);
                    added++;
                    hovers.Add(new ArcaneFloorAnimator.HoverElement
                    {
                        target = hover.transform,
                        bobAmplitude = .06f + .018f * (i % 3),
                        bobSpeed = .12f + .07f * (i % 3),
                        spinSpeed = 6f + 4f * (i % 4),
                        phase = i * 0.37f
                    });
                }

                if (addBoundaryStoneRunes) added += AddBoundaryStoneRunes(scene, group.transform, materials.RuneHover, origin, quad, hovers);

                added += AddMotes(group.transform, materials.Mote, origin, moteTexture);

                var animator = group.AddComponent<ArcaneFloorAnimator>();
                var so = new SerializedObject(animator);
                SerializedProperty elements = so.FindProperty("elements");
                if (elements == null) throw new Exception("ArcaneFloorAnimator.elements not found");
                elements.arraySize = hovers.Count;
                for (int i = 0; i < hovers.Count; i++)
                {
                    SerializedProperty element = elements.GetArrayElementAtIndex(i);
                    element.FindPropertyRelative("target").objectReferenceValue = hovers[i].target;
                    element.FindPropertyRelative("bobAmplitude").floatValue = hovers[i].bobAmplitude;
                    element.FindPropertyRelative("bobSpeed").floatValue = hovers[i].bobSpeed;
                    element.FindPropertyRelative("spinSpeed").floatValue = hovers[i].spinSpeed;
                    element.FindPropertyRelative("phase").floatValue = hovers[i].phase;
                }
                so.ApplyModifiedPropertiesWithoutUndo();

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("SaveScene failed for " + scenePath);

                Log.AppendLine($"{Path.GetFileName(scenePath)}: added {added} renderers under LevelRoot/Environment/{GroupName}; {hovers.Count} floating runes animated.");
            }
            finally
            {
                if (!alreadyLoaded && scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                if (previousActive.IsValid() && previousActive.isLoaded) SceneManager.SetActiveScene(previousActive);
            }
        }

        private static int AddBoundaryStoneRunes(Scene scene, Transform parent, Material material, Vector3 origin,
            Mesh quad, List<ArcaneFloorAnimator.HoverElement> hovers)
        {
            Transform stones = FindInScene(scene, "LevelRoot/Environment/CursedBoundaryStones");
            if (stones == null) return 0;

            int added = 0;
            int index = 0;
            foreach (Transform child in stones)
            {
                if (!child.name.StartsWith("StandingStone", StringComparison.Ordinal)) continue;

                // Step from the stone toward the arena centre so the glyph always hangs in open air.
                Vector3 world = child.position;
                Vector3 towardCentre = new Vector3(-world.x, 0f, -world.z);
                if (towardCentre.sqrMagnitude < .01f) continue;
                Vector3 spot = world + towardCentre.normalized * 1.9f;
                spot.y = .95f;

                GameObject rune = CreateQuad(parent, "Hover_Stone_" + index, material, origin, quad,
                    Vector3.zero, new Vector3(1.15f, 1f, 1.15f), 0f);
                rune.transform.position = spot;
                rune.transform.localRotation = Quaternion.Euler(72f, index * 61f, 0f);
                added++;
                hovers.Add(new ArcaneFloorAnimator.HoverElement
                {
                    target = rune.transform,
                    bobAmplitude = .05f,
                    bobSpeed = .17f,
                    spinSpeed = 9f,
                    phase = 1.3f + index * .9f
                });
                index++;
            }

            return added;
        }

        private static int AddMotes(Transform parent, Material mote, Vector3 origin, Texture2D texture)
        {
            int added = 0;

            // Ground-level motes: hug the floor, drift upward slowly and fade out well before eye level.
            added += AddParticleField(parent, "Motes_Ground", mote, origin, new Vector3(0f, .45f, 0f),
                new Vector3(ArenaHalf * 1.9f, .8f, ArenaHalf * 1.9f), rate: 5.5f, maxParticles: 90,
                lifetimeMin: 9f, lifetimeMax: 16f, speedMin: .05f, speedMax: .22f,
                sizeMin: .05f, sizeMax: .16f, rise: .06f, color: new Color(1f, 1f, 1f, .8f));

            // Atmospheric drift: sparse, larger, higher, so the arena volume reads as alive.
            added += AddParticleField(parent, "Motes_Atmosphere", mote, origin, new Vector3(0f, 3.4f, 0f),
                new Vector3(ArenaHalf * 1.9f, 5.5f, ArenaHalf * 1.9f), rate: 2.4f, maxParticles: 60,
                lifetimeMin: 14f, lifetimeMax: 24f, speedMin: .04f, speedMax: .16f,
                sizeMin: .04f, sizeMax: .12f, rise: -.03f, color: new Color(1f, 1f, 1f, .55f));

            return added;
        }

        private static int AddParticleField(Transform parent, string name, Material material, Vector3 origin,
            Vector3 centre, Vector3 volume, float rate, int maxParticles,
            float lifetimeMin, float lifetimeMax, float speedMin, float speedMax,
            float sizeMin, float sizeMax, float rise, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = (centre + origin) - parent.position;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.prewarm = true;
            main.playOnAwake = true;
            main.duration = 8f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetimeMin, lifetimeMax);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(color);
            main.gravityModifier = 0f;
            main.maxParticles = maxParticles;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = rate;
            emission.enabled = true;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = volume;

            ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-.02f, .02f);
            velocity.y = new ParticleSystem.MinMaxCurve(rise * .5f, rise * 1.5f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.02f, .02f);

            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, .25f), new GradientAlphaKey(1f, .7f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, .55f, 1f, 1f));

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.alignment = ParticleSystemRenderSpace.View;

            system.Play(true);
            return 1;
        }

        private static int AddQuad(Transform parent, string name, Material material, Vector3 origin, Mesh mesh,
            Vector3 worldPosition, Vector3 size, float yawDegrees)
        {
            CreateQuad(parent, name, material, origin, mesh, worldPosition, size, yawDegrees);
            return 1;
        }

        private static GameObject CreateQuad(Transform parent, string name, Material material, Vector3 origin, Mesh mesh,
            Vector3 worldPosition, Vector3 size, float yawDegrees)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = (worldPosition + origin) - parent.position;
            go.transform.localRotation = Quaternion.Euler(0f, yawDegrees, 0f);
            go.transform.localScale = size;

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return go;
        }

        // ------------------------------------------------------------------ helpers

        private static Transform FindInScene(Scene scene, string path)
        {
            string[] parts = path.Split('/');
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name != parts[0]) continue;
                Transform current = root.transform;
                for (int i = 1; i < parts.Length && current != null; i++) current = current.Find(parts[i]);
                return current;
            }
            return null;
        }

        private static void SetFloat(Material material, string property, float value)
        {
            if (!material.HasProperty(property)) throw new Exception(material.name + " has no property " + property);
            material.SetFloat(property, value);
        }

        private static void SetColor(Material material, string property, Color value)
        {
            if (!material.HasProperty(property)) throw new Exception(material.name + " has no property " + property);
            material.SetColor(property, value);
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static string C(Color c) => $"({F(c.r)},{F(c.g)},{F(c.b)})";
        private static string V(Vector3 v) => $"({F(v.x)},{F(v.y)},{F(v.z)})";
        private static string F(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);

        private static void WriteReport()
        {
            try
            {
                string full = Path.GetFullPath(ReportPath);
                string directory = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(full, Log.ToString());
            }
            catch (Exception error)
            {
                Debug.LogError("[ArcaneFloorSetup] Could not write report: " + error.Message);
            }
        }
    }
}
