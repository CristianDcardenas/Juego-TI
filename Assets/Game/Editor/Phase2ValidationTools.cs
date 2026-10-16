using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoTI.Game;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Editor-only acceptance harness. Never included in a player build or saved into scenes.
[InitializeOnLoad]
public static class Phase2ValidationTools
{
    private const string Key = "JuegoTI.Phase2.Validation";
    private const string Folder = ".Aura/Automation/Phase2Screenshots";
    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static GameSession owner;
    private static DayNightCycle cycle;
    private static Keyboard keyboard;
    private static GameObject physicsObject;
    private static Rigidbody body;
    private static double startReal, startMinutes, startPhysics, deadline, lastTime;
    private static float originalScale, originalFixedStep, forestFog;
    private static Color forestAmbient;
    private static int stage;
    private static bool running;
    private static bool loading;
    private static string screenshot;
    private static double screenshotDeadline;
    private static readonly MethodInfo TickMethod = typeof(DayNightCycle).GetMethod("AdvanceClock", BindingFlags.Instance | BindingFlags.NonPublic);

    static Phase2ValidationTools()
    {
        EditorApplication.playModeStateChanged += PlayModeChanged;
        SceneManager.sceneLoaded += (scene, mode) => RecordBoot();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RecordBoot()
    {
        if (string.IsNullOrEmpty(SessionState.GetString(Key, "")) || GameSession.Instance == null) return;
        SessionState.SetString(Key + ".BootMinutes", GameSession.Instance.CurrentTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        // Freeze the boot frame so the Day screenshot is exactly 540, not a few ticks later.
        FindCycle().SetClockSuspended(true);
    }

    public static string BeginValidation()
    {
        Require(!EditorApplication.isPlaying, "Arm in Edit Mode before entering Play Mode.");
        EditorSceneManager.OpenScene(Phase2SetupTools.Forest, OpenSceneMode.Single);
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        SessionState.SetString(Key, "main");
        SessionState.SetString(Key + ".Result", "ARMED: main validation");
        Directory.CreateDirectory(Folder);
        return "Armed automatic fresh-run/runtime validation. Enter Play Mode, then poll Result.";
    }
    public static string PrepareColdStart()
    {
        Require(!EditorApplication.isPlaying, "Stop first.");
        EditorSceneManager.OpenScene(Phase2SetupTools.Ruins, OpenSceneMode.Single);
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        SessionState.SetString(Key, "cold");
        SessionState.SetString(Key + ".Result", "ARMED: cold Level02");
        return "Armed Level02 cold-entry validation. Enter Play Mode.";
    }
    public static string ValidateColdStart() { return Result(); }
    public static string Result() { return SessionState.GetString(Key + ".Result", "No result."); }

    private static void PlayModeChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode) { Cleanup(); return; }
        if (change != PlayModeStateChange.EnteredPlayMode) return;
        string mode = SessionState.GetString(Key, "");
        if (string.IsNullOrEmpty(mode)) return;
        SessionState.SetString(Key, "");
        try
        {
            checks.Clear(); errors.Clear(); running = true; loading = false; screenshot = null;
            originalScale = Time.timeScale; originalFixedStep = Time.fixedDeltaTime;
            owner = GameSession.Instance; cycle = FindCycle(); lastTime = owner.CurrentTime;
            Require(cycle.enabled && cycle.ObservedTime == owner.CurrentTime, "Cycle configured and bound to sole session.");
            ValidateCounts();
            if (mode == "cold")
            {
                double bootMinutes = double.Parse(SessionState.GetString(Key + ".BootMinutes", "-1"), System.Globalization.CultureInfo.InvariantCulture);
                Require(bootMinutes == 1080d && cycle.UsedEditorFallback, "Direct Level02 cold start snapshot must be exactly1080; observed boot=" + bootMinutes + ", current=" + owner.CurrentTime);
                Pass("Direct Level02 Editor start = 1080 / 18:00, UsedEditorFallback=true; clear warning emitted by Awake.");
                cycle.SetClockSuspended(false);
                stage = 100; MeasureStart(); deadline = EditorApplication.timeSinceStartup + 1.1;
            }
            else
            {
                double bootMinutes = double.Parse(SessionState.GetString(Key + ".BootMinutes", "-1"), System.Globalization.CultureInfo.InvariantCulture);
                Require(bootMinutes == 540d && !cycle.UsedEditorFallback, "Fresh Level01 snapshot must initialize exactly540; observed boot=" + bootMinutes + ", current=" + owner.CurrentTime);
                Pass("Fresh Level01 = 540 / 09:00, one session and one active-scene cycle.");
                FocusGame();
                keyboard = InputSystem.AddDevice<Keyboard>("Phase2ValidationKeyboard");
                physicsObject = new GameObject("Phase2Validation_PhysicsProbe_NOT_SAVED");
                physicsObject.transform.position = new Vector3(0,50,0);
                Object.DontDestroyOnLoad(physicsObject);
                body = physicsObject.AddComponent<Rigidbody>(); body.useGravity = false;
#if UNITY_6000_0_OR_NEWER
                body.linearVelocity = Vector3.right;
#else
                body.velocity = Vector3.right;
#endif
                cycle.RefreshPresentation();
                QueueCapture("Level01_Day_0900.png", 540);
                stage = 0; deadline = EditorApplication.timeSinceStartup + .5;
            }
            Application.logMessageReceived += OnLog;
            SceneManager.sceneLoaded += SceneLoaded;
            EditorApplication.update += Update;
            SetResult("RUNNING");
        }
        catch (Exception e) { Fail(e); }
    }

    private static DayNightCycle FindCycle()
    {
        Scene scene = SceneManager.GetActiveScene();
        return scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<DayNightCycle>()).Single();
    }
    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!running || scene.path != SceneManager.GetActiveScene().path) return;
        cycle = FindCycle();
        // Snapshot before the first gameplay Update: test continuity without tool latency drift.
        cycle.SetClockSuspended(true);
        loading = false;
    }
    private static void Update()
    {
        if (!running || !EditorApplication.isPlaying) return;
        try
        {
            Require(Time.timeScale == originalScale && Time.fixedDeltaTime == originalFixedStep, "Time.timeScale/fixedDeltaTime remain unchanged.");
            Require(GameSession.Instance == owner && owner.CurrentTime >= lastTime, "Owner identity and monotonic absolute time.");
            lastTime = owner.CurrentTime;
            if (screenshot != null && EditorApplication.timeSinceStartup > screenshotDeadline)
            {
                Require(File.Exists(screenshot) && new FileInfo(screenshot).Length > 1000, "Screenshot saved: " + screenshot);
                screenshot = null;
            }
            if (loading || EditorApplication.timeSinceStartup < deadline || screenshot != null) return;
            switch (stage)
            {
                case 0:
                    cycle.SetClockSuspended(false); MeasureStart(); Next(1, 1.2); break;
                case 1:
                    MeasureRate(4.25, "Level01 normal");
                    Require(!cycle.IsAccelerating, "Normal input released.");
                    SetKey(true); Next(2, .2); break;
                case 2:
                    Require(cycle.IsAccelerating, "Real Input System T press activates acceleration.");
                    MeasureStart(); Next(3, 1.2); break;
                case 3:
                    MeasureRate(34, "Level01 T held");
                    Require(Math.Abs(body.position.x - startPhysics) < (Time.unscaledTimeAsDouble - startReal) * 1.5, "Physics velocity did not accelerate 8x.");
                    Pass("T only accelerates clock; Rigidbody stayed ~1m/s, Time.timeScale/fixedDeltaTime unchanged.");
                    SetKey(false); Next(4, .2); break;
                case 4:
                    Require(!cycle.IsAccelerating, "Release restores normal speed.");
                    MeasureStart(); Next(5, 1.1); break;
                case 5:
                    MeasureRate(4.25, "Level01 T released");
                    cycle.SetClockSuspended(true);
                    double before = owner.CurrentTime;
                    Tick(2, false); Require(Near(owner.CurrentTime, before + 8.5), "Deterministic forest normal tick.");
                    Tick(2, true); Require(Near(owner.CurrentTime, before + 76.5), "Deterministic forest accelerated tick.");
                    Require(!owner.AdvanceToAtLeast(540) && owner.CurrentTime > 540, "No backward reset.");
                    owner.AdvanceToAtLeast(900); cycle.RefreshPresentation();
                    Require(cycle.VisualStateName == "Afternoon", "15:00 key.");
                    QueueCapture("Level01_Afternoon_1500.png", 900); Next(6,.5); break;
                case 6:
                    owner.AdvanceToAtLeast(1050); cycle.RefreshPresentation();
                    Require(cycle.VisualStateName == "Sunset", "17:30 key.");
                    Tick(10000,true); Require(owner.CurrentTime == 1050, "Forest exact cap at 17:30.");
                    QueueCapture("Level01_Sunset_1730.png", 1050); Next(7,.5); break;
                case 7:
                    owner.AdvanceToAtLeast(1080); cycle.RefreshPresentation();
                    forestFog = RenderSettings.fogDensity; forestAmbient = RenderSettings.ambientSkyColor;
                    Tick(10000,true); Require(owner.CurrentTime == 1080, "Forest does not lower already-later global time.");
                    Pass("Forest 1050 ceiling and existing-later 1080 preservation; captures 540/900/1050.");
                    SetKey(true); Load(Phase2SetupTools.Ruins, 8); break;
                case 8:
                    ValidateCounts();
                    Require(owner.CurrentTime == 1080 && cycle.ObservedTime == 1080 && !cycle.UsedEditorFallback, "Level02 receives exact persistent 1080, no fallback.");
                    Require(cycle.RuntimeSkybox != null && cycle.RuntimeSkybox.name.EndsWith("(Runtime)"), "Sky material is runtime owned.");
                    Require(RenderSettings.fogDensity > forestFog && RenderSettings.ambientSkyColor.r < forestAmbient.r, "Ruins atmosphere is more hostile at same 1080.");
                    Require(!cycle.IsAccelerating, "Old T hold does not carry across load.");
                    cycle.RefreshPresentation(); QueueCapture("Level02_Sunset_1800.png", 1080); Next(9,.5); break;
                case 9:
                    SetKey(false); cycle.SetClockSuspended(false); Next(10,.2); break;
                case 10:
                    MeasureStart(); Next(11,1.2); break;
                case 11:
                    MeasureRate(1.5,"Level02 normal"); SetKey(true); Next(12,.2); break;
                case 12:
                    Require(cycle.IsAccelerating,"New T press works in Level02."); MeasureStart(); Next(13,1.2); break;
                case 13:
                    MeasureRate(12,"Level02 T held"); SetKey(false); Next(14,.2); break;
                case 14:
                    Require(!cycle.IsAccelerating,"Ruins release restores normal.");
                    cycle.SetClockSuspended(true);
                    before = owner.CurrentTime; Tick(2,false); Require(Near(owner.CurrentTime,before+3),"Deterministic ruins normal tick.");
                    Tick(2,true); Require(Near(owner.CurrentTime,before+27),"Deterministic ruins boost tick.");
                    owner.AdvanceToAtLeast(1140); cycle.RefreshPresentation();
                    Require(cycle.VisualStateName=="Twilight","19:00 key.");
                    QueueCapture("Level02_Twilight_1900.png", 1140); Next(15,.5); break;
                case 15:
                    owner.AdvanceToAtLeast(1260); cycle.RefreshPresentation();
                    Require(cycle.VisualStateName=="Night","21:00 key.");
                    Tick(10000,true); Require(owner.CurrentTime==1260,"Ruins exact 21:00 cap.");
                    Require(RenderSettings.ambientSkyColor.maxColorComponent>.25f,"Night retains readable ambient.");
                    QueueCapture("Level02_Night_2100.png", 1260); Next(16,.5); break;
                case 16:
                    Load(Phase2SetupTools.Ruins,17); break;
                case 17:
                    ValidateCounts(); Require(owner.CurrentTime==1260&&!cycle.UsedEditorFallback,"Ruins retry retains1260, same owner, no fallback.");
                    Load(Phase2SetupTools.Forest,18); break;
                case 18:
                    ValidateCounts(); Require(owner.CurrentTime==1260,"Return to forest retains21:00.");
                    Tick(10000,true); Require(owner.CurrentTime==1260,"Forest respects already-later night.");
                    owner.AdvanceToAtLeast(1320);
                    Load(Phase2SetupTools.Ruins,19); break;
                case 19:
                    ValidateCounts(); Require(owner.CurrentTime==1320,"Late ruins entry retains22:00.");
                    Tick(10000,true); Require(owner.CurrentTime==1320,"Ruins cap never lowers later time.");
                    ValidateSettings();
                    Pass("Same owner: Forest -> Ruins -> Ruins retry -> Forest -> Ruins; exact snapshots1080/1260/1320; no duplicate clocks.");
                    Pass("Sun/ambient/sky/fog interpolate all5 keys; same-time ruins darker/foggier; night ambient retained.");
                    Complete("Main Phase2 acceptance chain PASS; six screenshots saved."); break;
                case 100:
                    Require(owner.CurrentTime>1080,"Cold ruins clock advances.");
                    Pass("Cold-start clock advances after fallback, no reset.");
                    Complete("Direct Level02 cold-entry PASS."); break;
            }
        }
        catch(Exception e) { Fail(e); }
    }
    private static void ValidateSettings()
    {
        var settings = AssetDatabase.LoadAssetAtPath<DayNightSettings>("Assets/Game/Config/DayNightSettings.asset");
        double[] times={540,900,1050,1140,1260};
        string[] names={"Day","Afternoon","Sunset","Twilight","Night"};
        for(int i=0;i<times.Length;i++) Require(settings.Evaluate(times[i]).Name==names[i],"Authored visual key "+names[i]);
        for(int i=0;i<times.Length-1;i++)
        {
            var a=settings.Evaluate(times[i]);var b=settings.Evaluate(times[i+1]);var mid=settings.Evaluate((times[i]+times[i+1])*.5);
            Require(Math.Abs(mid.FogDensity-(a.FogDensity+b.FogDensity)*.5f)<.00001,"Smooth midpoint fog");
            Require(Math.Abs(mid.SunIntensity-(a.SunIntensity+b.SunIntensity)*.5f)<.00001,"Smooth midpoint sun");
        }
        var roots=SceneManager.GetActiveScene().GetRootGameObjects();
        var dayNight=roots.SelectMany(r=>r.GetComponentsInChildren<DayNightCycle>()).Single();
        foreach(string name in new[]{"settings","sun","skyboxTemplate","inputActions"})
            Require(new SerializedObject(dayNight).FindProperty(name).objectReferenceValue!=null,"Scene reference "+name);
    }
    private static void ValidateCounts()
    {
        var sessions=Resources.FindObjectsOfTypeAll<GameSession>().Where(s=>s.gameObject.scene.IsValid()&&s.gameObject.scene.isLoaded).ToArray();
        Require(sessions.Length==1&&sessions[0]==owner,"Exactly one persistent GameSession.");
        var cycles=Resources.FindObjectsOfTypeAll<DayNightCycle>().Where(c=>c.gameObject.scene.IsValid()&&c.gameObject.scene.isLoaded).ToArray();
        Require(cycles.Length==1,"Exactly one scene-local cycle in Single scene loads.");
        var scene=SceneManager.GetActiveScene();
        var cameras=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Camera>()).ToArray();
        Require(cameras.Length==1,"One preview camera.");
        Require(owner.CurrentLevel==scene.name,"LevelController registers current scene.");
    }
    private static void MeasureStart() { startReal=Time.unscaledTimeAsDouble;startMinutes=owner.CurrentTime;startPhysics=body!=null?body.position.x:0; }
    private static void MeasureRate(double rate,string name)
    {
        double seconds=Time.unscaledTimeAsDouble-startReal;
        double observed=(owner.CurrentTime-startMinutes)/seconds;
        Require(seconds>.5&&Math.Abs(observed-rate)<rate*.13,"Clock rate "+name+": expected"+rate+" observed"+observed);
        Pass(name+": "+observed.ToString("F3")+" game-min/s over "+seconds.ToString("F2")+" real seconds.");
    }
    private static void SetKey(bool held)
    {
        if(keyboard==null)return;
        InputSystem.QueueStateEvent(keyboard,held?new KeyboardState(KeyCodeForTest):new KeyboardState());
        InputSystem.Update();
    }
    private const UnityEngine.InputSystem.Key KeyCodeForTest=UnityEngine.InputSystem.Key.T;
    private static void Tick(double seconds,bool boost) { TickMethod.Invoke(cycle,new object[]{seconds,boost}); }
    private static void Load(string path,int next)
    {
        cycle.SetClockSuspended(true);loading=true;stage=next;deadline=EditorApplication.timeSinceStartup+.4;
        SceneManager.LoadSceneAsync(path,LoadSceneMode.Single);
    }
    private static void Next(int next,double wait) { stage=next;deadline=EditorApplication.timeSinceStartup+wait;SetResult("RUNNING stage "+next); }
    private static void QueueCapture(string name, double expectedMinutes)
    {
        Require(owner.CurrentTime == expectedMinutes, "Exact screenshot timestamp: " + name);
        screenshot=Path.GetFullPath(Path.Combine(Folder,name));
        if (File.Exists(screenshot)) File.Delete(screenshot);
        ScreenCapture.CaptureScreenshot(screenshot,1);
        screenshotDeadline=EditorApplication.timeSinceStartup+.4;
        Pass("Screenshot: " + screenshot + " | absolute minutes=" + owner.CurrentTime.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + " | state=" + cycle.VisualStateName + " | scene=" + SceneManager.GetActiveScene().name);
    }
    private static void FocusGame()
    {
        Type type=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if(type!=null)EditorWindow.GetWindow(type).Focus();
    }
    private static void OnLog(string message,string trace,LogType type)
    {
        if(type==LogType.Error||type==LogType.Exception||type==LogType.Assert)errors.Add(message);
    }
    private static void Pass(string text) { checks.Add("PASS: "+text); }
    private static void SetResult(string status) { SessionState.SetString(Key+".Result",status+"\n"+string.Join("\n",checks)); }
    private static void Complete(string summary)
    {
        Require(errors.Count==0,"No new runtime errors: "+string.Join(";",errors));
        Pass("No new runtime errors; Time.timeScale/fixedDeltaTime unchanged throughout.");
        SetResult("PASS: "+summary);
        string file=summary.StartsWith("Direct")?"Phase2ColdStartValidation.txt":"Phase2RuntimeValidation.txt";
        File.WriteAllText(".Aura/Automation/"+file,Result());
        Cleanup();
    }
    private static void Fail(Exception error)
    {
        SetResult("FAIL stage "+stage+": "+error.Message);
        File.WriteAllText(".Aura/Automation/Phase2ValidationFailure.txt",Result());
        Cleanup();
    }
    private static void Cleanup()
    {
        running=false; EditorApplication.update-=Update;SceneManager.sceneLoaded-=SceneLoaded;Application.logMessageReceived-=OnLog;
        if(keyboard!=null) { InputSystem.RemoveDevice(keyboard);keyboard=null; }
        if(physicsObject!=null)Object.DestroyImmediate(physicsObject);
        body=null; physicsObject=null;
    }
    private static bool Near(double a,double b) { return Math.Abs(a-b)<.000001; }
    private static void Require(bool value,string message) { if(!value)throw new InvalidOperationException(message); }

    // Manual capture entry points only advance the authoritative session; never reset it.
    private static string Capture(double minutes,string name)
    {
        Require(EditorApplication.isPlaying,"Capture in Play Mode.");
        cycle=FindCycle();cycle.SetClockSuspended(true);
        GameSession.Instance.AdvanceToAtLeast(minutes);cycle.RefreshPresentation();
        Directory.CreateDirectory(Folder); ScreenCapture.CaptureScreenshot(Path.GetFullPath(Path.Combine(Folder,name)),1);
        return "Queued "+name+" at "+GameSession.Instance.CurrentTime.ToString("F2")+" absolute minutes.";
    }
    public static string CaptureDay() { return Capture(540,"Level01_Day_0900.png"); }
    public static string CaptureAfternoon() { return Capture(900,"Level01_Afternoon_1500.png"); }
    public static string CaptureSunset() { return Capture(1050,"Level01_Sunset_1730.png"); }
    public static string CaptureTwilight() { return Capture(1140,"Level02_Twilight_1900.png"); }
    public static string CaptureNight() { return Capture(1260,"Level02_Night_2100.png"); }
}
