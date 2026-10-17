using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Capture driver for the Level02 "Corrupted Ruins" art pass.
// Edit-mode-safe (only runs in Play Mode), read-only with respect to the scene: it moves the player
// camera and writes PNGs, nothing is saved.
//
// One capture per call: ScreenCapture.CaptureScreenshot fires at the end of the frame, so two calls
// in one frame would both record the same image.
//
// Pitch convention in this rig: Quaternion.Euler(+pitch, 0, 0) on CameraRoot looks DOWN.
// Yaw 0 looks toward +Z.
//
// Level02 geometry this rig is composed against:
//   primary landmark  L02A_ArchGate   at (12, 0, 20.60), 12.16 x 14.85 m, outside the north parapet
//   secondary A       L02A_TowerBroken at (-24, 0, -24), 17.76 m tall
//   secondary B       L02A_StatueColossus at (-22.6, 0, 6.4), 7.79 m tall, yaw 90
//   secondary C       grand stair terrace at (23.2, 0, -9.6) + stair flight (21.4, 2.30, -9.6)
//   interior height   fragments stacked on NorthWall_W top (y 5.20) at z 18.5
//   reserved portal   FuturePortalLocation at (12, 1.84, 15)
public static class Level02ArtShots
{
    const string OutDir = ".Aura/Automation/Level02ArtShots/";

    static GameObject playerRoot;
    static Transform cameraRoot;
    static Camera mainCamera;
    static MonoBehaviour cycle;
    static MonoBehaviour session;

    static bool Resolve()
    {
        playerRoot = GameObject.Find("LevelRoot/Player");
        if (playerRoot == null) return false;
        cameraRoot = playerRoot.transform.Find("CameraRoot");
        mainCamera = Camera.main;
        cycle = FindScript("DayNightCycle");
        session = FindScript("GameSession");
        return cameraRoot != null && mainCamera != null;
    }

    static MonoBehaviour FindScript(string typeName)
    {
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == typeName) return mb;
        }
        return null;
    }

    // ---------------------------------------------------------------- setup

    public static string Prep()
    {
        if (!Application.isPlaying) return "ERROR: not in Play Mode";
        Directory.CreateDirectory(OutDir);
        Time.timeScale = 0f;
        if (!Resolve()) return "ERROR: Player / CameraRoot / Camera.main not resolved";

        var sb = new StringBuilder();
        sb.AppendLine("gfx    : " + Screen.width + "x" + Screen.height);
        sb.AppendLine("camera : fov " + mainCamera.fieldOfView.ToString("F1", CultureInfo.InvariantCulture)
                      + "  near " + mainCamera.nearClipPlane.ToString("F2", CultureInfo.InvariantCulture)
                      + "  far " + mainCamera.farClipPlane.ToString("F1", CultureInfo.InvariantCulture));

        int disabled = 0;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "FpsInput" || n == "FpsPlayerController" || n == "HitscanWeapon"
                || n == "WaveManager" || n == "EnemyController")
            {
                if (mb.enabled) { mb.enabled = false; disabled++; }
            }
        }

        int killed = 0;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            if (mb.GetType().Name == "EnemyController") { UnityEngine.Object.Destroy(mb.gameObject); killed++; }
        }

        Revive();
        string healed = "health: " + HealthState();

        if (mainCamera != null)
        {
            Transform weapon = mainCamera.transform.Find("WeaponRoot");
            if (weapon != null) weapon.gameObject.SetActive(false);
        }

        // hide every HUD canvas so nothing overlays the art review shots
        int hudHidden = 0;
        foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (canvas != null && canvas.enabled) { canvas.enabled = false; hudHidden++; }
        }

        sb.AppendLine("disabled behaviours: " + disabled + "   enemies destroyed: " + killed
                      + "   hud canvases hidden: " + hudHidden);
        sb.AppendLine(healed);

        sb.AppendLine(Advance(1080));
        return sb.ToString();
    }

    // ---------------------------------------------------------------- clock

    public static string Advance(double absoluteMinutes)
    {
        if (!Resolve()) return "ERROR: resolve failed";
        if (session == null) return "ERROR: GameSession missing";
        var m = session.GetType().GetMethod("AdvanceToAtLeast");
        if (m == null) return "ERROR: AdvanceToAtLeast missing";
        object r = m.Invoke(session, new object[] { absoluteMinutes });
        if (cycle != null)
        {
            var suspend = cycle.GetType().GetMethod("SetClockSuspended");
            if (suspend != null) suspend.Invoke(cycle, new object[] { true });
            var refresh = cycle.GetType().GetMethod("RefreshPresentation");
            if (refresh != null) refresh.Invoke(cycle, null);
        }
        return "AdvanceToAtLeast(" + absoluteMinutes.ToString("F1", CultureInfo.InvariantCulture) + ") -> " + r
               + "   clock " + Clock();
    }

    public static string Clock()
    {
        if (session == null) return "<no session>";
        double t = double.NaN;
        var p = session.GetType().GetProperty("CurrentTime");
        if (p != null) { object v = p.GetValue(session); if (v != null) t = (double)v; }
        string state = "?";
        if (cycle != null)
        {
            var q = cycle.GetType().GetProperty("VisualStateName");
            if (q != null) { object v = q.GetValue(cycle); if (v != null) state = v.ToString(); }
        }
        if (double.IsNaN(t)) return "<no clock>";
        int hh = Mathf.FloorToInt((float)(t / 60d));
        int mm = Mathf.FloorToInt((float)(t - hh * 60d));
        return t.ToString("F2", CultureInfo.InvariantCulture) + " min = "
               + hh.ToString("00", CultureInfo.InvariantCulture) + ":"
               + mm.ToString("00", CultureInfo.InvariantCulture) + "   state " + state;
    }

    // ---------------------------------------------------------------- health guard

    static string HealthState()
    {
        MonoBehaviour health = FindScript("PlayerHealth");
        if (health == null) return "MISSING";
        Type t = health.GetType();
        var cur = t.GetProperty("CurrentHealth");
        var max = t.GetProperty("MaxHealth");
        var dead = t.GetProperty("IsDead");
        float c = cur != null ? (float)cur.GetValue(health) : -1f;
        float m = max != null ? (float)max.GetValue(health) : -1f;
        bool d = dead != null && (bool)dead.GetValue(health);
        return c.ToString("F0", CultureInfo.InvariantCulture) + " / "
               + m.ToString("F0", CultureInfo.InvariantCulture) + "   dead=" + d;
    }

    static void Revive()
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;

        MonoBehaviour health = FindScript("PlayerHealth");
        if (health != null)
        {
            Type t = health.GetType();
            var deadP = t.GetProperty("IsDead");
            bool dead = deadP != null && (bool)deadP.GetValue(health);
            if (dead)
            {
                var fDead = t.GetField("<IsDead>k__BackingField", F);
                var fCur = t.GetField("<CurrentHealth>k__BackingField", F);
                var fMax = t.GetField("maxHealth", F);
                if (fDead != null) fDead.SetValue(health, false);
                if (fCur != null && fMax != null) fCur.SetValue(health, (float)fMax.GetValue(health));
                var ev = t.GetField("HealthChanged", F);
                if (ev != null)
                {
                    var d = ev.GetValue(health) as Delegate;
                    if (d != null) d.DynamicInvoke(new object[] { 100f, 100f });
                }
            }
            else
            {
                var heal = t.GetMethod("Heal");
                var maxP = t.GetProperty("MaxHealth");
                if (heal != null && maxP != null) heal.Invoke(health, new object[] { (float)maxP.GetValue(health) });
            }
        }

        MonoBehaviour hud = FindScript("GameHud");
        if (hud == null) return;
        Type h = hud.GetType();
        var ovField = h.GetField("deathOverlay", F);
        var crField = h.GetField("crosshair", F);
        GameObject ov = ovField != null ? ovField.GetValue(hud) as GameObject : null;
        GameObject cr = crField != null ? crField.GetValue(hud) as GameObject : null;
        if (ov != null && ov.activeSelf) ov.SetActive(false);
        if (cr != null && !cr.activeSelf) cr.SetActive(true);
    }

    // ---------------------------------------------------------------- captures

    static string Shot(string fileName, float x, float eyeH, float z, float yaw, float pitch)
    {
        if (!Resolve()) return "ERROR: resolve failed";
        Revive();
        playerRoot.transform.position = new Vector3(x, eyeH - 1.65f, z);
        playerRoot.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        Physics.SyncTransforms();
        ScreenCapture.CaptureScreenshot(OutDir + fileName);
        return fileName + "  cam " + mainCamera.transform.position.ToString("F2")
               + "  yaw " + yaw.ToString("F1", CultureInfo.InvariantCulture)
               + "  pitch " + pitch.ToString("F1", CultureInfo.InvariantCulture)
               + "\n         clock " + Clock();
    }

    // ---- the gate FPS pose is reused for the three time-of-day shots, so the lighting is what changes
    const float GateX = 4f, GateZ = -2f, GateYaw = 21f, GatePitch = -8f;

    public static string S01() { return Shot("L02_01_Overview_Elevated.png",     0f,   32f,  -36f,   8f, 30f); }
    public static string S02() { return Shot("L02_02_FPS_TowardGate.png",        GateX, 1.70f, GateZ, GateYaw, GatePitch); }
    public static string S03() { return Shot("L02_03_FPS_GateApproach.png",      10f,  1.70f,   8f,   9f, -16f); }
    public static string S04() { return Shot("L02_04_Landmark_TowerSW.png",      -6f,  1.70f,  -8f, -132f, -6f); }
    public static string S05() { return Shot("L02_05_Landmark_Colossus.png",      0f,  1.70f,   0f,  -74f, -6f); }
    public static string S06() { return Shot("L02_06_Landmark_GrandStair.png",    5f,  1.70f,  -3f,  110f, -5f); }
    public static string S07() { return Shot("L02_07_BackgroundDepth.png",       0f,  1.70f, -15f,    0f, -2f); }
    public static string S08() { return Shot("L02_08_Masonry_Closeup.png",     -10f,  1.70f, 12.5f,   0f, -25f); }
    public static string S09() { return Shot("L02_09_GroundComposition.png",     0f,  1.70f,  -4f,   95f, 24f); }
    public static string S10() { return Shot("L02_10_Corruption_Detail.png",    -6f,  1.70f,  12f,   55f, 20f); }
    public static string S11() { return Shot("L02_11_1800_FPS_Gate.png",       GateX, 1.70f, GateZ, GateYaw, GatePitch); }
    public static string S12() { return Shot("L02_12_1900_FPS_Gate.png",       GateX, 1.70f, GateZ, GateYaw, GatePitch); }
    public static string S13() { return Shot("L02_13_2100_FPS_Gate.png",       GateX, 1.70f, GateZ, GateYaw, GatePitch); }

    // ---- clock moves for the time-of-day trio
    public static string To1900() { return Advance(1140); }
    public static string To2100() { return Advance(1260); }
}
