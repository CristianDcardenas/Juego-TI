using System.Collections.Generic;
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
        private readonly List<InputAction> owned = new List<InputAction>();
        private InputAction move, look, attack, sprint, jump, accelerate, restart, cancel;
        private PlayerHealth health;
        private Vector2 lookDelta;
        private bool jumpQueued, restartQueued, cancelQueued, attackQueued;
        private bool captured, hasFocus = true, requireBoostRelease = true, requireAttackRelease = true;
        public bool CanControl => captured && hasFocus && health != null && !health.IsDead;
        public bool CursorCaptured => captured;
        public DayNightCycle Clock => clock;
        public int OwnedActionCount => owned.Count;
        public Vector2 Move => CanControl && move != null ? Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1) : Vector2.zero;
        public bool SprintHeld => CanControl && sprint != null && sprint.IsPressed();
        public bool AttackHeld => CanControl && !requireAttackRelease && attack != null && attack.IsPressed();

        private void Awake() { health = GetComponent<PlayerHealth>(); }
        private void OnEnable()
        {
            if (inputActions == null) { Debug.LogError("[Input] Assign the project input action asset.", this); enabled = false; return; }
            move = Clone("Player/Move"); look = Clone("Player/Look"); attack = Clone("Player/Attack");
            sprint = Clone("Player/Sprint"); jump = Clone("Player/Jump"); accelerate = Clone("Player/AccelerateTime");
            restart = Clone("Player/Restart"); cancel = Clone("UI/Cancel");
            look.performed += OnLook; jump.performed += OnJump; restart.performed += OnRestart;
            cancel.performed += OnCancel; attack.performed += OnAttack;
            health.Died += OnDeath;
            foreach (InputAction action in owned) action.Enable();
            requireBoostRelease = requireAttackRelease = true;
            if (clock != null) clock.UseExternalAccelerationInput(true);
        }
        private InputAction Clone(string path)
        {
            InputAction action = inputActions.FindAction(path, true).Clone();
            action.bindingMask = InputBinding.MaskByGroup("Keyboard&Mouse");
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
            if (cancelQueued) { cancelQueued = false; SetCursorCaptured(false); }
            if (attackQueued) { attackQueued = false; if (!captured && !health.IsDead && hasFocus) SetCursorCaptured(true); }
            if (restartQueued) { restartQueued = false; if (health.IsDead) health.RetryCurrentLevel(); }
            if (clock != null) clock.SetAccelerationHeld(CanControl && !requireBoostRelease && accelerate.IsPressed());
        }
        public Vector2 ConsumeLook()
        { Vector2 value = CanControl ? lookDelta : Vector2.zero; lookDelta = Vector2.zero; return value; }
        public bool ConsumeJump()
        { bool value = CanControl && jumpQueued; jumpQueued = false; return value; }
        private void OnLook(InputAction.CallbackContext context)
        { Vector2 value = context.ReadValue<Vector2>(); if (CanControl && value.sqrMagnitude > 0) lookDelta = value; }
        private void OnJump(InputAction.CallbackContext context) { if (CanControl) jumpQueued = true; }
        private void OnRestart(InputAction.CallbackContext context) { if (health.IsDead) restartQueued = true; }
        private void OnCancel(InputAction.CallbackContext context) { cancelQueued = true; }
        private void OnAttack(InputAction.CallbackContext context) { attackQueued = true; }

        public void SetCursorCaptured(bool value)
        {
            captured = value && health != null && !health.IsDead && hasFocus;
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
            lookDelta = Vector2.zero; jumpQueued = false;
            requireBoostRelease = requireAttackRelease = true;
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
            if (look != null) look.performed -= OnLook;
            if (jump != null) jump.performed -= OnJump;
            if (restart != null) restart.performed -= OnRestart;
            if (cancel != null) cancel.performed -= OnCancel;
            if (attack != null) attack.performed -= OnAttack;
            foreach (InputAction action in owned) { action.Disable(); action.Dispose(); }
            owned.Clear();
            lookDelta = Vector2.zero; jumpQueued = restartQueued = cancelQueued = attackQueued = false;
            captured = false; Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }
    }
}
