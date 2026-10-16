using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Read-only runtime probe: captures Level 01 Day and Sunset enemy frames for material regression.
// Uses reflection for game types so nothing here depends on their namespaces. Runtime-only; no asset is written.
public static class Phase4SunsetCapture
{
    private const string OutDir = ".Aura/Automation/Phase4Screenshots/";
    private const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
    private static GameObject probe;

    // Spawns a frozen probe enemy ~4.5 m in front of the gameplay camera and frames it.
    public static string Prepare()
    {
        var sb = new StringBuilder();
        var cam = Camera.main;
        if (cam == null)
        {
            foreach (Camera c in Camera.allCameras)
            {
                if (c != null && c.isActiveAndEnabled) { cam = c; break; }
            }
        }
        if (cam == null) return "ERROR: no active camera";

        var session = FindScript("GameSession");
        var cycle = FindScript("DayNightCycle");
        var hud = FindScript("GameHud");

        sb.AppendLine("session: " + (session != null ? "found" : "MISSING"));
        sb.AppendLine("cycle: " + (cycle != null ? "found" : "MISSING"));
        sb.AppendLine("hud: " + (hud != null ? "found" : "MISSING"));
        sb.AppendLine("clock at prepare: " + ReportClock(session, cycle, hud));

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) return sb.AppendLine("ERROR: prefab not found").ToString();

        Vector3 origin = cam.transform.position;
        Vector3 forward = cam.transform.forward;

        RaycastHit hit;
        float distance = 4.5f;
        if (Physics.Raycast(origin, forward, out hit, 30f) && hit.distance < 6.5f)
        {
            distance = Mathf.Clamp(hit.distance - 1.0f, 2.5f, 4.5f);
        }
        sb.AppendLine("forward raycast: " + (hit.collider != null ? hit.collider.name + " at " + hit.distance.ToString("F2") + " m" : "no hit"));

        Vector3 spot = origin + forward * distance;
        RaycastHit ground;
        if (Physics.Raycast(new Vector3(spot.x, spot.y + 3f, spot.z), Vector3.down, out ground, 30f))
        {
            spot.y = ground.point.y;
            sb.AppendLine("ground: " + ground.collider.name + " at y " + ground.point.y.ToString("F3"));
        }
        else
        {
            spot.y = 0.07f;
            sb.AppendLine("ground: no hit, defaulted to y 0.07");
        }

        Object.Destroy(probe);
        probe = Object.Instantiate(prefab, spot, Quaternion.LookRotation(new Vector3(origin.x - spot.x, 0f, origin.z - spot.z)));
        probe.name = "SunsetRegressionProbe";

        foreach (var behaviour in probe.GetComponentsInChildren<Behaviour>(true))
        {
            if (behaviour == null) continue;
            string n = behaviour.GetType().Name;
            if (n == "EnemyController" || n == "NavMeshAgent") behaviour.enabled = false;
        }

        sb.AppendLine("probe at: " + probe.transform.position.ToString("F3"));
        sb.AppendLine("camera at: " + origin.ToString("F3"));
        sb.AppendLine("distance: " + Vector3.Distance(origin, probe.transform.position).ToString("F2") + " m");
        return sb.ToString();
    }

    // Moves the global clock forward to 17:30 (1050 game minutes) and holds it there.
    public static string Sunset()
    {
        var sb = new StringBuilder();
        var session = FindScript("GameSession");
        if (session == null) return "ERROR: GameSession missing";
        var cycle = FindScript("DayNightCycle");
        var hud = FindScript("GameHud");

        sb.AppendLine("clock before: " + ReportClock(session, cycle, hud));

        var advance = session.GetType().GetMethod("AdvanceToAtLeast");
        if (advance == null) return sb.AppendLine("ERROR: AdvanceToAtLeast missing").ToString();
        object result = advance.Invoke(session, new object[] { 1050d });
        sb.AppendLine("AdvanceToAtLeast(1050): " + result);

        if (cycle != null)
        {
            var suspend = cycle.GetType().GetMethod("SetClockSuspended");
            if (suspend != null) suspend.Invoke(cycle, new object[] { true });
        }

        sb.AppendLine("clock after: " + ReportClock(session, cycle, hud));
        return sb.ToString();
    }

    public static string Capture(string fileName)
    {
        var session = FindScript("GameSession");
        var cycle = FindScript("DayNightCycle");
        var hud = FindScript("GameHud");
        string path = OutDir + fileName;
        ScreenCapture.CaptureScreenshot(path);
        return "requested " + path + "\nclock at capture: " + ReportClock(session, cycle, hud) + "\nprobe: " +
               (probe != null ? probe.transform.position.ToString("F3") : "<none>");
    }

    public static string Finish()
    {
        int alive = 0;
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
        {
            if (go != null && go.name == "SunsetRegressionProbe") alive++;
        }
        Object.Destroy(probe);
        probe = null;
        return "probes destroyed; probe instances before cleanup: " + alive;
    }

    public static string Status()
    {
        var session = FindScript("GameSession");
        var cycle = FindScript("DayNightCycle");
        var hud = FindScript("GameHud");
        return "clock: " + ReportClock(session, cycle, hud) + "\nprobe: " +
               (probe != null ? probe.transform.position.ToString("F3") : "<none>");
    }

    private static MonoBehaviour FindScript(string typeName)
    {
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == typeName) return mb;
        }
        return null;
    }

    private static string ReportClock(MonoBehaviour session, MonoBehaviour cycle, MonoBehaviour hud)
    {
        string minutes = "<none>";
        if (session != null)
        {
            var p = session.GetType().GetProperty("CurrentTime");
            if (p != null)
            {
                object v = p.GetValue(session);
                minutes = v != null ? v.ToString() : "<null>";
            }
        }

        string observed = "<none>";
        if (cycle != null)
        {
            var p = cycle.GetType().GetProperty("ObservedTime");
            if (p != null)
            {
                object v = p.GetValue(cycle);
                observed = v != null ? v.ToString() : "<null>";
            }
        }

        string label = "<none>";
        if (hud != null)
        {
            var refresh = hud.GetType().GetMethod("RefreshClock");
            if (refresh != null) refresh.Invoke(hud, null);
            label = Field(hud, "DisplayedClock") + " / " + Field(hud, "DisplayedDayState");
        }

        return minutes + " game minutes (cycle observed " + observed + ", HUD " + label + ")";
    }

    private static string Field(MonoBehaviour target, string name)
    {
        var p = target.GetType().GetProperty(name);
        if (p != null)
        {
            object v = p.GetValue(target);
            if (v != null) return v.ToString();
        }
        var f = target.GetType().GetField(name);
        if (f != null)
        {
            object v = f.GetValue(target);
            if (v != null) return v.ToString();
        }
        return "<absent>";
    }
}
