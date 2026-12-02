using System.Collections.Generic;
using JuegoTI.Game;
using JuegoTI.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JuegoTI.Player
{
    [DefaultExecutionOrder(-960)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(PlayerHealth))]
    public sealed class FpsInput : MonoBehaviour
    {
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private DayNightCycle clock;
        [Tooltip("Processed left-stick magnitude (after the binding's stickDeadzone) a gamepad sprint latch needs to engage.")]
        [SerializeField, Min(0)] private float gamepadSprintPressThreshold = .2f;
        [Tooltip("Processed left-stick magnitude at or below which the gamepad sprint latch clears again.")]
        [SerializeField, Min(0)] private float gamepadSprintResetThreshold = .1f;
        private readonly List<InputAction> owned = new List<InputAction>();
        private InputAction move, moveStick, lookMouse, lookStick, attack, sprint, sprintStick, jump, accelerate, restart, cancel;
        private PlayerHealth health;
        private Vector2 lookDelta;
        private bool jumpQueued, restartQueued, cancelQueued, attackQueued, reloadQueued, dashQueued, pauseToggleQueued;
        private bool captured, hasFocus = true, requireBoostRelease = true, requireAttackRelease = true;
        // Movement-latched gamepad sprint: one L3 press covers the current continuous movement sequence only.
        private bool gamepadSprintLatched, gamepadSprintLatchRequested;
        public bool CanControl => captured && hasFocus && health != null && !health.IsDead && !GamePauseState.BlocksGameplayInput;
        public bool CursorCaptured => captured;
        public DayNightCycle Clock => clock;
        public int OwnedActionCount => owned.Count;
        public Vector2 Move => CanControl && move != null ? Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1) : Vector2.zero;
        public bool GamepadSprintLatched => gamepadSprintLatched;
        public float GamepadMoveMagnitude => moveStick != null && moveStick.enabled ? Vector2.ClampMagnitude(moveStick.ReadValue<Vector2>(), 1).magnitude : 0f;
        public float GamepadSprintPressThreshold => gamepadSprintPressThreshold;
        public float GamepadSprintResetThreshold => gamepadSprintResetThreshold;
        // Keyboard Shift stays hold-to-sprint; the gamepad only contributes while its latch is set. Both feed the
        // same single speed choice in FpsPlayerController, so no movement value changes.
        public bool SprintHeld => CanControl && ((sprint != null && sprint.IsPressed()) || gamepadSprintLatched);
        public bool AttackHeld => CanControl && !requireAttackRelease && attack != null && attack.IsPressed();
        public bool AimHeld => CanControl && (
            (Mouse.current != null && Mouse.current.rightButton.isPressed) ||
            (Gamepad.current != null && Gamepad.current.leftTrigger.ReadValue() > 0.35f));
        public bool ExternalPauseHandlerAttached { get; set; }

        private void Awake() { health = GetComponent<PlayerHealth>(); }
        private void OnEnable()
        {
            if (inputActions == null) { Debug.LogError("[Input] Assign the project input action asset.", this); enabled = false; return; }
            // Gameplay actions are cloned without a binding mask, so the keyboard/mouse bindings and every generic
            // <Gamepad> binding stay live on the same action at the same time. That gives simultaneous input and
            // hot-plugging for free: there is no control-scheme switch and no device is ever locked out.
            move = Clone("Player/Move"); attack = Clone("Player/Attack");
            sprint = Clone("Player/Sprint"); jump = Clone("Player/Jump"); accelerate = Clone("Player/AccelerateTime");
            restart = Clone("Player/Restart");
            // L3 is a one-press-per-movement-sequence sprint, so it needs gamepad-only views of Sprint and Move:
            // the latch is driven by the stick click alone and is released by the stick itself returning to
            // neutral. Masking keeps keyboard Shift out of the latch and the latch out of keyboard Shift.
            sprintStick = Clone("Player/Sprint", "Gamepad");
            moveStick = Clone("Player/Move", "Gamepad");
            // Look is the one action needing per-device handling: the pointer reports a per-frame delta while a
            // stick reports a held deflection, so it is cloned per group and converted differently downstream.
            lookMouse = Clone("Player/Look", "Keyboard&Mouse");
            lookStick = Clone("Player/Look", "Gamepad");
            // Cancel stays pointer/keyboard-only: the gamepad east button is the retry button and must never
            // drop the cursor while the player is alive.
            cancel = Clone("UI/Cancel", "Keyboard&Mouse");
            lookMouse.performed += OnMouseLook; jump.performed += OnJump; restart.performed += OnRestart;
            cancel.performed += OnCancel; attack.performed += OnAttack; sprintStick.performed += OnGamepadSprint;
            health.Died += OnDeath;
            foreach (InputAction action in owned) action.Enable();
            requireBoostRelease = requireAttackRelease = true;
            gamepadSprintLatched = gamepadSprintLatchRequested = false;
            if (clock != null) clock.UseExternalAccelerationInput(true);
        }
        private InputAction Clone(string path) { return Clone(path, null); }
        private InputAction Clone(string path, string group)
        {
            InputAction action = inputActions.FindAction(path, true).Clone();
            action.bindingMask = string.IsNullOrEmpty(group) ? (InputBinding?)null : InputBinding.MaskByGroup(group);
            if (action.type == InputActionType.Button) action.wantsInitialStateCheck = false;
            owned.Add(action);
            return action;
        }
        private void Start()
        {
            if (clock == null)
            {
                foreach (GameObject root in gameObject.scene.GetRootGameObjects())
                { clock = root.GetComponentInChildren<DayNightCycle>(); if (clock != null) break; }
            }
            if (clock == null) { Debug.LogError("[Input] No scene-local day/night presenter.", this); enabled = false; return; }
            clock.UseExternalAccelerationInput(true);
            SetCursorCaptured(!health.IsDead);
        }
        private void Update()
        {
            if (!attack.IsPressed()) requireAttackRelease = false;
            if (!accelerate.IsPressed()) requireBoostRelease = false;

            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;

            if ((kb != null && kb.escapeKey.wasPressedThisFrame) ||
                (pad != null && pad.startButton.wasPressedThisFrame))
            {
                pauseToggleQueued = true;
            }

            if (CanControl)
            {
                if ((kb != null && kb.rKey.wasPressedThisFrame) ||
                    (pad != null && pad.buttonWest.wasPressedThisFrame))
                {
                    reloadQueued = true;
                }

                if ((kb != null && (kb.qKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame)) ||
                    (pad != null && pad.leftShoulder.wasPressedThisFrame))
                {
                    dashQueued = true;
                }
            }

            if (cancelQueued)
            {
                cancelQueued = false;
                if (!ExternalPauseHandlerAttached) SetCursorCaptured(false);
            }
            if (attackQueued)
            {
                attackQueued = false;
                if (!captured && !health.IsDead && hasFocus && !GamePauseState.BlocksGameplayInput)
                    SetCursorCaptured(true);
            }
            if (restartQueued) { restartQueued = false; if (health.IsDead) health.RetryCurrentLevel(); }
            UpdateGamepadSprintLatch();
            if (clock != null) clock.SetAccelerationHeld(CanControl && !requireBoostRelease && accelerate.IsPressed());
        }
        // The latch belongs to one continuous movement sequence. It engages on an L3 press only while the stick
        // is genuinely displaced, and it drops as soon as the stick is back in its neutral region - so death,
        // a controller disconnect, a retry or losing gameplay input can never leave a sprint stuck on.
        private void UpdateGamepadSprintLatch()
        {
            if (!CanControl || sprintStick == null)
            {
                gamepadSprintLatched = gamepadSprintLatchRequested = false;
                return;
            }
            float magnitude = GamepadMoveMagnitude;
            if (magnitude <= gamepadSprintResetThreshold) gamepadSprintLatched = false;
            else if (gamepadSprintLatchRequested && magnitude >= gamepadSprintPressThreshold) gamepadSprintLatched = true;
            if (gamepadSprintLatchRequested && !gamepadSprintLatched)
                Debug.Log($"[Input] Gamepad sprint press ignored: stick magnitude {magnitude:0.00} is not displaced.", this);
            gamepadSprintLatchRequested = false;
        }
        // Pointer delta in pixels for this frame; the controller scales it by its mouse sensitivity (unchanged).
        public Vector2 ConsumeLook()
        { Vector2 value = CanControl ? lookDelta : Vector2.zero; lookDelta = Vector2.zero; return value; }
        // Held right-stick deflection in [-1,1]. This is an angular *rate*, so the caller multiplies it by
        // Time.deltaTime and a degrees-per-second sensitivity - never by the pointer's per-delta pixel factor.
        public Vector2 ConsumeStickLook()
        {
            if (!CanControl || lookStick == null || !lookStick.enabled) return Vector2.zero;
            return Vector2.ClampMagnitude(lookStick.ReadValue<Vector2>(), 1f);
        }
        public bool ConsumeJump()
        { bool value = CanControl && jumpQueued; jumpQueued = false; return value; }
        public bool ConsumeReload()
        { bool value = CanControl && reloadQueued; reloadQueued = false; return value; }
        public bool ConsumeDash()
        { bool value = CanControl && dashQueued; dashQueued = false; return value; }
        public bool ConsumePauseToggle()
        { bool value = pauseToggleQueued; pauseToggleQueued = false; return value; }
        private void OnMouseLook(InputAction.CallbackContext context)
        { Vector2 value = context.ReadValue<Vector2>(); if (CanControl && value.sqrMagnitude > 0) lookDelta = value; }
        private void OnJump(InputAction.CallbackContext context) { if (CanControl) jumpQueued = true; }
        private void OnGamepadSprint(InputAction.CallbackContext context) { if (CanControl) gamepadSprintLatchRequested = true; }
        private void OnRestart(InputAction.CallbackContext context) { if (health.IsDead) restartQueued = true; }
        private void OnCancel(InputAction.CallbackContext context) { cancelQueued = true; }
        private void OnAttack(InputAction.CallbackContext context) { attackQueued = true; }

        public void SetCursorCaptured(bool value)
        {
            captured = value && health != null && !health.IsDead && hasFocus && !GamePauseState.BlocksGameplayInput;
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
            lookDelta = Vector2.zero; jumpQueued = false; reloadQueued = false; dashQueued = false;
            requireBoostRelease = requireAttackRelease = true;
            gamepadSprintLatched = gamepadSprintLatchRequested = false;
            if (clock != null) clock.SetAccelerationHeld(false);
        }
        private void OnDeath()
        {
            SetCursorCaptured(false);
            foreach (InputAction action in owned) if (action != restart && action != cancel) action.Disable();
            if (clock != null) clock.SetClockSuspended(true);
        }
        private void OnApplicationFocus(bool focused)
        { hasFocus = focused; if (!focused) SetCursorCaptured(false); }
        private void OnDisable()
        {
            if (health != null) health.Died -= OnDeath;
            if (clock != null) { clock.SetAccelerationHeld(false); clock.UseExternalAccelerationInput(false); }
            if (lookMouse != null) lookMouse.performed -= OnMouseLook;
            if (jump != null) jump.performed -= OnJump;
            if (restart != null) restart.performed -= OnRestart;
            if (cancel != null) cancel.performed -= OnCancel;
            if (attack != null) attack.performed -= OnAttack;
            if (sprintStick != null) sprintStick.performed -= OnGamepadSprint;
            foreach (InputAction action in owned) { action.Disable(); action.Dispose(); }
            owned.Clear();
            lookDelta = Vector2.zero; jumpQueued = restartQueued = cancelQueued = attackQueued = false;
            gamepadSprintLatched = gamepadSprintLatchRequested = false;
            captured = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }
    }
}
