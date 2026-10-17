using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Phase 7 Stage B — Level01 visual-redo capture driver.
// Read-only with respect to assets: only moves the Player camera in Play Mode and
// writes PNGs into .Aura/Automation/Phase7L01Shots/. Nothing is saved to the scene.
// NOTE: the in-memory compiler reloads this file on every execute_script call, so no
// static state survives between calls — every entry point re-resolves its references.
public static class Phase7L01Shots
{
    private const string OutDir = ".Aura/Automation/Phase7L01Shots/";

    private static GameObject playerRoot;
    private static Transform cameraRoot;
    private static Camera mainCamera;
    private static MonoBehaviour cycle;
    private static MonoBehaviour session;

    private static bool Resolve()
    {
        playerRoot = GameObject.Find("LevelRoot/Player");
        if (playerRoot == null) return false;
        cameraRoot = playerRoot.transform.Find("CameraRoot");
        mainCamera = Camera.main;
        cycle = FindScript("DayNightCycle");
        session = FindScript("GameSession");
        return cameraRoot != null && mainCamera != null;
    }

    // Freezes the play session for capture: stops the simulation clock, disables every
    // gameplay driver, deletes live enemies and tops the player's health back up so the
    // death overlay can never darken a frame. Nothing here touches a scene asset.
    public static string Freeze()
    {
        var sb = new StringBuilder();
        Directory.CreateDirectory(OutDir);
        Time.timeScale = 0f;
        if (!Resolve()) return "ERROR: Player / CameraRoot / Camera.main not resolved";

        sb.AppendLine("player     : " + playerRoot.transform.position.ToString("F3") + " rot " + playerRoot.transform.rotation.eulerAngles.ToString("F2"));
        sb.AppendLine("camera     : " + mainCamera.transform.position.ToString("F3") + " fov " + mainCamera.fieldOfView.ToString("F1", CultureInfo.InvariantCulture));
        sb.AppendLine("gfx        : " + Screen.width + "x" + Screen.height + "   timeScale " + Time.timeScale.ToString("F2", CultureInfo.InvariantCulture));

        int disabled = 0;
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "FpsInput" || n == "FpsPlayerController" || n == "HitscanWeapon" || n == "WaveManager" || n == "EnemyController")
            {
                if (mb.enabled) { mb.enabled = false; disabled++; }
            }
        }
        sb.AppendLine("behaviours disabled: " + disabled);
        sb.AppendLine(ClearEnemies());
        sb.AppendLine(Revive());
        return sb.ToString();
    }

    // Full heal; if the player already died, reload the level (the clock survives) so the
    // HAS MUERTO overlay goes away, then re-freeze.
    private static string Revive()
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
            return "health: was DEAD -> RetryCurrentLevel invoked (scene reloading)";
        }
        var heal = health.GetType().GetMethod("Heal");
        var max = health.GetType().GetProperty("MaxHealth");
        var cur = health.GetType().GetProperty("CurrentHealth");
        if (heal == null || max == null) return "health: heal API missing";
        float maxHealth = (float)max.GetValue(health);
        heal.Invoke(health, new object[] { maxHealth });
        float now = cur != null ? (float)cur.GetValue(health) : -1f;
        return "health: healed to " + now.ToString("F0", CultureInfo.InvariantCulture) + " / " + maxHealth.ToString("F0", CultureInfo.InvariantCulture);
    }

    // Hides the first-person weapon placeholder so the environment can be judged cleanly.
    public static string HideWeapon(bool hide)
    {
        if (!Resolve()) return "ERROR: resolve failed";
        Transform weaponRoot = mainCamera.transform.Find("WeaponRoot");
        if (weaponRoot == null) return "weapon: WeaponRoot MISSING";
        weaponRoot.gameObject.SetActive(!hide);
        var sb = new StringBuilder();
        sb.AppendLine("weapon: " + weaponRoot.name + " activeSelf = " + weaponRoot.gameObject.activeSelf);
        foreach (MeshRenderer r in weaponRoot.GetComponentsInChildren<MeshRenderer>(true))
        {
            Bounds b = r.bounds;
            sb.AppendLine("   " + r.name + "  mat " + (r.sharedMaterial != null ? r.sharedMaterial.name : "<none>")
                          + "  world size " + b.size.ToString("F2"));
        }
        return sb.ToString();
    }

    // Destroys every live enemy instance so the environment can be judged unobstructed.
    public static string ClearEnemies()
    {
        int killed = 0;
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            if (mb.GetType().Name == "EnemyController")
            {
                Object.Destroy(mb.gameObject);
                killed++;
            }
        }
        return "enemies destroyed: " + killed;
    }

    // Positions the camera and queues one screenshot at the end of this frame.
    public static string PlaceShot(float x, float eyeH, float z, float yaw, float pitch, string fileName)
    {
        if (!Resolve()) return "ERROR: resolve failed";
        playerRoot.transform.position = new Vector3(x, eyeH - 1.65f, z);
        playerRoot.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        Physics.SyncTransforms();

        string path = OutDir + fileName;
        ScreenCapture.CaptureScreenshot(path);

        var sb = new StringBuilder();
        sb.AppendLine("camera " + mainCamera.transform.position.ToString("F2") + " fwd " + mainCamera.transform.forward.ToString("F2")
                      + "  yaw " + yaw.ToString("F1", CultureInfo.InvariantCulture) + " pitch " + pitch.ToString("F1", CultureInfo.InvariantCulture));
        sb.AppendLine("-> " + path);
        sb.AppendLine("clock: " + Clock());
        return sb.ToString();
    }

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
        }
        return "AdvanceToAtLeast(" + minutes.ToString("F2", CultureInfo.InvariantCulture) + ") -> " + r + "\nclock: " + Clock();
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
               + hh.ToString("00", CultureInfo.InvariantCulture) + ":" + mm.ToString("00", CultureInfo.InvariantCulture)
               + "   state " + state;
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

    private static MonoBehaviour FindScript(string typeName)
    {
        foreach (MonoBehaviour mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == typeName) return mb;
        }
        return null;
    }
}
