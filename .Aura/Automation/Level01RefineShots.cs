using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

// Capture driver for the Level01 refinement pass.
// Edit-mode-safe (only runs in Play Mode), read-only with respect to the scene: it moves the player
// camera and writes PNGs, nothing is saved.
//
// One capture per call - ScreenCapture.CaptureScreenshot fires at the end of the frame, so two calls
// in one frame would both record the same image.
//
// Pitch convention in this rig: Quaternion.Euler(+pitch, 0, 0) on CameraRoot looks DOWN.
public static class Level01RefineShots
{
    const string OutDir = ".Aura/Automation/Level01ArtShots/";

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
        sb.AppendLine("camera : fov " + mainCamera.fieldOfView.ToString("F1", CultureInfo.InvariantCulture));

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

        sb.AppendLine("disabled behaviours: " + disabled + "   enemies destroyed: " + killed);
        sb.AppendLine(healed);
        return sb.ToString();
    }

    // ---------------------------------------------------------------- clock

    public static string Advance(double minutes)
    {
        if (!Resolve()) return "ERROR: resolve failed";
        if (session == null) return "ERROR: GameSession missing";
        var m = session.GetType().GetMethod("AdvanceToAtLeast");
        if (m == null) return "ERROR: AdvanceToAtLeast missing";
        object r = m.Invoke(session, new object[] { minutes });
        if (cycle != null)
        {
            var suspend = cycle.GetType().GetMethod("SetClockSuspended");
            if (suspend != null) suspend.Invoke(cycle, new object[] { true });
            var refresh = cycle.GetType().GetMethod("RefreshPresentation");
            if (refresh != null) refresh.Invoke(cycle, null);
        }
        return "AdvanceToAtLeast(" + minutes.ToString("F1", CultureInfo.InvariantCulture) + ") -> " + r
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

    // PlayerHealth.Heal() is a no-op once IsDead, so a player killed in the frames before Prep ran
    // would stay dead and the death card would sit over every capture. Play Mode starts with
    // timeScale 1, so enemies can and do land that kill before the first tool call arrives; from
    // Prep onwards timeScale is 0 and nothing can damage the player again. Restore the state
    // directly through the backing fields and clear the HUD card.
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

        // the death card is driven by the Died event, not by health, so hide it explicitly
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

    public static string Overview() { return Shot("R01_Overview_Elevated.png", 0f, 33f, -27f, 0f, 46f); }
    public static string OverviewAlt() { return Shot("R01b_Overview_Low.png", 0f, 12f, -24f, 0f, 16f); }
    public static string DayPortal() { return Shot("R02_Day_FPS_TowardPortal.png", 0f, 1.70f, -6f, 0f, 4f); }
    public static string DayCentre() { return Shot("R03_Day_FPS_ArenaCentre.png", 0f, 1.70f, 0f, 20f, 2f); }
    public static string SunsetPortal() { return Shot("R04_Sunset1730_FPS_TowardPortal.png", 0f, 1.70f, -6f, 0f, 4f); }
    // diagnostic only, not part of the deliverable set: close read of the portal integration
    public static string PortalCloseup() { return Shot("D01_Portal_Closeup.png", 0f, 1.70f, 9.5f, 0f, 3f); }
}
