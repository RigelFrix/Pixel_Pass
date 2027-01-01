using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtherealStar.Locomotion
{
    public enum CharacterClipId
    {
        Idle = 0,
        Jog = 1,
        Run = 2,
        Sprint = 3,
        Stop = 4,
        StopMirror = 5,
        Turn180 = 6,
        Jump = 7,
        JumpMirror = 8,
        JumpBig = 9,
        JumpBigMirror = 10,
        JumpIdle = 11,
        JumpIdleMirror = 12,
        JumpWalk = 13,
        JumpWalkMirror = 14,
        FallIdle = 15,
        FallIdleMirror = 16,
        FallRun = 17,
        FallRunMirror = 18,
        MediumLand = 19,
        MediumLandMirror = 20,
        HardLand = 21,
        Roll = 22,
        LockRunF = 23,
        LockRunB = 24,
        LockRunL = 25,
        LockRunR = 26,
        ClimbGrab = 27,
        ClimbWallGrab = 28,
        ClimbHang = 29,
        ClimbUp = 30,
        ClimbVault = 31,
        ClimbIdle = 32,
        ClimbWall = 33,
        ClimbWallDown = 34,
        ClimbWallLeft = 35,
        ClimbWallRight = 36,
        ClimbShimmyLeft = 37,
        ClimbShimmyRight = 38,
        LedgePushOff = 39,
        LedgePushOffMirror = 40,
        ClimbHangOneHandL = 41,
        ClimbHangOneHandR = 42,
        RunningFlipKick = 43,
        FlipKickRecovery = 44,
        GroundedTornadoKick = 45,
        GroundedTornadoKickAlt = 46,
        RunningFlipKickAlt = 47,
        DekuSmashPunch = 48,
        LowKick = 49,
        HighKick = 50,
        ComboTornadoKick = 51,
        Backflip360 = 52,
        LockIdle = 53,
        LockJogB = 54,
        LockJogL = 55,
        LockJogR = 56,
        LockJogFL = 57,
        LockJogFR = 58,
        LockJogBL = 59,
        LockJogBR = 60,
        DodgeDuck = 61,
        DodgeDuckMirror = 62,
        DodgeLimbo = 63,
        DodgeLimboMirror = 64,
        BlockCenter = 65,
        DodgeStep = 66,
        DodgeStepMirror = 67,
        DodgeStepBack = 68,
        DodgeStepBackMirror = 69,
        DodgeStepFwd = 70,
        DodgeStepFwdMirror = 71,
        DodgeDuckAlt = 72,
        DodgeDuckAltMirror = 73,
        DodgeSkid = 74,
        DodgeSkidMirror = 75,
        LockDiveRoll = 76,
        LockDiveTwistFlip = 77,
        LockPerfectJump = 78,
        LockAirCorkscrew = 79,
        LockAirCorkscrewStart = 80,
        LockAirCorkscrewLand = 81,
        DodgeMacaco = 82,
        DodgeMacacoMirror = 83,
        DodgeStepFwdDiag = 84,
        DodgeStepFwdDiagMirror = 85,
        DodgeSkidAlt = 86,
        DodgeSkidAltMirror = 87,
        DodgeSkidFwd = 88,
        DodgeSkidFwdMirror = 89,
        LockAirEvade = 90,
        PerfectCounterThrow = 91,
        PerfectCounterThrowMirror = 92,
        PerfectCounterSlip = 93,
        PerfectCounterSlipMirror = 94,
        DodgeStepLeft = 95,
        DodgeStepRight = 96,
        DodgeSkidBackDiag = 97,
        DodgeSkidBackDiagMirror = 98,
        DodgeStepFreeFwd = 99,
    }

    [Serializable]
    public sealed class GroundKickClipData
    {
        public AnimationClip clip;
        public float contactTime;
        public float chainTime;
        public Vector3 contactLocalOffset;
        // Authored forward and lateral offsets in RigelFrix model units.
        public Vector2[] root;
    }

    [Serializable]
    public sealed class ClipPoseSamples
    {
        public CharacterClipId clipId;
        public float duration;
        public int sampleCount;
        // Flat array: sampleIndex * MatchBoneCount + boneIndex (14 match bones)
        public Quaternion[] matchQuats;
        // Per-sample Hips localPosition in Unity Armature space
        public Vector3[] hipsPositions;
        // Exact end-frame all-bone snapshot (for PoseInertia.CaptureClip at clip end)
        public string[] endBoneNames;
        public Quaternion[] endBoneQuats;
        public Vector3 endHipsPos;
    }

    /// <summary>
    /// Native ScriptableObject holding all authored RigelFrix locomotion AnimationClips,
    /// companion root-motion/yaw curves, baked jump lift curves, and pre-baked phase-matching
    /// pose tables for zero-GC runtime transition matching.
    /// </summary>
    [CreateAssetMenu(fileName = "CharacterAnimationLibrary", menuName = "Ethereal Star/Locomotion/Animation Library")]
    public sealed class CharacterAnimationLibrary : ScriptableObject
    {
        public static readonly string[] MatchBoneNames =
        {
            "Hips", "LeftUpLeg", "RightUpLeg", "LeftLeg", "RightLeg",
            "LeftFoot", "RightFoot", "LeftToeBase", "RightToeBase",
            "Spine", "LeftArm", "RightArm", "LeftForeArm", "RightForeArm",
        };

        [Header("Rig Scale (Exported Niko_Body.fbx Height Scale)")]
        public float modelToWorldScale = 2.15501f;

        [Header("Base Locomotion Loops")]
        public AnimationClip idle;
        public AnimationClip jog;
        public AnimationClip run;
        public AnimationClip sprint;

        [Header("Lock-On 8-Dir Jog & Run Strafes")]
        public AnimationClip lockIdle;
        public AnimationClip lockJogB;
        public AnimationClip lockJogL;
        public AnimationClip lockJogR;
        public AnimationClip lockJogFL;
        public AnimationClip lockJogFR;
        public AnimationClip lockJogBL;
        public AnimationClip lockJogBR;
        public AnimationClip lockRunF;
        public AnimationClip lockRunB;
        public AnimationClip lockRunL;
        public AnimationClip lockRunR;

        [Header("Sprint Stop")]
        public AnimationClip stop;
        public AnimationClip stopMirror;
        public Vector2[] stopRoot;
        public Vector2[] stopRootMirror;
        public int stopPlantFrame = 10;
        public int stopLastFrame = 39;
        public string stopAuthoredLead = "L";

        [Header("180 Stagger Turn")]
        public AnimationClip turn180;
        public Vector2[] turn180Root;
        public float[] turn180YawCurve;
        public int turn180ApexFrame = 25;
        public int turn180LastFrame = 40;
        public float turn180YawDeltaDeg = -180f;

        [Header("Jumps (3 Stride-Mirrored Tiers)")]
        public AnimationClip jump;
        public AnimationClip jumpMirror;
        public AnimationClip jumpBig;
        public AnimationClip jumpBigMirror;
        public AnimationClip jumpIdle;
        public AnimationClip jumpIdleMirror;
        public AnimationClip jumpWalk;
        public AnimationClip jumpWalkMirror;

        public float[] jumpRootUp;
        public float[] jumpBigRootUp;
        public float[] jumpIdleRootUp;
        public float[] jumpWalkRootUp;
        public float jumpAuthoredUpMax = 0.58f;
        public float jumpBigAuthoredUpMax = 0.58f;
        public float jumpIdleAuthoredUpMax = 0.50f;
        public float jumpWalkAuthoredUpMax = 0.52f;
        public int jumpLastFrame = 40;
        public int jumpIdleLastFrame = 38;
        public int jumpWalkLastFrame = 28;

        [Header("Airborne Fall Loops")]
        public AnimationClip fallIdle;
        public AnimationClip fallIdleMirror;
        public AnimationClip fallRun;
        public AnimationClip fallRunMirror;

        [Header("Fall Landings")]
        public AnimationClip mediumLand;
        public AnimationClip mediumLandMirror;
        public AnimationClip hardLand;
        public int mediumLandLastFrame = 21;
        public int mediumLandCancelFrame = 9;
        public int hardLandLastFrame = 37;
        public int hardLandCancelFrame = 19;

        [Header("Forward Roll")]
        public AnimationClip roll;
        public int rollLastFrame = 35;

        [Header("Climbing, Hanging, Shimmy & Vault (12 Authored Clips)")]
        public AnimationClip climbGrab;
        public AnimationClip climbWallGrab;
        public AnimationClip climbHang;
        public AnimationClip climbHangOneHandL;
        public AnimationClip climbHangOneHandR;
        public AnimationClip climbUp;
        public AnimationClip climbVault;
        public AnimationClip climbIdle;
        public AnimationClip climbWall;
        public AnimationClip climbWallDown;
        public AnimationClip climbWallLeft;
        public AnimationClip climbWallRight;
        public AnimationClip climbShimmyLeft;
        public AnimationClip climbShimmyRight;

        public float climbGrabContactTime = 7f / 30f;
        public float climbLipOffsetOut = 0.3644f;
        public float climbLipOffsetY = 1.7335f;
        public float climbTopLandingInset = 0.4527f;
        public float climbWallStandOff = 0.40f;
        public float climbWallStrideMeters = 1.4604f;
        public float climbSideStrideMeters = 0.541f;

        public int climbUpLastFrame = 92;
        public float[] climbUpRootTimes;
        public float[] climbUpCurve;
        public float[] climbFwdCurve;
        public float[] climbToeFloor;

        public int climbVaultLastFrame = 34;
        public float[] climbVaultUpCurve;
        public float[] climbVaultFwdCurve;

        [Header("Ledge Push-Off 180 Jump")]
        public AnimationClip ledgePushOff;
        public AnimationClip ledgePushOffMirror;
        public float[] ledgePushOffYawCurve;
        public float ledgePushOffYawDeltaDeg = -180f;

        [Header("Stylized Anime Mid-Air Aerial Bow-Draw Volley + CCW Twist (Evolved Sprint Aerial — 2 Random Variants)")]
        public AnimationClip runningFlipKick;
        public AnimationClip runningFlipKickAlt;
        public int runningFlipKickLastFrame = 44;
        public int runningFlipKickTakeoffFrame = 4;
        public int runningFlipKickFlipApexFrame = 11;
        public int runningFlipKickContactFrame = 18;
        public int runningFlipKickFollowThroughFrame = 27;
        public int runningFlipKickLandFrame = 39;
        public float runningFlipKickAuthoredUpMax = 0.495f;
        public Vector3 runningFlipKickContactLocalOffset = new(-0.2184f, 2.1172f, 0.9143f);
        public Vector3 runningFlipKickAltContactLocalOffset = new(-0.2940f, 2.0489f, 0.8503f);
        public Vector2[] runningFlipKickRoot;
        public Vector2[] runningFlipKickAltRoot;
        public float[] runningFlipKickUpCurve;

        [Header("Stylized Grounded Pivot Wind-Up CCW Tornado Kick (Evolved Sprint Grounded — 2 Random Variants)")]
        public AnimationClip groundedTornadoKick;
        public AnimationClip groundedTornadoKickAlt;
        public int groundedTornadoKickLastFrame = 67;
        public int groundedTornadoKickPivotFrame = 10;
        public int groundedTornadoKickTakeoffFrame = 28;
        public int groundedTornadoKickContactFrame = 40;
        public int groundedTornadoKickFollowThroughFrame = 48;
        public int groundedTornadoKickLandFrame = 60;
        public Vector3 groundedTornadoKickContactLocalOffset = new(-0.2184f, 2.1172f, 0.9143f);
        public Vector3 groundedTornadoKickAltContactLocalOffset = new(-0.2940f, 2.0489f, 0.8503f);
        public Vector2[] groundedTornadoKickRoot;
        public Vector2[] groundedTornadoKickAltRoot;

        [Header("After-Kick Parkour Shoulder-Roll Recovery")]
        public AnimationClip flipKickRecovery;
        public int flipKickRecoveryLastFrame = 45;
        public int flipKickRecoveryRollStartFrame = 7;
        public int flipKickRecoveryRollApexFrame = 18;
        public int flipKickRecoveryHandPushFrame = 29;
        public int flipKickRecoveryCancelFrame = 37;
        public Vector2[] flipKickRecoveryRoot;

        [Header("Stylized Anime Flying Knee -> Diagonal Downward Meteor Smash (84f Sakuga -> Roll Dive)")]
        public AnimationClip dekuSmashPunch;
        public int dekuSmashPunchLastFrame = 83;
        public int dekuSmashPunchCrouchFrame = 11;
        public int dekuSmashPunchTakeoffFrame = 18;
        public int dekuSmashPunchWindupApexFrame = 40;
        public int dekuSmashPunchContactFrame = 48;
        public int dekuSmashPunchFollowThroughFrame = 56;
        public int dekuSmashPunchLandFrame = 74;
        public Vector3 dekuSmashPunchContactLocalOffset = new(0.0313f, 1.2042f, 1.0098f);
        public Vector2[] dekuSmashPunchRoot;

        [Header("Grounded LMB Kick Combo (Low -> High -> Tornado Finisher)")]
        public GroundKickClipData lowKick = new();
        public GroundKickClipData highKick = new();
        public AnimationClip comboTornadoKick;
        public int comboTornadoKickLastFrame = 71;
        public int comboTornadoKickPivotFrame = 6;
        public int comboTornadoKickTakeoffFrame = 18;
        public int comboTornadoKickContactFrame = 29;
        public int comboTornadoKickFollowThroughFrame = 37;
        public int comboTornadoKickLandFrame = 47;
        public Vector3 comboTornadoKickContactLocalOffset = new(-0.3351f, 2.1419f, 0.8501f);
        public Vector2[] comboTornadoKickRoot;

        [Header("360 Backflip Stunt Test (Key.B)")]
        public AnimationClip backflip360;

        [Header("Lock-On Perfect Duck, Limbo, Block & Acrobatic Step (Key.F)")]
        public AnimationClip dodgeDuck;
        public AnimationClip dodgeDuckMirror;
        public int dodgeDuckLastFrame = 78;
        public int dodgeDuckCancelFrame = 10;
        public Vector2[] dodgeDuckRoot;
        public AnimationClip dodgeDuckAlt;
        public AnimationClip dodgeDuckAltMirror;
        public int dodgeDuckAltLastFrame = 78;
        public int dodgeDuckAltCancelFrame = 10;
        public Vector2[] dodgeDuckAltRoot;
        public AnimationClip dodgeSkid;
        public AnimationClip dodgeSkidMirror;
        public int dodgeSkidLastFrame = 78;
        public int dodgeSkidCancelFrame = 10;
        public Vector2[] dodgeSkidRoot;
        public AnimationClip dodgeSkidAlt;
        public AnimationClip dodgeSkidAltMirror;
        public int dodgeSkidAltLastFrame = 78;
        public int dodgeSkidAltCancelFrame = 10;
        public Vector2[] dodgeSkidAltRoot;
        public AnimationClip dodgeSkidFwd;
        public AnimationClip dodgeSkidFwdMirror;
        public int dodgeSkidFwdLastFrame = 78;
        public int dodgeSkidFwdCancelFrame = 10;
        public Vector2[] dodgeSkidFwdRoot;
        public AnimationClip dodgeSkidBackDiag;
        public AnimationClip dodgeSkidBackDiagMirror;
        public int dodgeSkidBackDiagLastFrame = 78;
        public int dodgeSkidBackDiagCancelFrame = 10;
        public Vector2[] dodgeSkidBackDiagRoot;
        public AnimationClip dodgeMacaco;
        public AnimationClip dodgeMacacoMirror;
        public int dodgeMacacoLastFrame = 55;
        public int dodgeMacacoCancelFrame = 30;
        public Vector2[] dodgeMacacoRoot;
        public float[] dodgeMacacoYawCurve;
        public float dodgeMacacoYawDeltaDeg = 0f;
        public AnimationClip lockDiveRoll;
        public int lockDiveRollLastFrame = 63;
        public int lockDiveRollCancelFrame = 50;
        public Vector2[] lockDiveRollRoot;
        public AnimationClip lockDiveTwistFlip;
        public int lockDiveTwistFlipLastFrame = 53;
        public int lockDiveTwistFlipCancelFrame = 39;
        public Vector2[] lockDiveTwistFlipRoot;
        public AnimationClip lockPerfectJump;
        public int lockPerfectJumpLastFrame = 51;
        public int lockPerfectJumpCancelFrame = 37;
        public AnimationClip lockAirCorkscrewStart;
        public int lockAirCorkscrewStartLastFrame = 13;
        public AnimationClip lockAirCorkscrew;
        public int lockAirCorkscrewLastFrame = 12;
        public int lockAirCorkscrewCancelFrame = 0;
        public Vector2[] lockAirCorkscrewRoot;
        public AnimationClip lockAirCorkscrewLand;
        public int lockAirCorkscrewLandLastFrame = 34;
        public int lockAirCorkscrewLandTouchdownFrame = 14;
        public int lockAirCorkscrewLandCancelFrame = 23;
        public AnimationClip lockAirEvade;
        public int lockAirEvadeLastFrame = 46;
        public int lockAirEvadeCancelFrame = 34;
        public Vector2[] lockAirEvadeRoot;
        public AnimationClip perfectCounterThrow;
        public AnimationClip perfectCounterThrowMirror;
        public int perfectCounterThrowLastFrame = 59;
        public int perfectCounterThrowCatchFrame = 8;
        public int perfectCounterThrowReleaseFrame = 36;
        public int perfectCounterThrowCancelFrame = 50;
        public Vector2[] perfectCounterThrowRoot;
        public AnimationClip perfectCounterSlip;
        public AnimationClip perfectCounterSlipMirror;
        public int perfectCounterSlipLastFrame = 39;
        public int perfectCounterSlipCancelFrame = 30;
        public Vector2[] perfectCounterSlipRoot;
        public AnimationClip dodgeLimbo;
        public AnimationClip dodgeLimboMirror;
        public int dodgeLimboLastFrame = 78;
        public int dodgeLimboCancelFrame = 10;
        public Vector2[] dodgeLimboRoot;
        public AnimationClip blockCenter;
        public int blockCenterLastFrame = 35;
        public int blockCenterCancelFrame = 20;
        public Vector2[] blockCenterRoot;
        public AnimationClip dodgeStep;
        public AnimationClip dodgeStepMirror;
        public int dodgeStepLastFrame = 78;
        public int dodgeStepCancelFrame = 10;
        public Vector2[] dodgeStepRoot;
        public AnimationClip dodgeStepBack;
        public AnimationClip dodgeStepBackMirror;
        public int dodgeStepBackLastFrame = 38;
        public int dodgeStepBackCancelFrame = 18;
        public Vector2[] dodgeStepBackRoot;
        public AnimationClip dodgeStepFwd;
        public AnimationClip dodgeStepFwdMirror;
        public int dodgeStepFwdLastFrame = 38;
        public int dodgeStepFwdCancelFrame = 18;
        public Vector2[] dodgeStepFwdRoot;
        public AnimationClip dodgeStepFreeFwd;
        public int dodgeStepFreeFwdLastFrame = 38;
        public int dodgeStepFreeFwdCancelFrame = 18;
        public Vector2[] dodgeStepFreeFwdRoot;
        public AnimationClip dodgeStepLeft;
        public AnimationClip dodgeStepRight;
        public int dodgeStepLeftLastFrame = 38;
        public int dodgeStepLeftCancelFrame = 18;
        public Vector2[] dodgeStepLeftRoot;
        public AnimationClip dodgeStepFwdDiag;
        public AnimationClip dodgeStepFwdDiagMirror;
        public int dodgeStepFwdDiagLastFrame = 39;
        public int dodgeStepFwdDiagCancelFrame = 20;
        public Vector2[] dodgeStepFwdDiagRoot;

        [Header("Pre-Baked Phase Match & End-Pose Tables (Auto-Built by Importer)")]
        public List<ClipPoseSamples> poseSamples = new();

        private Dictionary<CharacterClipId, ClipPoseSamples> poseLookup;

        public AnimationClip GetClip(CharacterClipId id)
        {
            switch (id)
            {
                case CharacterClipId.Idle: return idle;
                case CharacterClipId.Jog: return jog;
                case CharacterClipId.Run: return run;
                case CharacterClipId.Sprint: return sprint;
                case CharacterClipId.Stop: return stop;
                case CharacterClipId.StopMirror: return stopMirror;
                case CharacterClipId.Turn180: return turn180;
                case CharacterClipId.Jump: return jump;
                case CharacterClipId.JumpMirror: return jumpMirror;
                case CharacterClipId.JumpBig: return jumpBig;
                case CharacterClipId.JumpBigMirror: return jumpBigMirror;
                case CharacterClipId.JumpIdle: return jumpIdle;
                case CharacterClipId.JumpIdleMirror: return jumpIdleMirror;
                case CharacterClipId.JumpWalk: return jumpWalk;
                case CharacterClipId.JumpWalkMirror: return jumpWalkMirror;
                case CharacterClipId.FallIdle: return fallIdle;
                case CharacterClipId.FallIdleMirror: return fallIdleMirror;
                case CharacterClipId.FallRun: return fallRun;
                case CharacterClipId.FallRunMirror: return fallRunMirror;
                case CharacterClipId.MediumLand: return mediumLand;
                case CharacterClipId.MediumLandMirror: return mediumLandMirror;
                case CharacterClipId.HardLand: return hardLand;
                case CharacterClipId.Roll: return roll;
                case CharacterClipId.LockRunF: return lockRunF;
                case CharacterClipId.LockRunB: return lockRunB;
                case CharacterClipId.LockRunL: return lockRunL;
                case CharacterClipId.LockRunR: return lockRunR;
                case CharacterClipId.LockIdle: return lockIdle;
                case CharacterClipId.LockJogB: return lockJogB;
                case CharacterClipId.LockJogL: return lockJogL;
                case CharacterClipId.LockJogR: return lockJogR;
                case CharacterClipId.LockJogFL: return lockJogFL;
                case CharacterClipId.LockJogFR: return lockJogFR;
                case CharacterClipId.LockJogBL: return lockJogBL;
                case CharacterClipId.LockJogBR: return lockJogBR;
                case CharacterClipId.ClimbGrab: return climbGrab;
                case CharacterClipId.ClimbWallGrab: return climbWallGrab;
                case CharacterClipId.ClimbHang: return climbHang;
                case CharacterClipId.ClimbUp: return climbUp;
                case CharacterClipId.ClimbVault: return climbVault;
                case CharacterClipId.ClimbIdle: return climbIdle;
                case CharacterClipId.ClimbWall: return climbWall;
                case CharacterClipId.ClimbWallDown: return climbWallDown;
                case CharacterClipId.ClimbWallLeft: return climbWallLeft;
                case CharacterClipId.ClimbWallRight: return climbWallRight;
                case CharacterClipId.ClimbShimmyLeft: return climbShimmyLeft;
                case CharacterClipId.ClimbShimmyRight: return climbShimmyRight;
                case CharacterClipId.LedgePushOff: return ledgePushOff;
                case CharacterClipId.LedgePushOffMirror: return ledgePushOffMirror;
                case CharacterClipId.ClimbHangOneHandL: return climbHangOneHandL;
                case CharacterClipId.ClimbHangOneHandR: return climbHangOneHandR;
                case CharacterClipId.RunningFlipKick: return runningFlipKick;
                case CharacterClipId.RunningFlipKickAlt: return runningFlipKickAlt;
                case CharacterClipId.FlipKickRecovery: return flipKickRecovery;
                case CharacterClipId.GroundedTornadoKick: return groundedTornadoKick;
                case CharacterClipId.GroundedTornadoKickAlt: return groundedTornadoKickAlt;
                case CharacterClipId.DekuSmashPunch: return dekuSmashPunch;
                case CharacterClipId.LowKick: return lowKick?.clip;
                case CharacterClipId.HighKick: return highKick?.clip;
                case CharacterClipId.ComboTornadoKick: return comboTornadoKick;
                case CharacterClipId.Backflip360: return backflip360;
                case CharacterClipId.DodgeDuck: return dodgeDuck;
                case CharacterClipId.DodgeDuckMirror: return dodgeDuckMirror;
                case CharacterClipId.DodgeDuckAlt: return dodgeDuckAlt;
                case CharacterClipId.DodgeDuckAltMirror: return dodgeDuckAltMirror;
                case CharacterClipId.DodgeSkid: return dodgeSkid;
                case CharacterClipId.DodgeSkidMirror: return dodgeSkidMirror;
                case CharacterClipId.DodgeSkidAlt: return dodgeSkidAlt;
                case CharacterClipId.DodgeSkidAltMirror: return dodgeSkidAltMirror;
                case CharacterClipId.DodgeSkidFwd: return dodgeSkidFwd;
                case CharacterClipId.DodgeSkidFwdMirror: return dodgeSkidFwdMirror;
                case CharacterClipId.DodgeSkidBackDiag: return dodgeSkidBackDiag;
                case CharacterClipId.DodgeSkidBackDiagMirror: return dodgeSkidBackDiagMirror;
                case CharacterClipId.DodgeMacaco: return dodgeMacaco;
                case CharacterClipId.DodgeMacacoMirror: return dodgeMacacoMirror;
                case CharacterClipId.LockDiveRoll: return lockDiveRoll;
                case CharacterClipId.LockDiveTwistFlip: return lockDiveTwistFlip;
                case CharacterClipId.LockPerfectJump: return lockPerfectJump;
                case CharacterClipId.LockAirCorkscrew: return lockAirCorkscrew;
                case CharacterClipId.LockAirCorkscrewStart: return lockAirCorkscrewStart;
                case CharacterClipId.LockAirCorkscrewLand: return lockAirCorkscrewLand;
                case CharacterClipId.LockAirEvade: return lockAirEvade;
                case CharacterClipId.PerfectCounterThrow: return perfectCounterThrow;
                case CharacterClipId.PerfectCounterThrowMirror: return perfectCounterThrowMirror;
                case CharacterClipId.PerfectCounterSlip: return perfectCounterSlip;
                case CharacterClipId.PerfectCounterSlipMirror: return perfectCounterSlipMirror;
                case CharacterClipId.DodgeLimbo: return dodgeLimbo;
                case CharacterClipId.DodgeLimboMirror: return dodgeLimboMirror;
                case CharacterClipId.BlockCenter: return blockCenter;
                case CharacterClipId.DodgeStep: return dodgeStep;
                case CharacterClipId.DodgeStepMirror: return dodgeStepMirror;
                case CharacterClipId.DodgeStepBack: return dodgeStepBack;
                case CharacterClipId.DodgeStepBackMirror: return dodgeStepBackMirror;
                case CharacterClipId.DodgeStepFwd: return dodgeStepFwd;
                case CharacterClipId.DodgeStepFwdMirror: return dodgeStepFwdMirror;
                case CharacterClipId.DodgeStepFreeFwd: return dodgeStepFreeFwd;
                case CharacterClipId.DodgeStepLeft: return dodgeStepLeft;
                case CharacterClipId.DodgeStepRight: return dodgeStepRight;
                case CharacterClipId.DodgeStepFwdDiag: return dodgeStepFwdDiag;
                case CharacterClipId.DodgeStepFwdDiagMirror: return dodgeStepFwdDiagMirror;
                default: return null;
            }
        }

        public float GetDuration(CharacterClipId id, float fallback = 0.7f)
        {
            AnimationClip clip = GetClip(id);
            return clip != null && clip.length > 0.001f ? clip.length : fallback;
        }

        public ClipPoseSamples GetPoseSamples(CharacterClipId id)
        {
            if (poseLookup == null)
            {
                poseLookup = new Dictionary<CharacterClipId, ClipPoseSamples>();
                if (poseSamples != null)
                {
                    for (int i = 0; i < poseSamples.Count; i++)
                    {
                        if (poseSamples[i] != null)
                        {
                            poseLookup[poseSamples[i].clipId] = poseSamples[i];
                        }
                    }
                }
            }

            poseLookup.TryGetValue(id, out ClipPoseSamples found);
            return found;
        }

        public void InvalidateCache()
        {
            poseLookup = null;
        }

        public static Vector2 SampleRoot2D(Vector2[] track, float norm)
        {
            if (track == null || track.Length == 0) return Vector2.zero;
            if (track.Length == 1) return track[0];
            int last = track.Length - 1;
            float x = Mathf.Clamp01(norm) * last;
            int i0 = Mathf.FloorToInt(x);
            int i1 = Mathf.Min(last, i0 + 1);
            float f = x - i0;
            return Vector2.LerpUnclamped(track[i0], track[i1], f);
        }

        public static float SampleCurve(float[] curve, float norm, float fallback = 0f)
        {
            if (curve == null || curve.Length == 0) return fallback;
            if (curve.Length == 1) return curve[0];
            int last = curve.Length - 1;
            float x = Mathf.Clamp01(norm) * last;
            int i0 = Mathf.FloorToInt(x);
            int i1 = Mathf.Min(last, i0 + 1);
            float f = x - i0;
            return Mathf.LerpUnclamped(curve[i0], curve[i1], f);
        }

        public static float SampleCurveByFrame(float[] curve, float frameFloat, float fallback = 0f)
        {
            if (curve == null || curve.Length == 0) return fallback;
            if (curve.Length == 1) return curve[0];
            int last = curve.Length - 1;
            float clamped = Mathf.Clamp(frameFloat, 0f, last);
            int i0 = Mathf.FloorToInt(clamped);
            int i1 = Mathf.Min(last, i0 + 1);
            float f = clamped - i0;
            return Mathf.LerpUnclamped(curve[i0], curve[i1], f);
        }
    }
}
