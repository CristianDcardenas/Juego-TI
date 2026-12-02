using System.Collections.Generic;
using System.Text;
using JuegoTI.Combat;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace JuegoTI.EditorTools
{
    // Visual-only authoring pass for the first-person weapon.
    //
    // Replaces the Phase 3 graybox rifle (five unit cubes scaled into place) with a detailed,
    // materials-driven tactical carbine, while leaving every gameplay touch point exactly as it was:
    // HitscanWeapon (damage 25 / interval .25 / camera-forward hitscan), its camera+input+health
    // references, the MuzzleFlash feedback object it toggles, and the WeaponRoot placement chain.
    //
    // The parts are authored at final size with localScale 1, so the prefab no longer relies on
    // non-uniform primitive scaling to reach believable proportions. Geometry comes from the existing
    // Phase 7 procedural library (MeshBuilder / MeshGen), saved as reusable Mesh assets rather than
    // generated at runtime, and the six materials follow Phase 7AssetGen's URP Lit convention.
    public static class WeaponVisualSetup
    {
        private const string PlayerPrefab = "Assets/Game/Prefabs/Player/Player.prefab";
        private const string MeshFolder = "Assets/Game/Models/Weapon";
        private const string MatFolder = "Assets/Game/Materials/Weapon";

        // Height of the bore axis in weapon-local space. Barrel, brake, muzzle and flash all share it.
        private const float BoreY = .018f;

        // Exact center of the open holographic reflex sight window & glowing aiming dot.
        // WeaponFeelController aligns ADS to -SightCenterY so the dot sits dead-center on the camera ray.
        public const float SightCenterY = .122f;
        public const float SightCenterZ = -.048f;

        // Raised .025 and pushed .05 forward from the Phase 3 value (.22, -.20, .40): the grip,
        // trigger guard and magwell now clear the bottom of the frame instead of falling outside it,
        // and the optic still sits well below the reticle. FOV, sensitivity and aiming are untouched.
        private static readonly Vector3 WeaponRootLocal = new Vector3(.22f, -.175f, .45f);

        [MenuItem("Tools/JuegoTI/Weapon Visual Setup")]
        public static void Run()
        {
            Debug.Log(Execute());
        }

        public static string Execute()
        {
            var report = new StringBuilder();
            report.AppendLine("WEAPON VISUAL SETUP");
            EnsureFolder(MeshFolder);
            EnsureFolder(MatFolder);

            var meshes = BuildMeshes(report);
            var mats = BuildMaterials(report);
            Install(report, meshes, mats);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return report.ToString();
        }

        // ------------------------------------------------------------------ geometry

        private static Dictionary<string, Mesh> BuildMeshes(StringBuilder report)
        {
            var meshes = new Dictionary<string, Mesh>();

            // ---- Receiver: upper + lower + magwell, trigger group, charging handle, controls ----
            {
                var mb = new MeshBuilder();
                Box(mb, c(0, .028f, -.030f), s(.082f, .066f, .250f), .0060f);       // upper receiver
                Box(mb, c(0, .062f, -.030f), s(.060f, .014f, .250f), .0030f);       // top deck
                Box(mb, c(-.0425f, .024f, -.030f), s(.005f, .044f, .186f), .0040f); // raised side panel
                Box(mb, c(0, -.030f, -.055f), s(.066f, .052f, .180f), .0060f);      // lower receiver
                Box(mb, c(0, -.046f, -.008f), s(.058f, .052f, .082f), .0060f);      // magwell
                Box(mb, c(0, -.076f, .014f), s(.020f, .030f, .013f), .0020f);       // trigger guard front
                Box(mb, c(0, -.088f, -.019f), s(.020f, .011f, .068f), .0020f);      // trigger guard floor
                Box(mb, c(0, -.076f, -.052f), s(.020f, .026f, .013f), .0020f);      // trigger guard rear
                Box(mb, c(0, .040f, -.148f), s(.042f, .016f, .026f), .0030f);       // charging handle
                Box(mb, c(-.0375f, -.008f, -.012f), s(.008f, .014f, .026f), .0020f);// bolt catch
                Box(mb, c(-.0375f, -.026f, -.058f), s(.010f, .012f, .030f), .0020f);// fire selector
                meshes["Wpn_Receiver"] = Save(mb, "Wpn_Receiver", report);
            }

            // ---- Top rail: continuous spine plus individual picatinny teeth ----
            {
                var mb = new MeshBuilder();
                Box(mb, c(0, .072f, .075f), s(.034f, .010f, .520f), .0015f);
                for (int i = 0; i <= 20; i++)
                    Box(mb, c(0, .081f, -.176f + i * .0253f), s(.040f, .008f, .013f), .0008f);
                meshes["Wpn_TopRail"] = Save(mb, "Wpn_TopRail", report);
            }

            // ---- Handguard: capped top/bottom plates braced by ribs, so the windows read as vents ----
            {
                var mb = new MeshBuilder();
                Box(mb, c(0, .022f, .086f), s(.070f, .078f, .014f), .0050f);        // rear cap
                Box(mb, c(0, .022f, .334f), s(.070f, .078f, .014f), .0050f);        // front cap
                Box(mb, c(0, .048f, .210f), s(.070f, .022f, .234f), .0050f);        // top plate
                Box(mb, c(0, -.008f, .210f), s(.070f, .020f, .234f), .0050f);       // bottom plate
                for (int i = 0; i < 4; i++)
                    Box(mb, c(0, .022f, .126f + i * .054f), s(.070f, .056f, .018f), .0040f);
                meshes["Wpn_Handguard"] = Save(mb, "Wpn_Handguard", report);
            }

            // ---- Barrel: tapered tube plus a ribbed muzzle brake ----
            {
                var mb = new MeshBuilder();
                MeshGen.Tube(mb, MeshGen.Spine(c(0, BoreY, .290f), Vector3.forward, .142f, 4, Vector3.zero, 11, 0f),
                    MeshGen.Radii(.0148f, .0138f, 4, 1f), 12, 1f, 11, 0f, true, true, 0f, 0f);

                // The brake alternates wide/narrow rings; the narrow ones read as the vent gaps.
                var zs = new[] { .432f, .437f, .442f, .447f, .452f, .457f, .462f, .467f, .471f, .474f };
                var rs = new[] { .0215f, .0215f, .0172f, .0172f, .0218f, .0218f, .0172f, .0172f, .0225f, .0225f };
                var spine = new List<Vector3>();
                var radii = new List<float>();
                for (int i = 0; i < zs.Length; i++) { spine.Add(c(0, BoreY, zs[i])); radii.Add(rs[i]); }
                MeshGen.Tube(mb, spine, radii, 12, 1f, 12, 0f, true, true, 0f, 0f);
                meshes["Wpn_Barrel"] = Save(mb, "Wpn_Barrel", report);
            }

            // ---- Open-frame holographic reflex optic (wide clear sight window for true ADS) ----
            {
                var mb = new MeshBuilder();
                // Low-profile Picatinny clamp & riser base (stays strictly below window floor at Y=0.097)
                Box(mb, c(0, .0855f, -.048f), s(.044f, .013f, .072f), .0020f);       // rail mount base
                Box(mb, c(0, .0935f, -.048f), s(.052f, .006f, .062f), .0015f);       // lower emitter deck
                Box(mb, c(0, .0930f, -.016f), s(.038f, .010f, .016f), .0020f);       // front battery cap (low)
                Box(mb, c(-.0245f, .0875f, -.058f), s(.006f, .009f, .018f), .0012f); // left adjustment pod
                Box(mb, c(.0245f, .0875f, -.046f), s(.005f, .008f, .012f), .0012f);  // right clamp nut

                // Slim open protective hood framing a 5.4 cm x 4.7 cm unobstructed window centered at Y=0.122
                Box(mb, c(-.0295f, .1215f, -.048f), s(.0046f, .048f, .044f), .0012f); // left wall
                Box(mb, c(.0295f, .1215f, -.048f), s(.0046f, .048f, .044f), .0012f);  // right wall
                Box(mb, c(0, .1475f, -.048f), s(.0636f, .0044f, .042f), .0012f);      // top hood arch
                // Sleek angled upper corners
                BoxR(mb, c(-.0248f, .1428f, -.048f), s(.0095f, .0042f, .040f), Quaternion.Euler(0f, 0f, 42f), .0008f);
                BoxR(mb, c(.0248f, .1428f, -.048f), s(.0095f, .0042f, .040f), Quaternion.Euler(0f, 0f, -42f), .0008f);
                meshes["Wpn_Optic"] = Save(mb, "Wpn_Optic", report);

                // Wafer-thin transparent anti-reflective reflex glass filling only the open window
                var glass = new MeshBuilder();
                Box(glass, c(0, SightCenterY, SightCenterZ), s(.054f, .046f, .0010f), .0002f);
                meshes["Wpn_OpticLens"] = Save(glass, "Wpn_OpticLens", report);

                // 3D Holographic reticle centered exactly at (0, SightCenterY, SightCenterZ + 0.002):
                // crisp center dot + open-top side/bottom brackets for effortless headshot tracking.
                var ret = new MeshBuilder();
                Box(ret, c(0, SightCenterY, SightCenterZ + .002f), s(.0020f, .0020f, .0006f), .0002f);           // center dot
                Box(ret, c(-.0090f, SightCenterY, SightCenterZ + .002f), s(.0048f, .0009f, .0005f), .0001f);     // left tick
                Box(ret, c(.0090f, SightCenterY, SightCenterZ + .002f), s(.0048f, .0009f, .0005f), .0001f);      // right tick
                Box(ret, c(0, SightCenterY - .0090f, SightCenterZ + .002f), s(.0009f, .0048f, .0005f), .0001f);  // bottom tick
                meshes["Wpn_OpticReticle"] = Save(ret, "Wpn_OpticReticle", report);
            }

            // ---- Folded-down low-profile backup front sight (stays completely clear of the ADS sight line) ----
            {
                var mb = new MeshBuilder();
                Box(mb, c(0, .0805f, .304f), s(.024f, .007f, .028f), .0015f);        // low folded base
                Box(mb, c(0, .0840f, .292f), s(.016f, .0045f, .020f), .0010f);       // folded leaf flush with rail
                meshes["Wpn_FrontSight"] = Save(mb, "Wpn_FrontSight", report);
            }

            // ---- Stock: buffer tube into an adjustable-pattern buttstock ----
            {
                var mb = new MeshBuilder();
                MeshGen.Tube(mb, MeshGen.Spine(c(0, .014f, -.120f), Vector3.back, .110f, 3, Vector3.zero, 21, 0f),
                    MeshGen.Radii(.0215f, .0215f, 3, 1f), 12, 1f, 21, 0f, true, true, 0f, 0f);
                Box(mb, c(0, .030f, -.272f), s(.046f, .024f, .116f), .0050f);       // comb
                Box(mb, c(0, -.016f, -.274f), s(.048f, .056f, .112f), .0050f);      // stock body
                Box(mb, c(0, -.016f, -.332f), s(.048f, .090f, .018f), .0040f);      // rear support
                Box(mb, c(0, -.056f, -.296f), s(.044f, .022f, .078f), .0040f);      // lower brace
                Box(mb, c(-.026f, .006f, -.240f), s(.008f, .014f, .014f), .0020f);  // sling socket
                meshes["Wpn_Stock"] = Save(mb, "Wpn_Stock", report);
            }

            // ---- Pistol grip + sleek angled foregrip under handguard ----
            {
                var mb = new MeshBuilder();
                BoxR(mb, c(0, -.066f, -.080f), s(.042f, .056f, .058f), Quaternion.Euler(12f, 0f, 0f), .0050f);
                BoxR(mb, c(0, -.112f, -.092f), s(.038f, .060f, .050f), Quaternion.Euler(16f, 0f, 0f), .0050f);
                for (int i = 0; i < 3; i++)
                    BoxR(mb, c(0, -.058f - i * .018f, -.056f - i * .006f), s(.040f, .008f, .012f),
                        Quaternion.Euler(12f, 0f, 0f), .0015f);
                // Angled tactical foregrip under handguard
                Box(mb, c(0, -.024f, .210f), s(.036f, .012f, .112f), .0030f);
                BoxR(mb, c(0, -.042f, .220f), s(.034f, .026f, .074f), Quaternion.Euler(-18f, 0f, 0f), .0040f);
                meshes["Wpn_Grip"] = Save(mb, "Wpn_Grip", report);
            }

            // ---- Magazine: four raked segments that read as a curved body ----
            {
                var mb = new MeshBuilder();
                BoxR(mb, c(0, -.092f, -.024f), s(.044f, .042f, .072f), Quaternion.Euler(3f, 0f, 0f), .0035f);
                BoxR(mb, c(0, -.130f, -.018f), s(.044f, .038f, .070f), Quaternion.Euler(7f, 0f, 0f), .0035f);
                BoxR(mb, c(0, -.161f, -.010f), s(.044f, .034f, .068f), Quaternion.Euler(11f, 0f, 0f), .0035f);
                BoxR(mb, c(0, -.188f, -.001f), s(.044f, .030f, .066f), Quaternion.Euler(15f, 0f, 0f), .0035f);
                meshes["Wpn_Magazine"] = Save(mb, "Wpn_Magazine", report);
            }

            // ---- Rubber: recoil pad and magazine floorplate ----
            {
                var mb = new MeshBuilder();
                Box(mb, c(0, -.014f, -.350f), s(.050f, .100f, .014f), .0050f);
                BoxR(mb, c(0, -.204f, .006f), s(.048f, .012f, .070f), Quaternion.Euler(15f, 0f, 0f), .0030f);
                BoxR(mb, c(0, -.152f, -.104f), s(.040f, .014f, .052f), Quaternion.Euler(16f, 0f, 0f), .0030f);
                meshes["Wpn_Rubber"] = Save(mb, "Wpn_Rubber", report);
            }

            // ---- Steel detail pass: trigger blade, screws, pins, charging-handle latch ----
            {
                var mb = new MeshBuilder();
                Box(mb, c(0, -.072f, -.028f), s(.008f, .026f, .008f), .0010f);       // trigger blade
                Box(mb, c(-.0355f, .010f, .086f), s(.006f, .006f, .006f), .0012f);   // handguard screw
                Box(mb, c(-.0355f, .010f, .334f), s(.006f, .006f, .006f), .0012f);   // handguard screw
                Box(mb, c(-.0365f, -.010f, -.030f), s(.006f, .006f, .006f), .0012f); // receiver pin
                Box(mb, c(-.0365f, -.022f, -.120f), s(.006f, .006f, .006f), .0012f);// receiver pin
                Box(mb, c(-.028f, .040f, -.148f), s(.012f, .012f, .012f), .0015f);   // charging latch
                meshes["Wpn_Details"] = Save(mb, "Wpn_Details", report);
            }

            return meshes;
        }

        // ------------------------------------------------------------------ materials

        private static Dictionary<string, Material> BuildMaterials(StringBuilder report)
        {
            var mats = new Dictionary<string, Material>();

            // Metallic is kept very low. A viewmodel has no reflection probe of its own, so a
            // metallic surface gets almost no diffuse and collapses onto the same dim value as its
            // neighbours — that flattening, not the lighting, is what made the first pass read as a
            // single silhouette. Albedo does the tonal work; smoothness carries the material feel.
            mats["Gunmetal"] = Lit("Wpn_Gunmetal", new Color(.400f, .415f, .450f), .50f, .10f,
                new Color(.022f, .023f, .026f));
            // Matte polymer furniture: stock, grip.
            mats["Polymer"] = Lit("Wpn_Polymer", new Color(.170f, .174f, .186f), .30f, .00f,
                new Color(.010f, .010f, .011f));
            // Satin steel: barrel, brake, trigger, screws and pins.
            mats["Steel"] = Lit("Wpn_Steel", new Color(.620f, .635f, .670f), .62f, .15f,
                new Color(.030f, .031f, .034f));
            // Graphite handguard and magazine: distinct from both the receiver and the polymer.
            mats["Graphite"] = Lit("Wpn_Graphite", new Color(.260f, .268f, .288f), .42f, .05f,
                new Color(.015f, .015f, .017f));
            // Near-black rubber for the recoil pad, floorplate and grip furniture.
            mats["Rubber"] = Lit("Wpn_Rubber", new Color(.085f, .085f, .090f), .16f, .00f,
                new Color(.006f, .006f, .007f));
            // True see-through coated reflex optic glass (transparent URP Lit with subtle cool sheen)
            mats["Glass"] = TransparentGlass("Wpn_OpticGlass", new Color(.22f, .72f, .88f, .085f));
            // Vivid glowing holographic reticle material (URP Unlit, high contrast day & night)
            mats["Reticle"] = UnlitReticle("Wpn_OpticReticle", new Color(1f, .34f, .16f, .96f));

            foreach (var kv in mats)
            {
                var m = kv.Value;
                report.AppendLine(string.Format("  material {0}: shader={1}", m.name, m.shader != null ? m.shader.name : "null"));
            }
            return mats;
        }

        private static Material TransparentGlass(string name, Color tint)
        {
            string path = MatFolder + "/" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", tint);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
            mat.SetFloat("_Smoothness", .92f);
            mat.SetFloat("_Metallic", .05f);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_EMISSION");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material UnlitReticle(string name, Color color)
        {
            string path = MatFolder + "/" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent + 5;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material Lit(string name, Color baseColor, float smoothness, float metallic, Color emission)
        {
            string path = MatFolder + "/" + name + ".mat";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 1f);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 1f);
            // A very low emission floor keeps the viewmodel silhouette readable at night without
            // reading as a glowing part; the camera has no post-processing, so there is no bloom.
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------ prefab install

        private static void Install(StringBuilder report, Dictionary<string, Mesh> meshes, Dictionary<string, Material> mats)
        {
            var root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                var weaponRoot = root.transform.Find("CameraRoot/MainCamera/WeaponRoot");
                Require(weaponRoot != null, "WeaponRoot missing from Player.prefab");
                var rifle = weaponRoot.Find("RiflePlaceholder");
                Require(rifle != null, "RiflePlaceholder missing from Player.prefab");
                var flash = rifle.Find("MuzzleFlash");
                Require(flash != null, "MuzzleFlash missing: it is the HitscanWeapon feedback reference");

                // Clear the graybox parts (and any part a previous run of this tool created), keeping
                // only MuzzleFlash so the serialized HitscanWeapon reference stays valid.
                for (int i = rifle.childCount - 1; i >= 0; i--)
                {
                    var child = rifle.GetChild(i);
                    if (child == flash) continue;
                    report.AppendLine("  removed " + child.name);
                    Object.DestroyImmediate(child.gameObject);
                }

                weaponRoot.localPosition = WeaponRootLocal;
                rifle.localPosition = Vector3.zero;
                rifle.localRotation = Quaternion.identity;
                rifle.localScale = Vector3.one;
                flash.localPosition = new Vector3(0f, BoreY, .468f);

                Part(rifle, "Receiver", meshes["Wpn_Receiver"], mats["Gunmetal"]);
                Part(rifle, "Handguard", meshes["Wpn_Handguard"], mats["Graphite"]);
                Part(rifle, "TopRail", meshes["Wpn_TopRail"], mats["Gunmetal"]);
                Part(rifle, "Barrel", meshes["Wpn_Barrel"], mats["Steel"]);
                Part(rifle, "Optic", meshes["Wpn_Optic"], mats["Gunmetal"]);
                Part(rifle, "OpticLens", meshes["Wpn_OpticLens"], mats["Glass"]);
                Part(rifle, "OpticReticle", meshes["Wpn_OpticReticle"], mats["Reticle"]);
                Part(rifle, "FrontSight", meshes["Wpn_FrontSight"], mats["Gunmetal"]);
                Part(rifle, "Stock", meshes["Wpn_Stock"], mats["Polymer"]);
                Part(rifle, "Grip", meshes["Wpn_Grip"], mats["Polymer"]);
                Part(rifle, "Magazine", meshes["Wpn_Magazine"], mats["Graphite"]);
                Part(rifle, "RubberFurniture", meshes["Wpn_Rubber"], mats["Rubber"]);
                Part(rifle, "SteelDetails", meshes["Wpn_Details"], mats["Steel"]);
                flash.SetAsLastSibling();

                var hitscan = root.GetComponentInChildren<HitscanWeapon>(true);
                Require(hitscan != null, "HitscanWeapon missing from Player.prefab");
                var weaponSo = new SerializedObject(hitscan);
                Require(weaponSo.FindProperty("muzzleFlash").objectReferenceValue == flash.gameObject,
                    "The HitscanWeapon muzzleFlash reference would be broken by the rebuild");
                ReportGameplayUnchanged(report, weaponSo);

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            Verify(report);
        }

        private static void Verify(StringBuilder report)
        {
            var saved = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            Require(saved != null, "Player.prefab could not be reloaded");

            var weaponRoot = saved.transform.Find("CameraRoot/MainCamera/WeaponRoot");
            Require(weaponRoot != null, "WeaponRoot lost after save");
            var rifle = weaponRoot.Find("RiflePlaceholder");
            Require(rifle != null, "RiflePlaceholder lost after save");

            var renderers = rifle.GetComponentsInChildren<MeshRenderer>(true);
            int tris = 0, verts = 0;
            foreach (var r in renderers)
            {
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                tris += mf.sharedMesh.triangles.Length / 3;
                verts += mf.sharedMesh.vertexCount;
                Require(r.sharedMaterial != null, r.name + " has no material");
                Require(r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Universal Render Pipeline"),
                    r.name + " is not on a URP shader");
            }
            report.AppendLine(string.Format("  installed {0} renderers, {1} triangles, {2} vertices under RiflePlaceholder",
                renderers.Length, tris, verts));
            report.AppendLine("  WeaponRoot localPosition = " + weaponRoot.localPosition);

            var hitscan = saved.GetComponentInChildren<HitscanWeapon>(true);
            Require(hitscan != null, "HitscanWeapon lost after save");
            var so = new SerializedObject(hitscan);
            var flashRef = so.FindProperty("muzzleFlash").objectReferenceValue as GameObject;
            Require(flashRef != null, "muzzleFlash reference is null after save");
            Require(flashRef.transform.parent == rifle, "muzzleFlash no longer parented to RiflePlaceholder");
            report.AppendLine("  muzzleFlash -> " + PathOf(flashRef.transform));
            ReportGameplayUnchanged(report, so);

            var cam = saved.GetComponentInChildren<Camera>(true);
            Require(cam != null, "gameplay camera lost");
            report.AppendLine(string.Format("  camera fov {0} near {1} (unchanged)", cam.fieldOfView, cam.nearClipPlane));

            var colliders = rifle.GetComponentsInChildren<Collider>(true);
            Require(colliders.Length == 0, "weapon parts must be collider-free");
            report.AppendLine("DONE: prefab saved, " + colliders.Length + " colliders on the weapon.");
        }

        private static void ReportGameplayUnchanged(StringBuilder report, SerializedObject weaponSo)
        {
            Require(Mathf.Approximately(weaponSo.FindProperty("damage").floatValue, 25f), "damage changed");
            Require(Mathf.Approximately(weaponSo.FindProperty("fireInterval").floatValue, .25f), "fireInterval changed");
            Require(weaponSo.FindProperty("gameplayCamera").objectReferenceValue != null, "camera reference lost");
            Require(weaponSo.FindProperty("input").objectReferenceValue != null, "input reference lost");
            Require(weaponSo.FindProperty("health").objectReferenceValue != null, "health reference lost");
            Require(weaponSo.FindProperty("impactMaterial").objectReferenceValue != null, "impact material lost");
            report.AppendLine(string.Format("  HitscanWeapon intact: damage {0}, fireInterval {1}, range {2}",
                weaponSo.FindProperty("damage").floatValue,
                weaponSo.FindProperty("fireInterval").floatValue,
                weaponSo.FindProperty("range").floatValue));
        }

        // ------------------------------------------------------------------ helpers

        private static void Part(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            // Matches the Phase 3 graybox convention: the viewmodel casts no shadow of its own.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Mesh Save(MeshBuilder mb, string name, StringBuilder report)
        {
            string path = MeshFolder + "/" + name + ".asset";
            var built = mb.Build(name);
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(built, existing);
                Object.DestroyImmediate(built);
                built = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(built, path);
            }
            EditorUtility.SetDirty(built);
            report.AppendLine(string.Format("  mesh {0}: {1} tris, {2} verts", name,
                built.triangles.Length / 3, built.vertexCount));
            return built;
        }

        private static Vector3 c(float x, float y, float z) { return new Vector3(x, y, z); }

        private static Vector3 s(float x, float y, float z) { return new Vector3(x, y, z); }

        private static void Box(MeshBuilder mb, Vector3 centre, Vector3 size, float bevel)
        {
            mb.Box(centre, size, Quaternion.identity, 1f, bevel);
        }

        private static void BoxR(MeshBuilder mb, Vector3 centre, Vector3 size, Quaternion rotation, float bevel)
        {
            mb.Box(centre, size, rotation, 1f, bevel);
        }

        private static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (var p = t.parent; p != null; p = p.parent) sb.Insert(0, p.name + "/");
            return sb.ToString();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = path.Substring(0, path.LastIndexOf('/'));
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(path.LastIndexOf('/') + 1));
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new System.InvalidOperationException("[WeaponVisualSetup] " + message);
        }
    }
}
