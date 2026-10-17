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

// Phase 7 — Level01 enemy in-level plates F06..F10.
//
// Unlike F01..F05 (neutral studio turnaround) these run inside Level01 with the level's own lighting,
// post-processing and geometry, because what they document is how the redesigned enemy reads at
// Day / Sunset / Night / Dawn and in a real wave.
//
// Framing is done with a dedicated plate camera rather than the player camera: the player camera
// carries the weapon viewmodel as a child, which otherwise covers a third of every plate.
public static class EnemyVisPlates
{
    private const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string OutFolder = "Phase7Level01EnemyShots";

    private const int PlateW = 1600;
    private const int PlateH = 900;

    // Local minutes of day, matching the authored DayNightSettings keys.
    private const double DawnMinutes = 360d;
    private const double DayMinutes = 540d;
    private const double SunsetMinutes = 1050d;
    private const double NightMinutes = 1260d;

    private const float PlateDistance = 3.4f;
    private const float PlateEyeHeight = 1.50f;

    private static string outDir;
    private static readonly StringBuilder log = new StringBuilder();
    private static bool running;
    private static int step;
    private static int nextFrame;
    private static int freezeWaitStart;

    private static Camera cam;
    private static Camera plateCam;
    private static GameObject stand;
    private static DayNightCycle cycle;
    private static GameSession session;
    private static WaveManager waves;
    private static readonly List<GameObject> parkedEnemies = new List<GameObject>();
    private static readonly List<EnemyController> frozen = new List<EnemyController>();

    public static string Execute()
    {
        if (!Application.isPlaying) return "ERROR: Play Mode is required.";
        if (running) return "ERROR: plates already running.";

        outDir = Path.Combine(Directory.GetCurrentDirectory(), ".Aura", "Automation", OutFolder);
        Directory.CreateDirectory(outDir);

        cam = Camera.main;
        if (cam == null)
        {
            foreach (Camera c in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
                if (c.enabled && c.gameObject.activeInHierarchy) { cam = c; break; }
        }
        if (cam == null) return "ERROR: no enabled scene camera found.";

        cycle = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>();
        session = GameSession.Instance;
        waves = UnityEngine.Object.FindFirstObjectByType<WaveManager>();
        if (cycle == null) return "ERROR: no DayNightCycle in the scene.";
        if (session == null) return "ERROR: no GameSession instance.";
        if (waves == null) return "ERROR: no WaveManager in the scene.";

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) return "ERROR: prefab missing at " + PrefabPath;

        // One frozen stand-in enemy for the four time-of-day plates.
        stand = UnityEngine.Object.Instantiate(prefab);
        stand.name = "PlateEnemy";
        var standAgent = stand.GetComponent<NavMeshAgent>();
        if (standAgent != null) standAgent.enabled = false;
        var standController = stand.GetComponent<EnemyController>();
        if (standController != null) standController.enabled = false;
        var standHealth = stand.GetComponent<EnemyHealth>();
        if (standHealth != null) standHealth.enabled = false;

        // Dedicated plate camera, matching the player camera's URP presentation.
        var go = new GameObject("PlateCamera");
        plateCam = go.AddComponent<Camera>();
        plateCam.fieldOfView = 42f;
        plateCam.nearClipPlane = 0.05f;
        plateCam.farClipPlane = 250f;
        plateCam.clearFlags = cam.clearFlags;
        plateCam.backgroundColor = cam.backgroundColor;
        plateCam.depth = cam.depth + 5;
        var srcData = cam.GetUniversalAdditionalCameraData();
        var dstData = plateCam.GetUniversalAdditionalCameraData();
        dstData.renderPostProcessing = srcData.renderPostProcessing;
        dstData.antialiasing = srcData.antialiasing;
        plateCam.enabled = false;

        // Park the live wave so the time-of-day plates show one creature, not a crowd.
        ParkLiveEnemies();

        log.AppendLine("scene      : " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        log.AppendLine("plate cam  : fov 42, " + PlateW + "x" + PlateH + ", post-processing " + (dstData.renderPostProcessing ? "on" : "off"));
        log.AppendLine("clock now  : " + GameSession.FormatClock(session.CurrentTime) +
                       "  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                       "  state " + cycle.VisualStateName);
        log.AppendLine("wave mgr   : prefab " + (waves.EnemyPrefab != null ? waves.EnemyPrefab.name : "<null>") +
                       ", waves " + waves.TotalWaveCount + ", max alive " + waves.MaxSimultaneousAlive +
                       ", parked " + parkedEnemies.Count);
        log.AppendLine();

        running = true;
        step = 0;
        nextFrame = Time.frameCount + 10;
        EditorApplication.update += Tick;
        return "ARMED plates\n" + log;
    }

    private static void ParkLiveEnemies()
    {
        foreach (EnemyHealth h in waves.AliveEnemies)
        {
            if (h == null || h.IsDead) continue;
            if (h.gameObject.activeSelf) { h.gameObject.SetActive(false); parkedEnemies.Add(h.gameObject); }
        }
    }

    // ---------------------------------------------------------------- driver
    private static void Tick()
    {
        if (!Application.isPlaying) { Finish("play mode ended early"); return; }
        if (Time.frameCount < nextFrame) return;

        switch (step)
        {
            // The clock is monotonic, so the four keys must be visited in increasing local order and
            // are then named F06/F07/F08/F09 by time of day.
            case 0: SetTimeOfDay(DawnMinutes, "F09_Level01_Dawn"); nextFrame = Time.frameCount + 40; step++; break;
            case 1: Capture("F09_Level01_Dawn"); nextFrame = Time.frameCount + 8; step++; break;

            case 2: SetTimeOfDay(DayMinutes, "F06_Level01_Day"); nextFrame = Time.frameCount + 40; step++; break;
            case 3: Capture("F06_Level01_Day"); nextFrame = Time.frameCount + 8; step++; break;

            case 4: SetTimeOfDay(SunsetMinutes, "F07_Level01_Sunset"); nextFrame = Time.frameCount + 40; step++; break;
            case 5: Capture("F07_Level01_Sunset"); nextFrame = Time.frameCount + 8; step++; break;

            case 6: SetTimeOfDay(NightMinutes, "F08_Level01_Night"); nextFrame = Time.frameCount + 40; step++; break;
            case 7: Capture("F08_Level01_Night"); nextFrame = Time.frameCount + 8; step++; break;

            // Combat group: the real WaveManager wave, parked for the plates above, is brought back and
            // frozen so the shot is a readable group rather than three backs walking into the player.
            case 8:
                if (freezeWaitStart == 0) freezeWaitStart = Time.frameCount;
                if (freezeWaitStart > 0 && Time.frameCount - freezeWaitStart > 300 && frozen.Count == 0)
                {
                    if (!FrameCombatGroup()) { log.AppendLine("F10  no living wave enemies to frame"); step = 10; return; }
                    nextFrame = Time.frameCount + 20;
                    step++;
                    return;
                }
                RestoreParkedEnemies();
                if (waves.EnemiesAlive < 3)
                {
                    nextFrame = Time.frameCount + 20;
                    return;
                }
                if (!FrameCombatGroup()) { log.AppendLine("F10  no living wave enemies to frame"); step = 10; return; }
                nextFrame = Time.frameCount + 20;
                step++;
                break;
            case 9: Capture("F10_Level01_CombatGroup"); nextFrame = Time.frameCount + 8; step++; break;
            case 10: Finish("complete"); break;
            default: Finish("complete"); break;
        }
    }

    private static void RestoreParkedEnemies()
    {
        foreach (GameObject go in parkedEnemies) if (go != null) go.SetActive(true);
        parkedEnemies.Clear();
    }

    private static void SetTimeOfDay(double localMinutes, string label)
    {
        // Suspend first so the clock does not drift off the key while the plate is composed.
        cycle.SetClockSuspended(true);
        session.AdvanceToNextOccurrenceOfTimeOfDay(localMinutes);
        cycle.RefreshPresentation();

        PlaceStandAndCamera();

        log.AppendLine(label +
                       "  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                       "  state " + cycle.VisualStateName +
                       "  clock " + GameSession.FormatClock(session.CurrentTime));
    }

    // Ground point in front of the player, resolved on the NavMesh first so the creature's feet are
    // on the floor of the arena rather than wherever a single downward ray happened to land.
    private static Vector3 GroundPoint()
    {
        Transform c = cam.transform;
        Vector3 forward = c.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        for (int i = 0; i < 3; i++)
        {
            float d = 5.5f - i * 1.5f;
            Vector3 candidate = c.position + forward * d;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 2.5f, NavMesh.AllAreas))
                return navHit.position;
        }

        Vector3 fallback = c.position + forward * 4.5f;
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

        // The plate camera sits on the player side (standPos - fromPlayer * PlateDistance), so the
        // creature's +Z forward has to point back along -fromPlayer to face the lens.
        stand.transform.rotation = Quaternion.LookRotation(-fromPlayer, Vector3.up);

        plateCam.transform.position = standPos - fromPlayer * PlateDistance + Vector3.up * PlateEyeHeight;
        plateCam.transform.LookAt(standPos + Vector3.up * 1.02f, Vector3.up);
    }

    private static bool FrameCombatGroup()
    {
        stand.SetActive(false);

        var positions = new List<Vector3>();
        foreach (EnemyHealth h in waves.AliveEnemies)
        {
            if (h == null || h.IsDead) continue;
            var agent = h.GetComponent<NavMeshAgent>();
            var controller = h.GetComponent<EnemyController>();
            if (controller != null) { controller.enabled = false; frozen.Add(controller); }
            if (agent != null) agent.enabled = false;
            positions.Add(h.transform.position);
        }

        if (positions.Count == 0) return false;

        Vector3 centroid = Vector3.zero;
        foreach (Vector3 p in positions) centroid += p;
        centroid /= positions.Count;

        Vector3 away = cam.transform.position - centroid;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f) away = Vector3.forward;
        away.Normalize();

        plateCam.transform.position = centroid + away * 7.0f + Vector3.up * 1.75f;
        plateCam.transform.LookAt(centroid + Vector3.up * 1.05f, Vector3.up);

        log.AppendLine("F10  wave " + waves.CurrentWaveNumber + "/" + waves.TotalWaveCount +
                       "  alive " + positions.Count +
                       "  peak " + waves.PeakSimultaneousAlive +
                       "  centroid " + F(centroid));
        return true;
    }

    // ---------------------------------------------------------------- capture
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

    private static void Capture(string name)
    {
        RenderTexture rt = null;
        Texture2D src = null, dst = null;
        RenderTexture previous = RenderTexture.active;
        bool wasEnabled = plateCam.enabled;
        try
        {
            plateCam.enabled = true;
            rt = new RenderTexture(PlateW, PlateH, 24, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
            {
                antiAliasing = 4,
                name = "PlateRT"
            };
            rt.Create();

            plateCam.targetTexture = rt;
            plateCam.Render();
            RenderTexture.active = rt;

            src = new Texture2D(PlateW, PlateH, TextureFormat.RGBAHalf, false, true);
            src.ReadPixels(new Rect(0, 0, PlateW, PlateH), 0, 0, false);
            src.Apply();

            Color[] linear = src.GetPixels();
            var outPx = new Color32[linear.Length];
            for (int p = 0; p < linear.Length; p++)
            {
                Color c = linear[p];
                outPx[p] = new Color32(Encode(c.r), Encode(c.g), Encode(c.b), 255);
            }

            // Frame statistics. A plate that captured nothing (uniform frame) shows near-zero spread
            // and is reported as such rather than silently written.
            double lumaSum = 0, lumaSq = 0;
            for (int p = 0; p < outPx.Length; p++)
            {
                Color32 c = outPx[p];
                double l = (0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b) / 255.0;
                lumaSum += l;
                lumaSq += l * l;
            }
            double mean = lumaSum / outPx.Length;
            double stdev = Math.Sqrt(Math.Max(0.0, lumaSq / outPx.Length - mean * mean));

            dst = new Texture2D(PlateW, PlateH, TextureFormat.RGB24, false, false);
            dst.SetPixels32(outPx);
            dst.Apply();
            byte[] png = dst.EncodeToPNG();
            string file = name + ".png";
            File.WriteAllBytes(Path.Combine(outDir, file), png);

            string verdict = stdev < 0.02 ? "  <<< SUSPECT: near-uniform frame" : "";
            log.AppendLine("  -> " + file + "  meanLuma " + mean.ToString("F4", CultureInfo.InvariantCulture) +
                           "  contrast " + stdev.ToString("F4", CultureInfo.InvariantCulture) +
                           "  " + png.Length + " B" + verdict);
        }
        catch (Exception e)
        {
            log.AppendLine("  CAPTURE FAILED " + name + ": " + e.Message);
        }
        finally
        {
            RenderTexture.active = previous;
            if (plateCam != null) plateCam.targetTexture = null;
            if (src != null) UnityEngine.Object.DestroyImmediate(src);
            if (dst != null) UnityEngine.Object.DestroyImmediate(dst);
            if (rt != null) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
            if (plateCam != null) plateCam.enabled = wasEnabled;
        }
    }

    // ---------------------------------------------------------------- finish
    private static void Finish(string reason)
    {
        running = false;
        EditorApplication.update -= Tick;

        foreach (EnemyController c in frozen) if (c != null) c.enabled = true;
        frozen.Clear();
        RestoreParkedEnemies();

        if (stand != null) UnityEngine.Object.Destroy(stand);
        if (plateCam != null) UnityEngine.Object.Destroy(plateCam.gameObject);
        if (cam != null) cam.enabled = true;
        if (cycle != null) cycle.SetClockSuspended(false);

        var sb = new StringBuilder();
        sb.AppendLine("Level01 enemy in-level plates");
        sb.AppendLine("reason   : " + reason);
        sb.AppendLine("output   : " + outDir);
        sb.AppendLine();
        sb.Append(log);
        try { File.WriteAllText(Path.Combine(outDir, "InLevelStatus.txt"), sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[Plates] status write failed: " + e.Message); }
        Debug.Log("[Plates] finished (" + reason + ")");
    }

    private static string F(Vector3 v) { return "(" + F1(v.x) + ", " + F1(v.y) + ", " + F1(v.z) + ")"; }
    private static string F1(double v) { return v.ToString("F1", CultureInfo.InvariantCulture); }
}
