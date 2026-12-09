using System;
using System.Collections.Generic;
using UnityEngine;

namespace Niko.Locomotion
{
    public enum NikoClipId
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
    }

    [Serializable]
    public sealed class NikoClipPoseSamples
    {
        public NikoClipId clipId;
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
    [CreateAssetMenu(fileName = "NikoAnimationLibrary", menuName = "Niko/Animation Library")]
    public sealed class NikoAnimationLibrary : ScriptableObject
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

        [Header("Lock-On 4-Dir Run Strafes")]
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

        [Header("Stylized Anime Mid-Air Aerial Bow-Draw Volley + CCW Twist (Evolved Sprint Aerial)")]
        public AnimationClip runningFlipKick;
        public int runningFlipKickLastFrame = 44;
        public int runningFlipKickTakeoffFrame = 4;
        public int runningFlipKickFlipApexFrame = 11;
        public int runningFlipKickContactFrame = 18;
        public int runningFlipKickFollowThroughFrame = 27;
        public int runningFlipKickLandFrame = 39;
        public float runningFlipKickAuthoredUpMax = 0.495f;
        public Vector3 runningFlipKickContactLocalOffset = new(-0.2940f, 2.0489f, 0.8503f);
        public Vector2[] runningFlipKickRoot;
        public float[] runningFlipKickUpCurve;

        [Header("Stylized Grounded Pivot Wind-Up CCW Tornado Kick (Evolved Sprint Grounded)")]
        public AnimationClip groundedTornadoKick;
        public int groundedTornadoKickLastFrame = 67;
        public int groundedTornadoKickPivotFrame = 10;
        public int groundedTornadoKickTakeoffFrame = 28;
        public int groundedTornadoKickContactFrame = 40;
        public int groundedTornadoKickFollowThroughFrame = 48;
        public int groundedTornadoKickLandFrame = 60;
        public Vector3 groundedTornadoKickContactLocalOffset = new(-0.2940f, 2.0489f, 0.8503f);
        public Vector2[] groundedTornadoKickRoot;

        [Header("After-Kick Parkour Shoulder-Roll Recovery")]
        public AnimationClip flipKickRecovery;
        public int flipKickRecoveryLastFrame = 45;
        public int flipKickRecoveryRollStartFrame = 7;
        public int flipKickRecoveryRollApexFrame = 18;
        public int flipKickRecoveryHandPushFrame = 29;
        public int flipKickRecoveryCancelFrame = 37;
        public Vector2[] flipKickRecoveryRoot;

        [Header("Pre-Baked Phase Match & End-Pose Tables (Auto-Built by Importer)")]
        public List<NikoClipPoseSamples> poseSamples = new();

        private Dictionary<NikoClipId, NikoClipPoseSamples> poseLookup;

        public AnimationClip GetClip(NikoClipId id)
        {
            switch (id)
            {
                case NikoClipId.Idle: return idle;
                case NikoClipId.Jog: return jog;
                case NikoClipId.Run: return run;
                case NikoClipId.Sprint: return sprint;
                case NikoClipId.Stop: return stop;
                case NikoClipId.StopMirror: return stopMirror;
                case NikoClipId.Turn180: return turn180;
                case NikoClipId.Jump: return jump;
                case NikoClipId.JumpMirror: return jumpMirror;
                case NikoClipId.JumpBig: return jumpBig;
                case NikoClipId.JumpBigMirror: return jumpBigMirror;
                case NikoClipId.JumpIdle: return jumpIdle;
                case NikoClipId.JumpIdleMirror: return jumpIdleMirror;
                case NikoClipId.JumpWalk: return jumpWalk;
                case NikoClipId.JumpWalkMirror: return jumpWalkMirror;
                case NikoClipId.FallIdle: return fallIdle;
                case NikoClipId.FallIdleMirror: return fallIdleMirror;
                case NikoClipId.FallRun: return fallRun;
                case NikoClipId.FallRunMirror: return fallRunMirror;
                case NikoClipId.MediumLand: return mediumLand;
                case NikoClipId.MediumLandMirror: return mediumLandMirror;
                case NikoClipId.HardLand: return hardLand;
                case NikoClipId.Roll: return roll;
                case NikoClipId.LockRunF: return lockRunF;
                case NikoClipId.LockRunB: return lockRunB;
                case NikoClipId.LockRunL: return lockRunL;
                case NikoClipId.LockRunR: return lockRunR;
                case NikoClipId.ClimbGrab: return climbGrab;
                case NikoClipId.ClimbWallGrab: return climbWallGrab;
                case NikoClipId.ClimbHang: return climbHang;
                case NikoClipId.ClimbUp: return climbUp;
                case NikoClipId.ClimbVault: return climbVault;
                case NikoClipId.ClimbIdle: return climbIdle;
                case NikoClipId.ClimbWall: return climbWall;
                case NikoClipId.ClimbWallDown: return climbWallDown;
                case NikoClipId.ClimbWallLeft: return climbWallLeft;
                case NikoClipId.ClimbWallRight: return climbWallRight;
                case NikoClipId.ClimbShimmyLeft: return climbShimmyLeft;
                case NikoClipId.ClimbShimmyRight: return climbShimmyRight;
                case NikoClipId.LedgePushOff: return ledgePushOff;
                case NikoClipId.LedgePushOffMirror: return ledgePushOffMirror;
                case NikoClipId.ClimbHangOneHandL: return climbHangOneHandL;
                case NikoClipId.ClimbHangOneHandR: return climbHangOneHandR;
                case NikoClipId.RunningFlipKick: return runningFlipKick;
                case NikoClipId.FlipKickRecovery: return flipKickRecovery;
                case NikoClipId.GroundedTornadoKick: return groundedTornadoKick;
                default: return null;
            }
        }

        public float GetDuration(NikoClipId id, float fallback = 0.7f)
        {
            AnimationClip clip = GetClip(id);
            return clip != null && clip.length > 0.001f ? clip.length : fallback;
        }

        public NikoClipPoseSamples GetPoseSamples(NikoClipId id)
        {
            if (poseLookup == null)
            {
                poseLookup = new Dictionary<NikoClipId, NikoClipPoseSamples>();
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

            poseLookup.TryGetValue(id, out NikoClipPoseSamples found);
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
