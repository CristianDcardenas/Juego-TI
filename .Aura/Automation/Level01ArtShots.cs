using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Level01 art-direction capture driver.
// Read-only with respect to assets: it only moves the Player camera in Play Mode and writes PNGs
// into .Aura/Automation/Level01ArtShots/. Nothing is saved to the scene.
//
// NOTE: the in-memory compiler reloads this file on every execute_script call, so no static state
// survives between calls. Every entry point re-resolves its references.
//
// Pitch convention in this rig: Quaternion.Euler(+pitch, 0, 0) on CameraRoot looks DOWN.
public static class Level01ArtShots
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

    // Freezes the play session: stops the simulation clock, disables every gameplay driver, deletes
    // live enemies and tops health back up so neither the death overlay nor an enemy can spoil a frame.
    public static string Freeze()
    {
        var sb = new StringBuilder();
        Directory.CreateDirectory(OutDir);
        Time.timeScale = 0f;
        if (!Resolve()) return "ERROR: Player / CameraRoot / Camera.main not resolved";

        sb.AppendLine("gfx        : " + Screen.width + "x" + Screen.height
                      + "   timeScale " + Time.timeScale.ToString("F2", CultureInfo.InvariantCulture));
        sb.AppendLine("camera     : fov " + mainCamera.fieldOfView.ToString("F1", CultureInfo.InvariantCulture)
                      + " near " + mainCamera.nearClipPlane.ToString("F2", CultureInfo.InvariantCulture));

        int disabled = 0;
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "FpsInput" || n == "FpsPlayerController" || n == "HitscanWeapon"
                || n == "WaveManager" || n == "EnemyController")
            {
                if (mb.enabled) { mb.enabled = false; disabled++; }
            }
        }
        sb.AppendLine("behaviours disabled: " + disabled);
        sb.AppendLine(ClearEnemies());
        sb.AppendLine(Revive());
        sb.AppendLine(HideWeapon(true));
        return sb.ToString();
    }

    static string Revive()
    {
        MonoBehaviour health = FindScript("PlayerHealth");
        if (health == null) return "health: MISSING";
        var dead = health.GetType().GetProperty("IsDead");
        bool isDead = dead != null && (bool)dead.GetValue(health);
        if (isDead)
        {
            var retry = health.GetType().GetMethod("RetryCurrentLevel");
            if (retry == null) return "health: DEAD, no RetryCurrentLevel";
            retry.Invoke(health, null);
            return "health: was DEAD -> RetryCurrentLevel invoked";
        }
        var heal = health.GetType().GetMethod("Heal");
        var max = health.GetType().GetProperty("MaxHealth");
        var cur = health.GetType().GetProperty("CurrentHealth");
        if (heal == null || max == null) return "health: heal API missing";
        float maxHealth = (float)max.GetValue(health);
        heal.Invoke(health, new object[] { maxHealth });
        float now = cur != null ? (float)cur.GetValue(health) : -1f;
        return "health: healed to " + now.ToString("F0", CultureInfo.InvariantCulture)
               + " / " + maxHealth.ToString("F0", CultureInfo.InvariantCulture);
    }

    public static string HideWeapon(bool hide)
    {
        if (!Resolve()) return "ERROR: resolve failed";
        Transform weaponRoot = mainCamera.transform.Find("WeaponRoot");
        if (weaponRoot == null) return "weapon: WeaponRoot MISSING";
        weaponRoot.gameObject.SetActive(!hide);
        return "weapon: WeaponRoot activeSelf = " + weaponRoot.gameObject.activeSelf;
    }

    static string ClearEnemies()
    {
        int killed = 0;
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            if (mb.GetType().Name == "EnemyController") { Object.Destroy(mb.gameObject); killed++; }
        }
        return "enemies destroyed: " + killed;
    }

    public static string Shot(string fileName, float x, float eyeH, float z, float yaw, float pitch)
    {
        if (!Resolve()) return "ERROR: resolve failed";
        playerRoot.transform.position = new Vector3(x, eyeH - 1.65f, z);
        playerRoot.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        Physics.SyncTransforms();

        string path = OutDir + fileName;
        ScreenCapture.CaptureScreenshot(path);

        var sb = new StringBuilder();
        sb.AppendLine("cam " + mainCamera.transform.position.ToString("F2")
                      + " yaw " + yaw.ToString("F1", CultureInfo.InvariantCulture)
                      + " pitch " + pitch.ToString("F1", CultureInfo.InvariantCulture)
                      + " -> " + fileName);
        sb.AppendLine("clock: " + Clock());
        return sb.ToString();
    }

    // Advances the global clock (never backwards) and suspends it so a capture set is reproducible.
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
        return "AdvanceToAtLeast(" + minutes.ToString("F2", CultureInfo.InvariantCulture) + ") -> " + r
               + "   clock: " + Clock();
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

    public static string ListFiles()
    {
        if (!Directory.Exists(OutDir)) return "no directory";
        string[] files = Directory.GetFiles(OutDir, "*.png");
        System.Array.Sort(files);
        var sb = new StringBuilder();
        foreach (string f in files)
        {
            var fi = new FileInfo(f);
            sb.AppendLine(fi.Name + "  " + (fi.Length / 1024) + " KB");
        }
        return sb.ToString();
    }

    static MonoBehaviour FindScript(string typeName)
    {
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == typeName) return mb;
        }
        return null;
    }
}
