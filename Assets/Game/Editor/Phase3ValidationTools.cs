using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.Combat;
using JuegoTI.UI;
using JuegoTI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

// Native Editor-only Play Mode acceptance. No test objects are saved or included in builds.
[InitializeOnLoad]
public static class Phase3ValidationTools
{
    private const string SessionKey = "JuegoTI.Phase3.Validation";
    private const string Folder = ".Aura/Automation/Phase3Screenshots";
    private static readonly List<string> checks = new List<string>();
    private static readonly List<string> errors = new List<string>();
    private static readonly Stack<IEnumerator> stack = new Stack<IEnumerator>();
    private static readonly List<double> shotTimes = new List<double>();
    private static readonly List<GameObject> temporary = new List<GameObject>();
    private static readonly List<InputDevice> suppressedDevices = new List<InputDevice>();
    private static Keyboard keyboard;
    private static Mouse mouse;
    private static GameSession owner;
    private static FpsInput input;
    private static FpsPlayerController controller;
    private static PlayerHealth health;
    private static HitscanWeapon weapon;
    private static GameHud hud;
    private static DayNightCycle cycle;
    private static CharacterController body;
    private static Camera camera;
    private static Rigidbody physics;
    private static Func<bool> pending;
    private static bool running, muzzleSeen, impactSeen, expectControl = true, heldMouse, reassertKeys;
    private static Key[] heldKeys = new Key[0];
    private static Vector2 heldDelta;
    private static double lastMinutes, bootMinutes, loadedMinutes, timeout;
    private static float originalScale, originalFixed;
    private static int loads, deathsObserved;
    private static float walkNormal, walkBoost, sprintNormal, sprintBoost, jumpNormal, jumpBoost;
    private static double flightNormal, flightBoost, cadenceNormal, cadenceBoost;
    private static string activity;
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    static Phase3ValidationTools()
    {
        EditorApplication.playModeStateChanged += PlayModeChanged;
        SceneManager.sceneLoaded += SceneLoaded;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CaptureBoot()
    {
        if (!SessionState.GetBool(SessionKey + ".Armed", false) || GameSession.Instance == null) return;
        bootMinutes = GameSession.Instance.CurrentTime;
        Find<DayNightCycle>().SetClockSuspended(true);
    }
    public static string BeginValidation()
    {
        Require(!EditorApplication.isPlaying, "Arm in Edit Mode.");
        EditorSceneManager.OpenScene(Phase3SetupTools.Forest, OpenSceneMode.Single);
        Require(EditorSceneManager.SaveScene(SceneManager.GetActiveScene()), "Save integrated scene before Play Mode.");
        Directory.CreateDirectory(Folder);
        SessionState.SetBool(SessionKey + ".Armed", true);
        SessionState.SetString(SessionKey + ".Result", "ARMED: enter Play Mode; automatic tests take about 100 seconds.");
        return Result();
    }
    public static string Result() { return SessionState.GetString(SessionKey + ".Result", "No Phase3 run yet."); }
    private static void PlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode) { if (running) Interrupted(); else Cleanup(); return; }
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(SessionKey + ".Armed", false)) return;
        SessionState.SetBool(SessionKey + ".Armed", false);
        try
        {
            checks.Clear(); errors.Clear(); stack.Clear(); shotTimes.Clear(); temporary.Clear(); pending = null;
            running = true; activity = "boot"; loads = 0; originalScale = Time.timeScale; originalFixed = Time.fixedDeltaTime;
            owner = GameSession.Instance; Require(owner != null && bootMinutes == 540d, "Fresh Play initializes at 540 before the first tick; observed " + bootMinutes);
            lastMinutes = owner.CurrentTime;
            FocusGame();
            // Isolate injected events from real mouse movement/clicks while the Editor is being used.
            suppressedDevices.Clear();
            foreach (InputDevice device in InputSystem.devices.Where(d => d.enabled && (d is Keyboard || d is Mouse)).ToArray())
            { InputSystem.DisableDevice(device); suppressedDevices.Add(device); }
            keyboard = InputSystem.AddDevice<Keyboard>("Phase3ValidationKeyboard"); mouse = InputSystem.AddDevice<Mouse>("Phase3ValidationMouse");
            Bind();
            Application.logMessageReceived += OnLog;
            stack.Push(Main()); EditorApplication.update += Update;
            // Generous real-time guard: an unfocused or throttled Editor advances Play Mode more slowly
            // than 1:1, so the nominal 100s run can take far longer in wall-clock time.
            timeout = EditorApplication.timeSinceStartup + 600;
            SetResult("RUNNING: boot");
        }
        catch (Exception e) { Fail(e); }
    }
    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!running || scene != SceneManager.GetActiveScene()) return;
        loadedMinutes = GameSession.Instance.CurrentTime;
        loads++; Bind(); cycle.SetClockSuspended(true);
    }
    private static void Update()
    {
        if (!running || !EditorApplication.isPlaying) return;
        try
        {
            Require(EditorApplication.timeSinceStartup < timeout, "Validation timeout in " + activity);
            Require(Time.timeScale == originalScale && originalScale == 1f && Time.fixedDeltaTime == originalFixed, "timeScale/fixedDeltaTime unchanged.");
            Require(GameSession.Instance == owner && owner.CurrentTime >= lastMinutes, "One unchanged owner and monotonic clock."); lastMinutes = owner.CurrentTime;
            if (expectControl) RestoreControl();
            if (pending != null) { if (!pending()) return; pending = null; }
            if (stack.Count == 0) { Finish(); return; }
            IEnumerator top = stack.Peek();
            if (!top.MoveNext()) { stack.Pop(); return; }
            if (top.Current is IEnumerator nested) stack.Push(nested);
            else if (top.Current is Func<bool> condition) pending = condition;
        }
        catch (Exception e) { Fail(e); }
    }
    private static IEnumerator Main()
    {
        yield return Wait(.3); Counts(); CheckHud(540, "Day");
        Pass("Fresh Level01 boot = 540 / 09:00; scene-local Player, 100 health, one persistent GameSession.");
        yield return Capture("Level01_FPS_Day_0900.png", 540, "Day");
        cycle.SetClockSuspended(false);
        yield return ControlsAndCombat("Level01");
        cycle.SetClockSuspended(true); owner.AdvanceToAtLeast(1050); cycle.RefreshPresentation(); hud.RefreshClock();
        Teleport(Home()); yield return Wait(.2);
        yield return Capture("Level01_FPS_Sunset_1730.png", 1050, "Sunset");
        yield return JumpTrial(false, false); yield return SingleShotSmoke();
        yield return DeathRetry("Level01", "Level01_Death_HUD_1730.png");
        ClearTemporary(); SetKeys(); SetMouse(false); cycle.SetClockSuspended(true); owner.AdvanceToAtLeast(1080);
        int beforeLoad = loads; SceneManager.LoadSceneAsync(Phase3SetupTools.Ruins, LoadSceneMode.Single);
        yield return Until(() => loads > beforeLoad); yield return Wait(.25);
        Require(loadedMinutes == 1080 && GameSession.Instance == owner && !cycle.UsedEditorFallback, "Warm Level02 keeps existing 1080 and has no cold-start fallback.");
        Counts(); CheckHud(1080, "Sunset"); Pass("Level01 -> Level02 test-only scene load preserved the same session; no portal implemented.");
        cycle.SetClockSuspended(false);
        yield return ControlsAndCombat("Level02");
        cycle.SetClockSuspended(true); owner.AdvanceToAtLeast(1260); cycle.RefreshPresentation(); hud.RefreshClock();
        Teleport(Home()); yield return Wait(.2);
        yield return Capture("Level02_FPS_Night_2100.png", 1260, "Night");
        yield return JumpTrial(false, false); yield return SingleShotSmoke();
        yield return DeathRetry("Level02", "Level02_Death_HUD_2100.png");
        ClearTemporary(); SetKeys(); SetMouse(false); cycle.SetClockSuspended(false); Teleport(Home()); yield return Wait(.2);
        Counts(); CheckHud(1260, "Night");
        Require(errors.Count == 0, "No new runtime errors/exceptions: " + string.Join(" | ", errors));
        Pass("Completed both scenes plus Day/Sunset/Night smoke checks. All temporary targets/probes removed; no gameplay enemies or portals created.");
    }
    private static IEnumerator ControlsAndCombat(string label)
    {
        activity = label + " controls/collision/combat"; SetResult("RUNNING: " + activity); Counts();
        Require(input.CanControl && input.CursorCaptured && Cursor.lockState == CursorLockMode.Locked && !Cursor.visible, "Cursor locked and hidden for FPS.");
        Require(Math.Abs(body.height - 1.8f) < .001f && Math.Abs(body.radius - .35f) < .001f && Math.Abs(camera.transform.parent.localPosition.y - 1.65f) < .001f, "Human-scale capsule and camera.");
        Require(body.isGrounded && Mathf.Abs(body.transform.position.y) < .15f, "Grounded on arena ground.");
        var probe = new GameObject("Phase3_TEST_ONLY_PhysicsProbe"); temporary.Add(probe); probe.transform.position = new Vector3(0,50,0);
        physics = probe.AddComponent<Rigidbody>(); physics.useGravity = false;
#if UNITY_6000_0_OR_NEWER
        physics.linearVelocity = Vector3.right;
#else
        physics.velocity = Vector3.right;
#endif
        yield return SpeedTrial(Key.W, false, false, 0); yield return SpeedTrial(Key.S, false, false, 0);
        yield return SpeedTrial(Key.A, false, false, 0); yield return SpeedTrial(Key.D, false, false, 0);
        yield return SpeedTrial(Key.W, true, false, 0); yield return SpeedTrial(Key.W, false, true, 0); yield return SpeedTrial(Key.W, true, true, 0);
        yield return SpeedTrial(Key.W, false, false, 90);
        Require(Mathf.Abs(walkNormal - walkBoost) < .35f && Mathf.Abs(sprintNormal - sprintBoost) < .4f, "T leaves walk/sprint speeds unchanged.");
        Pass($"{label}: injected WASD/facing-relative movement; walk {walkNormal:F3}/{walkBoost:F3} m/s normal/T; sprint {sprintNormal:F3}/{sprintBoost:F3} m/s normal/T.");
        Teleport(Home()); SetKeys(Key.W, Key.D); double diagonalStart = Now; Vector3 diagonalPosition = body.transform.position;
        yield return Wait(.45); float diagonalSpeed = FlatDistance(diagonalPosition, body.transform.position) / (float)(Now - diagonalStart); SetKeys();
        Require(Mathf.Abs(diagonalSpeed - 4.5f) < .5f, "Diagonal speed normalized.");
        Teleport(Home()); yield return Wait(.2);
        SetMouse(false, new Vector2(140,-60)); yield return Wait(.08);
        Require(Mathf.Abs(Mathf.DeltaAngle(body.transform.eulerAngles.y,14)) < .3f && Mathf.Abs(controller.Pitch - 6) < .3f, "Mouse yaw on root, pitch on camera, .1 degree/pixel.");
        SetMouse(false, new Vector2(0,-5000)); yield return Wait(.08); Require(Mathf.Abs(controller.Pitch - 85) < .01f, "Upward pitch clamp.");
        SetMouse(false, new Vector2(0,10000)); yield return Wait(.08); Require(Mathf.Abs(controller.Pitch + 85) < .01f, "Downward pitch clamp.");
        Pass(label + ": real Input System mouse delta controls yaw/pitch; both +/-85 degree clamps passed.");
        yield return JumpTrial(false, true); yield return JumpTrial(true, true);
        Require(Mathf.Abs(jumpNormal - jumpBoost) < .08f && Math.Abs(flightNormal - flightBoost) < .12, "T leaves jump trajectory/flight unchanged.");
        Pass($"{label}: Space jump apex {jumpNormal:F3}/{jumpBoost:F3} m, flight {flightNormal:F3}/{flightBoost:F3} s normal/T; explicit gravity/grounding unchanged.");
        SetKeys(); Teleport(Home() + Vector3.up * 3); yield return Wait(1.1); Require(body.isGrounded && body.transform.position.y < .15f, "Gravity returns player to ground.");
        yield return CollisionTrial("Boundary_N", "Boundaries/Boundary_N", new Vector3(10,.05f,18), Vector3.forward);
        yield return CollisionTrial("Boundary_S", "Boundaries/Boundary_S", new Vector3(0,.05f,-18), Vector3.back);
        yield return CollisionTrial("Boundary_W", "Boundaries/Boundary_W", new Vector3(-18,.05f,6), Vector3.left);
        yield return CollisionTrial("Boundary_E", "Boundaries/Boundary_E", new Vector3(18,.05f,0), Vector3.right);
        if (label == "Level01") yield return CollisionTrial("FallenTrunkCover_E", "LowCover/FallenTrunkCover_E", new Vector3(7,.05f,-10), Vector3.forward);
        else
        {
            yield return CollisionTrial("Cover_WestSarcophagus", "LowCover/Cover_WestSarcophagus", new Vector3(-8,.05f,-11.5f), Vector3.forward);
            yield return CollisionTrial("InteriorBrokenScreen", "BrokenWalls/InteriorBrokenScreen", new Vector3(-7,.05f,7), Vector3.left);
            yield return CollisionTrial("Pillar_2/Plinth", "PillarsAndFragments/Pillar_2/Plinth", new Vector3(-4,.05f,-4), Vector3.left);
        }
        var environment = LevelRoot().Find("Environment");
        Require(environment.GetComponentsInChildren<MeshCollider>().Length == 0, "Arena uses simple colliders, no MeshColliders.");
        foreach (Renderer r in environment.Find("LowCover").GetComponentsInChildren<Renderer>()) Require(r.GetComponent<Collider>() != null && r.GetComponent<Collider>().enabled, "Every major cover renderer has an enabled simple collider.");
        Pass(label + ": ground, all four boundaries and major cover block movement; simple-collider audit passed.");
        yield return CursorAndLifecycle(label);
        yield return CombatTrial(false); yield return CombatTrial(true);
        Require(Math.Abs(cadenceNormal - cadenceBoost) < .055, "T leaves firing cadence unchanged.");
        Pass($"{label}: 25-damage camera-centred LMB hitscan; cadence {cadenceNormal:F4}/{cadenceBoost:F4}s normal/T; Player/IgnoreRaycast/triggers excluded, World occludes Enemy; muzzle and impact visible.");
        health.TakeDamage(25); Require(health.CurrentHealth == 75 && hud.DisplayedHealth == "75 / 100", "Damage drives HUD.");
        health.Heal(10); Require(health.CurrentHealth == 85, "Heal partial."); health.Heal(100); health.TakeDamage(float.NaN); health.TakeDamage(-10);
        Require(health.CurrentHealth == 100 && hud.DisplayedHealth == "100 / 100", "Heal clamps and invalid damage ignored.");
        Pass(label + ": player health/damage/heal/HUD passed.");
        ClearTemporary(); SetKeys(); SetMouse(false); Teleport(Home()); yield return Wait(.2);
    }
    private static IEnumerator SpeedTrial(Key direction, bool sprint, bool boost, float yaw)
    {
        SetKeys(); SetMouse(false); Teleport(Home(), yaw); yield return Wait(.15);
        SetKeys(boost ? new[] { Key.T } : new Key[0]); yield return Wait(.12);
        Require(cycle.IsAccelerating == boost, "T input ownership/acceleration state.");
        var keys = new List<Key> { direction }; if (sprint) keys.Add(Key.LeftShift); if (boost) keys.Add(Key.T);
        // Two clocks on purpose: FpsPlayerController/CharacterController integrate the clamped deltaTime that
        // Time.time accumulates, while DayNightCycle ages on unscaledDeltaTime. Measuring each against its own
        // clock keeps both assertions valid when the Editor hitches or is throttled while the run is in flight.
        Vector3 start = body.transform.position; double scaledStart = Now, realStart = Time.unscaledTimeAsDouble, minutes = owner.CurrentTime; float physicsStart = physics.position.x;
        SetKeys(keys.ToArray()); yield return Wait(.5);
        double elapsed = Now - scaledStart, realElapsed = Time.unscaledTimeAsDouble - realStart;
        float speed = FlatDistance(start, body.transform.position) / (float)elapsed;
        float expected = sprint ? 7 : 4.5f;
        Require(Mathf.Abs(speed - expected) < .5f, $"{direction} sprint={sprint} T={boost} speed={speed:F3}, expected {expected}.");
        Vector3 local = direction == Key.W ? Vector3.forward : direction == Key.S ? Vector3.back : direction == Key.A ? Vector3.left : Vector3.right;
        Vector3 delta = body.transform.position - start; delta.y = 0;
        Require(Vector3.Dot(delta.normalized, Quaternion.Euler(0,yaw,0) * local) > .98f, $"Facing-relative WASD {direction}: delta={delta}, expected={Quaternion.Euler(0,yaw,0)*local}, rootYaw={body.transform.eulerAngles.y}, speed={speed}, axis={input.Move}.");
        float physicsSpeed = (physics.position.x - physicsStart) / (float)elapsed;
        Require(Mathf.Abs(physicsSpeed - 1) < .15f, "T does not accelerate Rigidbody physics: " + physicsSpeed);
        double rate = (owner.CurrentTime - minutes) / realElapsed, expectedRate = cycle.MinutesPerRealSecond * (boost ? 8 : 1);
        Require(Math.Abs(rate - expectedRate) < .1, $"Authoritative clock rate {rate:F3}, expected {expectedRate:F3}; current {owner.CurrentTime:F3}.");
        if (direction == Key.W && yaw == 0) { if (sprint) { if (boost) sprintBoost = speed; else sprintNormal = speed; } else { if (boost) walkBoost = speed; else walkNormal = speed; } }
        SetKeys();
        Pass($"{SceneManager.GetActiveScene().name} {direction} yaw={yaw} sprint={sprint} T={boost}: {speed:F3} m/s; clock {rate:F3} game-min/s; physics {physicsSpeed:F3} m/s.");
    }
    private static IEnumerator JumpTrial(bool boost, bool measure)
    {
        SetKeys(); SetMouse(false); Teleport(Home()); yield return Wait(.16);
        SetKeys(boost ? new[] { Key.T } : new Key[0]); yield return Wait(.12);
        Require(body.isGrounded, "Jump starts grounded.");
        float baseY = body.transform.position.y, apex = 0; double start = Now;
        SetKeys(boost ? new[] { Key.T, Key.Space } : new[] { Key.Space });
        yield return null; // let FpsPlayerController see the press on the frame it arrives
        float launchSpeed = controller.VerticalSpeed; bool launchGrounded = body.isGrounded, launchControl = input.CanControl, launchCaptured = input.CursorCaptured, launchSpace = keyboard[Key.Space].isPressed;
        while (Now - start < 2)
        {
            apex = Mathf.Max(apex, body.transform.position.y - baseY);
            if (apex > .25f && body.isGrounded) break;
            yield return null;
        }
        double flight = Now - start;
        Require(apex > .75f && apex < 1.15f && body.isGrounded && flight > .4 && flight < 1, $"Jump/gravity apex={apex:F3}, flight={flight:F3}, grounded={body.isGrounded}; launch vSpeed={launchSpeed:F3}, grounded={launchGrounded}, control={launchControl}, captured={launchCaptured}, space={launchSpace}, baseY={baseY:F3}.");
        if (measure) { if (boost) { jumpBoost = apex; flightBoost = flight; } else { jumpNormal = apex; flightNormal = flight; } }
        SetKeys();
    }
    // The blocking budget is measured against the collider THIS trial names (Collider.Raycast), from the
    // capsule-centre height, never against the first thing a whole-scene ray happens to strike: Level 02's
    // InteriorBrokenScreen sits behind the thin, tilted CorruptedObelisk_0, so a scene ray measures the
    // obelisk at 1.71m while the player correctly slides around that 0.35m post and stops at the wall's
    // own 2.45m face. The traversal is also split into forward progress and lateral slide, because the old
    // chord length mixed the two. A low probe (0.25m) keeps short plinth/cover tops inside the tested face.
    private static IEnumerator CollisionTrial(string label, string targetPath, Vector3 start, Vector3 direction)
    {
        SetKeys(); Teleport(start, Quaternion.LookRotation(direction).eulerAngles.y); yield return Wait(.16);
        Transform targetTransform = LevelRoot().Find("Environment/" + targetPath);
        Require(targetTransform != null, "Collision target exists in the scene: " + targetPath);
        Collider target = targetTransform.GetComponent<Collider>();
        Require(target != null && target.enabled, "Collision target has an enabled simple collider: " + targetPath);
        Vector3 probeOrigin = body.transform.position + Vector3.up * .25f;
        Require(Physics.Raycast(new Ray(probeOrigin, direction), out RaycastHit ahead, 5, LayerMask.GetMask("Default","World"), QueryTriggerInteraction.Ignore), "Collision approach must face real arena geometry: " + label);
        Require(target.Raycast(new Ray(probeOrigin, direction), out RaycastHit face, 5f), "Collision target must present a face along the approach: " + label + " (intermediate " + ahead.collider.name + ")");
        Vector3 before = body.transform.position;
        SetKeys(Key.W); yield return Wait(.85);
        Vector3 after = body.transform.position, delta = after - before; delta.y = 0;
        float moved = delta.magnitude, forward = Vector3.Dot(delta, direction);
        float slide = Mathf.Sqrt(Mathf.Max(0f, moved * moved - forward * forward));
        bool touching = target.Raycast(new Ray(after + Vector3.up * .25f, direction), out RaycastHit contact, 1f);
        Require((body.collisionFlags & CollisionFlags.Sides) != 0 && body.isGrounded && moved < 3.5f && forward > .5f && forward <= face.distance + .15f && touching,
            $"Blocked by {label}; forward={forward:F3}, slide={slide:F3}, tested face={face.distance:F3}, gap at rest={(touching ? contact.distance.ToString("F3") : "no contact")}, flags={body.collisionFlags}.");
        SetKeys(); Pass($"Collision {label}: stopped {forward:F3}m forward ({slide:F3}m lateral slide past intermediate geometry), {contact.distance:F3}m from the tested {target.name} face; no wall/pillar penetration.");
    }
    private static IEnumerator CursorAndLifecycle(string label)
    {
        expectControl = false; // the unlocked/regained-capture sequence below is what this test asserts
        Teleport(Home()); SetKeys(Key.Escape); yield return Wait(.1); SetKeys();
        Require(!input.CanControl && Cursor.lockState == CursorLockMode.None && Cursor.visible, "Escape unlocks/shows cursor.");
        Vector3 before = body.transform.position; int shots = weapon.ShotsFired;
        SetKeys(Key.W); yield return Wait(.15); Require(FlatDistance(before,body.transform.position) < .02f && !weapon.TryFire(), "Unlocked cursor suppresses movement/fire."); SetKeys();
        SetMouse(true); yield return Wait(.1); Require(input.CanControl && weapon.ShotsFired == shots, "Click recaptures without accidental shot.");
        SetMouse(false); yield return Wait(.1);
        input.enabled = false; Require(input.OwnedActionCount == 0, "OnDisable disposes all owned actions.");
        input.enabled = true; yield return Wait(.12); SetMouse(true); yield return Wait(.1); SetMouse(false); yield return Wait(.1);
        Require(input.CanControl && input.OwnedActionCount == 8, "OnEnable recreates exactly eight owned actions without duplicate subscriptions.");
        SetKeys(Key.T); yield return Wait(.1); Require(cycle.IsAccelerating, "T active before focus-loss test.");
        input.SendMessage("OnApplicationFocus", false); cycle.SendMessage("OnApplicationFocus", false); yield return Wait(.08);
        Require(!input.CanControl && !cycle.IsAccelerating, "Focus loss releases capture and acceleration.");
        input.SendMessage("OnApplicationFocus", true); cycle.SendMessage("OnApplicationFocus", true);
        SetMouse(true); yield return Wait(.1); SetMouse(false); yield return Wait(.1);
        Require(input.CanControl && !cycle.IsAccelerating, "Held T cannot auto-engage after focus regain.");
        expectControl = true;
        SetKeys(); yield return Wait(.1); SetKeys(Key.T); yield return Wait(.1); Require(cycle.IsAccelerating, "Fresh T press resumes boost."); SetKeys();
        Pass(label + ": Escape/click cursor flow, focus-loss held-T latch, and disable/re-enable input cleanup passed.");
    }
    private static IEnumerator CombatTrial(bool boost)
    {
        SetKeys(); SetMouse(false); Teleport(Home()); yield return Wait(.18);
        SetKeys(boost ? new[] { Key.T } : new Key[0]); yield return Wait(.12);
        Vector3 origin = camera.transform.position, forward = camera.transform.forward;
        GameObject targetRoot = new GameObject("Phase3_TEST_ONLY_DamageCounter_NOT_ENEMY"); temporary.Add(targetRoot); targetRoot.transform.position = origin + forward * 4;
        var target = targetRoot.AddComponent<Phase3ValidationTarget>();
        Require(target != null, "Combat fixture could not attach Phase3ValidationTarget; assembly=" + typeof(Phase3ValidationTarget).Assembly.GetName().Name + ", playMode=" + EditorApplication.isPlaying);
        GameObject targetShape = Cube("TargetCollider_EnemyLayer", origin + forward * 4, 9, false); targetShape.transform.SetParent(targetRoot.transform,true);
        GameObject self = Cube("Ignored_PlayerLayer",origin+forward*1.4f,10,false);
        GameObject trigger = Cube("Ignored_Trigger",origin+forward*2.1f,8,true);
        GameObject ignored = Cube("Ignored_IgnoreRaycastLayer",origin+forward*2.8f,2,false);
        Physics.SyncTransforms(); shotTimes.Clear(); muzzleSeen = impactSeen = false;
        weapon.ShotFired += Shot;
        int startShots = weapon.ShotsFired; SetMouse(true); yield return Wait(.72); SetMouse(false); yield return Wait(.08);
        weapon.ShotFired -= Shot;
        Require(shotTimes.Count >= 3 && shotTimes.Count <= 4 && weapon.ShotsFired - startShots == target.Hits, "LMB produces one damage event per hitscan through excluded layers/triggers.");
        Require(target.TotalDamage == target.Hits * 25f && target.LastDamage == 25f && muzzleSeen && impactSeen, "25 damage, muzzle flash and impact indication.");
        var intervals = shotTimes.Skip(1).Select((t,i) => t-shotTimes[i]).ToArray();
        Require(intervals.All(t => t >= .2499 && t < .37), "Every fire interval >=0.25s (frame-quantized): " + string.Join(",",intervals.Select(t=>t.ToString("F4"))));
        double average = intervals.Average(); if (boost) cadenceBoost=average; else cadenceNormal=average;
        yield return Wait(.3); int oldHits=target.Hits;
        Require(weapon.TryFire() && !weapon.TryFire() && target.Hits==oldHits+1, "Same-frame repeat fire rejected by 0.25s cooldown.");
        GameObject wall = Cube("Occlusion_WorldLayer",origin+forward*3.4f,8,false); Physics.SyncTransforms(); yield return Wait(.3);
        oldHits=target.Hits; Require(weapon.TryFire() && weapon.LastHitCollider==wall.GetComponent<Collider>() && target.Hits==oldHits, "World layer occludes Enemy damage target.");
        Object.Destroy(wall); yield return Wait(.3); targetShape.layer=2; Physics.SyncTransforms();
        oldHits=target.Hits; Require(weapon.TryFire() && target.Hits==oldHits, "Excluded target layer receives no damage.");
        Object.Destroy(self); Object.Destroy(trigger); Object.Destroy(ignored); Object.Destroy(targetRoot); SetKeys(); SetMouse(false); yield return Wait(.3);
        Require(!weapon.MuzzleVisible && !weapon.ImpactVisible, "Feedback expires without accumulating objects.");
    }
    private static IEnumerator SingleShotSmoke()
    {
        yield return Wait(.3); Require(weapon.TryFire() && weapon.MuzzleVisible, "Weapon remains usable at current visual state."); yield return Wait(.3);
        Pass("FPS smoke at " + cycle.VisualStateName + ": grounded movement/jump and firing remain usable.");
    }
    private static IEnumerator DeathRetry(string label, string screenshot)
    {
        activity=label+" death/retry"; SetResult("RUNNING: "+activity); SetKeys(); SetMouse(false); cycle.SetClockSuspended(false); yield return Wait(.12);
        deathsObserved=0; health.Died+=ObserveDeath;
        double snapshot=owner.CurrentTime; string scenePath=SceneManager.GetActiveScene().path; GameObject oldPlayer=body.gameObject;
        health.TakeDamage(1000); health.TakeDamage(1000); health.Heal(1000);
        Require(health.IsDead && health.DeathCount==1 && deathsObserved==1 && health.CurrentHealth==0 && hud.DeathVisible && hud.DisplayedHealth=="0 / 100", "Death exactly once and death HUD.");
        Vector3 position=body.transform.position; int shots=weapon.ShotsFired; SetKeys(Key.W,Key.Space,Key.LeftShift,Key.T); SetMouse(true); yield return Wait(.25);
        Require(body.transform.position==position && weapon.ShotsFired==shots && !weapon.TryFire() && owner.CurrentTime==snapshot && !cycle.IsAccelerating, "Dead movement/shooting disabled; clock frozen at existing time.");
        yield return Capture(screenshot,snapshot,cycle.VisualStateName);
        int beforeLoad=loads; SetKeys(Key.T,Key.R); SetMouse(true);
        yield return Until(()=>loads>beforeLoad); yield return Wait(.25);
        Require(SceneManager.GetActiveScene().path==scenePath && oldPlayer==null && !ReferenceEquals(body.gameObject,oldPlayer) && loadedMinutes==snapshot && owner.CurrentTime==snapshot && GameSession.Instance==owner, "R reloads only current scene with exact snapshot and same owner.");
        Require(health.CurrentHealth==100 && !health.IsDead && !hud.DeathVisible && hud.DisplayedHealth=="100 / 100", "Retry restores full health and live HUD.");
        Counts(); cycle.SetClockSuspended(false); yield return Wait(.2);
        Require(!cycle.IsAccelerating && weapon.ShotsFired==0, "Held T/LMB do not auto-engage through reload.");
        SetKeys(); SetMouse(false); yield return Wait(.15); SetKeys(Key.T); yield return Wait(.12); Require(cycle.IsAccelerating, "Fresh T works after retry.");
        SetMouse(true); yield return Wait(.1); SetMouse(false); SetKeys(); yield return Wait(.12); Require(weapon.ShotsFired==1, "Fresh LMB works exactly once after retry.");
        Pass($"{label} R retry: exact sceneLoaded snapshot {snapshot:R} -> {loadedMinutes:R}; same GameSession; new scene-local player; health100; one death/event; no held-input leak or duplicate callbacks.");
    }
    private static IEnumerator Capture(string name, double expected, string state)
    {
        Require(Math.Abs(owner.CurrentTime-expected)<.00001, "Exact screenshot time."); cycle.RefreshPresentation(); hud.RefreshClock(); CheckHud(expected,state);
        string path=Folder+"/"+name; if(File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path); yield return Wait(.35);
        Require(File.Exists(path) && new FileInfo(path).Length>1000, "Game screenshot incl. overlay HUD saved: "+path);
        Pass($"Evidence {path}: {expected:R} minutes/{state}, gameplay camera + UGUI HUD.");
    }
    private static void Bind()
    {
        if(weapon!=null) weapon.ShotFired-=Shot;
        input=Find<FpsInput>(); controller=input.GetComponent<FpsPlayerController>(); health=input.GetComponent<PlayerHealth>(); weapon=input.GetComponent<HitscanWeapon>();
        hud=input.GetComponent<GameHud>(); body=input.GetComponent<CharacterController>(); camera=input.GetComponentInChildren<Camera>(); cycle=Find<DayNightCycle>();
    }
    private static T Find<T>() where T:Component { return SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<T>()).Single(); }
    private static void Counts()
    {
        Require(Find<FpsInput>()==input && input.gameObject.scene==SceneManager.GetActiveScene(), "Exactly one scene-local player.");
        Require(SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Camera>()).Count(c=>c.enabled)==1 && Camera.main==camera, "One gameplay camera.");
        Require(SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<AudioListener>()).Count(a=>a.enabled)==1, "One AudioListener.");
        Require(Resources.FindObjectsOfTypeAll<GameSession>().Count(s=>s.gameObject.scene.IsValid())==1, "Exactly one session instance.");
        var actions=(List<InputAction>)typeof(FpsInput).GetField("owned",Private).GetValue(input);
        Require(actions.Count==8 && actions.All(a=>a.enabled), "Exactly eight enabled owned actions.");
        var clockAction=(InputAction)typeof(DayNightCycle).GetField("accelerateAction",Private).GetValue(cycle);
        Require(clockAction!=null && !clockAction.enabled, "Clock internal T listener disabled during external handoff.");
        // Unity itself auto-enables this project's Project-Wide Actions asset.
        // Phase3 must not enable it or subscribe to it: all its listeners belong to isolated clones.
        var source = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
        Require(source.actionMaps.SelectMany(m => m.actions).All(a => !actions.Contains(a) && a != clockAction), "Player and clock own clones, not shared source actions.");
    }
    private static void CheckHud(double minutes,string state)
    {
        hud.RefreshClock(); long value=(long)Math.Floor(minutes); string text=$"{(value/60)%24:00}:{value%60:00}";
        Require(hud.DisplayedClock==text && hud.DisplayedDayState==state, $"HUD authoritative time/state {hud.DisplayedClock}/{hud.DisplayedDayState}; expected {text}/{state}.");
    }
    private static Transform LevelRoot() { return SceneManager.GetActiveScene().GetRootGameObjects().Single(g=>g.name=="LevelRoot").transform; }
    private static Vector3 Home() { return LevelRoot().Find("FutureGameplayMarkers/PlayerSpawn").position; }
    private static void Teleport(Vector3 position,float yaw=0)
    {
        body.enabled=false; body.transform.SetPositionAndRotation(position,Quaternion.Euler(0,yaw,0));
        typeof(FpsPlayerController).GetField("verticalSpeed",Private).SetValue(controller,0f); typeof(FpsPlayerController).GetField("pitch",Private).SetValue(controller,0f);
        camera.transform.parent.localRotation=Quaternion.identity; Physics.SyncTransforms(); body.enabled=true;
    }
    private static GameObject Cube(string name,Vector3 position,int layer,bool trigger)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube); temporary.Add(go); go.name="Phase3_TEST_ONLY_"+name; go.layer=layer; go.transform.position=position; go.transform.localScale=new Vector3(.6f,.6f,.15f);
        go.GetComponent<Collider>().isTrigger=trigger; go.GetComponent<Renderer>().enabled=false; return go;
    }
    private static void Shot(double time) { shotTimes.Add(time); muzzleSeen|=weapon.MuzzleVisible; impactSeen|=weapon.ImpactVisible; }
    private static void ObserveDeath() { deathsObserved++; }
    private static void SetKeys(params Key[] keys) { heldKeys = keys ?? new Key[0]; PushKeys(heldKeys); }
    private static void SetMouse(bool pressed,Vector2 delta=default(Vector2)) { heldMouse=pressed; heldDelta=delta; PushMouse(); }
    private static void PushKeys(Key[] keys) { InputSystem.QueueStateEvent(keyboard,new KeyboardState(keys)); InputSystem.Update(); }
    private static void PushMouse() { InputSystem.QueueStateEvent(mouse,new MouseState { buttons=(ushort)(heldMouse?1:0),delta=heldDelta }); InputSystem.Update(); heldDelta=Vector2.zero; }
    private static double Now { get { return Time.timeAsDouble; } }
    // The run injects its own input, so an incidental Editor focus change (the operator using the Editor, or a
    // shell wait spawning a console) must not cancel capture mid-trial and silently stall a measurement.
    // Such a change also makes the Input System reset and disable every non-background device, which releases held
    // keys and drops a queued jump: the trial's held state is re-asserted, and a one-frame release is used to
    // rebuild the release latches the recapture cleared. The real focus transition is still exercised deliberately
    // by CursorAndLifecycle, which runs with expectControl false so none of this recovery applies to it.
    private static void RestoreControl()
    {
        if (health == null || health.IsDead) return;
        bool repaired = false;
        if (keyboard != null && keyboard.added && !keyboard.enabled) { InputSystem.EnableDevice(keyboard); repaired = true; }
        if (mouse != null && mouse.added && !mouse.enabled) { InputSystem.EnableDevice(mouse); repaired = true; }
        input.SendMessage("OnApplicationFocus", true); cycle.SendMessage("OnApplicationFocus", true);
        if (!input.CursorCaptured) { input.SetCursorCaptured(true); repaired = true; }
        if (repaired) reassertKeys = true;
        if (reassertKeys) { reassertKeys = false; PushKeys(new Key[0]); }
        else { PushKeys(heldKeys); PushMouse(); }
    }
    private static Func<bool> Wait(double seconds) { double end=Now+seconds; return ()=>Now>=end; }
    private static Func<bool> Until(Func<bool> predicate) { return predicate; }
    private static float FlatDistance(Vector3 a,Vector3 b) { a.y=b.y=0; return Vector3.Distance(a,b); }
    private static void FocusGame() { Type type=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"); EditorWindow.GetWindow(type).Focus(); }
    private static void OnLog(string text,string trace,LogType type) { if(running && (type==LogType.Error || type==LogType.Exception)) errors.Add(text); }
    private static void ClearTemporary() { foreach(var go in temporary) if(go!=null) Object.Destroy(go); temporary.Clear(); physics=null; }
    private static void Pass(string text) { checks.Add("PASS: "+text); }
    private static void Require(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
    private static void SetResult(string text)
    {
        SessionState.SetString(SessionKey+".Result",text);
        // Mirrored to disk so the run can be followed with a plain file read, without touching the Editor.
        try { File.WriteAllText(".Aura/Automation/Phase3Progress.txt",text); } catch { }
    }
    private static void Finish()
    {
        Pass("Time.timeScale=1 and fixedDeltaTime="+originalFixed.ToString("R",CultureInfo.InvariantCulture)+" throughout; no new runtime errors/exceptions.");
        string result="PASS\n"+string.Join("\n",checks); File.WriteAllText(".Aura/Automation/Phase3RuntimeValidation.txt",result); SetResult(result); Cleanup();
    }
    private static void Fail(Exception e)
    {
        string result="FAIL during "+activity+": "+e+"\n"+string.Join("\n",checks)+"\nRuntime errors: "+string.Join(" | ",errors);
        File.WriteAllText(".Aura/Automation/Phase3RuntimeValidation.txt",result); SetResult(result); Cleanup();
    }
    // A Play Mode restart (script reload, editor stop, focus-driven domain reload) aborts the run without
    // reaching Finish/Fail. Persist whatever was proven so far so an interrupted run still leaves evidence.
    private static void Interrupted()
    {
        string result="INTERRUPTED during "+activity+" (Play Mode ended before the harness finished)\n"+string.Join("\n",checks)+"\nRuntime errors: "+string.Join(" | ",errors);
        File.WriteAllText(".Aura/Automation/Phase3RuntimeValidation.txt",result); SetResult(result); Cleanup();
    }
    private static void Cleanup()
    {
        running=false; EditorApplication.update-=Update; Application.logMessageReceived-=OnLog; stack.Clear(); pending=null;
        if(weapon!=null) weapon.ShotFired-=Shot; if(health!=null) health.Died-=ObserveDeath;
        if(keyboard!=null && keyboard.added) InputSystem.RemoveDevice(keyboard); if(mouse!=null && mouse.added) InputSystem.RemoveDevice(mouse);
        keyboard=null; mouse=null;
        foreach (InputDevice device in suppressedDevices) if (device.added) InputSystem.EnableDevice(device);
        suppressedDevices.Clear(); ClearTemporary();
    }
}
