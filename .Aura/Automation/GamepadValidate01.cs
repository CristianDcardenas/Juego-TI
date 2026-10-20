using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using JuegoTI.Combat;
using JuegoTI.Enemies;
using JuegoTI.Game;
using JuegoTI.Player;
using JuegoTI.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;

// Part 1: proves the generic <Gamepad> control path drives the real gameplay systems.
// Hardware detected: XInput "Xbox Controller". A virtual base-layout <Gamepad> is used to inject
// deterministic stick/button/trigger state; the physical device's layout is checked against every
// bound <Gamepad>/... path separately, so the two claims stay distinct.
public static class GamepadValidate01
{
    private static readonly List<string> report = new List<string>();
    private static readonly List<string> fails = new List<string>();
    private static readonly List<double> shotTimes = new List<double>();

    private static Gamepad pad;
    private static InputDevice physical;
    private static GameObject player;
    private static CharacterController character;
    private static FpsPlayerController controller;
    private static FpsInput input;
    private static HitscanWeapon weapon;
    private static PlayerHealth health;
    private static Camera cam;
    private static EnemyHealth enemy;
    private static FieldInfo pitchField, attackField, releaseField, focusField;
    private static Vector2 wantLeft, wantRight;
    private static float wantTrigger;
    private static bool controlOk = true, appliedOk = true;
    private static readonly List<EnemyController> frozenBrains = new List<EnemyController>();
    private static readonly List<UnityEngine.AI.NavMeshAgent> frozenAgents = new List<UnityEngine.AI.NavMeshAgent>();
    private static float jumpArmAt, groundY;
    private static bool jumpArmed;

    private static Action[] starts;
    private static Action[] ticks;
    private static Action[] finishes;
    private static float[] durations;
    private static int index = -1;
    private static float nextAt;
    private static float enterTime;
    private static bool running;

    private static Vector3 anchorPos;
    private static float anchorYaw;
    private static Vector3 posStart;
    private static Vector3 rightStart;
    private static float yawStart;
    private static float pitchStart;
    private static float peakY;
    private static float lastVertical;
    private static int jumpStarts;
    private static float hpStart;
    private static int shotsStart;
    private static bool aimOk;
    private static int enemyHits;
    private static float enemyTotal, enemyLast, enemyHp;

    private static void Say(string s) { report.Add(s); Debug.Log("[GP1] " + s); }
    private static void Fail(string s) { fails.Add(s); Debug.Log("[GP1] FAIL " + s); }
    private static float Elapsed { get { return Time.unscaledTime - enterTime; } }

    // GamepadButton values are bit *indices*, not masks (South = 6, LeftStick = 8, North = 4, East = 5), because the
    // Gamepad layout feeds them straight into InputControlAttribute.bit. Casting the enum to uint - which is what this
    // harness originally did - therefore set unrelated dpad bits and left every face / stick button unpressed.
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
        wantLeft = leftStick; wantRight = rightStick; wantTrigger = rightTrigger;
        InputSystem.QueueStateEvent(pad, state);
    }

    private static void ResetPlayer()
    {
        character.enabled = false;
        player.transform.position = anchorPos;
        player.transform.rotation = Quaternion.Euler(0f, anchorYaw, 0f);
        character.enabled = true;
        pitchField.SetValue(controller, 0f);
    }

    private static float FlatSpeed()
    {
        Vector3 d = player.transform.position - posStart;
        d.y = 0f;
        float t = Mathf.Max(Elapsed, 0.0001f);
        return d.magnitude / t;
    }

    private static float ForwardDot()
    {
        Vector3 d = player.transform.position - posStart;
        d.y = 0f;
        if (d.sqrMagnitude < 0.000001f) return 0f;
        Vector3 fwd = Quaternion.Euler(0f, yawStart, 0f) * Vector3.forward;
        return Vector3.Dot(d.normalized, fwd);
    }

    private static float RightDot()
    {
        Vector3 d = player.transform.position - posStart;
        d.y = 0f;
        if (d.sqrMagnitude < 0.000001f) return 0f;
        return Vector3.Dot(d.normalized, rightStart);
    }

    private static string F(double v) { return v.ToString("F3"); }

    public static void Execute()
    {
        if (!Application.isPlaying) { Debug.LogError("[GP1] Enter Play Mode first."); return; }

        input = UnityEngine.Object.FindFirstObjectByType<FpsInput>();
        if (input == null) { Debug.LogError("[GP1] No FpsInput in the active scene."); return; }
        player = input.gameObject;
        health = player.GetComponent<PlayerHealth>();
        controller = player.GetComponent<FpsPlayerController>();
        weapon = player.GetComponent<HitscanWeapon>();
        character = player.GetComponent<CharacterController>();
        cam = Camera.main;
        pitchField = typeof(FpsPlayerController).GetField("pitch", BindingFlags.Instance | BindingFlags.NonPublic);
        attackField = typeof(FpsInput).GetField("attack", BindingFlags.Instance | BindingFlags.NonPublic);
        releaseField = typeof(FpsInput).GetField("requireAttackRelease", BindingFlags.Instance | BindingFlags.NonPublic);
        focusField = typeof(FpsInput).GetField("hasFocus", BindingFlags.Instance | BindingFlags.NonPublic);

        // Drop any virtual pad left behind by an earlier session, then resolve the real backend gamepad only.
        // A backends-polled device always reports an interface name (XInput / RawInput / HID); a synthetic one is empty.
        var stale = new List<InputDevice>();
        foreach (InputDevice d in InputSystem.devices)
            if (d is Gamepad && string.IsNullOrEmpty(d.description.interfaceName)) stale.Add(d);
        foreach (InputDevice d in stale) { Debug.Log("[GP1] removing stale virtual device '" + d.displayName + "'"); InputSystem.RemoveDevice(d); }
        physical = null;
        foreach (InputDevice d in InputSystem.devices)
        {
            if (!(d is Gamepad)) continue;
            if (string.IsNullOrEmpty(d.description.interfaceName)) continue;
            physical = d;
        }

        if (health == null || health.IsDead)
        {
            Debug.LogError("[GP1] ABORT: the player was already dead before the harness could arm (enemy melee in the gap " +
                           "between Play and script execution). Restart Play Mode and re-run - the script compile is now cached.");
            return;
        }
        health.Heal(health.MaxHealth);

        pad = InputSystem.AddDevice<Gamepad>("AuraVirtualGamepad");
        if (physical != null) InputSystem.DisableDevice(physical, false);

        weapon.ShotFired += OnShot;
        input.SetCursorCaptured(true);

        anchorPos = player.transform.position;
        anchorYaw = player.transform.eulerAngles.y;

        var sb = new StringBuilder();
        sb.AppendLine("--- DEVICES ---");
        foreach (InputDevice d in InputSystem.devices)
            sb.AppendLine("device '" + d.displayName + "' layout='" + d.layout + "' interface='" + d.description.interfaceName + "' enabled=" + d.enabled);
        sb.AppendLine("physical gamepad = " + (physical == null ? "NONE" : physical.displayName + " / " + physical.layout + " / " + physical.description.interfaceName));
        sb.AppendLine("--- PHYSICAL DEVICE RESOLVES THESE BINDING PATHS ---");
        sb.Append(CheckPaths(physical));
        sb.AppendLine("--- INVARIANTS ---");
        sb.AppendLine("damage=" + weapon.Damage + " fireInterval=" + weapon.FireInterval + " hitMask=" + weapon.HitMask.value +
                      " timeScale=" + Time.timeScale);
        sb.AppendLine("walk=" + controller.WalkSpeed + " sprint=" + controller.SprintSpeed + " jump=" + controller.JumpHeight +
                      " pitchLimit(read via clamp test)");
        Say(sb.ToString().TrimEnd());

        FreezeEnemies();

        // ---- clock / retry reference ----
        Say("CanControl=" + input.CanControl + " CursorCaptured=" + input.CursorCaptured + " scene=" + player.scene.name);

        starts = new Action[]
        {
            null,                       // 0 setup (already done above)
            RestStart,                  // 1 rest
            MoveFwdStart, MoveBackStart, MoveLeftStart, MoveRightStart, DiagStart, MoveStop,
            YawRightStart, YawLeftStart, YawRestStart,
            PitchUpStart, PitchClampUpStart, PitchClampDownStart,
            SprintStart,
            JumpStart,
            AimStart, TriggerStart, TriggerReleaseStart,
            null
        };
        finishes = new Action[]
        {
            null,
            RestFinish,
            MoveFwdFinish, MoveBackFinish, MoveLeftFinish, MoveRightFinish, DiagFinish, MoveStopFinish,
            YawRightFinish, YawLeftFinish, YawRestFinish,
            PitchUpFinish, PitchClampUpFinish, PitchClampDownFinish,
            SprintFinish,
            JumpFinish,
            AimFinish, TriggerFinish, TriggerReleaseFinish,
            Complete
        };
        ticks = new Action[]
        {
            null, null, null, null, null, null, null, null, null, null, null, null, null, null, null,
            JumpTick,
            null, TriggerTick, null, null
        };
        durations = new float[] { 0.25f, 0.8f, 0.6f, 0.6f, 0.6f, 0.6f, 0.6f, 0.5f, 0.5f, 0.5f, 0.5f,
                                  0.7f, 1.5f, 1.5f, 0.6f, 1.6f, 0.3f, 1.1f, 0.4f, 0f };

        index = 0;
        running = true;
        enterTime = Time.unscaledTime;
        nextAt = enterTime;
        EditorApplication.update += Pump;
    }

    private static void OnShot(double t) { shotTimes.Add(t); }

    // Wave enemies converge on the anchor within a few seconds and physically block the CharacterController, which
    // turns every later speed measurement into a collision test. Brains and agents are parked for the duration so
    // the scripted stick input is the only thing that moves anybody; everything is restored in Stop().
    private static void FreezeEnemies()
    {
        foreach (EnemyController brain in UnityEngine.Object.FindObjectsByType<EnemyController>(FindObjectsSortMode.None))
            if (brain.enabled) { brain.enabled = false; frozenBrains.Add(brain); }
        foreach (UnityEngine.AI.NavMeshAgent agent in UnityEngine.Object.FindObjectsByType<UnityEngine.AI.NavMeshAgent>(FindObjectsSortMode.None))
            if (agent.enabled) { agent.enabled = false; frozenAgents.Add(agent); }
        Say("FROZEN FOR TEST: " + frozenBrains.Count + " enemy brains, " + frozenAgents.Count + " NavMeshAgents.");
    }
    private static void UnfreezeEnemies()
    {
        for (int i = 0; i < frozenBrains.Count; i++) if (frozenBrains[i] != null) frozenBrains[i].enabled = true;
        for (int i = 0; i < frozenAgents.Count; i++) if (frozenAgents[i] != null) frozenAgents[i].enabled = true;
        frozenBrains.Clear(); frozenAgents.Clear();
    }

    private static string CheckPaths(InputDevice device)
    {
        if (device == null) return "no physical gamepad present\n";
        var sb = new StringBuilder();
        string[] paths = { "<Gamepad>/leftStick", "<Gamepad>/rightStick", "<Gamepad>/leftStickPress",
                           "<Gamepad>/buttonSouth", "<Gamepad>/buttonNorth", "<Gamepad>/buttonEast",
                           "<Gamepad>/rightTrigger" };
        foreach (string p in paths)
        {
            bool ok = false;
            foreach (InputControl c in device.allControls)
                if (InputControlPath.Matches(p, c)) { ok = true; break; }
            sb.AppendLine(p + " -> " + (ok ? "MATCH" : "NO MATCH"));
            if (!ok) Fail("physical device does not expose " + p);
        }
        return sb.ToString();
    }

    private static void Pump()
    {
        if (!running) return;
        // Editor window focus is not part of the game under test. Losing it raises OnApplicationFocus(false), which
        // clears the capture flag and silently zeroes Move / SprintHeld / AttackHeld for the rest of the run - that is
        // what invalidated the previous run from the "strafe right" phase onward. Focus is forced back on each frame.
        if (focusField != null && !(bool)focusField.GetValue(input)) focusField.SetValue(input, true);
        if (!input.CursorCaptured) { Say("RE-CAPTURED cursor at phase " + index + " (focus was lost)"); input.SetCursorCaptured(true); }
        if (input.CanControl != controlOk)
        { controlOk = input.CanControl; Say("CanControl -> " + controlOk + " at phase " + index + " frame " + Time.frameCount); }
        // Keep the player alive so an enemy melee cannot invalidate later phases mid-run.
        if (health != null && !health.IsDead && health.CurrentHealth < health.MaxHealth) health.Heal(health.MaxHealth);
        if (health != null && health.IsDead) { Fail("player died during validation - results after this point are invalid"); Stop(); return; }
        if (index >= 0 && index < ticks.Length && ticks[index] != null) ticks[index]();
        // Confirm the queued pad state actually reached the device (one frame after the phase armed, so the first
        // frame's pending event is not reported as a failure).
        if (Time.unscaledTime > enterTime + 0.05f)
        {
            Vector2 l = pad.leftStick.ReadValue(); Vector2 r = pad.rightStick.ReadValue(); float rt = pad.rightTrigger.ReadValue();
            bool applied = Mathf.Abs(l.x - wantLeft.x) < 0.02f && Mathf.Abs(l.y - wantLeft.y) < 0.02f &&
                           Mathf.Abs(r.x - wantRight.x) < 0.02f && Mathf.Abs(r.y - wantRight.y) < 0.02f &&
                           Mathf.Abs(rt - wantTrigger) < 0.05f;
            if (applied != appliedOk)
            {
                appliedOk = applied;
                Say("PAD STATE " + (applied ? "APPLIED" : "NOT APPLIED") + " at phase " + index + ": padLeft=" + l + " wanted=" + wantLeft +
                    " padRightStick=" + r + " wanted=" + wantRight + " padTrigger=" + F(rt) + " wanted=" + F(wantTrigger));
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
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
        if (physical != null) InputSystem.EnableDevice(physical);
        UnfreezeEnemies();
        weapon.ShotFired -= OnShot;
        Debug.Log("[GP1] ==== PART 1 RESULT: " + (fails.Count == 0 ? "ALL PASS" : fails.Count + " FAILURE(S)") + " ====\n" + string.Join("\n", fails.ToArray()));
    }

    // ---------------- phases ----------------

    private static void RestStart()
    {
        ResetPlayer();
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
        posStart = player.transform.position; yawStart = player.transform.eulerAngles.y; pitchStart = controller.Pitch;
    }
    private static void RestFinish()
    {
        Vector3 d = player.transform.position - posStart; d.y = 0f;
        float dyaw = Mathf.Abs(Mathf.DeltaAngle(yawStart, player.transform.eulerAngles.y));
        float dpitch = Mathf.Abs(controller.Pitch - pitchStart);
        bool ok = d.magnitude < 0.02f && dyaw < 0.05f && dpitch < 0.05f;
        Say("LEFT/RIGHT STICK AT REST: move=" + F(d.magnitude) + " yaw=" + F(dyaw) + " pitch=" + F(dpitch) + " -> " + (ok ? "PASS (no drift)" : "FAIL"));
        if (!ok) Fail("stick drift at rest");
    }

    private static void MoveFwdStart() { ResetPlayer(); SetPad(0, new Vector2(0f, 1f), Vector2.zero, 0f); posStart = player.transform.position; yawStart = player.transform.eulerAngles.y; }
    private static void MoveFwdFinish() { float s = FlatSpeed(); bool ok = Mathf.Abs(s - controller.WalkSpeed) < 0.35f && ForwardDot() > 0.95f; Say("LEFT STICK FORWARD: speed=" + F(s) + " fwdDot=" + F(ForwardDot()) + " -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("left stick forward"); }
    private static void MoveBackStart() { ResetPlayer(); SetPad(0, new Vector2(0f, -1f), Vector2.zero, 0f); posStart = player.transform.position; yawStart = player.transform.eulerAngles.y; }
    private static void MoveBackFinish() { float s = FlatSpeed(); bool ok = Mathf.Abs(s - controller.WalkSpeed) < 0.35f && ForwardDot() < -0.95f; Say("LEFT STICK BACK: speed=" + F(s) + " fwdDot=" + F(ForwardDot()) + " -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("left stick back"); }
    private static void MoveLeftStart() { ResetPlayer(); SetPad(0, new Vector2(-1f, 0f), Vector2.zero, 0f); posStart = player.transform.position; yawStart = player.transform.eulerAngles.y; rightStart = player.transform.right; }
    private static void MoveLeftFinish() { float s = FlatSpeed(); bool ok = Mathf.Abs(s - controller.WalkSpeed) < 0.35f && RightDot() < -0.95f; Say("LEFT STICK LEFT (strafe): speed=" + F(s) + " rightDot=" + F(RightDot()) + " -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("left stick strafe left"); }
    private static void MoveRightStart() { ResetPlayer(); SetPad(0, new Vector2(1f, 0f), Vector2.zero, 0f); posStart = player.transform.position; yawStart = player.transform.eulerAngles.y; rightStart = player.transform.right; }
    private static void MoveRightFinish() { float s = FlatSpeed(); bool ok = Mathf.Abs(s - controller.WalkSpeed) < 0.35f && RightDot() > 0.95f; Say("LEFT STICK RIGHT (strafe): speed=" + F(s) + " rightDot=" + F(RightDot()) + " -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("left stick strafe right"); }
    private static void DiagStart() { ResetPlayer(); SetPad(0, new Vector2(0.707f, 0.707f), Vector2.zero, 0f); posStart = player.transform.position; yawStart = player.transform.eulerAngles.y; rightStart = player.transform.right; }
    private static void DiagFinish()
    {
        float mag = input.Move.magnitude;
        float s = FlatSpeed();
        float fwd = ForwardDot();
        float right = RightDot();
        bool ok = Mathf.Abs(s - controller.WalkSpeed) < 0.35f && fwd > 0.6f && right > 0.6f;
        Say("LEFT STICK DIAGONAL (0.707,0.707): worldSpeed=" + F(s) + " fwdDot=" + F(fwd) + " rightDot=" + F(right) +
            " actionMagnitude=" + F(mag) + " -> " + (ok ? "PASS (equal diagonal at walk speed, not faster)" : "FAIL"));
        if (!ok) Fail("diagonal movement");
    }
    private static void MoveStop() { SetPad(0, Vector2.zero, Vector2.zero, 0f); posStart = player.transform.position; }
    private static void MoveStopFinish() { Vector3 d = player.transform.position - posStart; d.y = 0f; bool ok = d.magnitude < 0.05f; Say("LEFT STICK RELEASED: residual move=" + F(d.magnitude) + " -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("residual movement after release"); }

    private static void YawRightStart() { ResetPlayer(); SetPad(0, Vector2.zero, new Vector2(1f, 0f), 0f); yawStart = player.transform.eulerAngles.y; }
    private static void YawRightFinish() { float rate = Mathf.DeltaAngle(yawStart, player.transform.eulerAngles.y) / Mathf.Max(Elapsed, 0.0001f); bool ok = rate > 150f && rate < 230f; Say("RIGHT STICK YAW RIGHT: " + F(rate) + " deg/s (stickSensitivity 190) -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("right stick yaw right rate"); }
    private static void YawLeftStart() { ResetPlayer(); SetPad(0, Vector2.zero, new Vector2(-1f, 0f), 0f); yawStart = player.transform.eulerAngles.y; }
    private static void YawLeftFinish() { float rate = Mathf.DeltaAngle(yawStart, player.transform.eulerAngles.y) / Mathf.Max(Elapsed, 0.0001f); bool ok = rate < -150f && rate > -230f; Say("RIGHT STICK YAW LEFT: " + F(rate) + " deg/s -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("right stick yaw left rate"); }
    private static void YawRestStart() { SetPad(0, Vector2.zero, Vector2.zero, 0f); yawStart = player.transform.eulerAngles.y; pitchStart = controller.Pitch; }
    private static void YawRestFinish() { float dyaw = Mathf.Abs(Mathf.DeltaAngle(yawStart, player.transform.eulerAngles.y)); float dp = Mathf.Abs(controller.Pitch - pitchStart); bool ok = dyaw < 0.05f && dp < 0.05f; Say("RIGHT STICK RELEASED: yaw drift=" + F(dyaw) + " pitch drift=" + F(dp) + " -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("camera drift after stick release"); }

    private static void PitchUpStart() { ResetPlayer(); SetPad(0, Vector2.zero, new Vector2(0f, 1f), 0f); pitchStart = controller.Pitch; }
    private static void PitchUpFinish() { float dp = controller.Pitch - pitchStart; bool ok = dp < -80f; Say("RIGHT STICK PITCH UP: pitch delta=" + F(dp) + " deg (negative = up) -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("pitch up"); }
    private static void PitchClampUpStart() { SetPad(0, Vector2.zero, new Vector2(0f, 1f), 0f); }
    private static void PitchClampUpFinish() { float p = controller.Pitch; bool ok = Mathf.Abs(p + 85f) < 0.6f; Say("PITCH UPPER CLAMP: pitch=" + F(p) + " (limit 85) -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("pitch upper clamp"); }
    private static void PitchClampDownStart() { SetPad(0, Vector2.zero, new Vector2(0f, -1f), 0f); }
    private static void PitchClampDownFinish() { float p = controller.Pitch; bool ok = Mathf.Abs(p - 85f) < 0.6f; Say("PITCH LOWER CLAMP: pitch=" + F(p) + " (limit 85) -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("pitch lower clamp"); }

    private static void SprintStart() { ResetPlayer(); SetPad(Btn(GamepadButton.LeftStick), new Vector2(0f, 1f), Vector2.zero, 0f); posStart = player.transform.position; }
    private static void SprintFinish() { float s = FlatSpeed(); bool ok = Mathf.Abs(s - controller.SprintSpeed) < 0.45f; Say("L3 SPRINT HELD: speed=" + F(s) + " (sprintSpeed " + controller.SprintSpeed + ") -> " + (ok ? "PASS" : "FAIL")); if (!ok) Fail("L3 sprint speed"); SetPad(0, new Vector2(0f, 1f), Vector2.zero, 0f); posStart = player.transform.position; }

    private static void JumpStart()
    {
        ResetPlayer();
        // South cannot be pressed on the teleport frame: ResetPlayer re-enables the CharacterController, so
        // isGrounded is still false for a frame or two and ConsumeJump() would burn the single jump edge on a
        // failed grounded test. Arm one frame later, from JumpTick.
        jumpArmed = false;
        jumpArmAt = Time.unscaledTime + 0.25f;
        groundY = player.transform.position.y;
        peakY = groundY;
        lastVertical = 0f; jumpStarts = 0;
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
    }
    private static void JumpFinish()
    {
        float height = peakY - groundY;
        bool heightOk = height > 0.75f && height < 1.35f;
        bool singleOk = jumpStarts == 1;        Say("SOUTH BUTTON JUMP (held 1.6s): peakHeight=" + F(height) + " m, jumpStarts=" + jumpStarts +
            " -> " + (heightOk && singleOk ? "PASS (single ~1 m jump)" : "FAIL"));
        if (!heightOk) Fail("jump height");
        if (!singleOk) Fail("duplicate jump while South held");
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
    }

    private static void JumpTick()
    {
        if (!jumpArmed && Time.unscaledTime >= jumpArmAt)
        {
            jumpArmed = true;
            groundY = player.transform.position.y;
            peakY = groundY;
            lastVertical = controller.VerticalSpeed;
            jumpStarts = 0;
            SetPad(Btn(GamepadButton.South), Vector2.zero, Vector2.zero, 0f);
        }
        float y = player.transform.position.y;
        if (y > peakY) peakY = y;
        float v = controller.VerticalSpeed;
        if (v > 3f && lastVertical <= 3f) jumpStarts++;
        lastVertical = v;
    }

    private static void AimStart()
    {
        ResetPlayer();
        SetPad(0, Vector2.zero, Vector2.zero, 0f);
        // Level the head immediately. ResetPlayer only writes the pitch field, so cameraRoot still carries last
        // frame's pitched rotation; raycasting from a camera tilted 85 degrees down reports the floor at <1 m as
        // the blocking wall, which is what buried the target inside the ground on the previous run.
        cam.transform.localRotation = Quaternion.identity;
        Physics.SyncTransforms();

        enemy = null;
        aimOk = false;
        EnemyHealth[] all = UnityEngine.Object.FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        foreach (EnemyHealth e in all) if (!e.IsDead) { enemy = e; break; }
        if (enemy == null) { Say("TRIGGER TEST: no live enemy found; cadence only."); return; }

        // Sweep eight headings from the anchor and take the first with a clear horizontal lane, so the target is
        // never placed inside geometry and the shot cannot be swallowed by a wall.
        Vector3 origin = cam.transform.position;
        float bestYaw = anchorYaw, bestClear = 0f, lane = -1f;
        for (int i = 0; i < 8; i++)
        {
            float yaw = anchorYaw + i * 45f;
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float clear = 12f;
            RaycastHit[] hits = Physics.RaycastAll(origin, dir, 12f, weapon.HitMask.value, QueryTriggerInteraction.Ignore);
            foreach (RaycastHit h in hits)
            {
                if (h.collider.transform.IsChildOf(player.transform)) continue;
                if (h.distance < clear) clear = h.distance;
            }
            if (clear >= 3f) { bestYaw = yaw; bestClear = clear; lane = Mathf.Clamp(clear * 0.5f, 1.5f, 4f); break; }
            if (clear > bestClear) { bestClear = clear; bestYaw = yaw; }
        }
        if (lane < 0f) lane = Mathf.Clamp(bestClear * 0.5f, 1f, 2f);

        character.enabled = false;
        player.transform.rotation = Quaternion.Euler(0f, bestYaw, 0f);
        character.enabled = true;
        Physics.SyncTransforms();

        Vector3 fwd = Quaternion.Euler(0f, bestYaw, 0f) * Vector3.forward;
        enemy.transform.position = origin + fwd * lane - Vector3.up * 0.9f;
        Physics.SyncTransforms();

        RaycastHit aimHit;
        aimOk = Physics.Raycast(origin, fwd, out aimHit, lane + 2f, weapon.HitMask.value, QueryTriggerInteraction.Ignore)
                && aimHit.collider.transform.IsChildOf(enemy.transform);

        enemyHits = 0; enemyTotal = 0f; enemyLast = 0f; enemyHp = enemy.CurrentHealth;
        Say("AIM SETUP: heading=" + F(bestYaw) + " lane=" + F(lane) + " m (nearest wall " + F(bestClear) + " m), target=" +
            enemy.name + " hp=" + F(enemy.CurrentHealth) + "/" + F(enemy.MaxHealth) + ", clear line of sight=" + aimOk);
    }
    private static void AimFinish()
    {
        if (enemy == null) return;
        Say("AIM CHECK: enemy hp=" + F(enemy.CurrentHealth) + "/" + F(enemy.MaxHealth) + " hitsBefore=" + enemy.Hits +
            " lineOfSight=" + aimOk);
        if (!aimOk) Fail("could not place the target on a clear firing lane");
    }

    private static void TriggerTick()
    {
        if (enemy == null) return;
        enemyHits = enemy.Hits; enemyTotal = enemy.TotalDamage; enemyLast = enemy.LastDamage; enemyHp = enemy.CurrentHealth;
    }

    private static void TriggerStart()
    {
        shotsStart = weapon.ShotsFired;
        shotTimes.Clear();
        hpStart = enemy != null ? enemy.CurrentHealth : 0f;
        SetPad(0, Vector2.zero, Vector2.zero, 1f);
    }
    private static void TriggerFinish()
    {
        int shots = weapon.ShotsFired - shotsStart;
        InputAction atk = attackField != null ? (InputAction)attackField.GetValue(input) : null;
        bool needRelease = releaseField != null && (bool)releaseField.GetValue(input);
        Say("TRIGGER DIAG: padRightTrigger=" + F(pad.rightTrigger.ReadValue()) +
            " attackIsPressed=" + (atk != null && atk.IsPressed()) +
            " attackValue=" + F(atk != null ? atk.ReadValue<float>() : 0f) +
            " canControl=" + input.CanControl + " requireAttackRelease=" + needRelease +
            " weaponEnabled=" + weapon.enabled + " magazine=" + weapon.Magazine);
        var sb = new StringBuilder();
        sb.Append("RIGHT TRIGGER HELD " + F(Elapsed) + "s: shots=" + shots);
        double minI = double.MaxValue, maxI = 0, sum = 0; int n = 0;
        for (int i = 1; i < shotTimes.Count; i++)
        {
            double dt = shotTimes[i] - shotTimes[i - 1];
            if (dt < minI) minI = dt;
            if (dt > maxI) maxI = dt;
            sum += dt; n++;
        }
        if (n > 0) sb.Append(" interval avg=" + (sum / n).ToString("F4") + " min=" + minI.ToString("F4") + " max=" + maxI.ToString("F4"));
        Say(sb.ToString());
        bool cadenceOk = n >= 2 && Mathf.Abs((float)(sum / n) - 0.25f) < 0.03f;
        Say("FIRE INTERVAL: " + (cadenceOk ? "PASS (0.25 s)" : "FAIL") + ", damage field=" + weapon.Damage);
        if (!cadenceOk) Fail("fire interval under trigger hold");
        if (weapon.Damage != 25f) Fail("weapon damage changed");
        if (enemy != null && enemyHits > 0)
        {
            bool dmgOk = Mathf.Approximately(enemyLast, 25f) && Mathf.Approximately(enemyTotal, 25f * enemyHits);
            Say("DAMAGE: hits=" + enemyHits + " lastDamage=" + F(enemyLast) + " totalDamage=" + F(enemyTotal) +
                " enemyHp=" + F(enemyHp) + " -> " + (dmgOk ? "PASS (exactly 25 per hit)" : "FAIL"));
            if (!dmgOk) Fail("damage per shot != 25");
        }
        else
        {
            Say("DAMAGE: no hits registered on the placed enemy -> FAIL");
            Fail("trigger fire did not damage the placed enemy");
        }
    }
    private static void TriggerReleaseStart() { shotsStart = weapon.ShotsFired; SetPad(0, Vector2.zero, Vector2.zero, 0f); }
    private static void TriggerReleaseFinish()
    {
        int extra = weapon.ShotsFired - shotsStart;
        bool ok = extra <= 1;
        Say("TRIGGER RELEASED: extra shots=" + extra + " -> " + (ok ? "PASS (stops firing)" : "FAIL"));
        if (!ok) Fail("kept firing after trigger release");
        // The target's brain stays parked until Stop() unfreezes everything.
    }

    private static void Complete()
    {
        Debug.Log("[GP1] PART1 REPORT\n" + string.Join("\n", report.ToArray()));
        Debug.Log("[GP1] ==== PART 1 RESULT: " + (fails.Count == 0 ? "ALL PASS" : fails.Count + " FAILURE(S)") + " ====\n" + string.Join("\n", fails.ToArray()));
    }
}
