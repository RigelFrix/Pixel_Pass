using System;
using System.Collections.Generic;
using Niko.Character;
using Niko.Combat;
using Stylized.Vfx;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Niko.Locomotion
{
    /// <summary>
    /// Root locomotion coordinator for Niko in Unity, migrating RigelFrix.github.io's
    /// world-loco.js + lock-on.js pipeline onto a single-clock Unity PlayableGraph.
    /// Runs at execution order 100 so pose evaluation, baked-lift stripping, PoseInertia,
    /// and procedural overlays finish strictly before NikoCloakPhysics (order 200).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Niko/Locomotion Controller")]
    public sealed class NikoLocomotionController : MonoBehaviour
    {
        [Header("Assets")]
        [SerializeField] private NikoLocoConfig config;
        [SerializeField] private NikoAnimationLibrary animationLibrary;

        [Header("Rig & Scene References")]
        [SerializeField] private NikoRigController rigController;
        [SerializeField] private Animator characterAnimator;
        [SerializeField] private CameraTargeting targeting;
        [SerializeField] private CameraImpulseFeedback cameraImpulse;
        [SerializeField] private NikoFootDustVfx footDustVfx;
        [SerializeField] private NikoWindTearVfx windTearVfx;
        [SerializeField] private Transform movementCamera;

        [Header("Input & Grounding")]
        [SerializeField] private Key rollKey = Key.R;
        [SerializeField] private Key dropClimbKey = Key.X;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField] private float floorProbeUp = 1.0f;
        [SerializeField] private float floorProbeDown = 12.0f;
        [SerializeField] private float maxStepUpHeight = 0.50f;

        [Header("Attack Mechanic Test (Decoupled Combat Module)")]
        [Tooltip("Key to trigger the Running Flip-Kick attack mechanic test (separate from core locomotion).")]
        [SerializeField] private Key testAttackKey = Key.K;
        [Tooltip("When enabled, spawns an incoming test ball that launches back on contactFrame for Play Mode validation.")]
        [SerializeField] private bool enableTestAttackBall = true;

        private InputSystem_Actions inputActions;
        private CharacterController characterController;
        private NikoMoveCollider moveCollider;
        private NikoHitboxes hitboxes;
        private StylizedSkinnedSmear armSmear;

        private NikoLocoState state;
        private NikoAnimationDriver animDriver;
        private PoseInertiaBridge poseInertia;
        private NikoStrideClock strideClock;
        private MoveDirectionClassifier direction;
        private MoveStopController stopLoco;
        private MoveTurn180Controller turnLoco;
        private MoveLandingController landingLoco;
        private MoveJumpController jumpLoco;
        private MoveRollController rollLoco;
        private NikoAttackController attackLoco;
        private AttackTestBallPreview activeTestBall;
        private ClimbSurfaceProbe climbProbe;
        private LedgeHangController ledgeHangLoco;
        private LedgeVaultController ledgeVaultLoco;
        private ClimbTraversalController climbLoco;
        private NikoGravityPhysics gravityPhysics;
        private NikoHeadAim headAim;
        private NikoLedgeHandIK ledgeHandIK;
        private NikoFootIK footIK;

        private readonly RaycastHit[] floorHits = new RaycastHit[16];
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);

        // Lock-on strafe state (loco/lock-on.js)
        private float lockSpeed;
        private float lockPhase;
        private float lockAngle;
        private float lockMag;
        private float lockBackYaw;
        private float lockWeightF;
        private float lockWeightB;
        private float lockWeightL;
        private float lockWeightR;

        // Idle time & LateUpdate snapshot
        private float idleTime;
        private float lastFrameDt;
        private bool lastFrameHasLock;
        private bool lastFrameMoving;
        private bool lastFrameGaitBlending;
        private float lastIdleClipWeight;
        private float lastSprintClipWeight;
        private float lastFloorY;
        private float fallAirWispTimer;
        private bool initialized;

        public NikoLocoState State => state;
        public NikoLocoConfig Config => config;
        public NikoAnimationLibrary Library => animationLibrary;
        public NikoMoveCollider MoveCollider => moveCollider;
        public NikoHitboxes Hitboxes => hitboxes;
        public StylizedSkinnedSmear ArmSmear => armSmear;
        public bool IsReady => initialized && animDriver != null && animDriver.IsReady;
        public bool IsBusyForAim => state != null && state.IsBusyForAim;
        public bool IsGrounded => state != null && !state.Airborne && !state.Falling && !state.JumpAirborne;

        /// <summary>
        /// Gameplay impact event forwarded from <see cref="NikoAttackController"/> at the exact
        /// contact frame of an attack (worldImpactPos, worldKickDir).
        /// </summary>
        public event Action<Vector3, Vector3> OnAttackImpact;

        public void Configure(
            NikoLocoConfig locoConfig,
            NikoAnimationLibrary library,
            NikoRigController rig,
            Animator animator,
            CameraTargeting cameraTargeting,
            CameraImpulseFeedback impulse)
        {
            config = locoConfig;
            animationLibrary = library;
            rigController = rig;
            characterAnimator = animator;
            targeting = cameraTargeting;
            cameraImpulse = impulse;
        }

        private void Awake()
        {
            inputActions = new InputSystem_Actions();
            characterController = GetComponent<CharacterController>();
            moveCollider = GetComponent<NikoMoveCollider>() ?? gameObject.AddComponent<NikoMoveCollider>();
            hitboxes = GetComponent<NikoHitboxes>() ?? gameObject.AddComponent<NikoHitboxes>();
            armSmear = GetComponent<StylizedSkinnedSmear>() ?? gameObject.AddComponent<StylizedSkinnedSmear>();
            // RigelFrix Niko arm smear tuning (world-smear.js: weight=8.0, noiseScale=34/2.17=15.6, power=2.4, stretch=1.45)
            armSmear.Configure(8.0f, 15.6f, 2.4f, 1.45f, new Color(0.28f, 0.09f, 0.02f, 1f));
            CalibrateCharacterController();
            if (targeting == null) targeting = GetComponent<CameraTargeting>();
            ResolveRuntimeReferences();
            TryInitializePipeline();
            SyncMoveColliderSettings();
        }

        private void CalibrateCharacterController()
        {
            if (characterController == null) return;
            // Flat-bottom NikoMoveCollider owns locomotion collision (matching RigelFrix world-loco.js);
            // disable Unity's rounded-bottom CharacterController so it never snags on cliff lips.
            if (moveCollider != null)
            {
                characterController.enabled = false;
                return;
            }
            characterController.skinWidth = 0.02f;
            characterController.minMoveDistance = 0f;
            float halfH = Mathf.Max(characterController.radius, characterController.height * 0.5f);
            characterController.center = new Vector3(0f, halfH + characterController.skinWidth, 0f);
        }

        private void SyncMoveColliderSettings()
        {
            if (moveCollider == null) return;
            moveCollider.SyncFromConfig(config, Mathf.Min(maxStepUpHeight, 0.45f), groundLayers);
            if (hitboxes != null)
            {
                hitboxes.MoveRadius = moveCollider.BodyRadius;
            }
        }

        private void Start()
        {
            // Re-bind smear skeleton after NikoWardrobe attaches boots/shorts/sleeves in Awake/Start
            armSmear?.BindSkeleton();
        }

        private void OnEnable()
        {
            inputActions?.Player.Enable();
        }

        private void OnDisable()
        {
            inputActions?.Player.Disable();
        }

        private void OnDestroy()
        {
            animDriver?.Dispose();
            animDriver = null;
            initialized = false;
        }

        private void ResolveRuntimeReferences()
        {
            if (rigController == null)
            {
                rigController = GetComponentInChildren<NikoRigController>(true);
            }

            if (characterAnimator == null && rigController != null)
            {
                characterAnimator = rigController.GetComponent<Animator>() ??
                                    rigController.GetComponentInChildren<Animator>(true);
            }

            if (characterAnimator == null)
            {
                Animator[] animators = GetComponentsInChildren<Animator>(true);
                for (int i = 0; i < animators.Length; i++)
                {
                    if (animators[i] != null && animators[i].transform != transform)
                    {
                        characterAnimator = animators[i];
                        break;
                    }
                }
                if (characterAnimator == null) characterAnimator = GetComponent<Animator>();
            }

            if (cameraImpulse == null)
            {
                cameraImpulse = CameraImpulseFeedback.Active != null
                    ? CameraImpulseFeedback.Active
                    : FindAnyObjectByType<CameraImpulseFeedback>();
            }

            if (footDustVfx == null)
            {
                footDustVfx = GetComponent<NikoFootDustVfx>() ?? GetComponentInChildren<NikoFootDustVfx>(true);
                if (footDustVfx == null)
                {
                    footDustVfx = gameObject.AddComponent<NikoFootDustVfx>();
                }
            }

            if (windTearVfx == null)
            {
                windTearVfx = GetComponent<NikoWindTearVfx>() ?? GetComponentInChildren<NikoWindTearVfx>(true);
                if (windTearVfx == null)
                {
                    windTearVfx = gameObject.AddComponent<NikoWindTearVfx>();
                }
            }

            if (movementCamera == null && Camera.main != null)
            {
                movementCamera = Camera.main.transform;
            }
        }

        private bool TryInitializePipeline()
        {
            if (initialized && animDriver != null && animDriver.IsReady) return true;

            ResolveRuntimeReferences();
            if (config == null || animationLibrary == null || characterAnimator == null)
            {
                return false;
            }

            state = new NikoLocoState();
            Vector3 fwd = new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            state.MoveDir = fwd;
            state.YawRad = Mathf.Atan2(fwd.x, fwd.z);

            poseInertia = new PoseInertiaBridge();
            strideClock = new NikoStrideClock(poseInertia, state, animationLibrary);
            direction = new MoveDirectionClassifier(state, config, poseInertia);
            stopLoco = new MoveStopController(state, config, animationLibrary, poseInertia, strideClock);
            turnLoco = new MoveTurn180Controller(state, config, animationLibrary, poseInertia, strideClock, direction);
            landingLoco = new MoveLandingController(state, config, animationLibrary, poseInertia, strideClock);
            jumpLoco = new MoveJumpController(state, config, animationLibrary, poseInertia, strideClock, stopLoco, turnLoco, landingLoco);
            rollLoco = new MoveRollController(state, config, animationLibrary, poseInertia, strideClock, stopLoco, turnLoco, landingLoco);
            attackLoco = new NikoAttackController(state, config, animationLibrary, poseInertia, strideClock);
            attackLoco.OnAttackStarted += HandleAttackStarted;
            attackLoco.OnAttackImpact += HandleAttackImpact;
            float landingInset = animationLibrary.climbTopLandingInset > 0.05f ? animationLibrary.climbTopLandingInset : 0.4527f;
            float wallStandOff = animationLibrary.climbWallStandOff > 0.05f ? animationLibrary.climbWallStandOff : 0.40f;
            climbProbe = new ClimbSurfaceProbe(SampleClimbSurfaceHeight, landingInset, wallStandOff);
            ledgeHangLoco = new LedgeHangController(state, config, animationLibrary, poseInertia, climbProbe, strideClock, landingLoco);
            ledgeVaultLoco = new LedgeVaultController(state, config, animationLibrary, poseInertia, strideClock, climbProbe);
            climbLoco = new ClimbTraversalController(state, config, animationLibrary, poseInertia, strideClock, climbProbe, jumpLoco);
            gravityPhysics = new NikoGravityPhysics(state, config);
            gravityPhysics.RecordSafeGround(transform.position, transform.eulerAngles.y);
            headAim = new NikoHeadAim();
            ledgeHandIK = new NikoLedgeHandIK();
            footIK = new NikoFootIK();

            animDriver?.Dispose();
            animDriver = new NikoAnimationDriver(characterAnimator, animationLibrary);
            initialized = animDriver.IsReady;

            if (initialized)
            {
                DevLog.Info("NikoLocomotion", $"Initialized PlayableGraph on {characterAnimator.name} (scale={animationLibrary.modelToWorldScale:F3})");
            }
            return initialized;
        }

        /// <summary>
        /// Turns Niko toward a ground-plane direction without walking (RigelFrix empty-MMB aimAt).
        /// Rejected immediately (never queued) while busy in jump, roll, turn180, stop, fall, or impact landing.
        /// </summary>
        public bool TryAimToward(Vector3 worldDirection)
        {
            if (!initialized || state == null || state.IsBusyForAim)
            {
                return false;
            }

            Vector3 flat = new Vector3(worldDirection.x, 0f, worldDirection.z);
            if (flat.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            flat.Normalize();
            state.YawRad = Mathf.Atan2(flat.x, flat.z);
            state.MoveDir = flat;
            state.PathOmega = 0f;
            direction.ClearCommit();
            direction.SyncTravel(flat);
            DevLog.Action("NikoLocomotion", "AimToward", $"yawDeg={state.YawRad * Mathf.Rad2Deg:F1}");
            return true;
        }

        /// <summary>
        /// Immediately warps Niko to a ground position and facing yaw (used by Movement Gym station warps),
        /// safely resetting CharacterController and transient airborne/special locomotion states.
        /// </summary>
        public void TeleportTo(Vector3 worldPos, float yawDegrees)
        {
            bool ccWasEnabled = characterController != null && characterController.enabled;
            if (ccWasEnabled) characterController.enabled = false;
            transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDegrees, 0f));
            if (ccWasEnabled) characterController.enabled = true;

            if (state == null) return;
            float yawRad = NikoLocoState.WrapYawRad(yawDegrees * Mathf.Deg2Rad);
            state.YawRad = yawRad;
            state.MoveDir = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));
            state.VelY = 0f;
            state.SpeedMeter = 0f;
            state.Walk = 0f;
            state.Pace = 0f;
            state.Sprint = 0f;
            state.SprintMul = 1f;
            state.WasMoving = false;
            state.WasSprinting = false;
            state.GaitEvolved = false;
            state.GaitLevel = 0f;
            state.GaitTier = NikoGaitTier.Jog;
            state.GaitSprint = false;
            state.GaitMix = 0f;
            state.RunEvolveT = 0f;
            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.Falling = false;
            state.FallWeight = 0f;
            state.Airborne = false;
            state.FallStartY = worldPos.y;
            state.FallPeakY = worldPos.y;
            state.JumpLift = 0f;
            state.HardLanding = false;
            state.HardLandWeight = 0f;
            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.LandCushion = 0f;
            state.LandCushionVel = 0f;
            state.LandingTier = NikoLandingTier.None;
            state.Stopping = false;
            state.StopWeight = 0f;
            state.Turning180 = false;
            state.Turn180Weight = 0f;
            state.Rolling = false;
            state.RollWeight = 0f;
            state.LedgeHanging = false;
            state.LedgeHangStage = NikoLedgeHangStage.None;
            state.LedgeHangIntent = NikoLedgeHangIntent.Idle;
            state.LedgeHangWeight = 0f;
            state.LedgeHangTimer = 0f;
            state.LedgeHangT = 0f;
            state.LedgeHangHoldFwdT = 0f;
            state.LedgeHangIdleTime = 0f;
            state.LedgeHangShimmyBlend = 0f;
            state.LedgeCornerTransitioning = false;
            state.LedgeCornerProgress = 0f;
            state.LedgeCornerIsInner = false;
            state.LedgeLeftExtent = 1f;
            state.LedgeRightExtent = 1f;
            state.LedgeLeftHasCorner = false;
            state.LedgeRightHasCorner = false;
            state.LedgeLeftReleaseWeight = 0f;
            state.LedgeRightReleaseWeight = 0f;
            state.LedgeHangCooldownT = 0f;
            state.LedgePullUpStartTime = 0f;
            state.Vaulting = false;
            state.VaultWeight = 0f;
            state.VaultTimer = 0f;
            state.VaultCooldownT = 0f;
            state.Climbing = false;
            state.ClimbMode = NikoClimbMode.None;
            state.ClimbStage = NikoClimbStage.None;
            state.ClimbWeight = 0f;
            state.ClimbLookWeight = 0f;
            state.ClimbHopT = 0f;
            state.ClimbCooldownT = 0f;
            state.ClimbMoveBlend = 0f;
            attackLoco?.Cancel(rigController, armSmear);
            state.AttackAirUsed = false;
            if (activeTestBall != null)
            {
                Destroy(activeTestBall.gameObject);
                activeTestBall = null;
            }
            state.AirVel = Vector3.zero;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;
            state.PathOmega = 0f;
            headAim?.Reset();
            ledgeHandIK?.Reset();
            footIK?.ResetLocks();
            poseInertia?.Cancel();
            direction?.ClearCommit();
            direction?.SyncTravel(state.MoveDir);
            gravityPhysics?.RecordSafeGround(worldPos, yawDegrees);
            rigController?.CloakPhysics?.ResetSimulation();
            DevLog.Action("NikoLocomotion", "Teleport", $"pos=({worldPos.x:F1},{worldPos.y:F1},{worldPos.z:F1}) yaw={yawDegrees:F0}");
        }

        private void Update()
        {
            if (!IsReady && !TryInitializePipeline())
            {
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 1e-6f) return;
            lastFrameDt = dt;

            if (cameraImpulse == null) cameraImpulse = CameraImpulseFeedback.Active;
            if (movementCamera == null && Camera.main != null) movementCamera = Camera.main.transform;

            // Read live inputs (zero delayed input queues!)
            Vector2 move2D = inputActions.Player.Move.ReadValue<Vector2>();
            Vector3 liveInput = GetCameraRelativeInput(move2D);

            bool shiftHeld = inputActions.Player.Sprint.IsPressed() ||
                             (Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed));
            state.ShiftHeld = shiftHeld;

            bool jumpPressed = inputActions.Player.Jump.WasPressedThisFrame() ||
                               (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame);
            bool jumpHeld = inputActions.Player.Jump.IsPressed() ||
                            (Keyboard.current != null && Keyboard.current.spaceKey.isPressed);
            bool rollPressed = (Keyboard.current != null && rollKey != Key.None && Keyboard.current[rollKey].wasPressedThisFrame) ||
                               (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
            bool dropClimbPressed = Keyboard.current != null && dropClimbKey != Key.None && Keyboard.current[dropClimbKey].wasPressedThisFrame;
            bool attackPressed = Keyboard.current != null && testAttackKey != Key.None && Keyboard.current[testAttackKey].wasPressedThisFrame;

            bool hasLockTarget = TryGetLockTargetFocus(out Vector3 targetFocus);
            lastFrameHasLock = hasLockTarget;

            ledgeHangLoco.TickCooldown(dt);
            ledgeVaultLoco.TickCooldown(dt);
            climbLoco.TickCooldown(dt);

            // Immediate action dispatch — never buffered across states
            // Refresh one-per-airtime aerial attack charge whenever solidly grounded or grabbing a ledge
            if ((!state.Airborne && !state.Falling && !state.JumpAirborne && !state.Attacking) || state.LedgeHanging)
            {
                state.AttackAirUsed = false;
            }

            if (state.LedgeHanging)
            {
                if (jumpPressed)
                {
                    ledgeHangLoco.OnJumpPressed(rigController, transform, footDustVfx, liveInput);
                }
                else if (rollPressed || dropClimbPressed)
                {
                    ledgeHangLoco.DropOff(rigController, transform, SampleFloor, SetRootPositionForClimb);
                }
            }
            else if (state.Vaulting)
            {
                // Low-obstacle vault owns the body until top-out; ignore conflicting action presses.
            }
            else if (state.Climbing)
            {
                if (jumpPressed)
                {
                    climbLoco.OnJumpPressed(rigController, transform, footDustVfx, liveInput, hasLockTarget, SetRootPositionForClimb);
                }
                else if (rollPressed || dropClimbPressed)
                {
                    climbLoco.DropOff(rigController, transform, SampleFloor, SetRootPositionForClimb);
                }
            }
            else if (state.Attacking)
            {
                // Committed attack & fall-recovery stagger lock: ignore jump, roll, attack, and traversal presses.
            }
            else if (jumpPressed)
            {
                jumpLoco.Request(rigController, transform, liveInput, hasLockTarget);
            }
            else if (rollPressed)
            {
                rollLoco.Request(rigController, transform, liveInput, hasLockTarget);
            }
            else if (attackPressed)
            {
                attackLoco?.RequestFlipKick(rigController, transform, liveInput, hasLockTarget);
            }

            float stopNorm = state.Stopping
                ? Mathf.Clamp01(state.StopTimer / Mathf.Max(1e-4f, state.StopDur))
                : 0f;
            bool stopStagger = state.Stopping && !state.StopHoldSprint && stopNorm < config.stopInputUnlock;

            bool inSpecialMove = state.IsInSpecialMove;
            Vector3 rawInput = inSpecialMove ? Vector3.zero : liveInput;
            DirectionEvalResult dirIntent = direction.Evaluate(rawInput, dt);

            // Brief (<100ms) finger-transfer gap during a curved arc cancels an embryonic stop
            if (stopStagger &&
                !state.Turning180 &&
                !inSpecialMove &&
                dirIntent.Kind == NikoDirectionKind.Arc &&
                shiftHeld &&
                state.StopTimer < config.dirStopTransferGrace)
            {
                stopLoco.CancelToMove(rigController);
                stopStagger = false;
            }

            Vector3 turnInput = rawInput;
            Vector3 input = (stopStagger && !state.Turning180) ? Vector3.zero : rawInput;
            bool isSprint = shiftHeld && input.sqrMagnitude > 0.0001f;

            // 180 Stagger Turn detection (grounded only — never trigger while falling)
            if (!state.Turning180 && !state.Falling && !inSpecialMove && turnInput.sqrMagnitude > 0.0001f)
            {
                string blocked = turnLoco.BlockedReason(dirIntent, hasLockTarget);
                if (blocked == null)
                {
                    turnLoco.Start(rigController, transform, dirIntent);
                }
            }

            bool moving;
            bool startedStopFromMove = false;
            bool steppedTraversalThisFrame = state.IsInTraversal;

            if (state.LedgeHanging)
            {
                bool stillHanging = ledgeHangLoco.Step(
                    rigController,
                    transform,
                    cameraImpulse,
                    footDustVfx,
                    dt,
                    liveInput,
                    ProbeFloor,
                    MoveRootDelta,
                    SetRootPositionForClimb,
                    SetRootY,
                    jumpHeld);
                moving = stillHanging || (!state.Falling && !landingLoco.IsActive && liveInput.sqrMagnitude > 0.0001f);
                direction.ClearCommit();
                if (!stillHanging)
                {
                    direction.SyncTravel(state.MoveDir);
                    if (!state.Falling && !landingLoco.IsActive && liveInput.sqrMagnitude > 0.0001f)
                    {
                        StepFreeRoamMove(liveInput, dt, shiftHeld, stopNorm, dirIntent);
                        moving = true;
                    }
                }
            }
            else if (state.Vaulting)
            {
                bool stillVaulting = ledgeVaultLoco.Step(
                    rigController,
                    dt,
                    liveInput,
                    SetRootPositionForClimb);
                moving = stillVaulting || liveInput.sqrMagnitude > 0.0001f;
                direction.ClearCommit();
                if (!stillVaulting)
                {
                    direction.SyncTravel(state.MoveDir);
                    if (liveInput.sqrMagnitude > 0.0001f)
                    {
                        StepFreeRoamMove(liveInput, dt, shiftHeld, stopNorm, dirIntent);
                        moving = true;
                    }
                }
            }
            else if (state.Climbing)
            {
                bool stillClimbing = climbLoco.Step(
                    rigController,
                    transform,
                    dt,
                    liveInput,
                    SampleFloor,
                    SetRootPositionForClimb);
                moving = stillClimbing || liveInput.sqrMagnitude > 0.0001f;
                direction.ClearCommit();
                if (!stillClimbing)
                {
                    direction.SyncTravel(state.MoveDir);
                    if (liveInput.sqrMagnitude > 0.0001f)
                    {
                        StepFreeRoamMove(liveInput, dt, shiftHeld, stopNorm, dirIntent);
                        moving = true;
                    }
                }
            }
            else if (state.Jumping)
            {
                bool stillJumping = jumpLoco.Step(
                    rigController,
                    transform,
                    cameraImpulse,
                    footDustVfx,
                    dt,
                    liveInput,
                    hasLockTarget,
                    ProbeFloor,
                    MoveRootDelta,
                    SetRootY);

                // Void-fall rescue if Niko jumps off the floating island edge into the sky abyss
                if (stillJumping && state.JumpAirborne && !state.JumpLanded)
                {
                    bool hasFloorBelow = ProbeFloor(transform.position, out _);
                    if (gravityPhysics.ShouldRescueFromVoid(transform.position.y, hasFloorBelow))
                    {
                        DevLog.Action("Gravity", "VoidRescue", $"fromY={transform.position.y:F2} jump=True");
                        TeleportTo(gravityPhysics.LastSafeGroundPos, gravityPhysics.LastSafeGroundYawDeg);
                        return;
                    }
                }

                // Airborne jump-to-vault / ledge-hang / (optional) wall-climb attachment
                if (stillJumping && !state.JumpLanded && state.JumpAirborne && !hasLockTarget && liveInput.sqrMagnitude > 0.04f)
                {
                    TryAttachTraversal(liveInput, fromJump: true, fromFall: false, fromGround: false);
                }

                if (state.IsInTraversal)
                {
                    moving = true;
                    direction.ClearCommit();
                }
                else
                {
                    startedStopFromMove = !stillJumping && state.Stopping;
                    moving = stillJumping || (!state.Stopping && !landingLoco.IsActive && liveInput.sqrMagnitude > 0.0001f);
                    direction.ClearCommit();
                    if (!stillJumping) direction.SyncTravel(state.MoveDir);
                }
            }
            else if (landingLoco.IsActive)
            {
                Vector3 slideDelta = landingLoco.StepHorizontalDelta(rigController, dt, liveInput, out bool stillImpact);
                if (slideDelta.sqrMagnitude > 1e-10f) MoveRootHorizontal(slideDelta);
                moving = false;
                direction.ClearCommit();
                if (!stillImpact && input.sqrMagnitude > 0.0001f)
                {
                    StepFreeRoamMove(input, dt, isSprint, stopNorm, dirIntent);
                    moving = true;
                }
            }
            else if (state.Attacking)
            {
                bool stillAttacking = attackLoco.StepAirborne(
                    rigController,
                    transform,
                    cameraImpulse,
                    footDustVfx,
                    dt,
                    liveInput,
                    ProbeFloor,
                    MoveRootDelta,
                    SetRootY,
                    out float atkFloorY);
                lastFloorY = atkFloorY;

                // Void-fall rescue if an aerial flip-kick carries Niko off the island edge into the sky abyss
                if (stillAttacking)
                {
                    bool hasFloorBelow = ProbeFloor(transform.position, out _);
                    if (gravityPhysics.ShouldRescueFromVoid(transform.position.y, hasFloorBelow))
                    {
                        DevLog.Action("Gravity", "VoidRescue", $"fromY={transform.position.y:F2} attack=True");
                        TeleportTo(gravityPhysics.LastSafeGroundPos, gravityPhysics.LastSafeGroundYawDeg);
                        return;
                    }
                }

                moving = stillAttacking || liveInput.sqrMagnitude > 0.0001f;
                direction.ClearCommit();
                if (!stillAttacking) direction.SyncTravel(state.MoveDir);
            }
            else if (state.Rolling)
            {
                Vector3 rollDelta = rollLoco.StepHorizontalDelta(rigController, transform, dt, liveInput, hasLockTarget, out bool stillRolling);
                if (rollDelta.sqrMagnitude > 1e-10f) MoveRootHorizontal(rollDelta);
                startedStopFromMove = !stillRolling && state.Stopping;
                moving = stillRolling || (!state.Stopping && liveInput.sqrMagnitude > 0.0001f);
                direction.ClearCommit();
                if (!stillRolling) direction.SyncTravel(state.MoveDir);
            }
            else if (state.Turning180)
            {
                Vector3 turnDelta = turnLoco.StepHorizontalDelta(transform, dt, isSprint, out _);
                if (turnDelta.sqrMagnitude > 1e-10f) MoveRootHorizontal(turnDelta);
                moving = true;
                direction.ClearCommit();
            }
            else if (state.Falling)
            {
                // True conserved free-fall horizontal momentum & air steering (no mid-air ground friction!)
                Vector3 fallHoriz = gravityPhysics.StepFreeFallHorizontal(liveInput, dt);
                if (fallHoriz.sqrMagnitude > 1e-10f) MoveRootHorizontal(fallHoriz);
                moving = liveInput.sqrMagnitude > 0.0001f || state.SpeedMeter > 0.25f;
                direction.ClearCommit();
            }
            else if (input.sqrMagnitude > 0.0001f)
            {
                Vector3 beforeMove = transform.position;
                StepFreeRoamMove(input, dt, isSprint, stopNorm, dirIntent);
                moving = true;

                // Grounded wall push auto-vault / ledge-hang / (optional) short-wall climb
                if (!hasLockTarget && !state.Falling && !state.Airborne && liveInput.sqrMagnitude > 0.25f)
                {
                    Vector3 flatMoved = transform.position - beforeMove;
                    flatMoved.y = 0f;
                    Vector3 pushDir = liveInput.normalized;
                    float forwardProgress = Vector3.Dot(flatMoved, pushDir);
                    if (forwardProgress < config.jogSpeed * dt * 0.28f)
                    {
                        TryAttachTraversal(pushDir, fromJump: false, fromFall: false, fromGround: true);
                    }
                }
            }
            else
            {
                moving = StepIdle(dt, hasLockTarget);
            }

            bool activeSpecial = state.IsInSpecialMove;
            if (moving && !state.Turning180 && !activeSpecial &&
                ((state.SpeedMeter >= config.turn180SpeedMin && turnLoco.FastLocomotionActive()) ||
                 (state.Turn180RecoveryT > 0f && shiftHeld)))
            {
                direction.ArmCommit(
                    state.MoveDir,
                    Mathf.Max(state.SpeedMeter, state.Turn180RecoveryT > 0f ? config.turn180SpeedMin : 0f),
                    wasFast: true,
                    fromEvolved: state.GaitEvolved || state.SprintHold);
            }
            else if (!state.Turning180 && !activeSpecial)
            {
                direction.TickCommit(dt);
            }

            if (!moving) state.SprintHold = false;
            state.WasMoving = moving;

            if (state.Stopping && !activeSpecial && !startedStopFromMove)
            {
                Vector3 stopDelta = stopLoco.StepHorizontalDelta(rigController, dt, out _);
                if (stopDelta.sqrMagnitude > 1e-10f) MoveRootHorizontal(stopDelta);
            }

            // Grounding & airborne ledge-drop gravity loop (bypassed during traversal, mid-air attack,
            // and on the exact handoff frame where traversal already integrated vertical physics & motion for dt).
            if (!state.IsInTraversal && !steppedTraversalThisFrame && !state.Attacking)
            {
                StepVerticalAndFalling(dt, liveInput, moving, hasLockTarget);
            }

            // Approach ledge head-aim scan while moving, jumping, or falling toward a traversable ledge
            if (!state.IsInTraversal && !steppedTraversalThisFrame)
            {
                bool anyTraversalEnabled = config.enableLedgeHang || config.enableLedgeVault || config.enableClimbing;
                bool canScanApproach = anyTraversalEnabled &&
                                       !hasLockTarget &&
                                       !state.Attacking &&
                                       !state.Turning180 &&
                                       !state.Rolling &&
                                       !state.HardLanding &&
                                       !state.MediumLanding &&
                                       (moving || state.Jumping || state.Falling);
                if (canScanApproach && climbProbe != null)
                {
                    Vector3 scanDir = liveInput.sqrMagnitude > 0.04f ? liveInput : state.MoveDir;
                    if (scanDir.sqrMagnitude > 0.04f &&
                        climbProbe.ScanApproachLedge(transform.position, scanDir, config.climbApproachScanDist, config.climbMantleMinDy, out ClimbLedgeHit approachHit))
                    {
                        state.ClimbLookTarget = new Vector3(
                            approachHit.LipX,
                            Mathf.Min(approachHit.TopY, transform.position.y + 2.35f),
                            approachHit.LipZ);
                        state.ClimbLookWeight = Mathf.Clamp(1f - (approachHit.Dist - 0.6f) / 2.0f, 0.35f, 0.78f);
                    }
                    else
                    {
                        state.ClimbLookWeight = 0f;
                    }
                }
                else
                {
                    state.ClimbLookWeight = 0f;
                }
            }

            lastFrameMoving = moving;

            // Walk weight, still timer, facing, chest twist & sprint bank
            float walkDamp = (moving || state.StopHoldSprint) ? 12f : 10f;
            state.Walk = NikoLocoState.Damp(state.Walk, (moving || state.StopHoldSprint) ? 1f : 0f, walkDamp, dt);
            state.StillT = (moving || activeSpecial || stopStagger) ? 0f : state.StillT + dt;

            StepFacingAndLean(dt, input, moving, activeSpecial, stopStagger, hasLockTarget, targetFocus);

            // Single-clock mixer weight & time scrubbing
            if (hasLockTarget && !activeSpecial && !state.Turning180 && !state.Stopping)
            {
                StepLockOnMixer(dt, input);
            }
            else
            {
                StepFreeRoamMixer(dt, moving, isSprint);
            }
        }

        private void LateUpdate()
        {
            if (!IsReady) return;

            animDriver.EvaluatePose();
            jumpLoco.StripBakedLift(rigController, transform);
            poseInertia.Apply(rigController, lastFrameDt);
            attackLoco?.ApplyPostPoseVfx(rigController, armSmear, lastFrameDt);

            if (lastFrameHasLock && !state.IsInSpecialMove && Mathf.Abs(lockBackYaw) > 0.02f)
            {
                ApplyLockBackCounterYaw(lockBackYaw);
            }

            NikoProceduralPose.ApplySprintArcPose(rigController, transform, state, lastFrameHasLock, config, animationLibrary.modelToWorldScale);
            NikoProceduralPose.ApplyLandCushion(rigController, transform, state, animationLibrary.modelToWorldScale, lastFrameDt);
            headAim?.Apply(rigController, transform, state, lastFrameDt);
            ledgeHandIK?.Apply(rigController, transform, state, config, poseInertia, climbProbe, lastFrameDt);
            footIK?.Apply(
                rigController,
                transform,
                state,
                config,
                poseInertia,
                lastFrameDt,
                lastFrameMoving,
                lastFrameHasLock,
                lastFloorY,
                lastFrameGaitBlending,
                lastIdleClipWeight,
                SampleFootGroundHeight);

            if (footDustVfx != null && rigController != null)
            {
                bool sprintingDust = !lastFrameHasLock &&
                                     lastSprintClipWeight > 0.55f &&
                                     state.SpeedMeter >= config.turn180SpeedMin &&
                                     !state.Turning180 &&
                                     !state.IsInSpecialMove &&
                                     !state.Airborne &&
                                     !state.Falling;
                rigController.TryGetBone("LeftFoot", out Transform leftFoot);
                rigController.TryGetBone("RightFoot", out Transform rightFoot);
                footDustVfx.SampleFootLeave(
                    leftFoot,
                    rightFoot,
                    lastFloorY,
                    state.MoveDir,
                    transform.forward,
                    sprintingDust,
                    lastFrameDt);
            }

            if (windTearVfx != null)
            {
                bool suppressAttackWind = state.Attacking;
                windTearVfx.StepAndRender(
                    rigController,
                    transform,
                    state.MoveDir,
                    state.YawRad,
                    suppressAttackWind ? 0f : state.Sprint,
                    suppressAttackWind ? 0f : state.SpeedMeter,
                    suppressAttackWind ? 0f : state.VelY,
                    !suppressAttackWind && (state.Airborne || state.Falling),
                    lastFrameDt);
            }
        }

        private void StepFreeRoamMove(Vector3 input, float dt, bool isSprint, float stopNorm, in DirectionEvalResult dirIntent)
        {
            float preBoostSpeed = state.SpeedMeter;
            bool recentMoveGap = state.NoInputT < 0.22f &&
                                 (!state.Stopping || state.StopTimer < 0.14f) &&
                                 (preBoostSpeed > 1.2f || state.Walk > 0.35f);
            state.NoInputT = 0f;

            if (!state.WasMoving)
            {
                if (!recentMoveGap) direction.ClearCommit();
                if (!recentMoveGap && state.Walk < 0.25f && !state.Stopping && !state.Turning180 && animDriver.HasClip(NikoClipId.Jog))
                {
                    poseInertia.ReadLiveMatchQuats(rigController, tempMatchQuats);
                    float matchJog = poseInertia.MatchClipPhase(animationLibrary, NikoClipId.Jog, tempMatchQuats);
                    strideClock.SyncStridesFrom(NikoGaitTier.Jog, matchJog);
                    if (!state.Jumping && !state.Rolling)
                    {
                        poseInertia.CaptureLive(rigController);
                        poseInertia.Play("move-in", 0.13f);
                    }
                }
                state.Walk = Mathf.Max(state.Walk, 0.75f);
                state.Pace = Mathf.Max(state.Pace, 1f);
                if (poseInertia.Active && poseInertia.Kind == "stop-out")
                {
                    poseInertia.ClampRemainingDuration(0.06f);
                }
            }

            if (!state.WasMoving && state.SpeedMeter < config.jogSpeed * 0.45f)
            {
                state.SpeedMeter = config.jogSpeed * 0.45f;
            }

            if (state.JumpLandGraceT > 0f)
            {
                state.JumpLandGraceT = Mathf.Max(0f, state.JumpLandGraceT - dt);
            }

            if (state.Turn180RecoveryT > 0f)
            {
                state.Turn180RecoveryT = Mathf.Max(0f, state.Turn180RecoveryT - dt);
                if (!isSprint || state.SpeedMeter >= config.runSpeed * 0.9f) state.Turn180RecoveryT = 0f;
            }

            // Gait evolution: Jog -> Run -> Evolved Sprint after 0.65s continuous Shift near run top
            bool atRunTop = state.SpeedMeter >= config.runSpeed * 0.95f;
            if (isSprint && atRunTop)
            {
                state.RunEvolveT = Mathf.Min(config.sprintEvolveTime, state.RunEvolveT + dt);
                if (state.RunEvolveT >= config.sprintEvolveTime)
                {
                    state.GaitEvolved = true;
                    state.EvolvedGraceT = 0.22f;
                }
                else if (state.GaitEvolved)
                {
                    state.EvolvedGraceT = 0.22f;
                }
            }
            else if (!isSprint)
            {
                state.RunEvolveT = 0f;
                state.Turn180RecoveryT = 0f;
                state.JumpLandGraceT = 0f;
                if (state.GaitEvolved)
                {
                    state.EvolvedGraceT = Mathf.Max(0f, state.EvolvedGraceT - dt);
                    if (state.EvolvedGraceT <= 0f || state.SpeedMeter < config.stopThreshold)
                    {
                        state.GaitEvolved = false;
                        state.EvolvedGraceT = 0f;
                    }
                }
            }
            else if (state.Turn180RecoveryT > 0f || state.SprintHold || state.JumpLandGraceT > 0f)
            {
                if (state.GaitEvolved) state.EvolvedGraceT = 0.22f;
            }
            else
            {
                state.RunEvolveT = Mathf.Max(0f, state.RunEvolveT - dt * 1.5f);
                if (state.SpeedMeter < config.runSpeed * 0.85f)
                {
                    state.GaitEvolved = false;
                    state.EvolvedGraceT = 0f;
                }
            }

            float speedGoal = isSprint ? (state.GaitEvolved ? config.sprintSpeed : config.runSpeed) : config.jogSpeed;
            if (isSprint)
            {
                float accel = state.GaitEvolved ? config.sprintAccel : config.runAccel;
                state.SpeedMeter = NikoLocoState.Damp(state.SpeedMeter, speedGoal, accel, dt);
            }
            else if (state.SpeedMeter > config.jogSpeed)
            {
                state.SpeedMeter = NikoLocoState.Damp(state.SpeedMeter, config.jogSpeed, 4.2f, dt);
            }
            else
            {
                state.SpeedMeter = NikoLocoState.Damp(state.SpeedMeter, config.jogSpeed, 16.0f, dt);
            }

            float sprintProgress = Mathf.Clamp01((state.SpeedMeter - config.jogSpeed) / Mathf.Max(0.001f, config.sprintSpeed - config.jogSpeed));
            state.Sprint = sprintProgress;
            if (state.SprintHold)
            {
                if (isSprint && state.GaitEvolved && sprintProgress < 0.95f) state.Sprint = 1f;
                else if (!(isSprint && state.GaitEvolved)) state.SprintHold = false;
            }

            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / config.jogSpeed);
            state.WasSprinting = state.GaitEvolved && state.SpeedMeter >= config.stopThreshold;

            float curFaceYaw = NikoLocoState.WrapYawRad(transform.eulerAngles.y * Mathf.Deg2Rad);
            float travelYaw = direction.StepSteering(input, dt, recentMoveGap, dirIntent, curFaceYaw);
            MoveRootHorizontal(state.MoveDir * (state.SpeedMeter * dt));
            state.YawRad = travelYaw;
            state.Pace = NikoLocoState.Damp(state.Pace, Mathf.Clamp01(input.magnitude), 10f, dt);

            if (state.Stopping && (state.StopHoldSprint || stopNorm >= config.stopInputUnlock))
            {
                stopLoco.CancelToMove(rigController);
            }

            state.MoveSinceStopCancel += dt;
        }

        private bool StepIdle(float dt, bool hasLockTarget)
        {
            state.NoInputT += dt;
            if (state.WasMoving &&
                state.WasSprinting &&
                !state.Stopping &&
                !state.Jumping &&
                !state.Rolling &&
                !landingLoco.IsActive &&
                !hasLockTarget)
            {
                stopLoco.Start(rigController, transform);
            }

            state.WasSprinting = false;
            if (!state.ShiftHeld)
            {
                state.RunEvolveT = 0f;
                state.GaitEvolved = false;
                state.EvolvedGraceT = 0f;
                state.Turn180RecoveryT = 0f;
            }
            else if (state.Falling)
            {
                if (state.GaitEvolved) state.EvolvedGraceT = 0.22f;
            }
            else if (state.NoInputT < 0.09f)
            {
                state.RunEvolveT = Mathf.Max(0f, state.RunEvolveT - dt * 1.5f);
                if (state.Turn180RecoveryT > 0f) state.Turn180RecoveryT = Mathf.Max(0f, state.Turn180RecoveryT - dt);
            }
            else
            {
                state.RunEvolveT = 0f;
                if (state.NoInputT > config.turn180ReverseGrace) state.Turn180RecoveryT = 0f;
                else if (state.Turn180RecoveryT > 0f) state.Turn180RecoveryT = Mathf.Max(0f, state.Turn180RecoveryT - dt);
            }

            state.PathOmega = 0f;
            state.Pace = NikoLocoState.Damp(state.Pace, 0f, 10f, dt);
            if (!state.Stopping)
            {
                bool inTransferWindow = state.NoInputT < 0.085f;
                state.SpeedMeter = NikoLocoState.Damp(state.SpeedMeter, 0f, inTransferWindow ? 3.2f : 15.0f, dt);
                if (state.SpeedMeter < 0.01f) state.SpeedMeter = 0f;
                if (!state.Turning180 && !state.Jumping && !state.Rolling && !hasLockTarget &&
                    state.SpeedMeter > 0.18f && state.MoveDir.sqrMagnitude > 0.001f)
                {
                    float carryScale = inTransferWindow ? 0.85f : 0.52f;
                    MoveRootHorizontal(state.MoveDir * (state.SpeedMeter * dt * carryScale));
                }

                state.Sprint = Mathf.Clamp01((state.SpeedMeter - config.jogSpeed) / Mathf.Max(0.001f, config.sprintSpeed - config.jogSpeed));
                state.SprintMul = 1f;
            }

            return false;
        }

        private bool TryAttachTraversal(Vector3 approachDir, bool fromJump, bool fromFall, bool fromGround)
        {
            if (state.Attacking || state.HardLanding || state.MediumLanding)
            {
                return false;
            }

            if (ledgeVaultLoco.TryAttach(rigController, transform, footDustVfx, approachDir, fromJump, fromFall, fromGround))
            {
                return true;
            }

            if (ledgeHangLoco.TryAttach(rigController, transform, footDustVfx, approachDir, fromJump, fromFall, fromGround))
            {
                return true;
            }

            if (config.enableClimbing &&
                climbLoco.TryAttach(rigController, transform, footDustVfx, approachDir, fromJump, fromFall, fromGround))
            {
                return true;
            }

            return false;
        }

        private void StepVerticalAndFalling(float dt, Vector3 liveInput, bool moving, bool hasLockTarget)
        {
            bool hasFloor = ProbeFloor(transform.position, out float floor);
            lastFloorY = floor;
            if (state.Jumping || state.IsInTraversal || state.Attacking) return;

            if (state.Falling)
            {
                float prevY = transform.position.y;
                float dy = NikoGravityPhysics.IntegrateVertical(state.VelY, config.fallGravity, config.terminalVel, dt, out float nextVy);
                MoveRootDelta(new Vector3(0f, dy, 0f));
                state.VelY = nextVy;
                state.FallPeakY = Mathf.Max(state.FallPeakY, transform.position.y);
                state.FallTimer += dt;

                // Mid-fall ledge catch / vault / (optional) wall climb while pressing toward a surface
                if (!hasLockTarget && liveInput.sqrMagnitude > 0.04f &&
                    TryAttachTraversal(liveInput, fromJump: false, fromFall: true, fromGround: false))
                {
                    return;
                }

                if (state.VelY < -10.5f && footDustVfx != null)
                {
                    fallAirWispTimer += dt;
                    if (fallAirWispTimer >= 0.16f)
                    {
                        fallAirWispTimer = 0f;
                        footDustVfx.SpawnBurst(transform.position, NikoDustBurstKind.AirWisp, state.MoveDir, 0.7f);
                    }
                }

                hasFloor = ProbeFloor(transform.position, out floor);
                lastFloorY = floor;

                if (gravityPhysics.ShouldRescueFromVoid(transform.position.y, hasFloor))
                {
                    DevLog.Action("Gravity", "VoidRescue", $"fromY={transform.position.y:F2} fall=True");
                    TeleportTo(gravityPhysics.LastSafeGroundPos, gravityPhysics.LastSafeGroundYawDeg);
                    return;
                }

                if (NikoGravityPhysics.HasTouchedFloor(prevY, transform.position.y, state.VelY, hasFloor, floor))
                {
                    float impactVy = Mathf.Abs(state.VelY);
                    float netDrop = Mathf.Max(0f, state.FallStartY - floor);
                    float fallDist = Mathf.Max(0f, state.FallPeakY - floor);
                    SetRootY(floor);
                    fallAirWispTimer = 0f;

                    if (!landingLoco.TryStartImpact(
                            rigController,
                            transform,
                            cameraImpulse,
                            footDustVfx,
                            impactVy,
                            netDrop,
                            fallDist,
                            state.MoveDir,
                            state.FallEntrySpeed > 0f ? state.FallEntrySpeed : state.SpeedMeter,
                            state.FallFromGait,
                            state.FallMirror))
                    {
                        state.LandingTier = NikoLandingTier.Normal;
                        state.VelY = 0f;
                        state.Falling = false;
                        state.Airborne = false;
                        state.FallTimer = 0f;
                        state.AirVel = Vector3.zero;

                        bool hasLive = liveInput.sqrMagnitude > 0.0001f;
                        if (hasLive && state.ShiftHeld && state.FallFromGait >= 2)
                        {
                            state.GaitEvolved = true;
                            state.EvolvedGraceT = 0.25f;
                            state.JumpLandGraceT = 0.25f;
                            state.GaitLevel = 2f;
                            state.GaitTier = NikoGaitTier.Sprint;
                            state.GaitSprint = true;
                            state.GaitMix = 1f;
                            state.RunEvolveT = config.sprintEvolveTime;
                            state.SpeedMeter = Mathf.Max(state.SpeedMeter, state.FallEntrySpeed * 0.9f, config.runSpeed * 0.92f);
                        }
                        else if (hasLive && state.ShiftHeld && state.FallFromGait >= 1)
                        {
                            state.GaitLevel = Mathf.Max(state.GaitLevel, 1f);
                            state.GaitTier = NikoGaitTier.Run;
                            state.GaitMix = 0.5f;
                            state.JumpLandGraceT = 0.2f;
                            state.SpeedMeter = Mathf.Max(state.SpeedMeter, config.jogSpeed * 1.15f);
                        }

                        float cushionAmp = Mathf.Clamp(impactVy / 12.5f, 0.45f, 1.15f);
                        state.LandCushionVel = Mathf.Min(state.LandCushionVel, -0.78f * cushionAmp);
                        cameraImpulse?.AddVerticalImpact(0.042f * cushionAmp);
                        rigController?.CloakPhysics?.AddCloakGust(0.22f * cushionAmp);

                        if (footDustVfx != null)
                        {
                            float landInt = Mathf.Clamp(impactVy / 11f, 0.70f, 1.45f);
                            footDustVfx.SpawnBurst(transform.position, NikoDustBurstKind.Land, state.MoveDir, landInt);
                        }

                        poseInertia.CaptureLive(rigController);
                        poseInertia.Play("jump-out", 0.14f);
                    }
                }
            }
            else if (!hasFloor || transform.position.y > floor + config.ledgeDropThreshold)
            {
                fallAirWispTimer = 0f;
                gravityPhysics.BeginFreeFall(transform.position);

                bool fastDrop = state.GaitLevel >= 0.5f || state.GaitEvolved || state.SpeedMeter >= config.RunGaitEnter;
                string lead = stopLoco.LiveLeadFoot(rigController, transform);
                // Measured fall-run.json f0 is Left-lead; fall-idle.json f0 is Right-lead.
                state.FallMirror = fastDrop ? (lead != "L") : (lead != "R");
                state.FallFastMix = fastDrop ? 1f : 0f;

                NikoClipId fallId = fastDrop
                    ? (state.FallMirror && animDriver.HasClip(NikoClipId.FallRunMirror) ? NikoClipId.FallRunMirror : NikoClipId.FallRun)
                    : (state.FallMirror && animDriver.HasClip(NikoClipId.FallIdleMirror) ? NikoClipId.FallIdleMirror : NikoClipId.FallIdle);
                poseInertia.ReadLiveMatchQuats(rigController, tempMatchQuats);
                float phase = poseInertia.MatchClipPhase(animationLibrary, fallId, tempMatchQuats);
                state.FallTime = phase * animDriver.GetClipDuration(fallId, 0.8f);
            }
            else
            {
                float targetY = !moving ? floor : NikoLocoState.Damp(transform.position.y, floor, 18f, dt);
                SetRootY(targetY);
                state.VelY = 0f;
                state.Airborne = false;

                // Record safe grounded anchor for void-fall rescue whenever solidly planted on terrain
                if (hasFloor && Mathf.Abs(targetY - floor) < 0.08f && !state.Rolling && !state.Turning180)
                {
                    gravityPhysics.RecordSafeGround(new Vector3(transform.position.x, floor, transform.position.z), transform.eulerAngles.y);
                }
            }

            state.JumpLift = hasFloor ? Mathf.Max(0f, transform.position.y - floor) : 0f;
        }

        private void StepFacingAndLean(
            float dt,
            Vector3 input,
            bool moving,
            bool activeSpecial,
            bool stopStagger,
            bool hasLockTarget,
            Vector3 targetFocus)
        {
            float curYaw = NikoLocoState.WrapYawRad(transform.eulerAngles.y * Mathf.Deg2Rad);

            if (hasLockTarget && !activeSpecial && !stopStagger)
            {
                float dx = targetFocus.x - transform.position.x;
                float dz = targetFocus.z - transform.position.z;
                if (dx * dx + dz * dz > 0.0001f)
                {
                    float targetYaw = Mathf.Atan2(dx, dz);
                    float delta = NikoLocoState.WrapYawRad(targetYaw - curYaw);
                    if (Mathf.Abs(delta) > Mathf.PI - 0.001f)
                    {
                        delta = (delta < 0f ? -1f : 1f) * (Mathf.PI - 0.001f);
                    }
                    float turnStep = 720f * Mathf.Deg2Rad * dt;
                    curYaw = Mathf.Abs(delta) <= turnStep
                        ? targetYaw
                        : NikoLocoState.WrapYawRad(curYaw + Mathf.Sign(delta) * turnStep);
                    transform.rotation = Quaternion.Euler(0f, curYaw * Mathf.Rad2Deg, 0f);
                }
                state.YawRad = curYaw;
            }

            float arcRunBlend = Mathf.Clamp01((state.SpeedMeter - (config.jogSpeed + config.runGaitEnterOffset * 0.5f)) / Mathf.Max(0.1f, config.sprintSpeed - config.jogSpeed));

            float twistGoal = 0f;
            if (moving && arcRunBlend > 0.01f && !hasLockTarget && !state.Turning180 && !activeSpecial && input.sqrMagnitude > 0.0001f)
            {
                float intentYaw = Mathf.Atan2(input.x, input.z);
                float faceToTravel = NikoLocoState.WrapYawRad(state.YawRad - curYaw);
                float travelToIntent = NikoLocoState.WrapYawRad(intentYaw - state.YawRad);
                float signedIntent = Mathf.Abs(state.PathOmega) > 0.1f
                    ? Mathf.Sign(state.PathOmega) * Mathf.Abs(travelToIntent)
                    : travelToIntent;
                float sprintAmt = Mathf.Clamp01(state.Sprint);
                twistGoal = Mathf.Clamp((faceToTravel + signedIntent) * Mathf.Lerp(0.4f, 0.85f, sprintAmt) * arcRunBlend, -0.7f, 0.7f);
            }
            state.ChestTwist = NikoLocoState.Damp(state.ChestTwist, twistGoal, moving ? 26f : 18f, dt);

            if (!hasLockTarget)
            {
                bool exitFacingLock = state.Turning180 || state.IsLedgePushingOff || state.Rolling || state.Attacking || landingLoco.IsActive ||
                                      (poseInertia.Active && poseInertia.Kind == "out");
                if (exitFacingLock)
                {
                    float lockedYaw = NikoLocoState.WrapYawRad(state.YawRad);
                    transform.rotation = Quaternion.Euler(0f, lockedYaw * Mathf.Rad2Deg, 0f);
                }
                else
                {
                    float turn = NikoLocoState.WrapYawRad(state.YawRad - curYaw);
                    float faceRate = moving ? (21.5f - state.Sprint * 4.0f) : 10f;
                    if (state.IsInTraversal)
                    {
                        faceRate = 16.0f;
                    }
                    else if (state.Jumping)
                    {
                        bool midAir = state.JumpAirborne && !state.JumpLanded;
                        if (midAir)
                        {
                            faceRate = state.JumpVariant == NikoJumpVariant.Idle
                                ? 8.5f
                                : (state.JumpVariant == NikoJumpVariant.Walk ? 7.2f : 6.0f);
                        }
                        else
                        {
                            faceRate = state.JumpVariant == NikoJumpVariant.Idle
                                ? 14.0f
                                : (state.JumpVariant == NikoJumpVariant.Walk ? 12.5f : 11.0f);
                        }
                    }
                    else if (state.Falling)
                    {
                        bool fastFall = state.FallFromGait >= 1 || state.FallEntrySpeed >= config.RunGaitEnter;
                        faceRate = fastFall ? 6.0f : 7.2f;
                    }
                    else if (moving && state.Sprint > 0.2f)
                    {
                        float hard = Mathf.Clamp01(Mathf.Abs(state.PathOmega) / 5.0f);
                        float straight = Mathf.Lerp(19.0f, 15.0f, state.Sprint);
                        float plant = Mathf.Lerp(13.0f, 9.5f, state.Sprint);
                        faceRate = Mathf.Lerp(straight, plant, hard);
                    }

                    float nextYaw = NikoLocoState.WrapYawRad(curYaw + turn * Mathf.Min(1f, dt * faceRate));
                    transform.rotation = Quaternion.Euler(0f, nextYaw * Mathf.Rad2Deg, 0f);
                }
            }

            float omega = state.PathOmega;
            float maxBank = Mathf.Lerp(config.bankMaxRad * 0.55f, config.bankMaxRad, arcRunBlend);
            float targetBank = (moving && arcRunBlend > 0.01f && !hasLockTarget && !state.Turning180 && !activeSpecial)
                ? Mathf.Clamp(-omega * (config.bankGainBase + config.bankGainSprint * arcRunBlend) * arcRunBlend, -maxBank, maxBank)
                : 0f;
            float targetLead = (moving && arcRunBlend > 0.01f && !hasLockTarget && !state.Turning180 && !activeSpecial)
                ? Mathf.Clamp(omega * (0.10f + 0.08f * state.Sprint) * arcRunBlend, -0.32f, 0.32f)
                : 0f;
            float bankDamp = !moving
                ? 16f
                : (Mathf.Abs(targetBank) > 0.02f ? config.bankAttackDamp : config.bankReleaseDamp);
            state.Bank = NikoLocoState.Damp(state.Bank, targetBank, bankDamp, dt);
            state.TurnLead = NikoLocoState.Damp(state.TurnLead, targetLead, moving ? 12f : 16f, dt);
        }

        private void StepFreeRoamMixer(float dt, bool moving, bool isSprint)
        {
            ResetLockOnMixerState();

            if (state.Stopping) state.StopWeight = 1f;
            else if (state.StopWeight > 0f) state.StopWeight = NikoLocoState.Damp(state.StopWeight, 0f, 24f, dt);
            if (!state.Stopping && state.StopWeight < 0.005f) state.StopWeight = 0f;

            bool inTurnBody = state.Turning180;
            bool turnBridge = poseInertia.Active && (poseInertia.Kind == "in" || poseInertia.Kind == "out");
            state.Turn180Weight = inTurnBody ? 1f : 0f;
            if (!inTurnBody && !(poseInertia.Active && poseInertia.Kind == "out")) state.Turn180Timer = 0f;

            if (state.Jumping) state.JumpWeight = 1f;
            else if (state.JumpWeight > 0f) state.JumpWeight = NikoLocoState.Damp(state.JumpWeight, 0f, 24f, dt);
            if (!state.Jumping && state.JumpWeight < 0.005f) state.JumpWeight = 0f;

            bool fallLoopWant = state.Falling || (state.Jumping && state.JumpFalling);
            if (fallLoopWant) state.FallWeight = NikoLocoState.Damp(state.FallWeight, 1f, 14f, dt);
            else if (state.FallWeight > 0f) state.FallWeight = NikoLocoState.Damp(state.FallWeight, 0f, 24f, dt);
            if (!fallLoopWant && state.FallWeight < 0.005f) state.FallWeight = 0f;

            if (state.Rolling) state.RollWeight = 1f;
            else if (state.RollWeight > 0f) state.RollWeight = NikoLocoState.Damp(state.RollWeight, 0f, 24f, dt);
            if (!state.Rolling && state.RollWeight < 0.005f) state.RollWeight = 0f;

            if (state.Attacking) state.AttackWeight = 1f;
            else if (state.AttackWeight > 0f) state.AttackWeight = NikoLocoState.Damp(state.AttackWeight, 0f, 24f, dt);
            if (!state.Attacking && state.AttackWeight < 0.005f) state.AttackWeight = 0f;

            if (state.HardLanding) state.HardLandWeight = 1f;
            else if (state.HardLandWeight > 0f) state.HardLandWeight = NikoLocoState.Damp(state.HardLandWeight, 0f, 24f, dt);
            if (!state.HardLanding && state.HardLandWeight < 0.005f) state.HardLandWeight = 0f;

            if (state.MediumLanding) state.MediumLandWeight = 1f;
            else if (state.MediumLandWeight > 0f) state.MediumLandWeight = NikoLocoState.Damp(state.MediumLandWeight, 0f, 24f, dt);
            if (!state.MediumLanding && state.MediumLandWeight < 0.005f) state.MediumLandWeight = 0f;

            if (state.LedgeHanging) state.LedgeHangWeight = 1f;
            else if (state.LedgeHangWeight > 0f) state.LedgeHangWeight = NikoLocoState.Damp(state.LedgeHangWeight, 0f, 24f, dt);
            if (!state.LedgeHanging && state.LedgeHangWeight < 0.005f) state.LedgeHangWeight = 0f;

            if (state.Vaulting) state.VaultWeight = 1f;
            else if (state.VaultWeight > 0f) state.VaultWeight = NikoLocoState.Damp(state.VaultWeight, 0f, 24f, dt);
            if (!state.Vaulting && state.VaultWeight < 0.005f) state.VaultWeight = 0f;

            if (state.Climbing) state.ClimbWeight = 1f;
            else if (state.ClimbWeight > 0f) state.ClimbWeight = NikoLocoState.Damp(state.ClimbWeight, 0f, 24f, dt);
            if (!state.Climbing && state.ClimbWeight < 0.005f) state.ClimbWeight = 0f;

            bool inSpecialMove = state.IsInSpecialMove;
            bool holdSprintInStop = state.Stopping && state.StopHoldSprint;
            bool sprintKeyed = isSprint || state.SprintHold || (holdSprintInStop && state.ShiftHeld);

            float wantLevel = 0f;
            if ((moving || holdSprintInStop) && (!state.Stopping || holdSprintInStop) && !inTurnBody && !inSpecialMove)
            {
                if (sprintKeyed)
                {
                    if (state.GaitEvolved) wantLevel = 2f;
                    else if (state.SpeedMeter >= config.RunGaitEnter || state.Turn180RecoveryT > 0f) wantLevel = 1f;
                }
                else if (state.GaitLevel >= 1.5f && state.SpeedMeter > config.Turn180GaitExitSpeed)
                {
                    wantLevel = 2f;
                }
                else if (state.GaitLevel >= 0.85f && state.SpeedMeter > config.jogSpeed * 1.02f)
                {
                    wantLevel = 1f;
                }
            }
            if (!moving && !state.Stopping && !inSpecialMove)
            {
                wantLevel = state.Walk > 0.06f ? state.GaitLevel : 0f;
            }
            if (!inSpecialMove && !sprintKeyed && !isSprint && state.EvolvedGraceT <= 0f)
            {
                state.GaitEvolved = false;
                state.RunEvolveT = 0f;
            }

            state.GaitSprint = inSpecialMove ? state.GaitSprint : (wantLevel >= 2f || state.GaitEvolved);
            float gaitTarget = (turnBridge || inSpecialMove) ? state.GaitLevel : wantLevel;
            float levelRate = 1f / Mathf.Max(0.05f, config.turn180GaitBlend);
            if (gaitTarget > state.GaitLevel) state.GaitLevel = Mathf.Min(gaitTarget, state.GaitLevel + dt * levelRate);
            else if (gaitTarget < state.GaitLevel) state.GaitLevel = Mathf.Max(gaitTarget, state.GaitLevel - dt * levelRate);

            state.GaitMix = Mathf.Clamp01(state.GaitLevel * 0.5f);
            state.GaitTier = state.GaitLevel >= 1.5f
                ? NikoGaitTier.Sprint
                : (state.GaitLevel >= 0.5f ? NikoGaitTier.Run : NikoGaitTier.Jog);

            float gaitJogW = 0f;
            float gaitRunW = 0f;
            float gaitSprintW = 0f;
            if (state.GaitLevel <= 1f)
            {
                float s = Smooth01(state.GaitLevel);
                gaitJogW = 1f - s;
                gaitRunW = s;
            }
            else
            {
                float s = Smooth01(state.GaitLevel - 1f);
                gaitRunW = 1f - s;
                gaitSprintW = s;
            }
            lastFrameGaitBlending = (gaitJogW > 0.05f && gaitRunW > 0.05f) || (gaitRunW > 0.05f && gaitSprintW > 0.05f);

            float effStopW = (moving || holdSprintInStop || inSpecialMove) ? 0f : state.StopWeight;
            float effTurn180W = state.Turn180Weight;
            float effFallW = (animDriver.HasClip(NikoClipId.FallIdle) || animDriver.HasClip(NikoClipId.FallRun)) ? state.FallWeight : 0f;
            float effJumpW = state.JumpWeight * (1f - effFallW);
            float effRollW = state.RollWeight;
            float effAttackW = state.AttackWeight;
            float effHardLandW = state.HardLandWeight;
            float effMedLandW = state.MediumLandWeight;
            float effLedgeHangW = state.LedgeHangWeight;
            float effVaultW = state.VaultWeight;
            float effClimbW = state.ClimbWeight;
            float effTraversalW = Mathf.Max(effLedgeHangW, Mathf.Max(effVaultW, effClimbW));

            float motionSuppress = Mathf.Max(
                effStopW,
                Mathf.Max(
                    effTurn180W,
                    Mathf.Max(
                        effJumpW + effFallW,
                        Mathf.Max(effRollW, Mathf.Max(effAttackW, Mathf.Max(effHardLandW, Mathf.Max(effMedLandW, effTraversalW)))))));
            float gaitWeight = state.Walk * (1f - motionSuppress);
            bool liveGait = (!state.Stopping || holdSprintInStop) && !inSpecialMove;

            float sprintDur = animDriver.GetClipDuration(NikoClipId.Sprint, 0.4833f);
            float runDur = animDriver.GetClipDuration(NikoClipId.Run, 0.9667f);
            float jogDur = animDriver.GetClipDuration(NikoClipId.Jog, 0.7f);
            float sprintPaceMul = Mathf.Max(0.85f, state.SpeedMeter / Mathf.Max(0.001f, config.sprintSpeed));
            float runPaceMul = Mathf.Max(0.85f, state.SpeedMeter / Mathf.Max(0.001f, config.runSpeed));
            float sprintFreq = (config.sprintAnimScale / sprintDur) * sprintPaceMul;
            float runFreq = (config.runAnimScale / runDur) * runPaceMul;
            float jogFreq = config.jogAnimScale / jogDur;
            float masterFreq = gaitJogW * jogFreq + gaitRunW * runFreq + gaitSprintW * sprintFreq;

            strideClock.Advance(dt, moving, state.SpeedMeter, config.jogSpeed, state.Pace, masterFreq, inTurnBody);

            animDriver.ZeroAllWeights();

            // Idle
            float idleDur = animDriver.GetClipDuration(NikoClipId.Idle, 3.6f);
            idleTime = (idleTime + dt) % idleDur;
            float idleW = Mathf.Max(0f, 1f - Mathf.Max(state.Walk, motionSuppress));
            lastIdleClipWeight = idleW;
            animDriver.SetClip(NikoClipId.Idle, idleW, idleTime, loop: true);

            // Jog / Run / Sprint
            float sprintW = liveGait ? gaitWeight * gaitSprintW : 0f;
            lastSprintClipWeight = sprintW;
            animDriver.SetClip(NikoClipId.Jog, liveGait ? gaitWeight * gaitJogW : 0f, state.JogAnimPhase * jogDur, loop: true);
            animDriver.SetClip(NikoClipId.Run, liveGait ? gaitWeight * gaitRunW : 0f, state.RunAnimPhase * runDur, loop: true);
            animDriver.SetClip(NikoClipId.Sprint, sprintW, state.SprintAnimPhase * sprintDur, loop: true);

            // Sprint Stop
            if (effStopW > 0.001f)
            {
                NikoClipId stopId = state.StopMirror && animDriver.HasClip(NikoClipId.StopMirror)
                    ? NikoClipId.StopMirror
                    : NikoClipId.Stop;
                float stopClipDur = animDriver.GetClipDuration(stopId, 0.65f);
                float stopNorm = Mathf.Clamp01(state.StopTimer / Mathf.Max(1e-4f, state.StopDur));
                animDriver.SetClip(stopId, effStopW, stopNorm * stopClipDur, loop: false);
            }

            // 180 Stagger Turn
            if (effTurn180W > 0.001f)
            {
                float tDur = animDriver.GetClipDuration(NikoClipId.Turn180, 0.6667f);
                float tNorm = Mathf.Clamp01(state.Turn180Timer / Mathf.Max(1e-4f, state.Turn180Dur));
                animDriver.SetClip(NikoClipId.Turn180, effTurn180W, tNorm * tDur, loop: false);
            }

            // Jump (active variant + mirror)
            if (effJumpW > 0.001f)
            {
                NikoClipId jId = jumpLoco.ActiveClipId();
                float jClipDur = animDriver.GetClipDuration(jId, 1.2667f);
                float jNorm = state.JumpDur > 1e-4f ? Mathf.Clamp01(state.JumpTimer / state.JumpDur) : 1f;
                animDriver.SetClip(jId, effJumpW, jumpLoco.ClipTime(jNorm, jClipDur), loop: false);
            }

            // Fall loop (FallIdle / FallRun + mirror)
            if (effFallW > 0.005f)
            {
                float wantFastFall = (
                    state.Jumping
                        ? (state.JumpFromGait >= 1 || state.JumpVariant == NikoJumpVariant.Run || state.JumpVariant == NikoJumpVariant.Big || state.SpeedMeter >= config.RunGaitEnter)
                        : (state.FallFromGait >= 1 || state.GaitLevel >= 0.5f || state.GaitEvolved || state.SpeedMeter >= config.RunGaitEnter)
                ) ? 1f : 0f;
                state.FallFastMix = state.FallWeight < 0.05f
                    ? wantFastFall
                    : NikoLocoState.Damp(state.FallFastMix, wantFastFall, 8f, dt);

                float fastMix = animDriver.HasClip(NikoClipId.FallRun) ? Mathf.Clamp01(state.FallFastMix) : 0f;
                float fallDur = animDriver.GetClipDuration(NikoClipId.FallIdle, 0.8f);
                state.FallTime = (state.FallTime + dt) % fallDur;

                NikoClipId fIdle = state.FallMirror && animDriver.HasClip(NikoClipId.FallIdleMirror) ? NikoClipId.FallIdleMirror : NikoClipId.FallIdle;
                NikoClipId fRun = state.FallMirror && animDriver.HasClip(NikoClipId.FallRunMirror) ? NikoClipId.FallRunMirror : NikoClipId.FallRun;
                animDriver.SetClip(fIdle, effFallW * (1f - fastMix), state.FallTime, loop: true);
                animDriver.SetClip(fRun, effFallW * fastMix, state.FallTime, loop: true);
            }
            else
            {
                state.FallTime = 0f;
            }

            // Forward Roll
            if (effRollW > 0.001f)
            {
                float rClipDur = animDriver.GetClipDuration(NikoClipId.Roll, 1.1667f);
                float rNorm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
                animDriver.SetClip(NikoClipId.Roll, effRollW, rNorm * rClipDur, loop: false);
            }

            // Medium Land
            if (effMedLandW > 0.001f)
            {
                NikoClipId mlId = state.MediumLandMirror && animDriver.HasClip(NikoClipId.MediumLandMirror)
                    ? NikoClipId.MediumLandMirror
                    : NikoClipId.MediumLand;
                float mlDur = animDriver.GetClipDuration(mlId, 0.7f);
                float mlNorm = state.MediumLandDur > 1e-4f ? Mathf.Clamp01(state.MediumLandTimer / state.MediumLandDur) : 1f;
                animDriver.SetClip(mlId, effMedLandW, mlNorm * mlDur, loop: false);
            }

            // Hard Land
            if (effHardLandW > 0.001f)
            {
                float hlDur = animDriver.GetClipDuration(NikoClipId.HardLand, 1.2333f);
                float hlNorm = state.HardLandDur > 1e-4f ? Mathf.Clamp01(state.HardLandTimer / state.HardLandDur) : 1f;
                animDriver.SetClip(NikoClipId.HardLand, effHardLandW, hlNorm * hlDur, loop: false);
            }

            // Decoupled Combat / Attack clip owner
            if (effAttackW > 0.001f)
            {
                attackLoco?.ApplyAnimation(animDriver, effAttackW);
            }

            // Independent traversal clip owners: Ledge Hanging, Low Vault, and Recoverable Vertical Climbing
            if (effLedgeHangW > 0.001f)
            {
                ledgeHangLoco.ApplyAnimation(animDriver, effLedgeHangW);
            }

            if (effVaultW > 0.001f)
            {
                ledgeVaultLoco.ApplyAnimation(animDriver, effVaultW);
            }

            if (effClimbW > 0.001f)
            {
                climbLoco.ApplyAnimation(animDriver, effClimbW);
            }
        }

        private void HandleAttackStarted(Vector3 startPos, Vector3 dir, float timeToImpact, Vector3 predictedImpactPos)
        {
            if (!enableTestAttackBall) return;
            if (activeTestBall != null)
            {
                Destroy(activeTestBall.gameObject);
                activeTestBall = null;
            }
            activeTestBall = AttackTestBallPreview.SpawnIncoming(startPos, dir, timeToImpact, predictedImpactPos);
        }

        private void HandleAttackImpact(Vector3 worldImpactPos, Vector3 kickDir)
        {
            if (activeTestBall != null)
            {
                activeTestBall.LaunchReturn(worldImpactPos, kickDir);
                activeTestBall = null;
            }
            OnAttackImpact?.Invoke(worldImpactPos, kickDir);
        }

        private void StepLockOnMixer(float dt, Vector3 worldInput)
        {
            lastSprintClipWeight = 0f;
            Vector3 localDir = transform.InverseTransformDirection(worldInput);
            float localX = localDir.x;
            float localZ = localDir.z;
            bool lockMoving = localX * localX + localZ * localZ > 0.001f;

            float aim = lockMoving ? Mathf.Atan2(localX, localZ) : lockAngle;
            float turn = NikoLocoState.WrapYawRad(aim - lockAngle);
            lockMag = NikoLocoState.Damp(lockMag, lockMoving ? 1f : 0f, lockMoving ? 10f : 6f, dt);

            if (lockMoving && Mathf.Abs(turn) > 1.8f) lockAngle = aim;
            else if (lockMoving) lockAngle += turn * (1f - Mathf.Exp(-14f * dt));

            float dirX = Mathf.Sin(lockAngle) * lockMag;
            float dirY = Mathf.Cos(lockAngle) * lockMag;

            bool starting = lockMoving && lockMag < 0.05f;
            if (starting)
            {
                NikoClipId leadClip = PickLockLeadClip(Mathf.Sin(aim), Mathf.Cos(aim));
                poseInertia.ReadLiveMatchQuats(rigController, tempMatchQuats);
                lockPhase = poseInertia.MatchClipPhase(animationLibrary, leadClip, tempMatchQuats);
            }

            lockSpeed = NikoLocoState.Damp(lockSpeed, lockMoving ? 0.5f : 0f, 5f, dt);
            if (!starting && lockSpeed > 0.04f)
            {
                lockPhase = (lockPhase + dt * 1.45f * state.SprintMul) % 1f;
            }
            state.LockStrafePhase = lockPhase;

            // 4-sector linear weights (F=0, R=+PI/2, B=+-PI, L=-PI/2)
            float wF = 0f, wR = 0f, wB = 0f, wL = 0f;
            float backGoal = 0f;
            if (Mathf.Sqrt(dirX * dirX + dirY * dirY) >= 0.02f)
            {
                float ang = Mathf.Atan2(dirX, dirY); // [-PI, PI]
                if (ang >= 0f && ang < Mathf.PI * 0.5f)
                {
                    float t = ang / (Mathf.PI * 0.5f);
                    wF = 1f - t;
                    wR = t;
                }
                else if (ang >= Mathf.PI * 0.5f)
                {
                    float t = (ang - Mathf.PI * 0.5f) / (Mathf.PI * 0.5f);
                    wR = 1f - t;
                    wB = t;
                }
                else if (ang >= -Mathf.PI * 0.5f)
                {
                    float t = -ang / (Mathf.PI * 0.5f);
                    wF = 1f - t;
                    wL = t;
                }
                else
                {
                    float t = (-ang - Mathf.PI * 0.5f) / (Mathf.PI * 0.5f);
                    wL = 1f - t;
                    wB = t;
                }

                // Back-pedal cone bias + hip counter-yaw (loco/lock-on.js)
                float fromBack = NikoLocoState.WrapYawRad(ang - Mathf.PI);
                float absBack = Mathf.Abs(fromBack);
                float outer = Mathf.PI / 3f;
                if (absBack < outer)
                {
                    const float edge = 0.12f;
                    float u = absBack <= outer - edge ? 1f : (outer - absBack) / edge;
                    float smooth = u * u * (3f - 2f * u);
                    wF *= 1f - smooth;
                    wR *= 1f - smooth;
                    wL *= 1f - smooth;
                    wB = wB * (1f - smooth) + smooth;
                    backGoal = fromBack * smooth;
                }
            }

            lockWeightF = NikoLocoState.Damp(lockWeightF, wF * lockMag, 8f, dt);
            lockWeightR = NikoLocoState.Damp(lockWeightR, wR * lockMag, 8f, dt);
            lockWeightB = NikoLocoState.Damp(lockWeightB, wB * lockMag, 8f, dt);
            lockWeightL = NikoLocoState.Damp(lockWeightL, wL * lockMag, 8f, dt);
            lockBackYaw = NikoLocoState.Damp(lockBackYaw, backGoal, 8f, dt);

            float posed = lockWeightF + lockWeightR + lockWeightB + lockWeightL;
            float idleDur = animDriver.GetClipDuration(NikoClipId.Idle, 3.6f);
            idleTime = (idleTime + dt) % idleDur;

            animDriver.ZeroAllWeights();
            animDriver.SetClip(NikoClipId.Idle, Mathf.Max(0f, 1f - posed), idleTime, loop: true);
            animDriver.SetClip(NikoClipId.LockRunF, lockWeightF, lockPhase * animDriver.GetClipDuration(NikoClipId.LockRunF, 0.7f), loop: true);
            animDriver.SetClip(NikoClipId.LockRunR, lockWeightR, lockPhase * animDriver.GetClipDuration(NikoClipId.LockRunR, 0.6667f), loop: true);
            animDriver.SetClip(NikoClipId.LockRunB, lockWeightB, lockPhase * animDriver.GetClipDuration(NikoClipId.LockRunB, 0.6333f), loop: true);
            animDriver.SetClip(NikoClipId.LockRunL, lockWeightL, lockPhase * animDriver.GetClipDuration(NikoClipId.LockRunL, 0.6667f), loop: true);
        }

        private void ResetLockOnMixerState()
        {
            lockSpeed = 0f;
            lockMag = 0f;
            lockBackYaw = 0f;
            lockWeightF = 0f;
            lockWeightR = 0f;
            lockWeightB = 0f;
            lockWeightL = 0f;
        }

        private static NikoClipId PickLockLeadClip(float aimX, float aimY)
        {
            if (Mathf.Abs(aimY) >= Mathf.Abs(aimX))
            {
                return aimY >= 0f ? NikoClipId.LockRunF : NikoClipId.LockRunB;
            }
            return aimX >= 0f ? NikoClipId.LockRunR : NikoClipId.LockRunL;
        }

        private void ApplyLockBackCounterYaw(float radians)
        {
            if (rigController == null) return;
            RotateBoneWorldUp("Hips", radians);
            RotateBoneWorldUp("Spine2", -radians);
        }

        private void RotateBoneWorldUp(string boneName, float radians)
        {
            if (!rigController.TryGetBone(boneName, out Transform bone) || bone == null || bone.parent == null) return;
            bone.rotation = Quaternion.AngleAxis(radians * Mathf.Rad2Deg, Vector3.up) * bone.rotation;
        }

        private Vector3 GetCameraRelativeInput(Vector2 input)
        {
            if (input.sqrMagnitude < 1e-4f) return Vector3.zero;

            GameCameraController cameraRig = GameCameraController.Active;
            if (cameraRig != null)
            {
                Vector3 dir = cameraRig.ScreenUp * input.y + cameraRig.ScreenRight * input.x;
                dir.y = 0f;
                return dir.sqrMagnitude > 1f ? dir.normalized : dir;
            }

            if (movementCamera != null)
            {
                Vector3 fwd = Vector3.ProjectOnPlane(movementCamera.forward, Vector3.up).normalized;
                Vector3 right = Vector3.ProjectOnPlane(movementCamera.right, Vector3.up).normalized;
                if (fwd.sqrMagnitude > 0.001f && right.sqrMagnitude > 0.001f)
                {
                    Vector3 dir = fwd * input.y + right * input.x;
                    dir.y = 0f;
                    return dir.sqrMagnitude > 1f ? dir.normalized : dir;
                }
            }

            Vector3 fallback = transform.forward * input.y + transform.right * input.x;
            fallback.y = 0f;
            return fallback.sqrMagnitude > 1f ? fallback.normalized : fallback;
        }

        private bool TryGetLockTargetFocus(out Vector3 focus)
        {
            focus = Vector3.zero;
            if (targeting == null || !targeting.HasTarget) return false;

            Transform targetTransform = targeting.CurrentTarget;
            if (targetTransform == null) return false;

            CameraTargetable targetable = targetTransform.GetComponent<CameraTargetable>() ??
                                          targetTransform.GetComponentInParent<CameraTargetable>();
            focus = targetable != null ? targetable.FocusPoint : targetTransform.position;
            return true;
        }

        private bool ProbeFloor(Vector3 pos, out float floorY)
        {
            if (gravityPhysics != null)
            {
                return gravityPhysics.SampleFloor(transform, pos, groundLayers, floorProbeUp, floorProbeDown, maxStepUpHeight, out floorY);
            }
            floorY = pos.y - 10f;
            return false;
        }

        private float SampleFloor(Vector3 pos)
        {
            ProbeFloor(pos, out float floorY);
            return floorY;
        }

        private float SampleFootGroundHeight(float x, float z, float refY)
        {
            Vector3 origin = new Vector3(x, refY + 1.2f, z);
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, floorHits, 3.0f, groundLayers, QueryTriggerInteraction.Ignore);
            float bestY = float.NegativeInfinity;
            float maxY = refY + 0.65f;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = floorHits[i];
                if (hit.collider == null) continue;
                Transform ht = hit.collider.transform;
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (hit.normal.y < 0.55f) continue;
                if (hit.point.y > maxY) continue;
                if (hit.point.y > bestY) bestY = hit.point.y;
            }
            return bestY > float.NegativeInfinity ? bestY : refY;
        }

        private float SampleClimbSurfaceHeight(float x, float z, float refY)
        {
            float castTop = Mathf.Max(refY + 10.5f, 14.0f);
            Vector3 origin = new Vector3(x, castTop, z);
            const float maxDist = 26.0f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, floorHits, maxDist, groundLayers, QueryTriggerInteraction.Ignore);

            float bestY = float.NegativeInfinity;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = floorHits[i];
                if (hit.collider == null) continue;
                Transform ht = hit.collider.transform;
                if (ht == transform || ht.IsChildOf(transform)) continue;
                if (hit.normal.y < 0.55f) continue;
                if (hit.collider.GetComponent<Renderer>() == null &&
                    ht.name.StartsWith("Bound", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (hit.point.y > bestY)
                {
                    bestY = hit.point.y;
                }
            }

            return bestY > float.NegativeInfinity ? bestY : refY - 10f;
        }

        private void SetRootPositionForClimb(Vector3 worldPos)
        {
            bool ccWasEnabled = characterController != null && characterController.enabled;
            if (ccWasEnabled) characterController.enabled = false;
            transform.position = worldPos;
            if (ccWasEnabled) characterController.enabled = true;
        }

        private void MoveRootHorizontal(Vector3 delta)
        {
            Vector3 flat = new Vector3(delta.x, 0f, delta.z);
            if (flat.sqrMagnitude < 1e-10f) return;
            MoveRootDelta(flat);
        }

        private CollisionFlags MoveRootDelta(Vector3 delta)
        {
            if (moveCollider != null && moveCollider.enabled)
            {
                bool useTightStepUp = state != null && (state.Jumping || state.Falling || state.Airborne || state.AttackInRecovery);
                float velY = state != null ? (state.AttackInRecovery ? 0f : state.VelY) : 0f;
                return moveCollider.Move(delta, useTightStepUp, velY);
            }

            if (characterController != null && characterController.enabled)
            {
                return characterController.Move(delta);
            }

            transform.position += delta;
            return CollisionFlags.None;
        }

        private void SetRootY(float targetY)
        {
            float dy = targetY - transform.position.y;
            if (Mathf.Abs(dy) < 1e-4f) return;

            if (moveCollider != null && moveCollider.enabled)
            {
                Vector3 p = transform.position;
                p.y = targetY;
                float stepUp = (state != null && (state.Airborne || state.Falling || state.AttackInRecovery))
                    ? moveCollider.AirStepUp
                    : moveCollider.GroundStepUp;
                moveCollider.ResolveHorizontal(ref p, stepUp);
                transform.position = p;
                return;
            }

            if (characterController != null && characterController.enabled)
            {
                characterController.Move(new Vector3(0f, dy, 0f));
            }
            else
            {
                Vector3 p = transform.position;
                p.y = targetY;
                transform.position = p;
            }
        }

        private static float Smooth01(float x)
        {
            float t = Mathf.Clamp01(x);
            return t * t * (3f - 2f * t);
        }
    }
}
