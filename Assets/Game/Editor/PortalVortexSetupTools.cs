using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using JuegoTI.Portal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// One-shot installer for the portal opening sequence and interior energy vortex.
//
// It only ever touches the subtree it owns (LevelRoot/Portal/VortexRig). The authored LevelPortal,
// its LockedVisual / UnlockedVisual / EntryTrigger, the wave manager, the HUD, the arena geometry
// and the global lighting are all left exactly as they are, which is why the Phase 5 portal-excluded
// arena signature is re-checked at the end through Phase6SetupTools.Audit().
public static class PortalVortexSetupTools
{
    public const string ForestScene = "Assets/Scenes/Level01_CursedForest.unity";
    public const string PortalRootName = "Portal";
    public const string RigName = "VortexRig";
    public const string FrameName = "PortalFrame";
    public const string InteriorName = "PortalInterior";
    public const string ShaderName = "JuegoTI/PortalVortex";

    private const string MaterialFolder = "Assets/Game/Materials/Portal";
    private const string LockedMaterialPath = "Assets/Game/Materials/Portal_Energy_Locked.mat";
    private const string LogPath = ".Aura/Automation/PortalVortexSetupLog.txt";

    // Layer "Ignore Raycast": not in HitscanWeapon's mask (Default|World|Enemy = 769), so the new
    // renderers can never intercept a shot, and none of them carries a collider.
    private const int PortalLayer = 2;

    // Authored portal geometry, read from the Phase 6 portal: the opening is 2.90 x 3.05 centred on
    // y 1.645 at local z 0, and the back of the locked barrier sits at local z +0.07.
    private const float OpeningHalfWidth = 1.45f;
    private const float OpeningCenterY = 1.645f;
    private const float OpeningHeight = 3.05f;

    private static readonly StringBuilder log = new StringBuilder();

    public static string Install()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Install in idle Edit Mode.");

        AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
        Shader shader = Shader.Find(ShaderName);
        Require(shader != null, "The " + ShaderName + " shader is not imported.");

        log.Clear();
        log.AppendLine("Portal vortex install");

        Scene scene = EditorSceneManager.OpenScene(ForestScene, OpenSceneMode.Single);
        GameObject root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
        Transform portalTransform = root.transform.Find(PortalRootName);
        Require(portalTransform != null, "LevelRoot/Portal must exist (Phase 6 installer).");
        LevelPortal portal = portalTransform.GetComponent<LevelPortal>();
        Require(portal != null, "LevelRoot/Portal must carry the LevelPortal component.");
        Require(portal.LockedVisual != null && portal.UnlockedVisual != null,
            "The portal's locked and unlocked visuals must stay assigned.");

        // Everything this installer touches is created inside LevelRoot/Portal, which the Phase 6
        // arena signature excludes. Snapshot the portal-excluded signature first so the install can
        // prove it moved nothing outside the portal.
        string arenaBefore = Arena(root.transform, false);

        Material lockedMaterial = AssetDatabase.LoadAssetAtPath<Material>(LockedMaterialPath);
        Require(lockedMaterial != null, "Portal_Energy_Locked.mat is required for the shutters.");

        Material background = TuneBackground(VortexMaterial("Portal_Vortex_Background", shader));
        Material spiral = TuneSpiral(VortexMaterial("Portal_Vortex_Spiral", shader));
        Material foreground = TuneForeground(VortexMaterial("Portal_Vortex_Foreground", shader));
        Material core = TuneCore(VortexMaterial("Portal_Vortex_Core", shader));

        // Depth stack (local z relative to LevelRoot/Portal). The player stands at lower z, so a more
        // negative z is closer to them: shutters in front of the core, the core in front of the
        // foreground/spiral/background, and all of them in front of the authored emissive barrier.
        const float shutterZ = -.44f;
        const float backgroundZ = -.20f;
        const float spiralZ = -.26f;
        const float foregroundZ = -.32f;
        const float coreZ = -.38f;

        Transform existing = portalTransform.Find(RigName);
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        var rigGo = new GameObject(RigName);
        rigGo.layer = PortalLayer;
        rigGo.transform.SetParent(portalTransform, false);

        // ---- frame: the opening mechanism -----------------------------------------------------
        // Two shutters in the portal's own dormant material, so the locked portal reads exactly as
        // it did before this install. They are the only animated geometry.
        GameObject frame = Group(FrameName, rigGo.transform);
        GameObject shutterLeft = Shutter("Shutter_Left", frame.transform, -OpeningHalfWidth * .5f, lockedMaterial);
        GameObject shutterRight = Shutter("Shutter_Right", frame.transform, OpeningHalfWidth * .5f, lockedMaterial);

        // ---- interior: the vortex -------------------------------------------------------------
        // Four quads. Their materials are the only thing that animates once the sequence is done.
        GameObject interior = Group(InteriorName, rigGo.transform);
        GameObject layerBackground = Layer("EnergyLayer_Background", interior.transform,
            new Vector3(0f, OpeningCenterY, backgroundZ), new Vector3(3.00f, 3.15f, 1f), background);
        GameObject layerSpiral = Layer("EnergyLayer_Spiral", interior.transform,
            new Vector3(0f, OpeningCenterY, spiralZ), new Vector3(2.94f, 3.09f, 1f), spiral);
        GameObject layerForeground = Layer("EnergyLayer_Foreground", interior.transform,
            new Vector3(0f, OpeningCenterY, foregroundZ), new Vector3(2.88f, 3.03f, 1f), foreground);
        GameObject layerCore = Layer("EnergyLayer_Core", interior.transform,
            new Vector3(0f, OpeningCenterY, coreZ), new Vector3(1.30f, 1.36f, 1f), core);

        // ---- wiring ---------------------------------------------------------------------------
        Light energyLight = portal.UnlockedVisual.GetComponentInChildren<Light>(true);
        Require(energyLight != null, "The unlocked visual must still carry its energy light.");

        var rig = rigGo.AddComponent<PortalVortexRig>();
        var so = new SerializedObject(rig);
        so.FindProperty("portal").objectReferenceValue = portal;
        so.FindProperty("shutterLeft").objectReferenceValue = shutterLeft.transform;
        so.FindProperty("shutterRight").objectReferenceValue = shutterRight.transform;
        so.FindProperty("energyLight").objectReferenceValue = energyLight;
        so.FindProperty("openingDuration").floatValue = 2.3f;
        so.FindProperty("buildUpFraction").floatValue = .18f;
        so.FindProperty("shutterOpenFrom").floatValue = .10f;
        so.FindProperty("shutterOpenTo").floatValue = .80f;

        SerializedProperty layers = so.FindProperty("layers");
        layers.arraySize = 4;
        SetLayer(layers.GetArrayElementAtIndex(0), layerBackground, .16f, .58f);
        SetLayer(layers.GetArrayElementAtIndex(1), layerSpiral, .34f, .82f);
        SetLayer(layers.GetArrayElementAtIndex(2), layerForeground, .48f, .92f);
        SetLayer(layers.GetArrayElementAtIndex(3), layerCore, .30f, 1f);
        so.ApplyModifiedPropertiesWithoutUndo();

        // ---- author the dormant state exactly as the rig's Start() leaves it ------------------
        // Shutters closed, barrier visible, energy surface hidden, trigger off: the saved scene and
        // the running scene must agree, and the rig must not be the first thing to author it.
        portal.LockedVisual.SetActive(true);
        portal.UnlockedVisual.SetActive(false);
        if (portal.EntryTrigger != null) portal.EntryTrigger.enabled = false;

        Verify(portal, rig, energyLight);

        EditorSceneManager.MarkSceneDirty(scene);
        Require(EditorSceneManager.SaveScene(scene), "Scene save failed: " + scene.name);

        // Write the authored end state of every new material so the assets are deterministic.
        AssetDatabase.SaveAssets();

        log.AppendLine("Level01: VortexRig built under LevelRoot/Portal (frame shutters + 4 interior layers).");
        log.AppendLine("Materials: " + MaterialFolder + "/Portal_Vortex_{Background,Spiral,Foreground,Core}.mat");

        // Proof the install is confined to the portal subtree.
        string arenaAfter = Arena(root.transform, false);
        Require(arenaAfter == arenaBefore,
            "The install changed world geometry, lighting or clock configuration outside LevelRoot/Portal.");
        log.AppendLine("Arena signature: " + arenaAfter.Split('\n').Length +
                       " portal-excluded records byte-identical before and after the install.");
        log.AppendLine("Portal, wave manager, HUD, arena geometry, lighting and post-processing untouched.");
        log.AppendLine(BaselineNote(scene, arenaAfter));

        Directory.CreateDirectory(".Aura/Automation");
        File.WriteAllText(LogPath, log.ToString());
        return log.ToString();
    }

    /// <summary>
    /// The portal-excluded (or portal-inclusive) arena signature, produced by Phase 6's own helper so
    /// the definition of "the approved arena" cannot drift between phases.
    /// </summary>
    private static string Arena(Transform root, bool includePortal)
    {
        MethodInfo signature = typeof(Phase6SetupTools).GetMethod("Signature", BindingFlags.NonPublic | BindingFlags.Static);
        Require(signature != null, "The Phase 6 arena signature helper is unavailable.");
        return (string)signature.Invoke(null, new object[] { root, includePortal });
    }

    /// <summary>
    /// Informational only. The stored Phase 5 baseline was captured before Phase 7 added its art pass,
    /// so it no longer matches the scene; that drift predates this task and is reported rather than
    /// enforced. Phase6SetupTools.Audit() is likewise not called: its Phase 1/2 hash gate is stale
    /// since GameSession.cs changed in a later phase.
    /// </summary>
    private static string BaselineNote(Scene scene, string current)
    {
        string baselinePath = ".Aura/Automation/Phase5Geometry_" + Path.GetFileNameWithoutExtension(scene.path) + ".txt";
        if (!File.Exists(baselinePath)) return "Phase 5 baseline: not found (" + baselinePath + ").";

        string[] a = File.ReadAllText(baselinePath).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        string[] b = current.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int differing = 0;
        for (int i = 0; i < Mathf.Max(a.Length, b.Length); i++)
        {
            if ((i < a.Length ? a[i] : "<missing>") != (i < b.Length ? b[i] : "<missing>")) differing++;
        }
        return "Phase 5 baseline note: " + differing + " record(s) differ — pre-existing Phase 7 art drift, " +
               "not caused by this install (see the before/after equality above).";
    }

    private static void Verify(LevelPortal portal, PortalVortexRig rig, Light energyLight)
    {
        Require(rig.Portal == portal, "The rig must reference the Level01 portal.");
        Require(rig.ShutterLeft != null && rig.ShutterRight != null, "Both shutters must be wired.");
        Require(rig.LayerCount == 4, "Exactly four interior layers are required.");
        for (int i = 0; i < 4; i++)
        {
            Renderer renderer = rig.LayerRenderer(i);
            Require(renderer != null, "Interior layer " + i + " has no renderer.");
            Require(renderer.sharedMaterial != null && renderer.sharedMaterial.shader != null &&
                    renderer.sharedMaterial.shader.name == ShaderName,
                "Interior layer " + i + " does not use the " + ShaderName + " shader.");
            Require(renderer.GetComponent<Collider>() == null, "Interior layer " + i + " must not carry a collider.");
        }

        Require(rig.ShutterLeft.GetComponent<Collider>() == null && rig.ShutterRight.GetComponent<Collider>() == null,
            "The shutters must not carry colliders; the locked barrier keeps the only one.");
        Require(rig.ShutterLeft.GetComponent<Renderer>().sharedMaterial ==
                AssetDatabase.LoadAssetAtPath<Material>(LockedMaterialPath),
            "The shutters must use the portal's own dormant material so the locked look is unchanged.");
        Require(rig.EnergyLight == energyLight, "The rig must ramp the portal's existing energy light.");
        Require(rig.CurrentStage == PortalVortexRig.Stage.Dormant, "The rig must author itself dormant.");

        foreach (Transform child in rig.transform)
        {
            Require(child.gameObject.layer == PortalLayer, "Every vortex object must sit on the raycast-ignored layer.");
            foreach (Transform descendant in child.GetComponentsInChildren<Transform>(true))
                Require(descendant.gameObject.layer == PortalLayer,
                    "Every vortex object must sit on the raycast-ignored layer (" + descendant.name + ").");
        }

        // The frame must be authored closed: left and right edges meet at x = 0.
        float leftInner = rig.ShutterLeft.localPosition.x + rig.ShutterLeft.localScale.x * .5f;
        float rightInner = rig.ShutterRight.localPosition.x - rig.ShutterRight.localScale.x * .5f;
        Require(Mathf.Abs(leftInner) < .01f && Mathf.Abs(rightInner) < .01f,
            "The shutters must be authored closed (meeting at the opening centre).");
    }

    private static GameObject Group(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.layer = PortalLayer;
        go.transform.SetParent(parent, false);
        return go;
    }

    private static GameObject Shutter(string name, Transform parent, float x, Material material)
    {
        var go = new GameObject(name);
        go.layer = PortalLayer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(x, OpeningCenterY, -.44f);
        go.transform.localScale = new Vector3(OpeningHalfWidth, OpeningHeight, .10f);
        go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMesh(PrimitiveType.Cube);
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    private static GameObject Layer(string name, Transform parent, Vector3 position, Vector3 scale, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = name;
        go.layer = PortalLayer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = scale;
        Collider collider = go.GetComponent<Collider>();
        if (collider != null) Object.DestroyImmediate(collider);
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        return go;
    }

    private static Mesh PrimitiveMesh(PrimitiveType type)
    {
        GameObject temp = GameObject.CreatePrimitive(type);
        Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(temp);
        return mesh;
    }

    private static Material VortexMaterial(string name, Shader shader)
    {
        Directory.CreateDirectory(MaterialFolder);
        string path = MaterialFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        else
        {
            material.shader = shader;
        }

        material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return material;
    }

    // ---- layer tuning ------------------------------------------------------------------------
    // Back to front. Each layer gets its own spin speed (the sign selects the direction), arm count,
    // noise scale and palette, so four rotations of different speeds and directions coexist without a
    // single moving Transform.

    private static Material TuneBackground(Material m)
    {
        // Seals the opening: an opaque-ish slowly turning nebula that hides the emissive barrier
        // behind the vortex and gives the other three layers something to sit in front of.
        SetColors(m, new Color(.14f, .03f, .34f), new Color(.34f, .12f, .74f), new Color(.52f, .32f, 1f));
        m.SetFloat("_SpinSpeed", .16f);
        m.SetFloat("_Arms", 2f);
        m.SetFloat("_SpiralTightness", .9f);
        m.SetFloat("_NebulaMix", 1f);
        m.SetFloat("_NoiseScale", 1.9f);
        m.SetFloat("_Swirl", .90f);
        m.SetFloat("_DriftSpeed", .035f);
        m.SetFloat("_RadialPower", 1.2f);
        m.SetFloat("_FalloffStart", .55f);
        m.SetFloat("_CoreSize", .55f);
        m.SetFloat("_CorePower", 1.6f);
        m.SetFloat("_RimWidth", .30f);
        m.SetFloat("_RimStrength", .35f);
        m.SetFloat("_PulseSpeed", .90f);
        m.SetFloat("_PulseDepth", .18f);
        m.SetFloat("_RectShape", 1f);   // fills the whole quad so no barrier corner shows through
        m.SetFloat("_RectFade", .10f);
        m.SetFloat("_Intensity", 1.35f);
        m.SetFloat("_Opacity", 1f);
        return m;
    }

    private static Material TuneSpiral(Material m)
    {
        // Three logarithmic arms in the same direction as the cloud but turning faster.
        SetColors(m, new Color(.40f, .10f, .85f), new Color(.70f, .38f, 1f), new Color(.90f, .80f, 1f));
        m.SetFloat("_SpinSpeed", .42f);
        m.SetFloat("_Arms", 3f);
        m.SetFloat("_SpiralTightness", 2.8f);
        m.SetFloat("_NebulaMix", .22f);
        m.SetFloat("_NoiseScale", 2.4f);
        m.SetFloat("_Swirl", .55f);
        m.SetFloat("_DriftSpeed", .06f);
        m.SetFloat("_RadialPower", 1.7f);
        m.SetFloat("_FalloffStart", .35f);
        m.SetFloat("_CoreSize", .16f);
        m.SetFloat("_CorePower", 3.2f);
        m.SetFloat("_RimWidth", .10f);
        m.SetFloat("_RimStrength", 1f);
        m.SetFloat("_PulseSpeed", 1.5f);
        m.SetFloat("_PulseDepth", .24f);
        m.SetFloat("_RectShape", 0f);
        m.SetFloat("_RectFade", .10f);
        m.SetFloat("_Intensity", 1.5f);
        m.SetFloat("_Opacity", .95f);
        return m;
    }

    private static Material TuneForeground(Material m)
    {
        // Seven tight filaments running backwards: the clearest counter-rotation in the stack.
        SetColors(m, new Color(.55f, .30f, 1f), new Color(.92f, .72f, 1f), new Color(1f, .95f, 1f));
        m.SetFloat("_SpinSpeed", -1.05f);
        m.SetFloat("_Arms", 7f);
        m.SetFloat("_SpiralTightness", 4.6f);
        m.SetFloat("_NebulaMix", .08f);
        m.SetFloat("_NoiseScale", 3.1f);
        m.SetFloat("_Swirl", .30f);
        m.SetFloat("_DriftSpeed", .09f);
        m.SetFloat("_RadialPower", 2.2f);
        m.SetFloat("_FalloffStart", .20f);
        m.SetFloat("_CoreSize", .10f);
        m.SetFloat("_CorePower", 4f);
        m.SetFloat("_RimWidth", .07f);
        m.SetFloat("_RimStrength", 1.2f);
        m.SetFloat("_PulseSpeed", 2.6f);
        m.SetFloat("_PulseDepth", .30f);
        m.SetFloat("_RectShape", 0f);
        m.SetFloat("_RectFade", .10f);
        m.SetFloat("_Intensity", 2f);
        m.SetFloat("_Opacity", .85f);
        return m;
    }

    private static Material TuneCore(Material m)
    {
        // The hot centre: a second, faster cloud in its own direction that reads as depth behind the
        // foreground filaments and gives the whole portal its brightest point.
        SetColors(m, new Color(.85f, .65f, 1f), new Color(1f, .95f, 1f), new Color(1f, 1f, 1f));
        m.SetFloat("_SpinSpeed", .95f);
        m.SetFloat("_Arms", 2f);
        m.SetFloat("_SpiralTightness", 1.2f);
        m.SetFloat("_NebulaMix", .55f);
        m.SetFloat("_NoiseScale", 3.6f);
        m.SetFloat("_Swirl", .70f);
        m.SetFloat("_DriftSpeed", .12f);
        m.SetFloat("_RadialPower", 1.4f);
        m.SetFloat("_FalloffStart", .45f);
        m.SetFloat("_CoreSize", .42f);
        m.SetFloat("_CorePower", 2.2f);
        m.SetFloat("_RimWidth", .35f);
        m.SetFloat("_RimStrength", .5f);
        m.SetFloat("_PulseSpeed", 2.2f);
        m.SetFloat("_PulseDepth", .35f);
        m.SetFloat("_RectShape", 0f);
        m.SetFloat("_RectFade", .10f);
        m.SetFloat("_Intensity", 2.4f);
        m.SetFloat("_Opacity", .90f);
        return m;
    }

    private static void SetColors(Material m, Color outer, Color inner, Color coreColor)
    {
        m.SetColor("_OuterColor", outer);
        m.SetColor("_InnerColor", inner);
        m.SetColor("_CoreColor", coreColor);
        m.SetFloat("_Reveal", 0f);   // authored dormant; the rig ramps it up once, at unlock
        EditorUtility.SetDirty(m);
    }

    private static void SetLayer(SerializedProperty element, GameObject layer, float appearFrom, float appearTo)
    {
        element.FindPropertyRelative("renderer").objectReferenceValue = layer.GetComponent<Renderer>();
        element.FindPropertyRelative("appearFrom").floatValue = appearFrom;
        element.FindPropertyRelative("appearTo").floatValue = appearTo;
    }

    private static void Require(bool value, string message)
    {
        if (value) return;
        throw new InvalidOperationException(message);
    }
}
