using System;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Runtime-only visual-regression fixture for the final Phase4 material. No asset or scene write.
public static class Phase4Run15Visuals
{
    private const string Folder = ".Aura/Automation/Phase4Screenshots/";
    public static string OpenForest()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop before opening saved Level01.");
        EditorSceneManager.OpenScene("Assets/Scenes/Level01_CursedForest.unity", OpenSceneMode.Single);
        if (SceneManager.GetActiveScene().isDirty) throw new InvalidOperationException("Unexpected dirty scene.");
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        return "Saved unchanged Level01 for visual-regression Play session.";
    }
    private static MonoBehaviour Find(string type)
    {
        foreach (MonoBehaviour item in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            if (item.GetType().Name == type) return item;
        throw new InvalidOperationException("Missing " + type);
    }
    public static string PrepareDay()
    {
        MonoBehaviour cycle = Find("DayNightCycle");
        cycle.GetType().GetMethod("SetClockSuspended").Invoke(cycle, new object[] { true });
        MonoBehaviour player = Find("FpsPlayerController");
        player.enabled = false;
        Find("FpsInput").enabled = false;
        foreach (MonoBehaviour item in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (item.GetType().Name != "EnemyController") continue;
            item.enabled = false;
            Behaviour nav = item.GetComponent("NavMeshAgent") as Behaviour;
            if (nav != null) nav.enabled = false;
            foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>()) renderer.enabled = false;
        }
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Prefabs/Enemies/BasicEnemy.prefab");
        Vector3 forward = Camera.main.transform.forward; forward.y = 0f; forward.Normalize();
        Vector3 spot = Camera.main.transform.position + forward * 4.5f;
        RaycastHit ground;
        if (!Physics.Raycast(spot + Vector3.up * 3f, Vector3.down, out ground, 30f)) throw new InvalidOperationException("No ground for visual probe.");
        spot.y = ground.point.y;
        GameObject probe = UnityEngine.Object.Instantiate(prefab, spot, Quaternion.LookRotation(-forward));
        probe.name = "Run15VisualRegressionProbe";
        foreach (Behaviour item in probe.GetComponentsInChildren<Behaviour>())
            if (item.GetType().Name == "EnemyController" || item.GetType().Name == "NavMeshAgent") item.enabled = false;
        return Status();
    }
    public static string Sunset()
    {
        MonoBehaviour session = Find("GameSession");
        session.GetType().GetMethod("AdvanceToAtLeast").Invoke(session, new object[] { 1050d });
        MonoBehaviour cycle = Find("DayNightCycle");
        cycle.GetType().GetMethod("SetClockSuspended").Invoke(cycle, new object[] { true });
        cycle.GetType().GetMethod("RefreshPresentation").Invoke(cycle, null);
        MonoBehaviour hud = Find("GameHud");
        hud.GetType().GetMethod("RefreshClock").Invoke(hud, null);
        return Status();
    }
    public static string CaptureDay() { return Capture("Run15_Level01_Day_Enemy_Material.png"); }
    public static string CaptureSunset() { return Capture("Run15_Level01_Sunset_Enemy_Material.png"); }
    private static string Capture(string name)
    {
        string status = Status();
        ScreenCapture.CaptureScreenshot(Folder + name);
        File.WriteAllText(Folder + name + ".txt", status);
        return "Requested " + Folder + name + "\n" + status;
    }
    public static string Status()
    {
        MonoBehaviour session = Find("GameSession"), cycle = Find("DayNightCycle"), hud = Find("GameHud");
        hud.GetType().GetMethod("RefreshClock").Invoke(hud, null);
        Material body = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Materials/Enemy_GrayboxBody.mat");
        return "Scene " + SceneManager.GetActiveScene().path + "; minutes " + session.GetType().GetProperty("CurrentTime").GetValue(session) +
            "; state " + cycle.GetType().GetProperty("VisualStateName").GetValue(cycle) +
            "; HUD " + hud.GetType().GetProperty("DisplayedClock").GetValue(hud) +
            "; emission " + body.GetColor("_EmissionColor").ToString("F6") + "; albedo " + body.GetColor("_BaseColor").ToString("F6") +
            "; Screen " + Screen.width + "x" + Screen.height;
    }
    public static string Execute() { return Status(); }
}
