using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Runtime-driven screenshot pass for Level01 after the Phase 7 Stage B visual redo.
// Runs across frames while Play Mode is active; writes PNGs + a status report.
public static class Phase7L01ShotsDrive
{
    private class Shot
    {
        public string Name;
        public Vector3 Pos;
        public Vector3 Target;
    }

    private static readonly List<Shot> Poses = new List<Shot>();
    private static readonly double[] Times = new double[] { 540d, 1050d };
    private static readonly string[] TimeNames = new string[] { "Day", "Sunset17-30" };

    private static string outDir;
    private static string statusProjectPath;
    private static readonly StringBuilder log = new StringBuilder();
    private static bool registered;
    private static int stage;
    private static int poseIndex;
    private static int timeIndex;
    private static int targetFrame;
    private static int shotCount;
    private static Camera cam;
    private static GameObject player;
    private static MethodInfo advanceMethod;
    private static object session;

    public static void Execute()
    {
        if (!Application.isPlaying)
        {
            Debug.LogError("[Shots] Play Mode is required.");
            return;
        }
        if (registered)
        {
            Debug.Log("[Shots] Driver already running.");
            return;
        }

        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        outDir = Path.Combine(localAppData, "AuraForUnity", "CapturedImages", "Phase7L01_StageB");
        Directory.CreateDirectory(outDir);
        string projStatusDir = Path.Combine(Directory.GetCurrentDirectory(), ".Aura", "Automation", "Phase7L01Shots");
        Directory.CreateDirectory(projStatusDir);
        statusProjectPath = Path.Combine(projStatusDir, "status.txt");

        Poses.Clear();
        Poses.Add(MakeShot("Overview", new Vector3(0f, 32f, -32f), new Vector3(0f, 0f, 6f)));
        Poses.Add(MakeShot("Portal", new Vector3(0f, 1.7f, -13f), new Vector3(0f, 1.6f, 16.7f)));
        Poses.Add(MakeShot("Combat", new Vector3(-10.5f, 1.7f, 5f), new Vector3(6f, 1.1f, 14f)));
        Poses.Add(MakeShot("BoundaryEast", new Vector3(7f, 1.7f, 0f), new Vector3(19.4f, 1.4f, 0f)));

        player = GameObject.Find("LevelRoot/Player");
        if (player == null)
        {
            Debug.LogError("[Shots] LevelRoot/Player not found.");
            return;
        }
        Transform camT = player.transform.Find("CameraRoot/MainCamera");
        if (camT == null)
        {
            Debug.LogError("[Shots] CameraRoot/MainCamera not found.");
            return;
        }
        cam = camT.GetComponent<Camera>();
        if (cam == null)
        {
            Debug.LogError("[Shots] MainCamera has no Camera component.");
            return;
        }

        // Freeze every gameplay script that could move the rig, spoil the frame or kill the player.
        int disabled = 0;
        MonoBehaviour[] behaviours = player.GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            MonoBehaviour mb = behaviours[i];
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "FpsInput" || n == "FpsPlayerController" || n == "HitscanWeapon" || n == "GameHud" || n == "PlayerHealth")
            {
                if (mb.enabled) { mb.enabled = false; disabled++; }
            }
        }
        Append("disabled player scripts: " + disabled);

        // Silence the wave and every live enemy so nothing darkens the frame or kills the player.
        int frozen = 0;
        MonoBehaviour[] all = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include);
        for (int i = 0; i < all.Length; i++)
        {
            MonoBehaviour mb = all[i];
            if (mb == null || !mb.enabled) continue;
            string n = mb.GetType().Name;
            if (n == "WaveManager" || n == "EnemyController" || n == "EnemyHealth" || n == "LevelPortal")
            {
                mb.enabled = false;
                frozen++;
            }
        }
        Append("frozen gameplay scripts (wave/enemy/portal): " + frozen);

        // Only the main camera may render, or captures pick up the preview rig.
        Camera[] cams = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int offCams = 0;
        for (int i = 0; i < cams.Length; i++)
        {
            if (cams[i] == cam) continue;
            if (cams[i].enabled) { cams[i].enabled = false; offCams++; Append("disabled camera: " + PathOf(cams[i].transform)); }
        }
        Append("other cameras disabled: " + offCams);

        ResolveSession();
        if (session == null)
        {
            Debug.LogError("[Shots] GameSession unavailable.");
            return;
        }
        Append("session start time: " + ReadTime());

        registered = true;
        stage = 0;
        poseIndex = 0;
        timeIndex = 0;
        targetFrame = Time.frameCount + 2;
        EditorApplication.update += Tick;
        Debug.Log("[Shots] Driver armed -> " + outDir);
    }

    private static Shot MakeShot(string name, Vector3 pos, Vector3 target)
    {
        Shot s = new Shot();
        s.Name = name;
        s.Pos = pos;
        s.Target = target;
        return s;
    }

    private static void Tick()
    {
        if (!Application.isPlaying)
        {
            Finish("play mode ended early");
            return;
        }
        if (Time.frameCount < targetFrame) return;

        switch (stage)
        {
            case 0:
                AdvanceTime(Times[timeIndex]);
                Append(TimeNames[timeIndex] + " requested: " + Times[timeIndex].ToString("F2", CultureInfo.InvariantCulture));
                stage = 1;
                targetFrame = Time.frameCount + 25; // let RefreshPresentation (0.1 s cadence) apply
                break;

            case 1:
                Append(TimeNames[timeIndex] + " settled at " + ReadTime());
                poseIndex = 0;
                ApplyPose(Poses[poseIndex]);
                stage = 2;
                targetFrame = Time.frameCount + 4;
                break;

            case 2:
                Capture();
                stage = 3;
                targetFrame = Time.frameCount + 6;
                break;

            default:
                poseIndex++;
                if (poseIndex < Poses.Count)
                {
                    ApplyPose(Poses[poseIndex]);
                    stage = 2;
                    targetFrame = Time.frameCount + 4;
                }
                else
                {
                    timeIndex++;
                    if (timeIndex < Times.Length)
                    {
                        stage = 0;
                        targetFrame = Time.frameCount + 2;
                    }
                    else
                    {
                        Finish("complete");
                    }
                }
                break;
        }
    }

    private static void ApplyPose(Shot s)
    {
        Vector3 dir = s.Target - s.Pos;
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
        cam.transform.SetPositionAndRotation(s.Pos, Quaternion.LookRotation(dir.normalized, Vector3.up));
        cam.fieldOfView = 76f;
        cam.nearClipPlane = 0.04f;
        cam.farClipPlane = 160f;
        Append("pose " + s.Name + " cam=" + Fmt(s.Pos) + " euler=" + Fmt(cam.transform.eulerAngles));
    }

    private static void Capture()
    {
        string file = TimeNames[timeIndex] + "_" + Poses[poseIndex].Name + ".png";
        string full = Path.Combine(outDir, file);
        ScreenCapture.CaptureScreenshot(full, 1);
        shotCount++;
        Append("capture -> " + file);
    }

    private static void ResolveSession()
    {
        Type sessionType = null;
        Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
        for (int i = 0; i < assemblies.Length && sessionType == null; i++)
        {
            sessionType = assemblies[i].GetType("JuegoTI.Game.GameSession", false);
        }
        if (sessionType == null)
        {
            Append("GameSession type NOT found");
            return;
        }
        PropertyInfo instProp = sessionType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
        session = instProp != null ? instProp.GetValue(null) : null;
        if (session == null)
        {
            MethodInfo getOrCreate = sessionType.GetMethod("GetOrCreate", BindingFlags.Public | BindingFlags.Static);
            if (getOrCreate != null) session = getOrCreate.Invoke(null, null);
        }
        if (session == null)
        {
            Append("GameSession instance NOT resolved");
            return;
        }
        advanceMethod = sessionType.GetMethod("AdvanceToAtLeast", BindingFlags.Public | BindingFlags.Instance);
        Append("GameSession resolved: " + (advanceMethod != null));
    }

    private static void AdvanceTime(double minutes)
    {
        if (session == null || advanceMethod == null) return;
        object[] args = new object[] { minutes };
        object result = advanceMethod.Invoke(session, args);
        Append("AdvanceToAtLeast(" + minutes.ToString("F2", CultureInfo.InvariantCulture) + ") -> " + (result is bool ? result.ToString() : "?"));
    }

    private static string ReadTime()
    {
        if (session == null) return "n/a";
        Type t = session.GetType();
        PropertyInfo p = t.GetProperty("CurrentTime");
        if (p == null) return "n/a";
        object v = p.GetValue(session);
        double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
        double hours = d / 60d;
        return d.ToString("F2", CultureInfo.InvariantCulture) + " min (" + hours.ToString("F2", CultureInfo.InvariantCulture) + " h)";
    }

    private static void Finish(string reason)
    {
        if (!registered && stage == -1) return;
        registered = false;
        stage = -1;
        EditorApplication.update -= Tick;

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("Phase 7 L01 Stage B screenshot pass");
        sb.AppendLine("reason: " + reason);
        sb.AppendLine("captures: " + shotCount.ToString(CultureInfo.InvariantCulture));
        sb.AppendLine("output: " + outDir);
        sb.AppendLine();
        sb.Append(log.ToString());

        try { File.WriteAllText(statusProjectPath, sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[Shots] status write failed: " + e.Message); }
        try { File.WriteAllText(Path.Combine(outDir, "status.txt"), sb.ToString()); }
        catch (Exception e) { Debug.LogWarning("[Shots] status write failed: " + e.Message); }

        Debug.Log("[Shots] Finished (" + reason + "), captures=" + shotCount.ToString(CultureInfo.InvariantCulture));
        Debug.Log(sb.ToString());
    }

    private static void Append(string line)
    {
        log.AppendLine(line);
    }

    private static string Fmt(Vector3 v)
    {
        return "(" + v.x.ToString("F2", CultureInfo.InvariantCulture) + ", "
                   + v.y.ToString("F2", CultureInfo.InvariantCulture) + ", "
                   + v.z.ToString("F2", CultureInfo.InvariantCulture) + ")";
    }

    private static string PathOf(Transform t)
    {
        string p = t.name;
        Transform c = t.parent;
        while (c != null) { p = c.name + "/" + p; c = c.parent; }
        return p;
    }
}
