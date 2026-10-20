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
        private CharacterController controller;
        private FpsInput input;
        private PlayerHealth health;
        private float verticalSpeed, pitch;
        public float WalkSpeed => walkSpeed;
        public float SprintSpeed => sprintSpeed;
        public float JumpHeight => jumpHeight;
        public float Gravity => gravity;
        public float Pitch => pitch;
        public bool IsGrounded => controller != null && controller.isGrounded;
        public float VerticalSpeed => verticalSpeed;

        private void Awake()
        {
            controller = GetComponent<CharacterController>(); input = GetComponent<FpsInput>(); health = GetComponent<PlayerHealth>();
            if (cameraRoot == null) { Debug.LogError("[Player] CameraRoot reference missing.", this); enabled = false; }
        }
        private void Update()
        {
            if (health.IsDead) { verticalSpeed = 0; input.ConsumeLook(); input.ConsumeJump(); return; }
            // Pointer: a per-frame pixel delta scaled by the mouse factor, which is frame-rate independent by
            // construction. Stick: a held deflection treated as an angular rate - scaled by degrees per second
            // and deltaTime - so the turn rate is identical at any frame rate and never inherits the pixel factor.
            Vector2 look = input.ConsumeLook() * mouseSensitivity;
            look += input.ConsumeStickLook() * (stickSensitivity * Time.deltaTime);
            transform.Rotate(0, look.x, 0, Space.Self);
            pitch = Mathf.Clamp(pitch - look.y, -pitchLimit, pitchLimit);
            cameraRoot.localRotation = Quaternion.Euler(pitch, 0, 0);
            bool grounded = controller.isGrounded;
            if (grounded && verticalSpeed < 0) verticalSpeed = -2f;
            if (input.ConsumeJump() && grounded) verticalSpeed = Mathf.Sqrt(-2f * gravity * jumpHeight);
            verticalSpeed += gravity * Time.deltaTime;
            Vector2 axis = input.Move;
            Vector3 horizontal = transform.right * axis.x + transform.forward * axis.y;
            Vector3 velocity = horizontal * (input.SprintHeld ? sprintSpeed : walkSpeed) + Vector3.up * verticalSpeed;
            CollisionFlags flags = controller.Move(velocity * Time.deltaTime);
            if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
            if ((flags & CollisionFlags.Below) != 0 && verticalSpeed < 0) verticalSpeed = -2f;
        }
    }
}
