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

// Phase 7 — Level01 enemy in-level plates F06..F09 (Visual04 refinement).
// Day / Sunset / Night at gameplay distance, then a combat-group shot, all inside Level01 with the
// level's own lighting, post-processing and geometry.
//
// F09 is three frozen instances of the shipped prefab posed as a group: the capture harness parks and
// freezes the live wave (it has to, or the creatures walk out of frame between frames), so a posed
// group is the deterministic version of the same shot. The live wave count is logged alongside it.
public static class EnemyVisPlates3
{
    private const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy_Level01.prefab";
    private const string OutFolder = "Phase7Level01EnemyShots3";

    private const int PlateW = 1600;
    private const int PlateH = 900;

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

    private static Camera cam;
    private static Camera plateCam;
    private static GameObject stand;
    private static GameObject prefab;
    private static DayNightCycle cycle;
    private static GameSession session;
    private static WaveManager waves;
    private static readonly List<GameObject> parkedEnemies = new List<GameObject>();
    private static readonly List<GameObject> groupClones = new List<GameObject>();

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

        prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) return "ERROR: prefab missing at " + PrefabPath;

        stand = SpawnFrozen("PlateEnemy3", Vector3.zero);

        var go = new GameObject("PlateCamera3");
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

        if (waves != null) ParkLiveEnemies();

        log.AppendLine("scene      : " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        log.AppendLine("plate cam  : fov 42, " + PlateW + "x" + PlateH + ", post-processing " + (dstData.renderPostProcessing ? "on" : "off"));
        log.AppendLine("clock now  : " + GameSession.FormatClock(session.CurrentTime) +
                       "  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                       "  state " + cycle.VisualStateName);
        log.AppendLine("wave mgr   : " + (waves != null ? "waves " + waves.TotalWaveCount + ", alive " + waves.EnemiesAlive +
                       ", parked " + parkedEnemies.Count : "MISSING"));
        log.AppendLine();

        running = true;
        step = 0;
        nextFrame = Time.frameCount + 10;
        EditorApplication.update += Tick;
        return "ARMED plates3\n" + log;
    }

    private static GameObject SpawnFrozen(string name, Vector3 pos)
    {
        GameObject go = UnityEngine.Object.Instantiate(prefab);
        go.name = name;
        var agent = go.GetComponent<NavMeshAgent>();
        if (agent != null) agent.enabled = false;
        var ctl = go.GetComponent<EnemyController>();
        if (ctl != null) ctl.enabled = false;
        var hp = go.GetComponent<EnemyHealth>();
        if (hp != null) hp.enabled = false;
        go.transform.position = pos;
        return go;
    }

    private static void ParkLiveEnemies()
    {
        if (waves == null) return;
        foreach (EnemyHealth h in waves.AliveEnemies)
        {
            if (h == null || h.IsDead) continue;
            if (h.gameObject.activeSelf) { h.gameObject.SetActive(false); parkedEnemies.Add(h.gameObject); }
        }
    }

    private static void Tick()
    {
        if (!Application.isPlaying) { Finish("play mode ended early"); return; }
        if (Time.frameCount < nextFrame) return;

        switch (step)
        {
            case 0: SetTimeOfDay(DayMinutes, "F06_Day_FPS"); nextFrame = Time.frameCount + 40; step++; break;
            case 1: Capture("F06_Day_FPS"); nextFrame = Time.frameCount + 8; step++; break;

            case 2: SetTimeOfDay(SunsetMinutes, "F07_Sunset_FPS"); nextFrame = Time.frameCount + 40; step++; break;
            case 3: Capture("F07_Sunset_FPS"); nextFrame = Time.frameCount + 8; step++; break;

            case 4: SetTimeOfDay(NightMinutes, "F08_Night_FPS"); nextFrame = Time.frameCount + 40; step++; break;
            case 5: Capture("F08_Night_FPS"); nextFrame = Time.frameCount + 8; step++; break;

            case 6: BuildGroup(); nextFrame = Time.frameCount + 12; step++; break;
            case 7: Capture("F09_CombatGroup"); nextFrame = Time.frameCount + 8; step++; break;

            case 8: Finish("complete"); break;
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
        cycle.SetClockSuspended(true);
        session.AdvanceToNextOccurrenceOfTimeOfDay(localMinutes);
        cycle.RefreshPresentation();

        PlaceStandAndCamera();

        log.AppendLine(label +
                       "  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                       "  state " + cycle.VisualStateName +
                       "  clock " + GameSession.FormatClock(session.CurrentTime));
    }

    private static Vector3 GroundPoint(float reach)
    {
        Transform c = cam.transform;
        Vector3 forward = c.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
        forward.Normalize();

        for (int i = 0; i < 3; i++)
        {
            float d = reach - i * 1.5f;
            Vector3 candidate = c.position + forward * d;
            if (NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 2.5f, NavMesh.AllAreas))
                return navHit.position;
        }

        Vector3 fallback = c.position + forward * (reach - 1.0f);
        if (Physics.Raycast(fallback + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 20f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;
        return new Vector3(fallback.x, c.position.y - 1.6f, fallback.z);
    }

    private static void PlaceStandAndCamera()
    {
        Vector3 standPos = GroundPoint(5.5f);
        stand.SetActive(true);
        stand.transform.position = standPos;

        Vector3 fromPlayer = standPos - cam.transform.position;
        fromPlayer.y = 0f;
        if (fromPlayer.sqrMagnitude < 0.0001f) fromPlayer = cam.transform.forward;
        fromPlayer.Normalize();

        stand.transform.rotation = Quaternion.LookRotation(-fromPlayer, Vector3.up);

        plateCam.transform.position = standPos - fromPlayer * PlateDistance + Vector3.up * PlateEyeHeight;
        plateCam.transform.LookAt(standPos + Vector3.up * 1.02f, Vector3.up);
    }

    // Three frozen instances of the shipped prefab, posed as a small pack: slightly staggered in
    // depth, fanned in yaw, all facing the lens.
    private static void BuildGroup()
    {
        stand.SetActive(false);

        Vector3 basePos = GroundPoint(6.5f);
        Vector3 forward = cam.transform.forward;
        forward.y = 0f;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;

        float[] lateral = { -1.55f, 0.05f, 1.60f };
        float[] depth = { 0.35f, -0.25f, 0.55f };
        float[] yaw = { -20f, 0f, 16f };

        Vector3 centroid = Vector3.zero;
        for (int i = 0; i < 3; i++)
        {
            Vector3 p = basePos + right * lateral[i] + forward * depth[i];
            GameObject clone = SpawnFrozen("PlateGroup" + i, p);
            Vector3 fromPlayer = p - cam.transform.position;
            fromPlayer.y = 0f;
            clone.transform.rotation = Quaternion.LookRotation(-fromPlayer, Vector3.up) * Quaternion.Euler(0f, yaw[i], 0f);
            groupClones.Add(clone);
            centroid += p;
        }
        centroid /= 3f;

        Vector3 away = cam.transform.position - centroid;
        away.y = 0f;
        away.Normalize();

        plateCam.transform.position = centroid + away * 6.8f + Vector3.up * 1.72f;
        plateCam.transform.LookAt(centroid + Vector3.up * 1.05f, Vector3.up);

        log.AppendLine("F09_CombatGroup  local " + F1(GameSession.LocalTimeOfDay(session.CurrentTime)) +
                       "  state " + cycle.VisualStateName +
                       "  posed instances=3  centroid " + F(centroid) +
                       "  live wave alive=" + (waves != null ? waves.EnemiesAlive : 0));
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
                name = "PlateRT3"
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

    private static void Finish(string reason)
    {
        running = false;
        EditorApplication.update -= Tick;

        foreach (GameObject go in groupClones) if (go != null) UnityEngine.Object.Destroy(go);
        groupClones.Clear();
        RestoreParkedEnemies();

        if (stand != null) UnityEngine.Object.Destroy(stand);
        if (plateCam != null) UnityEngine.Object.Destroy(plateCam.gameObject);
        if (cam != null) cam.enabled = true;
        if (cycle != null) cycle.SetClockSuspended(false);

        var sb = new StringBuilder();
        sb.AppendLine("Level01 enemy in-level plates (Visual04 refinement)");
        sb.AppendLine("reason   : " + reason);
        sb.AppendLine("output   : " + outDir);
        sb.AppendLine();
        sb.Append(log);
        try { File.WriteAllText(Path.Combine(outDir, "InLevelStatus.txt"), sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[Plates3] status write failed: " + e.Message); }
        Debug.Log("[Plates3] finished (" + reason + ")");
    }

    private static string F(Vector3 v) { return "(" + F1(v.x) + ", " + F1(v.y) + ", " + F1(v.z) + ")"; }
    private static string F1(double v) { return v.ToString("F1", CultureInfo.InvariantCulture); }
}
