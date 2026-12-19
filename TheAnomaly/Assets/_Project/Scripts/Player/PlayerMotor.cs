using TheAnomaly.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TheAnomaly.Player
{
    /// <summary>
    /// Third-person CharacterController locomotion for on-foot exploration and parkour.
    /// Uses Unity's New Input System and respects WebGLPointerLock pause state.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Locomotion")]
        [SerializeField] private float walkSpeed = 5.5f;
        [SerializeField] private float sprintSpeed = 9.5f;
        [SerializeField] private float rotationSpeed = 14f;
        [SerializeField] private float acceleration = 18f;
        [SerializeField] private float airControlMultiplier = 0.25f;

        [Header("Jump & Gravity")]
        [SerializeField] private float jumpHeight = 1.65f;
        [SerializeField] private float gravity = -24f;
        [SerializeField] private float groundedStickForce = -2f;
        [SerializeField] private float coyoteTime = 0.12f;

        [Header("References")]
        [SerializeField] private Transform cameraTransform;

        private CharacterController _controller;
        private HumanoidRagdollController _ragdoll;
        private Vector3 _horizontalVelocity;
        private float _verticalVelocity;
        private float _coyoteTimer;
        private bool _controlEnabled = true;

        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public Vector3 Velocity => _horizontalVelocity + Vector3.up * _verticalVelocity;
        public float PlanarSpeed => _horizontalVelocity.magnitude;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _ragdoll = GetComponent<HumanoidRagdollController>();
            if (_ragdoll == null) _ragdoll = gameObject.AddComponent<HumanoidRagdollController>();
            if (GetComponent<NeoFlightController>() == null) gameObject.AddComponent<NeoFlightController>();
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void Update()
        {
            if (_ragdoll != null && _ragdoll.IsRagdolled)
            {
                return;
            }

            if (!_controlEnabled || !_controller.enabled)
            {
                return;
            }

            if (WebGLPointerLock.Instance != null && (WebGLPointerLock.Instance.IsPaused || !WebGLPointerLock.Instance.IsGameplayActive))
            {
                return;
            }

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            ReadInput(out Vector2 moveInput, out bool sprintHeld, out bool jumpPressed);
            UpdateMovement(moveInput, sprintHeld, jumpPressed, Time.deltaTime);
        }

        public void SetControlEnabled(bool enabled)
        {
            _controlEnabled = enabled;
            if (!enabled)
            {
                _horizontalVelocity = Vector3.zero;
                _verticalVelocity = 0f;
            }
        }

        public void AddExternalImpulse(Vector3 impulse)
        {
            _horizontalVelocity += new Vector3(impulse.x, 0f, impulse.z);
            _verticalVelocity = Mathf.Max(_verticalVelocity, impulse.y);
            _coyoteTimer = 0f;
        }

        private static void ReadInput(out Vector2 moveInput, out bool sprintHeld, out bool jumpPressed)
        {
            moveInput = Vector2.zero;
            sprintHeld = false;
            jumpPressed = false;

            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) moveInput.y += 1f;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) moveInput.y -= 1f;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveInput.x += 1f;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveInput.x -= 1f;

            if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            sprintHeld = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            jumpPressed = kb.spaceKey.wasPressedThisFrame;
        }

        private void UpdateMovement(Vector2 moveInput, bool sprintHeld, bool jumpPressed, float dt)
        {
            bool grounded = _controller.isGrounded;
            if (grounded)
            {
                _coyoteTimer = coyoteTime;
                if (_verticalVelocity < 0f)
                {
                    _verticalVelocity = groundedStickForce;
                }
            }
            else
            {
                _coyoteTimer -= dt;
            }

            Vector3 camForward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
            Vector3 camRight = cameraTransform != null ? cameraTransform.right : Vector3.right;
            camForward.y = 0f;
            camRight.y = 0f;
            camForward.Normalize();
            camRight.Normalize();

            Vector3 moveDir = (camForward * moveInput.y + camRight * moveInput.x);
            if (moveDir.sqrMagnitude > 1f)
            {
                moveDir.Normalize();
            }

            float targetSpeed = sprintHeld ? sprintSpeed : walkSpeed;
            Vector3 targetHorizontal = moveDir * targetSpeed;
            float effectiveAccel = grounded ? acceleration : acceleration * airControlMultiplier;
            _horizontalVelocity = Vector3.MoveTowards(_horizontalVelocity, targetHorizontal, effectiveAccel * dt);

            if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * dt);
            }

            if (jumpPressed && _coyoteTimer > 0f)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                _coyoteTimer = 0f;
            }

            _verticalVelocity += gravity * dt;

            Vector3 motion = (_horizontalVelocity + Vector3.up * _verticalVelocity) * dt;
            _controller.Move(motion);
        }
    }
}
