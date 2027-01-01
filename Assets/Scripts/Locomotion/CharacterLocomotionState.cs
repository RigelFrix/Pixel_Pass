using UnityEngine;
using EtherealStar.Combat;
using EtherealStar.Diagnostics;

namespace EtherealStar.Locomotion
{
    public enum LocomotionGaitTier
    {
        Jog = 0,
        Run = 1,
        Sprint = 2,
    }

    public enum JumpVariant
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Big = 3,
    }

    public enum LandingTier
    {
        None = 0,
        Normal = 1,
        Medium = 2,
        Hard = 3,
    }

    public enum MoveDirectionKind
    {
        None = 0,
        Straight = 1,
        Arc = 2,
        Direct180 = 3,
    }

    public enum AirCorkscrewStage
    {
        None = 0,
        Start = 1, // Ball pose -> Corkscrew layout
        Loop = 2,  // Fast 360-deg acrobatic corkscrew spin loop (indefinite while airborne)
        Land = 3,  // Mid-air open-out -> Grounded landing crouch -> Recovery
    }

    public enum LedgeHangStage
    {
        None = 0,
        Grab = 1,
        Hang = 2,
        PullUp = 3,
        PushOff = 4,
    }

    public enum LedgeHangIntent
    {
        Idle = 0,
        ShimmyLeft = 1,
        ShimmyRight = 2,
        PullUp = 3,
        Away = 4,
    }

    public enum ClimbMode
    {
        None = 0,
        WallGrab = 1,
        ClimbUp = 2,
        Wall = 3,
    }

    public enum ClimbStage
    {
        None = 0,
        WallGrab = 1,
        ClimbUp = 2,
        WallClimb = 3,
    }

    public enum DodgeMode
    {
        None = 0,
        PerfectDuck = 1,
        PerfectLimbo = 2,
        DirectionalStep = 3,
        CenterBlock = 4,
        PerfectDuckAlt = 5,
        PerfectSkid = 6,
        PerfectMacaco = 7,
        DodgeRoll = 8,
        PerfectSkidFwd = 9,
    }

    public enum DodgeStepDirection
    {
        Left = 0,
        Right = 1,
        Back = 2,
        Forward = 3,
    }

    /// <summary>
    /// Shared mutable locomotion state across Niko's modular locomotion controllers,
    /// animation driver, procedural pose overlays, and DevLog telemetry.
    /// </summary>
    public sealed class CharacterLocomotionState
    {
        // Active combat discipline capability profile (synced from CharacterCombatStanceController;
        // defaults to Unarmed so standalone locomotion tests preserve 100% existing mobility behavior).
        public CombatStanceCapabilities ActiveCapabilities = CombatStanceCapabilities.CreateUnarmedDefault();

        // Core heading & gait
        public float YawRad;
        public Vector3 MoveDir = Vector3.forward;
        public float Walk;
        public float Pace;
        public float SpeedMeter;
        public float Sprint;
        public float SprintMul = 1f;
        public bool WasMoving;
        public bool WasSprinting;
        public float NoInputT;
        public float StillT;
        public bool ShiftHeld;

        // Gait evolution ladder (Jog 0 -> Run 1 -> Evolved Sprint 2)
        // DodgeDriveSprintActive keeps a Dodge-Drive double-tap Evolved Sprint alive after releasing tap #2 while moving
        // (or silently hands off to normal ShiftHeld if Shift is held); normal running & evolved sprint use ShiftHeld only.
        public bool DodgeDriveSprintActive;
        public bool SprintHold;
        public bool GaitSprint;
        public float GaitMix;
        public float GaitLevel;
        public LocomotionGaitTier GaitTier = LocomotionGaitTier.Jog;
        public bool GaitEvolved;
        public float EvolvedGraceT;
        public float RunEvolveT;

        /// <summary>
        /// True whenever sprint intent is active: either Shift/Sprint is physically held (original SHIFT behavior)
        /// or Niko is riding an Evolved Sprint launched by double-tapping Shift during active Dodge Drive.
        /// Lock-On suppresses Evolved Sprint so only held Shift drives Lock-Run.
        /// </summary>
        public bool SprintIntentActive => ShiftHeld || (!LockTargetActive && DodgeDriveSprintActive);

        // Master stride phases (0..1)
        public float LocoStridePhase;
        public float JogAnimPhase;
        public float RunAnimPhase;
        public float SprintAnimPhase;

        // Direction & procedural lean
        public MoveDirectionKind DirIntent = MoveDirectionKind.None;
        public bool ArcSteering;
        public float PathOmega;
        public float Bank;
        public float TurnLead;
        public float ChestTwist;

        // Sprint Stop
        public bool Stopping;
        public bool StopHoldSprint;
        public float StopTimer;
        public float StopDur = 0.65f;
        public float StopWeight;
        public float StopSpeed;
        public Vector3 StopDir = Vector3.forward;
        public float StopScale = 2.155f;
        public float StopCarry;
        public bool StopMirror;
        public float MoveSinceStopCancel = 99f;

        // 180 Stagger Turn
        public bool Turning180;
        public float Turn180Timer;
        public float Turn180Dur = 0.6667f;
        public float Turn180Weight;
        public float Turn180StartYawRad;
        public float Turn180YawDeltaRad;
        public float Turn180StartSpeed;
        public float Turn180Scale = 2.155f;
        public float Turn180Carry;
        public float Turn180CarryFrom;
        public float Turn180CarryUntil = 0.30f;
        public float Turn180CarryPow = 2f;
        public Vector3 Turn180StartDir = Vector3.forward;
        public Vector3 Turn180TargetDir = Vector3.back;
        public bool Turn180FromEvolved;
        public float Turn180RecoveryT;
        public float Turn180SprintPhase;

        // Jump & Airborne Physics
        public bool Jumping;
        public float JumpTimer;
        public float JumpDur = 0.7f;
        public float JumpWeight;
        public Vector3 JumpDir = Vector3.forward;
        public float JumpScale = 2.155f;
        public float JumpLift;
        public int JumpFromGait;
        public float JumpEntrySpeed;
        public float JumpTouchSpeed;
        public bool JumpAirBraked;
        public float JumpNoInputAirT;
        public float JumpLandGraceT;
        public JumpVariant JumpVariant = JumpVariant.Run;
        public bool JumpMirror;
        public bool FallMirror;

        public float VelY;
        public bool Airborne;
        public bool Falling;
        public float FallTimer;
        public float FallWeight;
        public float FallTime;
        public float FallFastMix;
        public int FallFromGait;
        public float FallEntrySpeed;
        public bool JumpAirborne;
        public bool JumpFalling;
        public bool JumpLanded;
        public float JumpV0;
        public float JumpGravity = 28f;
        public float JumpLaunchY;
        public float FallStartY;
        public float FallPeakY;
        public Vector3 AirVel;

        // Landings & Cushion Spring
        public float LandCushion;
        public float LandCushionVel;
        public bool MediumLanding;
        public float MediumLandTimer;
        public float MediumLandDur = 0.7f;
        public float MediumLandWeight;
        public bool MediumLandMirror;
        public Vector3 MedLandSlideVel;
        public bool HardLanding;
        public bool HardLandIsRoll;
        public float HardLandTimer;
        public float HardLandDur = 1.2333f;
        public float HardLandWeight;
        public Vector3 HardLandRollDir = Vector3.forward;
        public float HardLandRollDist;
        public LandingTier LandingTier = LandingTier.None;

        // Forward Roll, Lock-On Standard Roll & Perfect-Dodge Follow-Up (Handstand Dive -> Twist Flip)
        public bool Rolling;
        public bool RollFromLock;
        public bool RollIsPerfectFollowUp;
        public bool RollMacacoMirror;
        public bool RollBranchedFlip;
        public bool RollPerfectJump;
        public bool RollAirCorkscrew;
        public AirCorkscrewStage RollAirCorkscrewStage = AirCorkscrewStage.None;
        public float RollAirCorkscrewTotalAirTime;
        public bool RollAirEvade;
        public bool RollFlipLandFxFired;
        public bool RollInvulnerable;
        public float RollCooldownT;
        public float RollTimer;
        public float RollDur = 1.1667f;
        public float RollWeight;
        public Vector3 RollDir = Vector3.forward;
        public float RollDist;
        public int RollFromGait;
        public float RollEntrySpeed;

        // Lock-On Strafe
        public float LockStrafePhase;

        // Ledge Hanging & Lateral Shimmy (owned solely by LedgeHangController)
        public bool LedgeHanging;
        public LedgeHangStage LedgeHangStage = LedgeHangStage.None;
        public LedgeHangIntent LedgeHangIntent = LedgeHangIntent.Idle;
        public CharacterClipId LedgeHangMotion = CharacterClipId.ClimbHang;
        public CharacterClipId LedgeHangShimmyClip = CharacterClipId.ClimbShimmyRight;
        public float LedgeHangTimer;
        public float LedgeHangDur;
        public float LedgeHangWeight;
        public float LedgeHangT;
        public float LedgeHangHoldFwdT;
        public float LedgeHangIdleTime;
        public float LedgeHangShimmyPhase;
        public float LedgeHangShimmyBlend;
        public bool LedgeCornerTransitioning;
        public float LedgeCornerProgress;
        public bool LedgeCornerIsInner;
        public Vector3 LedgeCornerVertex;
        public Vector3 LedgeCornerNextWallIn = Vector3.forward;
        public float LedgeLeftExtent = 1f;
        public float LedgeRightExtent = 1f;
        public bool LedgeLeftHasCorner;
        public bool LedgeRightHasCorner;
        public float LedgeLeftReleaseWeight;
        public float LedgeRightReleaseWeight;
        public float LedgeHangCooldownT;
        public float LedgePullUpStartTime;
        public bool LedgePushOffMirror;
        public float LedgePushOffStartYawRad;
        public float LedgePushOffYawDeltaRad;
        public Vector3 LedgePushOffDir = Vector3.back;
        public Vector3 LedgeWallIn = Vector3.forward;
        public Vector3 LedgeWallOut = Vector3.back;
        public float LedgeWallYaw;
        public Vector3 LedgeLipPos;
        public Vector3 LedgeTopPos;
        public float LedgeTopY;
        public float LedgeBaseY;
        public Vector3 LedgeStartPos;

        // Low-Obstacle Vault (owned solely by LedgeVaultController)
        public bool Vaulting;
        public float VaultTimer;
        public float VaultDur;
        public float VaultWeight;
        public float VaultCooldownT;
        public Vector3 VaultWallIn = Vector3.forward;
        public float VaultWallYaw;
        public Vector3 VaultStartPos;
        public Vector3 VaultTopPos;

        // Vertical Climbing Traversal (owned solely by ClimbTraversalController; disabled by default)
        public bool Climbing;
        public ClimbMode ClimbMode = ClimbMode.None;
        public ClimbStage ClimbStage = ClimbStage.None;
        public CharacterClipId ClimbMotion = CharacterClipId.ClimbWall;
        public float ClimbTimer;
        public float ClimbStartTime;
        public float ClimbDur;
        public float ClimbWeight;
        public float ClimbPhase;
        public float ClimbMoveBlend;
        public float ClimbHopT;
        public float ClimbCooldownT;
        public bool ClimbFromShift;
        public Vector3 ClimbWallIn = Vector3.forward;
        public Vector3 ClimbWallOut = Vector3.back;
        public float ClimbWallYaw;
        public Vector3 ClimbLipPos;
        public Vector3 ClimbTopPos;
        public float ClimbTopY;
        public float ClimbBaseY;
        public Vector3 ClimbStartPos;

        // Attack / Combat Action (owned solely by EtherealStar.Combat.CharacterAttackController)
        public bool Attacking;
        public CharacterClipId AttackClip = CharacterClipId.RunningFlipKick;
        public float AttackTimer;
        public float AttackDur = 1.00f;
        public float AttackWeight;
        public Vector3 AttackDir = Vector3.forward;
        public bool AttackImpactFired;
        public bool AttackConfirmedHit;
        public bool AttackTakeoffFired;
        public bool AttackLandFired;
        public bool AttackAirUsed;
        public float AttackHitstopT;
        public int AttackFromGait;
        public bool AttackInRecovery;

        // Lock-On Defensive Suite: Perfect Duck/Limbo, Center Block & Acrobatic Directional Step (Key.F; owned by MoveDodgeController)
        public bool Dodging;
        public DodgeMode DodgeMode = DodgeMode.None;
        public bool DodgeMirror;
        public bool DodgeUseLimbo;
        public bool DodgeBlockActive;
        public bool DodgeIsPerfect;
        public float DodgeTimer;
        public float DodgeDur = 0.6833f;
        public float DodgeWeight;
        public bool DodgeInvulnerable;
        public Vector3 DodgeForward = Vector3.forward;
        public Vector3 DodgeRight = Vector3.right;
        public DodgeStepDirection DodgeStepKind = DodgeStepDirection.Back;
        public bool DodgeStepUseFwdDiag;
        public bool DodgeStepUseFreeRoam;
        public bool DodgeSkidUseAlt;
        public bool DodgeSkidUseFwd;
        public bool DodgeSkidUseBackDiag;
        public Vector3 DodgeStepDir = Vector3.back;
        public Vector3 DodgeStepAlignedFwd = Vector3.forward;
        public float DodgeStepFaceYawRad;
        public float DodgeStepPelvisYawRad;
        public bool DodgeStepLastMirror;
        public float DodgeStepCooldownT;
        public int DodgeLastHitIndex;
        public float DodgeFlashTimer;
        public float PerfectDodgeFollowUpT;
        public float PerfectDodgeFollowUpMax = 1.45f;
        public float PerfectDodgeFollowUpSpentFlashT;
        public string PerfectDodgeFollowUpLabel = string.Empty;

        public bool HasPerfectDodgeFollowUp => PerfectDodgeFollowUpT > 0f;
        public float PerfectDodgeFollowUpNorm => PerfectDodgeFollowUpMax > 1e-4f
            ? Mathf.Clamp01(PerfectDodgeFollowUpT / PerfectDodgeFollowUpMax)
            : 0f;

        /// <summary>
        /// Opens (or refreshes) the timed Perfect Dodge Follow-Up opening window so any
        /// follow-up mechanic (Dive-In Roll, future counters/specials) can trigger before expiry.
        /// </summary>
        public void OpenPerfectDodgeFollowUp(float duration)
        {
            float dur = Mathf.Max(0.10f, duration);
            PerfectDodgeFollowUpMax = dur;
            PerfectDodgeFollowUpT = dur;
            PerfectDodgeFollowUpSpentFlashT = 0f;
            PerfectDodgeFollowUpLabel = string.Empty;
        }

        /// <summary>
        /// Consumes the active Perfect Dodge Follow-Up window and triggers a brief HUD confirmation burst.
        /// </summary>
        public void ConsumePerfectDodgeFollowUp(string label, float flashSec = 0.45f)
        {
            PerfectDodgeFollowUpT = 0f;
            PerfectDodgeFollowUpLabel = label ?? string.Empty;
            PerfectDodgeFollowUpSpentFlashT = Mathf.Max(0f, flashSec);
        }

        // Aerial Perfect Counterattack (catch incoming projectile, timed-release accelerating diagonal spin,
        // whip-throw or grip-slip reaction, and independent timed landing roll recovery)
        public bool CounterAttacking;
        public float CounterTimer;
        public float CounterDur = 0.8167f;
        public float CounterWeight;
        public bool CounterInvulnerable;
        public bool CounterCaught;
        public bool CounterReleased;
        public bool CounterSlipped;
        public bool CounterReleaseWindowOpen;
        public float CounterReleaseWindowProgress01;
        public float CounterSlipFlashT;
        public bool CounterMirror;
        public float CounterHitstopT;
        public Vector3 CounterDir = Vector3.forward;

        // Post-Counterattack Timed Landing Roll Recovery (independent timing window around touchdown)
        public bool CounterLandingPending;
        public bool CounterLandingWindowOpen;
        public float CounterLandingWindowProgress01;
        public bool CounterLandingRollPressed;
        public float CounterLandingPostGraceT;
        public Vector3 CounterLandingCarryVel;
        public float CounterLandingPeakY;

        public bool Blocking => Dodging && DodgeMode == DodgeMode.CenterBlock && DodgeBlockActive;
        public bool IsPerfectDodging => Dodging && DodgeIsPerfect;
        public bool IsDirectionalStepping => Dodging && DodgeMode == DodgeMode.DirectionalStep;
        public bool IsDodgeRolling => Dodging && DodgeMode == DodgeMode.DodgeRoll;
        public bool IsEvadeInvulnerable => DodgeInvulnerable || RollInvulnerable || CounterInvulnerable;

        // One-shot Stunt Animation Test (e.g. Key.B -> Backflip360)
        public bool StuntPlaying;
        public CharacterClipId StuntClip = CharacterClipId.Backflip360;
        public float StuntTimer;
        public float StuntDur = 1.8333f;
        public float StuntWeight;
        public bool StuntTakeoffFxFired;
        public bool StuntLandFxFired;

        // Approach ledge & lock-on target head-aim state (read by CharacterHeadAim)
        public Vector3 ClimbLookTarget;
        public float ClimbLookWeight;
        public bool LockTargetActive;
        public Vector3 LockTargetPos;

        public bool IsLedgeGrabbing => LedgeHanging && LedgeHangStage == LedgeHangStage.Grab;
        public bool IsLedgeHangIdle => LedgeHanging && LedgeHangStage == LedgeHangStage.Hang;
        public bool IsLedgePushingOff => LedgeHanging && LedgeHangStage == LedgeHangStage.PushOff;
        public bool IsInTraversal => LedgeHanging || Vaulting || Climbing;

        public bool IsInSpecialMove => Jumping || Rolling || Dodging || HardLanding || MediumLanding || IsInTraversal || Attacking || CounterAttacking || StuntPlaying;

        public bool IsBusyForAim =>
            Jumping || Rolling || Dodging || Turning180 || Stopping || Falling || HardLanding || MediumLanding || IsInTraversal || Attacking || CounterAttacking || StuntPlaying;

        public static float WrapYawRad(float yaw) => Mathf.Atan2(Mathf.Sin(yaw), Mathf.Cos(yaw));

        public static float Damp(float current, float target, float lambda, float dt)
        {
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-lambda * Mathf.Max(0f, dt)));
        }
    }
}
