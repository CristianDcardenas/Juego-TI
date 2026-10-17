using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

// Phase 7 full day/night plate pass.
// Runs while Play Mode is active in whichever gameplay scene is loaded and writes one
// explicitly NAMED PNG per stop into .Aura/Automation/Phase7FullDayNightScreenshots/,
// so each plate can never be confused with another capture again.
// Read-only with respect to project assets: nothing is saved to a scene or a prefab.
public static class Phase7FullDayNightPlates
{
    // Deterministic, forward-only ladder: Dawn -> Day -> Sunset -> Night -> following Day.
    private static readonly double[] Stops = new double[] { 360d, 540d, 1050d, 1260d, 540d };
    private static readonly string[] Labels = new string[]
    {
        "01_Dawn_06-00", "02_Day_09-00", "03_Sunset_17-30", "04_Night_21-00", "05_NextDay_09-00"
    };

    private static string outDir;
    private static string prefix;
    private static readonly StringBuilder log = new StringBuilder();

    private static bool registered;
    private static int stage;
    private static int index;
    private static int targetFrame;
    private static int captures;
    private static bool aborted;
    private static string abortReason;

    private static Camera cam;
    private static Vector3 camPos;
    private static Quaternion camRot;

    private static object session;
    private static Type sessionType;
    private static PropertyInfo clockProp;
    private static MethodInfo advanceLocal;

    private static MonoBehaviour cycle;
    private static PropertyInfo stateProp;
    private static MethodInfo refreshMethod;
    private static MethodInfo suspendMethod;

    public static string Execute()
    {
        if (!Application.isPlaying) return "ERROR: Play Mode is required.";
        if (registered) return "ERROR: plate driver already running.";

        string sceneName = SceneManager.GetActiveScene().name;
        prefix = sceneName.StartsWith("Level02") ? "Level02" : "Level01";
        outDir = Path.Combine(Directory.GetCurrentDirectory(), ".Aura", "Automation", "Phase7FullDayNightScreenshots");
        Directory.CreateDirectory(outDir);

        log.Length = 0;
        Append("scene      : " + sceneName + " (" + prefix + ")");
        Append("output     : " + outDir);

        if (!Resolve()) return "ERROR: resolve failed\n" + log;
        if (!Freeze()) return "ERROR: freeze failed\n" + log;

        registered = true;
        stage = 0;
        index = 0;
        captures = 0;
        aborted = false;
        abortReason = null;
        targetFrame = Time.frameCount + 2;
        EditorApplication.update += Tick;

        return "ARMED " + prefix + "_01_Dawn_06-00\n" + log;
    }

    private static bool Resolve()
    {
        if (sessionType == null)
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int i = 0; i < assemblies.Length && sessionType == null; i++)
                sessionType = assemblies[i].GetType("JuegoTI.Game.GameSession", false);
        }
        if (sessionType == null) { Append("GameSession type NOT found"); return false; }

        PropertyInfo inst = sessionType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
        session = inst != null ? inst.GetValue(null) : null;
        if (session == null)
        {
            MethodInfo getOrCreate = sessionType.GetMethod("GetOrCreate", BindingFlags.Public | BindingFlags.Static);
            if (getOrCreate != null) session = getOrCreate.Invoke(null, null);
        }
        if (session == null) { Append("GameSession instance NOT resolved"); return false; }

        clockProp = sessionType.GetProperty("CurrentTime");
        advanceLocal = sessionType.GetMethod("AdvanceToNextOccurrenceOfTimeOfDay", BindingFlags.Public | BindingFlags.Instance);
        if (clockProp == null || advanceLocal == null) { Append("GameSession clock API missing"); return false; }

        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == "DayNightCycle") { cycle = mb; break; }
        }
        if (cycle == null) { Append("DayNightCycle NOT found"); return false; }

        stateProp = cycle.GetType().GetProperty("VisualStateName");
        refreshMethod = cycle.GetType().GetMethod("RefreshPresentation", Type.EmptyTypes);
        suspendMethod = cycle.GetType().GetMethod("SetClockSuspended");
        if (refreshMethod == null || suspendMethod == null) { Append("DayNightCycle API missing"); return false; }

        cam = Camera.main;
        if (cam == null) { Append("Camera.main NOT found"); return false; }

        Append("session    : " + AbsoluteTime().ToString("F2", CultureInfo.InvariantCulture) + " min absolute");
        return true;
    }

    // Silences every script that could move the rig, damage the player or darken the frame,
    // then suspends the day/night clock so each plate sits exactly on its stop time.
    private static bool Freeze()
    {
        int disabled = 0;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "FpsInput" || n == "FpsPlayerController" || n == "HitscanWeapon" ||
                n == "WaveManager" || n == "EnemyController" || n == "EnemyHealth")
            {
                if (mb.enabled) { mb.enabled = false; disabled++; }
            }
        }
        Append("gameplay scripts disabled: " + disabled);

        MonoBehaviour health = null;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == "PlayerHealth") { health = mb; break; }
        }
        if (health != null)
        {
            PropertyInfo deadProp = health.GetType().GetProperty("IsDead");
            bool dead = deadProp != null && (bool)deadProp.GetValue(health);
            if (dead)
            {
                Append("player     : DEAD - aborting so no death pose is photographed");
                aborted = true;
                abortReason = "player was already dead on freeze";
                return false;
            }
            MethodInfo heal = health.GetType().GetMethod("Heal");
            PropertyInfo maxProp = health.GetType().GetProperty("MaxHealth");
            if (heal != null && maxProp != null)
            {
                float max = (float)maxProp.GetValue(health);
                heal.Invoke(health, new object[] { max });
                Append("player     : healed to " + max.ToString("F0", CultureInfo.InvariantCulture));
            }
        }

        suspendMethod.Invoke(cycle, new object[] { true });
        Append("clock      : suspended (no drift between plates)");

        camPos = cam.transform.position;
        camRot = cam.transform.rotation;
        Append("camera     : fixed at " + Fmt(camPos) + " euler " + Fmt(cam.transform.eulerAngles)
               + " fov " + cam.fieldOfView.ToString("F1", CultureInfo.InvariantCulture)
               + " " + Screen.width + "x" + Screen.height);
        return true;
    }

    private static void Tick()
    {
        if (!Application.isPlaying) { Finish("play mode ended early"); return; }
        if (Time.frameCount < targetFrame) return;

        switch (stage)
        {
            case 0:
            {
                double requested = Stops[index];
                bool moved = (bool)advanceLocal.Invoke(session, new object[] { requested });
                refreshMethod.Invoke(cycle, null);   // apply the new stop immediately; no 0.1 s cadence wait
                Append(Labels[index] + " requested local " + requested.ToString("F2", CultureInfo.InvariantCulture)
                       + " -> moved " + moved + " | " + Describe());
                stage = 1;
                targetFrame = Time.frameCount + 20;  // let HUD + any 0.1 s refresh settle on the same value
                break;
            }

            case 1:
            {
                if (!Matches(index))
                {
                    Append(Labels[index] + " MISMATCH at capture time | " + Describe());
                }
                string file = prefix + "_" + Labels[index] + ".png";
                ScreenCapture.CaptureScreenshot(Path.Combine(outDir, file), 1);
                captures++;
                Append("capture    : " + file + " | " + Describe());
                stage = 2;
                targetFrame = Time.frameCount + 8;
                break;
            }

            default:
                index++;
                if (index < Stops.Length) { stage = 0; targetFrame = Time.frameCount + 2; }
                else Finish("complete");
                break;
        }
    }

    private static bool Matches(int i)
    {
        double local = AbsoluteTime() % 1440d;
        return Math.Abs(local - Stops[i]) < 1.0d;
    }

    private static double AbsoluteTime()
    {
        object v = clockProp.GetValue(session);
        return v == null ? double.NaN : Convert.ToDouble(v, CultureInfo.InvariantCulture);
    }

    private static string Describe()
    {
        double abs = AbsoluteTime();
        int total = (int)Math.Floor(abs % 1440d);
        if (total < 0) total = 0;
        string state = stateProp != null ? (string)stateProp.GetValue(cycle) : "?";
        Light sun = RenderSettings.sun;
        string sunTxt = sun != null
            ? "sun " + sun.intensity.ToString("F3", CultureInfo.InvariantCulture)
              + " rgb " + sun.color.r.ToString("F3", CultureInfo.InvariantCulture) + "/"
              + sun.color.g.ToString("F3", CultureInfo.InvariantCulture) + "/"
              + sun.color.b.ToString("F3", CultureInfo.InvariantCulture)
            : "sun <none>";
        Color sky = RenderSettings.ambientSkyColor;
        return "abs " + abs.ToString("F2", CultureInfo.InvariantCulture)
               + " (" + (total / 60).ToString("00", CultureInfo.InvariantCulture) + ":"
               + (total % 60).ToString("00", CultureInfo.InvariantCulture) + ")"
               + " state " + state
               + " | " + sunTxt
               + " | ambientSky " + sky.r.ToString("F3", CultureInfo.InvariantCulture) + "/"
               + sky.g.ToString("F3", CultureInfo.InvariantCulture) + "/"
               + sky.b.ToString("F3", CultureInfo.InvariantCulture)
               + " | fog " + RenderSettings.fogDensity.ToString("F4", CultureInfo.InvariantCulture)
               + " | camera " + Fmt(cam.transform.position);
    }

    private static void Finish(string reason)
    {
        registered = false;
        stage = -1;
        EditorApplication.update -= Tick;

        string final = aborted ? "aborted: " + abortReason : reason;
        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Phase 7 full day/night plate pass");
        sb.AppendLine("scene    : " + prefix);
        sb.AppendLine("reason   : " + final);
        sb.AppendLine("captures : " + captures.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("output   : " + outDir);
        sb.AppendLine();
        sb.Append(log.ToString());

        try { File.WriteAllText(Path.Combine(outDir, prefix + "_PlateStatus.txt"), sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[Plates] status write failed: " + e.Message); }
        Debug.Log("[Plates] " + prefix + " finished (" + final + "), captures=" + captures);
        Debug.Log(sb.ToString());
    }

    private static void Append(string line) { log.AppendLine(line); }

    private static string Fmt(Vector3 v)
    {
        return "(" + v.x.ToString("F2", CultureInfo.InvariantCulture) + ", "
                   + v.y.ToString("F2", CultureInfo.InvariantCulture) + ", "
                   + v.z.ToString("F2", CultureInfo.InvariantCulture) + ")";
    }
}
