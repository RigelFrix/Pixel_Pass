using PixelPass;
using UnityEngine;
using EtherealStar.Diagnostics;
using EtherealStar.Locomotion;

namespace EtherealStar.CameraRig
{
    /// <summary>
    /// Gameplay camera rig ported directly from RigelFrix.github.io (world-camera.js, world.js,
    /// lock-on.js) and integrated with PixelPass's <see cref="PixelPerfectGrid"/> snap contract.
    ///
    /// Places the camera directly at <c>viewAnchor + sphericalOffset</c> looking straight at
    /// <c>viewAnchor</c> (no legacy wall pull-in or orthographic ground-clearance offset), with:
    /// - 45.71 deg pitch / 225 deg initial diagonal yaw
    /// - Speed-adaptive follow damping (6..18/s), optional world bounds, and keep-in-frame (0.35)
    /// - Subtle meter-capped cursor peek (0.80 m / 0.45 m, 6/s) activated only after mouse movement
    /// - RMB drag / gamepad yaw orbit (14/s free, 10/s lock-on)
    /// - Lock-on midpoint framing, safe-viewport validation (18 m / 18 deg / 0.08 / 0.2 s), and empty-MMB aim
    /// - Damped vertical landing dip, unsnapped combat hit shake, and optional see-through shader globals
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Ethereal Star/Camera/Game Camera Controller")]
    public sealed class GameCameraController : MonoBehaviour
    {
        [Header("Configuration")]
        [Tooltip("Editable camera settings asset (Create -> Camera -> Camera Rig Settings). Uses runtime defaults if left empty.")]
        [SerializeField] private CameraRigSettings settings;

        [Header("Scene References")]
        [Tooltip("Exact character pivot/model transform the camera centers on (e.g. PlayerModel or Niko root). Falls back to Player Root when empty.")]
        [SerializeField] private Transform followTarget;

        [Tooltip("Player gameplay root owning PlayerMotor and CameraTargeting. Auto-finds PlayerMotor when empty.")]
        [SerializeField] private Transform playerRoot;

        [Tooltip("Camera driven by this rig. Auto-finds Camera.main when empty.")]
        [SerializeField] private Camera drivenCamera;

        [Tooltip("Optional targeting component on the player. Auto-resolved from Player Root when empty.")]
        [SerializeField] private CameraTargeting targeting;

        [Tooltip("Optional player motor for empty middle-click character aiming. Auto-resolved from Player Root when empty.")]
        [SerializeField] private PlayerMotor playerMotor;

        [Header("Rig Modules (Auto-Resolved on This Object)")]
        [SerializeField] private CameraInputHandler inputHandler;
        [SerializeField] private CameraImpulseFeedback impulseFeedback;
        [SerializeField] private CameraOcclusionBroadcaster occlusionBroadcaster;
        [SerializeField] private CameraContextDirector contextDirector;

        private CameraRigSettings runtimeFallbackSettings;
        private Transform drivenCameraTransform;
        private Transform activeLockOnTarget;
        private CameraContextOutput activeContextOutput;
        private Vector3 smoothedBaseAnchor;
        private Vector3 lastDesiredBaseAnchor;
        private Vector3 smoothedCursorOffset;
        private Vector3 viewAnchor;
        private Vector3 lastFollowPosition;
        private Vector3 screenUp = Vector3.forward;
        private Vector3 screenRight = Vector3.right;
        private Vector3 cameraOffset = new Vector3(0f, 11.45f, -11.17f);

        private const float LockOnAcquireGraceSec = 0.75f;

        private readonly RaycastHit[] aimRaycastHits = new RaycastHit[16];
        private float targetYawDegrees;
        private float currentYawDegrees;
        private float lockOnManualYawOffset;
        private bool wasManualOrbitingWhileLocked;
        private float lockOnAcquireGraceTimer;
        private float currentPitchDegrees = CameraOrbitMath.DefaultPitchDegrees;
        private float invalidLockOnTimer;
        private bool isInitialized;

        public static GameCameraController Active { get; private set; }

        public CameraRigSettings Settings => settings != null ? settings : EnsureRuntimeFallbackSettings();
        public Camera DrivenCamera => drivenCamera;
        public Transform PlayerRoot => playerRoot;
        public Transform FollowTarget => followTarget != null ? followTarget : playerRoot;
        public Transform ActiveFocusTarget => HasActiveLockOn
            ? GetTargetFocusTransform(activeLockOnTarget)
            : (activeContextOutput.PrimaryFocusEnemy != null ? activeContextOutput.PrimaryFocusEnemy : FollowTarget);
        public bool HasActiveLockOn => activeLockOnTarget != null;
        public CameraContextDirector ContextDirector => contextDirector;
        public CameraContextOutput ActiveContextOutput => activeContextOutput;
        public CameraContextState ActiveContextState => contextDirector != null ? activeContextOutput.State : CameraContextState.Exploration;
        public CameraFocusMode ActiveFocusMode => HasActiveLockOn
            ? CameraFocusMode.ManualLockOn
            : (contextDirector != null ? activeContextOutput.FocusMode : CameraFocusMode.AwarenessOnly);

        /// <summary>Ground-plane forward axis aligned with camera look yaw (RigelFrix screenUp).</summary>
        public Vector3 ScreenUp => screenUp;

        /// <summary>Ground-plane right axis aligned with camera look yaw (RigelFrix screenRight).</summary>
        public Vector3 ScreenRight => screenRight;

        /// <summary>Current smoothed horizontal look yaw in degrees (0 = looking +Z).</summary>
        public float CurrentYawDegrees => currentYawDegrees;

        /// <summary>Target horizontal look yaw in degrees (0 = looking +Z).</summary>
        public float TargetYawDegrees => targetYawDegrees;

        /// <summary>Manual relative yaw offset (degrees) preserved around the active Manual Lock-On target.</summary>
        public float LockOnManualYawOffset => lockOnManualYawOffset;

        /// <summary>Current downward camera elevation angle in degrees.</summary>
        public float PitchDegrees => currentPitchDegrees;

        /// <summary>World-space anchor the camera is currently looking at (smoothed base anchor + cursor peek).</summary>
        public Vector3 ViewAnchor => viewAnchor;

        private void Reset()
        {
            ResolveReferences();
        }

        private void Awake()
        {
            ResolveReferences();
            InitializeState();
        }

        private void OnEnable()
        {
            if (Active != null && Active != this && Active.isActiveAndEnabled)
            {
                Debug.LogWarning(
                    $"Multiple GameCameraControllers are active ('{Active.name}' and '{name}'). Disabling this instance.",
                    this);
                enabled = false;
                return;
            }

            Active = this;
            ResolveReferences();
            ApplyCursorState();
            SubscribeEvents();
        }

        private void OnDisable()
        {
            UnsubscribeEvents();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (Active == this)
            {
                Active = null;
            }
        }

        private void OnDestroy()
        {
            if (runtimeFallbackSettings != null)
            {
                Destroy(runtimeFallbackSettings);
                runtimeFallbackSettings = null;
            }
        }

        private void OnValidate()
        {
            ResolveReferences();
            if (!Application.isPlaying && drivenCamera != null)
            {
                ApplyCameraClipAndProjectionSettings();
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                smoothedCursorOffset = Vector3.zero;
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                smoothedCursorOffset = Vector3.zero;
            }
        }

        private void LateUpdate()
        {
            if (!TryEnsureReady())
            {
                return;
            }

            CameraRigSettings cfg = Settings;
            Transform target = FollowTarget;
            ApplyCameraClipAndProjectionSettings();

            float deltaTime = Mathf.Max(Time.deltaTime, 0.0001f);
            UpdateActiveLockOnTarget(deltaTime, target, cfg);
            EvaluateContextDirector(deltaTime, target, cfg);
            UpdateYaw(deltaTime, target, cfg);

            currentPitchDegrees = Mathf.Clamp(currentPitchDegrees, CameraOrbitMath.MinPitchDegrees, CameraOrbitMath.MaxPitchDegrees);
            float reach = GetFocusDistance(cfg);
            CameraOrbitMath.ComputeGroundAxes(currentYawDegrees, out screenUp, out screenRight);
            cameraOffset = CameraOrbitMath.ComputeOrbitOffset(currentYawDegrees, currentPitchDegrees, reach);

            float playerSpeed = (target.position - lastFollowPosition).magnitude / deltaTime;
            float followRate = CameraOrbitMath.ComputeFollowResponsiveness(
                playerSpeed,
                cfg.speedForMaxFollowResponse,
                cfg.minFollowResponsiveness,
                cfg.maxFollowResponsiveness);
            if (contextDirector != null && cfg.context != null && cfg.context.enableContextDirector)
            {
                followRate *= Mathf.Clamp(activeContextOutput.FollowResponsivenessScale, 0.35f, 1.5f);
            }

            Vector3 desiredBaseAnchor = ComputeDesiredBaseAnchor(target, cfg);
            lastDesiredBaseAnchor = desiredBaseAnchor;
            Quaternion desiredRotation = CameraOrbitMath.ComputeOrbitRotation(
                currentYawDegrees,
                currentPitchDegrees,
                Vector3.zero);

            if (cfg.reducedMotion)
            {
                smoothedBaseAnchor = desiredBaseAnchor;
                smoothedCursorOffset = Vector3.zero;
            }
            else
            {
                smoothedBaseAnchor = CameraOrbitMath.Damp(smoothedBaseAnchor, desiredBaseAnchor, followRate, deltaTime);
                Vector3 desiredCursorOffset = ComputeBoundedCursorPeek(target, desiredBaseAnchor, desiredRotation, cfg);
                smoothedCursorOffset = CameraOrbitMath.Damp(
                    smoothedCursorOffset,
                    desiredCursorOffset,
                    cfg.cursorPeekResponsiveness,
                    deltaTime);
            }

            viewAnchor = smoothedBaseAnchor + smoothedCursorOffset;
            Vector3 unsnappedCameraPosition = viewAnchor + cameraOffset;

            Vector3 snappedFeedback = Vector3.zero;
            Vector3 unsnappedFeedback = Vector3.zero;
            if (impulseFeedback != null)
            {
                impulseFeedback.StepAndEvaluate(
                    desiredRotation,
                    deltaTime,
                    cfg.reducedMotion,
                    out snappedFeedback,
                    out unsnappedFeedback);
            }

            Vector3 finalPosition = SnapToPixelGrid(unsnappedCameraPosition + snappedFeedback, desiredRotation) + unsnappedFeedback;
            drivenCameraTransform.SetPositionAndRotation(finalPosition, desiredRotation);
            UpdateRigHelperTransform();

            if (occlusionBroadcaster != null)
            {
                occlusionBroadcaster.Publish(drivenCamera, target, target.gameObject.activeInHierarchy);
            }

            lastFollowPosition = target.position;
        }

        #region Public API

        /// <summary>Switches the active camera configuration preset at runtime (e.g., island vs gym).</summary>
        public void ApplySettings(CameraRigSettings newSettings, bool applyInitialPose = false)
        {
            settings = newSettings;
            ApplyCursorState();
            ApplyCameraClipAndProjectionSettings();
            if (applyInitialPose)
            {
                InitializeState();
            }
        }

        /// <summary>Sets the horizontal look yaw goal (degrees, 0 = looking +Z) and eases smoothly toward it.</summary>
        public void SetYawGoal(float yawDegrees)
        {
            targetYawDegrees = yawDegrees;
            lockOnManualYawOffset = 0f;
            wasManualOrbitingWhileLocked = false;
        }

        /// <summary>Snaps both current and target horizontal look yaw immediately (degrees).</summary>
        public void SetYawImmediate(float yawDegrees)
        {
            currentYawDegrees = yawDegrees;
            targetYawDegrees = yawDegrees;
            lockOnManualYawOffset = 0f;
            wasManualOrbitingWhileLocked = false;
            CameraOrbitMath.ComputeGroundAxes(currentYawDegrees, out screenUp, out screenRight);
            cameraOffset = CameraOrbitMath.ComputeOrbitOffset(currentYawDegrees, currentPitchDegrees, GetFocusDistance(Settings));
        }

        /// <summary>Aligns the camera smoothly behind the supplied horizontal forward direction.</summary>
        public void AlignBehindDirection(Vector3 worldForward)
        {
            Vector3 flat = Vector3.ProjectOnPlane(worldForward, Vector3.up);
            if (flat.sqrMagnitude < 0.0001f)
            {
                return;
            }

            targetYawDegrees = CameraOrbitMath.YawDegreesFromDirection(flat);
            lockOnManualYawOffset = 0f;
            wasManualOrbitingWhileLocked = false;
        }

        /// <summary>Updates the camera elevation angle in degrees (clamped to RigelFrix pitch bounds).</summary>
        public void SetPitchDegrees(float pitchDegrees)
        {
            currentPitchDegrees = Mathf.Clamp(pitchDegrees, CameraOrbitMath.MinPitchDegrees, CameraOrbitMath.MaxPitchDegrees);
            cameraOffset = CameraOrbitMath.ComputeOrbitOffset(currentYawDegrees, currentPitchDegrees, GetFocusDistance(Settings));
        }

        /// <summary>Programmatically sets a lock-on target.</summary>
        public void SetLookTarget(Transform target)
        {
            ResolveReferences();
            Transform sanitized = SanitizeLockOnTarget(target);
            if (sanitized == null)
            {
                ClearLookTarget();
                return;
            }

            bool changed = sanitized != activeLockOnTarget;
            targeting?.TrySetTarget(sanitized);
            activeLockOnTarget = sanitized;
            invalidLockOnTimer = 0f;
            if (changed)
            {
                lockOnManualYawOffset = 0f;
                wasManualOrbitingWhileLocked = false;
                lockOnAcquireGraceTimer = LockOnAcquireGraceSec;
            }
        }

        /// <summary>Clears any active lock-on target while preserving the current camera yaw cleanly.</summary>
        public void ClearLookTarget()
        {
            ResolveReferences();
            bool wasLocked = activeLockOnTarget != null;
            targeting?.ClearTarget();
            activeLockOnTarget = null;
            invalidLockOnTimer = 0f;
            lockOnManualYawOffset = 0f;
            wasManualOrbitingWhileLocked = false;
            lockOnAcquireGraceTimer = 0f;
            if (wasLocked)
            {
                targetYawDegrees = currentYawDegrees;
            }
        }

        /// <summary>
        /// Resolves a horizontal world direction from <paramref name="planeOrigin"/> toward the ground-plane
        /// intersection of a ray cast through <paramref name="screenPoint"/> using the live camera
        /// (including active zoom and cursor peek). Mirrors RigelFrix cameraApi.directionAt.
        /// </summary>
        public bool TryGetGroundDirectionAtScreenPoint(Vector2 screenPoint, Vector3 planeOrigin, out Vector3 direction)
        {
            direction = Vector3.zero;
            if (drivenCamera == null || Screen.width <= 0 || Screen.height <= 0)
            {
                return false;
            }

            Ray ray = drivenCamera.ScreenPointToRay(screenPoint);
            Plane groundPlane = new Plane(Vector3.up, planeOrigin);
            Vector3 rawDirection;

            if (groundPlane.Raycast(ray, out float enter) && enter > 0f)
            {
                rawDirection = ray.GetPoint(enter) - planeOrigin;
            }
            else
            {
                rawDirection = ray.direction;
            }

            rawDirection.y = 0f;
            if (rawDirection.sqrMagnitude <= 0.04f)
            {
                return false;
            }

            direction = rawDirection.normalized;
            return true;
        }

        /// <summary>
        /// Resolves a 3D world-space cursor aim point from <paramref name="screenPoint"/> using the live
        /// camera (angled orthographic or perspective), accurately handling different distances and elevations.
        /// </summary>
        public bool TryResolveAimPointAtScreenPoint(
            Vector2 screenPoint,
            float playerBaseY,
            float fallbackAimPlaneY,
            Transform ignoreRootA,
            Transform ignoreRootB,
            LayerMask raycastLayers,
            out Vector3 worldAimPoint)
        {
            worldAimPoint = Vector3.zero;
            Camera rayCam = drivenCamera != null ? drivenCamera : Camera.main;
            if (rayCam == null || Screen.width <= 0 || Screen.height <= 0)
            {
                return false;
            }

            Ray ray = rayCam.ScreenPointToRay(screenPoint);
            return ResolveAimPointFromRay(
                ray,
                playerBaseY,
                fallbackAimPlaneY,
                ignoreRootA,
                ignoreRootB,
                raycastLayers,
                aimRaycastHits,
                out worldAimPoint);
        }

        /// <summary>
        /// Pure ray-to-world cursor aim resolver shared by live gameplay and EditMode tests:
        /// 1. Direct ray hit on an enemy/targetable collider or vertical wall/obstacle -> exact 3D hit point.
        /// 2. Floor/deck at a different elevation from <paramref name="playerBaseY"/> (or far below
        ///    <paramref name="fallbackAimPlaneY"/>) -> ray intersection slightly above that deck surface.
        /// 3. Same-elevation open ground or empty sky -> ray intersection on <paramref name="fallbackAimPlaneY"/>
        ///    so projectiles travel cleanly through the exact screen cursor pixel at any distance.
        /// </summary>
        public static bool ResolveAimPointFromRay(
            Ray ray,
            float playerBaseY,
            float fallbackAimPlaneY,
            Transform ignoreRootA,
            Transform ignoreRootB,
            LayerMask raycastLayers,
            RaycastHit[] hitBuffer,
            out Vector3 worldAimPoint)
        {
            worldAimPoint = Vector3.zero;
            if (ray.direction.sqrMagnitude < 1e-6f)
            {
                return false;
            }

            bool foundHit = false;
            RaycastHit bestHit = default;
            if (hitBuffer != null && hitBuffer.Length > 0 && raycastLayers.value != 0)
            {
                int hitCount = Physics.RaycastNonAlloc(ray, hitBuffer, 300f, raycastLayers, QueryTriggerInteraction.Ignore);
                float bestDist = float.PositiveInfinity;
                for (int i = 0; i < hitCount; i++)
                {
                    RaycastHit h = hitBuffer[i];
                    if (h.collider == null || h.collider.isTrigger) continue;
                    Transform ht = h.collider.transform;
                    if (ignoreRootA != null && (ht == ignoreRootA || ht.IsChildOf(ignoreRootA))) continue;
                    if (ignoreRootB != null && (ht == ignoreRootB || ht.IsChildOf(ignoreRootB))) continue;
                    if (h.distance < bestDist)
                    {
                        bestDist = h.distance;
                        bestHit = h;
                        foundHit = true;
                    }
                }
            }

            if (foundHit)
            {
                Transform ht = bestHit.collider.transform;
                bool isEnemyOrTarget =
                    ht.GetComponentInParent<CameraTargetable>() != null ||
                    ht.GetComponentInParent<ICameraCombatActor>() != null ||
                    ht.GetComponentInParent<EtherealStar.Locomotion.IDodgeableThreat>() != null ||
                    ht.GetComponentInParent<EtherealStar.Locomotion.ICounterableProjectileThreat>() != null;

                if (isEnemyOrTarget || bestHit.normal.y < 0.55f)
                {
                    worldAimPoint = bestHit.point;
                    return true;
                }

                bool differentElevation = Mathf.Abs(bestHit.point.y - playerBaseY) > 0.85f ||
                                          (fallbackAimPlaneY - bestHit.point.y) > 4.20f;
                if (differentElevation)
                {
                    float elevPlaneY = bestHit.point.y + 0.85f;
                    Plane elevPlane = new Plane(Vector3.up, new Vector3(0f, elevPlaneY, 0f));
                    if (elevPlane.Raycast(ray, out float enterElev) && enterElev > 0f)
                    {
                        worldAimPoint = ray.GetPoint(enterElev);
                        return true;
                    }

                    worldAimPoint = bestHit.point + Vector3.up * 0.85f;
                    return true;
                }
            }

            Plane aimPlane = new Plane(Vector3.up, new Vector3(0f, fallbackAimPlaneY, 0f));
            if (aimPlane.Raycast(ray, out float enterAim) && enterAim > 0f)
            {
                worldAimPoint = ray.GetPoint(enterAim);
                return true;
            }

            if (foundHit)
            {
                worldAimPoint = new Vector3(bestHit.point.x, fallbackAimPlaneY, bestHit.point.z);
                return true;
            }

            return false;
        }

        /// <summary>Returns the live orthographic half-height (respecting PixelPerfectGrid when active).</summary>
        public float GetCurrentOrthographicSize()
        {
            PixelPerfectGrid grid = GetPixelGrid();
            if (grid != null && grid.DrivesOrthographicSize)
            {
                return grid.EffectiveOrthographicSize;
            }

            if (drivenCamera != null && drivenCamera.orthographic)
            {
                return drivenCamera.orthographicSize;
            }

            return Mathf.Max(0.1f, Settings.fallbackOrthographicSize);
        }

        /// <summary>Returns current visible half-width and half-height in world meters at the focus plane.</summary>
        public void GetVisibleHalfExtents(out float halfWidth, out float halfHeight)
        {
            CameraRigSettings cfg = Settings;
            float aspect = drivenCamera != null && drivenCamera.aspect > 0.01f
                ? drivenCamera.aspect
                : (Screen.height > 0 ? Screen.width / (float)Screen.height : 16f / 9f);

            bool isOrtho = drivenCamera == null || drivenCamera.orthographic;
            float fov = drivenCamera != null ? drivenCamera.fieldOfView : 28f;
            float focusDist = GetFocusDistance(cfg);

            CameraOrbitMath.ComputeVisibleHalfExtents(
                isOrtho,
                GetCurrentOrthographicSize(),
                fov,
                aspect,
                focusDist,
                out halfWidth,
                out halfHeight);
        }

        /// <summary>Returns true if <paramref name="worldPoint"/> lies inside the padded lock-on safe viewport.</summary>
        public bool IsWorldPointInSafeViewport(Vector3 worldPoint)
        {
            if (drivenCamera == null || drivenCameraTransform == null)
            {
                return false;
            }

            return CameraOrbitMath.IsPointInSafeViewport(
                drivenCamera.projectionMatrix,
                drivenCameraTransform.position,
                drivenCameraTransform.rotation,
                drivenCamera.nearClipPlane,
                drivenCamera.farClipPlane,
                worldPoint,
                Settings.lockOnSafeViewportPadding);
        }

        #endregion

        #region Internal Framing & Lock-On

        private bool TryEnsureReady()
        {
            ResolveReferences();
            if (FollowTarget == null || drivenCameraTransform == null)
            {
                return false;
            }

            if (!isInitialized)
            {
                InitializeState();
            }

            return true;
        }

        private void InitializeState()
        {
            Transform target = FollowTarget;
            if (target == null || drivenCameraTransform == null)
            {
                return;
            }

            CameraRigSettings cfg = Settings;
            currentPitchDegrees = Mathf.Clamp(cfg.pitchDegrees, CameraOrbitMath.MinPitchDegrees, CameraOrbitMath.MaxPitchDegrees);
            currentYawDegrees = cfg.initialYawDegrees;
            targetYawDegrees = currentYawDegrees;
            lockOnManualYawOffset = 0f;
            wasManualOrbitingWhileLocked = false;

            CameraOrbitMath.ComputeGroundAxes(currentYawDegrees, out screenUp, out screenRight);
            cameraOffset = CameraOrbitMath.ComputeOrbitOffset(currentYawDegrees, currentPitchDegrees, GetFocusDistance(cfg));

            activeLockOnTarget = targeting != null ? SanitizeLockOnTarget(targeting.CurrentTarget) : null;
            contextDirector?.ResetState();
            activeContextOutput = new CameraContextOutput
            {
                State = CameraContextState.Exploration,
                FocusMode = HasActiveLockOn ? CameraFocusMode.ManualLockOn : CameraFocusMode.AwarenessOnly,
                DesiredZoomMultiplier = 1f,
                FollowResponsivenessScale = 1f,
                CursorPeekScale = 1f,
                EffectiveSafeExtentFraction = cfg.frameSafeExtentFraction,
            };
            smoothedBaseAnchor = ComputeDesiredBaseAnchor(target, cfg);
            lastDesiredBaseAnchor = smoothedBaseAnchor;
            smoothedCursorOffset = Vector3.zero;
            viewAnchor = smoothedBaseAnchor;
            lastFollowPosition = target.position;
            invalidLockOnTimer = 0f;
            lockOnAcquireGraceTimer = activeLockOnTarget != null ? LockOnAcquireGraceSec : 0f;
            isInitialized = true;

            Quaternion initialRotation = CameraOrbitMath.ComputeOrbitRotation(currentYawDegrees, currentPitchDegrees, Vector3.zero);
            drivenCameraTransform.SetPositionAndRotation(SnapToPixelGrid(viewAnchor + cameraOffset, initialRotation), initialRotation);
            UpdateRigHelperTransform();

            Vector3 vp = drivenCamera.WorldToViewportPoint(target.position);
            DevLog.Event(
                "Camera",
                "Initialized",
                $"target={target.name} pos={target.position:F2} camPos={drivenCameraTransform.position:F2} yaw={currentYawDegrees:F1} pitch={currentPitchDegrees:F2} viewport=({vp.x:F2},{vp.y:F2})");
        }

        private void EvaluateContextDirector(float deltaTime, Transform target, CameraRigSettings cfg)
        {
            bool enabledContext = cfg.context != null && cfg.context.enableContextDirector;
            if (enabledContext && contextDirector == null && Application.isPlaying)
            {
                contextDirector = GetComponent<CameraContextDirector>() ?? gameObject.AddComponent<CameraContextDirector>();
            }

            if (!enabledContext || contextDirector == null)
            {
                activeContextOutput = new CameraContextOutput
                {
                    State = CameraContextState.Exploration,
                    FocusMode = HasActiveLockOn ? CameraFocusMode.ManualLockOn : CameraFocusMode.AwarenessOnly,
                    DesiredZoomMultiplier = 1f,
                    FollowResponsivenessScale = 1f,
                    CursorPeekScale = 1f,
                    EffectiveSafeExtentFraction = cfg.frameSafeExtentFraction,
                };
                CameraZoomController.Active?.ClearContextZoomMultiplier();
                return;
            }

            Vector3 lockFocus = Vector3.zero;
            Transform lockTarget = null;
            if (HasActiveLockOn && TryGetTargetFocusPoint(activeLockOnTarget, out lockFocus))
            {
                lockTarget = activeLockOnTarget;
            }

            // Compute base visible half-extents WITHOUT contextual zoom applied so framing never feeds back into itself
            GetVisibleHalfExtents(out float liveHalfW, out float liveHalfH);
            float appliedContextZoom = CameraZoomController.Active != null
                ? Mathf.Max(0.25f, CameraZoomController.Active.CurrentContextZoom)
                : 1f;
            float baseHalfW = liveHalfW / appliedContextZoom;
            float baseHalfH = liveHalfH / appliedContextZoom;

            activeContextOutput = contextDirector.EvaluateRuntime(
                playerRoot,
                target,
                lockTarget,
                lockFocus,
                currentYawDegrees,
                currentPitchDegrees,
                baseHalfW,
                baseHalfH,
                deltaTime,
                cfg);

            if (CameraZoomController.Active != null)
            {
                if (cfg.context.enableContextualZoom)
                {
                    float zoomResp = HasActiveLockOn && activeContextOutput.DesiredZoomMultiplier > appliedContextZoom + 0.01f
                        ? Mathf.Max(cfg.context.contextZoomResponsiveness, 3.6f)
                        : cfg.context.contextZoomResponsiveness;
                    CameraZoomController.Active.SetContextZoomMultiplier(
                        activeContextOutput.DesiredZoomMultiplier,
                        zoomResp);
                }
                else
                {
                    CameraZoomController.Active.ClearContextZoomMultiplier();
                }
            }
        }

        /// <summary>
        /// Deterministic yaw authority step enforcing Pixel_Pass's camera control priority hierarchy:
        /// 1. Manual RMB / gamepad orbit always takes priority and never fights player input (unlocked or locked-on).
        /// 2. Outside Manual Lock-On, chosen camera yaw is preserved indefinitely after RMB release (no auto-recentering;
        ///    legacy soft yaw assist only executes when explicitly opted in via <paramref name="allowSoftYawAssist"/>).
        /// 3. During Manual Lock-On, automatic target-oriented yaw tracks the locked target around Niko while preserving
        ///    any manual RMB relative viewing offset (<paramref name="lockOnManualYawOffset"/>).
        /// </summary>
        public static void StepYawAuthority(
            ref float currentYawDegrees,
            ref float targetYawDegrees,
            ref float lockOnManualYawOffset,
            ref bool wasManualOrbitingWhileLocked,
            bool hasActiveLockOn,
            bool hasBaseLockYaw,
            float baseLockYawDegrees,
            bool isOrbitDragging,
            float manualYawDeltaDegrees,
            bool allowSoftYawAssist,
            bool hasSoftYawGoal,
            float softYawGoalDegrees,
            float softYawMaxSpeedDegPerSec,
            float freeLookYawResponsiveness,
            float lockOnYawResponsiveness,
            bool reducedMotion,
            float deltaTime)
        {
            bool playerOrbited = isOrbitDragging || Mathf.Abs(manualYawDeltaDegrees) > 0.0001f;

            if (hasActiveLockOn)
            {
                if (playerOrbited)
                {
                    if (!wasManualOrbitingWhileLocked)
                    {
                        targetYawDegrees = currentYawDegrees;
                    }

                    targetYawDegrees += manualYawDeltaDegrees;
                    if (hasBaseLockYaw)
                    {
                        lockOnManualYawOffset = Mathf.DeltaAngle(baseLockYawDegrees, targetYawDegrees);
                    }

                    wasManualOrbitingWhileLocked = true;
                    currentYawDegrees = reducedMotion
                        ? targetYawDegrees
                        : CameraOrbitMath.DampAngle(currentYawDegrees, targetYawDegrees, freeLookYawResponsiveness, deltaTime);
                    return;
                }

                wasManualOrbitingWhileLocked = false;
                if (hasBaseLockYaw)
                {
                    targetYawDegrees = baseLockYawDegrees + lockOnManualYawOffset;
                }

                currentYawDegrees = reducedMotion
                    ? targetYawDegrees
                    : CameraOrbitMath.DampAngle(currentYawDegrees, targetYawDegrees, lockOnYawResponsiveness, deltaTime);
                return;
            }

            lockOnManualYawOffset = 0f;
            wasManualOrbitingWhileLocked = false;

            if (playerOrbited)
            {
                targetYawDegrees += manualYawDeltaDegrees;
            }
            else if (!reducedMotion &&
                     allowSoftYawAssist &&
                     hasSoftYawGoal &&
                     softYawMaxSpeedDegPerSec > 0.01f)
            {
                float maxStep = softYawMaxSpeedDegPerSec * deltaTime;
                targetYawDegrees = Mathf.MoveTowardsAngle(targetYawDegrees, softYawGoalDegrees, maxStep);
            }

            currentYawDegrees = reducedMotion
                ? targetYawDegrees
                : CameraOrbitMath.DampAngle(currentYawDegrees, targetYawDegrees, freeLookYawResponsiveness, deltaTime);
        }

        private void UpdateYaw(float deltaTime, Transform target, CameraRigSettings cfg)
        {
            bool isOrbitDragging = false;
            float manualYawDelta = 0f;
            if (inputHandler != null)
            {
                float sign = cfg.invertOrbitHorizontal ? -1f : 1f;
                float mouseDelta = inputHandler.MouseOrbitDeltaX * cfg.mouseOrbitSensitivity * sign;
                float gamepadDelta = inputHandler.GamepadOrbitInputX * cfg.gamepadOrbitSensitivity * deltaTime * sign;
                manualYawDelta = mouseDelta + gamepadDelta;
                isOrbitDragging = inputHandler.IsOrbitDragging;
            }

            bool hasBaseLockYaw = false;
            float baseLockYaw = currentYawDegrees;
            if (HasActiveLockOn)
            {
                hasBaseLockYaw = TryGetLockOnYaw(target, activeLockOnTarget, out baseLockYaw);
            }

            float lockYawResp = cfg.lockOnYawResponsiveness;
            if (HasActiveLockOn &&
                contextDirector != null &&
                cfg.context != null &&
                cfg.context.enableContextDirector &&
                activeContextOutput.State == CameraContextState.PlayerAttackFocus)
            {
                // Keep camera steady during rapid combos & melee strikes
                lockYawResp *= Mathf.Lerp(0.45f, 1f, cfg.context.attackStabilityFactor);
            }

            bool allowSoftYaw = contextDirector != null &&
                                cfg.context != null &&
                                cfg.context.enableContextDirector &&
                                cfg.context.enableSoftYawAssist;

            StepYawAuthority(
                ref currentYawDegrees,
                ref targetYawDegrees,
                ref lockOnManualYawOffset,
                ref wasManualOrbitingWhileLocked,
                HasActiveLockOn,
                hasBaseLockYaw,
                baseLockYaw,
                isOrbitDragging,
                manualYawDelta,
                allowSoftYaw,
                activeContextOutput.HasSoftYawGoal,
                activeContextOutput.SoftYawGoalDegrees,
                activeContextOutput.SoftYawMaxSpeedDegPerSec,
                cfg.freeLookYawResponsiveness,
                lockYawResp,
                cfg.reducedMotion,
                deltaTime);
        }

        private Vector3 ComputeDesiredBaseAnchor(Transform target, CameraRigSettings cfg)
        {
            Vector3 playerFocus = target.position + cfg.focusOffset;
            Vector3 anchor = playerFocus;

            if (HasActiveLockOn && TryGetTargetFocusPoint(activeLockOnTarget, out Vector3 targetFocus))
            {
                anchor = Vector3.Lerp(anchor, targetFocus, cfg.lockOnMidpointWeight);
            }
            else if (contextDirector != null && cfg.context != null && cfg.context.enableContextDirector)
            {
                anchor += activeContextOutput.SmoothedAnchorOffset;
            }

            if (cfg.useWorldBounds)
            {
                anchor = new Vector3(
                    Mathf.Clamp(anchor.x, cfg.worldBoundsCenter.x - cfg.worldBoundsHalfExtents.x, cfg.worldBoundsCenter.x + cfg.worldBoundsHalfExtents.x),
                    anchor.y,
                    Mathf.Clamp(anchor.z, cfg.worldBoundsCenter.y - cfg.worldBoundsHalfExtents.y, cfg.worldBoundsCenter.y + cfg.worldBoundsHalfExtents.y));
            }

            if (cfg.keepPlayerInFrame)
            {
                GetVisibleHalfExtents(out float halfWidth, out float halfHeight);
                float safeExtent = cfg.frameSafeExtentFraction;
                if (contextDirector != null &&
                    cfg.context != null &&
                    cfg.context.enableContextDirector &&
                    activeContextOutput.EffectiveSafeExtentFraction > 0.05f)
                {
                    safeExtent = activeContextOutput.EffectiveSafeExtentFraction;
                }
                else if (HasActiveLockOn && cfg.context != null)
                {
                    safeExtent = Mathf.Max(cfg.frameSafeExtentFraction, cfg.context.combatSafeExtentFraction);
                }
                anchor = CameraOrbitMath.KeepPlayerInFrame(
                    anchor,
                    playerFocus,
                    screenRight,
                    screenUp,
                    currentPitchDegrees,
                    halfWidth,
                    halfHeight,
                    safeExtent);
            }

            return anchor;
        }

        private Vector3 ComputeBoundedCursorPeek(Transform target, Vector3 baseAnchor, Quaternion cameraRotation, CameraRigSettings cfg)
        {
            if (!cfg.enableCursorPeek || inputHandler == null ||
                !inputHandler.CanUseCursorPeek(cfg.recenterPeekOverUI, cfg.recenterPeekWhileOrbiting))
            {
                return Vector3.zero;
            }

            float strength = HasActiveLockOn ? cfg.lockOnPeekStrength : cfg.cursorPeekStrength;
            if (contextDirector != null && cfg.context != null && cfg.context.enableContextDirector && !HasActiveLockOn)
            {
                strength *= Mathf.Clamp01(activeContextOutput.CursorPeekScale);
            }
            if (strength <= 0.0001f)
            {
                return Vector3.zero;
            }

            GetVisibleHalfExtents(out float halfWidth, out float halfHeight);
            Vector3 desiredPeek = CameraOrbitMath.ComputeCursorPeekGoal(
                inputHandler.CursorViewportBias,
                screenRight,
                screenUp,
                currentPitchDegrees,
                halfWidth,
                halfHeight,
                cfg.cursorPeekViewportFraction,
                cfg.cursorPeekMaxWorldMeters,
                strength);

            if (!HasActiveLockOn || desiredPeek.sqrMagnitude <= 0.0001f)
            {
                return desiredPeek;
            }

            return ClampLockOnCursorPeek(target, desiredPeek, baseAnchor, cameraRotation, cfg);
        }

        private Vector3 ClampLockOnCursorPeek(
            Transform target,
            Vector3 requestedOffset,
            Vector3 baseAnchor,
            Quaternion cameraRotation,
            CameraRigSettings cfg)
        {
            if (!TryGetTargetFocusPoint(activeLockOnTarget, out Vector3 targetFocus))
            {
                return Vector3.zero;
            }

            Vector3 playerChest = target.position + (Vector3.up * cfg.playerChestHeight);
            if (IsLockOnPeekSafe(requestedOffset, baseAnchor, cameraRotation, playerChest, targetFocus, cfg))
            {
                return requestedOffset;
            }

            float low = 0f;
            float high = 1f;
            for (int i = 0; i < cfg.lockOnPeekClampIterations; i++)
            {
                float mid = (low + high) * 0.5f;
                if (IsLockOnPeekSafe(requestedOffset * mid, baseAnchor, cameraRotation, playerChest, targetFocus, cfg))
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

        private bool IsLockOnPeekSafe(
            Vector3 peekOffset,
            Vector3 baseAnchor,
            Quaternion cameraRotation,
            Vector3 playerChest,
            Vector3 targetFocus,
            CameraRigSettings cfg)
        {
            if (drivenCamera == null)
            {
                return true;
            }

            Vector3 trialCameraPosition = baseAnchor + peekOffset + cameraOffset;
            Matrix4x4 proj = drivenCamera.projectionMatrix;
            return CameraOrbitMath.IsPointInSafeViewport(proj, trialCameraPosition, cameraRotation, drivenCamera.nearClipPlane, drivenCamera.farClipPlane, playerChest, cfg.lockOnSafeViewportPadding) &&
                   CameraOrbitMath.IsPointInSafeViewport(proj, trialCameraPosition, cameraRotation, drivenCamera.nearClipPlane, drivenCamera.farClipPlane, targetFocus, cfg.lockOnSafeViewportPadding);
        }

        /// <summary>
        /// Returns true while the camera is actively panning, rotating, zooming out, or within initial lock-on
        /// acquisition grace so edge-of-screen targets do not immediately snap out of lock-on before framing settles.
        /// </summary>
        public static bool ShouldDeferLockOnViewportBreak(
            bool isOrbitDragging,
            float acquireGraceRemainingSec,
            float yawGapDegrees,
            float yawValidationAngleDegrees,
            float anchorLagMeters,
            float desiredContextZoom,
            float appliedContextZoom)
        {
            if (isOrbitDragging || acquireGraceRemainingSec > 0f)
            {
                return true;
            }

            if (yawGapDegrees > yawValidationAngleDegrees)
            {
                return true;
            }

            if (anchorLagMeters > 0.35f)
            {
                return true;
            }

            if (desiredContextZoom - appliedContextZoom > 0.03f)
            {
                return true;
            }

            return false;
        }

        private void UpdateActiveLockOnTarget(float deltaTime, Transform target, CameraRigSettings cfg)
        {
            Transform requested = targeting != null ? SanitizeLockOnTarget(targeting.CurrentTarget) : null;
            if (requested == null)
            {
                if (activeLockOnTarget != null)
                {
                    // Preserve the exact chosen camera orientation on unlock without snapping.
                    targetYawDegrees = currentYawDegrees;
                }

                activeLockOnTarget = null;
                invalidLockOnTimer = 0f;
                lockOnManualYawOffset = 0f;
                wasManualOrbitingWhileLocked = false;
                lockOnAcquireGraceTimer = 0f;
                return;
            }

            if (requested != activeLockOnTarget)
            {
                activeLockOnTarget = requested;
                invalidLockOnTimer = 0f;
                lockOnManualYawOffset = 0f;
                wasManualOrbitingWhileLocked = false;
                lockOnAcquireGraceTimer = LockOnAcquireGraceSec;
            }
            else if (lockOnAcquireGraceTimer > 0f)
            {
                lockOnAcquireGraceTimer = Mathf.Max(0f, lockOnAcquireGraceTimer - deltaTime);
            }

            if (IsLockOnTargetValid(target, activeLockOnTarget, cfg))
            {
                invalidLockOnTimer = 0f;
                return;
            }

            invalidLockOnTimer += deltaTime;
            if (invalidLockOnTimer >= cfg.lockOnLostDelay)
            {
                DevLog.Action("Camera", "LockOnBroken", $"target={activeLockOnTarget.name}");
                ClearLookTarget();
            }
        }

        private bool IsLockOnTargetValid(Transform target, Transform candidate, CameraRigSettings cfg)
        {
            if (!TryGetTargetFocusPoint(candidate, out Vector3 targetFocus))
            {
                return false;
            }

            Vector3 playerPos = target.position;
            Vector3 planarDelta = new Vector3(targetFocus.x - playerPos.x, 0f, targetFocus.z - playerPos.z);
            if (planarDelta.sqrMagnitude > cfg.maxLockOnDistance * cfg.maxLockOnDistance)
            {
                return false;
            }

            if (drivenCamera == null || drivenCameraTransform == null)
            {
                return true;
            }

            float yawGap = 0f;
            if (TryGetLockOnYaw(target, candidate, out float lockOnYaw))
            {
                yawGap = Mathf.Abs(Mathf.DeltaAngle(currentYawDegrees, lockOnYaw + lockOnManualYawOffset));
            }

            float anchorLag = Vector3.Distance(smoothedBaseAnchor, lastDesiredBaseAnchor);
            float appliedContextZoom = CameraZoomController.Active != null
                ? Mathf.Max(0.25f, CameraZoomController.Active.CurrentContextZoom)
                : 1f;
            float desiredContextZoom = cfg.context != null && cfg.context.enableContextDirector && cfg.context.enableContextualZoom
                ? activeContextOutput.DesiredZoomMultiplier
                : 1f;

            if (ShouldDeferLockOnViewportBreak(
                    inputHandler != null && inputHandler.IsOrbitDragging,
                    lockOnAcquireGraceTimer,
                    yawGap,
                    cfg.lockOnYawValidationAngle,
                    anchorLag,
                    desiredContextZoom,
                    appliedContextZoom))
            {
                return true;
            }

            Vector3 playerChest = target.position + (Vector3.up * cfg.playerChestHeight);
            Matrix4x4 proj = drivenCamera.projectionMatrix;
            return CameraOrbitMath.IsPointInSafeViewport(proj, drivenCameraTransform.position, drivenCameraTransform.rotation, drivenCamera.nearClipPlane, drivenCamera.farClipPlane, playerChest, cfg.lockOnSafeViewportPadding) &&
                   CameraOrbitMath.IsPointInSafeViewport(proj, drivenCameraTransform.position, drivenCameraTransform.rotation, drivenCamera.nearClipPlane, drivenCamera.farClipPlane, targetFocus, cfg.lockOnSafeViewportPadding);
        }

        private bool TryGetLockOnYaw(Transform target, Transform candidate, out float yawDegrees)
        {
            yawDegrees = currentYawDegrees;
            if (!TryGetTargetFocusPoint(candidate, out Vector3 targetFocus))
            {
                return false;
            }

            Vector3 toTarget = Vector3.ProjectOnPlane(targetFocus - target.position, Vector3.up);
            if (toTarget.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            yawDegrees = CameraOrbitMath.YawDegreesFromDirection(toTarget);
            return true;
        }

        private void HandleEmptyMiddleClick(Vector2 screenPoint)
        {
            Transform target = FollowTarget;
            if (target == null || drivenCamera == null)
            {
                return;
            }

            if (!TryGetGroundDirectionAtScreenPoint(screenPoint, target.position, out Vector3 aimDirection))
            {
                return;
            }

            if (playerMotor != null && !playerMotor.TryAimToward(aimDirection))
            {
                DevLog.Info("Camera", "AimRejected: Player busy or airborne");
                return;
            }

            AlignBehindDirection(aimDirection);
            DevLog.Action("Camera", "EmptyMiddleClickAim", $"yaw={targetYawDegrees:F1}");
        }

        private float GetFocusDistance(CameraRigSettings cfg)
        {
            if (drivenCamera != null && !drivenCamera.orthographic)
            {
                return CameraOrbitMath.ComputePerspectiveFocusDistance(cfg.perspectiveViewHeight, drivenCamera.fieldOfView);
            }

            return Mathf.Max(1f, cfg.followDistance);
        }

        private void ApplyCameraClipAndProjectionSettings()
        {
            if (drivenCamera == null)
            {
                return;
            }

            CameraRigSettings cfg = Settings;
            drivenCamera.nearClipPlane = Mathf.Max(0.001f, cfg.nearClipPlane);
            drivenCamera.farClipPlane = Mathf.Max(drivenCamera.nearClipPlane + 0.5f, cfg.farClipPlane);

            PixelPerfectGrid grid = GetPixelGrid();
            if (grid != null && grid.DrivesOrthographicSize)
            {
                return;
            }

            if (drivenCamera.orthographic)
            {
                float runtimeZoom = CameraZoomController.Active != null ? CameraZoomController.Active.CurrentRuntimeZoom : 1f;
                drivenCamera.orthographicSize = Mathf.Max(0.1f, cfg.fallbackOrthographicSize * runtimeZoom);
            }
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

        private Vector3 SnapToPixelGrid(Vector3 position, Quaternion rotation)
        {
            PixelPerfectGrid grid = GetPixelGrid();
            return grid != null ? grid.Snap(position, rotation) : position;
        }

        private void UpdateRigHelperTransform()
        {
            if (transform == drivenCameraTransform)
            {
                return;
            }

            transform.SetPositionAndRotation(viewAnchor, Quaternion.Euler(0f, currentYawDegrees, 0f));
        }

        #endregion

        #region Reference & Target Helpers

        private void SubscribeEvents()
        {
            if (targeting != null)
            {
                targeting.EmptyMiddleClickRequested -= HandleEmptyMiddleClick;
                targeting.EmptyMiddleClickRequested += HandleEmptyMiddleClick;
            }
        }

        private void UnsubscribeEvents()
        {
            if (targeting != null)
            {
                targeting.EmptyMiddleClickRequested -= HandleEmptyMiddleClick;
            }
        }

        private void ApplyCursorState()
        {
            bool showCursor = Settings.showCursorInGame;
            Cursor.lockState = showCursor ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = showCursor;
        }

        private CameraRigSettings EnsureRuntimeFallbackSettings()
        {
            if (runtimeFallbackSettings == null)
            {
                runtimeFallbackSettings = ScriptableObject.CreateInstance<CameraRigSettings>();
                runtimeFallbackSettings.name = "RuntimeDefaultCameraSettings";
            }

            return runtimeFallbackSettings;
        }

        private void ResolveReferences()
        {
            if (playerRoot == null)
            {
                PlayerMotor foundMotor = FindAnyObjectByType<PlayerMotor>();
                if (foundMotor != null)
                {
                    playerRoot = foundMotor.transform;
                    playerMotor = foundMotor;
                }
                else if (transform.parent != null)
                {
                    playerRoot = transform.parent;
                }
            }

            if (followTarget == null && playerRoot != null)
            {
                Transform modelChild = playerRoot.Find("PlayerModel");
                followTarget = modelChild != null ? modelChild : playerRoot;
            }

            if (playerMotor == null && playerRoot != null)
            {
                playerMotor = playerRoot.GetComponent<PlayerMotor>();
            }

            if (targeting == null)
            {
                if (playerRoot != null)
                {
                    targeting = playerRoot.GetComponent<CameraTargeting>();
                }

                if (targeting == null)
                {
                    targeting = GetComponent<CameraTargeting>() ?? FindAnyObjectByType<CameraTargeting>();
                }
            }

            if (inputHandler == null)
            {
                inputHandler = GetComponent<CameraInputHandler>() ?? FindAnyObjectByType<CameraInputHandler>();
            }

            if (impulseFeedback == null)
            {
                impulseFeedback = GetComponent<CameraImpulseFeedback>();
            }

            if (occlusionBroadcaster == null)
            {
                occlusionBroadcaster = GetComponent<CameraOcclusionBroadcaster>();
            }

            if (contextDirector == null)
            {
                contextDirector = GetComponent<CameraContextDirector>();
            }

            if (drivenCamera == null)
            {
                drivenCamera = GetComponent<Camera>() ?? Camera.main ?? FindAnyObjectByType<Camera>();
            }

            drivenCameraTransform = drivenCamera != null ? drivenCamera.transform : null;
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
            return IsExternalLockOnTarget(targetable) ? targetable.FocusTransform : FollowTarget;
        }

        private bool IsExternalLockOnTarget(CameraTargetable candidate)
        {
            return candidate != null &&
                   candidate.isActiveAndEnabled &&
                   playerRoot != null &&
                   candidate.transform != playerRoot &&
                   !candidate.transform.IsChildOf(playerRoot);
        }

        #endregion

        #region Editor Gizmos

        private void OnDrawGizmosSelected()
        {
            Transform previewTarget = FollowTarget != null ? FollowTarget : (transform.parent != null ? transform.parent : null);
            if (previewTarget == null)
            {
                return;
            }

            CameraRigSettings cfg = settings;
            float pitch = cfg != null ? cfg.pitchDegrees : CameraOrbitMath.DefaultPitchDegrees;
            float yaw = Application.isPlaying ? currentYawDegrees : (cfg != null ? cfg.initialYawDegrees : 225f);
            float distance = cfg != null ? cfg.followDistance : 16f;
            Vector3 offset = cfg != null ? cfg.focusOffset : Vector3.zero;

            Vector3 playerPoint = previewTarget.position + offset;
            Vector3 anchor = Application.isPlaying ? viewAnchor : playerPoint;

            Vector3 previewCamOffset = CameraOrbitMath.ComputeOrbitOffset(yaw, pitch, distance);
            float horizontalRadius = new Vector2(previewCamOffset.x, previewCamOffset.z).magnitude;
            Vector3 orbitCenter = anchor + (Vector3.up * previewCamOffset.y);

            DrawOrbitCircle(orbitCenter, horizontalRadius, 48);

            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.9f);
            Gizmos.DrawSphere(playerPoint, 0.12f);

            Gizmos.color = Color.cyan;
            Gizmos.DrawSphere(anchor, 0.15f);
            Gizmos.DrawLine(playerPoint, anchor);
            Gizmos.DrawLine(anchor, anchor + previewCamOffset);

            if (cfg != null && cfg.useWorldBounds)
            {
                Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.6f);
                Vector3 center = new Vector3(cfg.worldBoundsCenter.x, playerPoint.y, cfg.worldBoundsCenter.y);
                Vector3 size = new Vector3(cfg.worldBoundsHalfExtents.x * 2f, 0.1f, cfg.worldBoundsHalfExtents.y * 2f);
                Gizmos.DrawWireCube(center, size);
            }

            if (HasActiveLockOn && TryGetTargetFocusPoint(activeLockOnTarget, out Vector3 targetPoint))
            {
                Gizmos.color = Color.red;
                Gizmos.DrawSphere(targetPoint, 0.14f);
                Gizmos.DrawLine(anchor, targetPoint);
            }
        }

        private static void DrawOrbitCircle(Vector3 center, float radius, int segments)
        {
            Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.85f);
            Vector3 previous = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float angle = i / (float)segments * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }

        #endregion
    }
}
