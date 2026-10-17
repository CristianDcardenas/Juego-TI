using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JuegoTI.Game;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class Phase2SetupTools
{
    public const string Forest = "Assets/Scenes/Level01_CursedForest.unity";
    public const string Ruins = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private const string Materials = "Assets/Game/Materials/";
    private static readonly Dictionary<string, Material> Palette = new Dictionary<string, Material>();
    private static Mesh rockMesh;
    private static Mesh canopyMesh;

    public static string Install()
    {
        Require(!EditorApplication.isPlaying && !EditorApplication.isCompiling, "Editor must be idle.");
        Require(!SceneManager.GetActiveScene().isDirty, "Save pending scene edits first.");
        foreach (string path in new[] { Forest, Ruins })
        {
            Require(AssetDatabase.LoadAssetAtPath<SceneAsset>(path) != null, "Missing Phase 1 scene: " + path);
            string backup = ".Aura/Automation/Phase2Before_" + Path.GetFileName(path);
            if (!File.Exists(backup)) File.Copy(path, backup);
        }
        ConfigurePipeline();
        PreparePalette();
        DayNightSettings settings = AssetDatabase.LoadAssetAtPath<DayNightSettings>("Assets/Game/Config/DayNightSettings.asset");
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<DayNightSettings>();
            AssetDatabase.CreateAsset(settings, "Assets/Game/Config/DayNightSettings.asset");
        }
        rockMesh = BuildRock();
        canopyMesh = BuildCanopy();
        AssetDatabase.SaveAssets();
        BuildScene(Forest, false, settings);
        BuildScene(Ruins, true, settings);
        AssetDatabase.SaveAssets();
        EditorApplication.ExecuteMenuItem("File/Save Project");
        EditorSceneManager.OpenScene(Forest, OpenSceneMode.Single);
        if (SceneView.lastActiveSceneView != null)
            SceneView.lastActiveSceneView.LookAt(new Vector3(0, 1, 0), Quaternion.Euler(22, 0, 0), 31);
        return Inspect();
    }

    public static string TuneReadability()
    {
        Require(!EditorApplication.isPlaying, "Tune only in Edit Mode.");
        var current = AssetDatabase.LoadAssetAtPath<DayNightSettings>("Assets/Game/Config/DayNightSettings.asset");
        Require(current != null, "DayNightSettings asset is required.");
        var defaults = ScriptableObject.CreateInstance<DayNightSettings>();
        defaults.name = "DayNightSettings";
        EditorUtility.CopySerialized(defaults, current);
        Object.DestroyImmediate(defaults);
        EditorUtility.SetDirty(current);
        AssetDatabase.SaveAssets();
        return "Saved brighter dusk/night ambient keys for readable graybox silhouettes; no extra lights or GI.";
    }

    public static string RepairReferences()
    {
        Require(!EditorApplication.isPlaying, "Repair only in Edit Mode.");
        AssetDatabase.SaveAssets();
        foreach (string path in new[] { Forest, Ruins })
        {
            Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
            var cycle = root.GetComponentInChildren<DayNightCycle>();
            var settings = AssetDatabase.LoadAssetAtPath<DayNightSettings>("Assets/Game/Config/DayNightSettings.asset");
            Require(settings != null && settings.IsValid, "Settings asset must be imported and valid.");
            var so = new SerializedObject(cycle);
            so.FindProperty("settings").objectReferenceValue = settings;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(cycle);
            EditorSceneManager.MarkSceneDirty(scene);
            Require(EditorSceneManager.SaveScene(scene), "Save failed.");
        }
        return Inspect();
    }

    private static void ConfigurePipeline()
    {
        const string folder = "Assets/Game/Config/Rendering";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets/Game/Config", "Rendering");
        string rendererPath = folder + "/GrayboxRenderer.asset";
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
        if (renderer == null)
        {
            renderer = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset"));
            renderer.name = "GrayboxRenderer";
            renderer.rendererFeatures.Clear();
            AssetDatabase.CreateAsset(renderer, rendererPath);
        }
        var rs = new SerializedObject(renderer);
        rs.FindProperty("m_RendererFeatures").ClearArray();
        rs.FindProperty("m_RendererFeatureMap").ClearArray();
        rs.FindProperty("m_RenderingMode").intValue = 0; // Simple Forward, no SSAO feature.
        rs.ApplyModifiedPropertiesWithoutUndo();
        string pipelinePath = folder + "/GrayboxPipeline.asset";
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
        if (pipeline == null)
        {
            pipeline = Object.Instantiate(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset"));
            pipeline.name = "GrayboxPipeline";
            AssetDatabase.CreateAsset(pipeline, pipelinePath);
        }
        var ps = new SerializedObject(pipeline);
        ps.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
        ps.FindProperty("m_ShadowCascadeCount").intValue = 2;
        ps.FindProperty("m_ShadowDistance").floatValue = 35;
        ps.FindProperty("m_AdditionalLightShadowsSupported").boolValue = false;
        ps.FindProperty("m_AdditionalLightsPerObjectLimit").intValue = 2;
        ps.FindProperty("m_RequireDepthTexture").boolValue = false;
        ps.FindProperty("m_RequireOpaqueTexture").boolValue = false;
        ps.FindProperty("m_GPUResidentDrawerMode").intValue = 0;
        ps.FindProperty("m_MSAA").intValue = 2;
        ps.FindProperty("m_SoftShadowQuality").intValue = 1;
        const string profilePath = folder + "/GrayboxDefaults.asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
        if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, profilePath); }
        ps.FindProperty("m_VolumeProfile").objectReferenceValue = profile;
        ps.ApplyModifiedPropertiesWithoutUndo();
        QualitySettings.renderPipeline = pipeline;
        EditorUtility.SetDirty(renderer);
        EditorUtility.SetDirty(pipeline);
    }

    private static void PreparePalette()
    {
        Palette.Clear();
        AddMaterial("ForestGround", new Color(.25f,.29f,.23f));
        AddMaterial("ForestPath", new Color(.37f,.36f,.29f));
        AddMaterial("Bark", new Color(.24f,.20f,.18f));
        AddMaterial("Foliage", new Color(.29f,.37f,.30f));
        AddMaterial("Rock", new Color(.43f,.46f,.43f));
        AddMaterial("ForestCover", new Color(.40f,.34f,.27f));
        AddMaterial("RuinsGround", new Color(.26f,.26f,.31f));
        AddMaterial("RuinsStone", new Color(.49f,.46f,.53f));
        AddMaterial("RuinsDarkStone", new Color(.32f,.30f,.38f));
        AddMaterial("Marker", new Color(.68f,.56f,.28f));
        AddMaterial("CorruptionViolet", new Color(.28f,.13f,.37f), new Color(.24f,.055f,.40f));
        AddMaterial("CorruptionCyan", new Color(.12f,.38f,.39f), new Color(.045f,.30f,.33f));
        Material sky = AssetDatabase.LoadAssetAtPath<Material>(Materials + "GrayboxSky.mat");
        if (sky == null)
        {
            Shader shader = Shader.Find("JuegoTI/GrayboxSky");
            Require(shader != null, "GrayboxSky shader is not imported.");
            sky = new Material(shader) { name = "GrayboxSky" };
            AssetDatabase.CreateAsset(sky, Materials + "GrayboxSky.mat");
        }
        Palette["Sky"] = sky;
    }
    private static void AddMaterial(string name, Color color, Color? emission = null)
    {
        string path = Materials + "Graybox_" + name + ".mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Graybox_" + name };
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", .08f);
        m.SetFloat("_Metallic", 0);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); }
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        Palette[name] = m;
        EditorUtility.SetDirty(m);
    }

    private static void BuildScene(string path, bool ruins, DayNightSettings settings)
    {
        Scene scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
        settings = AssetDatabase.LoadAssetAtPath<DayNightSettings>("Assets/Game/Config/DayNightSettings.asset");
        Require(settings != null && settings.IsValid, "Reload imported settings after opening scene.");
        GameObject root = scene.GetRootGameObjects().Single(g => g.name == "LevelRoot");
        Require(root.GetComponent<LevelController>() != null, "Phase 1 LevelController missing.");
        Require(root.GetComponentInChildren<DayNightCycle>(true) == null && root.transform.Find("Environment") == null,
            "Scene already has Phase 2 content; refusing to duplicate it: " + path);
        Transform env = Group("Environment", root.transform);
        Transform ground = Group("Ground", env);
        Box("ArenaGround_40x40m", ground, new Vector3(0,-.3f,0), new Vector3(40,.6f,40), ruins ? "RuinsGround" : "ForestGround");
        Transform borders = Group("Boundaries", env);
        string borderMat = ruins ? "RuinsDarkStone" : "Rock";
        Box("Boundary_N", borders, new Vector3(0,.8f,20), new Vector3(41,1.6f,1), borderMat);
        Box("Boundary_S", borders, new Vector3(0,.8f,-20), new Vector3(41,1.6f,1), borderMat);
        Box("Boundary_W", borders, new Vector3(-20,.8f,0), new Vector3(1,1.6f,40), borderMat);
        Box("Boundary_E", borders, new Vector3(20,.8f,0), new Vector3(1,1.6f,40), borderMat);
        if (ruins) BuildRuins(env); else BuildForest(env);
        Transform markers = Group("FutureGameplayMarkers", root.transform);
        Transform player = Group("PlayerSpawn", markers); player.localPosition = new Vector3(0,.05f,-13);
        Transform enemies = Group("EnemySpawns", markers);
        Vector3[] spawns = { new Vector3(-15,0,13), new Vector3(0,0,16), new Vector3(15,0,10), new Vector3(-16,0,-3) };
        for (int i=0;i<spawns.Length;i++) { Transform s=Group("EnemySpawn_"+(i+1),enemies); s.localPosition=spawns[i]; }
        Transform portal = Group("FuturePortalLocation_NO_FUNCTIONALITY", markers);
        portal.localPosition = ruins ? new Vector3(12,0,15) : new Vector3(0,0,16.7f);
        Box("PortalReservationPad", portal, new Vector3(0,.06f,0), new Vector3(4,.12f,3), borderMat);
        Box("ReservedFrame_Left", portal, new Vector3(-1.7f,1.7f,0), new Vector3(.45f,3.4f,.5f), borderMat);
        Box("ReservedFrame_Right", portal, new Vector3(1.7f,1.7f,0), new Vector3(.45f,3.4f,.5f), borderMat);
        Box("ReservedFrame_Top", portal, new Vector3(0,3.45f,0), new Vector3(3.85f,.45f,.5f), borderMat);
        Box("ReservedLocationStripe", portal, new Vector3(0,.13f,-1), new Vector3(2.8f,.04f,.18f), "Marker", false);
        Transform lighting = Group("Lighting", root.transform);
        var lightObject = new GameObject("Sun"); lightObject.transform.SetParent(lighting, false);
        Light sun = lightObject.AddComponent<Light>();
        sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
        sun.lightmapBakeType = LightmapBakeType.Realtime;
        sun.shadowStrength = .85f; sun.shadowBias = .08f; sun.shadowNormalBias = .35f;
        DayNightCycle cycle = lightObject.AddComponent<DayNightCycle>();
        var serialized = new SerializedObject(cycle);
        serialized.FindProperty("settings").objectReferenceValue = settings;
        serialized.FindProperty("sun").objectReferenceValue = sun;
        serialized.FindProperty("skyboxTemplate").objectReferenceValue = Palette["Sky"];
        serialized.FindProperty("inputActions").objectReferenceValue = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
        serialized.FindProperty("minutesPerRealSecond").floatValue = ruins ? 1.5f : 4.25f;
        serialized.FindProperty("accelerationMultiplier").floatValue = 8;
        // Phase 7 supersedes the per-scene time ceilings: the absolute clock is unbounded and the visual day
        // repeats through a modulo of 1440 minutes. Both scenes cold-start inside daylight at 09:00.
        serialized.FindProperty("editorColdStartMinutes").doubleValue = 540d;
        serialized.FindProperty("atmosphereTint").colorValue = ruins ? new Color(.82f,.78f,.98f) : Color.white;
        serialized.FindProperty("ambientMultiplier").floatValue = ruins ? .88f : 1;
        serialized.FindProperty("sunlightMultiplier").floatValue = ruins ? .86f : 1;
        serialized.FindProperty("fogMultiplier").floatValue = ruins ? 1.45f : 1;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        if (ruins)
        {
            FillLight("CorruptionFill_Violet", lighting, new Vector3(-9,2,7), new Color(.40f,.18f,.70f), 1.3f, 10);
            FillLight("CorruptionFill_Cyan", lighting, new Vector3(11,2,-3), new Color(.18f,.65f,.70f), 1.1f, 9);
        }
        Transform cameraRoot = Group("Phase2Preview_ONLY_NoPlayerController", root.transform);
        var cameraObject = new GameObject("PreviewCamera"); cameraObject.transform.SetParent(cameraRoot,false); cameraObject.tag="MainCamera";
        Camera camera = cameraObject.AddComponent<Camera>();
        camera.transform.position = ruins ? new Vector3(-11,5.5f,-17) : new Vector3(0,4.8f,-18);
        camera.transform.LookAt(ruins ? new Vector3(1,2,5) : new Vector3(0,2,4));
        camera.fieldOfView = 76; camera.nearClipPlane = .15f; camera.farClipPlane = 160;
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.allowHDR = true; cameraObject.AddComponent<AudioListener>();
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        Preview(settings.Evaluate(ruins ? 1080d : 540d), sun, ruins);
        Lightmapping.realtimeGI = false;
        Lightmapping.bakedGI = false;
        EditorSceneManager.MarkSceneDirty(scene);
        Require(EditorSceneManager.SaveScene(scene,path), "Unable to save " + path);
    }
    private static void Preview(DayNightSettings.VisualState state, Light sun, bool ruins)
    {
        Color tint = ruins ? new Color(.82f,.78f,.98f) : Color.white;
        float ambient = ruins ? .88f : 1;
        sun.transform.rotation = Quaternion.Euler(state.SunEuler);
        sun.color = state.SunColor * tint; sun.intensity = state.SunIntensity * (ruins ? .86f : 1);
        RenderSettings.sun = sun; RenderSettings.skybox = Palette["Sky"];
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = state.AmbientSky * tint * ambient;
        RenderSettings.ambientEquatorColor = state.AmbientEquator * tint * ambient;
        RenderSettings.ambientGroundColor = state.AmbientGround * tint * ambient;
        RenderSettings.fog = true; RenderSettings.fogMode=FogMode.ExponentialSquared;
        RenderSettings.fogColor=state.FogColor*tint; RenderSettings.fogDensity=state.FogDensity*(ruins?1.45f:1);
        RenderSettings.reflectionIntensity=.15f;
    }
    private static void FillLight(string name, Transform parent, Vector3 position, Color color, float intensity, float range)
    {
        Transform t=Group(name,parent); t.localPosition=position;
        Light l=t.gameObject.AddComponent<Light>(); l.type=LightType.Point; l.color=color; l.intensity=intensity; l.range=range; l.shadows=LightShadows.None;
    }
    private static void BuildForest(Transform env)
    {
        Transform paths=Group("ClearingPaths",env);
        Box("ApproachPath",paths,new Vector3(0,.015f,-7),new Vector3(4,.03f,24),"ForestPath",false);
        Transform trees=Group("TreeSilhouettes",env);
        Vector3[] positions={new Vector3(-17,0,-14),new Vector3(-18,0,-6),new Vector3(-17,0,3),new Vector3(-17,0,12),new Vector3(-11,0,17),new Vector3(-5,0,18),new Vector3(6,0,18),new Vector3(13,0,17),new Vector3(18,0,10),new Vector3(17,0,1),new Vector3(18,0,-8),new Vector3(15,0,-16),new Vector3(-10,0,-18)};
        for(int i=0;i<positions.Length;i++)
        {
            Transform tree=Group("Tree_"+(i+1),trees); tree.localPosition=positions[i];
            float height=5.8f+(i%4)*.8f;
            Primitive("Trunk",PrimitiveType.Cylinder,tree,new Vector3(0,height*.5f,0),new Vector3(.65f,height*.5f,.65f),"Bark");
            if(i%3!=0) MeshObject("SparseCanopy",canopyMesh,tree,new Vector3(0,height*.65f,0),new Vector3(2.4f,3.8f,2.4f),"Foliage",false);
            for(int j=0;j<2;j++)
            {
                var b=Primitive("DeadBranch",PrimitiveType.Cylinder,tree,new Vector3(j==0?-.7f:.65f,height*.68f+j*.5f,0),new Vector3(.18f,1.1f,.18f),"Bark",false);
                b.transform.localRotation=Quaternion.Euler(15,j*75,j==0?45:-48);
            }
        }
        Transform rocks=Group("RockSilhouettes",env);
        for(int i=0;i<12;i++)
        {
            float x=i<6?-18:18; float z=-15+(i%6)*6;
            MeshObject("PerimeterRock_"+i,rockMesh,rocks,new Vector3(x,1.2f,z),new Vector3(3,2.4f,3.5f),"Rock",true);
        }
        Transform cover=Group("LowCover",env);
        MeshObject("BoulderCover_W",rockMesh,cover,new Vector3(-6,.65f,-2),new Vector3(4,1.3f,2.8f),"Rock",true);
        MeshObject("BoulderCover_NE",rockMesh,cover,new Vector3(8,.7f,7),new Vector3(3.8f,1.4f,2.8f),"Rock",true);
        Box("FallenTrunkCover_E",cover,new Vector3(7,.55f,-7),new Vector3(4.5f,1.1f,1.2f),"ForestCover").transform.localRotation=Quaternion.Euler(0,22,0);
        Box("FallenTrunkCover_NW",cover,new Vector3(-7,.55f,9),new Vector3(4,1.1f,1.1f),"ForestCover").transform.localRotation=Quaternion.Euler(0,-28,0);
        Transform curse=Group("CursedBoundaryStones",env);
        for(int i=0;i<3;i++)
        {
            Box("StandingStone_"+i,curse,new Vector3(12+i*1.4f,1.5f,13-i),new Vector3(.65f,3,.65f),"Rock").transform.localRotation=Quaternion.Euler(0,0,8-i*7);
            Box("MutedCurseMark_"+i,curse,new Vector3(12+i*1.4f,1.7f,12.65f-i),new Vector3(.13f,.6f,.04f),"CorruptionViolet",false);
        }
    }
    private static void BuildRuins(Transform env)
    {
        Transform paving=Group("CourtyardPaving",env);
        Box("CentralCourtInset",paving,new Vector3(0,.025f,1),new Vector3(13,.05f,14),"RuinsDarkStone",false);
        for(int i=0;i<6;i++) Box("ProcessionalStep_"+i,paving,new Vector3(2,.045f,-15+i*2.1f),new Vector3(4,.09f,1.8f),"RuinsStone",false);
        Transform walls=Group("BrokenWalls",env);
        Box("NorthWall_W",walls,new Vector3(-10,2.6f,18.5f),new Vector3(15,5.2f,1.3f),"RuinsStone");
        Box("NorthBrokenWing",walls,new Vector3(2,1.5f,18.5f),new Vector3(6,3,1.3f),"RuinsDarkStone");
        Box("EastWall_N",walls,new Vector3(18.2f,2,11),new Vector3(1.2f,4,12),"RuinsStone");
        Box("WestWall_S",walls,new Vector3(-18.2f,2,-6),new Vector3(1.2f,4,13),"RuinsDarkStone");
        Box("InteriorBrokenScreen",walls,new Vector3(-10,1.3f,7),new Vector3(1.1f,2.6f,7),"RuinsStone");
        Transform columns=Group("PillarsAndFragments",env);
        Vector3[] p={new Vector3(-7,0,11),new Vector3(6,0,11),new Vector3(-7,0,-4),new Vector3(6,0,-4),new Vector3(14,0,6),new Vector3(-14,0,15)};
        for(int i=0;i<p.Length;i++)
        {
            Transform pillar=Group("Pillar_"+i,columns); pillar.localPosition=p[i];
            float h=i==2?2:4.6f+i%2;
            Box("Plinth",pillar,new Vector3(0,.2f,0),new Vector3(1.9f,.4f,1.9f),"RuinsDarkStone");
            Primitive("Shaft",PrimitiveType.Cylinder,pillar,new Vector3(0,h*.5f+.4f,0),new Vector3(1.15f,h*.5f,1.15f),"RuinsStone");
            if(i!=2) Box("Capital",pillar,new Vector3(0,h+.5f,0),new Vector3(1.7f,.35f,1.7f),"RuinsStone");
        }
        Box("BrokenLintel",columns,new Vector3(-.5f,5.4f,11),new Vector3(13, .65f,1.2f),"RuinsDarkStone");
        Transform cover=Group("LowCover",env);
        Box("Cover_WestSarcophagus",cover,new Vector3(-8,.65f,-8),new Vector3(2.5f,1.3f,4),"RuinsStone");
        Box("Cover_EastBrokenWall",cover,new Vector3(10,.6f,-1),new Vector3(5,1.2f,1.3f),"RuinsStone");
        Box("Cover_NorthRubbleBlock",cover,new Vector3(1,.55f,12),new Vector3(3.6f,1.1f,1.4f),"RuinsDarkStone");
        Box("Cover_WestRubbleBlock",cover,new Vector3(-12,.5f,1),new Vector3(3,1,2),"RuinsDarkStone");
        Transform rubble=Group("Rubble",env);
        for(int i=0;i<18;i++)
        {
            float x=i<9?-15+(i%3)*2.6f:10+(i%3)*2.2f; float z=i<9?12+(i/3)*1.3f:7+(i%5)*2;
            MeshObject("Rubble_"+i,rockMesh,rubble,new Vector3(x,.3f,z),new Vector3(1.4f,.6f,1.3f),"RuinsDarkStone",true);
        }
        Transform corruption=Group("CorruptionPlaceholders",env);
        for(int i=0;i<8;i++)
        {
            float x=i<4?-4.7f:4.7f; float z=-1+(i%4)*2.7f;
            Box("InlaidCorruption_"+i,corruption,new Vector3(x,.065f,z),new Vector3(.12f,.03f,1.7f),i%2==0?"CorruptionCyan":"CorruptionViolet",false).transform.localRotation=Quaternion.Euler(0,i%2==0?20:-25,0);
        }
        for(int i=0;i<4;i++)
            Box("CorruptedObelisk_"+i,corruption,new Vector3(i%2==0?-9:11,1+i*.2f,i<2?7:-3),new Vector3(.35f,2+i*.4f,.35f),i%2==0?"CorruptionViolet":"CorruptionCyan").transform.localRotation=Quaternion.Euler(0,30,9-i*4);
    }
    private static Transform Group(string name,Transform parent) { var go=new GameObject(name); go.transform.SetParent(parent,false); return go.transform; }
    private static GameObject Box(string name,Transform parent,Vector3 position,Vector3 scale,string material,bool collider=true) { return Primitive(name,PrimitiveType.Cube,parent,position,scale,material,collider); }
    private static GameObject Primitive(string name,PrimitiveType type,Transform parent,Vector3 position,Vector3 scale,string material,bool collider=true)
    {
        var go=GameObject.CreatePrimitive(type); go.name=name; go.transform.SetParent(parent,false); go.transform.localPosition=position; go.transform.localScale=scale;
        go.GetComponent<Renderer>().sharedMaterial=Palette[material];
        if(!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
        GameObjectUtility.SetStaticEditorFlags(go,StaticEditorFlags.BatchingStatic);
        return go;
    }
    private static GameObject MeshObject(string name,Mesh mesh,Transform parent,Vector3 position,Vector3 scale,string material,bool collider)
    {
        Transform t=Group(name,parent); t.localPosition=position; t.localScale=scale;
        t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh; t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=Palette[material];
        if(collider) { var c=t.gameObject.AddComponent<BoxCollider>(); c.size=new Vector3(.78f,.75f,.78f); }
        GameObjectUtility.SetStaticEditorFlags(t.gameObject,StaticEditorFlags.BatchingStatic);
        return t.gameObject;
    }
    private static Mesh BuildRock()
    {
        string path="Assets/Game/Models/GrayboxRock.asset";
        Mesh existing=AssetDatabase.LoadAssetAtPath<Mesh>(path); if(existing!=null)return existing;
        Vector3[] v={new Vector3(0,.5f,0),new Vector3(0,-.5f,0),new Vector3(-.55f,0,-.45f),new Vector3(.45f,0,-.5f),new Vector3(.55f,0,.45f),new Vector3(-.45f,0,.5f)};
        int[] triangles={0,3,2,0,4,3,0,5,4,0,2,5,1,2,3,1,3,4,1,4,5,1,5,2};
        return FlatMesh("GrayboxRock",v,triangles,path);
    }
    private static Mesh BuildCanopy()
    {
        string path="Assets/Game/Models/GrayboxCanopy.asset";
        Mesh existing=AssetDatabase.LoadAssetAtPath<Mesh>(path); if(existing!=null)return existing;
        var v=new List<Vector3>{new Vector3(0,1,0),Vector3.zero};
        for(int i=0;i<7;i++){float a=i*Mathf.PI*2/7;v.Add(new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)));}
        var tr=new List<int>(); for(int i=0;i<7;i++){int a=i+2,b=(i+1)%7+2;tr.AddRange(new[]{0,b,a,1,a,b});}
        return FlatMesh("GrayboxCanopy",v.ToArray(),tr.ToArray(),path);
    }
    private static Mesh FlatMesh(string name,Vector3[] vertices,int[] indices,string path)
    {
        Vector3[] flat=indices.Select(i=>vertices[i]).ToArray();
        var mesh=new Mesh{name=name,vertices=flat,triangles=Enumerable.Range(0,flat.Length).ToArray()};
        mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);return mesh;
    }
    public static string Inspect()
    {
        Require(!EditorApplication.isPlaying,"Use Edit Mode for asset inspection.");
        var result=new List<string>();
        foreach(string path in new[]{Forest,Ruins})
        {
            var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
            var root=scene.GetRootGameObjects().Single(g=>g.name=="LevelRoot");
            Require(root.GetComponentsInChildren<LevelController>().Length==1,"LevelController count");
            Require(root.GetComponentsInChildren<GameSession>(true).Length==0,"No serialized GameSession allowed");
            Require(root.GetComponentsInChildren<DayNightCycle>().Length==1,"Clock presenter count");
            Light[] lights=root.GetComponentsInChildren<Light>();
            Require(lights.Count(l=>l.type==LightType.Directional&&l.shadows!=LightShadows.None)==1,"Directional budget");
            Require(lights.Count(l=>l.type!=LightType.Directional)<=2,"Local-light budget");
            Require(lights.All(l=>l.type==LightType.Directional||l.shadows==LightShadows.None),"Additional shadows");
            result.Add(scene.name+": one LevelRoot/controller/cycle/camera; 40x40 ground; "+root.GetComponentsInChildren<Renderer>().Length+" renderers; "+lights.Length+" lights; no serialized session.");
        }
        var pipeline=(UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
        Require(pipeline.shadowCascadeCount==2 && Math.Abs(pipeline.shadowDistance-35)<.01,"Shadow budget");
        Require(!pipeline.supportsAdditionalLightShadows,"Additional-light shadows disabled");
        EditorSceneManager.OpenScene(Forest,OpenSceneMode.Single);
        return string.Join("\n",result)+"\nDedicated Forward URP: 2 cascades / 35m, no SSAO, no GI, 2x MSAA. Original template assets untouched.";
    }
    private static void Require(bool condition,string message) { if(!condition)throw new InvalidOperationException(message); }
}
