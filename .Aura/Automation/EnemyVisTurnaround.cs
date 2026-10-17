using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Phase 7 — Level01 enemy F01..F05 turnaround.
//
// The studio is built at (0, 600, 0) — far outside the level — so no level geometry can enter the
// frame even if a level light or camera is missed. Every scene light / camera / HUD canvas is
// disabled, DayNightCycle is disabled so RenderSettings is not rewritten mid-capture, and three
// neutral directional lights plus flat ambient replace the level's presentation.
//
// Capture is an explicit RenderTexture render + ReadPixels + EncodeToPNG, NOT
// ScreenCapture.CaptureScreenshot (which produced intermittent garbage frames on the last pass).
// Each plate is measured as it is written so a blank or uniform frame is reported as such rather
// than silently accepted.
public static class EnemyVisTurnaround
{
    private const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string OutFolder = "Phase7Level01EnemyShots";

    private const int PlateW = 1080;
    private const int PlateH = 1440;
    private const float Distance = 3.6f;
    private const float Fov = 40f;
    private const float FocusY = 1.01f;
    private const float ElevationDeg = 6f;

    // The bark albedo is a dark value (0.152 sRGB ≈ 0.019 linear), so a physically-scaled studio rig
    // renders the creature as an almost-black silhouette. Exposure is therefore carried mostly by the
    // ambient probe, which contributes diffuse only — pushing it through the directional lights instead
    // blows out specular highlights on the small convex pieces (knee plugs, claws).
    private const float AmbientExposure = 1.50f;

    private static readonly Vector3 StudioOrigin = new Vector3(0f, 600f, 0f);

    private static readonly string[] Names =
    {
        "F01_Front", "F02_FrontThreeQuarter", "F03_Side", "F04_BackThreeQuarter", "F05_Back"
    };
    private static readonly float[] Yaws = { 0f, 40f, 90f, 140f, 180f };

    private static string outDir;
    private static readonly StringBuilder log = new StringBuilder();
    private static bool registered;
    private static int index;
    private static int targetFrame;
    private static int captures;
    private static Camera cam;
    private static GameObject studio;
    private static GameObject enemy;

    // Restored on finish so the running session is left exactly as it was found.
    private static readonly List<Light> disabledLights = new List<Light>();
    private static readonly List<Camera> disabledCameras = new List<Camera>();
    private static readonly List<Canvas> disabledCanvases = new List<Canvas>();
    private static readonly List<MonoBehaviour> disabledCycles = new List<MonoBehaviour>();
    private static bool savedFog;
    private static UnityEngine.Rendering.AmbientMode savedAmbientMode;
    private static Color savedAmbient;
    private static Material savedSkybox;

    public static string Execute()
    {
        if (!Application.isPlaying) return "ERROR: Play Mode is required.";
        if (registered) return "ERROR: turnaround already running.";

        outDir = Path.Combine(Directory.GetCurrentDirectory(), ".Aura", "Automation", OutFolder);
        Directory.CreateDirectory(outDir);

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) return "ERROR: prefab missing at " + PrefabPath;

        studio = new GameObject("VisualStudio");
        studio.transform.SetPositionAndRotation(StudioOrigin, Quaternion.identity);

        // Take only the visual subtree: the gameplay root, its agent and its collider never enter the studio.
        GameObject temp = UnityEngine.Object.Instantiate(prefab);
        temp.SetActive(false);
        Transform visual = temp.transform.Find("Visual");
        if (visual == null) { UnityEngine.Object.Destroy(temp); return "ERROR: prefab has no Visual child."; }
        visual.SetParent(studio.transform, false);
        visual.gameObject.SetActive(true);
        visual.localPosition = Vector3.zero;
        visual.localRotation = Quaternion.identity;
        visual.localScale = Vector3.one;
        UnityEngine.Object.Destroy(temp);
        enemy = visual.gameObject;

        // Neutral environment.
        foreach (Light l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.enabled) { l.enabled = false; disabledLights.Add(l); }
        foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            if (c.enabled) { c.enabled = false; disabledCameras.Add(c); }
        foreach (Canvas c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c.enabled) { c.enabled = false; disabledCanvases.Add(c); }
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (mb != null && mb.GetType().Name == "DayNightCycle" && mb.enabled) { mb.enabled = false; disabledCycles.Add(mb); }

        savedFog = RenderSettings.fog;
        savedAmbientMode = RenderSettings.ambientMode;
        savedAmbient = RenderSettings.ambientLight;
        savedSkybox = RenderSettings.skybox;

        RenderSettings.fog = false;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.98f, .975f, .96f) * AmbientExposure;
        RenderSettings.skybox = null;

        // RenderSettings alone does not refresh the ambient probe used by URP shading, so without this
        // the creature is lit by the previous environment and reads as a black cut-out.
        DynamicGI.UpdateEnvironment();

        // Three-point neutral rig: key from front-left, cool fill from front-right, rim from behind.
        Key(new Vector3(-50f, 18f, 0f), new Color(1f, .98f, .94f), 3.50f);
        Key(new Vector3(35f, 8f, 0f), new Color(.80f, .85f, 1f), 1.50f);
        Key(new Vector3(170f, 25f, 0f), new Color(.92f, .94f, 1f), 1.20f);
        // Low frontal bounce so the shadow side reads as form rather than a black cut-out.
        Key(new Vector3(-12f, 6f, 0f), new Color(1f, .96f, .90f), 0.80f);

        var camGo = new GameObject("StudioCamera");
        cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = Fov;
        cam.nearClipPlane = .05f;
        cam.farClipPlane = 60f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(.165f, .165f, .175f);
        cam.depth = 100;
        cam.allowHDR = true;

        // The level's global Volume (tonemapping + vignette) otherwise lands on the plate and crushes
        // the dark bark toward black with a darkened border — a neutral studio render must not carry it.
        UniversalAdditionalCameraData camData = cam.GetUniversalAdditionalCameraData();
        camData.renderPostProcessing = false;
        camData.antialiasing = AntialiasingMode.None;
        camData.renderShadows = true;

        Renderer[] renderers = enemy.GetComponentsInChildren<Renderer>(true);
        int verts = 0, tris = 0;
        var matSet = new List<string>();
        var block = new MaterialPropertyBlock();
        foreach (Renderer r in renderers)
        {
            MeshFilter mf = r.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                verts += mf.sharedMesh.vertexCount;
                tris += mf.sharedMesh.triangles.Length / 3;
            }
            foreach (Material m in r.sharedMaterials)
                if (m != null) { string p = AssetDatabase.GetAssetPath(m); if (!matSet.Contains(p)) matSet.Add(p); }

            // Kill specular for the plate only. Directional intensity high enough to model the form on a
            // near-black albedo would otherwise blow out highlights on the claws and joint plugs. This
            // is a per-renderer property block: the material assets are never modified.
            r.GetPropertyBlock(block);
            block.SetFloat("_Smoothness", 0f);
            block.SetFloat("_Metallic", 0f);
            r.SetPropertyBlock(block);
        }
        Bounds b = renderers.Length > 0 ? renderers[0].bounds : new Bounds();
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

        log.AppendLine("scene      : " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        log.AppendLine("studio     : " + F(StudioOrigin) + "  (outside the level)");
        log.AppendLine("renderers  : " + renderers.Length + "   verts " + verts + "   tris " + tris);
        log.AppendLine("materials  : " + matSet.Count + "   " + string.Join(", ", matSet.ToArray()));
        log.AppendLine("bounds     : size " + F(b.size) + " centre " + F(b.center));
        log.AppendLine("environment: lights off " + disabledLights.Count + ", cameras off " + disabledCameras.Count +
                       ", canvases off " + disabledCanvases.Count + ", daynight off " + disabledCycles.Count);
        log.AppendLine("capture    : RenderTexture " + PlateW + "x" + PlateH + " AA4, " + Distance.ToString("F1", CultureInfo.InvariantCulture) +
                       " m, fov " + Fov.ToString("F1", CultureInfo.InvariantCulture) + ", elevation " + ElevationDeg.ToString("F1", CultureInfo.InvariantCulture) + " deg");
        log.AppendLine("exposure   : ambient " + AmbientExposure.ToString("F2", CultureInfo.InvariantCulture) +
                       ", key 3.50 / fill 1.50 / rim 1.20 / bounce 0.80, specular off (capture only; no asset touched)");
        log.AppendLine();

        registered = true;
        index = 0;
        captures = 0;
        Place(0);
        targetFrame = Time.frameCount + 6;
        EditorApplication.update += Tick;
        return "ARMED turnaround\n" + log;
    }

    private static void Key(Vector3 euler, Color color, float intensity)
    {
        var go = new GameObject("StudioKey");
        go.transform.SetParent(studio.transform, false);
        go.transform.rotation = Quaternion.Euler(euler);
        Light l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = color;
        l.intensity = intensity;
        // Shadowless three-point rig: for a turnaround plate, form and material read matter and
        // self-shadowing only darkens the very surfaces being reviewed.
        l.shadows = LightShadows.None;
    }

    private static void Place(int i)
    {
        float yaw = Yaws[i] * Mathf.Deg2Rad;
        float elev = ElevationDeg * Mathf.Deg2Rad;
        Vector3 target = StudioOrigin + new Vector3(0f, FocusY, 0f);
        Vector3 pos = target + new Vector3(
            Mathf.Sin(yaw) * Distance * Mathf.Cos(elev),
            Mathf.Sin(elev) * Distance,
            Mathf.Cos(yaw) * Distance * Mathf.Cos(elev));
        cam.transform.position = pos;
        cam.transform.LookAt(target, Vector3.up);
    }

    private static void Tick()
    {
        if (!Application.isPlaying) { Finish("play mode ended early"); return; }
        if (Time.frameCount < targetFrame) return;

        if (captures <= index)
        {
            Capture(index);
            captures++;
            targetFrame = Time.frameCount + 4;
            return;
        }

        index++;
        if (index < Names.Length)
        {
            Place(index);
            targetFrame = Time.frameCount + 4;
        }
        else Finish("complete");
    }

    // Linear -> sRGB transfer function. Applied explicitly because the render target readback hands
    // back linear radiance, and writing that straight into the PNG renders every plate several stops
    // too dark (background 0.165 destroys the whole frame that way).
    private static double ToSrgb(double linear)
    {
        if (linear <= 0.0031308) return 12.92 * linear;
        return 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
    }

    private static byte Encode(double linear)
    {
        if (linear <= 0.0) return 0;
        if (linear >= 1.0) return 255;
        double v = ToSrgb(linear) * 255.0;
        return (byte)(v < 0 ? 0 : v > 255 ? 255 : Math.Round(v));
    }

    // Explicit offscreen render. No ScreenCapture: the previous pass produced intermittent garbage
    // frames through it, and an explicit target texture makes the pixels readable for measurement.
    private static void Capture(int i)
    {
        RenderTexture rt = null;
        Texture2D src = null;
        Texture2D dst = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            // Linear float target: no implicit colour-space conversion anywhere in the chain.
            rt = new RenderTexture(PlateW, PlateH, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                antiAliasing = 4,
                name = "EnemyPlateRT"
            };
            rt.Create();

            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;

            src = new Texture2D(PlateW, PlateH, TextureFormat.RGBAHalf, false, true);
            src.ReadPixels(new Rect(0, 0, PlateW, PlateH), 0, 0, false);
            src.Apply();

            Color[] linear = src.GetPixels();

            // Explicit encode to display-referred sRGB bytes.
            var outPx = new Color32[linear.Length];
            for (int p = 0; p < linear.Length; p++)
            {
                Color c = linear[p];
                outPx[p] = new Color32(Encode(c.r), Encode(c.g), Encode(c.b), 255);
            }

            // Blank/uniform frame detector: fraction of pixels that differ measurably from the
            // corner pixel, plus the mean luma of the creature itself.
            Color32 corner = outPx[0];
            int differing = 0;
            double luma = 0, bodyLumaSum = 0;
            for (int p = 0; p < outPx.Length; p++)
            {
                Color32 c = outPx[p];
                double pl = (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                luma += pl;
                if (Math.Abs(c.r - corner.r) > 3 || Math.Abs(c.g - corner.g) > 3 || Math.Abs(c.b - corner.b) > 3)
                {
                    differing++;
                    bodyLumaSum += pl;
                }
            }
            double meanLuma = luma / outPx.Length;
            double contentPct = 100.0 * differing / outPx.Length;
            double bodyMean = differing > 0 ? bodyLumaSum / differing : 0.0;

            dst = new Texture2D(PlateW, PlateH, TextureFormat.RGB24, false, false);
            dst.SetPixels32(outPx);
            dst.Apply();
            byte[] png = dst.EncodeToPNG();

            string file = Names[i] + ".png";
            File.WriteAllBytes(Path.Combine(outDir, file), png);

            // A genuinely blank/uniform plate sits near 0%; the creature's own silhouette covers
            // roughly 10-20% of the frame, so anything below 4% is a failed render.
            string verdict = contentPct < 4.0 ? "  <<< SUSPECT: near-uniform frame" : "";
            log.AppendLine(Names[i] + "  yaw " + Yaws[i].ToString("F0", CultureInfo.InvariantCulture).PadLeft(3) +
                           "  cam " + F(cam.transform.position) +
                           "  bg " + corner.r + "/" + corner.g + "/" + corner.b +
                           "  bodyLuma " + bodyMean.ToString("F4", CultureInfo.InvariantCulture) +
                           "  content " + contentPct.ToString("F1", CultureInfo.InvariantCulture) + "%" +
                           "  " + png.Length + " B  -> " + file + verdict);
        }
        catch (Exception e)
        {
            log.AppendLine(Names[i] + "  CAPTURE FAILED: " + e.Message);
        }
        finally
        {
            RenderTexture.active = previous;
            if (cam != null) cam.targetTexture = null;
            if (src != null) UnityEngine.Object.DestroyImmediate(src);
            if (dst != null) UnityEngine.Object.DestroyImmediate(dst);
            if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
        }
    }

    private static void Finish(string reason)
    {
        registered = false;
        EditorApplication.update -= Tick;

        if (cam != null) UnityEngine.Object.Destroy(cam.gameObject);
        if (studio != null) UnityEngine.Object.Destroy(studio);

        foreach (Light l in disabledLights) if (l != null) l.enabled = true;
        foreach (Camera c in disabledCameras) if (c != null) c.enabled = true;
        foreach (Canvas c in disabledCanvases) if (c != null) c.enabled = true;
        foreach (MonoBehaviour mb in disabledCycles) if (mb != null) mb.enabled = true;

        RenderSettings.fog = savedFog;
        RenderSettings.ambientMode = savedAmbientMode;
        RenderSettings.ambientLight = savedAmbient;
        RenderSettings.skybox = savedSkybox;

        var sb = new StringBuilder();
        sb.AppendLine("Level01 enemy turnaround");
        sb.AppendLine("reason   : " + reason);
        sb.AppendLine("captures : " + captures.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("output   : " + outDir);
        sb.AppendLine();
        sb.Append(log);
        try { File.WriteAllText(Path.Combine(outDir, "TurnaroundStatus.txt"), sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[Turnaround] status write failed: " + e.Message); }
        Debug.Log("[Turnaround] finished (" + reason + ") captures=" + captures);
    }

    private static string F(Vector3 v)
    {
        return "(" + F1(v.x) + ", " + F1(v.y) + ", " + F1(v.z) + ")";
    }

    private static string F1(float v) { return v.ToString("F2", CultureInfo.InvariantCulture); }
}
