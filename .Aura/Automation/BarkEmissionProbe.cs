using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Waves;
using JuegoTI.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.Universal;

// Phase 7 - diagnostic probe for the Level01 night gate failure.
//
// The gate measured body mean 0.039 against a background band of 0.155, and its emission control
// (the same mask on a frame with _EMISSION disabled) came back byte-identical, so the control could
// not prove that the body pixels are the creature. This probe answers the one question that matters
// before any material value is touched:
//
//   does the Bark material's _EmissionColor reach the rendered frame at all?
//
// It renders the SAME framing four times and reports the masked body statistics for each:
//   A shipped              - the prefab exactly as authored
//   B _EMISSION disabled   - the gate's own control, applied to runtime instances only
//   C emission = magenta   - a value the eye cannot miss; if the body stays black, the emission
//                            path is broken rather than dim
//   D emission = black     - explicit zero, in case the keyword state is confused rather than off
//
// Nothing is written to any asset. Every material change is made to a runtime instance and dropped.
public static class BarkEmissionProbe
{
    private const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string BodyPath = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat";
    private const string AccentPath = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat";
    private const string OutFolder = "Phase7BarkProbe";
    private const string StatusFile = ".Aura/Automation/BarkEmissionProbe.txt";

    private const double NightMinutes = 1260d;
    private const int Width = 1920;
    private const int Height = 1080;
    private const int Margin = 8;
    private const int Band = 20;

    private const float EyeDistance = 6.0f;
    private const float EyeHeight = 1.50f;
    private const float AimHeight = 1.02f;

    private static string outDir;
    private static readonly StringBuilder log = new StringBuilder();
    private static bool running;
    private static int step;
    private static int nextFrame;
    private static string result = "not measured";

    private static Camera cam;
    private static Camera gateCam;
    private static GameObject stand;
    private static DayNightCycle cycle;
    private static GameSession session;
    private static WaveManager waves;

    private static readonly List<GameObject> parked = new List<GameObject>();
    private static readonly List<Canvas> hudCanvases = new List<Canvas>();
    private static readonly List<bool> hudWasEnabled = new List<bool>();

    public static string Execute()
    {
        if (!Application.isPlaying) return "ERROR: Play Mode is required for the bark emission probe.";

        outDir = Path.Combine(Directory.GetCurrentDirectory(), ".Aura", "Automation", OutFolder);
        Directory.CreateDirectory(outDir);

        cam = Camera.main;
        if (cam == null)
            foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (c.enabled && c.gameObject.activeInHierarchy) { cam = c; break; }
        if (cam == null) return "ERROR: no enabled scene camera found.";

        cycle = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>();
        session = GameSession.Instance;
        waves = UnityEngine.Object.FindFirstObjectByType<WaveManager>();
        if (cycle == null) return "ERROR: no DayNightCycle in the scene.";
        if (session == null) return "ERROR: no GameSession instance.";

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) return "ERROR: prefab missing at " + PrefabPath;

        stand = UnityEngine.Object.Instantiate(prefab);
        stand.name = "BarkProbeEnemy";
        var standAgent = stand.GetComponent<NavMeshAgent>();
        if (standAgent != null) standAgent.enabled = false;
        var standController = stand.GetComponent<EnemyController>();
        if (standController != null) standController.enabled = false;
        var standHealth = stand.GetComponent<EnemyHealth>();
        if (standHealth != null) standHealth.enabled = false;

        var go = new GameObject("BarkProbeCamera");
        gateCam = go.AddComponent<Camera>();
        gateCam.fieldOfView = cam.fieldOfView;
        gateCam.nearClipPlane = cam.nearClipPlane;
        gateCam.farClipPlane = cam.farClipPlane;
        gateCam.clearFlags = cam.clearFlags;
        gateCam.backgroundColor = cam.backgroundColor;
        gateCam.depth = cam.depth + 5;
        var srcData = cam.GetUniversalAdditionalCameraData();
        var dstData = gateCam.GetUniversalAdditionalCameraData();
        dstData.renderPostProcessing = srcData.renderPostProcessing;
        dstData.antialiasing = srcData.antialiasing;
        gateCam.enabled = false;

        if (waves != null)
            foreach (EnemyHealth h in waves.AliveEnemies)
            {
                if (h == null || h.IsDead) continue;
                if (h.gameObject.activeSelf) { h.gameObject.SetActive(false); parked.Add(h.gameObject); }
            }

        log.AppendLine("probe        : does EnemyLeaf01_Bark emission reach the frame at 21:00 in Level01?");
        log.AppendLine("enemy        : " + PrefabPath);
        log.AppendLine("clock now    : " + GameSession.FormatClock(session.CurrentTime) +
                       "  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                       "  state " + cycle.VisualStateName);
        log.AppendLine("gate camera  : " + Width + "x" + Height + " fov " + F1(gateCam.fieldOfView) +
                       " post-processing " + (dstData.renderPostProcessing ? "on" : "off"));
        log.AppendLine();

        running = true;
        step = 0;
        nextFrame = Time.frameCount + 10;
        EditorApplication.update += Tick;
        return "ARMED bark emission probe\n" + log;
    }

    private static void Tick()
    {
        if (!Application.isPlaying) { Finish("play mode ended early"); return; }
        if (Time.frameCount < nextFrame) return;

        switch (step)
        {
            case 0:
                cycle.SetClockSuspended(true);
                session.AdvanceToNextOccurrenceOfTimeOfDay(NightMinutes);
                cycle.RefreshPresentation();
                log.AppendLine("time-of-day  : " + GameSession.FormatClock(session.CurrentTime) +
                               "  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                               "  state " + cycle.VisualStateName);
                log.AppendLine();
                nextFrame = Time.frameCount + 40;
                step++;
                break;
            case 1:
                PlaceStandAndCamera();
                HideHud();
                nextFrame = Time.frameCount + 4;
                step++;
                break;
            case 2:
                Probe();
                nextFrame = Time.frameCount + 4;
                step++;
                break;
            default:
                Finish("complete");
                break;
        }
    }

    private static Vector3 GroundPoint()
    {
        Transform c = cam.transform;
        Vector3 forward = c.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        for (int i = 0; i < 3; i++)
        {
            float d = 7.5f - i * 1.2f;
            Vector3 candidate = c.position + forward * d;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 2.5f, NavMesh.AllAreas))
                return navHit.position;
        }

        Vector3 fallback = c.position + forward * EyeDistance;
        if (Physics.Raycast(fallback + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return new Vector3(fallback.x, c.position.y - 1.6f, fallback.z);
    }

    private static void PlaceStandAndCamera()
    {
        Vector3 standPos = GroundPoint();
        stand.SetActive(true);
        stand.transform.position = standPos;

        Vector3 fromPlayer = standPos - cam.transform.position;
        fromPlayer.y = 0f;
        if (fromPlayer.sqrMagnitude < 0.0001f) fromPlayer = cam.transform.forward;
        fromPlayer.Normalize();

        stand.transform.rotation = Quaternion.LookRotation(-fromPlayer, Vector3.up);
        gateCam.transform.position = standPos - fromPlayer * EyeDistance + Vector3.up * EyeHeight;
        gateCam.transform.LookAt(standPos + Vector3.up * AimHeight, Vector3.up);

        log.AppendLine("framing      : creature at " + V(standPos) + "  camera at " + V(gateCam.transform.position));
        log.AppendLine();
    }

    private static void HideHud()
    {
        hudCanvases.Clear();
        hudWasEnabled.Clear();
        foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas == null) continue;
            hudCanvases.Add(canvas);
            hudWasEnabled.Add(canvas.enabled);
            canvas.enabled = false;
        }
        log.AppendLine("hud          : " + hudCanvases.Count + " canvas(es) suppressed");
        log.AppendLine();
    }

    private static void Probe()
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture rt = null;
        var bodyRenderers = new List<Renderer>();
        var originals = new List<Material>();
        var instanced = new List<Material>();
        bool wasEnabled = gateCam.enabled;

        try
        {
            gateCam.enabled = true;
            rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            { antiAliasing = 4, name = "BarkProbeRT" };
            rt.Create();
            gateCam.targetTexture = rt;

            foreach (Renderer renderer in stand.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (NightSilhouetteSampler.Classify(renderer, BodyPath, AccentPath) != NightSilhouetteSampler.Body) continue;
                bodyRenderers.Add(renderer);
                originals.Add(renderer.sharedMaterial);
            }
            log.AppendLine("body renderers: " + bodyRenderers.Count);
            if (bodyRenderers.Count == 0) { result = "FAIL - no Bark renderers found on the prefab instances."; return; }

            // Material facts, read off the asset instance the prefab actually points at.
            Material shipped = AssetDatabase.LoadAssetAtPath<Material>(BodyPath);
            log.AppendLine("asset keyword : _EMISSION " + (shipped.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF") +
                           "   shader " + (shipped.shader == null ? "<null>" : shipped.shader.name) +
                           "   _EmissionColor " + C4(shipped.GetColor("_EmissionColor")) +
                           "   _EmissionMap " + (shipped.GetTexture("_EmissionMap") == null ? "<none>" : shipped.GetTexture("_EmissionMap").name) +
                           "   _BaseColor " + C4(shipped.GetColor("_BaseColor")));
            log.AppendLine("renderer state: _EMISSION " + (bodyRenderers[0].sharedMaterial.IsKeywordEnabled("_EMISSION") ? "ON" : "OFF") +
                           "   keywords [" + string.Join(", ", bodyRenderers[0].sharedMaterial.shaderKeywords) + "]");
            log.AppendLine();

            Texture2D frameA = RenderFrame(rt, "A_shipped");
            NightSilhouetteSampler.Mask mask = BuildMask();
            if (mask == null) { result = "FAIL - the silhouette mask could not be built."; if (frameA != null) UnityEngine.Object.Destroy(frameA); return; }
            log.AppendLine("mask         : " + mask.bodyPixels + " body px, " + mask.accentPixels + " accent px, rows " +
                           mask.minY + ".." + mask.maxY + ", columns " + mask.minX + ".." + mask.maxX);
            log.AppendLine();
            Report("A shipped            ", frameA, mask);

            // B: the gate's own control.
            List<Material> instances = Instance(bodyRenderers, instanced);
            foreach (Material m in instances) m.DisableKeyword("_EMISSION");
            Texture2D frameB = RenderFrame(rt, "B_emission_off");
            Report("B _EMISSION disabled ", frameB, mask);

            // C: a value nothing can hide behind.
            foreach (Material m in instances) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", new Color(3f, 0f, 3f, 1f)); }
            Texture2D frameC = RenderFrame(rt, "C_emission_magenta");
            Report("C emission magenta   ", frameC, mask);

            // D: explicit zero.
            foreach (Material m in instances) m.SetColor("_EmissionColor", new Color(0f, 0f, 0f, 1f));
            Texture2D frameD = RenderFrame(rt, "D_emission_black");
            Report("D emission black     ", frameD, mask);

            if (frameA != null && frameC != null)
            {
                double delta = MeanLuma(frameC, mask) - MeanLuma(frameA, mask);
                log.AppendLine();
                log.AppendLine("delta        : body mean C - body mean A = " + F3(delta));
                if (delta > 0.05)
                    result = "PASS - the Bark emission path reaches the frame (magenta lifted the masked body mean by " +
                             F3(delta) + "), so the shipped value is simply too dim for 21:00.";
                else
                    result = "FAIL - the Bark emission path does NOT reach the frame: forcing _EmissionColor to magenta moved " +
                             "the masked body mean by only " + F3(delta) + ".";
            }
            else result = "FAIL - a probe frame was not rendered.";

            if (frameA != null) UnityEngine.Object.Destroy(frameA);
            if (frameB != null) UnityEngine.Object.Destroy(frameB);
            if (frameC != null) UnityEngine.Object.Destroy(frameC);
            if (frameD != null) UnityEngine.Object.Destroy(frameD);
        }
        catch (Exception e)
        {
            result = "FAIL - the probe threw: " + e.Message + "\n" + e.StackTrace;
        }
        finally
        {
            RenderTexture.active = previous;
            if (gateCam != null) gateCam.targetTexture = null;
            for (int i = 0; i < bodyRenderers.Count; i++)
                if (bodyRenderers[i] != null && i < originals.Count) bodyRenderers[i].sharedMaterial = originals[i];
            for (int i = 0; i < instanced.Count; i++) if (instanced[i] != null) UnityEngine.Object.Destroy(instanced[i]);
            if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
            if (gateCam != null) gateCam.enabled = wasEnabled;
        }
    }

    private static List<Material> Instance(List<Renderer> renderers, List<Material> instanced)
    {
        var list = new List<Material>();
        foreach (Renderer r in renderers)
        {
            Material m = r.material;
            if (m == null) continue;
            instanced.Add(m);
            list.Add(m);
        }
        return list;
    }

    private static NightSilhouetteSampler.Mask BuildMask()
    {
        string failure = null;
        NightSilhouetteSampler.Mask mask = NightSilhouetteSampler.Build(stand, gateCam, Width, Height, BodyPath,
            AccentPath, Margin + Band + 1, out failure);
        if (mask == null) log.AppendLine("mask failure  : " + failure);
        return mask;
    }

    private static void Report(string label, Texture2D frame, NightSilhouetteSampler.Mask mask)
    {
        if (frame == null) { log.AppendLine(label + ": no frame"); return; }
        NightSilhouetteSampler.Measurement m = NightSilhouetteSampler.Measure(frame, mask, Margin, Band);
        if (!m.ok) { log.AppendLine(label + ": " + m.failure); return; }
        log.AppendLine(label + ": body " + F3(m.bodyMean) + " max " + F3(m.bodyMax) + " min " + F3(m.bodyMin) +
                       " from " + m.bodyPixels + " px; accent " + F3(m.accentMean) + " max " + F3(m.accentMax) +
                       "; background " + F3(m.backgroundMean) + " from " + m.backgroundPixels + " px; body - background " +
                       F3(m.difference));
    }

    private static double MeanLuma(Texture2D frame, NightSilhouetteSampler.Mask mask)
    {
        NightSilhouetteSampler.Measurement m = NightSilhouetteSampler.Measure(frame, mask, Margin, Band);
        return m.ok ? m.bodyMean : 0.0;
    }

    private static Texture2D RenderFrame(RenderTexture rt, string name)
    {
        RenderTexture previous = RenderTexture.active;
        Texture2D src = null;
        Texture2D dst = null;
        try
        {
            gateCam.Render();
            RenderTexture.active = rt;
            src = new Texture2D(Width, Height, TextureFormat.RGBAHalf, false, true);
            src.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
            src.Apply();

            Color[] linear = src.GetPixels();
            var pixels = new Color32[linear.Length];
            for (int p = 0; p < linear.Length; p++)
            {
                Color c = linear[p];
                pixels[p] = new Color32(Encode(c.r), Encode(c.g), Encode(c.b), 255);
            }

            dst = new Texture2D(Width, Height, TextureFormat.RGB24, false, false);
            dst.SetPixels32(pixels);
            dst.Apply();
            byte[] png = dst.EncodeToPNG();
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), png);
            return dst;
        }
        finally
        {
            RenderTexture.active = previous;
            if (src != null) UnityEngine.Object.DestroyImmediate(src);
        }
    }

    private static double ToSrgb(double linear)
    {
        return linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1.0 / 2.4) - 0.055;
    }

    private static byte Encode(double linear)
    {
        if (linear <= 0.0) return 0;
        if (linear >= 1.0) return 255;
        double v = ToSrgb(linear) * 255.0;
        return (byte)(v < 0 ? 0 : v > 255 ? 255 : Math.Round(v));
    }

    private static void Finish(string reason)
    {
        running = false;
        EditorApplication.update -= Tick;

        for (int i = 0; i < hudCanvases.Count; i++)
            if (hudCanvases[i] != null) hudCanvases[i].enabled = hudWasEnabled[i];
        foreach (GameObject go in parked) if (go != null) go.SetActive(true);
        parked.Clear();

        if (stand != null) UnityEngine.Object.Destroy(stand);
        if (gateCam != null) UnityEngine.Object.Destroy(gateCam.gameObject);
        if (cycle != null) cycle.SetClockSuspended(false);

        var sb = new StringBuilder();
        sb.AppendLine("Phase 7 - Level01 Bark emission probe");
        sb.AppendLine("reason   : " + reason);
        sb.AppendLine("result   : " + result);
        sb.AppendLine("output   : " + outDir);
        sb.AppendLine();
        sb.Append(log);
        try { File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[BarkProbe] status write failed: " + e.Message); }

        Debug.Log("[BarkProbe] " + result + " (" + reason + ")");
    }

    private static string V(Vector3 v) { return "(" + F2(v.x) + ", " + F2(v.y) + ", " + F2(v.z) + ")"; }
    private static string C4(Color c) { return "(" + F3(c.r) + ", " + F3(c.g) + ", " + F3(c.b) + ")"; }
    private static string F2(double v) { return v.ToString("F2", CultureInfo.InvariantCulture); }
    private static string F1(double v) { return v.ToString("F1", CultureInfo.InvariantCulture); }
    private static string F3(double v) { return v.ToString("F3", CultureInfo.InvariantCulture); }
}
