using UnityEngine;
using UnityEngine.InputSystem;
using EtherealStar.CameraRig;

namespace EtherealStar.Locomotion
{
    [DisallowMultipleComponent]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float walkSpeed = 4.5f;
        [SerializeField] private float sprintSpeed = 7f;
        [SerializeField] private float acceleration = 12f;
        [SerializeField] private float rotationSpeed = 720f;

        [Header("Jump")]
        [SerializeField] private float jumpHeight = 1.2f;
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float terminalVelocity = -30f;

        [Header("References")]
        [Tooltip("Optional. Leave empty to use GameCameraController.Active or Camera.main automatically.")]
        [SerializeField] private Transform movementCamera;

        private InputSystem_Actions inputActions;
        private CameraTargeting targeting;
        private CharacterController characterController;
        private AnimatorLocomotionBridge animatorBridge;
        private CharacterLocomotionController characterLocomotion;

        private Vector2 moveInput;
        private float currentSpeed;
        private float verticalVelocity;
        private bool jumpRequested;
        private bool isGrounded;
        private bool hasAimRotation;
        private Quaternion aimTargetRotation = Quaternion.identity;

        /// <summary>
        /// Set by future special-move controllers (roll, climb, combat, hard land) to reject
        /// empty middle-click aim turns without queuing them.
        /// </summary>
        public bool IsBusyForAim { get; set; }

        public bool IsGrounded => IsCharacterLocomotionActive ? characterLocomotion.IsGrounded : isGrounded;

        private bool IsCharacterLocomotionActive => characterLocomotion != null && characterLocomotion.isActiveAndEnabled;

        #region Unity Lifecycle

        private void Awake()
        {
            inputActions = new InputSystem_Actions();
            targeting = GetComponent<CameraTargeting>();
            animatorBridge = GetComponent<AnimatorLocomotionBridge>();
            characterLocomotion = GetComponent<CharacterLocomotionController>();
            SetupCharacterController();
            RefreshMovementCamera();
        }

        private void OnEnable()
        {
            inputActions?.Player.Enable();
        }

        private void OnDisable()
        {
            inputActions?.Player.Disable();
        }

        private void Update()
        {
            if (IsCharacterLocomotionActive)
            {
                return;
            }

            RefreshMovementCamera();
            ReadInput();
            HandleMovement();
            HandleAnimation();
        }

        #endregion

        #region Public Aim API

        /// <summary>
        /// Turns the character toward a ground-plane direction without walking (RigelFrix empty-MMB aimAt).
        /// Rejected immediately (never queued) while airborne or busy in a special state.
        /// Idle retains the resulting facing direction indefinitely.
        /// </summary>
        public bool TryAimToward(Vector3 worldDirection)
        {
            if (IsCharacterLocomotionActive)
            {
                return !IsBusyForAim && characterLocomotion.TryAimToward(worldDirection);
            }

            if (!isGrounded || IsBusyForAim)
            {
                return false;
            }

            Vector3 flat = Vector3.ProjectOnPlane(worldDirection, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            aimTargetRotation = Quaternion.LookRotation(flat.normalized, Vector3.up);
            hasAimRotation = true;
            return true;
        }

        #endregion

        #region Setup

        private void SetupCharacterController()
        {
            characterController = GetComponent<CharacterController>();
            if (characterController == null)
            {
                characterController = gameObject.AddComponent<CharacterController>();
            }

            CapsuleCollider capsuleCollider = GetComponent<CapsuleCollider>();
            if (capsuleCollider == null)
            {
                return;
            }

            characterController.center = capsuleCollider.center;
            characterController.radius = capsuleCollider.radius;
            characterController.height = Mathf.Max(capsuleCollider.height, capsuleCollider.radius * 2f);
            capsuleCollider.enabled = false;
        }

        private void RefreshMovementCamera()
        {
            if (movementCamera == null && Camera.main != null)
            {
                movementCamera = Camera.main.transform;
            }
        }

        #endregion

        #region Input

        private void ReadInput()
        {
            moveInput = inputActions.Player.Move.ReadValue<Vector2>();
            jumpRequested |= inputActions.Player.Jump.WasPressedThisFrame();
        }

        #endregion

        #region Movement

        private void HandleMovement()
        {
            isGrounded = characterController.isGrounded;
            UpdateVerticalVelocity();
            ApplyMovement();
            isGrounded = characterController.isGrounded;
        }

        private void UpdateVerticalVelocity()
        {
            if (isGrounded && verticalVelocity < 0f)
            {
                verticalVelocity = -2f;
            }

            if (jumpRequested && isGrounded)
            {
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                isGrounded = false;
                hasAimRotation = false;
            }

            jumpRequested = false;
            verticalVelocity = Mathf.Max(verticalVelocity + gravity * Time.deltaTime, terminalVelocity);
        }

        private void ApplyMovement()
        {
            Vector3 moveDirection = GetMoveDirection(moveInput);
            bool hasMoveInput = moveDirection.sqrMagnitude > 0.001f;
            float targetSpeed = hasMoveInput
                ? inputActions.Player.Sprint.IsPressed() ? sprintSpeed : walkSpeed
                : 0f;

            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, acceleration * Time.deltaTime);

            Vector3 velocity = moveDirection * currentSpeed;
            velocity.y = verticalVelocity;
            characterController.Move(velocity * Time.deltaTime);

            ApplyRotation(moveDirection, hasMoveInput);
        }

        private void ApplyRotation(Vector3 moveDirection, bool hasMoveInput)
        {
            if (TryGetLockOnRotation(out Quaternion lockOnRotation))
            {
                hasAimRotation = false;
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    lockOnRotation,
                    rotationSpeed * Time.deltaTime);
                return;
            }

            if (hasMoveInput)
            {
                hasAimRotation = false;
                Quaternion targetRotation = Quaternion.LookRotation(moveDirection);
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    targetRotation,
                    rotationSpeed * Time.deltaTime);
                return;
            }

            if (hasAimRotation)
            {
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation,
                    aimTargetRotation,
                    rotationSpeed * Time.deltaTime);
                if (Quaternion.Angle(transform.rotation, aimTargetRotation) < 0.1f)
                {
                    transform.rotation = aimTargetRotation;
                    hasAimRotation = false;
                }
            }

            // Idle retains the last facing direction; never auto-rotates back toward the camera.
        }

        private Vector3 GetMoveDirection(Vector2 input)
        {
            GameCameraController cameraRig = GameCameraController.Active;
            if (cameraRig != null)
            {
                Vector3 rigForward = cameraRig.ScreenUp;
                Vector3 rigRight = cameraRig.ScreenRight;
                Vector3 rigDirection = rigForward * input.y + rigRight * input.x;
                return rigDirection.sqrMagnitude > 1f ? rigDirection.normalized : rigDirection;
            }

            if (movementCamera == null)
            {
                Vector3 localDirection = transform.forward * input.y + transform.right * input.x;
                return localDirection.sqrMagnitude > 1f ? localDirection.normalized : localDirection;
            }

            Vector3 forward = Vector3.ProjectOnPlane(movementCamera.forward, Vector3.up).normalized;
            Vector3 right = Vector3.ProjectOnPlane(movementCamera.right, Vector3.up).normalized;

            if (forward.sqrMagnitude < 0.001f || right.sqrMagnitude < 0.001f)
            {
                forward = transform.forward;
                right = transform.right;
            }

            Vector3 moveDirection = forward * input.y + right * input.x;
            return moveDirection.sqrMagnitude > 1f ? moveDirection.normalized : moveDirection;
        }

        private bool TryGetLockOnRotation(out Quaternion lockOnRotation)
        {
            lockOnRotation = transform.rotation;

            if (targeting == null || !targeting.HasTarget)
            {
                return false;
            }

            Transform targetTransform = targeting.CurrentTarget;
            if (targetTransform == null)
            {
                return false;
            }

            CameraTargetable targetable = targetTransform.GetComponent<CameraTargetable>() ??
                                          targetTransform.GetComponentInParent<CameraTargetable>();
            Vector3 focusPoint = targetable != null ? targetable.FocusPoint : targetTransform.position;
            Vector3 facingDirection = Vector3.ProjectOnPlane(focusPoint - transform.position, Vector3.up);
            if (facingDirection.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            lockOnRotation = Quaternion.LookRotation(facingDirection.normalized, Vector3.up);
            return true;
        }

        #endregion

        #region Animation

        private void HandleAnimation()
        {
            if (animatorBridge == null)
            {
                return;
            }

            bool isLockedOn = targeting != null && targeting.HasTarget;
            animatorBridge.SetLocomotionMode(isLockedOn);

            if (isLockedOn)
            {
                UpdateLockOnAnimation();
                return;
            }

            UpdateFreeRoamAnimation();
        }

        private void UpdateFreeRoamAnimation()
        {
            bool hasMoveInput = moveInput.sqrMagnitude > 0.001f;
            float locomotionBlend = 0f;

            if (hasMoveInput)
            {
                locomotionBlend = inputActions.Player.Sprint.IsPressed() ? 1f : 0.5f;
            }

            animatorBridge.UpdateFreeRoamAnimatorValues(locomotionBlend);
        }

        private void UpdateLockOnAnimation()
        {
            bool hasMoveInput = moveInput.sqrMagnitude > 0.001f;
            if (!hasMoveInput)
            {
                animatorBridge.UpdateLockOnAnimatorValues(0f, 0f, 0f);
                return;
            }

            Vector3 worldDirection = GetMoveDirection(moveInput);
            Vector3 localDirection = transform.InverseTransformDirection(worldDirection);
            Vector2 localInput = new Vector2(localDirection.x, localDirection.z);

            if (localInput.sqrMagnitude > 0.001f)
            {
                localInput.Normalize();
            }

            float speed = inputActions.Player.Sprint.IsPressed() ? 1f : 0.5f;
            animatorBridge.UpdateLockOnAnimatorValues(localInput.x, localInput.y, speed);
        }

        #endregion
    }
}
