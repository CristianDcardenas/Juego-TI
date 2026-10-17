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

// Phase 7 — Level01 night readability gate for the redesigned enemy.
//
// This is the same measurement Phase4ValidationTools.NightSilhouette makes on Level02, applied to the
// Level01 creature: a screen-space silhouette mask rasterised from the enemy's own triangles, a body
// mean taken only on pixels the Bark mesh covers, and a background band that starts Margin px outside
// the silhouette and runs for Band px further out. Margin 8 / Band 20 / 1920x1080 / >= 0.020 are the
// fixed constants of that gate and are not tuned here.
//
// The only differences from the Phase 4 harness are mechanical:
//   * frames come from camera.targetTexture + ReadPixels instead of ScreenCapture.CaptureScreenshot,
//     because ScreenCapture returned uniform cyan frames twice in five in this project;
//   * the frame is rendered at exactly 1920x1080 through a dedicated camera that mirrors the player
//     camera's URP presentation, because Camera.main carries the weapon viewmodel as a child and the
//     viewmodel would otherwise sit inside the body mask.
// The mask is built while the RenderTexture is still assigned to the camera, so WorldToScreenPoint
// and the captured pixels share one pixel space - the mask can never describe a different framing
// from the frame it is measured against.
public static class NightGateLevel01
{
    private const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string BodyPath = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Bark.mat";
    private const string AccentPath = "Assets/Game/Materials/EnemyLevel01/EnemyLeaf01_Corruption.mat";
    private const string OutFolder = "Phase7Level01NightGate";
    private const string StatusFile = ".Aura/Automation/Phase7Level01NightGate.txt";

    private const double NightMinutes = 1260d;      // the authored DayNightSettings Night key, 21:00
    private const int Width = 1920;
    private const int Height = 1080;
    private const int Margin = 8;                   // unchanged from the Phase 4 gate
    private const int Band = 20;                    // unchanged from the Phase 4 gate
    private const double Required = 0.020;          // unchanged from the Phase 4 gate

    private const float EyeDistance = 6.0f;         // typical FPS engagement range
    private const float EyeHeight = 1.50f;
    private const float AimHeight = 1.02f;

    private static string outDir;
    private static readonly StringBuilder log = new StringBuilder();
    private static bool running;
    private static int step;
    private static int nextFrame;

    private static Camera cam;
    private static Camera gateCam;
    private static GameObject stand;
    private static DayNightCycle cycle;
    private static GameSession session;
    private static WaveManager waves;

    private static readonly List<GameObject> parked = new List<GameObject>();
    private static readonly List<Canvas> hudCanvases = new List<Canvas>();
    private static readonly List<bool> hudWasEnabled = new List<bool>();

    private static string result = "not measured";

    // ------------------------------------------------------------------ entry
    public static string Execute()
    {
        if (!Application.isPlaying) return "ERROR: Play Mode is required for the night gate.";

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
        if (AssetDatabase.LoadAssetAtPath<Material>(BodyPath) == null) return "ERROR: body material missing at " + BodyPath;
        if (AssetDatabase.LoadAssetAtPath<Material>(AccentPath) == null) return "ERROR: accent material missing at " + AccentPath;

        // One frozen stand-in for the sample. Controller, agent and health are off so the pose cannot
        // move between the mask, the frame and the emission control.
        stand = UnityEngine.Object.Instantiate(prefab);
        stand.name = "NightGateEnemy";
        var standAgent = stand.GetComponent<NavMeshAgent>();
        if (standAgent != null) standAgent.enabled = false;
        var standController = stand.GetComponent<EnemyController>();
        if (standController != null) standController.enabled = false;
        var standHealth = stand.GetComponent<EnemyHealth>();
        if (standHealth != null) standHealth.enabled = false;

        // Dedicated gate camera. URP presentation is mirrored from the gameplay camera, so the frame is
        // what the player would see; only the viewmodel is absent.
        var go = new GameObject("NightGateCamera");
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

        log.AppendLine("scene        : " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        log.AppendLine("enemy        : " + PrefabPath + "  (stand-in, controller/agent/health disabled)");
        log.AppendLine("body material: " + BodyPath);
        log.AppendLine("accent mat   : " + AccentPath + "  (eyes and moss fall into Other, excluded from both means)");
        log.AppendLine("gate camera  : " + Width + "x" + Height + " fov " + F1(gateCam.fieldOfView) +
                       " post-processing " + (dstData.renderPostProcessing ? "on" : "off") +
                       " antialiasing " + dstData.antialiasing);
        log.AppendLine("gate         : body mean - background mean >= " + F3(Required) +
                       "  (margin " + Margin + " px, band " + Band + " px, silhouette mask from the enemy's own triangles)");
        log.AppendLine("clock now    : " + GameSession.FormatClock(session.CurrentTime) +
                       "  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                       "  state " + cycle.VisualStateName);
        log.AppendLine("wave mgr     : " + (waves == null ? "<none>" : waves.TotalWaveCount + " waves, parked " + parked.Count));
        log.AppendLine();

        running = true;
        step = 0;
        nextFrame = Time.frameCount + 10;
        EditorApplication.update += Tick;
        return "ARMED Level01 night gate\n" + log;
    }

    // ------------------------------------------------------------------ driver
    private static void Tick()
    {
        if (!Application.isPlaying) { Finish("play mode ended early"); return; }
        if (Time.frameCount < nextFrame) return;

        switch (step)
        {
            case 0:
                SetNight();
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
                Measure();
                nextFrame = Time.frameCount + 4;
                step++;
                break;
            default:
                Finish("complete");
                break;
        }
    }

    private static void SetNight()
    {
        // Suspend first so the clock cannot drift off the key between the mask and the frames.
        cycle.SetClockSuspended(true);
        session.AdvanceToNextOccurrenceOfTimeOfDay(NightMinutes);
        cycle.RefreshPresentation();

        Light sun = RenderSettings.sun;
        log.AppendLine("time-of-day   : requested local " + F1(NightMinutes) + "  ->  " +
                       GameSession.FormatClock(session.CurrentTime) +
                       "  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                       "  state " + cycle.VisualStateName);
        log.AppendLine("lighting      : sun " + (sun == null ? "<none>" : sun.intensity.ToString("F3", CultureInfo.InvariantCulture) +
                       " rgb " + F3(sun.color.r) + "/" + F3(sun.color.g) + "/" + F3(sun.color.b)) +
                       "  ambientSky " + F3(RenderSettings.ambientSkyColor.r) + "/" + F3(RenderSettings.ambientSkyColor.g) +
                       "/" + F3(RenderSettings.ambientSkyColor.b) +
                       "  ambientMode " + RenderSettings.ambientMode +
                       "  fog " + RenderSettings.fog + " density " + F3(RenderSettings.fogDensity));
        log.AppendLine();
    }

    // Same ground resolution as the in-level plates: NavMesh first so the feet are on the arena floor,
    // a downward ray as the fallback.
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

        // The camera sits on the player side, so the creature's +Z forward must point back at the lens.
        stand.transform.rotation = Quaternion.LookRotation(-fromPlayer, Vector3.up);

        gateCam.transform.position = standPos - fromPlayer * EyeDistance + Vector3.up * EyeHeight;
        gateCam.transform.LookAt(standPos + Vector3.up * AimHeight, Vector3.up);

        log.AppendLine("framing       : creature at " + V(standPos) + "  gate camera at " + V(gateCam.transform.position) +
                       "  distance " + F1(EyeDistance) + " m  eye height " + F1(EyeHeight) + " m");
    }

    private static void HideHud()
    {
        // The crosshair and the clock sit over the middle of the view, which is where the enemy is.
        hudCanvases.Clear();
        hudWasEnabled.Clear();
        foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas == null) continue;
            hudCanvases.Add(canvas);
            hudWasEnabled.Add(canvas.enabled);
            canvas.enabled = false;
        }
        log.AppendLine("hud           : " + hudCanvases.Count + " canvas(es) suppressed for the sample");
        log.AppendLine();
    }

    // ------------------------------------------------------------------ measure
    private static void Measure()
    {
        RenderTexture previous = RenderTexture.active;
        RenderTexture rt = null;
        Texture2D frame = null, control = null;
        var bodyRenderers = new List<Renderer>();
        var originals = new List<Material>();
        var instanced = new List<Material>();
        bool wasEnabled = gateCam.enabled;

        try
        {
            gateCam.enabled = true;
            rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                antiAliasing = 4,
                name = "NightGateRT"
            };
            rt.Create();
            gateCam.targetTexture = rt;

            frame = RenderFrame(rt, "NightGate_Level01_21-00");

            foreach (Renderer renderer in stand.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (NightSilhouetteSampler.Classify(renderer, BodyPath, AccentPath) != NightSilhouetteSampler.Body) continue;
                bodyRenderers.Add(renderer);
                originals.Add(renderer.sharedMaterial);
            }

            foreach (Renderer renderer in bodyRenderers)
            {
                Material instance = renderer.material;
                if (instance == null) continue;
                instance.DisableKeyword("_EMISSION");
                instanced.Add(instance);
            }

            if (instanced.Count == 0)
            {
                result = "FAIL - none of the enemy's body renderers could be instanced for the emission control.";
                return;
            }

            control = RenderFrame(rt, "NightGate_Level01_21-00_EmissionOff");

            // Restore the shared assets before the mask is built: Classify() reads sharedMaterial, so the
            // mask has to see the materials the prefab actually ships with.
            for (int i = 0; i < bodyRenderers.Count; i++)
                if (bodyRenderers[i] != null) bodyRenderers[i].sharedMaterial = originals[i];

            // The RenderTexture is still assigned, so WorldToScreenPoint and the captured pixels share one
            // pixel space and the mask describes exactly the frame that was measured.
            string failure = null;
            NightSilhouetteSampler.Mask mask = NightSilhouetteSampler.Build(stand, gateCam, Width, Height, BodyPath,
                AccentPath, Margin + Band + 1, out failure);
            if (mask == null)
            {
                result = "FAIL - the silhouette mask could not be built: " + failure;
                return;
            }

            NightSilhouetteSampler.Measurement masked = NightSilhouetteSampler.Measure(frame, mask, Margin, Band);
            NightSilhouetteSampler.Measurement unlit = NightSilhouetteSampler.Measure(control, mask, Margin, Band);
            if (!masked.ok) { result = "FAIL - " + masked.failure; return; }
            if (!unlit.ok) { result = "FAIL - " + unlit.failure; return; }
            if (masked.frameMax <= 0f && masked.backgroundMax <= 0f) { result = "FAIL - the gate captured a blank frame."; return; }

            log.AppendLine("body renderers: " + bodyRenderers.Count + "  (Bark covers Body/Legs/Arms/Hands/Branches)");
            log.AppendLine("mask          : " + mask.bodyPixels + " body px, " + mask.accentPixels + " accent px, " +
                           mask.otherPixels + " other enemy px, rows " + mask.minY + ".." + mask.maxY +
                           ", columns " + mask.minX + ".." + mask.maxX + " of " + Width + "x" + Height);
            log.AppendLine();
            log.AppendLine("sample        : " + NightSilhouetteSampler.Describe(masked));
            log.AppendLine("emission off  : " + NightSilhouetteSampler.Describe(unlit));
            log.AppendLine();

            double bodyDrop = masked.bodyMean - unlit.bodyMean;
            double backgroundDrop = masked.backgroundMean - unlit.backgroundMean;
            log.AppendLine("emission control: body mean " + F3(unlit.bodyMean) + " (down " + F3(bodyDrop) + "), " +
                           "accent mean " + F3(unlit.accentMean) + ", background mean " + F3(unlit.backgroundMean) +
                           " (down " + F3(backgroundDrop) + ")");
            log.AppendLine();

            double difference = masked.difference;
            string headline = "body mean " + F3(masked.bodyMean) + " - background mean " + F3(masked.backgroundMean) +
                              " = " + F3(difference) + "   (required >= " + F3(Required) + ")";
            log.AppendLine("verdict       : " + headline);

            if (!(bodyDrop > 0.0))
            {
                result = "FAIL - the sample does not respond to the enemy's own emission, so the mask is not " +
                         "measuring the enemy body. " + headline + ".";
            }
            else if (!(difference >= Required))
            {
                result = "FAIL - the enemy body does not read lighter than the ground and background it is seen " +
                         "against at 21:00 in Level01. " + headline + ".";
            }
            else
            {
                result = "PASS - " + headline + ".";
            }
        }
        catch (Exception e)
        {
            result = "FAIL - the gate threw: " + e.Message;
        }
        finally
        {
            RenderTexture.active = previous;
            if (gateCam != null) gateCam.targetTexture = null;
            for (int i = 0; i < bodyRenderers.Count; i++)
                if (bodyRenderers[i] != null && i < originals.Count) bodyRenderers[i].sharedMaterial = originals[i];
            for (int i = 0; i < instanced.Count; i++) if (instanced[i] != null) UnityEngine.Object.Destroy(instanced[i]);
            if (frame != null) UnityEngine.Object.Destroy(frame);
            if (control != null) UnityEngine.Object.Destroy(control);
            if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
            if (gateCam != null) gateCam.enabled = wasEnabled;
        }
    }

    // One render of the gate camera into the shared RenderTexture, decoded to the sRGB bytes a real
    // screenshot would carry. The project renders in linear colour space, so the RenderTexture holds
    // linear radiance and the encode is explicit rather than implied by an 8-bit surface.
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

            double sum = 0.0, sumSq = 0.0;
            for (int p = 0; p < pixels.Length; p++)
            {
                Color32 c = pixels[p];
                double l = (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                sum += l;
                sumSq += l * l;
            }
            double mean = sum / pixels.Length;
            double stdev = Math.Sqrt(Math.Max(0.0, sumSq / pixels.Length - mean * mean));
            log.AppendLine("frame         : " + name + ".png  " + png.Length + " B  meanLuma " +
                           mean.ToString("F4", CultureInfo.InvariantCulture) + "  contrast " +
                           stdev.ToString("F4", CultureInfo.InvariantCulture) +
                           (stdev < 0.02 ? "  <<< SUSPECT near-uniform frame" : ""));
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

    // ------------------------------------------------------------------ finish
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
        sb.AppendLine("Phase 7 - Level01 enemy night readability gate");
        sb.AppendLine("reason   : " + reason);
        sb.AppendLine("result   : " + result);
        sb.AppendLine("output   : " + outDir);
        sb.AppendLine();
        sb.Append(log);
        try { File.WriteAllText(Path.Combine(Directory.GetCurrentDirectory(), StatusFile), sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[NightGate] status write failed: " + e.Message); }

        Debug.Log("[NightGate] " + result + " (" + reason + ")");
    }

    private static string V(Vector3 v) { return "(" + F2(v.x) + ", " + F2(v.y) + ", " + F2(v.z) + ")"; }
    private static string F2(double v) { return v.ToString("F2", CultureInfo.InvariantCulture); }
    private static string F1(double v) { return v.ToString("F1", CultureInfo.InvariantCulture); }
    private static string F3(double v) { return v.ToString("F3", CultureInfo.InvariantCulture); }
}
