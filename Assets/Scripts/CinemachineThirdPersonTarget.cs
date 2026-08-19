using PixelPass;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

public class CinemachineThirdPersonTarget : MonoBehaviour
{
    [Header("Focus")]
    [Tooltip("Optional. If this object is a child of the player, leave this empty.")]
    [SerializeField] private Transform playerRoot;
    [FormerlySerializedAs("targetOffset")]
    [Tooltip("Offset applied when framing the player.")]
    [SerializeField] private Vector3 centerOffset = new Vector3(0f, 1.6f, 0f);
    [FormerlySerializedAs("lookTarget")]
    [SerializeField, HideInInspector] private Transform legacyLookTarget;

    [Header("Extended Look")]
    [Min(0f)]
    [Tooltip("Overall multiplier for the screen-space camera offset driven by the mouse position.")]
    [SerializeField] private float extendedLookStrength = 1f;
    [Min(0.01f)]
    [Tooltip("How quickly the camera reacts to the extended look movement.")]
    [SerializeField] private float extendedLookResponsiveness = 10f;
    [Tooltip("Maximum camera offset as a fraction of the visible screen half-extents. X = horizontal, Y = vertical.")]
    [SerializeField] private Vector2 extendedLookScreenBounds = new Vector2(0.35f, 0.25f);
    [Range(0f, 1f)]
    [Tooltip("Reduced screen-space camera influence applied during lock-on from the current mouse position.")]
    [SerializeField] private float lockOnLookStrength = 0.35f;
    [Min(0.01f)]
    [Tooltip("How quickly the lock-on camera offset reacts to mouse position changes.")]
    [SerializeField] private float lockOnLookResponsiveness = 12f;

    [Header("Camera")]
    [FormerlySerializedAs("orbitRadius")]
    [Min(0.1f)]
    [Tooltip("Distance from the focus anchor to the camera.")]
    [SerializeField] private float cameraDistance = 4f;
    [FormerlySerializedAs("orbitHeight")]
    [Tooltip("Base height offset applied before the camera is pushed back.")]
    [SerializeField] private float cameraHeight = 2f;
    [Tooltip("Extra local euler offset applied after the camera looks at the framing point.")]
    [SerializeField] private Vector3 cameraRotationOffsetEuler;
    [Min(0.1f)]
    [Tooltip("Fallback orthographic size used only when PixelPerfectGrid is not driving the camera size.")]
    [SerializeField] private float orthographicSize = 5f;
    [Min(0.001f)]
    [Tooltip("Near clip plane applied to the driven camera.")]
    [SerializeField] private float nearClipPlane = 0.1f;
    [Min(0.1f)]
    [Tooltip("Far clip plane applied to the driven camera.")]
    [SerializeField] private float farClipPlane = 100f;

    [Header("Collision")]
    [Tooltip("Scene layers that should block the camera.")]
    [SerializeField] private LayerMask collisionLayers = ~0;
    [Min(0.01f)]
    [Tooltip("Approximate camera collision radius used to keep the camera out of world geometry.")]
    [SerializeField] private float cameraCollisionRadius = 0.35f;
    [Min(0f)]
    [Tooltip("Extra spacing kept between the camera and blocking geometry.")]
    [SerializeField] private float cameraCollisionPadding = 0.1f;

    [Header("Orbit")]
    [Tooltip("Horizontal orbit sensitivity while holding the right mouse button.")]
    [SerializeField] private float mouseSensitivity = 0.12f;

    [Header("Cursor")]
    [Tooltip("Shows the mouse cursor during gameplay. Turn this on for visible drag-based camera control.")]
    [SerializeField] private bool showCursorInGame = true;

    private InputSystem_Actions inputActions;
    private Camera drivenCamera;
    private Transform drivenCameraTransform;
    private CameraTargeting targeting;
    private Transform activeLockOnTarget;
    private Vector3 smoothedBaseAnchor;
    private Vector3 smoothedScreenOffset;
    private Vector3 lastPlayerPosition;
    private Vector3 unsnappedPosition;
    private bool hasUnsnappedPosition;
    private float targetYaw;
    private float currentYaw;
    private float invalidLookTargetTimer;
    private Quaternion baseTiltRotation = Quaternion.identity;
    private bool isInitialized;
    private readonly RaycastHit[] cameraCollisionHits = new RaycastHit[16];
    [SerializeField, HideInInspector] private int serializedVersion;

    private const float YawResponsiveness = 14f;
    private const float LockOnYawResponsiveness = 10f;
    private const float LockOnViewportValidationAngle = 18f;
    private const float SpeedForMaxResponse = 8f;
    private const float MinFollowResponsiveness = 6f;
    private const float MaxFollowResponsiveness = 18f;
    private const float MinLookResponsiveness = 8f;
    private const float MaxLookResponsiveness = 22f;
    private const float LookInputBoost = 0.35f;
    private const int CurrentVersion = 3;
    private const float MaxLookTargetDistance = 18f;
    private const float LockViewportPadding = 0.08f;
    private const float LookTargetResetDelay = 0.2f;
    private const float GamepadOrbitSensitivity = 120f;
    private const float OrthographicGroundClearancePadding = 0.05f;
    private const float OrthographicFloorNormalThreshold = 0.65f;
    private const int LockOnOffsetClampIterations = 6;

    private enum CameraAimMode
    {
        FreeLook,
        LockOn
    }

    private struct ScreenOffsetSettings
    {
        public float Strength;
        public float Responsiveness;
    }

    public Transform ActiveFocusTarget => HasActiveLockOn() ? GetTargetFocusTransform(activeLockOnTarget) : playerRoot;

    private void Reset()
    {
        ResolvePlayerRoot();
    }

    private void Awake()
    {
        inputActions = new InputSystem_Actions();
        ResolvePlayerRoot();
        ResolveTargeting();
        MigrateSerializedState();
        ResolveDrivenCamera();
        InitializeState();
    }

    private void OnValidate()
    {
        ResolvePlayerRoot();
        ResolveTargeting();
        MigrateSerializedState();
        ResolveDrivenCamera();
        ApplyCameraSettings();
    }

    private void OnEnable()
    {
        inputActions?.Player.Enable();
        ApplyCursorState();
    }

    private void OnDisable()
    {
        inputActions?.Player.Disable();
        SetCursorState(false);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus)
        {
            ResetExtendedLookOffset();
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
        {
            ResetExtendedLookOffset();
        }
    }

    private void LateUpdate()
    {
        if (!TryResolveSceneReferences())
        {
            return;
        }

        if (!isInitialized)
        {
            InitializeState();
        }

        ApplyCameraSettings();

        float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector2 rawLookInput = inputActions.Player.Look.ReadValue<Vector2>();
        UpdateActiveLockOnTarget(deltaTime);
        CameraAimMode aimMode = GetAimMode();
        UpdateYaw(aimMode, rawLookInput, deltaTime);

        float playerSpeed = GetPlayerSpeed(deltaTime);
        GetResponsiveness(rawLookInput, playerSpeed, out float followResponsiveness, out float lookResponsiveness);

        Vector3 desiredBaseAnchor = GetDesiredBaseAnchor();
        Quaternion desiredRotation = GetDesiredCameraRotation();
        ScreenOffsetSettings offsetSettings = GetScreenOffsetSettings(aimMode);
        Vector3 desiredScreenOffset = GetDesiredScreenOffset(desiredBaseAnchor, desiredRotation, offsetSettings, aimMode);

        smoothedBaseAnchor = Damp(smoothedBaseAnchor, desiredBaseAnchor, followResponsiveness, deltaTime);
        smoothedScreenOffset = Damp(
            smoothedScreenOffset,
            desiredScreenOffset,
            Mathf.Max(0.01f, offsetSettings.Responsiveness),
            deltaTime);

        Vector3 finalAnchor = smoothedBaseAnchor + smoothedScreenOffset;
        Vector3 desiredPosition = GetDesiredOrbitPosition(finalAnchor);
        ApplyCameraPose(finalAnchor, smoothedBaseAnchor.y, desiredPosition, desiredRotation, followResponsiveness, lookResponsiveness, deltaTime);
        ApplyHelperPose(finalAnchor);

        lastPlayerPosition = playerRoot.position;
    }

    public void SetLookTarget(Transform target)
    {
        ResolveTargeting();
        Transform sanitizedTarget = SanitizeLockOnTarget(target);
        if (sanitizedTarget == null)
        {
            ClearLookTarget();
            return;
        }

        if (targeting != null)
        {
            targeting.TrySetTarget(sanitizedTarget);
            legacyLookTarget = null;
        }
        else
        {
            legacyLookTarget = sanitizedTarget;
        }

        invalidLookTargetTimer = 0f;
        activeLockOnTarget = sanitizedTarget;
    }

    public void ClearLookTarget()
    {
        ResolveTargeting();
        targeting?.ClearTarget();
        legacyLookTarget = null;
        invalidLookTargetTimer = 0f;
        activeLockOnTarget = null;
    }

    private bool TryResolveSceneReferences()
    {
        ResolvePlayerRoot();
        ResolveTargeting();
        MigrateSerializedState();
        ResolveDrivenCamera();
        return playerRoot != null && drivenCameraTransform != null;
    }

    private CameraAimMode GetAimMode()
    {
        return HasActiveLockOn() ? CameraAimMode.LockOn : CameraAimMode.FreeLook;
    }

    private void UpdateYaw(CameraAimMode aimMode, Vector2 rawLookInput, float deltaTime)
    {
        if (aimMode == CameraAimMode.LockOn)
        {
            if (TryGetLockOnYaw(activeLockOnTarget, out float lockOnYaw))
            {
                targetYaw = lockOnYaw;
                currentYaw = DampAngle(currentYaw, targetYaw, LockOnYawResponsiveness, deltaTime);
            }

            return;
        }

        Vector2 orbitLookInput = GetOrbitLookInput(rawLookInput);
        float lookMultiplier = GetLookMultiplier();
        targetYaw -= orbitLookInput.x * lookMultiplier;
        currentYaw = DampAngle(currentYaw, targetYaw, YawResponsiveness, deltaTime);
    }

    private float GetLookMultiplier()
    {
        InputDevice activeDevice = inputActions.Player.Look.activeControl?.device;
        bool usePointerDelta = activeDevice is Pointer;
        return usePointerDelta ? mouseSensitivity : GamepadOrbitSensitivity * Time.deltaTime;
    }

    private Vector2 GetOrbitLookInput(Vector2 rawLookInput)
    {
        InputDevice activeDevice = inputActions.Player.Look.activeControl?.device;
        if (activeDevice is not Pointer)
        {
            return rawLookInput;
        }

        return Mouse.current != null && Mouse.current.rightButton.isPressed
            ? rawLookInput
            : Vector2.zero;
    }

    private float GetPlayerSpeed(float deltaTime)
    {
        Vector3 playerVelocity = (playerRoot.position - lastPlayerPosition) / deltaTime;
        return playerVelocity.magnitude;
    }

    private void GetResponsiveness(Vector2 lookInput, float playerSpeed, out float followResponsiveness, out float lookResponsiveness)
    {
        float responseT = Mathf.Clamp01(playerSpeed / SpeedForMaxResponse);
        followResponsiveness = Mathf.Lerp(MinFollowResponsiveness, MaxFollowResponsiveness, responseT);
        lookResponsiveness = Mathf.Lerp(
            MinLookResponsiveness,
            MaxLookResponsiveness,
            Mathf.Clamp01(responseT + lookInput.magnitude * LookInputBoost));
    }

    private void UpdateActiveLockOnTarget(float deltaTime)
    {
        Transform requestedTarget = GetRequestedLockOnTarget();
        if (requestedTarget == null)
        {
            activeLockOnTarget = null;
            invalidLookTargetTimer = 0f;
            return;
        }

        if (requestedTarget != activeLockOnTarget)
        {
            activeLockOnTarget = requestedTarget;
            invalidLookTargetTimer = 0f;
        }

        if (IsLockOnTargetValid(activeLockOnTarget))
        {
            invalidLookTargetTimer = 0f;
            return;
        }

        invalidLookTargetTimer += deltaTime;
        if (invalidLookTargetTimer >= LookTargetResetDelay)
        {
            ClearLookTarget();
        }
    }

    private Transform GetRequestedLockOnTarget()
    {
        if (targeting != null)
        {
            return targeting.CurrentTarget;
        }

        return SanitizeLockOnTarget(legacyLookTarget);
    }

    private bool HasActiveLockOn()
    {
        return activeLockOnTarget != null;
    }

    private bool IsLockOnTargetValid(Transform candidate)
    {
        if (!TryGetTargetFocusPoint(candidate, out Vector3 targetPoint))
        {
            return false;
        }

        Vector3 playerPoint = GetPlayerTrackedPoint();
        float maxDistance = Mathf.Max(0.1f, MaxLookTargetDistance);
        if ((targetPoint - playerPoint).sqrMagnitude > maxDistance * maxDistance)
        {
            return false;
        }

        if (drivenCameraTransform == null)
        {
            return true;
        }

        if (TryGetLockOnYaw(candidate, out float lockOnYaw))
        {
            float yawDifference = Mathf.Abs(Mathf.DeltaAngle(currentYaw, lockOnYaw));
            if (yawDifference > LockOnViewportValidationAngle)
            {
                return true;
            }
        }

        return IsWithinSafeViewport(drivenCameraTransform.position, drivenCameraTransform.rotation, playerPoint) &&
               IsWithinSafeViewport(drivenCameraTransform.position, drivenCameraTransform.rotation, targetPoint);
    }

    private Vector3 GetPlayerTrackedPoint()
    {
        return playerRoot.position + centerOffset;
    }

    private bool TryGetLockOnYaw(Transform focusTarget, out float yaw)
    {
        yaw = currentYaw;
        if (!TryGetTargetFocusPoint(focusTarget, out Vector3 targetPoint))
        {
            return false;
        }

        Vector3 playerPoint = GetPlayerTrackedPoint();
        Vector3 toTarget = Vector3.ProjectOnPlane(targetPoint - playerPoint, Vector3.up);
        if (toTarget.sqrMagnitude < 0.0001f)
        {
            return false;
        }

        yaw = GetYawFromDirection(toTarget);
        return true;
    }

    private static float GetYawFromDirection(Vector3 worldDirection)
    {
        return Mathf.Atan2(worldDirection.x, worldDirection.z) * Mathf.Rad2Deg;
    }

    private Vector3 GetDesiredBaseAnchor()
    {
        Vector3 playerPoint = GetPlayerTrackedPoint();
        if (!HasActiveLockOn())
        {
            return playerPoint;
        }

        if (!TryGetTargetFocusPoint(activeLockOnTarget, out Vector3 targetPoint))
        {
            return playerPoint;
        }

        return Vector3.Lerp(playerPoint, targetPoint, 0.5f);
    }

    private ScreenOffsetSettings GetScreenOffsetSettings(CameraAimMode aimMode)
    {
        if (aimMode == CameraAimMode.LockOn)
        {
            return new ScreenOffsetSettings
            {
                Strength = Mathf.Clamp01(lockOnLookStrength),
                Responsiveness = Mathf.Max(0.01f, lockOnLookResponsiveness)
            };
        }

        return new ScreenOffsetSettings
        {
            Strength = Mathf.Max(0f, extendedLookStrength),
            Responsiveness = Mathf.Max(0.01f, extendedLookResponsiveness)
        };
    }

    private Vector3 GetDesiredScreenOffset(
        Vector3 baseAnchor,
        Quaternion cameraRotation,
        ScreenOffsetSettings settings,
        CameraAimMode aimMode)
    {
        if (settings.Strength <= 0.0001f)
        {
            return Vector3.zero;
        }

        Vector2 cursorBias = GetCursorViewportBias();
        if (cursorBias.sqrMagnitude <= 0.0001f)
        {
            return Vector3.zero;
        }

        Vector3 screenOffset = GetWorldOffsetFromScreenBias(cursorBias, baseAnchor.y) * settings.Strength;
        if (screenOffset.sqrMagnitude <= 0.0001f)
        {
            return Vector3.zero;
        }

        if (aimMode != CameraAimMode.LockOn)
        {
            return screenOffset;
        }

        return ClampLockOnScreenOffset(screenOffset, baseAnchor, cameraRotation);
    }

    private Vector3 GetWorldOffsetFromScreenBias(Vector2 cursorBias, float planeHeight)
    {
        if (drivenCamera == null || Screen.width <= 0 || Screen.height <= 0)
        {
            return Vector3.zero;
        }

        Vector2 boundedBias = new Vector2(
            Mathf.Clamp(cursorBias.x, -1f, 1f),
            Mathf.Clamp(cursorBias.y, -1f, 1f));
        Vector2 bounds = new Vector2(
            Mathf.Clamp01(extendedLookScreenBounds.x),
            Mathf.Clamp01(extendedLookScreenBounds.y));

        Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
        Vector2 offsetRange = new Vector2(
            screenCenter.x * bounds.x,
            screenCenter.y * bounds.y);
        Vector2 targetScreenPoint = screenCenter + Vector2.Scale(boundedBias, offsetRange);

        if (!TryProjectScreenPointToFollowPlane(screenCenter, planeHeight, out Vector3 centerWorldPoint) ||
            !TryProjectScreenPointToFollowPlane(targetScreenPoint, planeHeight, out Vector3 targetWorldPoint))
        {
            return Vector3.zero;
        }

        return targetWorldPoint - centerWorldPoint;
    }

    private bool TryProjectScreenPointToFollowPlane(Vector2 screenPoint, float planeHeight, out Vector3 worldPoint)
    {
        worldPoint = Vector3.zero;
        if (drivenCamera == null)
        {
            return false;
        }

        Plane followPlane = new Plane(Vector3.up, new Vector3(0f, planeHeight, 0f));
        Ray ray = drivenCamera.ScreenPointToRay(screenPoint);
        if (!followPlane.Raycast(ray, out float hitDistance))
        {
            return false;
        }

        worldPoint = ray.GetPoint(hitDistance);
        return true;
    }

    private Vector2 GetCursorViewportBias()
    {
        if (!Application.isFocused || Mouse.current == null || Screen.width <= 0 || Screen.height <= 0)
        {
            return Vector2.zero;
        }

        Vector2 pointerPosition = Mouse.current.position.ReadValue();
        float normalizedX = Mathf.Clamp01(pointerPosition.x / Screen.width);
        float normalizedY = Mathf.Clamp01(pointerPosition.y / Screen.height);
        return new Vector2((normalizedX - 0.5f) * 2f, (normalizedY - 0.5f) * 2f);
    }

    private Vector3 ClampLockOnScreenOffset(Vector3 requestedOffset, Vector3 baseAnchor, Quaternion cameraRotation)
    {
        if (!TryGetTargetFocusPoint(activeLockOnTarget, out Vector3 targetPoint))
        {
            return Vector3.zero;
        }

        Vector3 playerPoint = GetPlayerTrackedPoint();
        if (IsLockOnOffsetSafe(requestedOffset, baseAnchor, cameraRotation, playerPoint, targetPoint))
        {
            return requestedOffset;
        }

        float low = 0f;
        float high = 1f;
        for (int i = 0; i < LockOnOffsetClampIterations; i++)
        {
            float mid = (low + high) * 0.5f;
            Vector3 candidateOffset = requestedOffset * mid;
            if (IsLockOnOffsetSafe(candidateOffset, baseAnchor, cameraRotation, playerPoint, targetPoint))
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        return requestedOffset * low;
    }

    private bool IsLockOnOffsetSafe(
        Vector3 offset,
        Vector3 baseAnchor,
        Quaternion cameraRotation,
        Vector3 playerPoint,
        Vector3 targetPoint)
    {
        Vector3 candidateAnchor = baseAnchor + offset;
        Vector3 candidateCameraPosition = GetDesiredOrbitPosition(candidateAnchor);
        return IsWithinSafeViewport(candidateCameraPosition, cameraRotation, playerPoint) &&
               IsWithinSafeViewport(candidateCameraPosition, cameraRotation, targetPoint);
    }

    private bool IsWithinSafeViewport(Vector3 cameraPosition, Quaternion cameraRotation, Vector3 worldPoint)
    {
        if (!TryGetViewportPointForPose(cameraPosition, cameraRotation, worldPoint, out Vector3 viewportPoint))
        {
            return false;
        }

        float padding = Mathf.Clamp(LockViewportPadding, 0f, 0.45f);
        float min = padding;
        float max = 1f - padding;
        return viewportPoint.x >= min && viewportPoint.x <= max &&
               viewportPoint.y >= min && viewportPoint.y <= max;
    }

    private bool TryGetViewportPointForPose(Vector3 cameraPosition, Quaternion cameraRotation, Vector3 worldPoint, out Vector3 viewportPoint)
    {
        viewportPoint = Vector3.zero;
        if (drivenCamera == null)
        {
            return false;
        }

        Vector3 cameraForward = cameraRotation * Vector3.forward;
        float depth = Vector3.Dot(worldPoint - cameraPosition, cameraForward);
        if (depth <= drivenCamera.nearClipPlane || depth >= drivenCamera.farClipPlane)
        {
            return false;
        }

        Matrix4x4 viewMatrix = Matrix4x4.TRS(cameraPosition, cameraRotation, Vector3.one).inverse;
        Matrix4x4 projectionMatrix = drivenCamera.projectionMatrix;
        Vector4 clipPoint = projectionMatrix * viewMatrix * new Vector4(worldPoint.x, worldPoint.y, worldPoint.z, 1f);
        if (Mathf.Abs(clipPoint.w) <= 0.0001f)
        {
            return false;
        }

        viewportPoint = new Vector3(
            (clipPoint.x / clipPoint.w + 1f) * 0.5f,
            (clipPoint.y / clipPoint.w + 1f) * 0.5f,
            depth);
        return true;
    }

    private Vector3 GetDesiredOrbitPosition(Vector3 orbitAnchor)
    {
        float clampedDistance = Mathf.Max(0.1f, cameraDistance);
        Vector3 localOffset = new Vector3(0f, cameraHeight, -clampedDistance);
        return orbitAnchor + (Quaternion.Euler(0f, currentYaw, 0f) * localOffset);
    }

    private Quaternion GetDesiredCameraRotation()
    {
        Quaternion yawRotation = Quaternion.AngleAxis(currentYaw, Vector3.up);
        return yawRotation * baseTiltRotation * Quaternion.Euler(cameraRotationOffsetEuler);
    }

    private void ApplyCameraPose(
        Vector3 collisionAnchor,
        float groundReferenceHeight,
        Vector3 desiredPosition,
        Quaternion desiredRotation,
        float followResponsiveness,
        float lookResponsiveness,
        float deltaTime)
    {
        // Smoothing runs off its own unsnapped state. Damping against the transform would
        // feed the pixel snap back into the next frame's input and make the camera stick.
        Vector3 previousPosition = hasUnsnappedPosition ? unsnappedPosition : drivenCameraTransform.position;
        Vector3 smoothedPosition = Damp(previousPosition, desiredPosition, followResponsiveness, deltaTime);
        Quaternion smoothedRotation = Damp(drivenCameraTransform.rotation, desiredRotation, lookResponsiveness, deltaTime);
        smoothedPosition = ResolveCameraCollision(collisionAnchor, groundReferenceHeight, smoothedPosition, smoothedRotation);

        unsnappedPosition = smoothedPosition;
        hasUnsnappedPosition = true;

        drivenCameraTransform.SetPositionAndRotation(
            SnapToPixelGrid(smoothedPosition, smoothedRotation),
            smoothedRotation);
    }

    private PixelPerfectGrid GetPixelGrid()
    {
        PixelPerfectGrid grid = PixelPerfectGrid.Active;
        if (grid == null || !grid.isActiveAndEnabled || grid.TargetCamera != drivenCamera)
        {
            return null;
        }

        return grid;
    }

    public float GetCurrentOrthographicSize()
    {
        PixelPerfectGrid grid = GetPixelGrid();
        if (grid != null && grid.DrivesOrthographicSize)
        {
            return grid.EffectiveOrthographicSize;
        }

        return drivenCamera != null && drivenCamera.orthographic
            ? drivenCamera.orthographicSize
            : Mathf.Max(0.1f, orthographicSize);
    }

    private Vector3 SnapToPixelGrid(Vector3 position, Quaternion rotation)
    {
        PixelPerfectGrid grid = GetPixelGrid();
        return grid != null ? grid.Snap(position, rotation) : position;
    }

    private void ApplyHelperPose(Vector3 orbitAnchor)
    {
        if (transform == drivenCameraTransform)
        {
            return;
        }

        transform.SetPositionAndRotation(orbitAnchor, Quaternion.Euler(0f, currentYaw, 0f));
    }

    private static float Damp(float current, float target, float responsiveness, float deltaTime)
    {
        float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, responsiveness) * deltaTime);
        return Mathf.Lerp(current, target, t);
    }

    private static float DampAngle(float current, float target, float responsiveness, float deltaTime)
    {
        float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, responsiveness) * deltaTime);
        return Mathf.LerpAngle(current, target, t);
    }

    private static Vector3 Damp(Vector3 current, Vector3 target, float responsiveness, float deltaTime)
    {
        float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, responsiveness) * deltaTime);
        return Vector3.Lerp(current, target, t);
    }

    private static Quaternion Damp(Quaternion current, Quaternion target, float responsiveness, float deltaTime)
    {
        float t = 1f - Mathf.Exp(-Mathf.Max(0.01f, responsiveness) * deltaTime);
        return Quaternion.Slerp(current, target, t);
    }

    private Vector3 ResolveCameraCollision(
        Vector3 collisionAnchor,
        float groundReferenceHeight,
        Vector3 desiredPosition,
        Quaternion cameraRotation)
    {
        if (drivenCamera == null)
        {
            return desiredPosition;
        }

        if (drivenCamera.orthographic)
        {
            return ResolveOrthographicCameraCollision(collisionAnchor, groundReferenceHeight, desiredPosition, cameraRotation);
        }

        Vector3 castVector = desiredPosition - collisionAnchor;
        float castDistance = castVector.magnitude;
        if (castDistance <= 0.0001f)
        {
            return desiredPosition;
        }

        float castRadius = GetCollisionCastRadius();
        Vector3 castDirection = castVector / castDistance;
        int hitCount = Physics.SphereCastNonAlloc(
            collisionAnchor,
            castRadius,
            castDirection,
            cameraCollisionHits,
            castDistance,
            collisionLayers,
            QueryTriggerInteraction.Ignore);

        if (hitCount <= 0)
        {
            return desiredPosition;
        }

        float closestDistance = castDistance;
        bool foundBlockingHit = false;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = cameraCollisionHits[i];
            if (!IsBlockingCameraHit(hit.collider))
            {
                continue;
            }

            if (hit.distance < closestDistance)
            {
                closestDistance = hit.distance;
                foundBlockingHit = true;
            }
        }

        if (!foundBlockingHit)
        {
            return desiredPosition;
        }

        float safeDistance = Mathf.Max(0.05f, closestDistance - Mathf.Max(0f, cameraCollisionPadding));
        return collisionAnchor + castDirection * safeDistance;
    }

    private Vector3 ResolveOrthographicCameraCollision(
        Vector3 collisionAnchor,
        float groundReferenceHeight,
        Vector3 desiredPosition,
        Quaternion cameraRotation)
    {
        float targetHeight = desiredPosition.y;
        Vector3 castOrigin = new Vector3(collisionAnchor.x, targetHeight, collisionAnchor.z);
        Vector3 castVector = desiredPosition - castOrigin;
        float castDistance = castVector.magnitude;

        Vector3 resolvedPosition = desiredPosition;
        if (castDistance > 0.0001f)
        {
            float castRadius = GetCollisionCastRadius();
            Vector3 castDirection = castVector / castDistance;
            int hitCount = Physics.SphereCastNonAlloc(
                castOrigin,
                castRadius,
                castDirection,
                cameraCollisionHits,
                castDistance,
                collisionLayers,
                QueryTriggerInteraction.Ignore);

            if (hitCount > 0)
            {
                float closestDistance = castDistance;
                bool foundBlockingHit = false;
                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit hit = cameraCollisionHits[i];
                    if (!IsBlockingOrthographicCameraHit(hit))
                    {
                        continue;
                    }

                    if (hit.distance < closestDistance)
                    {
                        closestDistance = hit.distance;
                        foundBlockingHit = true;
                    }
                }

                if (foundBlockingHit)
                {
                    float safeDistance = Mathf.Max(0.05f, closestDistance - Mathf.Max(0f, cameraCollisionPadding));
                    resolvedPosition = castOrigin + (castDirection * safeDistance);
                }
            }
        }

        return ClampOrthographicGroundClearance(groundReferenceHeight, resolvedPosition, cameraRotation);
    }

    private Vector3 ClampOrthographicGroundClearance(float groundHeight, Vector3 cameraPosition, Quaternion cameraRotation)
    {
        if (drivenCamera == null || !drivenCamera.orthographic)
        {
            return cameraPosition;
        }

        Vector3 cameraUp = cameraRotation * Vector3.up;
        float bottomViewportEdgeY = cameraPosition.y - (cameraUp.y * drivenCamera.orthographicSize);
        float minimumBottomViewportEdgeY = groundHeight + OrthographicGroundClearancePadding;
        if (bottomViewportEdgeY >= minimumBottomViewportEdgeY)
        {
            return cameraPosition;
        }

        float liftAmount = minimumBottomViewportEdgeY - bottomViewportEdgeY;
        return cameraPosition + (Vector3.up * liftAmount);
    }

    private float GetCollisionCastRadius()
    {
        float radius = Mathf.Max(0.01f, cameraCollisionRadius);
        if (drivenCamera != null && drivenCamera.orthographic)
        {
            radius = Mathf.Max(radius, drivenCamera.orthographicSize * 0.08f);
        }

        return radius;
    }

    private bool IsBlockingOrthographicCameraHit(RaycastHit hit)
    {
        if (!IsBlockingCameraHit(hit.collider))
        {
            return false;
        }

        return Vector3.Dot(hit.normal, Vector3.up) < OrthographicFloorNormalThreshold;
    }

    private bool IsBlockingCameraHit(Collider collider)
    {
        if (collider == null)
        {
            return false;
        }

        Transform hitTransform = collider.transform;
        if (playerRoot != null && (hitTransform == playerRoot || hitTransform.IsChildOf(playerRoot)))
        {
            return false;
        }

        if (drivenCameraTransform != null &&
            (hitTransform == drivenCameraTransform || hitTransform.IsChildOf(drivenCameraTransform)))
        {
            return false;
        }

        return hitTransform != transform && !hitTransform.IsChildOf(transform);
    }

    private void ApplyCursorState()
    {
        SetCursorState(!showCursorInGame, showCursorInGame);
    }

    private static void SetCursorState(bool shouldLock, bool forceVisible = false)
    {
        Cursor.lockState = shouldLock ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = forceVisible || !shouldLock;
    }

    private void ResolvePlayerRoot()
    {
        if (playerRoot != null)
        {
            return;
        }

        if (transform.parent != null)
        {
            playerRoot = transform.parent;
            return;
        }

        PlayerMotor playerMotor = FindAnyObjectByType<PlayerMotor>();
        if (playerMotor != null)
        {
            playerRoot = playerMotor.transform;
        }
    }

    private void ResolveTargeting()
    {
        if (targeting != null)
        {
            return;
        }

        if (playerRoot != null)
        {
            targeting = playerRoot.GetComponent<CameraTargeting>();
        }

        if (targeting == null)
        {
            targeting = GetComponent<CameraTargeting>();
        }
    }

    private void ResolveDrivenCamera()
    {
        if (drivenCamera != null && drivenCameraTransform != null)
        {
            return;
        }

        Camera ownCamera = GetComponent<Camera>();
        if (ownCamera != null)
        {
            drivenCamera = ownCamera;
            drivenCameraTransform = ownCamera.transform;
            return;
        }

        if (Camera.main != null)
        {
            drivenCamera = Camera.main;
            drivenCameraTransform = Camera.main.transform;
            return;
        }

        Camera anyCamera = FindAnyObjectByType<Camera>();
        if (anyCamera != null)
        {
            drivenCamera = anyCamera;
            drivenCameraTransform = anyCamera.transform;
        }
    }

    private void InitializeState()
    {
        if (playerRoot == null || drivenCameraTransform == null)
        {
            return;
        }

        Quaternion initialRotation = drivenCameraTransform.rotation;
        currentYaw = initialRotation.eulerAngles.y;
        targetYaw = currentYaw;
        baseTiltRotation = Quaternion.Inverse(Quaternion.AngleAxis(currentYaw, Vector3.up)) * initialRotation;
        activeLockOnTarget = GetRequestedLockOnTarget();
        smoothedBaseAnchor = GetDesiredBaseAnchor();
        smoothedScreenOffset = Vector3.zero;
        lastPlayerPosition = playerRoot.position;
        invalidLookTargetTimer = 0f;
        hasUnsnappedPosition = false;
        isInitialized = true;

        ApplyHelperPose(smoothedBaseAnchor);
    }

    private void ResetExtendedLookOffset()
    {
        smoothedScreenOffset = Vector3.zero;
    }

    private void ApplyCameraSettings()
    {
        if (drivenCamera == null)
        {
            return;
        }

        drivenCamera.nearClipPlane = Mathf.Max(0.001f, nearClipPlane);
        drivenCamera.farClipPlane = Mathf.Max(drivenCamera.nearClipPlane + 0.1f, farClipPlane);

        PixelPerfectGrid grid = GetPixelGrid();
        if (grid != null && grid.DrivesOrthographicSize)
        {
            return;
        }

        if (drivenCamera.orthographic)
        {
            drivenCamera.orthographicSize = Mathf.Max(0.1f, orthographicSize);
        }
    }

    private void MigrateSerializedState()
    {
        if (serializedVersion < 1)
        {
            if ((centerOffset - new Vector3(0f, 1.6f, 0f)).sqrMagnitude < 0.0001f)
            {
                centerOffset = Vector3.zero;
            }
        }

        if (serializedVersion < 2 && legacyLookTarget != null)
        {
            CameraTargetable migratedTarget = ResolveTargetable(legacyLookTarget);
            if (migratedTarget != null && targeting != null && targeting.TrySetTarget(migratedTarget))
            {
                legacyLookTarget = null;
            }
            else if (migratedTarget == null)
            {
                legacyLookTarget = null;
            }
        }

        serializedVersion = CurrentVersion;
    }

    private void OnDrawGizmosSelected()
    {
        Transform previewPlayerRoot = playerRoot != null ? playerRoot : transform.parent;
        if (previewPlayerRoot == null)
        {
            return;
        }

        Vector3 playerPoint = previewPlayerRoot.position + centerOffset;
        Vector3 orbitCenter = playerPoint;
        Transform previewTarget = targeting != null ? targeting.CurrentTarget : SanitizeLockOnTarget(legacyLookTarget);
        if (TryGetTargetFocusPoint(previewTarget, out Vector3 previewTargetPoint))
        {
            orbitCenter = Vector3.Lerp(playerPoint, previewTargetPoint, 0.5f);
        }

        Vector3 previewOffset = Application.isPlaying
            ? smoothedScreenOffset
            : GetWorldOffsetFromScreenBias(GetCursorViewportBias(), orbitCenter.y) * Mathf.Max(0f, extendedLookStrength);
        Vector3 finalAnchor = orbitCenter + previewOffset;
        Vector3 orbitDrawCenter = finalAnchor + Vector3.up * cameraHeight;

        DrawOrbitCircle(orbitDrawCenter, Mathf.Max(0.1f, cameraDistance), 48);

        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.85f);
        Gizmos.DrawSphere(playerPoint, 0.06f);

        Gizmos.color = Color.cyan;
        Gizmos.DrawSphere(finalAnchor, 0.08f);
        Gizmos.DrawLine(playerPoint, finalAnchor);

        if (previewTarget != null && TryGetTargetFocusPoint(previewTarget, out previewTargetPoint))
        {
            Gizmos.color = Color.red;
            Gizmos.DrawSphere(previewTargetPoint, 0.06f);
            Gizmos.DrawLine(finalAnchor, previewTargetPoint);
        }
    }

    private static void DrawOrbitCircle(Vector3 center, float radius, int segments)
    {
        Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.85f);

        Vector3 previousPoint = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            Vector3 nextPoint = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            Gizmos.DrawLine(previousPoint, nextPoint);
            previousPoint = nextPoint;
        }
    }

    private Transform SanitizeLockOnTarget(Transform candidate)
    {
        CameraTargetable targetable = ResolveTargetable(candidate);
        return IsExternalLockOnTarget(targetable) ? targetable.transform : null;
    }

    private static CameraTargetable ResolveTargetable(Transform candidate)
    {
        if (candidate == null)
        {
            return null;
        }

        return candidate.GetComponent<CameraTargetable>() ??
               candidate.GetComponentInParent<CameraTargetable>();
    }

    private bool TryGetTargetFocusPoint(Transform candidate, out Vector3 focusPoint)
    {
        focusPoint = Vector3.zero;
        CameraTargetable targetable = ResolveTargetable(candidate);
        if (!IsExternalLockOnTarget(targetable))
        {
            return false;
        }

        focusPoint = targetable.FocusPoint;
        return true;
    }

    private Transform GetTargetFocusTransform(Transform candidate)
    {
        CameraTargetable targetable = ResolveTargetable(candidate);
        return IsExternalLockOnTarget(targetable) ? targetable.FocusTransform : playerRoot;
    }

    private bool IsExternalLockOnTarget(CameraTargetable candidate)
    {
        return candidate != null &&
               candidate.isActiveAndEnabled &&
               playerRoot != null &&
               candidate.transform != playerRoot &&
               !candidate.transform.IsChildOf(playerRoot);
    }
}
