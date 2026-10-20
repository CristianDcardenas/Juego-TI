using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using JuegoTI.Combat;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

// Part 2: proves the gamepad pass is ADDITIVE. Nothing the game already did is allowed to change:
// global clock is the only thing North accelerates, Time.timeScale stays 1, movement/fire stay untouched,
// the day->night->day loop still runs, East never drops the cursor while alive, the pad can be unplugged,
// death+retry still preserves the absolute GameSession clock, and keyboard/mouse input still works.
public static class GamepadValidate02
{
    private const int DeathPhaseIndex = 14;

    private static readonly List<string> report = new List<string>();
    private static readonly List<string> fails = new List<string>();
    private static readonly List<double> shotTimes = new List<double>();
    private static readonly List<string> visualStates = new List<string>();

    private static Gamepad pad;
    private static InputDevice physical;
    private static GameObject player;
    private static FpsInput input;
    private static FpsPlayerController controller;
    private static CharacterController character;
    private static HitscanWeapon weapon;
    private static PlayerHealth health;
    private static DayNightCycle clock;
    private static FieldInfo pitchField, focusField;

    private static Action[] starts, ticks, finishes;
    private static float[] durations;
    private static int index = -1;
    private static float nextAt, enterTime;
    private static bool running;

    private static Vector3 anchorPos;
    private static float anchorYaw;
    private static double t0, t1, tDead, tReloaded;
    private static float rt0, rt1;
    private static float tsMin = 999f, tsMax = 0f;
    private static float fixedDt;
    private static bool wrapped, sawNight;
    private static double prevLocal;
    private static double localMin, localMax;
    private static string lastState;
    private static int shotsStart;
    private static float enemySumOff; private static int enemyCountOff;
    private static float enemySumOn; private static int enemyCountOn;
    private static float posStart;
    private static float rateAccel, rateRelease, speedAccel, speedHotplug, speedKeyboard;
    private static float jumpGroundY, jumpPeak, jumpLastV;
    private static float jumpArmAt;
    private static bool jumpArmed;
    private static int jumpStarts;
    private static Vector2 wantLeft;
    private static float wantTrigger;
    private static bool appliedOk = true, controlOk = true;
    private static FpsInput reloadedInput;

    private static void Say(string s) { report.Add(s); Debug.Log("[GP2] " + s); }
    private static void Fail(string s) { fails.Add(s); Debug.Log("[GP2] FAIL " + s); }
    private static float Elapsed { get { return Time.unscaledTime - enterTime; } }

    private static uint Btn(GamepadButton button) { return 1u << (int)button; }

    private static void SetPad(uint buttons, Vector2 leftStick, Vector2 rightStick, float rightTrigger)
    {
        var state = new GamepadState
        {
            buttons = buttons,
            leftStick = leftStick,
            rightStick = rightStick,
            leftTrigger = 0f,
            rightTrigger = rightTrigger
        };
        wantLeft = leftStick; wantTrigger = rightTrigger;
        InputSystem.QueueStateEvent(pad, state);
    }

    private static void SetKeys(params Key[] keys)
    {
        if (Keyboard.current == null) return;
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
    }

    private static float FlatSpeed()
    {
        Vector3 d = player.transform.position - anchorPos; d.y = 0f;
        return d.magnitude / Mathf.Max(Elapsed, 0.0001f);
    }

    private static void ResetPlayer()
    {
        character.enabled = false;
        player.transform.position = anchorPos;
        player.transform.rotation = Quaternion.Euler(0f, anchorYaw, 0f);
        character.enabled = true;
        if (pitchField != null) pitchField.SetValue(controller, 0f);
    }

    private static string F(double v) { return v.ToString("F3"); }

    public static void Execute()
    {
        if (!Application.isPlaying) { Debug.LogError("[GP2] Enter Play Mode first."); return; }

        input = UnityEngine.Object.FindFirstObjectByType<FpsInput>();
        if (input == null) { Debug.LogError("[GP2] No FpsInput in the active scene."); return; }
        player = input.gameObject;
        health = player.GetComponent<PlayerHealth>();
        controller = player.GetComponent<FpsPlayerController>();
        weapon = player.GetComponent<HitscanWeapon>();
        character = player.GetComponent<CharacterController>();
        clock = UnityEngine.Object.FindFirstObjectByType<DayNightCycle>();
        pitchField = typeof(FpsPlayerController).GetField("pitch", BindingFlags.Instance | BindingFlags.NonPublic);
        focusField = typeof(FpsInput).GetField("hasFocus", BindingFlags.Instance | BindingFlags.NonPublic);

        if (clock == null) { Debug.LogError("[GP2] No DayNightCycle in the active scene."); return; }
        if (health == null || health.IsDead)
        {
            Debug.LogError("[GP2] ABORT: player was already dead before arming. Restart Play Mode and re-run.");
            return;
        }
        health.Heal(health.MaxHealth);

        var stale = new List<InputDevice>();
        foreach (InputDevice d in InputSystem.devices)
            if (d is Gamepad && string.IsNullOrEmpty(d.description.interfaceName)) stale.Add(d);
        foreach (InputDevice d in stale) { Debug.Log("[GP2] removing stale virtual device '" + d.displayName + "'"); InputSystem.RemoveDevice(d); }

        physical = null;
        foreach (InputDevice d in InputSystem.devices)
        {
            if (!(d is Gamepad)) continue;
            if (string.IsNullOrEmpty(d.description.interfaceName)) continue;
            physical = d;
        }

        pad = InputSystem.AddDevice<Gamepad>("AuraVirtualGamepad");
        if (physical != null) InputSystem.DisableDevice(physical, false);

        weapon.ShotFired += OnShot;
        input.SetCursorCaptured(true);

        anchorPos = player.transform.position;
        anchorYaw = player.transform.eulerAngles.y;

        foreach (EnemyController brain in UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)) brain.enabled = false;
        foreach (UnityEngine.AI.NavMeshAgent agent in UnityEngine.Object.FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None)) agent.enabled = false;

        // Keyboard/mouse bindings must still resolve and must still be unmasked - the gamepad pass may only add.
        var sb = new StringBuilder();
        sb.AppendLine("clock='" + clock.name + "' minutesPerRealSecond=" + F(clock.MinutesPerRealSecond) +
                      " accelerationMultiplier=" + F(clock.AccelerationMultiplier) +
                      " expected accelerated rate=" + F(clock.MinutesPerRealSecond * clock.AccelerationMultiplier) + " game-min/s");
        sb.AppendLine("session time=" + F(clock.ObservedTime) + " absolute (" + GameSession.FormatClock(clock.ObservedTime) + " local)");
        sb.AppendLine("keyboard=" + (Keyboard.current != null ? Keyboard.current.displayName : "NONE") +
                      " mouse=" + (Mouse.current != null ? Mouse.current.displayName : "NONE") +
                      " physicalGamepad=" + (physical != null ? physical.displayName : "NONE"));
        sb.AppendLine(CheckKeyPaths());
        Say(sb.ToString().TrimEnd());

        tsMin = 999f; tsMax = 0f; fixedDt = Time.fixedDeltaTime;
        prevLocal = clock.LocalTimeOfDay; lastState = clock.VisualStateName;

        starts = new Action[]
        {
            null,               // 0
            WarmupStart,        // 1
            AccelStart,         // 2
            MoveAccelStart,     // 3
            FireAccelStart,     // 4
            ReleaseStart,       // 5
            DayLoopStart,       // 6
            EastAliveStart,     // 7
            HotplugStart,       // 8
            HotplugMoveStart,   // 9
            EnemyOffStart,      // 10
            EnemyOnStart,       // 11
            KeyboardMoveStart,  // 12
            KeyboardJumpStart,  // 13
            DeathStart,         // 14
            ClockSuspendStart,  // 15
            RetryStart,         // 16
            WaitReloadStart     // 17
        };
        finishes = new Action[]
        {
            null,
            WarmupFinish,
            AccelFinish,
            MoveAccelFinish,
            FireAccelFinish,
            ReleaseFinish,
            DayLoopFinish,
            EastAliveFinish,
            HotplugFinish,
            HotplugMoveFinish,
            EnemyOffFinish,
            EnemyOnFinish,
            KeyboardMoveFinish,
            KeyboardJumpFinish,
            DeathFinish,
            ClockSuspendFinish,
            RetryFinish,
            Complete
        };
        ticks = new Action[]
        {
            null, null, null, null, null, null, DayLoopTick, null, null, null,
            EnemyOffTick, EnemyOnTick, null, KeyboardJumpTick, null, null, null, WaitReloadTick
        };
        durations = new float[] { 0.2f, 0.5f, 1.2f, 0.8f, 1.3f, 0.8f, 45f, 0.6f, 0.6f, 0.8f,
                                  1.0f, 1.0f, 0.8f, 1.4f, 0.7f, 0.6f, 1.0f, 14f };

        index = 0;
        running = true;
        enterTime = Time.unscaledTime;
        nextAt = enterTime;
        EditorApplication.update += Pump;
    }

    private static void OnShot(double t) { shotTimes.Add(t); }

    private static string CheckKeyPaths()
    {
        var sb = new StringBuilder("keyboard/mouse bindings still resolve: ");
        string[] paths = { "<Keyboard>/w", "<Keyboard>/a", "<Keyboard>/s", "<Keyboard>/d", "<Keyboard>/space",
                           "<Keyboard>/leftShift", "<Keyboard>/enter", "<Mouse>/leftButton", "<Mouse>/delta" };
        bool all = true;
        foreach (string p in paths)
        {
            bool ok = false;
            foreach (InputDevice d in InputSystem.devices)
            {
                if (!(d is Keyboard) && !(d is Mouse)) continue;
                foreach (InputControl c in d.allControls) if (InputControlPath.Matches(p, c)) { ok = true; break; }
                if (ok) break;
            }
            if (!ok) { all = false; Fail("keyboard/mouse control missing: " + p); }
            sb.Append(p + "=" + (ok ? "OK " : "MISSING "));
        }
        sb.Append(" -> " + (all ? "PASS" : "FAIL"));
        return sb.ToString();
    }

    private static void Pump()
    {
        if (!running) return;
        if (Time.timeScale < tsMin) tsMin = Time.timeScale;
        if (Time.timeScale > tsMax) tsMax = Time.timeScale;

        bool alive = input != null && index < DeathPhaseIndex;
        if (alive)
        {
            // Editor focus is not part of the game under test; losing it silently zeroes every gameplay read.
            if (focusField != null && !(bool)focusField.GetValue(input)) focusField.SetValue(input, true);
            if (!input.CursorCaptured) { Say("RE-CAPTURED cursor at phase " + index + " (focus was lost)"); input.SetCursorCaptured(true); }
            if (input.CanControl != controlOk) { controlOk = input.CanControl; Say("CanControl -> " + controlOk + " at phase " + index); }
            if (health != null && !health.IsDead && health.CurrentHealth < health.MaxHealth) health.Heal(health.MaxHealth);
            if (health != null && health.IsDead) { Fail("player died outside the death phase - results after this point are invalid"); Stop(); return; }
        }

        if (index >= 0 && index < ticks.Length && ticks[index] != null) ticks[index]();

        if (pad != null && pad.added && Time.unscaledTime > enterTime + 0.1f)
        {
            Vector2 l = pad.leftStick.ReadValue();
            bool applied = Mathf.Abs(l.x - wantLeft.x) < 0.02f && Mathf.Abs(l.y - wantLeft.y) < 0.02f &&
                           Mathf.Abs(pad.rightTrigger.ReadValue() - wantTrigger) < 0.05f;
            if (applied != appliedOk)
            {
                appliedOk = applied;
                Say("PAD STATE " + (applied ? "APPLIED" : "NOT APPLIED") + " at phase " + index);
            }
        }

        if (Time.unscaledTime < nextAt) return;
        if (index >= starts.Length) { Stop(); return; }
        if (finishes[index] != null) finishes[index]();
        index++;
        if (index >= starts.Length) { Stop(); return; }
        enterTime = Time.unscaledTime;
        if (starts[index] != null) starts[index]();
        nextAt = enterTime + durations[index];
    }

    private static void Stop()
    {
        running = false;
        EditorApplication.update -= Pump;
        if (pad != null && pad.added) InputSystem.RemoveDevice(pad);
        if (physical != null && physical.added) InputSystem.EnableDevice(physical);
        SetKeys();
        if (weapon != null) weapon.ShotFired -= OnShot;
        Debug.Log("[GP2] ==== PART 2 RESULT: " + (fails.Count == 0 ? "ALL PASS" : fails.Count + " FAILURE(S)") + " ====\n" + string.Join("\n", fails.ToArray()));
        Debug.Log("[GP2] PART2 REPORT\n" + string.Join("\n", report.ToArray()));
    }

    // ---------------- phases ----------------

    private static void WarmupStart() { ResetPlayer(); SetPad(0, Vector2.zero, Vector2.zero, 0f); }
    private static void WarmupFinish() { Say("WARMUP: CanControl=" + input.CanControl + " accel=" + clock.IsAccelerating + " timeScale=" + Time.timeScale); }

    private static void AccelStart()
    {
        ResetPlayer();
        SetPad(Btn(GamepadButton.North), Vector2.zero, Vector2.zero, 0f);
        t0 = clock.ObservedTime; rt0 = Time.unscaledTime;
    }
    private static void AccelFinish()
    {
        t1 = clock.ObservedTime; rt1 = Time.unscaledTime;
        rateAccel = (float)((t1 - t0) / Mathf.Max(rt1 - rt0, 0.0001f));
        float expected = clock.MinutesPerRealSecond * clock.AccelerationMultiplier;
        bool rateOk = Mathf.Abs(rateAccel - expected) < 4f;
        bool accelOn = clock.IsAccelerating;
        bool scaleOk = Time.timeScale == 1f;
        bool fixedOk = Mathf.Approximately(Time.fixedDeltaTime, fixedDt);
        Say("NORTH HELD 1.2s: clock advanced " + F(rateAccel) + " game-min per real second (expected " + F(expected) +
            "), IsAccelerating=" + accelOn + ", Time.timeScale=" + Time.timeScale + ", fixedDeltaTime=" + F(Time.fixedDeltaTime) +
            " -> " + (rateOk && accelOn && scaleOk && fixedOk ? "PASS (only the global clock accelerated)" : "FAIL"));
        if (!rateOk) Fail("accelerated clock rate");
        if (!accelOn) Fail("clock did not report accelerating");
        if (!scaleOk) Fail("Time.timeScale changed while accelerating");
        if (!fixedOk) Fail("Time.fixedDeltaTime changed while accelerating");
    }

    private static void MoveAccelStart()
    {
        ResetPlayer();
        SetPad(Btn(GamepadButton.North), new Vector2(0f, 1f), Vector2.zero, 0f);
        posStart = 0f;
    }
    private static void MoveAccelFinish()
    {
        speedAccel = FlatSpeed();
        bool ok = Mathf.Abs(speedAccel - controller.WalkSpeed) < 0.5f && clock.IsAccelerating;
        Say("MOVE WITH NORTH HELD: walk speed=" + F(speedAccel) + " (walkSpeed " + F(controller.WalkSpeed) +
            "), IsAccelerating=" + clock.IsAccelerating + " -> " + (ok ? "PASS (movement speed unchanged)" : "FAIL"));
        if (!ok) Fail("movement speed changed while the clock accelerated");
    }

    private static void FireAccelStart()
    {
        ResetPlayer();
        shotsStart = weapon.ShotsFired;
        shotTimes.Clear();
        SetPad(Btn(GamepadButton.North), Vector2.zero, Vector2.zero, 1f);
    }
    private static void FireAccelFinish()
    {
        int shots = weapon.ShotsFired - shotsStart;
        double sum = 0; int n = 0;
        for (int i = 1; i < shotTimes.Count; i++) { sum += shotTimes[i] - shotTimes[i - 1]; n++; }
        float avg = n > 0 ? (float)(sum / n) : 0f;
        bool cadenceOk = n >= 2 && Mathf.Abs(avg - weapon.FireInterval) < 0.04f;
        bool ok = cadenceOk && Time.timeScale == 1f;
        Say("FIRE WITH NORTH HELD: shots=" + shots + " interval avg=" + F(avg) + " (fireInterval " + F(weapon.FireInterval) +
            "), timeScale=" + Time.timeScale + " -> " + (ok ? "PASS (fire cadence unchanged)" : "FAIL"));
        if (!cadenceOk) Fail("fire cadence changed while the clock accelerated");
    }

    private static void ReleaseStart()
    {
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
        t0 = clock.ObservedTime; rt0 = Time.unscaledTime;
    }
    private static void ReleaseFinish()
    {
        t1 = clock.ObservedTime; rt1 = Time.unscaledTime;
        rateRelease = (float)((t1 - t0) / Mathf.Max(rt1 - rt0, 0.0001f));
        bool ok = Mathf.Abs(rateRelease - clock.MinutesPerRealSecond) < 1.5f && !clock.IsAccelerating;
        Say("NORTH RELEASED: clock advancing " + F(rateRelease) + " game-min/s (base " + F(clock.MinutesPerRealSecond) +
            "), IsAccelerating=" + clock.IsAccelerating + " -> " + (ok ? "PASS (acceleration stops on release)" : "FAIL"));
        if (!ok) Fail("clock rate after releasing North");
    }

    private static void DayLoopStart()
    {
        visualStates.Clear();
        if (!string.IsNullOrEmpty(lastState)) visualStates.Add(lastState);
        wrapped = false; sawNight = false;
        prevLocal = clock.LocalTimeOfDay; localMin = prevLocal; localMax = prevLocal;
        SetPad(Btn(GamepadButton.North), Vector2.zero, Vector2.zero, 0f);
    }
    private static void DayLoopTick()
    {
        double local = clock.LocalTimeOfDay;
        if (local < localMin) localMin = local;
        if (local > localMax) localMax = local;
        if (!wrapped && prevLocal > 1200d && local < 240d) wrapped = true;
        prevLocal = local;
        string state = clock.VisualStateName;
        if (!string.IsNullOrEmpty(state))
        {
            if (visualStates.Count == 0 || visualStates[visualStates.Count - 1] != state) visualStates.Add(state);
            if (state.IndexOf("Night", StringComparison.OrdinalIgnoreCase) >= 0) sawNight = true;
            if (wrapped && visualStates.Count >= 3 && visualStates[0] == state) nextAt = 0f;
        }
    }
    private static void DayLoopFinish()
    {
        string seq = string.Join(" -> ", visualStates.ToArray());
        bool backToStart = visualStates.Count >= 2 && visualStates[0] == visualStates[visualStates.Count - 1];
        bool ok = wrapped && sawNight && backToStart && !clock.IsAccelerating;
        Say("DAY LOOP VIA NORTH: local time swept " + F(localMin) + " -> " + F(localMax) + " and wrapped=" + wrapped +
            "; visual states: " + seq + " -> " + (ok ? "PASS (day -> night -> day)" : "FAIL"));
        if (!wrapped) Fail("local time never wrapped a full day");
        if (!sawNight) Fail("night state never reached during the accelerated day");
        if (!backToStart) Fail("visual state sequence did not return to the starting state");
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
    }

    private static void EastAliveStart() { SetPad(Btn(GamepadButton.East), Vector2.zero, Vector2.zero, 0f); }
    private static void EastAliveFinish()
    {
        bool ok = !health.IsDead && input.CursorCaptured && Cursor.lockState == CursorLockMode.Locked && input.CanControl;
        Say("EAST WHILE ALIVE: dead=" + health.IsDead + " cursorCaptured=" + input.CursorCaptured +
            " lockState=" + Cursor.lockState + " canControl=" + input.CanControl + " -> " + (ok ? "PASS (cursor not dropped)" : "FAIL"));
        if (!ok) Fail("gamepad East dropped the cursor or control while alive");
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
    }

    private static void HotplugStart()
    {
        InputSystem.RemoveDevice(pad);
        pad = InputSystem.AddDevice<Gamepad>("AuraVirtualGamepad");
        Say("HOT-PLUG: removed the virtual pad and added a replacement without an exception.");
    }
    private static void HotplugFinish()
    {
        bool ok = pad != null && pad.added && pad.enabled;
        Say("HOT-PLUG DEVICE: present=" + (pad != null) + " added=" + (pad != null && pad.added) +
            " enabled=" + (pad != null && pad.enabled) + " -> " + (ok ? "PASS" : "FAIL"));
        if (!ok) Fail("replacement gamepad did not come up");
    }

    private static void HotplugMoveStart() { ResetPlayer(); SetPad(0, new Vector2(0f, 1f), Vector2.zero, 0f); }
    private static void HotplugMoveFinish()
    {
        speedHotplug = FlatSpeed();
        bool ok = Mathf.Abs(speedHotplug - controller.WalkSpeed) < 0.5f;
        Say("MOVE ON THE RE-ADDED PAD: speed=" + F(speedHotplug) + " -> " + (ok ? "PASS (hot-plugged pad drives the player)" : "FAIL"));
        if (!ok) Fail("hot-plugged pad did not drive the player");
    }

    private static void EnemyOffStart()
    {
        ResetPlayer();
        enemySumOff = 0f; enemyCountOff = 0;
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
        foreach (EnemyController b in UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)) b.enabled = true;
        foreach (UnityEngine.AI.NavMeshAgent a in UnityEngine.Object.FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None)) a.enabled = true;
    }
    private static void EnemyOffTick()
    {
        foreach (UnityEngine.AI.NavMeshAgent a in UnityEngine.Object.FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None))
            if (a.enabled && a.isOnNavMesh) { enemySumOff += a.velocity.magnitude; enemyCountOff++; }
    }
    private static void EnemyOffFinish()
    {
        Say("ENEMY MOVEMENT, CLOCK IDLE: samples=" + enemyCountOff + " meanAgentSpeed=" + F(enemyCountOff > 0 ? enemySumOff / enemyCountOff : 0f));
    }

    private static void EnemyOnStart()
    {
        enemySumOn = 0f; enemyCountOn = 0;
        SetPad(Btn(GamepadButton.North), Vector2.zero, Vector2.zero, 0f);
    }
    private static void EnemyOnTick()
    {
        foreach (UnityEngine.AI.NavMeshAgent a in UnityEngine.Object.FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None))
            if (a.enabled && a.isOnNavMesh) { enemySumOn += a.velocity.magnitude; enemyCountOn++; }
    }
    private static void EnemyOnFinish()
    {
        float off = enemyCountOff > 0 ? enemySumOff / enemyCountOff : 0f;
        float on = enemyCountOn > 0 ? enemySumOn / enemyCountOn : 0f;
        bool ok = off > 0.05f && on > 0.05f && Mathf.Abs(on - off) / off < 0.35f;
        Say("ENEMY MOVEMENT WITH NORTH HELD: meanAgentSpeed=" + F(on) + " vs idle " + F(off) + " (accel=" + clock.IsAccelerating +
            ") -> " + (ok ? "PASS (enemy speed unchanged)" : "FAIL"));
        if (!ok) Fail("enemy movement speed changed while the clock accelerated");
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
        foreach (EnemyController b in UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None)) b.enabled = false;
        foreach (UnityEngine.AI.NavMeshAgent a in UnityEngine.Object.FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None)) a.enabled = false;
    }

    private static void KeyboardMoveStart() { ResetPlayer(); SetPad(0, Vector2.zero, Vector2.zero, 0f); SetKeys(Key.W); }
    private static void KeyboardMoveFinish()
    {
        speedKeyboard = FlatSpeed();
        bool ok = Mathf.Abs(speedKeyboard - controller.WalkSpeed) < 0.5f;
        Say("KEYBOARD W: speed=" + F(speedKeyboard) + " -> " + (ok ? "PASS (keyboard movement still works)" : "FAIL"));
        if (!ok) Fail("keyboard movement regression");
        SetKeys();
    }

    private static void KeyboardJumpStart()
    {
        ResetPlayer();
        jumpArmed = false;
        jumpArmAt = Time.unscaledTime + 0.3f;
        jumpGroundY = player.transform.position.y;
        jumpPeak = jumpGroundY; jumpLastV = 0f; jumpStarts = 0;
        SetKeys();
    }
    private static void KeyboardJumpTick()
    {
        if (!jumpArmed && Time.unscaledTime >= jumpArmAt)
        {
            jumpArmed = true;
            jumpGroundY = player.transform.position.y;
            jumpPeak = jumpGroundY; jumpLastV = controller.VerticalSpeed; jumpStarts = 0;
            SetKeys(Key.Space);
        }
        if (player.transform.position.y > jumpPeak) jumpPeak = player.transform.position.y;
        float v = controller.VerticalSpeed;
        if (v > 3f && jumpLastV <= 3f) jumpStarts++;
        jumpLastV = v;
    }
    private static void KeyboardJumpFinish()
    {
        float height = jumpPeak - jumpGroundY;
        bool ok = height > 0.75f && height < 1.35f && jumpStarts == 1;
        Say("KEYBOARD SPACE: peakHeight=" + F(height) + " m jumpStarts=" + jumpStarts + " -> " + (ok ? "PASS (single ~1 m jump)" : "FAIL"));
        if (!ok) Fail("keyboard jump regression");
        SetKeys();
    }

    private static void DeathStart()
    {
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
        tDead = clock.ObservedTime;
        health.TakeDamage(health.MaxHealth + 1f);
        Say("DEATH: killed the player at " + F(tDead) + " absolute minutes (deathCount=" + health.DeathCount + ")");
    }
    private static void DeathFinish()
    {
        bool ok = health.IsDead && !input.CanControl && !input.CursorCaptured && !clock.IsAccelerating;
        Say("DEATH STATE: dead=" + health.IsDead + " canControl=" + input.CanControl + " cursorCaptured=" + input.CursorCaptured +
            " accelerating=" + clock.IsAccelerating + " -> " + (ok ? "PASS (input released, clock idle)" : "FAIL"));
        if (!ok) Fail("death did not release control cleanly");
    }

    private static void ClockSuspendStart() { t0 = clock.ObservedTime; rt0 = Time.unscaledTime; }
    private static void ClockSuspendFinish()
    {
        t1 = clock.ObservedTime; rt1 = Time.unscaledTime;
        bool ok = Math.Abs(t1 - t0) < 0.001d;
        Say("CLOCK WHILE DEAD: advanced " + F(t1 - t0) + " game-min over " + F(rt1 - rt0) + " s real -> " +
            (ok ? "PASS (clock suspended, never rewound)" : "FAIL"));
        if (!ok) Fail("clock kept advancing or rewound while dead");
    }

    private static void RetryStart() { SetPad(Btn(GamepadButton.East), Vector2.zero, Vector2.zero, 0f); }
    private static void RetryFinish()
    {
        bool retrying = health != null && (health.RetryInProgress || health.IsDead);
        Say("EAST WHILE DEAD: retry requested=" + retrying + " (preserved time " + F(tDead) + " absolute minutes)");
        if (!retrying) Fail("gamepad East did not start the retry while dead");
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
    }

    private static void WaitReloadStart() { reloadedInput = null; }
    private static void WaitReloadTick()
    {
        if (reloadedInput != null) return;
        FpsInput found = UnityEngine.Object.FindFirstObjectByType<FpsInput>();
        if (found == null) return;
        if (!found.CanControl) return;
        reloadedInput = found;
        tReloaded = GameSession.Instance != null ? GameSession.Instance.CurrentTime : 0d;
        nextAt = 0f;
    }

    private static void Complete()
    {
        bool reloadOk = reloadedInput != null;
        bool timeOk = reloadOk && tReloaded >= tDead - 0.001d && tReloaded < tDead + 600d;
        Say("AFTER RETRY: player respawned=" + reloadOk + " session time=" + F(tReloaded) + " (was " + F(tDead) + " at death, new run starts at " +
            F(GameSession.NewRunTime) + ") -> " + (timeOk ? "PASS (absolute clock preserved, not reset)" : "FAIL"));
        if (!reloadOk) Fail("scene never came back with a controllable player after retry");
        if (!timeOk) Fail("GameSession time was not preserved across the retry");

        bool scaleOk = tsMin == 1f && tsMax == 1f;
        Say("TIME SCALE ACROSS THE WHOLE RUN: min=" + F(tsMin) + " max=" + F(tsMax) + " -> " + (scaleOk ? "PASS (always 1)" : "FAIL"));
        if (!scaleOk) Fail("Time.timeScale left 1 during the run");

        bool statesOk = visualStates.Count >= 3;
        Say("VISUAL STATE SEQUENCE: " + string.Join(" -> ", visualStates.ToArray()) + " -> " + (statesOk ? "PASS" : "FAIL"));
        if (!statesOk) Fail("day/night visual states never cycled");
    }
}
