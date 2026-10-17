using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Visual validation rig for the Phase 7 enemy body-emission correction.
//
// Play Mode only, read-only with respect to the scene. It freezes the spawned enemies in place and
// frames one of them at a fixed 3.2 m from eye height, so the ONLY thing that changes between calls
// is the lighting state. Used to confirm the tuned emission still reads as a dark, hostile, non-neon
// creature at every time of day, not just at the 21:00 gate pose.
//
// Pitch convention: Quaternion.Euler(+pitch, 0, 0) on CameraRoot looks DOWN.
public static class EnemyLookShots
{
    const string OutDir = ".Aura/Automation/EnemyLook/";
    const float Standoff = 3.2f;
    const float EyeHeight = 1.65f;
    const float AimPitch = 11f;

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
            if (mb != null && mb.GetType().Name == typeName) return mb;
        return null;
    }

    // ---------------------------------------------------------------- setup

    public static string Prep()
    {
        if (!Application.isPlaying) return "ERROR: not in Play Mode";
        Directory.CreateDirectory(OutDir);
        Time.timeScale = 1f;
        if (!Resolve()) return "ERROR: Player / CameraRoot / Camera.main not resolved";

        var sb = new StringBuilder();
        sb.AppendLine("scene  : " + UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);

        int disabled = 0;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "FpsInput" || n == "HitscanWeapon" || n == "WaveManager")
                if (mb.enabled) { mb.enabled = false; disabled++; }
        }

        // Freeze whatever has already spawned so the framing is stable and nothing damages the player.
        int frozen = 0;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            if (mb.GetType().Name != "EnemyController") continue;
            if (mb.enabled) { mb.enabled = false; frozen++; }
            var agent = mb.GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (agent != null) { agent.isStopped = true; agent.enabled = false; }
        }

        Revive();

        int hudHidden = 0;
        foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas != null && canvas.enabled) { canvas.enabled = false; hudHidden++; }

        if (mainCamera != null)
        {
            Transform weapon = mainCamera.transform.Find("WeaponRoot");
            if (weapon != null) weapon.gameObject.SetActive(false);
        }

        sb.AppendLine("disabled behaviours: " + disabled + "   enemies frozen: " + frozen
                      + "   hud canvases hidden: " + hudHidden);
        sb.AppendLine("health: " + Health());
        sb.AppendLine("clock : " + Clock());
        return sb.ToString();
    }

    // ---------------------------------------------------------------- clock

    static string Advance(double absoluteMinutes)
    {
        // execute_script recompiles per call, so statics are always null here: resolve first.
        if (!Resolve()) return "ERROR: resolve failed";
        if (session == null) return "no session";
        var m = session.GetType().GetMethod("AdvanceToAtLeast");
        if (m != null) m.Invoke(session, new object[] { absoluteMinutes });
        if (cycle != null)
        {
            var suspend = cycle.GetType().GetMethod("SetClockSuspended");
            if (suspend != null) suspend.Invoke(cycle, new object[] { true });
            var refresh = cycle.GetType().GetMethod("RefreshPresentation");
            if (refresh != null) refresh.Invoke(cycle, null);
        }
        return Clock();
    }

    static string Clock()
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
        return hh.ToString("00", CultureInfo.InvariantCulture) + ":"
               + mm.ToString("00", CultureInfo.InvariantCulture) + "  (" + state + ")";
    }

    // ---------------------------------------------------------------- health

    static string Health()
    {
        MonoBehaviour health = FindScript("PlayerHealth");
        if (health == null) return "MISSING";
        Type t = health.GetType();
        var cur = t.GetProperty("CurrentHealth");
        var mx = t.GetProperty("MaxHealth");
        var dead = t.GetProperty("IsDead");
        return (cur != null ? ((float)cur.GetValue(health)).ToString("F0", CultureInfo.InvariantCulture) : "?")
             + " / " + (mx != null ? ((float)mx.GetValue(health)).ToString("F0", CultureInfo.InvariantCulture) : "?")
             + "  dead=" + (dead != null && (bool)dead.GetValue(health));
    }

    static void Revive()
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
        MonoBehaviour health = FindScript("PlayerHealth");
        if (health == null) return;
        Type t = health.GetType();
        var deadP = t.GetProperty("IsDead");
        if (deadP != null && (bool)deadP.GetValue(health))
        {
            var fDead = t.GetField("<IsDead>k__BackingField", F);
            var fCur = t.GetField("<CurrentHealth>k__BackingField", F);
            var fMax = t.GetField("maxHealth", F);
            if (fDead != null) fDead.SetValue(health, false);
            if (fCur != null && fMax != null) fCur.SetValue(health, (float)fMax.GetValue(health));
        }
        var hud = FindScript("GameHud");
        if (hud == null) return;
        var ovField = hud.GetType().GetField("deathOverlay", F);
        GameObject ov = ovField != null ? ovField.GetValue(hud) as GameObject : null;
        if (ov != null && ov.activeSelf) ov.SetActive(false);
    }

    // ---------------------------------------------------------------- capture

    static string Shot(string fileName) { return Shot(fileName, 0f); }

    // Frames the enemy nearest the arena centre, always from the same side and distance, so the
    // five lighting states are directly comparable.
    static string Shot(string fileName, float yaw)
    {
        if (!Resolve()) return "ERROR: resolve failed";

        MonoBehaviour target = null;
        float best = float.MaxValue;
        foreach (MonoBehaviour mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null || mb.GetType().Name != "EnemyController") continue;
            float d = mb.transform.position.sqrMagnitude;
            if (d < best) { best = d; target = mb; }
        }
        if (target == null) return "ERROR: no EnemyController in scene";

        Vector3 e = target.transform.position;
        Quaternion yawQ = Quaternion.Euler(0f, yaw, 0f);
        Vector3 back = yawQ * new Vector3(0f, 0f, -Standoff);
        playerRoot.transform.position = new Vector3(e.x + back.x, EyeHeight - 1.65f, e.z + back.z);
        playerRoot.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cameraRoot.localRotation = Quaternion.Euler(AimPitch, 0f, 0f);
        Physics.SyncTransforms();

        ScreenCapture.CaptureScreenshot(OutDir + fileName);
        return fileName + "   enemy " + e.ToString("F2") + "   camera " + mainCamera.transform.position.ToString("F2")
               + "   " + Clock();
    }

    public static string Day() { Advance(540); return Shot("E01_Level01_Day.png"); }
    public static string Sunset1730() { Advance(1050); return Shot("E02_Level01_Sunset1730.png"); }

    public static string Sunset1800() { Advance(1080); return Shot("E03_Level02_Sunset1800.png"); }
    public static string Twilight1900() { Advance(1140); return Shot("E04_Level02_Twilight1900.png"); }
    public static string Night2100() { Advance(1260); return Shot("E05_Level02_Night2100.png"); }

    // Same 21:00 gate condition seen from the opposite side, to clear the crystal that occludes
    // the silhouette in the south-facing ruins shots.
    public static string Night2100North() { Advance(1260); return Shot("E06_Level02_Night2100_North.png", 180f); }
}
