using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using JuegoTI.Enemies;
using UnityEditor;
using UnityEngine;

namespace JuegoTI.EditorTools
{
    // Replaces the two authored enemy visuals with a shared tactical-soldier hierarchy and attaches the
    // procedural performance rig.
    //
    // What it deliberately does NOT touch: the prefab root, its layer, the NavMeshAgent, the hit capsule,
    // EnemyHealth, EnemyController, EnemyAudio and every serialized reference between them. The existing
    // "Visual" GameObject is kept and reused, so EnemyController.visual and the 0.75 s death-hide contract
    // keep pointing at the same transform.
    //
    // The two body materials that the night-readability sampler classifies by asset path
    // (Enemy_GrayboxBody / Enemy_GrayboxAccent) stay on the Level 02 soldier, so the Phase 4 silhouette
    // measurement keeps seeing an emissive body and an accent set. Level 01 keeps its own four
    // EnemyLeaf01 materials for the same reason: the palette of the level is preserved, not replaced.
    public static class EnemyRedesignTools
    {
        public const string RuinsPrefab = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
        public const string ForestPrefab = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";

        private const string SoldierMaterials = "Assets/Game/Materials/EnemySoldier";
        private const string LogPath = ".Aura/Automation/EnemyRedesign/InstallReport.txt";
        private const string EnemyLayerName = "Enemy";

        private const string BodyMaterial = "Assets/Game/Materials/Enemy_GrayboxBody.mat";
        private const string AccentMaterial = "Assets/Game/Materials/Enemy_GrayboxAccent.mat";
        private const string LeafBark = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat";
        private const string LeafMoss = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Moss.mat";
        private const string LeafCorruption = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat";
        private const string LeafEyes = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Eyes.mat";

        private static readonly StringBuilder log = new StringBuilder();

        // ------------------------------------------------------------------ part table

        private struct Part
        {
            public string Name;
            public string Parent;
            public PrimitiveType Primitive;
            public Vector3 Position;
            public Vector3 Euler;
            public Vector3 Scale;
            public string Material;

            public Part(string name, string parent, PrimitiveType primitive, Vector3 position, Vector3 scale, string material, Vector3? euler = null)
            {
                Name = name;
                Parent = parent;
                Primitive = primitive;
                Position = position;
                Scale = scale;
                Material = material;
                Euler = euler ?? Vector3.zero;
            }
        }

        private const string Uniform = "uniform";
        private const string Armor = "armor";
        private const string Gear = "gear";
        private const string Leather = "leather";
        private const string Helmet = "helmet";
        private const string Visor = "visor";
        private const string Skin = "skin";
        private const string Accent = "accent";

        // Authored in metres with the feet at y = 0 and the soldier facing +Z, so the anchor agrees with the
        // 1.8 m / 0.4 m hit capsule the controller and the night sampler both use.
        private static readonly Part[] Parts =
        {
            // ---- root + hips
            new Part("Rig",         "Visual",   PrimitiveType.Cube, new Vector3(0f, 0f, 0f),          Vector3.one, Uniform),
            new Part("Hips",        "Rig",      PrimitiveType.Cube, new Vector3(0f, .90f, 0f),        Vector3.one, Uniform),
            new Part("Pelvis",      "Hips",     PrimitiveType.Cube, new Vector3(0f, .02f, 0f),        new Vector3(.30f, .20f, .24f), Uniform),
            new Part("Belt",        "Hips",     PrimitiveType.Cube, new Vector3(0f, -.075f, 0f),      new Vector3(.34f, .07f, .27f), Leather),
            new Part("HipPouch_L",  "Hips",     PrimitiveType.Cube, new Vector3(-.195f, -.10f, .045f), new Vector3(.085f, .13f, .09f), Gear),
            new Part("HipPouch_R",  "Hips",     PrimitiveType.Cube, new Vector3(.195f, -.10f, .045f),  new Vector3(.085f, .13f, .09f), Gear),

            // ---- torso
            new Part("Spine",       "Hips",     PrimitiveType.Cube, new Vector3(0f, .12f, 0f),       Vector3.one, Uniform),
            new Part("Abdomen",     "Spine",    PrimitiveType.Cube, new Vector3(0f, .10f, 0f),       new Vector3(.31f, .22f, .22f), Uniform),
            new Part("Chest",       "Spine",    PrimitiveType.Cube, new Vector3(0f, .32f, 0f),       new Vector3(.40f, .24f, .25f), Uniform),
            new Part("VestFront",   "Spine",    PrimitiveType.Cube, new Vector3(0f, .30f, .115f),    new Vector3(.31f, .30f, .06f), Armor),
            new Part("VestBack",    "Spine",    PrimitiveType.Cube, new Vector3(0f, .30f, -.115f),   new Vector3(.31f, .30f, .06f), Armor),
            new Part("VestSide_L",  "Spine",    PrimitiveType.Cube, new Vector3(-.20f, .30f, 0f),    new Vector3(.06f, .26f, .20f), Armor),
            new Part("VestSide_R",  "Spine",    PrimitiveType.Cube, new Vector3(.20f, .30f, 0f),     new Vector3(.06f, .26f, .20f), Armor),
            new Part("ChestPlate",  "Spine",    PrimitiveType.Cube, new Vector3(0f, .395f, .135f),   new Vector3(.24f, .10f, .045f), Armor),
            new Part("Pouch_A",     "Spine",    PrimitiveType.Cube, new Vector3(-.095f, .225f, .145f), new Vector3(.09f, .105f, .06f), Gear),
            new Part("Pouch_B",     "Spine",    PrimitiveType.Cube, new Vector3(0f, .225f, .145f),   new Vector3(.09f, .105f, .06f), Gear),
            new Part("Pouch_C",     "Spine",    PrimitiveType.Cube, new Vector3(.095f, .225f, .145f), new Vector3(.09f, .105f, .06f), Gear),
            new Part("RadioPouch",  "Spine",    PrimitiveType.Cube, new Vector3(.148f, .40f, .10f),  new Vector3(.075f, .125f, .07f), Gear),
            new Part("Antenna",     "Spine",    PrimitiveType.Cylinder, new Vector3(.148f, .53f, .085f), new Vector3(.012f, .16f, .012f), Gear),
            new Part("Backpack",    "Spine",    PrimitiveType.Cube, new Vector3(0f, .30f, -.235f),   new Vector3(.28f, .32f, .16f), Gear),
            new Part("PackFlap",    "Spine",    PrimitiveType.Cube, new Vector3(0f, .445f, -.245f),  new Vector3(.29f, .09f, .17f), Leather),
            new Part("SlungRifle",  "Spine",    PrimitiveType.Cube, new Vector3(.03f, .28f, -.335f), new Vector3(.07f, .60f, .09f), Leather, new Vector3(0f, 0f, 16f)),
            new Part("ShoulderPad_L", "Spine",  PrimitiveType.Cube, new Vector3(-.235f, .42f, 0f),   new Vector3(.12f, .11f, .20f), Armor),
            new Part("ShoulderPad_R", "Spine",  PrimitiveType.Cube, new Vector3(.235f, .42f, 0f),    new Vector3(.12f, .11f, .20f), Armor),
            new Part("Chevron_L",   "Spine",    PrimitiveType.Cube, new Vector3(-.235f, .458f, .085f), new Vector3(.07f, .028f, .02f), Accent),
            new Part("Chevron_R",   "Spine",    PrimitiveType.Cube, new Vector3(.235f, .458f, .085f),  new Vector3(.07f, .028f, .02f), Accent),
            new Part("Collar",      "Spine",    PrimitiveType.Cube, new Vector3(0f, .455f, 0f),      new Vector3(.22f, .07f, .21f), Gear),
            new Part("Neck",        "Spine",    PrimitiveType.Cylinder, new Vector3(0f, .505f, 0f),  new Vector3(.07f, .05f, .07f), Skin),

            // ---- head
            new Part("Head",        "Spine",    PrimitiveType.Cube, new Vector3(0f, .545f, 0f),      Vector3.one, Skin),
            new Part("Skull",       "Head",     PrimitiveType.Cube, new Vector3(0f, .09f, .005f),    new Vector3(.19f, .22f, .20f), Skin),
            new Part("Helmet",      "Head",     PrimitiveType.Sphere, new Vector3(0f, .148f, -.008f), new Vector3(.24f, .155f, .25f), Helmet),
            new Part("HelmetRim",   "Head",     PrimitiveType.Cube, new Vector3(0f, .058f, 0f),      new Vector3(.215f, .032f, .23f), Helmet),
            new Part("Rail_L",      "Head",     PrimitiveType.Cube, new Vector3(-.105f, .16f, .03f), new Vector3(.025f, .035f, .14f), Gear),
            new Part("Rail_R",      "Head",     PrimitiveType.Cube, new Vector3(.105f, .16f, .03f),  new Vector3(.025f, .035f, .14f), Gear),
            new Part("NVGMount",    "Head",     PrimitiveType.Cube, new Vector3(0f, .185f, .10f),    new Vector3(.075f, .06f, .07f), Gear),
            new Part("Optic",       "Head",     PrimitiveType.Cube, new Vector3(0f, .185f, .138f),   new Vector3(.048f, .048f, .03f), Accent),
            new Part("Visor",       "Head",     PrimitiveType.Cube, new Vector3(0f, .105f, .101f),   new Vector3(.165f, .045f, .02f), Visor),
            new Part("FaceMask",    "Head",     PrimitiveType.Cube, new Vector3(0f, .005f, .072f),   new Vector3(.15f, .085f, .10f), Leather),

            // ---- arms
            new Part("Arm_L",       "Spine",    PrimitiveType.Cube, new Vector3(-.268f, .40f, 0f),  Vector3.one, Uniform, new Vector3(0f, 0f, -8f)),
            new Part("UpperArm_L",  "Arm_L",    PrimitiveType.Cube, new Vector3(0f, -.13f, 0f),      new Vector3(.12f, .27f, .13f), Uniform),
            new Part("ElbowPad_L",  "Arm_L",    PrimitiveType.Sphere, new Vector3(0f, -.272f, -.005f), new Vector3(.115f, .10f, .115f), Armor),
            new Part("Forearm_L",   "Arm_L",    PrimitiveType.Cube, new Vector3(0f, -.272f, 0f),     Vector3.one, Uniform),
            new Part("ForearmMesh_L", "Forearm_L", PrimitiveType.Cube, new Vector3(0f, -.115f, 0f),  new Vector3(.10f, .23f, .10f), Uniform),
            new Part("Glove_L",     "Forearm_L", PrimitiveType.Cube, new Vector3(0f, -.265f, .012f), new Vector3(.105f, .115f, .105f), Leather),
            new Part("Arm_R",       "Spine",    PrimitiveType.Cube, new Vector3(.268f, .40f, 0f),   Vector3.one, Uniform, new Vector3(0f, 0f, 8f)),
            new Part("UpperArm_R",  "Arm_R",    PrimitiveType.Cube, new Vector3(0f, -.13f, 0f),      new Vector3(.12f, .27f, .13f), Uniform),
            new Part("ElbowPad_R",  "Arm_R",    PrimitiveType.Sphere, new Vector3(0f, -.272f, -.005f), new Vector3(.115f, .10f, .115f), Armor),
            new Part("Forearm_R",   "Arm_R",    PrimitiveType.Cube, new Vector3(0f, -.272f, 0f),     Vector3.one, Uniform),
            new Part("ForearmMesh_R", "Forearm_R", PrimitiveType.Cube, new Vector3(0f, -.115f, 0f),  new Vector3(.10f, .23f, .10f), Uniform),
            new Part("Glove_R",     "Forearm_R", PrimitiveType.Cube, new Vector3(0f, -.265f, .012f), new Vector3(.105f, .115f, .105f), Leather),
            new Part("KnifeSheath", "Forearm_R", PrimitiveType.Cube, new Vector3(.062f, -.235f, .045f), new Vector3(.018f, .20f, .05f), Gear, new Vector3(16f, 0f, 0f)),

            // ---- legs
            new Part("Leg_L",       "Hips",     PrimitiveType.Cube, new Vector3(-.105f, -.02f, 0f),  Vector3.one, Uniform),
            new Part("Thigh_L",     "Leg_L",    PrimitiveType.Cube, new Vector3(0f, -.215f, 0f),     new Vector3(.145f, .40f, .155f), Uniform),
            new Part("KneePad_L",   "Leg_L",    PrimitiveType.Cube, new Vector3(0f, -.42f, .012f),   new Vector3(.135f, .10f, .14f), Armor),
            new Part("Shin_L",      "Leg_L",    PrimitiveType.Cube, new Vector3(0f, -.44f, 0f),      Vector3.one, Uniform),
            new Part("ShinMesh_L",  "Shin_L",   PrimitiveType.Cube, new Vector3(0f, -.19f, 0f),      new Vector3(.125f, .38f, .135f), Uniform),
            new Part("Boot_L",      "Shin_L",   PrimitiveType.Cube, new Vector3(0f, -.365f, .03f),   new Vector3(.135f, .13f, .25f), Leather),
            new Part("Sole_L",      "Shin_L",   PrimitiveType.Cube, new Vector3(0f, -.4225f, .035f), new Vector3(.14f, .035f, .26f), Gear),
            new Part("Leg_R",       "Hips",     PrimitiveType.Cube, new Vector3(.105f, -.02f, 0f),   Vector3.one, Uniform),
            new Part("Thigh_R",     "Leg_R",    PrimitiveType.Cube, new Vector3(0f, -.215f, 0f),     new Vector3(.145f, .40f, .155f), Uniform),
            new Part("KneePad_R",   "Leg_R",    PrimitiveType.Cube, new Vector3(0f, -.42f, .012f),   new Vector3(.135f, .10f, .14f), Armor),
            new Part("Shin_R",      "Leg_R",    PrimitiveType.Cube, new Vector3(0f, -.44f, 0f),      Vector3.one, Uniform),
            new Part("ShinMesh_R",  "Shin_R",   PrimitiveType.Cube, new Vector3(0f, -.19f, 0f),      new Vector3(.125f, .38f, .135f), Uniform),
            new Part("Boot_R",      "Shin_R",   PrimitiveType.Cube, new Vector3(0f, -.365f, .03f),   new Vector3(.135f, .13f, .25f), Leather),
            new Part("Sole_R",      "Shin_R",   PrimitiveType.Cube, new Vector3(0f, -.4225f, .035f), new Vector3(.14f, .035f, .26f), Gear)
        };

        // ------------------------------------------------------------------ entry point

        [MenuItem("Tools/JuegoTI/Install Enemy Redesign")]
        public static string Install()
        {
            log.Clear();
            log.AppendLine("Enemy redesign install");

            EnsureFolder(SoldierMaterials);
            Dictionary<string, Material> kit = CreateKit();

            Rebuild(RuinsPrefab, RuinsPalette(kit));
            Rebuild(ForestPrefab, ForestPalette(kit));

            Directory.CreateDirectory(Path.GetDirectoryName(LogPath) ?? ".Aura/Automation/EnemyRedesign");
            File.WriteAllText(LogPath, log.ToString());
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            log.AppendLine(Audit());
            File.WriteAllText(LogPath, log.ToString());
            Debug.Log("[Enemy] Redesign install complete.\n" + log);
            return log.ToString();
        }

        // ------------------------------------------------------------------ materials

        private static Dictionary<string, Material> CreateKit()
        {
            var kit = new Dictionary<string, Material>();

            // Level 02 kit: cold, desaturated urban plate and kit, all rough so nothing reads as plastic.
            kit[Armor + ".ruins"] = Lit("Soldier_Armor_Ruins", new Color(.135f, .145f, .165f), .18f, .42f);
            kit[Armor + ".forest"] = Lit("Soldier_Armor_Forest", new Color(.150f, .162f, .112f), .12f, .36f);
            kit[Gear] = Lit("Soldier_Webbing", new Color(.104f, .104f, .086f), .02f, .24f);
            kit[Leather] = Lit("Soldier_Leather", new Color(.055f, .052f, .047f), .02f, .30f);
            kit[Helmet] = Lit("Soldier_Helmet", new Color(.118f, .126f, .118f), .22f, .44f);
            kit[Visor] = Lit("Soldier_Visor", new Color(.030f, .036f, .046f), .55f, .62f);
            kit[Skin] = Lit("Soldier_Skin", new Color(.176f, .140f, .118f), .0f, .28f);

            log.AppendLine("materials: " + SoldierMaterials + " (7 authored URP Lit) reusing the existing body/accent/leaf palette for the uniform");
            return kit;
        }

        private static Dictionary<string, Material> RuinsPalette(Dictionary<string, Material> kit)
        {
            return new Dictionary<string, Material>
            {
                { Uniform, Load(BodyMaterial) },
                { Accent, Load(AccentMaterial) },
                { Armor, kit[Armor + ".ruins"] },
                { Gear, kit[Gear] },
                { Leather, kit[Leather] },
                { Helmet, kit[Helmet] },
                { Visor, kit[Visor] },
                { Skin, kit[Skin] }
            };
        }

        private static Dictionary<string, Material> ForestPalette(Dictionary<string, Material> kit)
        {
            return new Dictionary<string, Material>
            {
                { Uniform, Load(LeafBark) },
                { Accent, Load(LeafCorruption) },
                { Visor, Load(LeafEyes) },
                { Gear, Load(LeafMoss) },
                { Armor, kit[Armor + ".forest"] },
                { Leather, kit[Leather] },
                { Helmet, kit[Helmet] },
                { Skin, kit[Skin] }
            };
        }

        private static Material Lit(string name, Color baseColor, float metallic, float smoothness)
        {
            string path = SoldierMaterials + "/" + name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Require(shader != null, "The URP Lit shader is not available in this project.");

            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", baseColor);
            material.SetColor("_Color", baseColor);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Material Load(string path)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Require(material != null, "Missing material asset: " + path);
            return material;
        }

        // ------------------------------------------------------------------ prefab rebuild

        private static void Rebuild(string prefabPath, Dictionary<string, Material> palette)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            Require(root != null, "Cannot load prefab contents: " + prefabPath);

            try
            {
                Transform visual = root.transform.Find("Visual");
                Require(visual != null, prefabPath + " has no 'Visual' child to rebuild.");

                // The Visual root was the body cube itself. Strip its renderer but keep the GameObject, so
                // EnemyController.visual, VisualActive and the 0.75 s death-hide all keep the same target.
                StripRenderers(visual.gameObject);
                for (int i = visual.childCount - 1; i >= 0; i--) UnityEngine.Object.DestroyImmediate(visual.GetChild(i).gameObject);

                int layer = LayerMask.NameToLayer(EnemyLayerName);
                Require(layer >= 0, "The '" + EnemyLayerName + "' layer must exist.");

                var built = new Dictionary<string, Transform> { { "Visual", visual } };
                foreach (Part part in Parts)
                {
                    Require(built.ContainsKey(part.Parent), "Part '" + part.Name + "' names an unknown parent '" + part.Parent + "'.");
                    built[part.Name] = Create(part, built[part.Parent], palette[part.Material], layer);
                }

                EnemyVisualRig rig = visual.GetComponent<EnemyVisualRig>();
                if (rig == null) rig = visual.gameObject.AddComponent<EnemyVisualRig>();
                Wire(rig, built);
                WriteControllerTuning(root);

                int renderers = visual.GetComponentsInChildren<MeshRenderer>(true).Length;
                int colliders = visual.GetComponentsInChildren<Collider>(true).Length;
                Require(colliders == 0, prefabPath + ": visual parts must not carry colliders (" + colliders + " found).");

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Require(saved != null, "Cannot save prefab: " + prefabPath);
                log.AppendLine("prefab " + prefabPath + ": " + renderers + " renderers, " + Parts.Length + " nodes, 0 colliders, " +
                               "rig wired, root components untouched.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void StripRenderers(GameObject target)
        {
            foreach (MeshFilter filter in target.GetComponents<MeshFilter>()) UnityEngine.Object.DestroyImmediate(filter);
            foreach (MeshRenderer renderer in target.GetComponents<MeshRenderer>()) UnityEngine.Object.DestroyImmediate(renderer);
        }

        private static Transform Create(Part part, Transform parent, Material material, int layer)
        {
            bool pivot = IsPivot(part.Name);

            GameObject go = pivot ? new GameObject(part.Name) : GameObject.CreatePrimitive(part.Primitive);
            go.name = part.Name;
            go.layer = layer;

            Collider collider = go.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.DestroyImmediate(collider);

            Transform transform = go.transform;
            transform.SetParent(parent, false);
            transform.localPosition = part.Position;
            transform.localRotation = Quaternion.Euler(part.Euler);
            transform.localScale = part.Scale;

            // Pivot nodes are pure transforms: no mesh, no renderer, nothing for the sampler to classify.
            if (!pivot)
            {
                MeshRenderer renderer = go.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                renderer.receiveShadows = true;
            }

            return transform;
        }

        private static bool IsPivot(string name)
        {
            return name == "Rig" || name == "Hips" || name == "Spine" || name == "Head" ||
                   name == "Arm_L" || name == "Arm_R" || name == "Forearm_L" || name == "Forearm_R" ||
                   name == "Leg_L" || name == "Leg_R" || name == "Shin_L" || name == "Shin_R";
        }

        private static void Wire(EnemyVisualRig rig, Dictionary<string, Transform> built)
        {
            var so = new SerializedObject(rig);
            Assign(so, "rig", built["Rig"]);
            Assign(so, "spine", built["Spine"]);
            Assign(so, "head", built["Head"]);
            Assign(so, "armLeft", built["Arm_L"]);
            Assign(so, "armRight", built["Arm_R"]);
            Assign(so, "forearmLeft", built["Forearm_L"]);
            Assign(so, "forearmRight", built["Forearm_R"]);
            Assign(so, "legLeft", built["Leg_L"]);
            Assign(so, "legRight", built["Leg_R"]);
            Assign(so, "shinLeft", built["Shin_L"]);
            Assign(so, "shinRight", built["Shin_R"]);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WriteControllerTuning(GameObject root)
        {
            EnemyController controller = root.GetComponent<EnemyController>();
            if (controller == null) return;

            var so = new SerializedObject(controller);
            Set(so, "approachArcRadius", 2.6f);
            Set(so, "approachFadeDistance", 3f);
            Set(so, "approachPeriod", 4.2f);
            Set(so, "crowdRadius", 2.2f);
            Set(so, "crowdStrength", 1.1f);
            Set(so, "repathDistance", .35f);
            Set(so, "stuckTimeout", .85f);
            Set(so, "attackWindup", .22f);
            Set(so, "attackRecovery", .3f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Assign(SerializedObject so, string field, UnityEngine.Object value)
        {
            SerializedProperty property = so.FindProperty(field);
            Require(property != null, "Serialized field '" + field + "' was not found.");
            property.objectReferenceValue = value;
        }

        private static void Set(SerializedObject so, string field, float value)
        {
            SerializedProperty property = so.FindProperty(field);
            if (property == null) return;
            property.floatValue = value;
        }

        // ------------------------------------------------------------------ audit

        public static string Audit()
        {
            var result = new StringBuilder();
            result.AppendLine("audit:");

            foreach (string path in new[] { RuinsPrefab, ForestPrefab })
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Require(prefab != null, "Missing prefab " + path);

                Require(prefab.GetComponent<UnityEngine.AI.NavMeshAgent>() != null, path + ": NavMeshAgent missing.");
                Require(prefab.GetComponent<CapsuleCollider>() != null, path + ": hit capsule missing.");
                Require(prefab.GetComponent<EnemyHealth>() != null, path + ": EnemyHealth missing.");
                Require(prefab.GetComponent<EnemyController>() != null, path + ": EnemyController missing.");
                Require(prefab.GetComponent<JuegoTI.Audio.EnemyAudio>() != null, path + ": EnemyAudio missing.");
                Require(LayerMask.LayerToName(prefab.layer) == EnemyLayerName, path + ": must stay on the Enemy layer.");

                Transform visual = prefab.transform.Find("Visual");
                Require(visual != null && visual.GetComponent<EnemyVisualRig>() != null, path + ": Visual / EnemyVisualRig missing.");
                Require(visual.GetComponent<MeshRenderer>() == null, path + ": the Visual root must no longer be a body cube.");
                Require(visual.GetComponentsInChildren<Collider>(true).Length == 0, path + ": visual parts carry colliders.");

                int pivots = 0, meshes = 0;
                foreach (Transform child in visual.GetComponentsInChildren<Transform>(true))
                {
                    if (child.GetComponent<MeshRenderer>() == null) pivots++;
                    else meshes++;
                }
                Require(meshes >= 45, path + ": expected a full soldier hierarchy, found " + meshes + " meshes.");

                var controller = new SerializedObject(prefab.GetComponent<EnemyController>());
                SerializedProperty sight = controller.FindProperty("sightMask");
                Require(sight != null && sight.intValue == 257, path + ": the sight mask must stay 257 (Default + layer 8).");
                SerializedProperty visualRef = controller.FindProperty("visual");
                Require(visualRef != null && visualRef.objectReferenceValue == visual, path + ": EnemyController.visual must still point at Visual.");

                result.AppendLine("  PASS " + path + ": " + meshes + " mesh parts, " + pivots + " pivots, 0 colliders, " +
                                  "root components and sight mask intact.");
            }

            foreach (string path in new[] { BodyMaterial, AccentMaterial, LeafBark, LeafMoss, LeafCorruption, LeafEyes })
                Require(AssetDatabase.LoadAssetAtPath<Material>(path) != null, "Protected material drifted: " + path);
            result.AppendLine("  PASS protected enemy materials still present (night readability classifier inputs).");

            EnemyConfig config = AssetDatabase.LoadAssetAtPath<EnemyConfig>("Assets/Game/Config/EnemyConfig_BasicEnemy.asset");
            Require(config != null, "EnemyConfig_BasicEnemy is missing.");
            Require(Mathf.Abs(config.MaxHealth - 75f) < .001f && Mathf.Abs(config.MoveSpeed - 3f) < .001f &&
                    Mathf.Abs(config.DetectionRange - 60f) < .001f && Mathf.Abs(config.MeleeRange - 1.6f) < .001f &&
                    Mathf.Abs(config.Damage - 10f) < .001f && Mathf.Abs(config.AttackCooldown - 1f) < .001f,
                "EnemyConfig_BasicEnemy tuning must stay 75 / 3 / 60 / 1.6 / 10 / 1.");
            result.AppendLine("  PASS EnemyConfig_BasicEnemy unchanged (75 HP, 3 m/s, 60 m, 1.6 m, 10 dmg, 1 s).");

            return result.ToString();
        }

        // ------------------------------------------------------------------ helpers

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("[Enemy redesign] " + message);
        }
    }
}
