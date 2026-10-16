using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

// Temporary runtime-only driver used to capture the Level 01 Day and Sunset enemy-material frames.
// Every entry point refuses to run outside Play Mode, so it can never modify a scene asset:
// all of its changes live on runtime objects and are discarded when Play Mode ends.
public static class Phase4SunsetRetake
{
    private const string OutDir = ".Aura/Automation/Phase4Screenshots/";
    private const string PrefabPath = "Assets/Game/Prefabs/Enemies/BasicEnemy.prefab";
    private const string ProbeName = "SunsetRegressionProbe";
    private static GameObject probe;

    private static string Guard()
    {
        return EditorApplication.isPlaying
            ? null
            : "ERROR: not in Play Mode; refusing to run (this driver is runtime-only).";
    }

    // Freezes the hostile test enemy and the player weapon, then spawns a frozen probe enemy
    // ~4.5 m in front of the gameplay camera. Freezing them is what keeps the player alive
    // across the capture round trips and keeps the probe from being shot.
    public static string Setup()
    {
        string bad = Guard();
        if (bad != null) return bad;

        var sb = new StringBuilder();

        int controllers = 0, agents = 0;
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb == null) continue;
            string n = mb.GetType().Name;
            if (n == "EnemyController")
            {
                mb.enabled = false;
                controllers++;
                var agent = mb.GetComponent("NavMeshAgent") as Behaviour;
                if (agent != null) { agent.enabled = false; agents++; }
            }
            else if (n == "HitscanWeapon")
            {
                mb.enabled = false;
            }
        }
        sb.AppendLine("EnemyController disabled: " + controllers + ", NavMeshAgent disabled: " + agents);
        sb.AppendLine("player weapon disabled so stray input cannot kill the probe");

        var health = Find("PlayerHealth");
        sb.AppendLine("player: " + (health != null ? PlayerState(health) : "MISSING"));
        sb.AppendLine("clock: " + Minutes(Find("GameSession")));

        var cam = Camera.main;
        if (cam == null)
        {
            foreach (Camera c in Camera.allCameras)
            {
                if (c != null && c.isActiveAndEnabled) { cam = c; break; }
            }
        }
        if (cam == null) return sb.AppendLine("ERROR: no active camera").ToString();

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

        DestroyProbes();
        probe = Object.Instantiate(prefab, spot, Quaternion.LookRotation(new Vector3(origin.x - spot.x, 0f, origin.z - spot.z)));
        probe.name = ProbeName;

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

    // Moves the global clock forward to the requested absolute minute and suspends it there.
    public static string Hold(double minutes)
    {
        string bad = Guard();
        if (bad != null) return bad;

        var sb = new StringBuilder();
        var session = Find("GameSession");
        if (session == null) return "ERROR: GameSession missing";
        var cycle = Find("DayNightCycle");
        var hud = Find("GameHud");

        sb.AppendLine("clock before: " + Minutes(session));

        var advance = session.GetType().GetMethod("AdvanceToAtLeast");
        if (advance == null) return sb.AppendLine("ERROR: AdvanceToAtLeast missing").ToString();
        sb.AppendLine("AdvanceToAtLeast(" + minutes + "): " + advance.Invoke(session, new object[] { minutes }));

        if (cycle != null)
        {
            var suspend = cycle.GetType().GetMethod("SetClockSuspended");
            if (suspend != null) { suspend.Invoke(cycle, new object[] { true }); sb.AppendLine("clock suspended: true"); }
            else sb.AppendLine("WARNING: SetClockSuspended missing");
        }

        RefreshHud(hud);

        sb.AppendLine("clock after: " + Minutes(session) + " (cycle observed " + Prop(cycle, "ObservedTime") +
                      ", HUD " + Prop(hud, "DisplayedClock") + " / " + Prop(hud, "DisplayedDayState") + ")");
        return sb.ToString();
    }

    public static string Capture(string fileName)
    {
        string bad = Guard();
        if (bad != null) return bad;

        var session = Find("GameSession");
        var cycle = Find("DayNightCycle");
        var hud = Find("GameHud");
        RefreshHud(hud);

        string path = OutDir + fileName;
        ScreenCapture.CaptureScreenshot(path);
        return "requested " + path +
               "\nclock at capture: " + Minutes(session) + " (cycle observed " + Prop(cycle, "ObservedTime") +
               ", HUD " + Prop(hud, "DisplayedClock") + " / " + Prop(hud, "DisplayedDayState") + ")" +
               "\nplayer: " + PlayerState(Find("PlayerHealth")) +
               "\nprobe alive: " + CountProbes() + " (last spawned at " +
               (probe != null ? probe.transform.position.ToString("F3") : "<none>") + ")";
    }

    public static string Finish()
    {
        string bad = Guard();
        if (bad != null) return bad;

        int alive = CountProbes();
        DestroyProbes();
        probe = null;
        return "probes destroyed; probe instances before cleanup: " + alive;
    }

    private static void RefreshHud(MonoBehaviour hud)
    {
        if (hud == null) return;
        var refresh = hud.GetType().GetMethod("RefreshClock");
        if (refresh != null) refresh.Invoke(hud, null);
    }

    private static int CountProbes()
    {
        int n = 0;
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
        {
            if (go != null && go.name == ProbeName) n++;
        }
        return n;
    }

    private static void DestroyProbes()
    {
        foreach (var go in Object.FindObjectsByType<GameObject>(FindObjectsSortMode.None))
        {
            if (go != null && go.name == ProbeName) Object.Destroy(go);
        }
        Object.Destroy(probe);
    }

    private static MonoBehaviour Find(string typeName)
    {
        foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == typeName) return mb;
        }
        return null;
    }

    private static string Minutes(MonoBehaviour session)
    {
        return session == null ? "<no session>" : Prop(session, "CurrentTime") + " game minutes";
    }

    private static string PlayerState(MonoBehaviour health)
    {
        if (health == null) return "MISSING";
        var sb = new StringBuilder();
        foreach (var p in health.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0) continue;
            object v;
            try { v = p.GetValue(health); } catch { continue; }
            if (v is int || v is float || v is double || v is bool)
                sb.Append(p.Name).Append('=').Append(v).Append(' ');
        }
        return sb.ToString().Trim();
    }

    private static string Prop(MonoBehaviour target, string name)
    {
        if (target == null) return "<none>";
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
