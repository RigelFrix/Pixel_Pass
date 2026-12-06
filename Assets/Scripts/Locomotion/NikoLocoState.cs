using UnityEngine;

namespace Niko.Locomotion
{
    public enum NikoGaitTier
    {
        Jog = 0,
        Run = 1,
        Sprint = 2,
    }

    public enum NikoJumpVariant
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Big = 3,
    }

    public enum NikoLandingTier
    {
        None = 0,
        Normal = 1,
        Medium = 2,
        Hard = 3,
    }

    public enum NikoDirectionKind
    {
        None = 0,
        Straight = 1,
        Arc = 2,
        Direct180 = 3,
    }

    public enum NikoClimbMode
    {
        None = 0,
        Grab = 1,
        Hang = 2,
        ClimbUp = 3,
        Vault = 4,
        Wall = 5,
    }

    public enum NikoClimbStage
    {
        None = 0,
        GrabSettle = 1,
        WallGrab = 2,
        HangIdle = 3,
        ClimbUp = 4,
        Vault = 5,
        WallClimb = 6,
    }

    /// <summary>
    /// Shared mutable locomotion state across Niko's modular locomotion controllers,
    /// animation driver, procedural pose overlays, and DevLog telemetry.
    /// </summary>
    public sealed class NikoLocoState
    {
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
        public bool SprintHold;
        public bool GaitSprint;
        public float GaitMix;
        public float GaitLevel;
        public NikoGaitTier GaitTier = NikoGaitTier.Jog;
        public bool GaitEvolved;
        public float EvolvedGraceT;
        public float RunEvolveT;

        // Master stride phases (0..1)
        public float LocoStridePhase;
        public float JogAnimPhase;
        public float RunAnimPhase;
        public float SprintAnimPhase;

        // Direction & procedural lean
        public NikoDirectionKind DirIntent = NikoDirectionKind.None;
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
        public NikoJumpVariant JumpVariant = NikoJumpVariant.Run;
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
        public float HardLandTimer;
        public float HardLandDur = 1.2333f;
        public float HardLandWeight;
        public NikoLandingTier LandingTier = NikoLandingTier.None;

        // Forward Roll
        public bool Rolling;
        public float RollTimer;
        public float RollDur = 1.1667f;
        public float RollWeight;
        public Vector3 RollDir = Vector3.forward;
        public float RollDist;
        public int RollFromGait;
        public float RollEntrySpeed;

        // Lock-On Strafe
        public float LockStrafePhase;

        // Climbing, Ledge Hanging, Shimmy & Vaulting (move-climb.js)
        public bool Climbing;
        public NikoClimbMode ClimbMode = NikoClimbMode.None;
        public NikoClimbStage ClimbStage = NikoClimbStage.None;
        public NikoClipId ClimbMotion = NikoClipId.ClimbHang;
        public float ClimbTimer;
        public float ClimbStartTime;
        public float ClimbDur;
        public float ClimbWeight;
        public float ClimbPhase;
        public float ClimbIdleTime;
        public float ClimbHangT;
        public float ClimbHangHoldFwdT;
        public float ClimbShimmyBlend;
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
        public Vector3 ClimbLookTarget;
        public float ClimbLookWeight;

        public bool IsInSpecialMove => Jumping || Rolling || HardLanding || MediumLanding || Climbing;

        public bool IsBusyForAim =>
            Jumping || Rolling || Turning180 || Stopping || Falling || HardLanding || MediumLanding || Climbing;

        public static float WrapYawRad(float yaw) => Mathf.Atan2(Mathf.Sin(yaw), Mathf.Cos(yaw));

        public static float Damp(float current, float target, float lambda, float dt)
        {
            return Mathf.Lerp(current, target, 1f - Mathf.Exp(-lambda * Mathf.Max(0f, dt)));
        }
    }
}
