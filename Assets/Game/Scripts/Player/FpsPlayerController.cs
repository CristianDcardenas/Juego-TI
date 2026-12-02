using System;
using JuegoTI.Game;
using UnityEngine;

namespace JuegoTI.Player
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController), typeof(FpsInput), typeof(PlayerHealth))]
    public sealed class FpsPlayerController : MonoBehaviour
    {
        [SerializeField] private Transform cameraRoot;
        [SerializeField, Min(0)] private float walkSpeed = 4.5f;
        [SerializeField, Min(0)] private float sprintSpeed = 7f;
        [SerializeField, Min(0)] private float jumpHeight = 1f;
        [SerializeField] private float gravity = -19.62f;
        [SerializeField, Min(.001f)] private float mouseSensitivity = .1f;
        [Tooltip("Right-stick look rate in degrees per second at full deflection.")]
        [SerializeField, Min(0)] private float stickSensitivity = 190f;
        [SerializeField, Range(1, 89)] private float pitchLimit = 85f;

        [Header("Tactical Mobility & ADS")]
        [SerializeField, Min(1f)] private float dashSpeed = 16.5f;
        [SerializeField, Min(.05f)] private float dashDuration = .18f;
        [SerializeField, Min(.1f)] private float dashCooldown = 2.2f;
        [SerializeField, Min(0f)] private float dashInvulnerabilitySeconds = .24f;
        [SerializeField, Range(0f, 30f)] private float aimFovReduction = 14f;
        [SerializeField, Range(.1f, 1f)] private float aimSensitivityScale = .58f;
        [SerializeField, Range(.2f, 1f)] private float aimMoveSpeedScale = .72f;

        private CharacterController controller;
        private FpsInput input;
        private PlayerHealth health;
        private Camera gameplayCamera;
        private float verticalSpeed, pitch;

        // Tactical dash, ADS and camera feel runtime state
        private float dashTimeRemaining;
        private float dashCooldownRemaining;
        private float dashInvulnRemaining;
        private Vector3 dashDirection;
        private float aimBlend;
        private float cameraTrauma;
        private float shakeSeed;
        private Vector2 lastLookApplied;
        private float currentHorizontalSpeed;
        private float baseFov = GameSettings.DefaultFieldOfView;

        public float WalkSpeed => walkSpeed;
        public float SprintSpeed => sprintSpeed;
        public float JumpHeight => jumpHeight;
        public float Gravity => gravity;
        public float Pitch => pitch;
        public bool IsGrounded => controller != null && controller.isGrounded;
        public float VerticalSpeed => verticalSpeed;
        public bool IsDashing => dashTimeRemaining > 0f;
        public bool IsDashInvulnerable => dashInvulnRemaining > 0f;
        public bool IsDashReady => dashCooldownRemaining <= 0.001f;
        public float DashCooldownRemaining => Mathf.Max(0f, dashCooldownRemaining);
        public float DashCooldownFraction => dashCooldown > 0f ? 1f - Mathf.Clamp01(dashCooldownRemaining / dashCooldown) : 1f;
        public bool IsAiming => input != null && input.AimHeld && !IsDashing;
        public float AimBlend => aimBlend;
        public bool IsSprinting => input != null && input.SprintHeld && currentHorizontalSpeed > walkSpeed * 0.6f && !IsAiming;
        public float HorizontalSpeed => currentHorizontalSpeed;
        public float NormalizedMoveSpeed => sprintSpeed > 0.01f ? Mathf.Clamp01(currentHorizontalSpeed / sprintSpeed) : 0f;
        public Vector2 LastLookApplied => lastLookApplied;
        public Camera GameplayCamera => gameplayCamera;

        public event Action DashTriggered;

        private void Awake()
        {
            controller = GetComponent<CharacterController>(); input = GetComponent<FpsInput>(); health = GetComponent<PlayerHealth>();
            if (cameraRoot == null) { Debug.LogError("[Player] CameraRoot reference missing.", this); enabled = false; return; }
            gameplayCamera = cameraRoot.GetComponentInChildren<Camera>(true);
            shakeSeed = UnityEngine.Random.Range(0f, 100f);
            ApplySettings();
        }

        private void OnEnable()
        {
            GameSettings.SettingsChanged -= ApplySettings;
            GameSettings.SettingsChanged += ApplySettings;
            ApplySettings();
        }

        private void OnDisable()
        {
            GameSettings.SettingsChanged -= ApplySettings;
        }

        public void ApplySettings()
        {
            mouseSensitivity = GameSettings.MouseSensitivity;
            stickSensitivity = GameSettings.StickSensitivity;
            baseFov = GameSettings.FieldOfView;
            if (gameplayCamera != null) gameplayCamera.fieldOfView = baseFov;
        }

        public void AddCameraShake(float intensity)
        {
            if (intensity <= 0f) return;
            cameraTrauma = Mathf.Clamp01(cameraTrauma + intensity);
        }

        private void Update()
        {
            if (GamePauseState.IsPaused) return;
            if (health.IsDead)
            {
                verticalSpeed = 0;
                currentHorizontalSpeed = 0f;
                lastLookApplied = Vector2.zero;
                input.ConsumeLook();
                input.ConsumeJump();
                input.ConsumeDash();
                return;
            }

            float dt = Time.deltaTime;
            if (dashCooldownRemaining > 0f) dashCooldownRemaining = Mathf.Max(0f, dashCooldownRemaining - dt);
            if (dashInvulnRemaining > 0f) dashInvulnRemaining = Mathf.Max(0f, dashInvulnRemaining - dt);

            bool aiming = IsAiming;
            aimBlend = Mathf.MoveTowards(aimBlend, aiming ? 1f : 0f, dt * 8.5f);
            float sensScale = Mathf.Lerp(1f, aimSensitivityScale, aimBlend);

            // Pointer: a per-frame pixel delta scaled by the mouse factor, which is frame-rate independent by
            // construction. Stick: a held deflection treated as an angular rate - scaled by degrees per second
            // and deltaTime - so the turn rate is identical at any frame rate and never inherits the pixel factor.
            Vector2 look = input.ConsumeLook() * (mouseSensitivity * sensScale);
            look += input.ConsumeStickLook() * (stickSensitivity * sensScale * dt);
            lastLookApplied = look;
            transform.Rotate(0, look.x, 0, Space.Self);
            pitch = Mathf.Clamp(pitch - look.y, -pitchLimit, pitchLimit);

            // Subtle camera shake layered onto local cameraRoot rotation without mutating authoritative pitch.
            cameraTrauma = Mathf.MoveTowards(cameraTrauma, 0f, dt * 2.6f);
            float shake = cameraTrauma * cameraTrauma;
            float t = Time.unscaledTime * 28f + shakeSeed;
            float shakePitch = (Mathf.PerlinNoise(t, 0.3f) * 2f - 1f) * 2.2f * shake;
            float shakeYaw = (Mathf.PerlinNoise(0.7f, t) * 2f - 1f) * 1.4f * shake;
            float shakeRoll = (Mathf.PerlinNoise(t, t) * 2f - 1f) * 2.6f * shake;
            cameraRoot.localRotation = Quaternion.Euler(pitch + shakePitch, shakeYaw, shakeRoll);

            Vector2 axis = input.Move;
            Vector3 horizontal = transform.right * axis.x + transform.forward * axis.y;

            if (input.ConsumeDash() && IsDashReady)
            {
                dashDirection = horizontal.sqrMagnitude > 0.01f ? horizontal.normalized : transform.forward;
                dashTimeRemaining = dashDuration;
                dashCooldownRemaining = dashCooldown;
                dashInvulnRemaining = dashInvulnerabilitySeconds;
                AddCameraShake(0.26f);
                DashTriggered?.Invoke();
            }

            bool grounded = controller.isGrounded;
            if (grounded && verticalSpeed < 0) verticalSpeed = -2f;
            if (input.ConsumeJump() && grounded) verticalSpeed = Mathf.Sqrt(-2f * gravity * jumpHeight);
            verticalSpeed += gravity * dt;

            Vector3 planarVelocity;
            if (dashTimeRemaining > 0f)
            {
                dashTimeRemaining = Mathf.Max(0f, dashTimeRemaining - dt);
                planarVelocity = dashDirection * dashSpeed;
            }
            else
            {
                float targetSpeed = (input.SprintHeld && !aiming) ? sprintSpeed : walkSpeed;
                if (aiming) targetSpeed *= aimMoveSpeedScale;
                planarVelocity = horizontal * targetSpeed;
            }

            currentHorizontalSpeed = new Vector2(planarVelocity.x, planarVelocity.z).magnitude;
            Vector3 velocity = planarVelocity + Vector3.up * verticalSpeed;
            CollisionFlags flags = controller.Move(velocity * dt);
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
            if ((flags & CollisionFlags.Below) != 0 && verticalSpeed < 0) verticalSpeed = -2f;

            // Dynamic FOV: crisp zoom on ADS, subtle rush while sprinting or dashing.
            if (gameplayCamera != null)
            {
                float targetFov = baseFov - aimFovReduction * aimBlend;
                if (IsDashing) targetFov += 8.5f;
                else if (IsSprinting) targetFov += 4.5f;
                gameplayCamera.fieldOfView = Mathf.Lerp(gameplayCamera.fieldOfView, targetFov, 1f - Mathf.Exp(-12f * dt));
            }
        }
    }
}
