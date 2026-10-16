using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.UI;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

// Editor-only targeted driver. Calls the SAME NightSilhouette coroutine and sampler as full acceptance.
// No scene, prefab, material, clock implementation or acceptance threshold is edited by this driver.
[InitializeOnLoad]
public static class Phase4NightTargetTools
{
    private const string Key = "JuegoTI.Phase4.NightTarget";
    private const string Evidence = ".Aura/Automation/Phase4Run14Target";
    private const string Forest = "Assets/Scenes/Level01_CursedForest.unity";
    private const string Ruins = "Assets/Scenes/Level02_CorruptedRuins.unity";
    private static readonly Stack<IEnumerator> Steps = new Stack<IEnumerator>();
    private static readonly List<string> Errors = new List<string>();
    private static Func<bool> pending;
    private static EnemyController enemy;
    private static NavMeshAgent agent;
    private static double deadline;
    private static string sampleId;
    private static bool active;

    static Phase4NightTargetTools() { EditorApplication.playModeStateChanged += StateChanged; }

    public static string Arm()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Arm in Edit Mode.");
        EditorSceneManager.OpenScene(Forest, OpenSceneMode.Single);
        if (SceneManager.GetActiveScene().isDirty) throw new InvalidOperationException("Unexpected dirty protected scene.");
        if (!EditorSceneManager.SaveScene(SceneManager.GetActiveScene())) throw new InvalidOperationException("Scene save failed.");
        Directory.CreateDirectory(Evidence);
        SessionState.SetBool(Key + ".Armed", true);
        return SetStatus("ARMED target: enter Play Mode; original material will be sampled before any change.");
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void FreezeBoot()
    {
        if (!SessionState.GetBool(Key + ".Armed", false)) return;
        foreach (DayNightCycle cycle in UnityEngine.Object.FindObjectsByType<DayNightCycle>(FindObjectsSortMode.None))
            cycle.SetClockSuspended(true);
    }

    private static void StateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) { Stop(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key + ".Armed", false)) return;
        SessionState.SetBool(Key + ".Armed", false);
        Errors.Clear(); Steps.Clear(); pending = null; active = true;
        Application.logMessageReceived += Log;
        EditorApplication.update += Tick;
        deadline = EditorApplication.timeSinceStartup + 240;
        Steps.Push(Prepare());
        SetStatus("RUNNING targeted night setup");
    }

    private static object Call(string name, params object[] args)
    {
        return typeof(Phase4ValidationTools).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args);
    }

    private static IEnumerator Prepare()
    {
        yield return Wait(.3);
        GameSession session = GameSession.Instance;
        if (session == null) throw new InvalidOperationException("No session.");
        SceneManager.LoadSceneAsync(Ruins, LoadSceneMode.Single);
        yield return new Func<bool>(() => SceneManager.GetActiveScene().path == Ruins);
        yield return Wait(.3);
        DayNightCycle cycle = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>();
        cycle.SetClockSuspended(true);
        session.AdvanceToAtLeast(1260d);
        cycle.RefreshPresentation();
        if (session.CurrentTime != 1260d || cycle.VisualStateName != "Night") throw new InvalidOperationException("Not exactly 21:00 Night.");
        Call("Bind");
        foreach (FpsPlayerController item in UnityEngine.Object.FindObjectsByType<FpsPlayerController>(FindObjectsSortMode.None)) item.enabled = false;
        foreach (FpsInput item in UnityEngine.Object.FindObjectsByType<FpsInput>(FindObjectsSortMode.None)) item.enabled = false;
        enemy = UnityEngine.Object.FindFirstObjectByType<EnemyController>();
        agent = enemy.GetComponent<NavMeshAgent>();
        double end = Time.timeAsDouble + 35;
        yield return new Func<bool>(() => enemy.DistanceToTarget <= 2.9f || Time.timeAsDouble > end);
        if (enemy.DistanceToTarget > 2.9f) throw new InvalidOperationException("Enemy did not approach targeted sample pose.");
        enemy.enabled = false;
        agent.isStopped = true;
        Call("LookAt", enemy.transform.position + Vector3.up * enemy.Configuration.TargetAimHeight);
        FpsPlayerController player = UnityEngine.Object.FindFirstObjectByType<FpsPlayerController>();
        Transform cameraRoot = (Transform)typeof(FpsPlayerController).GetField("cameraRoot", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(player);
        cameraRoot.localRotation = Quaternion.Euler(player.Pitch, 0f, 0f);
        yield return Wait(.25);
        yield return Measure("Baseline_HudFree");
    }

    public static string Sample(string id)
    {
        if (!active || !EditorApplication.isPlaying || Steps.Count > 0 || pending != null) throw new InvalidOperationException("Target not ready.");
        deadline = EditorApplication.timeSinceStartup + 120;
        Steps.Push(Measure(id));
        return SetStatus("RUNNING " + id);
    }

    private static IEnumerator Measure(string id)
    {
        sampleId = id;
        string report = null, failure = null;
        string shot = "Run14_" + id + ".png";
        Vector3 before = enemy.transform.position;
        Quaternion view = Camera.main.transform.rotation;
        yield return (IEnumerator)Call("NightSilhouette", "Level02_CorruptedRuins", shot,
            new Action<string, string>((r, f) => { report = r; failure = f; }));
        if (enemy.transform.position != before || Camera.main.transform.rotation != view) throw new InvalidOperationException("Sample pose moved.");
        GameHud hud = UnityEngine.Object.FindFirstObjectByType<GameHud>();
        bool restored = hud.GetComponentsInChildren<Canvas>(true).All(c => c.enabled);
        string text = (failure == null ? "PASS: " + report : "FAIL: " + failure) +
            "\nClock: " + GameSession.Instance.CurrentTime.ToString("R") +
            "; enemy position " + before.ToString("F6") + "; camera " + Camera.main.transform.position.ToString("F6") +
            "; view " + view.ToString("F6") + "; distance " + enemy.DistanceToTarget.ToString("F6") +
            "; HUD restored " + restored + "; runtime errors " + Errors.Count +
            "\n" + string.Join("\n", Errors);
        File.WriteAllText(Evidence + "/" + id + ".txt", text);
        SetStatus("READY " + id + "\n" + text);
    }

    private static void Tick()
    {
        if (!active || !EditorApplication.isPlaying) return;
        try
        {
            if (Steps.Count == 0 && pending == null) return;
            if (EditorApplication.timeSinceStartup > deadline) throw new InvalidOperationException("Target timeout.");
            if (pending != null) { if (!pending()) return; pending = null; }
            if (Steps.Count == 0) return;
            IEnumerator step = Steps.Peek();
            if (!step.MoveNext()) { Steps.Pop(); return; }
            if (step.Current is IEnumerator nested) Steps.Push(nested);
            else if (step.Current is Func<bool> condition) pending = condition;
        }
        catch (Exception e)
        {
            SetStatus("ERROR targeted " + sampleId + ": " + e);
            Stop();
        }
    }

    private static Func<bool> Wait(double seconds) { double end = Time.timeAsDouble + seconds; return () => Time.timeAsDouble >= end; }
    private static string SetStatus(string text)
    {
        SessionState.SetString(Key + ".Result", text);
        Directory.CreateDirectory(Evidence);
        File.WriteAllText(Evidence + "/Progress.txt", text);
        return text;
    }
    public static string Result() { return SessionState.GetString(Key + ".Result", "Not run."); }
    private static void Log(string text, string trace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) Errors.Add(text);
    }
    public static void Stop()
    {
        EditorApplication.update -= Tick;
        Application.logMessageReceived -= Log;
        while (Steps.Count > 0) (Steps.Pop() as IDisposable)?.Dispose();
        pending = null;
        if (active) Call("Cleanup");
        active = false;
    }
}
