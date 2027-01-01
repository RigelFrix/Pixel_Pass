using System;
using System.Collections.Generic;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Vfx;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Root locomotion coordinator for Niko in Unity, migrating RigelFrix.github.io's
    /// world-loco.js + lock-on.js pipeline onto a single-clock Unity PlayableGraph.
    /// Runs at execution order 100 so pose evaluation, baked-lift stripping, PoseInertia,
    /// and procedural overlays finish strictly before CharacterCloakPhysics (order 200).
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(100)]
    [AddComponentMenu("Ethereal Star/Locomotion/Locomotion Controller")]
    public sealed class CharacterLocomotionController : MonoBehaviour, ICharacterGroundStateProvider, IStanceTransitionParticipant
    {
        [Header("Assets")]
        [SerializeField] private CharacterLocomotionConfig config;
        [SerializeField] private CharacterAnimationLibrary animationLibrary;

        [Header("Rig & Scene References")]
        [SerializeField] private CharacterRigController rigController;
        [SerializeField] private Animator characterAnimator;
        [SerializeField] private CameraTargeting targeting;
        [SerializeField] private CameraImpulseFeedback cameraImpulse;
        [SerializeField] private FootDustVfx footDustVfx;
        [FormerlySerializedAs("windTearVfx")]
        [SerializeField] private SprintWindTearVfx sprintWindTearVfx;
        [SerializeField] private PerfectDodgeVfxDirector perfectDodgeVfx;
        [FormerlySerializedAs("skidFootTrailVfx")]
        [SerializeField] private FootSkidMarkVfx footSkidMarkVfx;
        [FormerlySerializedAs("punchImpactVfx")]
        [SerializeField] private MeleeImpactVfxDriver meleeImpactVfx;
        [SerializeField] private CharacterMangaMotionDeformController mangaMotionDeform;
        [SerializeField] private Transform movementCamera;

        [Header("Input & Grounding")]
        [Tooltip("Optional: also trigger Dodge/Block on Right Mouse Button (RMB). Disabled while Dodge uses Shift.")]
        [SerializeField] private bool useRightMouseForDodge = false;
        [Tooltip("Keyboard binding for Defensive Block, Perfect Dodge, Directional Step, and Handstand Dive (LeftShift also accepts RightShift & Gamepad Sprint; tap to dodge, hold to run/sprint).")]
        [SerializeField] private Key dodgeKey = Key.LeftShift;
        [Tooltip("Maximum Shift press duration (seconds) treated as a tap to Dodge/Step/Block outside an incoming threat window; holding Shift longer commits to normal Run -> Evolved Sprint without dodging.")]
        [SerializeField] private float shiftDodgeTapMaxSec = 0.20f;
        [Tooltip("Maximum interval (seconds) between two SHIFT presses during an active Dodge Drive dodge to immediately cancel the remaining dodge & Dodge Drive into Evolved Sprint.")]
        [SerializeField] private float dodgeDriveDoubleTapWindowSec = 0.28f;
        [SerializeField] private Key rollKey = Key.R;
        [SerializeField] private Key dropClimbKey = Key.X;
        [SerializeField] private LayerMask groundLayers = ~0;
        [SerializeField] private float floorProbeUp = 1.0f;
        [SerializeField] private float floorProbeDown = 12.0f;
        [SerializeField] private float maxStepUpHeight = 0.50f;

        [Header("Attack Mechanic Test (Decoupled Combat Module)")]
        [Tooltip("Keyboard binding for the 3-Hit Kick Combo (LowKick -> HighKick -> ComboTornadoKick). Always active even while LMB runs DekuSmashPunch dev test.")]
        [SerializeField] private Key kickComboKey = Key.K;
        [Tooltip("Key to trigger the Running Flip-Kick / Grounded Tornado Kick attack mechanic test (moved temporarily to U).")]
        [SerializeField] private Key testAttackKey = Key.U;
        [Tooltip("Key to trigger the plain Deku Smash Leap Punch without the anime impact-frame effect (for side-by-side comparison with LMB).")]
        [SerializeField] private Key testPunchKey = Key.J;
        [Tooltip("Temporary dev test mode: routes grounded Left Mouse Button (LMB) to DekuSmashPunch armed with the Anime Punch Impact VFX instead of the 3-hit kick combo. Disable to restore the original LMB 3-hit kick combo.")]
        [SerializeField] private bool testLmbAnimeImpactPunch = true;
        [Tooltip("Key to trigger the 360 Backflip stunt animation test (backflip-360.json). Moved from Key.B to Key.Y to avoid colliding with Dummy DoubleSpinSlash.")]
        [SerializeField] private Key testBackflipKey = Key.Y;
        [Tooltip("When true and no external MovementGymPlayerDebugController is active, locomotion polls the inline dev test hotkeys (U/J/Y) directly.")]
        [SerializeField] private bool enableInlineDevTestKeys = false;

        private InputSystem_Actions inputActions;
        private CharacterController characterController;
        private CharacterMoveCollider moveCollider;
        private CharacterHitboxes hitboxes;
        private StylizedSkinnedSmear armSmear;
        private CharacterEquipmentController equipmentController;
        private CharacterCombatStanceController stanceController;
        private PlayerInputRouter inputRouter;
        private CharacterCombatCoordinator combatCoordinator;
        private CharacterWeaponCombatController weaponCombat;
        private CharacterParryController parryController;
        private bool externalDebugInputDriverActive;
        private bool pendingDebugKickCombo;
        private bool pendingDebugTornadoKick;
        private bool pendingDebugPlainPunch;
        private bool pendingDebugBackflip;

        private CharacterLocomotionState state;
        private CharacterAnimationDriver animDriver;
        private PoseInertiaBridge poseInertia;
        private CharacterStrideClock strideClock;
        private MoveDirectionClassifier direction;
        private MoveStopController stopLoco;
        private MoveTurn180Controller turnLoco;
        private MoveLandingController landingLoco;
        private MoveJumpController jumpLoco;
        private MoveRollController rollLoco;
        private MoveDodgeController dodgeLoco;
        private CharacterAttackController attackLoco;
        private ProjectileCounterController counterLoco;
        private ClimbSurfaceProbe climbProbe;
        private LedgeHangController ledgeHangLoco;
        private LedgeVaultController ledgeVaultLoco;
        private ClimbTraversalController climbLoco;
        private CharacterGravityPhysics gravityPhysics;
        private CharacterHeadAim headAim;
        private CharacterLedgeHandIK ledgeHandIK;
        private CharacterFootIK footIK;

        private readonly RaycastHit[] floorHits = new RaycastHit[16];
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);

        // Lock-on 8-dir Jog + Run strafe state
        private float lockSpeed;
        private float lockPhase;
        private float lockMag;
        private float lockRunBlend;
        private float lockBackYaw;
        private bool lockWasMoving;
        private bool lockHasLastDir;
        private Vector2 lockLastLocalDir;
        private readonly float[] lockSectorWeights = new float[8]; // 0=F,1=FR,2=R,3=BR,4=B,5=BL,6=L,7=FL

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
        private bool hasIncomingDodgeWindow;
        private bool shiftTapPending;
        private float shiftTapElapsed;
        private Vector3 shiftTapDir;
        private bool dodgeDriveTapArmed;
        private float dodgeDriveTapElapsed;
        private float dodgeDriveSprintHoldElapsed;

        public CharacterLocomotionState State => state;
        public CharacterLocomotionConfig Config => config;
        public CharacterAnimationLibrary Library => animationLibrary;
        public CharacterMoveCollider MoveCollider => moveCollider;
        public CharacterHitboxes Hitboxes => hitboxes;
        public StylizedSkinnedSmear ArmSmear => armSmear;
        public PerfectDodgeVfxDirector PerfectDodgeVfx => perfectDodgeVfx;
        public FootSkidMarkVfx SkidFootTrailVfx => footSkidMarkVfx;
        public MeleeImpactVfxDriver PunchImpactVfx => meleeImpactVfx;
        public bool IsInTraversal => state != null && state.IsInTraversal;
        public float HeightAboveGround => (state != null && (state.Jumping || state.Falling || state.Airborne)) ? Mathf.Max(0f, state.JumpLift) : 0f;
        public CharacterMangaMotionDeformController MangaMotionDeform => mangaMotionDeform;
        public ProjectileCounterController CounterController => counterLoco;
        public bool TestLmbAnimeImpactPunch
        {
            get => testLmbAnimeImpactPunch;
            set => testLmbAnimeImpactPunch = value;
        }
        public bool IsReady => initialized && animDriver != null && animDriver.IsReady;
        public bool IsBusyForAim => state != null && state.IsBusyForAim;
        public bool IsGrounded => state != null && !state.Airborne && !state.Falling && !state.JumpAirborne;
        public bool HasIncomingDodgeWindow => hasIncomingDodgeWindow;
        public CombatStanceCapabilities ActiveCapabilities => stanceController != null
            ? stanceController.ActiveCapabilities
            : (state != null ? state.ActiveCapabilities : CombatStanceCapabilities.CreateUnarmedDefault());
        public CharacterCombatStance CurrentCombatStance => stanceController != null
            ? stanceController.CurrentStance
            : CharacterCombatStance.Unarmed;
        public Key KickComboKey => kickComboKey;
        public Key TestBackflipKey => testBackflipKey;
        public bool EnableInlineDevTestKeys { get => enableInlineDevTestKeys; set => enableInlineDevTestKeys = value; }
        public void SetExternalDebugInputDriverActive(bool active) => externalDebugInputDriverActive = active;
        public void TriggerKickComboInput() => pendingDebugKickCombo = true;
        public void TriggerTornadoKickTestInput() => pendingDebugTornadoKick = true;
        public void TriggerPlainSmashPunchTestInput() => pendingDebugPlainPunch = true;
        public void TriggerBackflipStuntTestInput() => pendingDebugBackflip = true;
        public string RollKeyLabel => rollKey != Key.None ? rollKey.ToString().ToUpperInvariant() : "R";
        public string CounterLandRollKeyLabel => "Shift / Space";
        public bool CanBranchDiveToTwistFlip => rollLoco != null && rollLoco.CanBranchDiveToTwistFlip();
        public float RollNorm01 => state != null && state.Rolling && state.RollDur > 1e-4f
            ? Mathf.Clamp01(state.RollTimer / state.RollDur)
            : 0f;

        /// <summary>
        /// Gameplay impact event forwarded from <see cref="CharacterAttackController"/> at the exact
        /// contact frame of an attack (worldImpactPos, worldKickDir).
        /// </summary>
        public event Action<Vector3, Vector3> OnAttackImpact;
        public event Action<ConfirmedCombatHit> OnAttackConfirmedHit;
        public event Action<CharacterClipId> OnAttackMissed;

        /// <summary>
        /// Fired once per confirmed Perfect Dodge (never ordinary dodges) for decoupled VFX and feedback subscribers.
        /// </summary>
        public event Action<PerfectDodgeEvent> OnPerfectDodgeConfirmed;

        public void Configure(
            CharacterLocomotionConfig locoConfig,
            CharacterAnimationLibrary library,
            CharacterRigController rig,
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
            moveCollider = GetComponent<CharacterMoveCollider>() ?? gameObject.AddComponent<CharacterMoveCollider>();
            hitboxes = GetComponent<CharacterHitboxes>() ?? gameObject.AddComponent<CharacterHitboxes>();
            armSmear = GetComponent<StylizedSkinnedSmear>() ?? gameObject.AddComponent<StylizedSkinnedSmear>();
            // RigelFrix Niko arm smear tuning (world-smear.js: weight=8.0, noiseScale=34/2.17=15.6, power=2.4, stretch=1.45)
            armSmear.Configure(8.0f, 15.6f, 2.4f, 1.45f, new Color(0.28f, 0.09f, 0.02f, 1f));
            CalibrateCharacterController();
            if (targeting == null) targeting = GetComponent<CameraTargeting>();
            ResolveRuntimeReferences();
            TryInitializePipeline();
            SyncMoveColliderSettings();
            if (Application.isPlaying)
            {
                PerfectDodgeFollowUpHud followUpHud = GetComponent<PerfectDodgeFollowUpHud>() ?? gameObject.AddComponent<PerfectDodgeFollowUpHud>();
                followUpHud.Bind(this);
            }
        }

        private void CalibrateCharacterController()
        {
            if (characterController == null) return;
            // Flat-bottom CharacterMoveCollider owns locomotion collision (matching RigelFrix world-loco.js);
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
            // Re-bind smear skeleton after CharacterWardrobe attaches boots/shorts/sleeves in Awake/Start
            armSmear?.BindSkeleton();
        }

        private void OnEnable()
        {
            inputActions?.Player.Enable();
            stanceController?.RegisterTransitionParticipant(this);
        }

        private void OnDisable()
        {
            inputActions?.Player.Disable();
            stanceController?.UnregisterTransitionParticipant(this);
        }

        private void OnDestroy()
        {
            stanceController?.UnregisterTransitionParticipant(this);
            if (rollLoco != null) rollLoco.PerfectDodgeConfirmed -= HandlePerfectDodgeConfirmed;
            if (dodgeLoco != null) dodgeLoco.PerfectDodgeConfirmed -= HandlePerfectDodgeConfirmed;
            if (counterLoco != null) counterLoco.PerfectCounterConfirmed -= HandlePerfectDodgeConfirmed;
            if (attackLoco != null)
            {
                attackLoco.OnAttackImpact -= HandleAttackImpact;
                attackLoco.OnAttackConfirmedHit -= HandleAttackConfirmedHit;
                attackLoco.OnAttackMissed -= HandleAttackMissed;
            }
            if (parryController != null)
            {
                parryController.OnParryResolved -= HandleParryResolved;
            }
            animDriver?.Dispose();
            animDriver = null;
            initialized = false;
        }

        public Transform GetOrCreateCombatVfxRigTransform()
        {
            Transform rig = transform.Find("CombatVfxRig");
            if (rig != null) return rig;
            GameObject rigGo = new("CombatVfxRig");
            rig = rigGo.transform;
            rig.SetParent(transform, false);
            rig.localPosition = Vector3.zero;
            rig.localRotation = Quaternion.identity;
            rig.localScale = Vector3.one;
            return rig;
        }

        private void ResolveRuntimeReferences()
        {
            if (rigController == null)
            {
                rigController = GetComponentInChildren<CharacterRigController>(true);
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
                footDustVfx = GetComponent<FootDustVfx>() ?? GetComponentInChildren<FootDustVfx>(true);
                if (footDustVfx == null)
                {
                    footDustVfx = GetOrCreateCombatVfxRigTransform().gameObject.AddComponent<FootDustVfx>();
                }
            }

            if (sprintWindTearVfx == null)
            {
                sprintWindTearVfx = GetComponent<SprintWindTearVfx>() ?? GetComponentInChildren<SprintWindTearVfx>(true);
                if (sprintWindTearVfx == null)
                {
                    sprintWindTearVfx = GetOrCreateCombatVfxRigTransform().gameObject.AddComponent<SprintWindTearVfx>();
                }
            }

            if (perfectDodgeVfx == null)
            {
                perfectDodgeVfx = GetComponent<PerfectDodgeVfxDirector>() ?? GetComponentInChildren<PerfectDodgeVfxDirector>(true);
                if (perfectDodgeVfx == null)
                {
                    perfectDodgeVfx = GetOrCreateCombatVfxRigTransform().gameObject.AddComponent<PerfectDodgeVfxDirector>();
                }
            }

            if (footSkidMarkVfx == null)
            {
                footSkidMarkVfx = GetComponent<FootSkidMarkVfx>() ?? GetComponentInChildren<FootSkidMarkVfx>(true);
                if (footSkidMarkVfx == null)
                {
                    footSkidMarkVfx = GetOrCreateCombatVfxRigTransform().gameObject.AddComponent<FootSkidMarkVfx>();
                }
            }

            if (meleeImpactVfx == null)
            {
                meleeImpactVfx = GetComponent<MeleeImpactVfxDriver>() ?? GetComponentInChildren<MeleeImpactVfxDriver>(true);
            }

            if (mangaMotionDeform == null)
            {
                mangaMotionDeform = GetComponent<CharacterMangaMotionDeformController>();
                if (mangaMotionDeform == null)
                {
                    mangaMotionDeform = GetComponentInChildren<CharacterMangaMotionDeformController>(true);
                }
                if (mangaMotionDeform == null)
                {
                    mangaMotionDeform = GetOrCreateCombatVfxRigTransform().gameObject.AddComponent<CharacterMangaMotionDeformController>();
                }
            }

            if (movementCamera == null && Camera.main != null)
            {
                movementCamera = Camera.main.transform;
            }

            if (equipmentController == null)
            {
                equipmentController = GetComponent<CharacterEquipmentController>();
            }

            if (stanceController == null)
            {
                stanceController = GetComponent<CharacterCombatStanceController>();
            }
            if (stanceController != null && isActiveAndEnabled)
            {
                stanceController.RegisterTransitionParticipant(this);
            }

            if (inputRouter == null)
            {
                inputRouter = GetComponent<PlayerInputRouter>();
            }

            if (combatCoordinator == null)
            {
                combatCoordinator = GetComponent<CharacterCombatCoordinator>();
            }

            if (weaponCombat == null)
            {
                weaponCombat = GetComponent<CharacterWeaponCombatController>() ?? GetComponentInChildren<CharacterWeaponCombatController>(true);
            }

            if (parryController == null)
            {
                parryController = GetComponent<CharacterParryController>() ?? GetComponentInChildren<CharacterParryController>(true);
                if (parryController != null)
                {
                    parryController.OnParryResolved -= HandleParryResolved;
                    parryController.OnParryResolved += HandleParryResolved;
                }
            }
        }

        private void CancelLocomotionForCombatAction()
        {
            if (state == null) return;
            state.PerfectDodgeFollowUpT = 0f;
            if (state.Rolling) rollLoco?.CancelForAction(rigController);
            if (state.Dodging) dodgeLoco?.CancelForAction(rigController);
        }

        /// <summary>
        /// True when locomotion is not inside a locked (pre-cancel) dodge or roll window,
        /// allowing Sekiro-style precision parry to cancel late step-dodge recovery with zero queued input.
        /// </summary>
        public bool CanCancelLocomotionForParry()
        {
            if (state == null) return true;
            if (state.Dodging && dodgeLoco != null && !dodgeLoco.CanCancelForParry()) return false;
            if (state.Rolling && rollLoco != null && !rollLoco.CanCancelRecovery()) return false;
            return true;
        }

        /// <summary>
        /// Called by <see cref="CharacterParryController"/> when a parry cleanly raises during cancelable
        /// dodge/roll recovery so the remaining recovery frames hand off immediately into parry stance.
        /// </summary>
        public void NotifyParryRaised()
        {
            if (state == null) return;
            if (state.Dodging && (dodgeLoco == null || dodgeLoco.CanCancelForParry()))
            {
                dodgeLoco?.CancelForAction(rigController);
            }
            if (state.Rolling && (rollLoco == null || rollLoco.CanCancelRecovery()))
            {
                rollLoco?.CancelForAction(rigController);
            }
        }

        /// <summary>
        /// Deterministic EditMode test seam allowing unit tests to validate stance transition safety
        /// and state cleanup rules without booting a full PlayableGraph or Animator.
        /// </summary>
        public void ConfigureTestStateForUnitTest(
            CharacterLocomotionState testState,
            CharacterLocomotionConfig testConfig = null,
            CharacterCombatStanceController testStance = null)
        {
            state = testState;
            if (testConfig != null) config = testConfig;
            if (testStance != null)
            {
                stanceController?.UnregisterTransitionParticipant(this);
                stanceController = testStance;
            }
            if (state != null)
            {
                state.ActiveCapabilities = ActiveCapabilities;
            }
            stanceController?.RegisterTransitionParticipant(this);
        }

        public StanceTransitionValidation ValidateStanceTransition(
            CharacterCombatStance currentStance,
            CharacterCombatStance targetStance)
        {
            if (state == null)
            {
                return StanceTransitionValidation.Allow();
            }

            if (state.LedgeHanging) return StanceTransitionValidation.Reject("busy-ledge-hang");
            if (state.Vaulting) return StanceTransitionValidation.Reject("busy-vault");
            if (state.Climbing) return StanceTransitionValidation.Reject("busy-climb");
            if (state.CounterAttacking || state.CounterLandingPending) return StanceTransitionValidation.Reject("busy-counterattack");
            if (state.Attacking) return StanceTransitionValidation.Reject("busy-unarmed-attack");
            if (state.StuntPlaying) return StanceTransitionValidation.Reject("busy-stunt");
            if (state.Airborne || state.Jumping || state.Falling) return StanceTransitionValidation.Reject("airborne");

            if (landingLoco != null)
            {
                if (landingLoco.IsActive && !landingLoco.CanCancel())
                {
                    return StanceTransitionValidation.Reject("busy-landing");
                }
            }
            else if (state.HardLanding || state.MediumLanding)
            {
                return StanceTransitionValidation.Reject("busy-landing");
            }

            if (state.Rolling && (rollLoco == null || !rollLoco.CanCancelRecovery()))
            {
                return StanceTransitionValidation.Reject("busy-roll");
            }

            if (state.Dodging && (dodgeLoco == null || !dodgeLoco.CanCancelRecovery()))
            {
                return StanceTransitionValidation.Reject("busy-dodge");
            }

            if (state.Turning180 && (turnLoco == null || !turnLoco.CanCancel()))
            {
                return StanceTransitionValidation.Reject("busy-turn180");
            }

            return StanceTransitionValidation.Allow();
        }

        public void OnStanceTransitionApplied(
            CharacterCombatStance previousStance,
            CharacterCombatStance newStance,
            in CombatStanceCapabilities newCapabilities)
        {
            if (state == null) return;
            state.ActiveCapabilities = newCapabilities;

            if (!newCapabilities.canEvolvedSprint)
            {
                SuppressEvolvedForLockOn();
                if (config != null)
                {
                    float maxAllowedSpeed = newCapabilities.canRun
                        ? config.runSpeed * newCapabilities.runSpeedMultiplier
                        : config.jogSpeed * newCapabilities.walkSpeedMultiplier;
                    state.SpeedMeter = Mathf.Min(state.SpeedMeter, maxAllowedSpeed);
                }
            }

            if (!newCapabilities.canDodgeDrive)
            {
                ClearDodgeDriveState();
            }

            if (previousStance == newStance)
            {
                return;
            }

            shiftTapPending = false;
            shiftTapElapsed = 0f;
            shiftTapDir = Vector3.zero;
            dodgeDriveSprintHoldElapsed = 0f;
            state.ClimbLookWeight = 0f;
            direction?.ClearCommit();
            meleeImpactVfx?.DisarmPendingImpact();

            if (state.Stopping)
            {
                stopLoco?.CancelToMove(rigController);
                state.Stopping = false;
                state.StopWeight = 0f;
            }

            if (state.Turning180 && (turnLoco == null || turnLoco.CanCancel()))
            {
                turnLoco?.CancelToAction(transform);
                state.Turning180 = false;
                state.Turn180Weight = 0f;
            }

            if (state.Dodging && (dodgeLoco == null || dodgeLoco.CanCancelRecovery()))
            {
                dodgeLoco?.CancelForAction(rigController);
                state.Dodging = false;
                state.DodgeWeight = 0f;
            }

            if (state.Rolling && (rollLoco == null || rollLoco.CanCancelRecovery()))
            {
                rollLoco?.CancelForAction(rigController);
                state.Rolling = false;
                state.RollWeight = 0f;
            }

            if (landingLoco != null && landingLoco.IsActive && landingLoco.CanCancel())
            {
                landingLoco.CancelToMove(rigController, Vector3.zero);
            }

            // Defense-in-depth cleanup if equipment is forced programmatically outside TrySwitchStance
            if (!newCapabilities.canLedgeHang && state.LedgeHanging)
            {
                if (ledgeHangLoco != null)
                {
                    ledgeHangLoco.DropOff(rigController, transform, SampleFloor, SetRootPositionForClimb);
                }
                else
                {
                    state.LedgeHanging = false;
                    state.LedgeHangWeight = 0f;
                }
            }

            if (!newCapabilities.canClimb && state.Climbing)
            {
                if (climbLoco != null)
                {
                    climbLoco.DropOff(rigController, transform, SampleFloor, SetRootPositionForClimb);
                }
                else
                {
                    state.Climbing = false;
                    state.ClimbWeight = 0f;
                }
            }

            if (!newCapabilities.canUseUnarmedCombo && state.Attacking)
            {
                attackLoco?.Cancel(rigController, armSmear);
                state.Attacking = false;
                state.AttackWeight = 0f;
            }

            if (!newCapabilities.canUseAerialCounterattack && state.CounterAttacking)
            {
                counterLoco?.Cancel(rigController, armSmear);
                state.CounterAttacking = false;
                state.CounterWeight = 0f;
            }
        }

        private void ClearDodgeDriveState()
        {
            if (state != null)
            {
                state.PerfectDodgeFollowUpT = 0f;
                state.PerfectDodgeFollowUpSpentFlashT = 0f;
                state.PerfectDodgeFollowUpLabel = string.Empty;
                state.DodgeDriveSprintActive = false;
            }
            dodgeDriveTapArmed = false;
            dodgeDriveTapElapsed = 0f;
            dodgeDriveSprintHoldElapsed = 0f;
        }

        private void HandleParryResolved(ParryResolutionResult result, IncomingAttackParryQuery query)
        {
            if (result.Outcome != ParryOutcome.PerfectDeflect && result.Outcome != ParryOutcome.LateImperfectGuard) return;
            if (query.AttackerRoot == null) return;
            Vector3 toAttacker = query.AttackerRoot.position - transform.position;
            toAttacker.y = 0f;
            if (toAttacker.sqrMagnitude > 1e-4f)
            {
                TryAimToward(toAttacker.normalized);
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

            state = new CharacterLocomotionState
            {
                ActiveCapabilities = ActiveCapabilities
            };
            stanceController?.RegisterTransitionParticipant(this);
            Vector3 fwd = new Vector3(transform.forward.x, 0f, transform.forward.z);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            state.MoveDir = fwd;
            state.YawRad = Mathf.Atan2(fwd.x, fwd.z);

            poseInertia = new PoseInertiaBridge();
            strideClock = new CharacterStrideClock(poseInertia, state, animationLibrary);
            direction = new MoveDirectionClassifier(state, config, poseInertia);
            stopLoco = new MoveStopController(state, config, animationLibrary, poseInertia, strideClock);
            turnLoco = new MoveTurn180Controller(state, config, animationLibrary, poseInertia, strideClock, direction);
            landingLoco = new MoveLandingController(state, config, animationLibrary, poseInertia, strideClock);
            jumpLoco = new MoveJumpController(state, config, animationLibrary, poseInertia, strideClock, stopLoco, turnLoco, landingLoco);
            rollLoco = new MoveRollController(state, config, animationLibrary, poseInertia, strideClock, stopLoco, turnLoco, landingLoco);
            rollLoco.PerfectDodgeConfirmed += HandlePerfectDodgeConfirmed;
            dodgeLoco = new MoveDodgeController(state, config, animationLibrary, poseInertia, stopLoco, turnLoco, landingLoco, strideClock);
            dodgeLoco.PerfectDodgeConfirmed += HandlePerfectDodgeConfirmed;
            attackLoco = new CharacterAttackController(state, config, animationLibrary, poseInertia, strideClock);
            attackLoco.OnAttackImpact += HandleAttackImpact;
            attackLoco.OnAttackConfirmedHit += HandleAttackConfirmedHit;
            attackLoco.OnAttackMissed += HandleAttackMissed;
            counterLoco = new ProjectileCounterController(state, config, animationLibrary, poseInertia, stopLoco, turnLoco, landingLoco);
            counterLoco.PerfectCounterConfirmed += HandlePerfectDodgeConfirmed;
            float landingInset = animationLibrary.climbTopLandingInset > 0.05f ? animationLibrary.climbTopLandingInset : 0.4527f;
            float wallStandOff = animationLibrary.climbWallStandOff > 0.05f ? animationLibrary.climbWallStandOff : 0.40f;
            climbProbe = new ClimbSurfaceProbe(SampleClimbSurfaceHeight, landingInset, wallStandOff);
            ledgeHangLoco = new LedgeHangController(state, config, animationLibrary, poseInertia, climbProbe, strideClock, landingLoco);
            ledgeVaultLoco = new LedgeVaultController(state, config, animationLibrary, poseInertia, strideClock, climbProbe);
            climbLoco = new ClimbTraversalController(state, config, animationLibrary, poseInertia, strideClock, climbProbe, jumpLoco);
            gravityPhysics = new CharacterGravityPhysics(state, config);
            gravityPhysics.RecordSafeGround(transform.position, transform.eulerAngles.y);
            headAim = new CharacterHeadAim();
            ledgeHandIK = new CharacterLedgeHandIK();
            footIK = new CharacterFootIK();

            animDriver?.Dispose();
            animDriver = new CharacterAnimationDriver(characterAnimator, animationLibrary);
            initialized = animDriver.IsReady;

            if (initialized)
            {
                DevLog.Info("Locomotion", $"Initialized PlayableGraph on {characterAnimator.name} (scale={animationLibrary.modelToWorldScale:F3})");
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
            DevLog.Action("Locomotion", "AimToward", $"yawDeg={state.YawRad * Mathf.Rad2Deg:F1}");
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
            float yawRad = CharacterLocomotionState.WrapYawRad(yawDegrees * Mathf.Deg2Rad);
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
            state.DodgeDriveSprintActive = false;
            state.SprintHold = false;
            state.GaitEvolved = false;
            state.EvolvedGraceT = 0f;
            state.GaitLevel = 0f;
            state.GaitTier = LocomotionGaitTier.Jog;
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
            state.HardLandIsRoll = false;
            state.HardLandWeight = 0f;
            state.HardLandRollDist = 0f;
            state.MediumLanding = false;
            state.MediumLandWeight = 0f;
            state.LandCushion = 0f;
            state.LandCushionVel = 0f;
            state.LandingTier = LandingTier.None;
            state.Stopping = false;
            state.StopWeight = 0f;
            state.Turning180 = false;
            state.Turn180Weight = 0f;
            state.Rolling = false;
            state.RollFromLock = false;
            state.RollIsPerfectFollowUp = false;
            state.RollBranchedFlip = false;
            state.RollPerfectJump = false;
            state.RollAirCorkscrew = false;
            state.RollAirCorkscrewStage = AirCorkscrewStage.None;
            state.RollAirCorkscrewTotalAirTime = 0f;
            state.RollAirEvade = false;
            state.RollFlipLandFxFired = false;
            state.RollInvulnerable = false;
            state.RollCooldownT = 0f;
            state.RollWeight = 0f;
            dodgeLoco?.Cancel();
            perfectDodgeVfx?.ClearAll();
            footSkidMarkVfx?.ClearAll();
            meleeImpactVfx?.ClearAll();
            mangaMotionDeform?.ClearAll();
            state.DodgeStepCooldownT = 0f;
            state.DodgeFlashTimer = 0f;
            state.PerfectDodgeFollowUpT = 0f;
            state.PerfectDodgeFollowUpSpentFlashT = 0f;
            state.PerfectDodgeFollowUpLabel = string.Empty;
            hasIncomingDodgeWindow = false;
            shiftTapPending = false;
            shiftTapElapsed = 0f;
            shiftTapDir = Vector3.zero;
            dodgeDriveTapArmed = false;
            dodgeDriveTapElapsed = 0f;
            dodgeDriveSprintHoldElapsed = 0f;
            state.DodgeDriveSprintActive = false;
            state.LedgeHanging = false;
            state.LedgeHangStage = LedgeHangStage.None;
            state.LedgeHangIntent = LedgeHangIntent.Idle;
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
            state.ClimbMode = ClimbMode.None;
            state.ClimbStage = ClimbStage.None;
            state.ClimbWeight = 0f;
            state.ClimbLookWeight = 0f;
            state.ClimbHopT = 0f;
            state.ClimbCooldownT = 0f;
            state.ClimbMoveBlend = 0f;
            attackLoco?.Cancel(rigController, armSmear);
            counterLoco?.Cancel(rigController, armSmear);
            weaponCombat?.CancelActiveSwing();
            MoveLandingController.ClearCounterLandingState(state);
            state.CounterSlipFlashT = 0f;
            state.AttackAirUsed = false;
            state.StuntPlaying = false;
            state.StuntTimer = 0f;
            state.StuntWeight = 0f;
            state.StuntTakeoffFxFired = false;
            state.StuntLandFxFired = false;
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
            DevLog.Action("Locomotion", "Teleport", $"pos=({worldPos.x:F1},{worldPos.y:F1},{worldPos.z:F1}) yaw={yawDegrees:F0}");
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

            // Synchronize active combat discipline capabilities once per frame (single source of truth).
            CombatStanceCapabilities caps = ActiveCapabilities;
            state.ActiveCapabilities = caps;
            if (!caps.canEvolvedSprint)
            {
                SuppressEvolvedForLockOn();
            }
            if (!caps.canDodgeDrive)
            {
                ClearDodgeDriveState();
            }

            // Read live inputs. Only an active kick combo can accept follow-up clicks.
            Vector2 move2D = inputActions.Player.Move.ReadValue<Vector2>();
            Vector3 liveInput = GetCameraRelativeInput(move2D);

            bool shiftHeld = inputActions.Player.Sprint.IsPressed() ||
                             (Keyboard.current != null && (Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed));
            bool sprintJustPressed = inputActions.Player.Sprint.WasPressedThisFrame() ||
                                     (Keyboard.current != null && (Keyboard.current.leftShiftKey.wasPressedThisFrame || Keyboard.current.rightShiftKey.wasPressedThisFrame));
            bool sprintJustReleased = !shiftHeld &&
                                      (inputActions.Player.Sprint.WasReleasedThisFrame() ||
                                       (Keyboard.current != null && (Keyboard.current.leftShiftKey.wasReleasedThisFrame || Keyboard.current.rightShiftKey.wasReleasedThisFrame)));
            state.ShiftHeld = shiftHeld;

            bool jumpPressed = inputActions.Player.Jump.WasPressedThisFrame() ||
                               (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame);
            bool jumpHeld = inputActions.Player.Jump.IsPressed() ||
                            (Keyboard.current != null && Keyboard.current.spaceKey.isPressed);
            bool rollPressed = (Keyboard.current != null && rollKey != Key.None && Keyboard.current[rollKey].wasPressedThisFrame) ||
                               (Gamepad.current != null && Gamepad.current.buttonEast.wasPressedThisFrame);
            bool pointerOverUi = EventSystem.current?.IsPointerOverGameObject() ?? false;
            bool dropClimbPressed = Keyboard.current != null && dropClimbKey != Key.None && Keyboard.current[dropClimbKey].wasPressedThisFrame;
            bool pollInlineKick = !externalDebugInputDriverActive;
            bool pollInlineDevTests = enableInlineDevTestKeys && !externalDebugInputDriverActive;
            bool kickComboPressed = pendingDebugKickCombo || (pollInlineKick && Keyboard.current != null && kickComboKey != Key.None && Keyboard.current[kickComboKey].wasPressedThisFrame);
            bool attackPressed = pendingDebugTornadoKick || (pollInlineDevTests && Keyboard.current != null && testAttackKey != Key.None && Keyboard.current[testAttackKey].wasPressedThisFrame);
            bool punchPressed = pendingDebugPlainPunch || (pollInlineDevTests && Keyboard.current != null && testPunchKey != Key.None && Keyboard.current[testPunchKey].wasPressedThisFrame);
            bool backflipPressed = pendingDebugBackflip || (pollInlineDevTests && Keyboard.current != null && testBackflipKey != Key.None && Keyboard.current[testBackflipKey].wasPressedThisFrame);
            pendingDebugKickCombo = false;
            pendingDebugTornadoKick = false;
            pendingDebugPlainPunch = false;
            pendingDebugBackflip = false;
            bool routerActive = inputRouter != null && inputRouter.isActiveAndEnabled;
            bool comboPressed = routerActive
                ? inputRouter.ConsumePrimaryAttackPressed()
                : (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && !pointerOverUi);

            bool hasLockTarget = TryGetLockTargetFocus(out Vector3 targetFocus);
            if (hasLockTarget != lastFrameHasLock && !state.IsInSpecialMove)
            {
                poseInertia?.CaptureLive(rigController);
                poseInertia?.Play(hasLockTarget ? "lock-in" : "lock-out", 0.11f);
                if (!hasLockTarget)
                {
                    ResetLockOnMixerState();
                }
            }
            lastFrameHasLock = hasLockTarget;
            state.LockTargetActive = hasLockTarget;
            state.LockTargetPos = targetFocus;
            if (state.DodgeFlashTimer > 0f)
            {
                state.DodgeFlashTimer = Mathf.Max(0f, state.DodgeFlashTimer - dt);
            }
            if (state.CounterSlipFlashT > 0f)
            {
                state.CounterSlipFlashT = Mathf.Max(0f, state.CounterSlipFlashT - dt);
            }
            IDodgeableThreat lockedThreat = hasLockTarget ? ResolveLockedDodgeThreat() : null;
            bool foundIncomingThreat = DodgeThreatRegistry.TryQueryMostUrgentThreat(
                transform.position,
                config.dodgeThreatRange,
                lockedThreat,
                out IDodgeableThreat incomingThreatSource,
                out DodgeThreatInfo incomingThreatInfo);
            IDodgeableThreat activeThreat = foundIncomingThreat ? incomingThreatSource : lockedThreat;
            hasIncomingDodgeWindow = foundIncomingThreat && caps.canPerfectDodge;
            if (hasLockTarget)
            {
                SuppressEvolvedForLockOn();
            }
            Transform freeAimEnemy = (!hasLockTarget && GameCameraController.Active != null)
                ? GameCameraController.Active.ActiveContextOutput.PrimaryFocusEnemy
                : null;
            Vector3 dodgeFocusTarget = hasLockTarget
                ? targetFocus
                : (freeAimEnemy != null ? freeAimEnemy.position + Vector3.up * 1.4f : Vector3.zero);
            Vector3 comboAim = hasLockTarget ? targetFocus - transform.position : liveInput;

            // Maintain seamless hold-handoff when riding an Evolved Sprint launched by double-tapping SHIFT during Dodge Drive:
            // - Quick double-tap release keeps Evolved Sprint alive while moving until Niko stops or cancels.
            // - Holding Shift past the tap window hands off silently to original hold-SHIFT so releasing Shift later slows down naturally.
            if (state.DodgeDriveSprintActive)
            {
                if (!caps.canEvolvedSprint || !caps.canDodgeDriveSprintEvolution ||
                    hasLockTarget || state.Attacking || state.LedgeHanging || state.Vaulting || state.Climbing || state.StuntPlaying)
                {
                    state.DodgeDriveSprintActive = false;
                    dodgeDriveSprintHoldElapsed = 0f;
                }
                else if (shiftHeld)
                {
                    dodgeDriveSprintHoldElapsed += dt;
                    if (dodgeDriveSprintHoldElapsed >= Mathf.Max(0.22f, shiftDodgeTapMaxSec + 0.05f))
                    {
                        state.DodgeDriveSprintActive = false;
                        dodgeDriveSprintHoldElapsed = 0f;
                    }
                }
                else
                {
                    dodgeDriveSprintHoldElapsed = 0f;
                }
            }
            else
            {
                dodgeDriveSprintHoldElapsed = 0f;
            }

            // 1. Dodge Drive Double-Tap SHIFT Cancel -> immediate Evolved Sprint (strictly scoped to active Dodge Drive).
            bool busyBlockingShift = state.LedgeHanging || state.Vaulting || state.Climbing || state.Attacking || state.CounterAttacking || state.StuntPlaying || state.CounterLandingPending;
            bool inActiveDodgeDrive = caps.canDodgeDrive &&
                                      caps.canDodgeDriveSprintEvolution &&
                                      caps.canEvolvedSprint &&
                                      !hasLockTarget &&
                                      state.Dodging &&
                                      state.HasPerfectDodgeFollowUp &&
                                      !state.Rolling &&
                                      !state.Jumping &&
                                      !state.Falling &&
                                      !state.Airborne;
            bool triggeredDodgeDriveSprint = ResolveDodgeDriveDoubleTap(
                inActiveDodgeDrive: inActiveDodgeDrive,
                busyBlockingInput: busyBlockingShift,
                shiftJustPressed: sprintJustPressed,
                dt: dt,
                doubleTapWindowSec: dodgeDriveDoubleTapWindowSec,
                ref dodgeDriveTapArmed,
                ref dodgeDriveTapElapsed);

            bool dodgeUsesShift = dodgeKey == Key.LeftShift || dodgeKey == Key.RightShift;
            bool unarmedForRmbDodge = (stanceController == null || stanceController.IsUnarmed) &&
                                      (equipmentController == null || !equipmentController.HasEquippedWeapon);
            bool rmbDodgePressed = routerActive
                ? inputRouter.ConsumeRmbDodgePressed()
                : (useRightMouseForDodge && unarmedForRmbDodge && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame && !pointerOverUi);
            bool dodgePressed =
                rmbDodgePressed ||
                (!dodgeUsesShift && Keyboard.current != null && dodgeKey != Key.None && Keyboard.current[dodgeKey].wasPressedThisFrame);
            Vector3 dodgeInput = liveInput;

            if (triggeredDodgeDriveSprint)
            {
                shiftTapPending = false;
                shiftTapElapsed = 0f;
                shiftTapDir = Vector3.zero;
                dodgePressed = false;
                if (dodgeLoco.CancelIntoEvolvedSprint(rigController, transform, liveInput, cameraImpulse, footDustVfx))
                {
                    direction.SyncTravel(state.MoveDir);
                    dodgeDriveSprintHoldElapsed = 0f;
                }
            }
            else if (dodgeUsesShift)
            {
                // Original SHIFT input handling:
                // - Hold SHIFT -> pure Run -> Evolved Sprint (never triggers a backstep or directional step).
                // - Tap SHIFT (<= shiftDodgeTapMaxSec) -> Dodge / Step / Block (works lock-free in Free-Roam, Free-Aim, and Lock-On).
                // - Incoming threat window -> IMMEDIATE 0ms frame-0 Perfect Dodge (even mid-camera-transition or while sprinting).
                // - Inside active Dodge Drive with no new distinct incoming threat, suppress tap-dodge on Tap #1 so a rapid double-tap
                //   cleanly triggers the Dodge-Drive-to-Evolved-Sprint cancel instead of replaying a dodge.
                bool hasDistinctIncomingThreat = caps.canPerfectDodge &&
                                                 hasIncomingDodgeWindow &&
                                                 (!state.Dodging || incomingThreatInfo.AttackId != state.DodgeLastHitIndex);
                bool suppressTapArmForDoubleTap = inActiveDodgeDrive && !hasDistinctIncomingThreat;

                ShiftDodgeResolution shiftRes = ResolveShiftTapHoldDodge(
                    hasIncomingThreat: hasDistinctIncomingThreat,
                    busyBlockingInput: busyBlockingShift,
                    suppressNewTapArm: suppressTapArmForDoubleTap,
                    shiftJustPressed: sprintJustPressed,
                    shiftHeld: shiftHeld,
                    shiftJustReleased: sprintJustReleased,
                    liveInput: liveInput,
                    dt: dt,
                    tapMaxSec: shiftDodgeTapMaxSec,
                    ref shiftTapPending,
                    ref shiftTapElapsed,
                    ref shiftTapDir);

                if (shiftRes.TriggerDodge)
                {
                    dodgePressed = true;
                    dodgeInput = shiftRes.DodgeInput;
                }
            }

            dodgeLoco.TickCooldown(dt);
            rollLoco.TickCooldown(dt);
            ledgeHangLoco.TickCooldown(dt);
            ledgeVaultLoco.TickCooldown(dt);
            climbLoco.TickCooldown(dt);

            // Immediate action dispatch. Follow-ups are scoped to the active combo.
            // Refresh one-per-airtime aerial attack charge whenever solidly grounded or grabbing a ledge
            if ((!state.Airborne && !state.Falling && !state.JumpAirborne && !state.Attacking) || state.LedgeHanging)
            {
                state.AttackAirUsed = false;
            }

            // Post-Counterattack Timed Landing Roll (Beat 2):
            // Refresh pre-touchdown window against live position FIRST so same-frame window entry has zero 1-frame lag,
            // then accept a fresh Shift, Space, or Roll press strictly inside the pre-touchdown descent window or brief
            // post-impact grace window; early/late presses are ignored and never queued or converted into unintended actions.
            if (state.CounterLandingPending && landingLoco != null)
            {
                if (!state.HardLanding && !state.CounterLandingRollPressed && state.CounterHitstopT <= 0f)
                {
                    float liveFloorY = ProbeFloor(transform.position, out float probedFloor) ? probedFloor : -100f;
                    MoveLandingController.UpdateCounterLandingPreWindow(state, config, transform.position.y, liveFloorY);
                }

                bool customDodgeJustPressed = !dodgeUsesShift && Keyboard.current != null && dodgeKey != Key.None && Keyboard.current[dodgeKey].wasPressedThisFrame;
                if (TryResolveCounterLandingRollTrigger(sprintJustPressed, jumpPressed, rollPressed, customDodgeJustPressed, out string landRollKey) &&
                    landingLoco.TryAcceptCounterLandingRollInput(rigController, transform, cameraImpulse, footDustVfx, liveInput, landRollKey))
                {
                    shiftTapPending = false;
                    shiftTapElapsed = 0f;
                    shiftTapDir = Vector3.zero;
                    dodgePressed = false;
                    jumpPressed = false;
                    rollPressed = false;
                }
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
            else if (state.CounterAttacking)
            {
                // Aerial Perfect Counterattack owns Niko through catch, timed-release spin, throw/slip recoil.
                if (comboPressed && counterLoco != null)
                {
                    if (counterLoco.IsSpinning)
                    {
                        // Beat 1: Player-controlled timed LMB release during the accelerating spin window!
                        // Locked-on prioritizes the locked target; unlocked aims strictly at the mouse cursor.
                        // Early/late clicks outside the release window are strictly ignored inside TryTriggerTimedRelease.
                        CounterThrowAim throwAim = ResolveCounterThrowAim(hasLockTarget, targetFocus, liveInput);
                        counterLoco.TryTriggerTimedRelease(rigController, transform, cameraImpulse, footDustVfx, throwAim);
                    }
                    else if (counterLoco.CanCancelRecovery() &&
                             ProjectileCounterController.IsEligibleAerialState(state) &&
                             DodgeThreatRegistry.TryQueryBestCounterableProjectile(
                                 transform.position,
                                 config.dodgeThreatRange,
                                 lockedThreat,
                                 out ICounterableProjectileThreat nextCounterThreat,
                                 out CounterProjectileInfo nextCounterInfo) &&
                             ProjectileCounterController.TryResolveDirectionalFlankDodge(
                                 transform.position,
                                 transform.forward,
                                 liveInput,
                                 in nextCounterInfo,
                                 out _, out _, out _, out _, out _, out _))
                    {
                        counterLoco.Cancel(rigController, armSmear);
                        counterLoco.TryStart(rigController, transform, nextCounterThreat, nextCounterInfo, liveInput, cameraImpulse, footDustVfx);
                    }
                }
            }
            else if (state.Attacking)
            {
                // Keyboard [K] always chains the 3-hit kick combo (LowKick -> HighKick -> ComboTornadoKick);
                // LMB also chains when the temporary anime impact-punch dev test toggle is disabled.
                if (combatCoordinator != null)
                {
                    combatCoordinator.TryHandleAttackingFollowUp(
                        attackLoco,
                        rigController,
                        transform,
                        comboAim,
                        kickComboPressed,
                        comboPressed,
                        testLmbAnimeImpactPunch);
                }
                else if (kickComboPressed || (comboPressed && !testLmbAnimeImpactPunch))
                {
                    attackLoco?.RequestKickCombo(rigController, transform, comboAim);
                }
            }
            else if (state.StuntPlaying)
            {
                // Full-body stunt test clip owns Niko until completion.
            }
            else if (comboPressed &&
                     caps.canUseAerialCounterattack &&
                     counterLoco != null &&
                     animationLibrary != null &&
                     animationLibrary.perfectCounterThrow != null &&
                     ProjectileCounterController.IsEligibleAerialState(state) &&
                     DodgeThreatRegistry.TryQueryBestCounterableProjectile(
                         transform.position,
                         config.dodgeThreatRange,
                         lockedThreat,
                         out ICounterableProjectileThreat counterThreatSource,
                         out CounterProjectileInfo counterProjInfo) &&
                     ProjectileCounterController.TryResolveDirectionalFlankDodge(
                         transform.position,
                         transform.forward,
                         liveInput,
                         in counterProjInfo,
                         out _, out _, out _, out _, out _, out _))
            {
                // Aerial Perfect Counterattack (A/D + LMB on incoming projectile — ONLY in aerial mode
                // with explicit directional dodge toward the side of the projectile's area!)
                counterLoco.TryStart(
                    rigController,
                    transform,
                    counterThreatSource,
                    counterProjInfo,
                    liveInput,
                    cameraImpulse,
                    footDustVfx,
                    cancelActiveAerialAction: () =>
                    {
                        if (state.Rolling) rollLoco.CancelForAction(rigController);
                    });
            }
            else if (state.Rolling && (jumpPressed || dodgePressed) && rollLoco.CanChainAirEvade())
            {
                IDodgeableThreat airEvadeThreatSource = activeThreat ?? lockedThreat;
                DodgeThreatInfo airEvadeThreat = default;
                bool hasAirEvadePerfectTiming = airEvadeThreatSource != null &&
                                                airEvadeThreatSource.TryQueryPerfectDodgeWindow(transform.position, config.dodgeThreatRange, out airEvadeThreat) &&
                                                airEvadeThreat.AttackId != state.DodgeLastHitIndex;
                if (hasAirEvadePerfectTiming)
                {
                    Vector3 airEvadeDir = dodgePressed ? dodgeInput : liveInput;
                    rollLoco.TriggerAirEvadeDodge(
                        rigController,
                        transform,
                        airEvadeDir,
                        threatSource: airEvadeThreatSource,
                        dodgedAttackId: airEvadeThreat.AttackId,
                        cameraImpulse: cameraImpulse,
                        footDust: footDustVfx);
                }
            }
            else if (state.Rolling && jumpPressed && rollLoco.CanChainAirCorkscrew())
            {
                IDodgeableThreat airThreatSource = activeThreat ?? lockedThreat;
                DodgeThreatInfo airThreat = default;
                bool hasAirPerfectTiming = airThreatSource != null &&
                                           airThreatSource.TryQueryPerfectDodgeWindow(transform.position, config.dodgeThreatRange, out airThreat) &&
                                           airThreat.AttackId != state.DodgeLastHitIndex;
                if (hasAirPerfectTiming)
                {
                    rollLoco.TriggerAirCorkscrewDodge(
                        rigController,
                        transform,
                        liveInput,
                        threatSource: airThreatSource,
                        dodgedAttackId: airThreat.AttackId,
                        cameraImpulse: cameraImpulse,
                        footDust: footDustVfx);
                }
            }
            else if (state.Rolling && dodgePressed && rollLoco.CanChainFlipToDiveRoll())
            {
                IDodgeableThreat diveThreatSource = activeThreat ?? lockedThreat;
                DodgeThreatInfo diveThreat = default;
                bool hasDivePerfectTiming = diveThreatSource != null &&
                                            diveThreatSource.TryQueryPerfectDodgeWindow(transform.position, config.dodgeThreatRange, out diveThreat) &&
                                            diveThreat.AttackId != state.DodgeLastHitIndex;
                if (hasDivePerfectTiming)
                {
                    rollLoco.TriggerFlipDiveRollDodge(
                        rigController,
                        transform,
                        dodgeInput,
                        threatSource: diveThreatSource,
                        dodgedAttackId: diveThreat.AttackId,
                        cameraImpulse: cameraImpulse,
                        footDust: footDustVfx);
                }
            }
            else if (state.Rolling && jumpPressed && rollLoco.CanBranchDiveToTwistFlip())
            {
                IDodgeableThreat reboundThreatSource = activeThreat ?? lockedThreat;
                DodgeThreatInfo reboundThreat = default;
                bool hasReboundTiming = reboundThreatSource != null &&
                                        reboundThreatSource.TryQueryPerfectDodgeWindow(transform.position, config.dodgeThreatRange, out reboundThreat) &&
                                        reboundThreat.AttackId != state.DodgeLastHitIndex;
                if (hasReboundTiming)
                {
                    rollLoco.TriggerDiveTwistFlip(
                        rigController,
                        transform,
                        liveInput,
                        cameraImpulse,
                        footDustVfx,
                        reboundThreatSource,
                        reboundThreat.AttackId);
                }
            }
            else if (state.Rolling && !rollLoco.CanCancelRecovery())
            {
                // Active non-cancelable roll tumble owns Niko until stand-up recovery opens.
            }
            else if (dodgePressed)
            {
                if (state.Rolling && rollLoco.CanCancelRecovery())
                {
                    rollLoco.CancelForAction(rigController);
                }
                if (dodgeLoco.Request(
                    rigController,
                    transform,
                    dodgeFocusTarget,
                    dodgeInput,
                    hasLockTarget,
                    activeThreat,
                    cameraImpulse,
                    footDustVfx,
                    hasFreeAimFocus: freeAimEnemy != null))
                {
                    dodgeDriveTapArmed = false;
                    dodgeDriveTapElapsed = 0f;
                }
            }
            else if (state.Dodging && !dodgeLoco.CanCancelRecovery())
            {
                // Active non-cancelable dodge/step/block frames own the body until recovery begins.
            }
            else if (jumpPressed)
            {
                // Dodge Drive Perfect Jump (neutral Space) and Front Twist Flip (WASD + Space) work both
                // with Target Lock-On AND lock-free (Free-Roam / Free-Aim) whenever:
                //   1. Dodge Drive is active (open meter or cancelable Perfect Dodge recovery)
                //   2. Space is pressed at perfect timing against an incoming threat window
                bool jumpDodgesUnlocked = caps.canAirDodge &&
                                          caps.canDodgeDrive &&
                                          ((state.IsPerfectDodging && dodgeLoco.CanCancelRecovery()) ||
                                           state.HasPerfectDodgeFollowUp);
                IDodgeableThreat spaceThreatSource = activeThreat ?? lockedThreat;
                bool hasDirectionInput = new Vector2(liveInput.x, liveInput.z).sqrMagnitude > 0.04f;
                SpacePerfectDodgeKind spacePerfectKind = ResolveSpacePerfectDodge(
                    jumpDodgesUnlocked: jumpDodgesUnlocked,
                    isCurrentlyPerfectDodging: state.IsPerfectDodging,
                    lastDodgedAttackId: state.DodgeLastHitIndex,
                    hasDirectionInput: hasDirectionInput,
                    hasPerfectJumpClip: animationLibrary != null && animationLibrary.lockPerfectJump != null,
                    hasTwistFlipClip: animationLibrary != null && animationLibrary.lockDiveTwistFlip != null,
                    playerPos: transform.position,
                    maxThreatRange: config.dodgeThreatRange,
                    threatSource: spaceThreatSource,
                    out DodgeThreatInfo spaceThreat);

                if (spacePerfectKind == SpacePerfectDodgeKind.PerfectJump)
                {
                    // Neutral Space at perfect timing while in Dodge Drive (locked or unlocked) -> Stylized Perfect Jump Dodge!
                    if (state.Rolling && rollLoco.CanCancelRecovery()) rollLoco.CancelForAction(rigController);
                    if (state.Dodging) dodgeLoco.CancelForAction(rigController);
                    Vector3 jumpFaceFocus = ResolvePerfectJumpFaceFocus(
                        hasLockTarget,
                        targetFocus,
                        spaceThreat.ThreatWorldPos,
                        freeAimEnemy != null,
                        dodgeFocusTarget,
                        transform.position,
                        state.YawRad);
                    rollLoco.RequestPerfectJumpDodge(
                        rigController,
                        transform,
                        jumpFaceFocus,
                        threatSource: spaceThreatSource,
                        dodgedAttackId: spaceThreat.AttackId,
                        cameraImpulse: cameraImpulse,
                        footDust: footDustVfx);
                }
                else if (spacePerfectKind == SpacePerfectDodgeKind.TwistFlip)
                {
                    // Directional WASD + Space at perfect timing while in Dodge Drive (locked or unlocked) -> Stylized Front Twist Flip!
                    if (state.Rolling && rollLoco.CanCancelRecovery()) rollLoco.CancelForAction(rigController);
                    if (state.Dodging) dodgeLoco.CancelForAction(rigController);
                    rollLoco.RequestPerfectTwistFlip(
                        rigController,
                        transform,
                        liveInput,
                        airbornePerfectDodge: true,
                        threatSource: spaceThreatSource,
                        dodgedAttackId: spaceThreat.AttackId,
                        cameraImpulse: cameraImpulse,
                        footDust: footDustVfx);
                }
                else if (hasLockTarget)
                {
                    if (!hasDirectionInput)
                    {
                        // Neutral Space (no directional input) in Lock-On -> regular Jump
                        if (state.Rolling && rollLoco.CanCancelRecovery()) rollLoco.CancelForAction(rigController);
                        if (state.Dodging) dodgeLoco.CancelForAction(rigController);
                        jumpLoco.Request(rigController, transform, Vector3.zero, hasLockTarget: true);
                    }
                    else if (config != null && config.useDirectionalStepDodge && dodgeLoco.HasDirectionalStepDodgeClip())
                    {
                        // Directional WASD + Space in Lock-On -> Sekiro-profile directional step-dodge when toggle is enabled
                        if (state.Rolling && rollLoco.CanCancelRecovery()) rollLoco.CancelForAction(rigController);
                        dodgeLoco.RequestLockOnDirectionalStep(rigController, transform, dodgeFocusTarget, liveInput, cameraImpulse, footDustVfx);
                    }
                    else if (rollLoco.RejectReason(hasLockTarget: true) == null)
                    {
                        // Directional WASD + Space in Lock-On -> standard directional combat roll (when step-dodge toggle is off)
                        if (state.Rolling && rollLoco.CanCancelRecovery()) rollLoco.CancelForAction(rigController);
                        if (state.Dodging) dodgeLoco.CancelForAction(rigController);
                        rollLoco.Request(rigController, transform, liveInput, hasLockTarget: true, cameraImpulse, footDustVfx);
                    }
                    else
                    {
                        rollLoco.Request(rigController, transform, liveInput, hasLockTarget: true, cameraImpulse, footDustVfx);
                    }
                }
                else
                {
                    if (state.Rolling && rollLoco.CanCancelRecovery()) rollLoco.CancelForAction(rigController);
                    if (state.Dodging) dodgeLoco.CancelForAction(rigController);
                    jumpLoco.Request(rigController, transform, liveInput, hasLockTarget: false);
                }
            }
            else if (rollPressed)
            {
                if (rollLoco.RejectReason(hasLockTarget) == null && state.Dodging)
                {
                    dodgeLoco.CancelForAction(rigController);
                }
                rollLoco.Request(rigController, transform, liveInput, hasLockTarget, cameraImpulse, footDustVfx);
            }
            else if (backflipPressed)
            {
                state.PerfectDodgeFollowUpT = 0f;
                if (state.Rolling) rollLoco.CancelForAction(rigController);
                if (state.Dodging) dodgeLoco.CancelForAction(rigController);
                TryStartStuntClip(CharacterClipId.Backflip360);
            }
            else if (comboPressed)
            {
                Transform lockTargetTransform = hasLockTarget && targeting != null ? targeting.CurrentTarget : null;
                if (combatCoordinator != null)
                {
                    CombatPrimaryAttackRoute route = combatCoordinator.TryHandlePrimaryAttack(
                        attackLoco,
                        rigController,
                        transform,
                        comboAim,
                        liveInput,
                        hasLockTarget,
                        lockTargetTransform,
                        targetFocus,
                        testLmbAnimeImpactPunch,
                        CancelLocomotionForCombatAction,
                        out Vector3 weaponForwardDir);
                    if (route == CombatPrimaryAttackRoute.WeaponSlash)
                    {
                        TryAimToward(weaponForwardDir);
                    }
                }
                else if (weaponCombat != null && caps.canUseWeaponCombo && weaponCombat.TryHandleEquippedPrimaryAttack(comboAim, lockTargetTransform))
                {
                    CancelLocomotionForCombatAction();
                    meleeImpactVfx?.DisarmPendingImpact();
                    TryAimToward(weaponCombat.LastSwingForwardDir);
                }
                else if (caps.canUseUnarmedCombo && (parryController == null || !parryController.IsInPerfectDeflectWindow))
                {
                    CancelLocomotionForCombatAction();
                    if (testLmbAnimeImpactPunch)
                    {
                        // Temporary dev test trigger: LMB launches DekuSmashPunch once and arms the
                        // impact-frame effect exclusively for this punch without activating the kick combo.
                        if (attackLoco != null && attackLoco.RequestSmashPunch(rigController, transform, liveInput, hasLockTarget, lockTargetTransform, targetFocus))
                        {
                            meleeImpactVfx?.ArmForNextPunchImpact();
                        }
                    }
                    else
                    {
                        meleeImpactVfx?.DisarmPendingImpact();
                        attackLoco?.RequestKickCombo(rigController, transform, comboAim);
                    }
                }
            }
            else if (kickComboPressed)
            {
                if (combatCoordinator != null)
                {
                    combatCoordinator.TryStartKickCombo(
                        attackLoco,
                        rigController,
                        transform,
                        comboAim,
                        CancelLocomotionForCombatAction);
                }
                else if (caps.canUseUnarmedCombo)
                {
                    CancelLocomotionForCombatAction();
                    meleeImpactVfx?.DisarmPendingImpact();
                    attackLoco?.RequestKickCombo(rigController, transform, comboAim);
                }
            }
            else if (attackPressed)
            {
                if (caps.canUseUnarmedCombo)
                {
                    state.PerfectDodgeFollowUpT = 0f;
                    if (state.Rolling) rollLoco.CancelForAction(rigController);
                    if (state.Dodging) dodgeLoco.CancelForAction(rigController);
                    meleeImpactVfx?.DisarmPendingImpact();
                    attackLoco?.RequestFlipKick(rigController, transform, liveInput, hasLockTarget);
                }
            }
            else if (punchPressed)
            {
                if (caps.canUseUnarmedCombo)
                {
                    state.PerfectDodgeFollowUpT = 0f;
                    if (state.Rolling) rollLoco.CancelForAction(rigController);
                    if (state.Dodging) dodgeLoco.CancelForAction(rigController);
                    meleeImpactVfx?.DisarmPendingImpact();
                    Transform lockTargetTransform = hasLockTarget && targeting != null ? targeting.CurrentTarget : null;
                    attackLoco?.RequestSmashPunch(rigController, transform, liveInput, hasLockTarget, lockTargetTransform, targetFocus);
                }
            }

            float stopNorm = state.Stopping
                ? Mathf.Clamp01(state.StopTimer / Mathf.Max(1e-4f, state.StopDur))
                : 0f;
            bool stopStagger = state.Stopping && !state.StopHoldSprint && stopNorm < config.stopInputUnlock;

            bool inSpecialMove = state.IsInSpecialMove;
            Vector3 rawInput = inSpecialMove ? Vector3.zero : liveInput;
            DirectionEvalResult dirIntent;
            if (hasLockTarget)
            {
                // Lock-on mode uses direct camera-relative strafe inputs — never arc directional classification or 180 commits.
                bool hasLockInput = rawInput.sqrMagnitude > 1e-4f;
                Vector3 lockNormDir = hasLockInput ? rawInput.normalized : Vector3.zero;
                direction.ClearCommit();
                direction.SyncTravel(hasLockInput ? lockNormDir : state.MoveDir);
                state.ArcSteering = false;
                state.DirIntent = hasLockInput ? MoveDirectionKind.Straight : MoveDirectionKind.None;
                dirIntent = new DirectionEvalResult
                {
                    Kind = state.DirIntent,
                    HasInput = hasLockInput,
                    InputDir = lockNormDir,
                    TravelDot = hasLockInput ? 1f : 0f,
                    StepDot = 1f,
                    ArcActive = false,
                    ArcSign = 0f,
                    RefDir = state.MoveDir,
                    RefSpeed = state.SpeedMeter,
                };
            }
            else
            {
                dirIntent = direction.Evaluate(rawInput, dt);
            }

            // Brief (<100ms) finger-transfer gap during a curved arc cancels an embryonic stop
            if (stopStagger &&
                !state.Turning180 &&
                !inSpecialMove &&
                dirIntent.Kind == MoveDirectionKind.Arc &&
                state.SprintIntentActive &&
                state.StopTimer < config.dirStopTransferGrace)
            {
                stopLoco.CancelToMove(rigController);
                stopStagger = false;
            }

            Vector3 turnInput = rawInput;
            Vector3 input = (stopStagger && !state.Turning180) ? Vector3.zero : rawInput;
            bool sprintIntent = caps.canRun && state.SprintIntentActive;
            bool isSprint = sprintIntent && input.sqrMagnitude > 0.0001f;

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
                        StepGroundedMove(liveInput, dt, state.SprintIntentActive, stopNorm, dirIntent, hasLockTarget);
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
                        StepGroundedMove(liveInput, dt, state.SprintIntentActive, stopNorm, dirIntent, hasLockTarget);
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
                        StepGroundedMove(liveInput, dt, state.SprintIntentActive, stopNorm, dirIntent, hasLockTarget);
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
                if (state.HardLanding && state.HardLandIsRoll)
                {
                    transform.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                }
                if (slideDelta.sqrMagnitude > 1e-10f) MoveRootHorizontal(slideDelta);
                moving = false;
                direction.ClearCommit();
                if (!stillImpact && input.sqrMagnitude > 0.0001f)
                {
                    StepGroundedMove(input, dt, isSprint, stopNorm, dirIntent, hasLockTarget);
                    moving = true;
                }
            }
            else if (state.CounterAttacking)
            {
                bool stillCountering = counterLoco.Step(
                    rigController,
                    transform,
                    dt,
                    liveInput,
                    hasLockTarget,
                    pos => ProbeFloor(pos, out float fy) ? fy : -100f,
                    MoveRootHorizontal,
                    SetRootY,
                    cameraImpulse,
                    footDustVfx);

                if (stillCountering)
                {
                    bool hasFloorBelow = ProbeFloor(transform.position, out float counterFloor);
                    if (hasFloorBelow) lastFloorY = counterFloor;
                    state.JumpLift = hasFloorBelow ? Mathf.Max(0f, transform.position.y - counterFloor) : 0f;
                    if (gravityPhysics.ShouldRescueFromVoid(transform.position.y, hasFloorBelow))
                    {
                        DevLog.Action("Gravity", "VoidRescue", $"fromY={transform.position.y:F2} counter=True");
                        TeleportTo(gravityPhysics.LastSafeGroundPos, gravityPhysics.LastSafeGroundYawDeg);
                        return;
                    }
                }

                moving = stillCountering || liveInput.sqrMagnitude > 0.0001f;
                direction.ClearCommit();
                if (!stillCountering && !state.Falling)
                {
                    direction.SyncTravel(state.MoveDir);
                    if (liveInput.sqrMagnitude > 0.0001f)
                    {
                        bool exitSprint = state.SprintIntentActive && liveInput.sqrMagnitude > 0.0001f;
                        StepGroundedMove(liveInput, dt, exitSprint, stopNorm, dirIntent, hasLockTarget);
                        moving = true;
                    }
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
            else if (state.StuntPlaying)
            {
                bool stillStunting = StepStuntClip(dt);
                moving = !stillStunting && liveInput.sqrMagnitude > 0.0001f;
                direction.ClearCommit();
                if (!stillStunting && moving)
                {
                    StepGroundedMove(liveInput, dt, state.SprintIntentActive, stopNorm, dirIntent, hasLockTarget);
                }
            }
            else if (state.Dodging)
            {
                Vector3 dodgeDelta = dodgeLoco.StepHorizontalDelta(rigController, transform, dt, liveInput, out bool stillDodging, footDustVfx, cameraImpulse);
                if (dodgeDelta.sqrMagnitude > 1e-10f) MoveRootHorizontal(dodgeDelta);
                moving = stillDodging || liveInput.sqrMagnitude > 0.0001f;
                direction.ClearCommit();
                if (!stillDodging)
                {
                    direction.SyncTravel(state.MoveDir);
                    if (liveInput.sqrMagnitude > 0.0001f)
                    {
                        bool exitSprint = state.SprintIntentActive && liveInput.sqrMagnitude > 0.0001f;
                        StepGroundedMove(liveInput, dt, exitSprint, stopNorm, dirIntent, hasLockTarget);
                        moving = true;
                    }
                }
            }
            else if (state.Rolling)
            {
                if (state.RollAirEvade)
                {
                    bool stillEvading = rollLoco.StepAirEvade(
                        rigController,
                        transform,
                        dt,
                        liveInput,
                        hasLockTarget,
                        pos => ProbeFloor(pos, out float fy) ? fy : -100f,
                        MoveRootHorizontal,
                        SetRootY,
                        cameraImpulse,
                        footDustVfx);

                    if (stillEvading)
                    {
                        bool hasFloorBelow = ProbeFloor(transform.position, out float evadeFloor);
                        if (hasFloorBelow) lastFloorY = evadeFloor;
                        state.JumpLift = hasFloorBelow ? Mathf.Max(0f, transform.position.y - evadeFloor) : 0f;
                        if (gravityPhysics.ShouldRescueFromVoid(transform.position.y, hasFloorBelow))
                        {
                            DevLog.Action("Gravity", "VoidRescue", $"fromY={transform.position.y:F2} airEvade=True");
                            TeleportTo(gravityPhysics.LastSafeGroundPos, gravityPhysics.LastSafeGroundYawDeg);
                            return;
                        }
                    }

                    moving = stillEvading || liveInput.sqrMagnitude > 0.0001f;
                    direction.ClearCommit();
                    if (!stillEvading && !state.Falling)
                    {
                        direction.SyncTravel(state.MoveDir);
                        if (liveInput.sqrMagnitude > 0.0001f)
                        {
                            bool exitSprint = state.SprintIntentActive && liveInput.sqrMagnitude > 0.0001f;
                            StepGroundedMove(liveInput, dt, exitSprint, stopNorm, dirIntent, hasLockTarget);
                            moving = true;
                        }
                    }
                }
                else if (state.RollAirCorkscrew)
                {
                    bool stillCorkscrewing = rollLoco.StepAirCorkscrew(
                        rigController,
                        transform,
                        dt,
                        liveInput,
                        hasLockTarget,
                        pos => ProbeFloor(pos, out float fy) ? fy : -100f,
                        MoveRootHorizontal,
                        SetRootY,
                        cameraImpulse,
                        footDustVfx);

                    if (stillCorkscrewing)
                    {
                        bool hasFloorBelow = ProbeFloor(transform.position, out float corkFloor);
                        if (hasFloorBelow) lastFloorY = corkFloor;
                        state.JumpLift = hasFloorBelow ? Mathf.Max(0f, transform.position.y - corkFloor) : 0f;
                        if (gravityPhysics.ShouldRescueFromVoid(transform.position.y, hasFloorBelow))
                        {
                            DevLog.Action("Gravity", "VoidRescue", $"fromY={transform.position.y:F2} corkscrew=True");
                            TeleportTo(gravityPhysics.LastSafeGroundPos, gravityPhysics.LastSafeGroundYawDeg);
                            return;
                        }
                    }

                    moving = stillCorkscrewing || liveInput.sqrMagnitude > 0.0001f;
                    direction.ClearCommit();
                    if (!stillCorkscrewing)
                    {
                        direction.SyncTravel(state.MoveDir);
                        if (liveInput.sqrMagnitude > 0.0001f)
                        {
                            bool exitSprint = state.SprintIntentActive && liveInput.sqrMagnitude > 0.0001f;
                            StepGroundedMove(liveInput, dt, exitSprint, stopNorm, dirIntent, hasLockTarget);
                            moving = true;
                        }
                    }
                }
                else
                {
                    Vector3 rollDelta = rollLoco.StepHorizontalDelta(rigController, transform, dt, liveInput, hasLockTarget, out bool stillRolling, cameraImpulse, footDustVfx);
                    if (rollDelta.sqrMagnitude > 1e-10f) MoveRootHorizontal(rollDelta);
                    startedStopFromMove = !stillRolling && state.Stopping;
                    moving = stillRolling || (!state.Stopping && liveInput.sqrMagnitude > 0.0001f);
                    direction.ClearCommit();
                    if (!stillRolling)
                    {
                        direction.SyncTravel(state.MoveDir);
                        if (!state.Stopping && liveInput.sqrMagnitude > 0.0001f)
                        {
                            bool exitSprint = state.SprintIntentActive && liveInput.sqrMagnitude > 0.0001f;
                            StepGroundedMove(liveInput, dt, exitSprint, stopNorm, dirIntent, hasLockTarget);
                            moving = true;
                        }
                    }
                }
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
                StepGroundedMove(input, dt, isSprint, stopNorm, dirIntent, hasLockTarget);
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
            if (!hasLockTarget && moving && !state.Turning180 && !activeSpecial &&
                ((state.SpeedMeter >= config.turn180SpeedMin && turnLoco.FastLocomotionActive()) ||
                 (state.Turn180RecoveryT > 0f && state.SprintIntentActive)))
            {
                direction.ArmCommit(
                    state.MoveDir,
                    Mathf.Max(state.SpeedMeter, state.Turn180RecoveryT > 0f ? config.turn180SpeedMin : 0f),
                    wasFast: true,
                    fromEvolved: state.GaitEvolved || state.SprintHold || state.DodgeDriveSprintActive);
            }
            else if (hasLockTarget)
            {
                direction.ClearCommit();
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
            // high-launch corkscrew drill, airborne B-Twist evade, and on the exact handoff frame where traversal already integrated vertical physics).
            if (!state.IsInTraversal && !steppedTraversalThisFrame && !state.Attacking && !state.CounterAttacking && !state.RollAirCorkscrew && !state.RollAirEvade)
            {
                StepVerticalAndFalling(dt, liveInput, moving, hasLockTarget);
            }

            // Approach ledge head-aim scan while moving, jumping, or falling toward a traversable ledge
            if (!state.IsInTraversal && !steppedTraversalThisFrame)
            {
                bool anyTraversalEnabled = (caps.canLedgeHang && config.enableLedgeHang) ||
                                           (caps.canVault && config.enableLedgeVault) ||
                                           (caps.canClimb && config.enableClimbing);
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
            state.Walk = CharacterLocomotionState.Damp(state.Walk, (moving || state.StopHoldSprint) ? 1f : 0f, walkDamp, dt);
            state.StillT = (moving || activeSpecial || stopStagger) ? 0f : state.StillT + dt;

            StepFacingAndLean(dt, input, moving, activeSpecial, stopStagger, hasLockTarget, targetFocus);

            // Single-clock mixer weight & time scrubbing (re-evaluate sprint intent post-step so dodge/roll exits stay seamless)
            bool mixerSprint = state.SprintIntentActive && liveInput.sqrMagnitude > 0.0001f && !(stopStagger && !state.Turning180);
            if (hasLockTarget && !activeSpecial && !state.Turning180 && !state.Stopping)
            {
                StepLockOnMixer(dt, input, mixerSprint);
            }
            else
            {
                StepFreeRoamMixer(dt, moving, mixerSprint);
            }
        }

        private void LateUpdate()
        {
            if (!IsReady) return;

            animDriver.EvaluatePose();
            jumpLoco.StripBakedLift(rigController, transform);
            poseInertia.Apply(rigController, lastFrameDt);
            attackLoco?.ApplyPostPoseVfx(rigController, armSmear, lastFrameDt, transform);
            counterLoco?.ApplyPostPose(rigController, transform, armSmear, lastFrameDt);

            if (lastFrameHasLock && !state.IsInSpecialMove && Mathf.Abs(lockBackYaw) > 0.02f)
            {
                ApplyLockBackCounterYaw(lockBackYaw);
            }

            float dodgePelvisYaw = dodgeLoco != null ? dodgeLoco.ActivePelvisYawRad() : 0f;
            if (Mathf.Abs(dodgePelvisYaw) > 0.01f)
            {
                ApplyDodgeStepPelvisYaw(dodgePelvisYaw);
            }

            CharacterProceduralPose.ApplySprintArcPose(rigController, transform, state, lastFrameHasLock, config, animationLibrary.modelToWorldScale);
            CharacterProceduralPose.ApplyLandCushion(rigController, transform, state, animationLibrary.modelToWorldScale, lastFrameDt);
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

            if (footSkidMarkVfx != null)
            {
                Camera activeCam = GameCameraController.Active != null && GameCameraController.Active.DrivenCamera != null
                    ? GameCameraController.Active.DrivenCamera
                    : Camera.main;
                footSkidMarkVfx.StepAndRender(
                    state,
                    rigController,
                    transform,
                    lastFloorY,
                    lastFrameDt,
                    activeCam);
            }

            if (sprintWindTearVfx != null)
            {
                bool suppressAttackWind = state.Attacking;
                sprintWindTearVfx.StepAndRender(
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

        private void SuppressEvolvedForLockOn()
        {
            state.DodgeDriveSprintActive = false;
            state.GaitEvolved = false;
            state.RunEvolveT = 0f;
            state.EvolvedGraceT = 0f;
            state.SprintHold = false;
            state.GaitSprint = false;
            state.Turn180RecoveryT = 0f;
            state.WasSprinting = false;
            state.Sprint = 0f;
            if (state.GaitLevel > 1f)
            {
                state.GaitLevel = 1f;
                state.GaitMix = 0.5f;
                state.GaitTier = LocomotionGaitTier.Run;
            }
        }

        private void StepGroundedMove(Vector3 input, float dt, bool isSprint, float stopNorm, in DirectionEvalResult dirIntent, bool hasLockTarget)
        {
            if (hasLockTarget)
            {
                StepLockOnMove(input, dt, isSprint, stopNorm);
            }
            else
            {
                StepFreeRoamMove(input, dt, isSprint, stopNorm, dirIntent);
            }
        }

        private void StepLockOnMove(Vector3 input, float dt, bool isSprint, float stopNorm)
        {
            state.NoInputT = 0f;
            if (!state.WasMoving)
            {
                direction.ClearCommit();
                state.Walk = Mathf.Max(state.Walk, 0.75f);
                state.Pace = Mathf.Max(state.Pace, 1f);
                if (poseInertia.Active && poseInertia.Kind == "stop-out")
                {
                    poseInertia.ClampRemainingDuration(0.06f);
                }
            }

            float lockJogRef = Mathf.Max(0.5f, config.lockJogSpeed);
            if (!state.WasMoving && state.SpeedMeter < lockJogRef * 0.45f)
            {
                state.SpeedMeter = lockJogRef * 0.45f;
            }

            if (state.JumpLandGraceT > 0f)
            {
                state.JumpLandGraceT = Mathf.Max(0f, state.JumpLandGraceT - dt);
            }

            // Targeted lock-on mode NEVER evolves into Evolved Sprint.
            SuppressEvolvedForLockOn();

            CombatStanceCapabilities caps = state.ActiveCapabilities;
            bool allowLockRun = isSprint && caps.canRun;
            float lockSpeedMul = caps.lockMoveSpeedMultiplier;
            float lockAccelMul = caps.accelerationMultiplier;

            float inputMag = Mathf.Clamp01(input.magnitude);
            Vector3 desiredDir = input.sqrMagnitude > 1e-6f ? (input / Mathf.Max(1e-5f, input.magnitude)) : state.MoveDir;
            Vector3 localDir = transform.InverseTransformDirection(desiredDir);
            float speedGoal = config.ComputeLockOnTargetSpeed(localDir.z, allowLockRun) * lockSpeedMul * Mathf.Max(0.35f, inputMag);

            if (state.SpeedMeter > speedGoal + 0.05f)
            {
                state.SpeedMeter = CharacterLocomotionState.Damp(state.SpeedMeter, speedGoal, config.lockDecel * lockAccelMul, dt);
            }
            else if (allowLockRun)
            {
                state.SpeedMeter = CharacterLocomotionState.Damp(state.SpeedMeter, speedGoal, config.lockRunAccel * lockAccelMul, dt);
            }
            else
            {
                state.SpeedMeter = CharacterLocomotionState.Damp(state.SpeedMeter, speedGoal, 14.0f * lockAccelMul, dt);
            }

            float targetGaitLevel = allowLockRun ? 1f : 0f;
            state.GaitLevel = CharacterLocomotionState.Damp(state.GaitLevel, targetGaitLevel, 10f, dt);
            state.GaitMix = Mathf.Clamp01(state.GaitLevel * 0.5f);
            state.GaitTier = state.GaitLevel >= 0.5f ? LocomotionGaitTier.Run : LocomotionGaitTier.Jog;
            state.Sprint = 0f;
            state.SprintMul = Mathf.Clamp(state.SpeedMeter / lockJogRef, 0.75f, 1.45f);
            state.WasSprinting = false;

            // Direct 1:1 strafe movement without curved arc steering or 180 reversal lag
            state.MoveDir = desiredDir;
            state.PathOmega = 0f;
            state.ArcSteering = false;
            MoveRootHorizontal(state.MoveDir * (state.SpeedMeter * dt));
            state.Pace = CharacterLocomotionState.Damp(state.Pace, inputMag, 12f, dt);

            if (state.Stopping && (state.StopHoldSprint || stopNorm >= config.stopInputUnlock))
            {
                stopLoco.CancelToMove(rigController);
            }

            state.MoveSinceStopCancel += dt;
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
                if (!recentMoveGap && state.Walk < 0.25f && !state.Stopping && !state.Turning180 && animDriver.HasClip(CharacterClipId.Jog))
                {
                    poseInertia.ReadLiveMatchQuats(rigController, tempMatchQuats);
                    float matchJog = poseInertia.MatchClipPhase(animationLibrary, CharacterClipId.Jog, tempMatchQuats);
                    strideClock.SyncStridesFrom(LocomotionGaitTier.Jog, matchJog);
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

            CombatStanceCapabilities caps = state.ActiveCapabilities;
            float effJogSpeed = config.jogSpeed * caps.walkSpeedMultiplier;
            float effRunSpeed = caps.canRun ? (config.runSpeed * caps.runSpeedMultiplier) : effJogSpeed;
            float effSprintSpeed = caps.canEvolvedSprint ? config.sprintSpeed : effRunSpeed;
            float accelMul = caps.accelerationMultiplier;
            bool allowRun = isSprint && caps.canRun;

            if (!state.WasMoving && state.SpeedMeter < effJogSpeed * 0.45f)
            {
                state.SpeedMeter = effJogSpeed * 0.45f;
            }

            if (state.JumpLandGraceT > 0f)
            {
                state.JumpLandGraceT = Mathf.Max(0f, state.JumpLandGraceT - dt);
            }

            if (state.Turn180RecoveryT > 0f)
            {
                state.Turn180RecoveryT = Mathf.Max(0f, state.Turn180RecoveryT - dt);
                if (!allowRun || state.SpeedMeter >= effRunSpeed * 0.9f) state.Turn180RecoveryT = 0f;
            }

            // Original gait evolution: Jog -> Run -> Evolved Sprint after 0.65s continuous hold-SHIFT near run top.
            // Strictly gated on ActiveCapabilities.canEvolvedSprint so Armed discipline remains grounded & deliberate.
            if (!caps.canEvolvedSprint)
            {
                state.RunEvolveT = 0f;
                state.GaitEvolved = false;
                state.EvolvedGraceT = 0f;
                state.SprintHold = false;
                state.DodgeDriveSprintActive = false;
            }
            else
            {
                bool atRunTop = state.SpeedMeter >= effRunSpeed * 0.95f;
                if (allowRun && atRunTop)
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
                else if (!allowRun)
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
                    if (state.SpeedMeter < effRunSpeed * 0.85f)
                    {
                        state.GaitEvolved = false;
                        state.EvolvedGraceT = 0f;
                    }
                }
            }

            float speedGoal = allowRun ? (state.GaitEvolved ? effSprintSpeed : effRunSpeed) : effJogSpeed;
            if (allowRun)
            {
                float accel = (state.GaitEvolved ? config.sprintAccel : config.runAccel) * accelMul;
                state.SpeedMeter = CharacterLocomotionState.Damp(state.SpeedMeter, speedGoal, accel, dt);
            }
            else if (state.SpeedMeter > effJogSpeed)
            {
                state.SpeedMeter = CharacterLocomotionState.Damp(state.SpeedMeter, effJogSpeed, 4.2f * accelMul, dt);
            }
            else
            {
                state.SpeedMeter = CharacterLocomotionState.Damp(state.SpeedMeter, effJogSpeed, 16.0f * accelMul, dt);
            }

            float sprintProgress = caps.canEvolvedSprint
                ? Mathf.Clamp01((state.SpeedMeter - config.jogSpeed) / Mathf.Max(0.001f, config.sprintSpeed - config.jogSpeed))
                : 0f;
            state.Sprint = sprintProgress;
            if (state.SprintHold)
            {
                if (allowRun && state.GaitEvolved && sprintProgress < 0.95f) state.Sprint = 1f;
                else if (!(allowRun && state.GaitEvolved)) state.SprintHold = false;
            }

            state.SprintMul = Mathf.Max(1f, state.SpeedMeter / Mathf.Max(0.1f, effJogSpeed));
            state.WasSprinting = caps.canEvolvedSprint && state.GaitEvolved && state.SpeedMeter >= config.stopThreshold;

            float curFaceYaw = CharacterLocomotionState.WrapYawRad(transform.eulerAngles.y * Mathf.Deg2Rad);
            float travelYaw = direction.StepSteering(input, dt, recentMoveGap, dirIntent, curFaceYaw);
            MoveRootHorizontal(state.MoveDir * (state.SpeedMeter * dt));
            state.YawRad = travelYaw;
            state.Pace = CharacterLocomotionState.Damp(state.Pace, Mathf.Clamp01(input.magnitude), 10f, dt);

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
            if (!state.SprintIntentActive)
            {
                state.DodgeDriveSprintActive = false;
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
                // Keep Dodge-Drive sprint alive across brief (<90ms) WASD key-transfer & 180-reversal gaps.
                state.RunEvolveT = Mathf.Max(0f, state.RunEvolveT - dt * 1.5f);
                if (state.Turn180RecoveryT > 0f) state.Turn180RecoveryT = Mathf.Max(0f, state.Turn180RecoveryT - dt);
            }
            else
            {
                // Stopping movement cleanly terminates Dodge-Drive sprint.
                state.DodgeDriveSprintActive = false;
                state.RunEvolveT = 0f;
                state.GaitEvolved = false;
                state.EvolvedGraceT = 0f;
                if (state.NoInputT > config.turn180ReverseGrace) state.Turn180RecoveryT = 0f;
                else if (state.Turn180RecoveryT > 0f) state.Turn180RecoveryT = Mathf.Max(0f, state.Turn180RecoveryT - dt);
            }

            state.PathOmega = 0f;
            state.Pace = CharacterLocomotionState.Damp(state.Pace, 0f, 10f, dt);
            if (!state.Stopping)
            {
                bool inTransferWindow = state.NoInputT < 0.085f;
                state.SpeedMeter = CharacterLocomotionState.Damp(state.SpeedMeter, 0f, inTransferWindow ? 3.2f : 15.0f, dt);
                if (state.SpeedMeter < 0.01f) state.SpeedMeter = 0f;
                if (!state.Turning180 && !state.Jumping && !state.Rolling && !hasLockTarget &&
                    state.SpeedMeter > 0.18f && state.MoveDir.sqrMagnitude > 0.001f)
                {
                    float carryScale = inTransferWindow ? 0.85f : 0.52f;
                    MoveRootHorizontal(state.MoveDir * (state.SpeedMeter * dt * carryScale));
                }

                state.Sprint = (hasLockTarget || !state.ActiveCapabilities.canEvolvedSprint)
                    ? 0f
                    : Mathf.Clamp01((state.SpeedMeter - config.jogSpeed) / Mathf.Max(0.001f, config.sprintSpeed - config.jogSpeed));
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

            CombatStanceCapabilities caps = state.ActiveCapabilities;
            if (caps.canVault &&
                ledgeVaultLoco.TryAttach(rigController, transform, footDustVfx, approachDir, fromJump, fromFall, fromGround))
            {
                return true;
            }

            if (caps.canLedgeHang &&
                ledgeHangLoco.TryAttach(rigController, transform, footDustVfx, approachDir, fromJump, fromFall, fromGround))
            {
                return true;
            }

            if (caps.canClimb &&
                config.enableClimbing &&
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
            if (state.Jumping || state.IsInTraversal || state.Attacking || state.CounterAttacking || state.RollAirCorkscrew || state.RollAirEvade) return;

            if (state.Falling)
            {
                float prevY = transform.position.y;
                float dy = CharacterGravityPhysics.IntegrateVertical(state.VelY, config.fallGravity, config.terminalVel, dt, out float nextVy);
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
                        footDustVfx.SpawnBurst(transform.position, DustBurstKind.AirWisp, state.MoveDir, 0.7f);
                    }
                }

                hasFloor = ProbeFloor(transform.position, out floor);
                lastFloorY = floor;

                if (state.CounterLandingPending)
                {
                    state.CounterLandingCarryVel = new Vector3(state.AirVel.x, 0f, state.AirVel.z);
                    state.CounterLandingPeakY = Mathf.Max(state.CounterLandingPeakY, transform.position.y);
                    MoveLandingController.UpdateCounterLandingPreWindow(state, config, transform.position.y, floor);
                }

                if (gravityPhysics.ShouldRescueFromVoid(transform.position.y, hasFloor))
                {
                    DevLog.Action("Gravity", "VoidRescue", $"fromY={transform.position.y:F2} fall=True");
                    TeleportTo(gravityPhysics.LastSafeGroundPos, gravityPhysics.LastSafeGroundYawDeg);
                    return;
                }

                if (CharacterGravityPhysics.HasTouchedFloor(prevY, transform.position.y, state.VelY, hasFloor, floor))
                {
                    float impactVy = Mathf.Abs(state.VelY);
                    float netDrop = Mathf.Max(0f, state.FallStartY - floor);
                    float fallDist = Mathf.Max(0f, state.FallPeakY - floor);
                    SetRootY(floor);
                    fallAirWispTimer = 0f;

                    bool handledImpact;
                    if (state.CounterLandingPending)
                    {
                        Vector3 carryVel = state.AirVel.sqrMagnitude > 0.04f
                            ? new Vector3(state.AirVel.x, 0f, state.AirVel.z)
                            : state.CounterLandingCarryVel;
                        handledImpact = landingLoco.StartCounterLanding(
                            rigController,
                            transform,
                            cameraImpulse,
                            footDustVfx,
                            impactVy,
                            carryVel,
                            liveInput);
                    }
                    else
                    {
                        float touchSpeed = Mathf.Max(
                            state.FallEntrySpeed,
                            new Vector2(state.AirVel.x, state.AirVel.z).magnitude,
                            state.SpeedMeter);
                        handledImpact = landingLoco.TryStartImpact(
                            rigController,
                            transform,
                            cameraImpulse,
                            footDustVfx,
                            impactVy,
                            netDrop,
                            fallDist,
                            state.MoveDir,
                            touchSpeed,
                            state.FallFromGait,
                            state.FallMirror,
                            liveInput);
                    }

                    if (!handledImpact)
                    {
                        state.LandingTier = LandingTier.Normal;
                        state.VelY = 0f;
                        state.Falling = false;
                        state.Airborne = false;
                        state.FallTimer = 0f;
                        state.AirVel = Vector3.zero;

                        bool hasLive = liveInput.sqrMagnitude > 0.0001f;
                        if (!hasLockTarget && hasLive && state.SprintIntentActive && state.FallFromGait >= 2 && state.ActiveCapabilities.canEvolvedSprint)
                        {
                            state.GaitEvolved = true;
                            state.EvolvedGraceT = 0.25f;
                            state.JumpLandGraceT = 0.25f;
                            state.GaitLevel = 2f;
                            state.GaitTier = LocomotionGaitTier.Sprint;
                            state.GaitSprint = true;
                            state.GaitMix = 1f;
                            state.RunEvolveT = config.sprintEvolveTime;
                            state.SpeedMeter = Mathf.Max(state.SpeedMeter, state.FallEntrySpeed * 0.9f, config.runSpeed * 0.92f);
                        }
                        else if (hasLive && state.SprintIntentActive && state.FallFromGait >= 1 && state.ActiveCapabilities.canRun)
                        {
                            state.GaitEvolved = false;
                            state.RunEvolveT = 0f;
                            state.EvolvedGraceT = 0f;
                            state.GaitLevel = hasLockTarget ? 1f : Mathf.Max(state.GaitLevel, 1f);
                            state.GaitTier = LocomotionGaitTier.Run;
                            state.GaitSprint = false;
                            state.GaitMix = 0.5f;
                            state.JumpLandGraceT = 0.2f;
                            float minRunSpeed = hasLockTarget
                                ? config.lockJogSpeed * state.ActiveCapabilities.lockMoveSpeedMultiplier * 1.15f
                                : config.jogSpeed * state.ActiveCapabilities.walkSpeedMultiplier * 1.15f;
                            float maxRunSpeed = hasLockTarget
                                ? config.lockRunSpeed * state.ActiveCapabilities.lockMoveSpeedMultiplier
                                : config.runSpeed * state.ActiveCapabilities.runSpeedMultiplier;
                            state.SpeedMeter = Mathf.Min(Mathf.Max(state.SpeedMeter, minRunSpeed), maxRunSpeed);
                        }
                        else if (!hasLive)
                        {
                            state.DodgeDriveSprintActive = false;
                        }

                        float cushionAmp = Mathf.Clamp(impactVy / 12.5f, 0.45f, 1.15f);
                        state.LandCushionVel = Mathf.Min(state.LandCushionVel, -0.78f * cushionAmp);
                        cameraImpulse?.AddVerticalImpact(0.042f * cushionAmp);
                        rigController?.CloakPhysics?.AddCloakGust(0.22f * cushionAmp);

                        if (footDustVfx != null)
                        {
                            float landInt = Mathf.Clamp(impactVy / 11f, 0.70f, 1.45f);
                            footDustVfx.SpawnBurst(transform.position, DustBurstKind.Land, state.MoveDir, landInt);
                        }

                        poseInertia.CaptureLive(rigController);
                        poseInertia.Play("jump-out", 0.14f);
                    }
                }
            }
            else if (!hasFloor || transform.position.y > floor + config.ledgeDropThreshold)
            {
                if (state.HardLanding || state.MediumLanding)
                {
                    state.HardLanding = false;
                    state.HardLandIsRoll = false;
                    state.HardLandWeight = 0f;
                    state.HardLandTimer = 0f;
                    state.HardLandRollDist = 0f;
                    state.MediumLanding = false;
                    state.MediumLandWeight = 0f;
                    state.MediumLandTimer = 0f;
                    state.MedLandSlideVel = Vector3.zero;
                }
                fallAirWispTimer = 0f;
                gravityPhysics.BeginFreeFall(transform.position);

                bool fastDrop = state.GaitLevel >= 0.5f || state.GaitEvolved || state.SpeedMeter >= config.RunGaitEnter;
                string lead = stopLoco.LiveLeadFoot(rigController, transform);
                // Measured fall-run.json f0 is Left-lead; fall-idle.json f0 is Right-lead.
                state.FallMirror = fastDrop ? (lead != "L") : (lead != "R");
                state.FallFastMix = fastDrop ? 1f : 0f;

                CharacterClipId fallId = fastDrop
                    ? (state.FallMirror && animDriver.HasClip(CharacterClipId.FallRunMirror) ? CharacterClipId.FallRunMirror : CharacterClipId.FallRun)
                    : (state.FallMirror && animDriver.HasClip(CharacterClipId.FallIdleMirror) ? CharacterClipId.FallIdleMirror : CharacterClipId.FallIdle);
                poseInertia.ReadLiveMatchQuats(rigController, tempMatchQuats);
                float phase = poseInertia.MatchClipPhase(animationLibrary, fallId, tempMatchQuats);
                state.FallTime = phase * animDriver.GetClipDuration(fallId, 0.8f);
            }
            else
            {
                float targetY = !moving ? floor : CharacterLocomotionState.Damp(transform.position.y, floor, 18f, dt);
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
            float curYaw = CharacterLocomotionState.WrapYawRad(transform.eulerAngles.y * Mathf.Deg2Rad);

            if (hasLockTarget && !activeSpecial && !stopStagger)
            {
                float dx = targetFocus.x - transform.position.x;
                float dz = targetFocus.z - transform.position.z;
                if (dx * dx + dz * dz > 0.0001f)
                {
                    float targetYaw = Mathf.Atan2(dx, dz);
                    float delta = CharacterLocomotionState.WrapYawRad(targetYaw - curYaw);
                    if (Mathf.Abs(delta) > Mathf.PI - 0.001f)
                    {
                        delta = (delta < 0f ? -1f : 1f) * (Mathf.PI - 0.001f);
                    }
                    float turnStep = 720f * state.ActiveCapabilities.defensiveResponsivenessMultiplier * Mathf.Deg2Rad * dt;
                    curYaw = Mathf.Abs(delta) <= turnStep
                        ? targetYaw
                        : CharacterLocomotionState.WrapYawRad(curYaw + Mathf.Sign(delta) * turnStep);
                    transform.rotation = Quaternion.Euler(0f, curYaw * Mathf.Rad2Deg, 0f);
                }
                state.YawRad = curYaw;
            }

            float arcRunBlend = Mathf.Clamp01((state.SpeedMeter - (config.jogSpeed + config.runGaitEnterOffset * 0.5f)) / Mathf.Max(0.1f, config.sprintSpeed - config.jogSpeed));

            float twistGoal = 0f;
            if (moving && arcRunBlend > 0.01f && !hasLockTarget && !state.Turning180 && !activeSpecial && input.sqrMagnitude > 0.0001f)
            {
                float intentYaw = Mathf.Atan2(input.x, input.z);
                float faceToTravel = CharacterLocomotionState.WrapYawRad(state.YawRad - curYaw);
                float travelToIntent = CharacterLocomotionState.WrapYawRad(intentYaw - state.YawRad);
                float signedIntent = Mathf.Abs(state.PathOmega) > 0.1f
                    ? Mathf.Sign(state.PathOmega) * Mathf.Abs(travelToIntent)
                    : travelToIntent;
                float sprintAmt = Mathf.Clamp01(state.Sprint);
                twistGoal = Mathf.Clamp((faceToTravel + signedIntent) * Mathf.Lerp(0.4f, 0.85f, sprintAmt) * arcRunBlend, -0.7f, 0.7f);
            }
            state.ChestTwist = CharacterLocomotionState.Damp(state.ChestTwist, twistGoal, moving ? 26f : 18f, dt);

            if (!hasLockTarget)
            {
                bool exitFacingLock = state.Turning180 || state.IsLedgePushingOff || state.Rolling || state.Dodging || state.Attacking || landingLoco.IsActive ||
                                      (poseInertia.Active && poseInertia.Kind == "out");
                if (exitFacingLock)
                {
                    float lockedYaw = CharacterLocomotionState.WrapYawRad(state.YawRad);
                    transform.rotation = Quaternion.Euler(0f, lockedYaw * Mathf.Rad2Deg, 0f);
                }
                else
                {
                    float turn = CharacterLocomotionState.WrapYawRad(state.YawRad - curYaw);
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
                            faceRate = state.JumpVariant == JumpVariant.Idle
                                ? 8.5f
                                : (state.JumpVariant == JumpVariant.Walk ? 7.2f : 6.0f);
                        }
                        else
                        {
                            faceRate = state.JumpVariant == JumpVariant.Idle
                                ? 14.0f
                                : (state.JumpVariant == JumpVariant.Walk ? 12.5f : 11.0f);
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

                    if (!state.IsInTraversal && !state.Jumping && !state.Falling)
                    {
                        faceRate *= state.ActiveCapabilities.turnResponsivenessMultiplier;
                    }

                    float nextYaw = CharacterLocomotionState.WrapYawRad(curYaw + turn * Mathf.Min(1f, dt * faceRate));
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
            state.Bank = CharacterLocomotionState.Damp(state.Bank, targetBank, bankDamp, dt);
            state.TurnLead = CharacterLocomotionState.Damp(state.TurnLead, targetLead, moving ? 12f : 16f, dt);
        }

        private void StepFreeRoamMixer(float dt, bool moving, bool isSprint)
        {
            ResetLockOnMixerState();

            if (state.Stopping) state.StopWeight = 1f;
            else if (state.StopWeight > 0f) state.StopWeight = CharacterLocomotionState.Damp(state.StopWeight, 0f, 24f, dt);
            if (!state.Stopping && state.StopWeight < 0.005f) state.StopWeight = 0f;

            bool inTurnBody = state.Turning180;
            bool turnBridge = poseInertia.Active && (poseInertia.Kind == "in" || poseInertia.Kind == "out");
            state.Turn180Weight = inTurnBody ? 1f : 0f;
            if (!inTurnBody && !(poseInertia.Active && poseInertia.Kind == "out")) state.Turn180Timer = 0f;

            if (state.Jumping) state.JumpWeight = 1f;
            else if (state.JumpWeight > 0f) state.JumpWeight = CharacterLocomotionState.Damp(state.JumpWeight, 0f, 24f, dt);
            if (!state.Jumping && state.JumpWeight < 0.005f) state.JumpWeight = 0f;

            bool fallLoopWant = state.Falling || (state.Jumping && state.JumpFalling);
            if (fallLoopWant) state.FallWeight = CharacterLocomotionState.Damp(state.FallWeight, 1f, 14f, dt);
            else if (state.FallWeight > 0f) state.FallWeight = CharacterLocomotionState.Damp(state.FallWeight, 0f, 24f, dt);
            if (!fallLoopWant && state.FallWeight < 0.005f) state.FallWeight = 0f;

            if (state.Rolling) state.RollWeight = 1f;
            else if (state.RollWeight > 0f) state.RollWeight = CharacterLocomotionState.Damp(state.RollWeight, 0f, 24f, dt);
            if (!state.Rolling && state.RollWeight < 0.005f) state.RollWeight = 0f;

            if (state.Dodging) state.DodgeWeight = 1f;
            else if (state.DodgeWeight > 0f) state.DodgeWeight = CharacterLocomotionState.Damp(state.DodgeWeight, 0f, 24f, dt);
            if (!state.Dodging && state.DodgeWeight < 0.005f) state.DodgeWeight = 0f;

            if (state.Attacking) state.AttackWeight = 1f;
            else if (state.AttackWeight > 0f) state.AttackWeight = CharacterLocomotionState.Damp(state.AttackWeight, 0f, 24f, dt);
            if (!state.Attacking && state.AttackWeight < 0.005f) state.AttackWeight = 0f;

            if (state.CounterAttacking) state.CounterWeight = 1f;
            else if (state.CounterWeight > 0f) state.CounterWeight = CharacterLocomotionState.Damp(state.CounterWeight, 0f, 24f, dt);
            if (!state.CounterAttacking && state.CounterWeight < 0.005f) state.CounterWeight = 0f;

            if (state.HardLanding) state.HardLandWeight = 1f;
            else if (state.HardLandWeight > 0f) state.HardLandWeight = CharacterLocomotionState.Damp(state.HardLandWeight, 0f, 24f, dt);
            if (!state.HardLanding && state.HardLandWeight < 0.005f) state.HardLandWeight = 0f;

            if (state.MediumLanding) state.MediumLandWeight = 1f;
            else if (state.MediumLandWeight > 0f) state.MediumLandWeight = CharacterLocomotionState.Damp(state.MediumLandWeight, 0f, 24f, dt);
            if (!state.MediumLanding && state.MediumLandWeight < 0.005f) state.MediumLandWeight = 0f;

            if (state.LedgeHanging) state.LedgeHangWeight = 1f;
            else if (state.LedgeHangWeight > 0f) state.LedgeHangWeight = CharacterLocomotionState.Damp(state.LedgeHangWeight, 0f, 24f, dt);
            if (!state.LedgeHanging && state.LedgeHangWeight < 0.005f) state.LedgeHangWeight = 0f;

            if (state.Vaulting) state.VaultWeight = 1f;
            else if (state.VaultWeight > 0f) state.VaultWeight = CharacterLocomotionState.Damp(state.VaultWeight, 0f, 24f, dt);
            if (!state.Vaulting && state.VaultWeight < 0.005f) state.VaultWeight = 0f;

            if (state.Climbing) state.ClimbWeight = 1f;
            else if (state.ClimbWeight > 0f) state.ClimbWeight = CharacterLocomotionState.Damp(state.ClimbWeight, 0f, 24f, dt);
            if (!state.Climbing && state.ClimbWeight < 0.005f) state.ClimbWeight = 0f;

            bool allowEvolved = state.ActiveCapabilities.canEvolvedSprint;
            bool inSpecialMove = state.IsInSpecialMove;
            bool holdSprintInStop = state.Stopping && state.StopHoldSprint;
            bool sprintKeyed = state.ActiveCapabilities.canRun && (isSprint || state.SprintHold || (holdSprintInStop && state.SprintIntentActive));

            float wantLevel = 0f;
            if ((moving || holdSprintInStop) && (!state.Stopping || holdSprintInStop) && !inTurnBody && !inSpecialMove)
            {
                if (sprintKeyed)
                {
                    if (allowEvolved && state.GaitEvolved) wantLevel = 2f;
                    else if (state.SpeedMeter >= config.RunGaitEnter || (!allowEvolved && state.SpeedMeter >= config.jogSpeed * state.ActiveCapabilities.walkSpeedMultiplier * 1.08f) || state.Turn180RecoveryT > 0f) wantLevel = 1f;
                }
                else if (allowEvolved && state.GaitLevel >= 1.5f && state.SpeedMeter > config.Turn180GaitExitSpeed)
                {
                    wantLevel = 2f;
                }
                else if (state.GaitLevel >= 0.85f && state.SpeedMeter > config.jogSpeed * state.ActiveCapabilities.walkSpeedMultiplier * 1.02f)
                {
                    wantLevel = 1f;
                }
            }
            if (!moving && !state.Stopping && !inSpecialMove)
            {
                wantLevel = state.Walk > 0.06f ? state.GaitLevel : 0f;
            }
            if (!allowEvolved)
            {
                if (wantLevel > 1f) wantLevel = 1f;
                state.GaitEvolved = false;
                state.RunEvolveT = 0f;
            }
            else if (!inSpecialMove && !sprintKeyed && !isSprint && state.EvolvedGraceT <= 0f)
            {
                state.GaitEvolved = false;
                state.RunEvolveT = 0f;
            }

            state.GaitSprint = inSpecialMove ? state.GaitSprint : (allowEvolved && (wantLevel >= 2f || state.GaitEvolved));
            float gaitTarget = (turnBridge || inSpecialMove) ? state.GaitLevel : wantLevel;
            float levelRate = 1f / Mathf.Max(0.05f, config.turn180GaitBlend);
            if (gaitTarget > state.GaitLevel) state.GaitLevel = Mathf.Min(gaitTarget, state.GaitLevel + dt * levelRate);
            else if (gaitTarget < state.GaitLevel) state.GaitLevel = Mathf.Max(gaitTarget, state.GaitLevel - dt * levelRate);

            state.GaitMix = Mathf.Clamp01(state.GaitLevel * 0.5f);
            state.GaitTier = state.GaitLevel >= 1.5f
                ? LocomotionGaitTier.Sprint
                : (state.GaitLevel >= 0.5f ? LocomotionGaitTier.Run : LocomotionGaitTier.Jog);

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
            float effFallW = (animDriver.HasClip(CharacterClipId.FallIdle) || animDriver.HasClip(CharacterClipId.FallRun)) ? state.FallWeight : 0f;
            float effJumpW = state.JumpWeight * (1f - effFallW);
            float effRollW = state.RollWeight;
            float effDodgeW = state.DodgeWeight;
            float effAttackW = state.AttackWeight;
            float effCounterW = state.CounterWeight;
            float effStuntW = state.StuntWeight;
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
                        Mathf.Max(effRollW, Mathf.Max(effDodgeW, Mathf.Max(Mathf.Max(effAttackW, effCounterW), Mathf.Max(effStuntW, Mathf.Max(effHardLandW, Mathf.Max(effMedLandW, effTraversalW)))))))));
            float gaitWeight = state.Walk * (1f - motionSuppress);
            bool liveGait = (!state.Stopping || holdSprintInStop) && !inSpecialMove;

            float sprintDur = animDriver.GetClipDuration(CharacterClipId.Sprint, 0.4833f);
            float runDur = animDriver.GetClipDuration(CharacterClipId.Run, 0.9667f);
            float jogDur = animDriver.GetClipDuration(CharacterClipId.Jog, 0.7f);
            float sprintPaceMul = Mathf.Max(0.85f, state.SpeedMeter / Mathf.Max(0.001f, config.sprintSpeed));
            float runPaceMul = Mathf.Max(0.85f, state.SpeedMeter / Mathf.Max(0.001f, config.runSpeed));
            float sprintFreq = (config.sprintAnimScale / sprintDur) * sprintPaceMul;
            float runFreq = (config.runAnimScale / runDur) * runPaceMul;
            float jogFreq = config.jogAnimScale / jogDur;
            float masterFreq = gaitJogW * jogFreq + gaitRunW * runFreq + gaitSprintW * sprintFreq;

            strideClock.Advance(dt, moving, state.SpeedMeter, config.jogSpeed, state.Pace, masterFreq, inTurnBody);

            animDriver.ZeroAllWeights();

            // Idle
            float idleDur = animDriver.GetClipDuration(CharacterClipId.Idle, 3.6f);
            idleTime = (idleTime + dt) % idleDur;
            float idleW = Mathf.Max(0f, 1f - Mathf.Max(state.Walk, motionSuppress));
            lastIdleClipWeight = idleW;
            animDriver.SetClip(CharacterClipId.Idle, idleW, idleTime, loop: true);

            // Jog / Run / Sprint
            float sprintW = liveGait ? gaitWeight * gaitSprintW : 0f;
            lastSprintClipWeight = sprintW;
            animDriver.SetClip(CharacterClipId.Jog, liveGait ? gaitWeight * gaitJogW : 0f, state.JogAnimPhase * jogDur, loop: true);
            animDriver.SetClip(CharacterClipId.Run, liveGait ? gaitWeight * gaitRunW : 0f, state.RunAnimPhase * runDur, loop: true);
            animDriver.SetClip(CharacterClipId.Sprint, sprintW, state.SprintAnimPhase * sprintDur, loop: true);

            // Sprint Stop
            if (effStopW > 0.001f)
            {
                CharacterClipId stopId = state.StopMirror && animDriver.HasClip(CharacterClipId.StopMirror)
                    ? CharacterClipId.StopMirror
                    : CharacterClipId.Stop;
                float stopClipDur = animDriver.GetClipDuration(stopId, 0.65f);
                float stopNorm = Mathf.Clamp01(state.StopTimer / Mathf.Max(1e-4f, state.StopDur));
                animDriver.SetClip(stopId, effStopW, stopNorm * stopClipDur, loop: false);
            }

            // 180 Stagger Turn
            if (effTurn180W > 0.001f)
            {
                float tDur = animDriver.GetClipDuration(CharacterClipId.Turn180, 0.6667f);
                float tNorm = Mathf.Clamp01(state.Turn180Timer / Mathf.Max(1e-4f, state.Turn180Dur));
                animDriver.SetClip(CharacterClipId.Turn180, effTurn180W, tNorm * tDur, loop: false);
            }

            // Jump (active variant + mirror)
            if (effJumpW > 0.001f)
            {
                CharacterClipId jId = jumpLoco.ActiveClipId();
                float jClipDur = animDriver.GetClipDuration(jId, 1.2667f);
                float jNorm = state.JumpDur > 1e-4f ? Mathf.Clamp01(state.JumpTimer / state.JumpDur) : 1f;
                animDriver.SetClip(jId, effJumpW, jumpLoco.ClipTime(jNorm, jClipDur), loop: false);
            }

            // Fall loop (FallIdle / FallRun + mirror)
            if (effFallW > 0.005f)
            {
                float wantFastFall = (
                    state.Jumping
                        ? (state.JumpFromGait >= 1 || state.JumpVariant == JumpVariant.Run || state.JumpVariant == JumpVariant.Big || state.SpeedMeter >= config.RunGaitEnter)
                        : (state.FallFromGait >= 1 || state.GaitLevel >= 0.5f || state.GaitEvolved || state.SpeedMeter >= config.RunGaitEnter)
                ) ? 1f : 0f;
                state.FallFastMix = state.FallWeight < 0.05f
                    ? wantFastFall
                    : CharacterLocomotionState.Damp(state.FallFastMix, wantFastFall, 8f, dt);

                float fastMix = animDriver.HasClip(CharacterClipId.FallRun) ? Mathf.Clamp01(state.FallFastMix) : 0f;
                float fallDur = animDriver.GetClipDuration(CharacterClipId.FallIdle, 0.8f);
                state.FallTime = (state.FallTime + dt) % fallDur;

                CharacterClipId fIdle = state.FallMirror && animDriver.HasClip(CharacterClipId.FallIdleMirror) ? CharacterClipId.FallIdleMirror : CharacterClipId.FallIdle;
                CharacterClipId fRun = state.FallMirror && animDriver.HasClip(CharacterClipId.FallRunMirror) ? CharacterClipId.FallRunMirror : CharacterClipId.FallRun;
                animDriver.SetClip(fIdle, effFallW * (1f - fastMix), state.FallTime, loop: true);
                animDriver.SetClip(fRun, effFallW * fastMix, state.FallTime, loop: true);
            }
            else
            {
                state.FallTime = 0f;
            }

            // Forward Roll, Lock-On Twist Flip, Perfect Jump & 3-Phase Spliced Air Corkscrew Drill
            if (effRollW > 0.001f)
            {
                CharacterClipId rId = rollLoco.ActiveClipId();
                float fallbackDur = rId == CharacterClipId.LockAirEvade ? 0.7667f
                    : (rId == CharacterClipId.LockAirCorkscrewStart ? 0.2167f
                    : (rId == CharacterClipId.LockAirCorkscrew ? 0.2000f
                    : (rId == CharacterClipId.LockAirCorkscrewLand ? 0.5667f
                    : (state.RollPerfectJump ? 0.8500f
                    : (state.RollBranchedFlip ? 0.8833f
                    : (state.RollIsPerfectFollowUp ? 1.0500f : 1.1667f))))));
                float rClipDur = animDriver.GetClipDuration(rId, fallbackDur);
                if (rId == CharacterClipId.LockAirCorkscrew)
                {
                    animDriver.SetClip(rId, effRollW, state.RollTimer % Mathf.Max(0.05f, rClipDur), loop: true);
                }
                else
                {
                    float rNorm = state.RollDur > 1e-4f ? Mathf.Clamp01(state.RollTimer / state.RollDur) : 1f;
                    animDriver.SetClip(rId, effRollW, rNorm * rClipDur, loop: false);
                }
            }

            // Lock-On Perfect Duck Dodge (Key.F)
            if (effDodgeW > 0.001f)
            {
                dodgeLoco.ApplyAnimation(animDriver, effDodgeW);
            }

            // Medium Land
            if (effMedLandW > 0.001f)
            {
                CharacterClipId mlId = state.MediumLandMirror && animDriver.HasClip(CharacterClipId.MediumLandMirror)
                    ? CharacterClipId.MediumLandMirror
                    : CharacterClipId.MediumLand;
                float mlDur = animDriver.GetClipDuration(mlId, 0.7f);
                float mlNorm = state.MediumLandDur > 1e-4f ? Mathf.Clamp01(state.MediumLandTimer / state.MediumLandDur) : 1f;
                animDriver.SetClip(mlId, effMedLandW, mlNorm * mlDur, loop: false);
            }

            // Hard Land (directional momentum roll for high falls; falls back to HardLand if Roll clip missing)
            if (effHardLandW > 0.001f)
            {
                CharacterClipId hlId = state.HardLandIsRoll && animDriver.HasClip(CharacterClipId.Roll)
                    ? CharacterClipId.Roll
                    : CharacterClipId.HardLand;
                float hlDur = animDriver.GetClipDuration(hlId, state.HardLandIsRoll ? 1.1667f : 1.2333f);
                float hlNorm = state.HardLandDur > 1e-4f ? Mathf.Clamp01(state.HardLandTimer / state.HardLandDur) : 1f;
                animDriver.SetClip(hlId, effHardLandW, hlNorm * hlDur, loop: false);
            }

            // Decoupled Combat / Attack clip owner
            if (effAttackW > 0.001f)
            {
                attackLoco?.ApplyAnimation(animDriver, effAttackW);
            }

            // Aerial Perfect Counterattack (Directional Side-Slip Flank Catch -> Accelerating Spin -> Timed Whip-Throw OR Grip-Slip Reaction)
            if (effCounterW > 0.001f)
            {
                CharacterClipId cClipId;
                float fallbackDur;
                if (state.CounterSlipped &&
                    (animDriver.HasClip(CharacterClipId.PerfectCounterSlip) || animDriver.HasClip(CharacterClipId.PerfectCounterSlipMirror)))
                {
                    cClipId = (state.CounterMirror && animDriver.HasClip(CharacterClipId.PerfectCounterSlipMirror))
                        ? CharacterClipId.PerfectCounterSlipMirror
                        : CharacterClipId.PerfectCounterSlip;
                    fallbackDur = 0.6500f;
                }
                else
                {
                    cClipId = (state.CounterMirror && animationLibrary != null && animationLibrary.perfectCounterThrowMirror != null)
                        ? CharacterClipId.PerfectCounterThrowMirror
                        : CharacterClipId.PerfectCounterThrow;
                    fallbackDur = 0.9833f;
                }
                float cClipDur = animDriver.GetClipDuration(cClipId, fallbackDur);
                float cNorm = state.CounterDur > 1e-4f ? Mathf.Clamp01(state.CounterTimer / state.CounterDur) : 1f;
                animDriver.SetClip(cClipId, effCounterW, cNorm * cClipDur, loop: false);
            }

            // One-shot Stunt Animation Test (Key.B -> Backflip360)
            if (effStuntW > 0.001f)
            {
                animDriver.SetClip(state.StuntClip, effStuntW, state.StuntTimer, loop: false);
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

        private void HandleAttackImpact(Vector3 worldImpactPos, Vector3 kickDir)
        {
            OnAttackImpact?.Invoke(worldImpactPos, kickDir);
        }

        private void HandleAttackConfirmedHit(ConfirmedCombatHit hit)
        {
            OnAttackConfirmedHit?.Invoke(hit);
        }

        private void HandleAttackMissed(CharacterClipId clipId)
        {
            OnAttackMissed?.Invoke(clipId);
        }

        private void HandlePerfectDodgeConfirmed(PerfectDodgeEvent evt)
        {
            if (evt.IsAerial)
            {
                StylizedWindRibbons.Active?.NotifyPerfectDodge(
                    evt.OriginPosition,
                    evt.DodgeDirection,
                    evt.IsDirectional,
                    evt.ActivatedDodgeDrive ? 1.15f : 1.0f,
                    isAerial: true);
            }
            perfectDodgeVfx?.HandlePerfectDodge(evt);
            OnPerfectDodgeConfirmed?.Invoke(evt);
        }

        private bool TryStartStuntClip(CharacterClipId clipId)
        {
            if (animDriver == null || !animDriver.HasClip(clipId))
            {
                DevLog.Warn("Locomotion", $"TestBackflip360 unavailable (clip {clipId} not imported yet).");
                return false;
            }

            if (state.IsInSpecialMove || state.Airborne || state.Falling)
            {
                return false;
            }

            poseInertia?.CaptureLive(rigController);
            poseInertia?.Play("stunt-in", 0.08f);

            state.Stopping = false;
            state.StopWeight = 0f;
            state.Turning180 = false;
            state.Turn180Weight = 0f;
            state.SpeedMeter = 0f;
            state.Walk = 0f;
            state.DodgeDriveSprintActive = false;
            state.GaitEvolved = false;
            state.RunEvolveT = 0f;

            state.StuntPlaying = true;
            state.StuntClip = clipId;
            state.StuntTimer = 0f;
            state.StuntDur = animDriver.GetClipDuration(clipId, 1.8333f);
            state.StuntWeight = 1f;
            state.StuntTakeoffFxFired = false;
            state.StuntLandFxFired = false;

            DevLog.Action("Locomotion", "TestBackflip360", $"dur={state.StuntDur:F3}s");
            return true;
        }

        private bool StepStuntClip(float dt)
        {
            state.StuntTimer += dt;
            state.StuntWeight = 1f;
            state.SpeedMeter = 0f;

            if (state.StuntClip == CharacterClipId.Backflip360)
            {
                // Authored takeoff at f20 (~0.667s) and deep cat landing at f45 (~1.500s) @ 30fps
                if (!state.StuntTakeoffFxFired && state.StuntTimer >= 20f / 30f)
                {
                    state.StuntTakeoffFxFired = true;
                    footDustVfx?.SpawnBurst(transform.position, DustBurstKind.Takeoff, -transform.forward, 0.9f);
                }

                if (!state.StuntLandFxFired && state.StuntTimer >= 45f / 30f)
                {
                    state.StuntLandFxFired = true;
                    footDustVfx?.SpawnBurst(transform.position, DustBurstKind.Land, transform.forward, 1.15f);
                    cameraImpulse?.AddVerticalImpact(0.085f);
                }
            }

            if (state.StuntTimer >= state.StuntDur)
            {
                poseInertia?.CaptureLive(rigController);
                poseInertia?.Play("stunt-out", 0.12f);
                state.StuntPlaying = false;
                state.StuntTimer = 0f;
                state.StuntWeight = 0f;
                state.StuntTakeoffFxFired = false;
                state.StuntLandFxFired = false;
                return false;
            }

            return true;
        }

        private void StepLockOnMixer(float dt, Vector3 worldInput, bool isSprint)
        {
            lastSprintClipWeight = 0f;
            Vector3 localDir = transform.InverseTransformDirection(worldInput);
            localDir.y = 0f;
            float localMagSq = localDir.x * localDir.x + localDir.z * localDir.z;
            bool lockMoving = localMagSq > 0.001f;

            float localX = 0f;
            float localZ = 0f;
            if (lockMoving)
            {
                float invMag = 1f / Mathf.Sqrt(localMagSq);
                localX = localDir.x * invMag;
                localZ = localDir.z * invMag;
            }

            // Smooth Jog <-> Run tier blend coupled to Shift + live lock-on speed (never evolves)
            float lockJogRef = Mathf.Max(0.5f, config.lockJogSpeed);
            float lockRunRef = Mathf.Max(lockJogRef + 0.5f, config.lockRunSpeed);
            float wantRun = (isSprint || state.SpeedMeter >= Mathf.Lerp(lockJogRef, lockRunRef, 0.45f))
                ? Mathf.InverseLerp(lockJogRef * 1.04f, lockRunRef * 0.85f, state.SpeedMeter)
                : 0f;
            if (isSprint && lockMoving) wantRun = Mathf.Max(wantRun, 0.85f);
            lockRunBlend = CharacterLocomotionState.Damp(lockRunBlend, Mathf.Clamp01(wantRun), 12f, dt);

            // 8-sector weights computed directly from live input (NO polar lockAngle arc sweep across intermediate clips!)
            // Sectors: 0=F, 1=FR, 2=R, 3=BR, 4=B, 5=BL, 6=L, 7=FL
            float[] targetW = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
            if (lockMoving)
            {
                float ang = Mathf.Atan2(localX, localZ); // [-PI, PI], 0=F, +PI/2=R, +-PI=B, -PI/2=L
                float sectorF = ((ang / (Mathf.PI * 0.25f)) + 8f) % 8f;
                int s0 = Mathf.FloorToInt(sectorF) % 8;
                int s1 = (s0 + 1) % 8;
                float frac = sectorF - Mathf.Floor(sectorF);
                targetW[s0] = 1f - frac;
                targetW[s1] = frac;
            }

            float prevPosed = 0f;
            for (int k = 0; k < 8; k++) prevPosed += lockSectorWeights[k];

            bool startingFromRest = lockMoving && (!lockWasMoving || prevPosed < 0.05f);
            bool stoppingToIdle = !lockMoving && lockWasMoving && prevPosed > 0.15f;
            bool sharpDirChange = lockMoving && lockWasMoving && lockHasLastDir &&
                                  (localX * lockLastLocalDir.x + localZ * lockLastLocalDir.y) < 0.35f;

            if (startingFromRest)
            {
                CharacterClipId leadClip = PickLockLeadClip(localX, localZ, lockRunBlend >= 0.5f);
                poseInertia.ReadLiveMatchQuats(rigController, tempMatchQuats);
                lockPhase = poseInertia.MatchClipPhase(animationLibrary, leadClip, tempMatchQuats);

                // If an action exit bridge (dodge-out / lock-in / jump-out) is already active, keep it and seed
                // strafe weights immediately so PoseInertia slerps straight into strafe instead of flashing LockIdle.
                if (!poseInertia.Active)
                {
                    poseInertia.CaptureLive(rigController);
                    poseInertia.Play("lock-move-in", 0.09f);
                }
                for (int k = 0; k < 8; k++) lockSectorWeights[k] = targetW[k];
                lockMag = 1f;
                lockSpeed = 0.5f;
            }
            else if (sharpDirChange)
            {
                // Sharp direction switches (>= ~70 deg, e.g. A<->D, W<->S, W->D) slerp cleanly via PoseInertia
                // and phase-match to the new strafe clip instead of sweeping through intermediate arc sectors.
                CharacterClipId leadClip = PickLockLeadClip(localX, localZ, lockRunBlend >= 0.5f);
                poseInertia.ReadLiveMatchQuats(rigController, tempMatchQuats);
                lockPhase = poseInertia.MatchClipPhase(animationLibrary, leadClip, tempMatchQuats);
                if (!poseInertia.Active || poseInertia.Kind == "lock-dir" || poseInertia.Kind == "lock-move-in")
                {
                    poseInertia.CaptureLive(rigController);
                    poseInertia.Play("lock-dir", 0.09f);
                }
                for (int k = 0; k < 8; k++) lockSectorWeights[k] = targetW[k];
                lockMag = 1f;
                lockSpeed = 0.5f;
            }
            else if (stoppingToIdle)
            {
                if (!poseInertia.Active || poseInertia.Kind == "lock-dir" || poseInertia.Kind == "lock-move-in")
                {
                    poseInertia.CaptureLive(rigController);
                    poseInertia.Play("lock-idle", 0.11f);
                }
                for (int k = 0; k < 8; k++) lockSectorWeights[k] = 0f;
                lockMag = 0f;
                lockSpeed = 0f;
            }
            else
            {
                float weightDamp = lockMoving ? 18f : 16f;
                for (int k = 0; k < 8; k++)
                {
                    lockSectorWeights[k] = CharacterLocomotionState.Damp(lockSectorWeights[k], targetW[k], weightDamp, dt);
                    if (!lockMoving && lockSectorWeights[k] < 0.004f) lockSectorWeights[k] = 0f;
                }
                lockMag = CharacterLocomotionState.Damp(lockMag, lockMoving ? 1f : 0f, weightDamp, dt);
                lockSpeed = CharacterLocomotionState.Damp(lockSpeed, lockMoving ? 0.5f : 0f, lockMoving ? 16f : 14f, dt);
            }

            lockWasMoving = lockMoving;
            if (lockMoving)
            {
                lockLastLocalDir = new Vector2(localX, localZ);
                lockHasLastDir = true;
            }
            else
            {
                lockHasLastDir = false;
            }

            if (!startingFromRest && lockSpeed > 0.04f)
            {
                float refTierSpeed = Mathf.Lerp(lockJogRef, lockRunRef, lockRunBlend);
                float speedRatio = Mathf.Clamp(state.SpeedMeter / Mathf.Max(0.5f, refTierSpeed), 0.78f, 1.18f);
                float tierRate = Mathf.Lerp(1.30f, 1.56f, lockRunBlend);
                lockPhase = (lockPhase + dt * tierRate * speedRatio) % 1f;
            }
            state.LockStrafePhase = lockPhase;

            float posed = 0f;
            for (int k = 0; k < 8; k++) posed += lockSectorWeights[k];
            if (posed > 1f)
            {
                float invPosed = 1f / posed;
                for (int k = 0; k < 8; k++) lockSectorWeights[k] *= invPosed;
                posed = 1f;
            }

            float wF = lockSectorWeights[0];
            float wFR = lockSectorWeights[1];
            float wR = lockSectorWeights[2];
            float wBR = lockSectorWeights[3];
            float wB = lockSectorWeights[4];
            float wBL = lockSectorWeights[5];
            float wL = lockSectorWeights[6];
            float wFL = lockSectorWeights[7];

            // For Run Forward-Diagonals (FR/FL, where no dedicated forward-diag run FBX exists),
            // rotate Run smoothly toward the +/-42 deg diagonal input while upper spine + CharacterHeadAim stay locked on target!
            float bodyYawGoal = (wFR - wFL) * lockRunBlend * (42f * Mathf.Deg2Rad);
            lockBackYaw = CharacterLocomotionState.Damp(lockBackYaw, bodyYawGoal, 15f, dt);

            float jogScale = 1f - lockRunBlend;
            float runScale = lockRunBlend;

            // Exact phase synchronization: Jog clips have L_plant=0.350, Run clips have L_plant=0.193 (-0.157 offset)
            float jogPhase = lockPhase;
            float runPhase = (lockPhase + (0.193f - 0.350f) + 1f) % 1f;

            CharacterClipId lockIdleId = animDriver.HasClip(CharacterClipId.LockIdle) ? CharacterClipId.LockIdle : CharacterClipId.Idle;
            float idleDur = animDriver.GetClipDuration(lockIdleId, 2.0f);
            idleTime = (idleTime + dt) % idleDur;
            float idleW = Mathf.Max(0f, 1f - posed);
            lastIdleClipWeight = idleW;

            animDriver.ZeroAllWeights();
            animDriver.SetClip(lockIdleId, idleW, idleTime, loop: true);

            // Jog tier (8-directional Mixamo set)
            animDriver.SetClip(CharacterClipId.Jog, wF * jogScale, jogPhase * animDriver.GetClipDuration(CharacterClipId.Jog, 0.70f), loop: true);
            animDriver.SetClip(CharacterClipId.LockJogFR, wFR * jogScale, jogPhase * animDriver.GetClipDuration(CharacterClipId.LockJogFR, 0.80f), loop: true);
            animDriver.SetClip(CharacterClipId.LockJogR, wR * jogScale, jogPhase * animDriver.GetClipDuration(CharacterClipId.LockJogR, 0.70f), loop: true);
            animDriver.SetClip(CharacterClipId.LockJogBR, wBR, jogPhase * animDriver.GetClipDuration(CharacterClipId.LockJogBR, 0.7333f), loop: true);
            animDriver.SetClip(CharacterClipId.LockJogB, wB * jogScale, jogPhase * animDriver.GetClipDuration(CharacterClipId.LockJogB, 0.80f), loop: true);
            animDriver.SetClip(CharacterClipId.LockJogBL, wBL, jogPhase * animDriver.GetClipDuration(CharacterClipId.LockJogBL, 0.7333f), loop: true);
            animDriver.SetClip(CharacterClipId.LockJogL, wL * jogScale, jogPhase * animDriver.GetClipDuration(CharacterClipId.LockJogL, 0.70f), loop: true);
            animDriver.SetClip(CharacterClipId.LockJogFL, wFL * jogScale, jogPhase * animDriver.GetClipDuration(CharacterClipId.LockJogFL, 0.80f), loop: true);

            // Run tier (Forward + FR/FL angled Run, Side L/R running-side-Strafe, Back Running Backward, BR/BL shared above)
            float runFwdWeight = (wF + wFR + wFL) * runScale;
            animDriver.SetClip(CharacterClipId.Run, runFwdWeight, runPhase * animDriver.GetClipDuration(CharacterClipId.Run, 0.9667f), loop: true);
            animDriver.SetClip(CharacterClipId.LockRunR, wR * runScale, runPhase * animDriver.GetClipDuration(CharacterClipId.LockRunR, 0.6667f), loop: true);
            animDriver.SetClip(CharacterClipId.LockRunB, wB * runScale, runPhase * animDriver.GetClipDuration(CharacterClipId.LockRunB, 0.6333f), loop: true);
            animDriver.SetClip(CharacterClipId.LockRunL, wL * runScale, runPhase * animDriver.GetClipDuration(CharacterClipId.LockRunL, 0.6667f), loop: true);
        }

        private void ResetLockOnMixerState()
        {
            lockSpeed = 0f;
            lockMag = 0f;
            lockRunBlend = 0f;
            lockBackYaw = 0f;
            lockWasMoving = false;
            lockHasLastDir = false;
            lockLastLocalDir = Vector2.zero;
            for (int k = 0; k < lockSectorWeights.Length; k++)
            {
                lockSectorWeights[k] = 0f;
            }
        }

        private static CharacterClipId PickLockLeadClip(float aimX, float aimY, bool running)
        {
            float ang = Mathf.Atan2(aimX, aimY);
            int sector = Mathf.RoundToInt(((ang / (Mathf.PI * 0.25f)) + 8f) % 8f) % 8;
            if (running)
            {
                switch (sector)
                {
                    case 2: return CharacterClipId.LockRunR;
                    case 3: return CharacterClipId.LockJogBR;
                    case 4: return CharacterClipId.LockRunB;
                    case 5: return CharacterClipId.LockJogBL;
                    case 6: return CharacterClipId.LockRunL;
                    default: return CharacterClipId.Run;
                }
            }

            switch (sector)
            {
                case 1: return CharacterClipId.LockJogFR;
                case 2: return CharacterClipId.LockJogR;
                case 3: return CharacterClipId.LockJogBR;
                case 4: return CharacterClipId.LockJogB;
                case 5: return CharacterClipId.LockJogBL;
                case 6: return CharacterClipId.LockJogL;
                case 7: return CharacterClipId.LockJogFL;
                default: return CharacterClipId.Jog;
            }
        }

        private void ApplyLockBackCounterYaw(float radians)
        {
            if (rigController == null) return;
            RotateBoneWorldUp("Hips", radians);
            RotateBoneWorldUp("Spine2", -radians * 0.45f);
        }

        private void ApplyDodgeStepPelvisYaw(float radians)
        {
            if (rigController == null) return;
            RotateBoneWorldUp("Hips", radians);
            RotateBoneWorldUp("Spine1", -radians * 0.22f);
            RotateBoneWorldUp("Spine2", -radians * 0.35f);
            RotateBoneWorldUp("Neck", -radians * 0.25f);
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

        private IDodgeableThreat ResolveLockedDodgeThreat()
        {
            if (targeting == null || !targeting.HasTarget || targeting.CurrentTarget == null) return null;
            Transform t = targeting.CurrentTarget;
            return t.GetComponent<IDodgeableThreat>() ?? t.GetComponentInParent<IDodgeableThreat>();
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

        private CounterThrowAim ResolveCounterThrowAim(bool hasLockTarget, Vector3 lockTargetFocus, Vector3 liveInput)
        {
            // 1. Manual target lock-on always takes priority over the mouse cursor.
            if (hasLockTarget && targeting != null && targeting.CurrentTarget != null)
            {
                return CounterThrowAim.Locked(targeting.CurrentTarget, lockTargetFocus);
            }

            // 2. Unlocked free-aim: resolve the world-space mouse cursor aim point through the existing
            //    GameCameraController / Camera raycast pipeline (ZERO auto-redirect toward shooter/enemies!).
            Vector3 releasePos = counterLoco != null
                ? counterLoco.LastProjectilePosition
                : transform.position + Vector3.up * 1.6f;
            Transform projRoot = counterLoco != null ? counterLoco.CaughtProjectileTransform : null;
            LayerMask aimLayers = targeting != null ? targeting.TargetableLayers : ~0;
            Vector3 fallbackDir = liveInput.sqrMagnitude > 0.04f
                ? new Vector3(liveInput.x, 0f, liveInput.z).normalized
                : (state.CounterDir.sqrMagnitude > 1e-4f ? state.CounterDir.normalized : transform.forward);

            if (Mouse.current != null)
            {
                Vector2 screenPoint = Mouse.current.position.ReadValue();
                GameCameraController camRig = GameCameraController.Active;
                if (camRig != null &&
                    camRig.TryResolveAimPointAtScreenPoint(
                        screenPoint,
                        lastFloorY,
                        releasePos.y,
                        transform,
                        projRoot,
                        aimLayers,
                        out Vector3 cursorWorldAim))
                {
                    return CounterThrowAim.FreeAim(cursorWorldAim, fallbackDir);
                }

                Camera cam = movementCamera != null ? movementCamera.GetComponent<Camera>() : null;
                if (cam == null) cam = Camera.main;
                if (cam != null &&
                    GameCameraController.ResolveAimPointFromRay(
                        cam.ScreenPointToRay(screenPoint),
                        lastFloorY,
                        releasePos.y,
                        transform,
                        projRoot,
                        aimLayers,
                        floorHits,
                        out Vector3 fallbackCursorAim))
                {
                    return CounterThrowAim.FreeAim(fallbackCursorAim, fallbackDir);
                }
            }

            return CounterThrowAim.FreeAim(releasePos + fallbackDir * 24f, fallbackDir);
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

        public struct ShiftDodgeResolution
        {
            public bool TriggerDodge;
            public Vector3 DodgeInput;
        }

        /// <summary>
        /// Pure double-tap SHIFT detector active ONLY while Niko is inside an active Dodge Drive dodge
        /// (<c>state.Dodging &amp;&amp; state.HasPerfectDodgeFollowUp &amp;&amp; !hasLockTarget</c>).
        /// A single SHIFT press arms the window without triggering sprint; a second SHIFT press within
        /// <paramref name="doubleTapWindowSec"/> returns true immediately so the caller cancels the
        /// remaining dodge and Dodge Drive straight into Evolved Sprint.
        /// </summary>
        public static bool ResolveDodgeDriveDoubleTap(
            bool inActiveDodgeDrive,
            bool busyBlockingInput,
            bool shiftJustPressed,
            float dt,
            float doubleTapWindowSec,
            ref bool tapArmed,
            ref float tapElapsed)
        {
            if (!inActiveDodgeDrive || busyBlockingInput)
            {
                tapArmed = false;
                tapElapsed = 0f;
                return false;
            }

            float window = Mathf.Max(0.08f, doubleTapWindowSec);
            if (tapArmed)
            {
                tapElapsed += Mathf.Max(0f, dt);
                if (tapElapsed > window)
                {
                    tapArmed = false;
                    tapElapsed = 0f;
                }
            }

            if (!shiftJustPressed)
            {
                return false;
            }

            if (tapArmed && tapElapsed <= window)
            {
                tapArmed = false;
                tapElapsed = 0f;
                return true;
            }

            tapArmed = true;
            tapElapsed = 0f;
            return false;
        }

        /// <summary>
        /// Pure resolver for the restored original SHIFT Tap-to-Dodge vs Hold-to-Sprint behavior:
        /// - Incoming threat window (Free-Roam, Free-Aim, OR Lock-On) -> immediate frame-0 Perfect Dodge (0 ms latency).
        /// - Outside a threat window -> holding SHIFT commits cleanly to Run -> Evolved Sprint (or Lock-Run) and NEVER backsteps;
        ///   releasing SHIFT within <paramref name="tapMaxSec"/> fires Dodge / Step / Block preserving buffered WASD direction.
        /// </summary>
        public static ShiftDodgeResolution ResolveShiftTapHoldDodge(
            bool hasIncomingThreat,
            bool busyBlockingInput,
            bool suppressNewTapArm,
            bool shiftJustPressed,
            bool shiftHeld,
            bool shiftJustReleased,
            Vector3 liveInput,
            float dt,
            float tapMaxSec,
            ref bool tapPending,
            ref float tapElapsed,
            ref Vector3 tapDir)
        {
            ShiftDodgeResolution res = default;
            if (busyBlockingInput)
            {
                tapPending = false;
                tapElapsed = 0f;
                tapDir = Vector3.zero;
                return res;
            }

            bool hasMoveInput = liveInput.sqrMagnitude > 0.04f;
            if (shiftJustPressed)
            {
                tapPending = false;
                tapElapsed = 0f;
                tapDir = Vector3.zero;

                if (hasIncomingThreat)
                {
                    res.TriggerDodge = true;
                    res.DodgeInput = liveInput;
                    return res;
                }

                if (!suppressNewTapArm)
                {
                    tapPending = true;
                    tapElapsed = 0f;
                    tapDir = liveInput;
                }
                return res;
            }

            if (tapPending)
            {
                if (hasIncomingThreat)
                {
                    res.TriggerDodge = true;
                    res.DodgeInput = hasMoveInput ? liveInput : tapDir;
                    tapPending = false;
                    tapElapsed = 0f;
                    tapDir = Vector3.zero;
                    return res;
                }

                tapElapsed += Mathf.Max(0f, dt);
                if (hasMoveInput)
                {
                    tapDir = liveInput;
                }

                float tapMax = Mathf.Max(0.05f, tapMaxSec);
                if (shiftJustReleased)
                {
                    if (tapElapsed <= tapMax)
                    {
                        res.TriggerDodge = true;
                        res.DodgeInput = hasMoveInput ? liveInput : tapDir;
                    }
                    tapPending = false;
                    tapElapsed = 0f;
                    tapDir = Vector3.zero;
                }
                else if (!shiftHeld || tapElapsed > tapMax)
                {
                    tapPending = false;
                    tapElapsed = 0f;
                    tapDir = Vector3.zero;
                }
            }

            return res;
        }

        public enum SpacePerfectDodgeKind
        {
            None = 0,
            PerfectJump = 1,
            TwistFlip = 2,
        }

        /// <summary>
        /// Pure resolver determining whether pressing Space during Dodge Drive triggers a lock-free
        /// or locked-on Perfect Jump (<see cref="SpacePerfectDodgeKind.PerfectJump"/>) or Front Twist Flip
        /// (<see cref="SpacePerfectDodgeKind.TwistFlip"/>) against an active incoming threat.
        /// </summary>
        public static SpacePerfectDodgeKind ResolveSpacePerfectDodge(
            bool jumpDodgesUnlocked,
            bool isCurrentlyPerfectDodging,
            int lastDodgedAttackId,
            bool hasDirectionInput,
            bool hasPerfectJumpClip,
            bool hasTwistFlipClip,
            Vector3 playerPos,
            float maxThreatRange,
            IDodgeableThreat threatSource,
            out DodgeThreatInfo spaceThreat)
        {
            spaceThreat = default;
            if (!jumpDodgesUnlocked || threatSource == null)
            {
                return SpacePerfectDodgeKind.None;
            }

            if (!threatSource.TryQueryPerfectDodgeWindow(playerPos, maxThreatRange, out spaceThreat))
            {
                return SpacePerfectDodgeKind.None;
            }

            if (isCurrentlyPerfectDodging && spaceThreat.AttackId == lastDodgedAttackId)
            {
                return SpacePerfectDodgeKind.None;
            }

            if (!hasDirectionInput && hasPerfectJumpClip)
            {
                return SpacePerfectDodgeKind.PerfectJump;
            }

            if (hasTwistFlipClip)
            {
                return SpacePerfectDodgeKind.TwistFlip;
            }

            return SpacePerfectDodgeKind.None;
        }

        /// <summary>
        /// Resolves the horizontal focus point Niko faces on a neutral Perfect Jump Dodge so unlocked
        /// Dodge Drive jumps face the incoming threat (or free-aim enemy / current facing) instead of world origin.
        /// </summary>
        public static Vector3 ResolvePerfectJumpFaceFocus(
            bool hasLockTarget,
            Vector3 lockTargetFocus,
            Vector3 threatWorldPos,
            bool hasFreeAimFocus,
            Vector3 freeAimFocus,
            Vector3 playerPos,
            float currentYawRad)
        {
            if (hasLockTarget)
            {
                return lockTargetFocus;
            }

            Vector3 toThreat = threatWorldPos - playerPos;
            toThreat.y = 0f;
            if (toThreat.sqrMagnitude > 1e-4f)
            {
                return threatWorldPos;
            }

            if (hasFreeAimFocus)
            {
                Vector3 toFreeAim = freeAimFocus - playerPos;
                toFreeAim.y = 0f;
                if (toFreeAim.sqrMagnitude > 1e-4f)
                {
                    return freeAimFocus;
                }
            }

            Vector3 curFwd = new(Mathf.Sin(currentYawRad), 0f, Mathf.Cos(currentYawRad));
            return playerPos + curFwd;
        }

        /// <summary>
        /// Pure edge-triggered input resolver for the post-counterattack timed landing roll.
        /// Accepts a fresh Shift press (0ms latency — never waits for tap release), Space press,
        /// or the dedicated Roll / custom dodge key. Holding Shift from earlier never auto-triggers it.
        /// </summary>
        public static bool TryResolveCounterLandingRollTrigger(
            bool shiftJustPressed,
            bool jumpPressed,
            bool rollPressed,
            bool customDodgeKeyPressed,
            out string keySource)
        {
            if (shiftJustPressed)
            {
                keySource = "Shift";
                return true;
            }

            if (jumpPressed)
            {
                keySource = "Space";
                return true;
            }

            if (rollPressed)
            {
                keySource = "Roll";
                return true;
            }

            if (customDodgeKeyPressed)
            {
                keySource = "Dodge";
                return true;
            }

            keySource = null;
            return false;
        }

        private static float Smooth01(float x)
        {
            float t = Mathf.Clamp01(x);
            return t * t * (3f - 2f * t);
        }
    }
}
