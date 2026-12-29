using System;
using System.Collections.Generic;
using EtherealStar.Character;
using EtherealStar.Locomotion;
using EtherealStar.Vfx;
using UnityEngine;
using EtherealStar.CameraRig;
using EtherealStar.Diagnostics;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Decoupled combat / attack action sub-controller running on Niko's existing single-clock
    /// PlayableGraph without mixing attack logic into core movement sub-controllers.
    ///
    /// Two Evolved-Sprint Tornado Kick variants on the same trigger (Key.K):
    /// 1. Grounded Tornado Kick (GroundedTornadoKick): triggered while GROUNDED in Evolved Sprint.
    ///    Performs the @jankyanims planted-foot CCW pivot wind-up (f00..f18) on the floor, launches
    ///    upward at takeoffFrame, strikes dead-center forward (f30) with 45ms hitstop, carries full
    ///    continuous CCW rotational leg follow-through, and transitions seamlessly into FlipKickRecovery.
    /// 2. Mid-Air Tornado Kick (RunningFlipKick): triggered while MID-AIR out of an Evolved Sprint
    ///    jump/fall (max once per airtime). Performs an instant aerial CCW spin, dead-center forward
    ///    volley strike (f23) with 45ms hitstop, continuous CCW leg follow-through, and hands off to
    ///    FlipKickRecovery on touchdown or FallRun if still high in the air.
    /// </summary>
    public sealed class CharacterAttackController
    {
        private const float EntryBlendSec = 0.065f;
        private const float ComboChainBlendSec = 0.040f;
        private const float ComboLateChainBlendSec = 0.095f;
        private const float ComboLateChainGraceSec = 0.22f;
        private const float ComboRecoveryMoveCancelSec = 0.18f;
        private const float ComboIdleExitBlendSec = 0.055f;
        private const float ExitBlendSec = 0.12f;
        private const float ImpactHitstopSec = 0.045f;
        private const float LowKickHitstopSec = 0.038f;
        private const float HighKickHitstopSec = 0.048f;
        private const float ComboTornadoHitstopSec = 0.068f;
        private const float DekuImpactHitstopSec = 0.072f;
        private const float DekuContactStrikeRadius = 0.60f;
        private const float DekuContactForwardReach = 0.50f;
        private const float DekuContactDownwardSweep = 0.68f;
        private const float DekuPostImpactFallBlendSec = 0.24f;
        private const float DekuPostImpactMaxFallSec = 1.35f;
        private const float DekuPostImpactLandDurSec = 1.05f;
        private const float DekuPostImpactLandCancelNorm = 0.56f;

        public enum PunchPostImpactPhase
        {
            None = 0,
            Hold = 1,
            Falling = 2,
            LandedRecovery = 3,
        }
        private const float LaunchUpPopMinVy = 4.6f;
        private const float LaunchUpPopCarry = 0.32f;
        private const float GroundedLaunchUpVy = 8.4f;
        private const float ComboTornadoLaunchUpVy = 6.8f;
        private const float ComboTornadoHorizSpeed = 3.6f;
        private const float DekuLaunchUpVy = 8.4f;
        private const float MinLaunchHorizSpeed = 8.4f;
        private const float MaxLaunchHorizSpeed = 11.2f;
        private const float TouchdownEnableNorm = 0.84f;
        private const float MaxLandingWaitSec = 0.28f;

        public readonly struct SegmentedSquashStretch
        {
            public readonly float PelvisSy;
            public readonly float SpineSy;
            public readonly float RightLegSy;
            public readonly float LeftLegSy;
            public readonly float ArmsSy;

            public SegmentedSquashStretch(float pelvisSy, float spineSy, float rightLegSy, float leftLegSy, float armsSy)
            {
                PelvisSy = pelvisSy;
                SpineSy = spineSy;
                RightLegSy = rightLegSy;
                LeftLegSy = leftLegSy;
                ArmsSy = armsSy;
            }
        }

        private static readonly string[] DrivenScaleBones =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Head",
            "RightUpLeg", "RightLeg", "RightFoot",
            "LeftUpLeg", "LeftLeg",
            "LeftArm", "LeftForeArm", "RightArm", "RightForeArm",
        };

        private static readonly Color StrikeSmearSheen = new(0.32f, 0.24f, 0.16f, 1f);
        private static readonly Color DekuSmearSheen = new(0.95f, 0.36f, 0.24f, 1f);

        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly CharacterAnimationLibrary library;
        private readonly PoseInertiaBridge poseInertia;
        private readonly CharacterStrideClock strideClock;
        private readonly Dictionary<string, Quaternion> tempMatchQuats = new(16);
        private readonly List<Renderer> confirmedHitRendererScratch = new(24);

        private float launchHorizSpeed;
        private bool smearWasDriven;
        private bool boneScaleWasDriven;
        private bool attackGroundedWindup;
        private bool attackPivotDustFired;
        private float prevGroundedRootFwd;
        private float prevRecoveryRootFwd;
        private bool recRollDustFired;
        private bool recApexDustFired;
        private bool recHandPushFired;
        private bool recoveryWallBlocked;
        private int comboClicks;
        private Transform punchLockTarget;
        private float punchLaunchUpVy = DekuLaunchUpVy;
        private float punchTargetSurfaceRadius;
        private bool punchContactBraked;
        private int nextConfirmedHitId;
        private PunchPostImpactPhase punchPostImpactPhase;
        private float punchPostImpactHoldNorm;
        private float punchPostImpactFallElapsed;
        private float punchPostImpactHorizSpeed;
        private float punchPostImpactLandTimer;
        private float punchPostImpactLandDur = DekuPostImpactLandDurSec;
        private CharacterClipId punchPostImpactLandClip = CharacterClipId.HardLand;
        private Vector3 punchImpactRootPos;

        public PunchPostImpactPhase ActivePunchPostImpactPhase => punchPostImpactPhase;
        public Vector3 LastPunchImpactRootPos => punchImpactRootPos;

        /// <summary>
        /// Fired once per attack at the clip's authored contact frame (worldImpactPos, worldAttackDir).
        /// For <c>DekuSmashPunch</c>, fires strictly on confirmed physical target contact.
        /// </summary>
        public event Action<Vector3, Vector3> OnAttackImpact;

        /// <summary>
        /// Fired strictly once per attack when the strike physically connects with a valid combat
        /// target (never fired on missed swings). Carries the confirmed target, contact position,
        /// surface normal, attack direction, renderers, and target reaction report.
        /// </summary>
        public event Action<ConfirmedCombatHit> OnAttackConfirmedHit;

        /// <summary>
        /// Fired once when a strike reaches its contact frame without connecting with any valid target.
        /// </summary>
        public event Action<CharacterClipId> OnAttackMissed;

        /// <summary>
        /// Fired when an attack starts (worldStartPos, worldDir, timeToImpactSec, predictedImpactWorldPos).
        /// </summary>
        public event Action<Vector3, Vector3, float, Vector3> OnAttackStarted;

        public CharacterAttackController(
            CharacterLocomotionState locoState,
            CharacterLocomotionConfig config,
            CharacterAnimationLibrary animLibrary,
            PoseInertiaBridge inertia,
            CharacterStrideClock clock)
        {
            state = locoState;
            cfg = config;
            library = animLibrary;
            poseInertia = inertia;
            strideClock = clock;
        }

        public static bool IsGroundedAttackClip(CharacterClipId clip)
        {
            return clip == CharacterClipId.GroundedTornadoKick || clip == CharacterClipId.GroundedTornadoKickAlt;
        }

        public static bool IsMidAirAttackClip(CharacterClipId clip)
        {
            return clip == CharacterClipId.RunningFlipKick || clip == CharacterClipId.RunningFlipKickAlt;
        }

        public static bool IsSmashPunchClip(CharacterClipId clip)
        {
            return clip == CharacterClipId.DekuSmashPunch;
        }

        public static bool IsComboTornadoClip(CharacterClipId clip)
        {
            return clip == CharacterClipId.ComboTornadoKick;
        }

        private CharacterClipId ChooseGroundedClip()
        {
            bool hasPrimary = library != null && library.GetClip(CharacterClipId.GroundedTornadoKick) != null;
            bool hasAlt = library != null && library.GetClip(CharacterClipId.GroundedTornadoKickAlt) != null;
            if (hasPrimary && hasAlt)
            {
                return UnityEngine.Random.value < 0.5f
                    ? CharacterClipId.GroundedTornadoKick
                    : CharacterClipId.GroundedTornadoKickAlt;
            }
            return hasPrimary ? CharacterClipId.GroundedTornadoKick : CharacterClipId.GroundedTornadoKickAlt;
        }

        private CharacterClipId ChooseMidAirClip()
        {
            bool hasPrimary = library != null && library.GetClip(CharacterClipId.RunningFlipKick) != null;
            bool hasAlt = library != null && library.GetClip(CharacterClipId.RunningFlipKickAlt) != null;
            if (hasPrimary && hasAlt)
            {
                return UnityEngine.Random.value < 0.5f
                    ? CharacterClipId.RunningFlipKick
                    : CharacterClipId.RunningFlipKickAlt;
            }
            return hasPrimary ? CharacterClipId.RunningFlipKick : CharacterClipId.RunningFlipKickAlt;
        }

        public string RejectReason(bool hasLockTarget)
        {
            if (library == null) return "no-clip";
            if (state.Attacking) return "busy-attack";
            if (state.IsInTraversal) return "busy-traversal";
            if (state.Rolling || state.Turning180 || state.HardLanding || state.MediumLanding) return "busy-special";
            if (hasLockTarget) return "lock";

            bool isGroundedFree = !state.Airborne && !state.Jumping && !state.Falling;
            if (isGroundedFree)
            {
                if (library.GetClip(CharacterClipId.GroundedTornadoKick) == null &&
                    library.GetClip(CharacterClipId.GroundedTornadoKickAlt) == null)
                {
                    return "no-clip";
                }
                bool groundedEvolved = state.GaitEvolved || state.EvolvedGraceT > 0f;
                if (!groundedEvolved) return "requires-evolved-sprint";
                return null;
            }

            if (library.GetClip(CharacterClipId.RunningFlipKick) == null &&
                library.GetClip(CharacterClipId.RunningFlipKickAlt) == null)
            {
                return "no-clip";
            }
            if (state.AttackAirUsed) return "air-used";

            bool inMidAirJump = state.Jumping && state.JumpAirborne && !state.JumpLanded;
            bool inMidAirFall = state.Falling && state.Airborne;
            if (!inMidAirJump && !inMidAirFall) return "not-airborne";

            bool fromEvolvedSprint = (inMidAirJump && state.JumpFromGait >= 2) ||
                                     (inMidAirFall && state.FallFromGait >= 2);
            if (!fromEvolvedSprint) return "requires-evolved-sprint";

            return null;
        }

        public bool RequestFlipKick(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            bool hasLockTarget)
        {
            string reason = RejectReason(hasLockTarget);
            if (reason != null)
            {
                DevLog.Event("Attack", "Reject", $"reason={reason} air={state.Airborne} evolved={state.GaitEvolved} jumpGait={state.JumpFromGait} fallGait={state.FallFromGait}");
                return false;
            }

            Vector3 dir;
            if (liveInput.sqrMagnitude > 0.04f)
            {
                dir = new Vector3(liveInput.x, 0f, liveInput.z).normalized;
            }
            else if (state.AirVel.sqrMagnitude > 0.04f)
            {
                dir = new Vector3(state.AirVel.x, 0f, state.AirVel.z).normalized;
            }
            else if (root != null)
            {
                dir = new Vector3(root.forward.x, 0f, root.forward.z);
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
            }
            else
            {
                dir = state.MoveDir.sqrMagnitude > 1e-4f
                    ? new Vector3(state.MoveDir.x, 0f, state.MoveDir.z).normalized
                    : Vector3.forward;
            }

            bool groundedVariant = !state.Airborne && !state.Jumping && !state.Falling;
            StartFlipKick(rig, root, dir, groundedVariant);
            return true;
        }

        private void StartFlipKick(
            CharacterRigController rig,
            Transform root,
            Vector3 dir,
            bool groundedVariant,
            CharacterClipId? previousClip = null)
        {
            float curHorizSpeed = Mathf.Max(
                state.SpeedMeter,
                new Vector2(state.AirVel.x, state.AirVel.z).magnitude,
                state.JumpEntrySpeed,
                state.FallEntrySpeed);
            launchHorizSpeed = Mathf.Clamp(
                Mathf.Max(curHorizSpeed, cfg != null ? cfg.sprintSpeed * 0.94f : 9.6f),
                MinLaunchHorizSpeed,
                MaxLaunchHorizSpeed);

            float startY = root != null ? root.position.y : 0f;
            float startVy = groundedVariant ? 0f : Mathf.Max(state.VelY * LaunchUpPopCarry, LaunchUpPopMinVy);

            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.Falling = false;
            state.FallWeight = 0f;
            state.Stopping = false;
            state.StopWeight = 0f;

            CharacterClipId chosenClip = groundedVariant ? ChooseGroundedClip() : ChooseMidAirClip();
            float fallbackDur = groundedVariant ? 1.1167f : 0.7333f;
            float clipDur = library.GetDuration(chosenClip, fallbackDur);

            state.Airborne = !groundedVariant;
            state.VelY = startVy;
            state.FallPeakY = groundedVariant ? startY : Mathf.Max(state.FallPeakY, startY);
            state.FallFromGait = 2;
            state.FallEntrySpeed = launchHorizSpeed;
            state.AirVel = groundedVariant ? Vector3.zero : (dir * launchHorizSpeed);

            float yaw = Mathf.Atan2(dir.x, dir.z);

            state.Attacking = true;
            state.AttackAirUsed = !groundedVariant;
            state.AttackClip = chosenClip;
            state.AttackTimer = 0f;
            state.AttackDur = Mathf.Max(0.25f, clipDur);
            state.AttackWeight = 1f;
            state.AttackDir = dir;
            state.AttackImpactFired = false;
            state.AttackConfirmedHit = false;
            state.AttackTakeoffFired = false;
            state.AttackLandFired = false;
            state.AttackHitstopT = 0f;
            state.AttackFromGait = 2;
            state.AttackInRecovery = false;
            state.YawRad = yaw;
            state.MoveDir = dir;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;
            state.ClimbLookWeight = 0f;

            attackGroundedWindup = groundedVariant;
            attackPivotDustFired = false;
            prevGroundedRootFwd = groundedVariant ? SampleGroundedKickRootForwardMeters(0f) : 0f;
            prevRecoveryRootFwd = 0f;
            recRollDustFired = false;
            recApexDustFired = false;
            recHandPushFired = false;
            recoveryWallBlocked = false;

            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            }

            if (previousClip == null || poseInertia?.CaptureClipEnd(library, previousClip.Value) != true)
            {
                poseInertia?.CaptureLive(rig);
            }
            poseInertia?.Play(groundedVariant ? "roll-out" : "jump-in", EntryBlendSec);

            // Predict exact 3D mid-air impact point at contactFrame so test ball / gameplay hooks align 1:1
            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset);
            float takeoffNorm = takeoffF / (float)lastF;
            float contactNorm = contactF / (float)lastF;
            float timeToImpact = contactNorm * state.AttackDur;
            Vector3 startPos = root != null ? root.position : Vector3.zero;
            Quaternion launchRot = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            Vector3 predictedRootAtContact = groundedVariant
                ? SimulateGroundedToAirTrajectory(startPos, dir, launchHorizSpeed, state.AttackDur, takeoffNorm, contactNorm)
                : SimulateAirTrajectoryToNorm(startPos, dir, startVy, launchHorizSpeed, state.AttackDur, 0f, contactNorm, contactNorm);
            Vector3 predictedImpactPos = predictedRootAtContact + launchRot * contactLocalOffset;

            OnAttackStarted?.Invoke(startPos, dir, timeToImpact, predictedImpactPos);
            DevLog.Action("Attack", "Start", $"clip={chosenClip} grounded={groundedVariant} dur={state.AttackDur:F2}s vy={startVy:F2} spd={launchHorizSpeed:F2}");
        }

        private static bool IsComboKick(CharacterClipId clip)
        {
            return clip == CharacterClipId.LowKick || clip == CharacterClipId.HighKick;
        }

        public bool RequestKickCombo(CharacterRigController rig, Transform root, Vector3 aim)
        {
            if (state.Attacking)
            {
                // Only these two kicks accept follow-ups. The finisher and other attacks own their recovery.
                if (!IsComboKick(state.AttackClip)) return false;

                GroundKickClipData activeKick = state.AttackClip == CharacterClipId.LowKick ? library?.lowKick : library?.highKick;
                float chainTime = GetComboChainTime(activeKick, state.AttackDur);

                // If Niko is already deep in the idle recovery settle (past the late-chain window),
                // allow an immediate fresh Hit 1 restart so idle recovery never delays the player!
                if (state.AttackTimer > chainTime + ComboLateChainGraceSec && library?.lowKick?.clip != null)
                {
                    Vector3 restartDir = ResolveComboAimDir(root, aim);
                    comboClicks = 1;
                    StartComboKick(rig, root, CharacterClipId.LowKick, library.lowKick, restartDir, isChainTransition: false);
                    return true;
                }

                if (comboClicks >= 3) return false;
                if (comboClicks == 1 && library.highKick?.clip == null) return false;
                if (comboClicks == 2 && library.comboTornadoKick == null && library.groundedTornadoKick == null && library.groundedTornadoKickAlt == null) return false;
                comboClicks++;
                return true;
            }

            if (library?.lowKick?.clip == null || state.Airborne || state.Falling ||
                state.Turning180 || state.IsInSpecialMove)
            {
                return false;
            }

            Vector3 dir = ResolveComboAimDir(root, aim);
            comboClicks = 1;
            StartComboKick(rig, root, CharacterClipId.LowKick, library.lowKick, dir);
            return true;
        }

        private Vector3 ResolveComboAimDir(Transform root, Vector3 aim)
        {
            aim.y = 0f;
            if (aim.sqrMagnitude <= 0.04f) aim = root != null ? root.forward : state.MoveDir;
            aim.y = 0f;
            return aim.sqrMagnitude > 1e-4f ? aim.normalized : Vector3.forward;
        }

        private static float GetComboChainTime(GroundKickClipData kick, float attackDur)
        {
            return kick != null && kick.chainTime > 0.05f && kick.chainTime < attackDur
                ? kick.chainTime
                : attackDur;
        }

        private void StartComboKick(
            CharacterRigController rig,
            Transform root,
            CharacterClipId clipId,
            GroundKickClipData kick,
            Vector3 dir,
            bool isChainTransition = false,
            float blendOverrideSec = -1f)
        {
            state.Attacking = true;
            state.AttackClip = clipId;
            state.AttackTimer = 0f;
            state.AttackDur = kick.clip.length;
            state.AttackWeight = 1f;
            state.AttackDir = dir;
            state.AttackImpactFired = false;
            state.AttackConfirmedHit = false;
            state.AttackTakeoffFired = false;
            state.AttackLandFired = false;
            state.AttackHitstopT = 0f;
            state.AttackAirUsed = false;
            state.AttackInRecovery = false;
            state.Stopping = false;
            state.StopWeight = 0f;
            state.MoveDir = dir;
            state.YawRad = Mathf.Atan2(dir.x, dir.z);
            state.SpeedMeter = 0f;
            state.AirVel = Vector3.zero;
            state.VelY = 0f;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;

            Quaternion rotation = Quaternion.LookRotation(dir);
            Vector3 start = root != null ? root.position : Vector3.zero;
            poseInertia?.CaptureLive(rig);
            if (root != null) root.rotation = rotation;
            float blendSec = blendOverrideSec >= 0f
                ? blendOverrideSec
                : (isChainTransition ? ComboChainBlendSec : EntryBlendSec);
            poseInertia?.Play("roll-out", blendSec);

            Vector3 contact = SampleComboRoot(kick, kick.contactTime / Mathf.Max(1e-4f, state.AttackDur)) + kick.contactLocalOffset;
            OnAttackStarted?.Invoke(start, dir, kick.contactTime, start + rotation * contact);
            DevLog.Action("Attack", "Start", $"clip={clipId} combo={comboClicks} dur={state.AttackDur:F2}s chain={isChainTransition}");
        }

        private void StartComboTornadoKick(
            CharacterRigController rig,
            Transform root,
            Vector3 dir,
            float blendOverrideSec = -1f)
        {
            float clipDur = library.GetDuration(CharacterClipId.ComboTornadoKick, 1.3500f);
            float yaw = Mathf.Atan2(dir.x, dir.z);
            float startY = root != null ? root.position.y : 0f;

            launchHorizSpeed = ComboTornadoHorizSpeed;

            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.Falling = false;
            state.FallWeight = 0f;
            state.Stopping = false;
            state.StopWeight = 0f;

            state.Airborne = false;
            state.VelY = 0f;
            state.FallPeakY = startY;
            state.FallFromGait = 1;
            state.FallEntrySpeed = launchHorizSpeed;
            state.AirVel = Vector3.zero;

            state.Attacking = true;
            state.AttackAirUsed = false;
            state.AttackClip = CharacterClipId.ComboTornadoKick;
            state.AttackTimer = 0f;
            state.AttackDur = Mathf.Max(0.35f, clipDur);
            state.AttackWeight = 1f;
            state.AttackDir = dir;
            state.AttackImpactFired = false;
            state.AttackConfirmedHit = false;
            state.AttackTakeoffFired = false;
            state.AttackLandFired = false;
            state.AttackHitstopT = 0f;
            state.AttackFromGait = 1;
            state.AttackInRecovery = false;
            state.YawRad = yaw;
            state.MoveDir = dir;
            state.SpeedMeter = 0f;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;
            state.ClimbLookWeight = 0f;

            attackGroundedWindup = true;
            attackPivotDustFired = false;
            prevGroundedRootFwd = SampleComboTornadoRootForwardMeters(0f);
            prevRecoveryRootFwd = 0f;
            recoveryWallBlocked = false;

            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            }

            // HighKick[chainFrame=35] (post-360-spin) is 0.0000-deg bone-matched to ComboTornadoKick[0]
            poseInertia?.CaptureLive(rig);
            poseInertia?.Play("roll-out", blendOverrideSec >= 0f ? blendOverrideSec : ComboChainBlendSec);

            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset);
            float takeoffNorm = takeoffF / (float)lastF;
            float contactNorm = contactF / (float)lastF;
            float timeToImpact = contactNorm * state.AttackDur;
            Vector3 startPos = root != null ? root.position : Vector3.zero;
            Quaternion launchRot = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            Vector3 predictedRootAtContact = SimulateComboTornadoTrajectory(startPos, dir, launchHorizSpeed, state.AttackDur, takeoffNorm, contactNorm);
            Vector3 predictedImpactPos = predictedRootAtContact + launchRot * contactLocalOffset;

            OnAttackStarted?.Invoke(startPos, dir, timeToImpact, predictedImpactPos);
            DevLog.Action("Attack", "Start", $"clip=ComboTornadoKick combo=3 dur={state.AttackDur:F2}s spd={launchHorizSpeed:F2}");
        }

        private Vector3 SampleComboRoot(GroundKickClipData kick, float norm)
        {
            Vector2 sample = CharacterAnimationLibrary.SampleRoot2D(kick.root, norm);
            return new Vector3(sample.y, 0f, sample.x) * library.modelToWorldScale;
        }

        private bool StepComboKick(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY,
            out float floorY)
        {
            CharacterClipId clipId = state.AttackClip;
            GroundKickClipData kick = clipId == CharacterClipId.LowKick ? library.lowKick : library.highKick;
            floorY = root != null ? root.position.y : 0f;
            if (state.AttackHitstopT > 0f)
            {
                state.AttackHitstopT = Mathf.Max(0f, state.AttackHitstopT - dt);
                return true;
            }

            float previousTime = state.AttackTimer;
            state.AttackTimer = Mathf.Min(previousTime + dt, state.AttackDur);
            bool impact = !state.AttackImpactFired && state.AttackTimer >= kick.contactTime;
            if (impact) state.AttackTimer = kick.contactTime;

            Quaternion rotation = Quaternion.LookRotation(state.AttackDir);
            Vector3 previous = SampleComboRoot(kick, previousTime / Mathf.Max(1e-4f, state.AttackDur));
            Vector3 current = SampleComboRoot(kick, state.AttackTimer / Mathf.Max(1e-4f, state.AttackDur));
            Vector3 delta = rotation * (current - previous);
            if (delta.sqrMagnitude > 1e-10f) moveRoot?.Invoke(delta);
            Vector3 pos = root != null ? root.position : new Vector3(0f, floorY, 0f);
            if (probeFloor != null &&
                (!probeFloor(pos, out floorY) || pos.y - floorY > (cfg != null ? cfg.ledgeDropThreshold : 0.35f)))
            {
                FinishComboKick(rig, clipId, reachedEnd: false);
                return false;
            }
            snapRootY?.Invoke(floorY);

            if (impact)
            {
                bool isHigh = clipId == CharacterClipId.HighKick;
                float hitstop = isHigh ? HighKickHitstopSec : LowKickHitstopSec;
                state.AttackImpactFired = true;
                state.AttackHitstopT = hitstop;
                if (root != null) pos = root.position;
                Vector3 contact = pos + rotation * kick.contactLocalOffset;
                Vector3 resolvedContact = TryResolveAndDispatchKickHit(
                    rig,
                    root,
                    contact,
                    clipId,
                    hitstop,
                    strikeRadius: isHigh ? 0.62f : 0.58f,
                    forwardReach: isHigh ? 0.82f : 0.78f,
                    downwardSweep: isHigh ? 0.16f : 0.14f,
                    impulseScale: isHigh ? 0.88f : 0.68f,
                    forceHeavyStagger: false);

                cameraImpulse?.AddShake(isHigh ? 0.22f : 0.14f);
                cameraImpulse?.AddVerticalImpact(isHigh ? 0.065f : 0.035f);
                rig?.CloakPhysics?.AddCloakGust(isHigh ? 0.95f : 0.65f);
                dustVfx?.SpawnBurst(new Vector3(pos.x, floorY, pos.z), DustBurstKind.Takeoff, state.AttackDir, isHigh ? 0.95f : 0.72f);
                OnAttackImpact?.Invoke(resolvedContact, state.AttackDir);
                DevLog.Event("Attack", "Impact", $"clip={clipId} t={kick.contactTime:F2}s hit={state.AttackConfirmedHit} pos={resolvedContact}");
                return true;
            }

            // Two-outcome branching at chainTime:
            //   1. Combo continues: transition directly at chainTime (0.0396-deg seam) skipping idle recovery!
            //      If clicked slightly after chainTime (within ComboLateChainGraceSec), chain immediately with a soft blend.
            //   2. Combo stops: play out the dedicated authored idle recovery (f21..f49 / f27..f54 -> 0.00-deg idle.json f00).
            float chainTime = GetComboChainTime(kick, state.AttackDur);
            float pastChain = Mathf.Max(0f, state.AttackTimer - chainTime);
            float lateBlend = Mathf.Lerp(
                ComboChainBlendSec,
                ComboLateChainBlendSec,
                Mathf.Clamp01(pastChain / Mathf.Max(1e-4f, ComboLateChainGraceSec)));

            if (clipId == CharacterClipId.LowKick && comboClicks >= 2 && state.AttackTimer >= chainTime)
            {
                StartComboKick(rig, root, CharacterClipId.HighKick, library.highKick, state.AttackDir, isChainTransition: true, blendOverrideSec: lateBlend);
                return true;
            }

            if (clipId == CharacterClipId.HighKick && comboClicks == 3 && state.AttackTimer >= chainTime)
            {
                comboClicks = 0;
                if (library.comboTornadoKick != null)
                {
                    StartComboTornadoKick(rig, root, state.AttackDir, blendOverrideSec: lateBlend);
                }
                else
                {
                    StartFlipKick(rig, root, state.AttackDir, groundedVariant: true, previousClip: clipId);
                }
                return true;
            }

            // Once clearly into the idle-recovery settle, active movement input exits cleanly into locomotion;
            // when stationary, Niko finishes the full authored return-to-idle animation seamlessly.
            if (state.AttackTimer >= chainTime + ComboRecoveryMoveCancelSec && liveInput.sqrMagnitude > 0.04f)
            {
                FinishComboKick(rig, clipId, reachedEnd: false);
                return false;
            }

            if (state.AttackTimer < state.AttackDur) return true;

            FinishComboKick(rig, clipId, reachedEnd: true);
            return false;
        }

        private Vector3 TryResolveAndDispatchKickHit(
            CharacterRigController rig,
            Transform root,
            Vector3 impactWorld,
            CharacterClipId clipId,
            float hitstopSec,
            float strikeRadius,
            float forwardReach,
            float downwardSweep,
            float impulseScale,
            bool forceHeavyStagger)
        {
            Vector3? liveFootPos = null;
            if (rig != null)
            {
                if (rig.TryGetBone("RightFoot", out Transform rightFoot) && rightFoot != null)
                    liveFootPos = rightFoot.position;
                else if (rig.TryGetBone("RightToeBase", out Transform rightToe) && rightToe != null)
                    liveFootPos = rightToe.position;
                else if (rig.TryGetBone("RightLeg", out Transform rightLeg) && rightLeg != null)
                    liveFootPos = rightLeg.position;
            }

            float attackerSpeed = Mathf.Max(state.SpeedMeter, launchHorizSpeed, 5.5f);
            bool hitTarget = CombatImpactTargetResolver.TryResolveStrikeTarget(
                root,
                impactWorld,
                state.AttackDir,
                liveFootPos,
                attackerSpeed,
                strikeRadius,
                forwardReach,
                downwardSweep,
                ~0,
                confirmedHitRendererScratch,
                out ResolvedCombatImpactTarget target);

            if (!hitTarget)
            {
                state.AttackConfirmedHit = false;
                OnAttackMissed?.Invoke(clipId);
                return impactWorld;
            }

            state.AttackConfirmedHit = true;

            Vector3 attackerCenter = root != null ? root.position + Vector3.up * 1.05f : impactWorld;
            if (rig != null && rig.TryGetBone("Spine1", out Transform spine) && spine != null)
            {
                attackerCenter = spine.position;
            }

            float scaledIntensity = Mathf.Clamp(target.Intensity * impulseScale, 0.55f, 1.50f);
            CombatImpactReactionReport reactionReport = default;
            if (target.ImpactReceiver != null)
            {
                var impactHit = new CombatImpactHit
                {
                    ContactWorldPos = target.ContactWorldPos,
                    SurfaceNormal = target.SurfaceNormal,
                    ImpactDirection = state.AttackDir,
                    AttackerWorldPos = attackerCenter,
                    ImpulseStrength = scaledIntensity,
                    HitstopSec = hitstopSec,
                    AttackerRoot = root,
                    ForceHeavyStaggerOverride = forceHeavyStagger,
                };
                reactionReport = target.ImpactReceiver.ReceiveCombatImpact(in impactHit);
                if (reactionReport.Accepted)
                {
                    scaledIntensity = Mathf.Clamp(scaledIntensity * Mathf.Lerp(0.95f, 1.08f, reactionReport.RecoilWeight01), 0.55f, 1.52f);
                }
            }

            var confirmedHit = new ConfirmedCombatHit
            {
                HitId = ++nextConfirmedHitId,
                AttackClipId = (int)clipId,
                IsSmashPunch = false,
                AttackerRoot = root,
                TargetRoot = target.TargetRoot,
                HitCollider = target.HitCollider,
                ImpactReceiver = target.ImpactReceiver,
                AttackerWorldPos = attackerCenter,
                ContactWorldPos = target.ContactWorldPos,
                SurfaceNormal = target.SurfaceNormal,
                ImpactDirection = state.AttackDir,
                TargetCenterWorld = target.TargetCenterWorld,
                TargetForward = target.TargetForward,
                TargetWorldRadius = target.TargetWorldRadius,
                Intensity = scaledIntensity,
                HitstopSec = hitstopSec,
                IsBoss = target.IsBoss,
                TargetWasAttacking = target.TargetWasAttacking,
                ForceHeavyStaggerOverride = forceHeavyStagger,
                TargetRenderers = target.TargetRenderers,
                ReactionReport = reactionReport,
            };

            OnAttackConfirmedHit?.Invoke(confirmedHit);
            DevLog.Event("Attack", "ConfirmedKickHit",
                $"id={confirmedHit.HitId} clip={clipId} target={(target.TargetRoot != null ? target.TargetRoot.name : "none")} " +
                $"pos=({target.ContactWorldPos.x:F2},{target.ContactWorldPos.y:F2},{target.ContactWorldPos.z:F2})");
            return target.ContactWorldPos;
        }

        private void FinishComboKick(CharacterRigController rig, CharacterClipId clipId, bool reachedEnd)
        {
            comboClicks = 0;
            state.Attacking = false;
            state.AttackWeight = 0f;
            if (!reachedEnd || poseInertia?.CaptureClipEnd(library, clipId) != true)
            {
                poseInertia?.CaptureLive(rig);
            }
            poseInertia?.Play("roll-out", reachedEnd ? ComboIdleExitBlendSec : ExitBlendSec);
            DevLog.Action("Attack", "End", $"clip={clipId} completed={reachedEnd}");
        }

        public string RejectPunchReason(bool hasLockTarget)
        {
            if (library == null || library.GetClip(CharacterClipId.DekuSmashPunch) == null) return "no-clip";
            if (state.Attacking) return "busy-attack";
            if (state.IsInTraversal) return "busy-traversal";
            if (state.Rolling || state.Turning180 || state.HardLanding || state.MediumLanding) return "busy-special";
            if (state.Airborne || state.Jumping || state.Falling) return "requires-grounded";
            return null;
        }

        public bool RequestSmashPunch(
            CharacterRigController rig,
            Transform root,
            Vector3 liveInput,
            bool hasLockTarget,
            Transform lockTarget = null,
            Vector3 lockTargetFocus = default)
        {
            string reason = RejectPunchReason(hasLockTarget);
            if (reason != null)
            {
                DevLog.Event("Attack", "RejectPunch", $"reason={reason} air={state.Airborne}");
                return false;
            }

            Vector3 dir;
            float curHorizSpeed = Mathf.Max(state.SpeedMeter, new Vector2(state.AirVel.x, state.AirVel.z).magnitude);
            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset);

            Vector3 startPos = root != null ? root.position : Vector3.zero;
            punchLockTarget = null;
            punchLaunchUpVy = DekuLaunchUpVy;
            punchTargetSurfaceRadius = 0.6f;
            punchContactBraked = false;
            ResetPunchPostImpactState();

            // Locked-on DekuSmashPunch aims straight at the locked entity and calibrates leap distance/height
            // so the fist connects cleanly at the target's physical surface instead of missing or passing through.
            if (hasLockTarget && lockTarget != null && root != null)
            {
                Vector3 aimPoint = lockTargetFocus.sqrMagnitude > 1e-4f ? lockTargetFocus : lockTarget.position;
                Vector3 toTarget = aimPoint - startPos;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 1e-4f)
                {
                    dir = toTarget.normalized;
                }
                else
                {
                    dir = new Vector3(root.forward.x, 0f, root.forward.z);
                    dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
                }

                float centerDist = new Vector2(aimPoint.x - startPos.x, aimPoint.z - startPos.z).magnitude;
                Collider targetCol = lockTarget.GetComponent<Collider>();
                if (targetCol == null) targetCol = lockTarget.GetComponentInChildren<Collider>();

                float surfaceDist = centerDist;
                float targetTopY = aimPoint.y + 0.8f;
                if (targetCol != null)
                {
                    Vector3 probeOrigin = new Vector3(startPos.x, Mathf.Clamp(startPos.y + 1.15f, targetCol.bounds.min.y, targetCol.bounds.max.y), startPos.z);
                    Vector3 surfacePoint = (targetCol is BoxCollider || targetCol is SphereCollider || targetCol is CapsuleCollider ||
                                            (targetCol is MeshCollider mc && mc.convex))
                        ? targetCol.ClosestPoint(probeOrigin)
                        : targetCol.bounds.ClosestPoint(probeOrigin);
                    surfaceDist = new Vector2(surfacePoint.x - startPos.x, surfacePoint.z - startPos.z).magnitude;
                    targetTopY = targetCol.bounds.max.y;
                }

                punchTargetSurfaceRadius = Mathf.Clamp(centerDist - surfaceDist, 0.35f, 3.2f);
                // Calibrate air speed against the authored contact distance (~0.405 * launchHorizSpeed meters across takeoff->contact)
                float desiredAirTravel = Mathf.Max(0f, surfaceDist - contactLocalOffset.z * 0.72f - 0.16f);
                launchHorizSpeed = Mathf.Clamp(desiredAirTravel / 0.405f, 1.8f, 11.8f);

                // Lower launch apex slightly for shorter targets at close/mid range so Niko does not soar over them
                if (targetTopY - startPos.y < 2.5f)
                {
                    punchLaunchUpVy = Mathf.Lerp(5.2f, DekuLaunchUpVy, Mathf.InverseLerp(0.8f, 3.4f, surfaceDist));
                }

                punchLockTarget = lockTarget;
                DevLog.Event("Attack", "SmashPunchLockCalib",
                    $"target={lockTarget.name} centerDist={centerDist:F2} surfDist={surfaceDist:F2} surfR={punchTargetSurfaceRadius:F2} hSpd={launchHorizSpeed:F2} upVy={punchLaunchUpVy:F2}");
            }
            else
            {
                if (liveInput.sqrMagnitude > 0.04f)
                {
                    dir = new Vector3(liveInput.x, 0f, liveInput.z).normalized;
                }
                else if (root != null)
                {
                    dir = new Vector3(root.forward.x, 0f, root.forward.z);
                    dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.forward;
                }
                else
                {
                    dir = state.MoveDir.sqrMagnitude > 1e-4f
                        ? new Vector3(state.MoveDir.x, 0f, state.MoveDir.z).normalized
                        : Vector3.forward;
                }

                launchHorizSpeed = Mathf.Clamp(Mathf.Max(curHorizSpeed, 7.6f), 7.6f, 10.6f);
            }

            float startY = root != null ? root.position.y : 0f;
            float clipDur = library.GetDuration(CharacterClipId.DekuSmashPunch, 1.3833f);
            float yaw = Mathf.Atan2(dir.x, dir.z);

            state.Jumping = false;
            state.JumpWeight = 0f;
            state.JumpAirborne = false;
            state.JumpFalling = false;
            state.JumpLanded = false;
            state.Falling = false;
            state.FallWeight = 0f;
            state.Stopping = false;
            state.StopWeight = 0f;

            state.Airborne = false;
            state.VelY = 0f;
            state.FallPeakY = startY;
            state.FallFromGait = state.GaitEvolved ? 2 : 1;
            state.FallEntrySpeed = launchHorizSpeed;
            state.AirVel = Vector3.zero;

            state.Attacking = true;
            state.AttackAirUsed = false;
            state.AttackClip = CharacterClipId.DekuSmashPunch;
            state.AttackTimer = 0f;
            state.AttackDur = Mathf.Max(0.35f, clipDur);
            state.AttackWeight = 1f;
            state.AttackDir = dir;
            state.AttackImpactFired = false;
            state.AttackConfirmedHit = false;
            state.AttackTakeoffFired = false;
            state.AttackLandFired = false;
            state.AttackHitstopT = 0f;
            state.AttackFromGait = state.GaitEvolved ? 2 : 1;
            state.AttackInRecovery = false;
            state.YawRad = yaw;
            state.MoveDir = dir;
            state.PathOmega = 0f;
            state.Bank = 0f;
            state.TurnLead = 0f;
            state.ChestTwist = 0f;
            state.ClimbLookWeight = 0f;

            attackGroundedWindup = true;
            attackPivotDustFired = false;
            prevGroundedRootFwd = SampleDekuSmashRootForwardMeters(0f);
            prevRecoveryRootFwd = 0f;
            recoveryWallBlocked = false;

            if (root != null)
            {
                root.rotation = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            }

            poseInertia?.CaptureLive(rig);
            poseInertia?.Play("roll-out", EntryBlendSec);

            GetActiveKickMetrics(out lastF, out takeoffF, out contactF, out contactLocalOffset);
            float takeoffNorm = takeoffF / (float)lastF;
            float contactNorm = contactF / (float)lastF;
            float timeToImpact = contactNorm * state.AttackDur;
            Quaternion launchRot = Quaternion.Euler(0f, yaw * Mathf.Rad2Deg, 0f);
            Vector3 predictedRootAtContact = SimulateDekuSmashTrajectory(startPos, dir, launchHorizSpeed, state.AttackDur, takeoffNorm, contactNorm, punchLaunchUpVy);
            Vector3 predictedImpactPos = predictedRootAtContact + launchRot * contactLocalOffset;

            OnAttackStarted?.Invoke(startPos, dir, timeToImpact, predictedImpactPos);
            DevLog.Action("Attack", "Start", $"clip=DekuSmashPunch grounded=True lock={(punchLockTarget != null)} dur={state.AttackDur:F2}s spd={launchHorizSpeed:F2} upVy={punchLaunchUpVy:F2}");
            return true;
        }

        public delegate bool FloorProbeFn(Vector3 pos, out float floorY);

        public bool StepAirborne(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY,
            out float sampledFloorY)
        {
            sampledFloorY = root != null ? root.position.y : 0f;
            if (!state.Attacking) return false;

            if (IsComboKick(state.AttackClip))
            {
                return StepComboKick(rig, root, cameraImpulse, dustVfx, dt, liveInput, probeFloor, moveRoot, snapRootY, out sampledFloorY);
            }

            if (IsComboTornadoClip(state.AttackClip))
            {
                return StepComboTornadoKick(
                    rig,
                    root,
                    cameraImpulse,
                    dustVfx,
                    dt,
                    liveInput,
                    probeFloor,
                    moveRoot,
                    snapRootY,
                    out sampledFloorY);
            }

            if (state.AttackInRecovery)
            {
                return StepAfterKickRecovery(
                    rig,
                    root,
                    cameraImpulse,
                    dustVfx,
                    dt,
                    liveInput,
                    probeFloor,
                    moveRoot,
                    snapRootY,
                    out sampledFloorY);
            }

            if (IsSmashPunchClip(state.AttackClip))
            {
                return StepDekuSmashPunch(
                    rig,
                    root,
                    cameraImpulse,
                    dustVfx,
                    dt,
                    liveInput,
                    probeFloor,
                    moveRoot,
                    snapRootY,
                    out sampledFloorY);
            }

            // Local anime hitstop freeze-frame right on impact beat (does not mutate Time.timeScale)
            if (state.AttackHitstopT > 0f)
            {
                state.AttackHitstopT = Mathf.Max(0f, state.AttackHitstopT - dt);
                state.AttackWeight = 1f;
                state.Airborne = true;
                if (probeFloor != null && root != null && probeFloor(root.position, out float hsFloor))
                {
                    sampledFloorY = hsFloor;
                    state.JumpLift = Mathf.Max(0f, root.position.y - hsFloor);
                }
                return true;
            }

            float dur = Mathf.Max(1e-4f, state.AttackDur);
            state.AttackTimer += dt;
            float rawRatio = state.AttackTimer / dur;
            float norm = Mathf.Clamp01(rawRatio);

            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset);
            float takeoffNorm = Mathf.Clamp01(takeoffF / (float)lastF);
            float contactNorm = Mathf.Clamp01(contactF / (float)lastF);
            bool isGroundedClip = IsGroundedAttackClip(state.AttackClip);

            Vector3 before = root != null ? root.position : Vector3.zero;

            // --- PHASE A (Grounded Tornado Kick ONLY): Planted-foot CCW pivot wind-up -> explosive takeoff launch ---
            if (isGroundedClip && attackGroundedWindup)
            {
                float curFwd = SampleGroundedKickRootForwardMeters(norm);
                float deltaFwd;
                if (HasActiveGroundedKickRoot())
                {
                    deltaFwd = Mathf.Max(0f, curFwd - prevGroundedRootFwd);
                    prevGroundedRootFwd = curFwd;
                }
                else
                {
                    deltaFwd = (launchHorizSpeed * 0.78f) * dt;
                }

                moveRoot?.Invoke(state.AttackDir * deltaFwd);
                Vector3 gPos = root != null ? root.position : (before + state.AttackDir * deltaFwd);

                float gFloorY = gPos.y - 25f;
                bool gHasFloor = probeFloor != null && probeFloor(gPos, out gFloorY);
                float dropThresh = cfg != null ? cfg.ledgeDropThreshold : 0.35f;

                float pivotNorm = Mathf.Clamp01(library.groundedTornadoKickPivotFrame / (float)lastF);
                if (!attackPivotDustFired && norm >= pivotNorm)
                {
                    attackPivotDustFired = true;
                    rig?.CloakPhysics?.AddCloakGust(0.55f);
                    if (dustVfx != null && gHasFloor)
                    {
                        dustVfx.SpawnBurst(new Vector3(gPos.x, gFloorY, gPos.z), DustBurstKind.Takeoff, state.AttackDir, 0.85f);
                    }
                }

                bool walkedOffEdge = !gHasFloor || gPos.y > gFloorY + dropThresh;
                if (norm >= takeoffNorm || walkedOffEdge)
                {
                    // Explosive grounded takeoff launch into the aerial tornado volley!
                    attackGroundedWindup = false;
                    state.AttackTakeoffFired = true;
                    state.Airborne = true;
                    state.AttackAirUsed = true;
                    state.VelY = GroundedLaunchUpVy;
                    state.AirVel = state.AttackDir * launchHorizSpeed;
                    state.FallPeakY = gPos.y;
                    cameraImpulse?.AddVerticalImpact(0.045f);
                    rig?.CloakPhysics?.AddCloakGust(0.85f);
                    if (dustVfx != null && gHasFloor)
                    {
                        dustVfx.SpawnBurst(new Vector3(gPos.x, gFloorY, gPos.z), DustBurstKind.Takeoff, state.AttackDir, 1.20f);
                    }
                }
                else if (gHasFloor)
                {
                    sampledFloorY = gFloorY;
                    snapRootY?.Invoke(CharacterLocomotionState.Damp(gPos.y, gFloorY, 26f, dt));
                }

                float gSpd = deltaFwd / Mathf.Max(1e-4f, dt);
                state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
                state.MoveDir = state.AttackDir;
                state.SpeedMeter = gSpd;
                state.Sprint = 1f;
                state.SprintMul = cfg != null ? Mathf.Max(1f, gSpd / Mathf.Max(0.1f, cfg.jogSpeed)) : 1.4f;
                state.Walk = 1f;
                state.Pace = 1f;
                state.JumpLift = 0f;
                state.AttackWeight = 1f;
                return true;
            }

            // --- PHASE B (Both Variants): Aerial CCW tornado volley + continuous rotational follow-through ---
            float horizSpd = EvaluateHorizSpeed(norm, launchHorizSpeed, contactNorm);
            float baseFallG = cfg != null ? cfg.fallGravity : 28f;
            float termVel = cfg != null ? cfg.terminalVel : -18f;
            float hangStart = Mathf.Max(0.15f, contactNorm - 0.08f);
            float hangEnd = Mathf.Min(0.76f, contactNorm + 0.10f);
            float effGravity;

            if (norm < hangStart)
            {
                effGravity = baseFallG * 0.88f;
            }
            else if (norm < hangEnd)
            {
                effGravity = baseFallG * 0.24f;
                state.VelY = Mathf.Lerp(state.VelY, Mathf.Clamp(state.VelY, -0.8f, 1.0f), 1f - Mathf.Exp(-12f * dt));
            }
            else
            {
                effGravity = baseFallG * 1.12f;
            }

            float dy = CharacterGravityPhysics.IntegrateVertical(state.VelY, effGravity, termVel, dt, out float nextVy);
            state.VelY = nextVy;
            state.AirVel = state.AttackDir * horizSpd;

            Vector3 motion = new(state.AirVel.x * dt, dy, state.AirVel.z * dt);
            CollisionFlags moveFlags = moveRoot != null ? moveRoot(motion) : CollisionFlags.None;
            if ((moveFlags & CollisionFlags.Above) != 0 && state.VelY > 0f)
            {
                state.VelY = 0f;
            }
            if ((moveFlags & CollisionFlags.Sides) != 0)
            {
                // Arrest wall-ramming carry immediately so limbs/body never clip into walls while descending
                launchHorizSpeed = Mathf.Min(launchHorizSpeed, 1.5f);
                state.AirVel = state.AttackDir * launchHorizSpeed;
            }

            Vector3 rootPos = root != null ? root.position : (before + motion);
            Quaternion rootRot = root != null ? root.rotation : Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            state.FallPeakY = Mathf.Max(state.FallPeakY, rootPos.y);

            // 1. Mid-air spin-up cloak beat
            if (!state.AttackTakeoffFired && norm >= takeoffNorm)
            {
                state.AttackTakeoffFired = true;
                rig?.CloakPhysics?.AddCloakGust(0.65f);
            }

            // 2. Impact beat (fires exactly once on contactFrame + crisp 45ms hitstop; immediately resumes CCW leg follow-through!)
            if (!state.AttackImpactFired && norm >= contactNorm)
            {
                state.AttackImpactFired = true;
                state.AttackHitstopT = ImpactHitstopSec;

                Vector3 impactWorld = rootPos + rootRot * contactLocalOffset;
                Vector3 resolvedContact = TryResolveAndDispatchKickHit(
                    rig,
                    root,
                    impactWorld,
                    state.AttackClip,
                    ImpactHitstopSec,
                    strikeRadius: 0.72f,
                    forwardReach: 0.92f,
                    downwardSweep: 0.95f,
                    impulseScale: 1.12f,
                    forceHeavyStagger: true);

                cameraImpulse?.AddShake(0.28f);
                cameraImpulse?.AddVerticalImpact(0.095f);
                rig?.CloakPhysics?.AddCloakGust(1.15f);

                OnAttackImpact?.Invoke(resolvedContact, state.AttackDir);
                DevLog.Event("Attack", "Impact", $"clip={state.AttackClip} frame={contactF} hit={state.AttackConfirmedHit} pos=({resolvedContact.x:F2},{resolvedContact.y:F2},{resolvedContact.z:F2})");
            }

            state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
            state.MoveDir = state.AttackDir;
            state.SpeedMeter = horizSpd;
            state.Sprint = 1f;
            state.SprintMul = cfg != null ? Mathf.Max(1f, horizSpd / Mathf.Max(0.1f, cfg.jogSpeed)) : 1.5f;
            state.Walk = 1f;
            state.Pace = 1f;
            state.Airborne = true;
            state.AttackWeight = 1f;

            // Real swept floor check on descent (probe from max(before.y, rootPos.y) so fast falls never tunnel past terrain/ramps)
            float tdNorm = isGroundedClip ? 0.86f : TouchdownEnableNorm;
            Vector3 probeOrigin = dy <= 0f
                ? new Vector3(rootPos.x, Mathf.Max(before.y, rootPos.y), rootPos.z)
                : rootPos;
            float floorY = rootPos.y - 25f;
            bool hasFloor = probeFloor != null && probeFloor(probeOrigin, out floorY);
            if (hasFloor)
            {
                sampledFloorY = floorY;
                state.JumpLift = Mathf.Max(0f, rootPos.y - floorY);

                // Never sink below floor/terrain at any frame of the aerial descent
                if (rootPos.y < floorY)
                {
                    snapRootY?.Invoke(floorY);
                    rootPos = root != null ? root.position : new Vector3(rootPos.x, floorY, rootPos.z);
                    if (norm < tdNorm && state.VelY < 0f) state.VelY = 0f;
                    state.JumpLift = 0f;
                }

                bool touchedGround = norm >= tdNorm &&
                    (CharacterGravityPhysics.HasTouchedFloor(before.y, rootPos.y, state.VelY, true, floorY) ||
                     ((moveFlags & CollisionFlags.Below) != 0 && state.VelY <= 0f && rootPos.y <= floorY + 0.08f) ||
                     rootPos.y <= floorY + 0.06f);

                if (touchedGround)
                {
                    snapRootY?.Invoke(floorY);
                    if (TryStartAfterKickRecovery(rig, root, cameraImpulse, dustVfx, floorY))
                    {
                        return true;
                    }
                    FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: false);
                    return false;
                }
            }
            else
            {
                state.JumpLift = 0f;
            }

            // Hold clean touchdown-brace pose briefly (up to 0.28s) if nearing ground so higher jumps still roll seamlessly!
            float waitPastEnd = state.AttackTimer - dur;
            if (rawRatio < 1f || (hasFloor && (rootPos.y - floorY) < 2.2f && waitPastEnd < MaxLandingWaitSec))
            {
                return true;
            }

            if (hasFloor && rootPos.y <= floorY + 0.14f)
            {
                snapRootY?.Invoke(floorY);
                if (TryStartAfterKickRecovery(rig, root, cameraImpulse, dustVfx, floorY))
                {
                    return true;
                }
                FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: false);
                return false;
            }

            FinishAttackToAirborne(rig, rootPos);
            return false;
        }

        private bool TryStartAfterKickRecovery(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float floorY)
        {
            if (library == null || library.GetClip(CharacterClipId.FlipKickRecovery) == null)
            {
                return false;
            }

            float impactVy = Mathf.Abs(state.VelY);
            float cushionAmp = Mathf.Clamp(impactVy / 12.0f, 0.55f, 1.15f);

            state.AttackInRecovery = true;
            state.AttackClip = CharacterClipId.FlipKickRecovery;
            state.AttackTimer = 0f;
            state.AttackDur = Mathf.Max(0.25f, library.GetDuration(CharacterClipId.FlipKickRecovery, 0.75f));
            state.AttackWeight = 1f;
            state.AttackHitstopT = 0f;
            state.AttackAirUsed = false;
            state.AttackConfirmedHit = false;
            punchLockTarget = null;
            punchContactBraked = false;
            punchLaunchUpVy = DekuLaunchUpVy;
            ResetPunchPostImpactState();
            state.Airborne = false;
            state.Falling = false;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            state.JumpLift = 0f;

            prevRecoveryRootFwd = SampleRecoveryRootForwardMeters(0f);
            recRollDustFired = false;
            recApexDustFired = false;
            recHandPushFired = false;
            recoveryWallBlocked = false;

            cameraImpulse?.AddVerticalImpact(0.052f * cushionAmp);
            rig?.CloakPhysics?.AddCloakGust(0.55f * cushionAmp);
            if (dustVfx != null && root != null)
            {
                Vector3 touchPos = new(root.position.x, floorY, root.position.z);
                dustVfx.SpawnBurst(touchPos, DustBurstKind.Land, state.AttackDir, Mathf.Clamp(0.95f * cushionAmp, 0.75f, 1.35f));
            }

            if (poseInertia != null && rig != null)
            {
                poseInertia.CaptureLive(rig);
                // Smooth linear S-curve ("roll-out") across the 0.056-deg bone-matched handoff (never fastOut snap!)
                poseInertia.Play("roll-out", 0.10f);
            }

            DevLog.Action("Attack", "AfterKickRollStart", $"dur={state.AttackDur:F2}s");
            return true;
        }

        private bool StepAfterKickRecovery(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY,
            out float sampledFloorY)
        {
            sampledFloorY = root != null ? root.position.y : 0f;
            float dur = Mathf.Max(1e-4f, state.AttackDur);
            state.AttackTimer += dt;
            float norm = Mathf.Clamp01(state.AttackTimer / dur);

            // Committed fall-recovery stagger: NO directional steering, NO early cancel, NO jump/roll/climb overrides!
            // Authored forward carry from flipKickRecoveryRoot (halted cleanly on solid wall contact so body never clips walls).
            float curFwd = SampleRecoveryRootForwardMeters(norm);
            float deltaFwd;
            if (library.flipKickRecoveryRoot != null && library.flipKickRecoveryRoot.Length >= 2)
            {
                deltaFwd = Mathf.Max(0f, curFwd - prevRecoveryRootFwd);
                prevRecoveryRootFwd = curFwd;
            }
            else
            {
                float fallbackSpd = Mathf.Lerp(7.6f, 6.4f, norm);
                deltaFwd = fallbackSpd * dt;
            }

            if (recoveryWallBlocked)
            {
                deltaFwd = 0f;
            }

            Vector3 motion = state.AttackDir * deltaFwd;
            CollisionFlags recFlags = moveRoot != null ? moveRoot(motion) : CollisionFlags.None;
            if ((recFlags & CollisionFlags.Sides) != 0)
            {
                recoveryWallBlocked = true;
            }

            Vector3 rootPos = root != null ? root.position : motion;

            float floorY = rootPos.y - 25f;
            bool hasFloor = probeFloor != null && probeFloor(rootPos, out floorY);
            float dropThresh = cfg != null ? cfg.ledgeDropThreshold : 0.35f;

            // If Niko rolls off the edge of a platform/cliff, smoothly transition into airborne FallRun!
            if (!hasFloor || rootPos.y > floorY + dropThresh)
            {
                state.AttackInRecovery = false;
                state.AirVel = state.AttackDir * (recoveryWallBlocked ? 0f : Mathf.Max(deltaFwd / Mathf.Max(1e-4f, dt), 5.5f));
                FinishAttackToAirborne(rig, rootPos);
                return false;
            }

            sampledFloorY = floorY;
            // Never lag underneath rising ramps/terrains during fast roll carry; smooth only gentle downward slopes
            float snappedY = floorY > rootPos.y
                ? floorY
                : CharacterLocomotionState.Damp(rootPos.y, floorY, 22f, dt);
            snapRootY?.Invoke(snappedY);
            Vector3 groundPos = new(rootPos.x, floorY, rootPos.z);

            int lastF = Mathf.Max(1, library.flipKickRecoveryLastFrame);
            float rollStartNorm = Mathf.Clamp01(library.flipKickRecoveryRollStartFrame / (float)lastF);
            float rollApexNorm = Mathf.Clamp01(library.flipKickRecoveryRollApexFrame / (float)lastF);
            float handPushNorm = Mathf.Clamp01(library.flipKickRecoveryHandPushFrame / (float)lastF);

            if (!recRollDustFired && norm >= rollStartNorm)
            {
                recRollDustFired = true;
                rig?.CloakPhysics?.AddCloakGust(0.55f);
                dustVfx?.SpawnBurst(groundPos, DustBurstKind.Takeoff, state.AttackDir, 0.85f);
            }

            if (!recApexDustFired && norm >= rollApexNorm)
            {
                recApexDustFired = true;
                dustVfx?.SpawnBurst(groundPos, DustBurstKind.Land, state.AttackDir, 0.72f);
            }

            if (!recHandPushFired && norm >= handPushNorm)
            {
                recHandPushFired = true;
                cameraImpulse?.AddVerticalImpact(0.032f);
                rig?.CloakPhysics?.AddCloakGust(0.70f);
                dustVfx?.SpawnBurst(groundPos + state.AttackDir * 0.25f, DustBurstKind.Takeoff, state.AttackDir, 1.00f);
            }

            float instSpd = recoveryWallBlocked ? 0f : (deltaFwd / Mathf.Max(1e-4f, dt));
            state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
            state.MoveDir = state.AttackDir;
            state.SpeedMeter = instSpd;
            state.Walk = 1f;
            state.Pace = 1f;
            state.Sprint = state.ShiftHeld ? 1f : Mathf.Clamp01(instSpd / Mathf.Max(0.1f, cfg != null ? cfg.sprintSpeed : 9.6f));
            state.Airborne = false;
            state.JumpLift = 0f;
            state.AttackWeight = 1f;

            // Full recovery stagger — player regains control strictly once recovery animation finishes (norm >= 1f).
            if (norm < 1f)
            {
                return true;
            }

            FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: true);
            return false;
        }

        private float SampleRecoveryRootForwardMeters(float norm)
        {
            Vector2[] rootPts = library != null ? library.flipKickRecoveryRoot : null;
            if (rootPts == null || rootPts.Length == 0) return 0f;
            Vector2 r = CharacterAnimationLibrary.SampleRoot2D(rootPts, norm);
            float scale = library.modelToWorldScale > 0.1f ? library.modelToWorldScale : 2.15501f;
            // ExtractRoot2D stores glTF [fwdX, latZ] in Vector2(x, y), so forward travel is r.x!
            return r.x * scale;
        }

        public void ApplyAnimation(CharacterAnimationDriver animDriver, float weight)
        {
            if (animDriver == null || weight <= 0.001f) return;

            if (IsSmashPunchClip(state.AttackClip) && punchPostImpactPhase != PunchPostImpactPhase.None)
            {
                if (punchPostImpactPhase == PunchPostImpactPhase.LandedRecovery)
                {
                    CharacterClipId landId = animDriver.HasClip(punchPostImpactLandClip)
                        ? punchPostImpactLandClip
                        : (animDriver.HasClip(CharacterClipId.HardLand)
                            ? CharacterClipId.HardLand
                            : (animDriver.HasClip(CharacterClipId.MediumLand) ? CharacterClipId.MediumLand : CharacterClipId.Idle));
                    float landDur = animDriver.GetClipDuration(landId, DekuPostImpactLandDurSec);
                    float landNorm = punchPostImpactLandDur > 1e-4f
                        ? Mathf.Clamp01(punchPostImpactLandTimer / punchPostImpactLandDur)
                        : 1f;
                    animDriver.SetClip(landId, weight, landNorm * landDur, loop: false);
                    return;
                }

                if (punchPostImpactPhase == PunchPostImpactPhase.Falling)
                {
                    float punchDur = animDriver.GetClipDuration(CharacterClipId.DekuSmashPunch, 1.3833f);
                    float holdTime = Mathf.Clamp01(punchPostImpactHoldNorm) * punchDur;
                    CharacterClipId fallId = animDriver.HasClip(CharacterClipId.FallIdle)
                        ? CharacterClipId.FallIdle
                        : (animDriver.HasClip(CharacterClipId.FallRun) ? CharacterClipId.FallRun : CharacterClipId.DekuSmashPunch);

                    if (fallId == CharacterClipId.DekuSmashPunch)
                    {
                        animDriver.SetClip(CharacterClipId.DekuSmashPunch, weight, holdTime, loop: false);
                        return;
                    }

                    float blend = Smooth01(punchPostImpactFallElapsed / DekuPostImpactFallBlendSec);
                    float punchW = weight * (1f - blend);
                    float fallW = weight * blend;
                    if (punchW > 0.001f)
                    {
                        animDriver.SetClip(CharacterClipId.DekuSmashPunch, punchW, holdTime, loop: false);
                    }
                    if (fallW > 0.001f)
                    {
                        animDriver.SetClip(fallId, fallW, punchPostImpactFallElapsed * 0.90f, loop: true);
                    }
                    return;
                }
            }

            CharacterClipId clipId = state.AttackClip;
            if (!animDriver.HasClip(clipId)) return;

            float clipDur = animDriver.GetClipDuration(clipId, 1.00f);
            float norm = state.AttackDur > 1e-4f ? Mathf.Clamp01(state.AttackTimer / state.AttackDur) : 1f;
            animDriver.SetClip(clipId, weight, norm * clipDur, loop: false);
        }

        /// <summary>
        /// Applies post-pose anime Squash &amp; Stretch (volume-preserving pelvis + Sakuga kicking-leg
        /// whip elongation), coordinated post-impact descent aftermath pose, and per-bone Quadratic-Bezier
        /// limb mesh smear. Guaranteed to restore bone scales and smear cleanly when not attacking.
        /// </summary>
        public void ApplyPostPoseVfx(
            CharacterRigController rig,
            StylizedSkinnedSmear smear,
            float dt,
            Transform root = null)
        {
            if (!state.Attacking)
            {
                if (boneScaleWasDriven)
                {
                    ResetAnimeBoneScales(rig);
                    boneScaleWasDriven = false;
                }
                if (smearWasDriven && smear != null)
                {
                    smear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
                return;
            }

            float norm = state.AttackDur > 1e-4f ? Mathf.Clamp01(state.AttackTimer / state.AttackDur) : 1f;

            // Grounded LMB Combo Kicks (both LowKick & 360-spin HighKick strike with RightLeg off planted LeftLeg):
            // Restrained solid-body Squash & Stretch + whip-window distal leg Bezier smear!
            if (IsComboKick(state.AttackClip))
            {
                bool isHigh = state.AttackClip == CharacterClipId.HighKick;
                GroundKickClipData kick = isHigh ? library?.highKick : library?.lowKick;
                float cNorm = kick != null && state.AttackDur > 1e-4f
                    ? Mathf.Clamp01(kick.contactTime / state.AttackDur)
                    : (isHigh ? 15f / 56f : 14f / 49f);
                bool comboHitstop = state.AttackHitstopT > 0f;

                if (rig != null)
                {
                    SegmentedSquashStretch comboSeg = EvaluateComboKickSegmentedSquashStretch(norm, cNorm, isHigh);
                    ApplySegmentedBoneScales(rig, comboSeg);
                    boneScaleWasDriven = true;
                }

                if (smear != null)
                {
                    float smearStretch = EvaluateSmearStretch(norm, cNorm, out float kickWeight, out Color kickSheen);
                    if (smearStretch > 0.01f)
                    {
                        if (!smearWasDriven)
                        {
                            smear.ResetSmear(SmearArmSide.Both);
                        }
                        float effWeight = comboHitstop ? 22.0f : kickWeight;
                        float effStretch = comboHitstop ? smearStretch * 0.45f : smearStretch * (isHigh ? 1.05f : 0.88f);
                        smear.SheenColor = kickSheen;
                        smear.StepLag(dt, effWeight, effStretch, SmearArmSide.RightLeg);
                        smearWasDriven = true;
                    }
                    else if (smearWasDriven)
                    {
                        smear.ResetSmear(SmearArmSide.Both);
                        smearWasDriven = false;
                    }
                }
                return;
            }

            if (state.AttackInRecovery)
            {
                // Clean segmented recovery squash & stretch (dive lunge -> roll tuck -> spring-out into sprint!) and zero kick smear
                if (smearWasDriven && smear != null)
                {
                    smear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
                if (rig != null)
                {
                    SegmentedSquashStretch recSeg = EvaluateRecoverySegmentedSquashStretch(norm);
                    ApplySegmentedBoneScales(rig, recSeg);
                    boneScaleWasDriven = true;
                }
                return;
            }

            if (IsSmashPunchClip(state.AttackClip) && punchPostImpactPhase >= PunchPostImpactPhase.Falling)
            {
                if (smearWasDriven && smear != null)
                {
                    smear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
                if (boneScaleWasDriven)
                {
                    ResetAnimeBoneScales(rig);
                    boneScaleWasDriven = false;
                }
                if (punchPostImpactPhase == PunchPostImpactPhase.Falling && rig != null)
                {
                    ApplyPunchPostImpactFallOverlay(rig, root);
                }
                return;
            }

            bool inHitstop = state.AttackHitstopT > 0f;
            bool isGroundedClip = IsGroundedAttackClip(state.AttackClip);
            bool isComboTornado = IsComboTornadoClip(state.AttackClip);
            bool isSmashPunch = IsSmashPunchClip(state.AttackClip);
            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out _);
            float takeoffNorm = takeoffF / (float)lastF;
            float contactNorm = contactF / (float)lastF;
            float landNorm = isSmashPunch
                ? Mathf.Clamp01(library.dekuSmashPunchLandFrame / (float)lastF)
                : (isComboTornado
                    ? Mathf.Clamp01(library.comboTornadoKickLandFrame / (float)lastF)
                    : 0.86f);

            // 1. Segmented per-body-part volume-preserving Squash & Stretch (torso, kicking/push legs,
            //    and punching/windmill arms — with Head counter-scale so the head never distorts!)
            if (rig != null)
            {
                SegmentedSquashStretch seg = isSmashPunch
                    ? EvaluateDekuSmashSegmentedSquashStretch(norm, takeoffNorm, contactNorm, landNorm)
                    : (isComboTornado
                        ? EvaluateComboTornadoSegmentedSquashStretch(norm, takeoffNorm, contactNorm, landNorm)
                        : (isGroundedClip
                            ? EvaluateGroundedSegmentedSquashStretch(norm, takeoffNorm, contactNorm)
                            : EvaluateMidAirSegmentedSquashStretch(norm, contactNorm)));
                ApplySegmentedBoneScales(rig, seg);
                boneScaleWasDriven = true;
            }

            // 2. Crisp anime whip-frame smear (RightArm on DekuSmashPunch, RightLeg on Tornado Kicks)
            if (smear != null)
            {
                float smearStretch = isSmashPunch
                    ? EvaluatePunchSmearStretch(norm, contactNorm, out float punchWeight, out Color punchSheen)
                    : EvaluateSmearStretch(norm, contactNorm, out punchWeight, out punchSheen);
                if (smearStretch > 0.01f)
                {
                    if (!smearWasDriven)
                    {
                        smear.ResetSmear(SmearArmSide.Both);
                    }
                    float effWeight = inHitstop ? 22.0f : punchWeight;
                    float effStretch = inHitstop ? smearStretch * 0.45f : smearStretch * (isComboTornado ? 1.15f : 1.0f);
                    smear.SheenColor = punchSheen;
                    smear.StepLag(dt, effWeight, effStretch, isSmashPunch ? SmearArmSide.Right : SmearArmSide.RightLeg);
                    smearWasDriven = true;
                }
                else if (smearWasDriven)
                {
                    smear.ResetSmear(SmearArmSide.Both);
                    smearWasDriven = false;
                }
            }
        }

        public void Cancel(CharacterRigController rig = null, StylizedSkinnedSmear smear = null)
        {
            comboClicks = 0;
            state.Attacking = false;
            state.AttackTimer = 0f;
            state.AttackWeight = 0f;
            state.AttackImpactFired = false;
            state.AttackConfirmedHit = false;
            state.AttackTakeoffFired = false;
            state.AttackLandFired = false;
            state.AttackHitstopT = 0f;
            state.AttackInRecovery = false;
            attackGroundedWindup = false;
            punchLockTarget = null;
            punchContactBraked = false;
            punchLaunchUpVy = DekuLaunchUpVy;
            ResetPunchPostImpactState();

            if (boneScaleWasDriven)
            {
                ResetAnimeBoneScales(rig);
                boneScaleWasDriven = false;
            }
            if (smearWasDriven && smear != null)
            {
                smear.ResetSmear(SmearArmSide.Both);
                smearWasDriven = false;
            }
        }

        /// <summary>
        /// Legacy helper returning overall effective body stretch + kicking-leg elongation
        /// (delegates to the segmented Mid-Air Squash &amp; Stretch evaluator).
        /// </summary>
        public static void EvaluateAnimeSquashStretch(float norm, out float bodySy, out float kickLegStretch)
        {
            SegmentedSquashStretch s = EvaluateMidAirSegmentedSquashStretch(norm);
            bodySy = s.PelvisSy * s.SpineSy;
            kickLegStretch = s.RightLegSy;
        }

        /// <summary>
        /// Restrained solid-body per-part volume-preserving Squash &amp; Stretch (Docs/animation-direction.md §4):
        /// subtle ±4–6% torso/pelvis emphasis and <= 11% striking-limb whip only, keeping Niko's 3D model solid
        /// while keyframe posing &amp; timing carry the visual impact.
        /// </summary>
        public static SegmentedSquashStretch EvaluateMidAirSegmentedSquashStretch(float norm, float contactNorm = 18f / 44f)
        {
            float n = Mathf.Clamp01(norm);
            float bowEnd = Mathf.Max(0.16f, contactNorm - 0.14f);
            float impactPeak = Mathf.Min(0.56f, contactNorm + 0.04f);
            float sweepEnd = Mathf.Max(impactPeak + 0.18f, 0.68f);
            float pelvisSy, spineSy, rLegSy, lLegSy, armsSy;

            if (n < bowEnd)
            {
                float u = Smooth01(n / bowEnd);
                pelvisSy = Mathf.Lerp(1.00f, 0.97f, u);
                spineSy = Mathf.Lerp(1.00f, 1.04f, u);
                rLegSy = Mathf.Lerp(1.00f, 0.94f, u);
                lLegSy = Mathf.Lerp(1.00f, 1.03f, u);
                armsSy = Mathf.Lerp(1.00f, 1.05f, u);
            }
            else if (n < impactPeak)
            {
                float u = Smooth01((n - bowEnd) / Mathf.Max(0.05f, impactPeak - bowEnd));
                pelvisSy = Mathf.Lerp(0.97f, 1.03f, u);
                spineSy = Mathf.Lerp(1.04f, 1.06f, u);
                rLegSy = Mathf.Lerp(0.94f, 1.11f, u);
                lLegSy = Mathf.Lerp(1.03f, 1.04f, u);
                armsSy = Mathf.Lerp(1.05f, 1.06f, u);
            }
            else if (n < sweepEnd)
            {
                float u = Smooth01((n - impactPeak) / Mathf.Max(0.06f, sweepEnd - impactPeak));
                pelvisSy = Mathf.Lerp(1.03f, 0.98f, u);
                spineSy = Mathf.Lerp(1.06f, 0.97f, u);
                rLegSy = Mathf.Lerp(1.11f, 1.05f, u);
                lLegSy = Mathf.Lerp(1.04f, 1.02f, u);
                armsSy = Mathf.Lerp(1.06f, 1.04f, u);
            }
            else
            {
                float u = Smooth01((n - sweepEnd) / Mathf.Max(0.05f, 0.82f - sweepEnd));
                pelvisSy = Mathf.Lerp(0.98f, 1.00f, u);
                spineSy = Mathf.Lerp(0.97f, 1.00f, u);
                rLegSy = Mathf.Lerp(1.05f, 1.00f, u);
                lLegSy = Mathf.Lerp(1.02f, 1.00f, u);
                armsSy = Mathf.Lerp(1.04f, 1.00f, u);
            }

            return new SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static SegmentedSquashStretch EvaluateGroundedSegmentedSquashStretch(float norm, float takeoffNorm, float contactNorm)
        {
            float n = Mathf.Clamp01(norm);
            float pivotLow = takeoffNorm * 0.65f;
            float pelvisSy, spineSy, rLegSy, lLegSy, armsSy;

            if (n < pivotLow)
            {
                float u = Smooth01(n / Mathf.Max(0.05f, pivotLow));
                pelvisSy = Mathf.Lerp(1.00f, 0.96f, u);
                spineSy = Mathf.Lerp(1.00f, 0.94f, u);
                rLegSy = Mathf.Lerp(1.00f, 0.97f, u);
                lLegSy = Mathf.Lerp(1.00f, 0.95f, u);
                armsSy = Mathf.Lerp(1.00f, 1.04f, u);
            }
            else if (n < takeoffNorm + 0.05f)
            {
                float u = Smooth01((n - pivotLow) / Mathf.Max(0.05f, (takeoffNorm + 0.05f) - pivotLow));
                pelvisSy = Mathf.Lerp(0.96f, 1.03f, u);
                spineSy = Mathf.Lerp(0.94f, 1.05f, u);
                rLegSy = Mathf.Lerp(0.97f, 0.96f, u);
                lLegSy = Mathf.Lerp(0.95f, 1.08f, u);
                armsSy = Mathf.Lerp(1.04f, 1.05f, u);
            }
            else if (n < contactNorm - 0.06f)
            {
                float start = takeoffNorm + 0.05f;
                float end = Mathf.Max(start + 0.04f, contactNorm - 0.06f);
                float u = Smooth01((n - start) / (end - start));
                pelvisSy = Mathf.Lerp(1.03f, 0.97f, u);
                spineSy = Mathf.Lerp(1.05f, 0.96f, u);
                rLegSy = Mathf.Lerp(0.96f, 0.95f, u);
                lLegSy = Mathf.Lerp(1.08f, 0.98f, u);
                armsSy = Mathf.Lerp(1.05f, 0.97f, u);
            }
            else if (n < contactNorm + 0.03f)
            {
                float u = Smooth01((n - (contactNorm - 0.06f)) / 0.09f);
                pelvisSy = Mathf.Lerp(0.97f, 1.03f, u);
                spineSy = Mathf.Lerp(0.96f, 1.06f, u);
                rLegSy = Mathf.Lerp(0.95f, 1.11f, u);
                lLegSy = Mathf.Lerp(0.98f, 1.04f, u);
                armsSy = Mathf.Lerp(0.97f, 1.06f, u);
            }
            else if (n < contactNorm + 0.18f)
            {
                float u = Smooth01((n - (contactNorm + 0.03f)) / 0.15f);
                pelvisSy = Mathf.Lerp(1.03f, 0.98f, u);
                spineSy = Mathf.Lerp(1.06f, 0.97f, u);
                rLegSy = Mathf.Lerp(1.11f, 1.05f, u);
                lLegSy = Mathf.Lerp(1.04f, 1.02f, u);
                armsSy = Mathf.Lerp(1.06f, 1.04f, u);
            }
            else
            {
                float start = contactNorm + 0.18f;
                float u = Smooth01((n - start) / Mathf.Max(0.05f, 0.84f - start));
                pelvisSy = Mathf.Lerp(0.98f, 1.00f, u);
                spineSy = Mathf.Lerp(0.97f, 1.00f, u);
                rLegSy = Mathf.Lerp(1.05f, 1.00f, u);
                lLegSy = Mathf.Lerp(1.02f, 1.00f, u);
                armsSy = Mathf.Lerp(1.04f, 1.00f, u);
            }

            return new SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static SegmentedSquashStretch EvaluateRecoverySegmentedSquashStretch(float norm)
        {
            float n = Mathf.Clamp01(norm);
            float pelvisSy, spineSy, legsSy, armsSy;
            if (n < 0.14f)
            {
                float u = Smooth01(n / 0.14f);
                pelvisSy = Mathf.Lerp(1.00f, 1.02f, u);
                spineSy = Mathf.Lerp(1.00f, 1.04f, u);
                legsSy = Mathf.Lerp(1.00f, 1.03f, u);
                armsSy = Mathf.Lerp(1.00f, 1.04f, u);
            }
            else if (n < 0.30f)
            {
                float u = Smooth01((n - 0.14f) / 0.16f);
                pelvisSy = Mathf.Lerp(1.02f, 0.96f, u);
                spineSy = Mathf.Lerp(1.04f, 0.94f, u);
                legsSy = Mathf.Lerp(1.03f, 1.04f, u);
                armsSy = Mathf.Lerp(1.04f, 0.97f, u);
            }
            else if (n < 0.56f)
            {
                float u = Smooth01((n - 0.30f) / 0.26f);
                pelvisSy = Mathf.Lerp(0.96f, 0.97f, u);
                spineSy = Mathf.Lerp(0.94f, 0.96f, u);
                legsSy = Mathf.Lerp(1.04f, 1.02f, u);
                armsSy = Mathf.Lerp(0.97f, 1.00f, u);
            }
            else if (n < 0.78f)
            {
                float u = Smooth01((n - 0.56f) / 0.22f);
                pelvisSy = Mathf.Lerp(0.97f, 1.02f, u);
                spineSy = Mathf.Lerp(0.96f, 1.05f, u);
                legsSy = Mathf.Lerp(1.02f, 1.05f, u);
                armsSy = Mathf.Lerp(1.00f, 1.04f, u);
            }
            else
            {
                float u = Smooth01((n - 0.78f) / 0.22f);
                pelvisSy = Mathf.Lerp(1.02f, 1.00f, u);
                spineSy = Mathf.Lerp(1.05f, 1.00f, u);
                legsSy = Mathf.Lerp(1.05f, 1.00f, u);
                armsSy = Mathf.Lerp(1.04f, 1.00f, u);
            }

            return new SegmentedSquashStretch(pelvisSy, spineSy, legsSy, legsSy, armsSy);
        }

        public static SegmentedSquashStretch EvaluateDekuSmashSegmentedSquashStretch(
            float norm,
            float takeoffNorm = 18f / 83f,
            float contactNorm = 48f / 83f,
            float landNorm = 74f / 83f)
        {
            float n = Mathf.Clamp01(norm);
            float crouchPeak = takeoffNorm * 0.61f;
            float coilEnd = contactNorm - 0.07f;
            float carryEnd = contactNorm + 0.08f;
            float settleEnd = Mathf.Min(0.86f, Mathf.Max(carryEnd + 0.10f, landNorm - 0.04f));
            float pelvisSy, spineSy, rLegSy, lLegSy, armsSy;

            if (n < crouchPeak)
            {
                // Heavy GroundedTornadoKickAlt-style predator crouch compression (keyframe pose carries the deep crouch)
                float u = Smooth01(n / Mathf.Max(0.04f, crouchPeak));
                pelvisSy = Mathf.Lerp(1.00f, 0.94f, u);
                spineSy = Mathf.Lerp(1.00f, 0.93f, u);
                rLegSy = Mathf.Lerp(1.00f, 0.94f, u);
                lLegSy = Mathf.Lerp(1.00f, 0.94f, u);
                armsSy = Mathf.Lerp(1.00f, 0.97f, u);
            }
            else if (n < takeoffNorm + 0.05f)
            {
                // Explosive catapult launch impulse
                float u = Smooth01((n - crouchPeak) / Mathf.Max(0.04f, (takeoffNorm + 0.05f) - crouchPeak));
                pelvisSy = Mathf.Lerp(0.94f, 1.04f, u);
                spineSy = Mathf.Lerp(0.93f, 1.05f, u);
                rLegSy = Mathf.Lerp(0.94f, 1.09f, u);
                lLegSy = Mathf.Lerp(0.94f, 1.04f, u);
                armsSy = Mathf.Lerp(0.97f, 1.04f, u);
            }
            else if (n < coilEnd)
            {
                // Flying Knee -> taut rubber-band coil tension (compresses slightly right before 4-frame detonation!)
                float start = takeoffNorm + 0.05f;
                float u = Smooth01((n - start) / Mathf.Max(0.05f, coilEnd - start));
                pelvisSy = Mathf.Lerp(1.04f, 0.95f, u);
                spineSy = Mathf.Lerp(1.05f, 0.96f, u);
                rLegSy = Mathf.Lerp(1.09f, 0.98f, u);
                lLegSy = Mathf.Lerp(1.04f, 0.98f, u);
                armsSy = Mathf.Lerp(1.04f, 0.97f, u);
            }
            else if (n < carryEnd)
            {
                // Violent 4-frame Detroit Smash detonation + locked impact carry (<= +12% arm, <= +6% spine — solid-body clamped!)
                float u = Smooth01((n - coilEnd) / Mathf.Max(0.04f, carryEnd - coilEnd));
                pelvisSy = Mathf.Lerp(0.95f, 1.04f, u);
                spineSy = Mathf.Lerp(0.96f, 1.06f, u);
                rLegSy = Mathf.Lerp(0.98f, 1.06f, u);
                lLegSy = Mathf.Lerp(0.98f, 1.04f, u);
                armsSy = Mathf.Lerp(0.97f, 1.12f, u);
            }
            else
            {
                // Smooth settle back to exact 1.00 before touchdown seam (0.86) into FlipKickRecovery!
                float u = Smooth01((n - carryEnd) / Mathf.Max(0.04f, settleEnd - carryEnd));
                pelvisSy = Mathf.Lerp(1.04f, 1.00f, u);
                spineSy = Mathf.Lerp(1.06f, 1.00f, u);
                rLegSy = Mathf.Lerp(1.06f, 1.00f, u);
                lLegSy = Mathf.Lerp(1.04f, 1.00f, u);
                armsSy = Mathf.Lerp(1.12f, 1.00f, u);
            }

            return new SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static SegmentedSquashStretch EvaluateComboKickSegmentedSquashStretch(float norm, float contactNorm, bool isHighKick)
        {
            float n = Mathf.Clamp01(norm);
            float coilEnd = Mathf.Max(0.08f, contactNorm - 0.11f);
            float strikePeak = Mathf.Min(0.55f, contactNorm + 0.03f);
            float followEnd = Mathf.Min(0.68f, strikePeak + 0.15f);
            float settleEnd = Mathf.Min(0.84f, followEnd + 0.14f);
            // Keep pelvis & planted supporting leg at exact 1.00 during grounded kicks so runtime
            // Squash & Stretch NEVER lifts or slides the weight-bearing foot off the floor!
            const float pelvisSy = 1.00f;
            const float plantLegSy = 1.00f;
            float spineSy, strikeLegSy, armsSy;

            if (n < coilEnd)
            {
                float u = Smooth01(n / coilEnd);
                spineSy = Mathf.Lerp(1.00f, 0.96f, u);
                strikeLegSy = Mathf.Lerp(1.00f, 0.96f, u);
                armsSy = Mathf.Lerp(1.00f, 1.03f, u);
            }
            else if (n < strikePeak)
            {
                float u = Smooth01((n - coilEnd) / Mathf.Max(0.05f, strikePeak - coilEnd));
                spineSy = Mathf.Lerp(0.96f, isHighKick ? 1.05f : 1.04f, u);
                strikeLegSy = Mathf.Lerp(0.96f, isHighKick ? 1.12f : 1.10f, u);
                armsSy = Mathf.Lerp(1.03f, 1.06f, u);
            }
            else if (n < followEnd)
            {
                float u = Smooth01((n - strikePeak) / Mathf.Max(0.06f, followEnd - strikePeak));
                spineSy = Mathf.Lerp(isHighKick ? 1.05f : 1.04f, 0.99f, u);
                strikeLegSy = Mathf.Lerp(isHighKick ? 1.12f : 1.10f, 1.00f, u);
                armsSy = Mathf.Lerp(1.06f, 1.01f, u);
            }
            else
            {
                // Settle cleanly back to 1.00 so the entire idle recovery plays with undistorted solid proportions!
                float u = Smooth01((n - followEnd) / Mathf.Max(0.05f, settleEnd - followEnd));
                spineSy = Mathf.Lerp(0.99f, 1.00f, u);
                strikeLegSy = 1.00f;
                armsSy = Mathf.Lerp(1.01f, 1.00f, u);
            }

            // Both LowKick & 360-spin HighKick strike with RightLeg off planted LeftLeg (locked 1.00f).
            return new SegmentedSquashStretch(pelvisSy, spineSy, strikeLegSy, plantLegSy, armsSy);
        }

        public static SegmentedSquashStretch EvaluateComboTornadoSegmentedSquashStretch(
            float norm,
            float takeoffNorm = 18f / 81f,
            float contactNorm = 29f / 81f,
            float landNorm = 47f / 81f)
        {
            float n = Mathf.Clamp01(norm);
            float crouchPeak = takeoffNorm * 0.45f;
            float pelvisSy, spineSy, rLegSy, lLegSy, armsSy;

            if (n < crouchPeak)
            {
                float u = Smooth01(n / Mathf.Max(0.04f, crouchPeak));
                pelvisSy = Mathf.Lerp(1.00f, 0.94f, u);
                spineSy = Mathf.Lerp(1.00f, 0.93f, u);
                rLegSy = Mathf.Lerp(1.00f, 0.96f, u);
                lLegSy = Mathf.Lerp(1.00f, 0.94f, u);
                armsSy = Mathf.Lerp(1.00f, 1.04f, u);
            }
            else if (n < takeoffNorm + 0.04f)
            {
                float u = Smooth01((n - crouchPeak) / Mathf.Max(0.04f, (takeoffNorm + 0.04f) - crouchPeak));
                pelvisSy = Mathf.Lerp(0.94f, 1.04f, u);
                spineSy = Mathf.Lerp(0.93f, 1.05f, u);
                rLegSy = Mathf.Lerp(0.96f, 0.97f, u);
                lLegSy = Mathf.Lerp(0.94f, 1.09f, u);
                armsSy = Mathf.Lerp(1.04f, 1.06f, u);
            }
            else if (n < contactNorm + 0.04f)
            {
                float u = Smooth01((n - (takeoffNorm + 0.04f)) / Mathf.Max(0.05f, (contactNorm + 0.04f) - (takeoffNorm + 0.04f)));
                pelvisSy = Mathf.Lerp(1.04f, 1.04f, u);
                spineSy = Mathf.Lerp(1.05f, 1.06f, u);
                rLegSy = Mathf.Lerp(0.97f, 1.12f, u);
                lLegSy = Mathf.Lerp(1.09f, 1.04f, u);
                armsSy = Mathf.Lerp(1.06f, 1.07f, u);
            }
            else if (n < landNorm)
            {
                // Return cleanly to exact 1.00 solid proportions right at touchdown so both planted feet
                // and the grounded Right fingertip tripod maintain exact floor contact with zero float/clip!
                float u = Smooth01((n - (contactNorm + 0.04f)) / Mathf.Max(0.05f, landNorm - (contactNorm + 0.04f)));
                pelvisSy = Mathf.Lerp(1.04f, 1.00f, u);
                spineSy = Mathf.Lerp(1.06f, 1.00f, u);
                rLegSy = Mathf.Lerp(1.12f, 1.00f, u);
                lLegSy = Mathf.Lerp(1.04f, 1.00f, u);
                armsSy = Mathf.Lerp(1.07f, 1.00f, u);
            }
            else
            {
                pelvisSy = 1.00f;
                spineSy = 1.00f;
                rLegSy = 1.00f;
                lLegSy = 1.00f;
                armsSy = 1.00f;
            }

            return new SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        private static void ApplySegmentedBoneScales(CharacterRigController rig, in SegmentedSquashStretch seg)
        {
            SetVolScale(rig, "Hips", seg.PelvisSy);

            // Distribute torso stretch smoothly across Spine / Spine1 / Spine2 (cube root per segment!)
            float spineSegSy = Mathf.Pow(Mathf.Max(0.85f, seg.SpineSy), 1f / 3f);
            SetVolScale(rig, "Spine", spineSegSy);
            SetVolScale(rig, "Spine1", spineSegSy);
            SetVolScale(rig, "Spine2", spineSegSy);

            // Counter-scale Head nearly 1:1 so Niko's head stays rock-solid and never stretches visibly!
            float headCompSy = 1f / Mathf.Pow(Mathf.Max(0.85f, seg.PelvisSy * seg.SpineSy), 0.92f);
            SetVolScale(rig, "Head", headCompSy);

            SetVolScale(rig, "RightUpLeg", 1f + (seg.RightLegSy - 1f) * 0.45f);
            SetVolScale(rig, "RightLeg", seg.RightLegSy);
            SetVolScale(rig, "RightFoot", 1f + (seg.RightLegSy - 1f) * 0.55f);

            SetVolScale(rig, "LeftUpLeg", 1f + (seg.LeftLegSy - 1f) * 0.45f);
            SetVolScale(rig, "LeftLeg", seg.LeftLegSy);

            float upperArmSy = 1f + (seg.ArmsSy - 1f) * 0.50f;
            SetVolScale(rig, "LeftArm", upperArmSy);
            SetVolScale(rig, "LeftForeArm", seg.ArmsSy);
            SetVolScale(rig, "RightArm", upperArmSy);
            SetVolScale(rig, "RightForeArm", seg.ArmsSy);
        }

        private static void SetVolScale(CharacterRigController rig, string boneName, float sy)
        {
            if (!rig.TryGetBone(boneName, out Transform bone) || bone == null) return;
            // Hard solid-body clamp (Docs/animation-direction.md §4: <= 13% max per-bone scale!)
            float clampedY = Mathf.Clamp(sy, 0.90f, 1.13f);
            float sxz = 1f / Mathf.Sqrt(clampedY);
            bone.localScale = new Vector3(sxz, clampedY, sxz);
        }

        private static float EvaluateSmearStretch(float norm, float contactNorm, out float weight, out Color sheen)
        {
            sheen = StrikeSmearSheen;
            float start = contactNorm - 0.11f;
            float peak = contactNorm - 0.02f;
            float end = contactNorm + 0.06f;

            // Strictly gated to the fast chamber->strike whip snap around contactNorm:
            // ZERO smear during pivot/spin-up and ZERO lingering blob during CCW follow-through!
            if (norm < start || norm > end)
            {
                weight = 18.0f;
                return 0f;
            }

            if (norm < peak)
            {
                float rampIn = Smooth01((norm - start) / Mathf.Max(0.02f, peak - start));
                weight = 14.0f;
                return 1.05f * rampIn;
            }

            float fadeOut = 1f - Smooth01((norm - peak) / Mathf.Max(0.02f, end - peak));
            weight = 18.0f;
            return 1.05f * fadeOut;
        }

        private static float EvaluateHorizSpeed(float norm, float launchSpd, float contactNorm)
        {
            float hangStart = Mathf.Max(0.15f, contactNorm - 0.08f);
            float hangEnd = Mathf.Min(0.76f, contactNorm + 0.10f);
            if (norm < hangStart)
            {
                return launchSpd * Mathf.Lerp(1.04f, 0.90f, norm / hangStart);
            }
            if (norm < hangEnd)
            {
                float u = (norm - hangStart) / Mathf.Max(0.05f, hangEnd - hangStart);
                return launchSpd * Mathf.Lerp(0.90f, 0.64f, Smooth01(u));
            }
            float r = (norm - hangEnd) / Mathf.Max(0.05f, 1f - hangEnd);
            return launchSpd * Mathf.Lerp(0.64f, 0.78f, Smooth01(r));
        }

        private static float EvaluatePunchSmearStretch(float norm, float contactNorm, out float weight, out Color sheen)
        {
            sheen = DekuSmearSheen;
            // Tight explosive Sakuga whip window gated strictly to the diagonal downward detonation (f43..f52)
            float start = contactNorm - 0.065f;
            float peak = contactNorm - 0.010f;
            float end = contactNorm + 0.055f;

            if (norm < start || norm > end)
            {
                weight = 18.0f;
                return 0f;
            }

            if (norm < peak)
            {
                float rampIn = Smooth01((norm - start) / Mathf.Max(0.015f, peak - start));
                weight = 10.5f;
                return 1.38f * rampIn;
            }

            float fadeOut = 1f - Smooth01((norm - peak) / Mathf.Max(0.015f, end - peak));
            weight = 20.0f;
            return 1.38f * fadeOut;
        }

        private bool StepDekuSmashPunch(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY,
            out float sampledFloorY)
        {
            sampledFloorY = root != null ? root.position.y : 0f;

            if (state.AttackHitstopT > 0f)
            {
                state.AttackHitstopT = Mathf.Max(0f, state.AttackHitstopT - dt);
                state.AttackWeight = 1f;
                if (probeFloor != null && root != null && probeFloor(root.position, out float hsFloor))
                {
                    sampledFloorY = hsFloor;
                    state.JumpLift = Mathf.Max(0f, root.position.y - hsFloor);
                }
                return true;
            }

            if (punchPostImpactPhase == PunchPostImpactPhase.LandedRecovery)
            {
                return StepPunchPostImpactLandedRecovery(
                    rig, root, cameraImpulse, dustVfx, dt, liveInput, probeFloor, snapRootY, out sampledFloorY);
            }

            if (punchPostImpactPhase == PunchPostImpactPhase.Falling)
            {
                return StepPunchPostImpactFall(
                    rig, root, cameraImpulse, dustVfx, dt, liveInput, probeFloor, moveRoot, snapRootY, out sampledFloorY);
            }

            float dur = Mathf.Max(1e-4f, state.AttackDur);
            state.AttackTimer += dt;
            float rawRatio = state.AttackTimer / dur;
            float norm = Mathf.Clamp01(rawRatio);

            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset);
            float crouchNorm = Mathf.Clamp01(library.dekuSmashPunchCrouchFrame / (float)lastF);
            float takeoffNorm = Mathf.Clamp01(takeoffF / (float)lastF);
            float contactNorm = Mathf.Clamp01(contactF / (float)lastF);
            float followThroughNorm = Mathf.Clamp(
                (library != null && library.dekuSmashPunchFollowThroughFrame > contactF
                    ? library.dekuSmashPunchFollowThroughFrame
                    : contactF + 8) / (float)lastF,
                contactNorm + 0.06f,
                0.82f);
            float landNorm = Mathf.Clamp01(library.dekuSmashPunchLandFrame / (float)lastF);

            Vector3 before = root != null ? root.position : Vector3.zero;

            // Smoothly track locked-on target before impact so a stepping/rotating boss stays aligned with Niko's fist
            if (!state.AttackImpactFired && punchLockTarget != null && punchLockTarget.gameObject.activeInHierarchy && root != null)
            {
                Vector3 toTarget = punchLockTarget.position - before;
                toTarget.y = 0f;
                float distToCenter = toTarget.magnitude;
                if (distToCenter > 0.15f)
                {
                    Vector3 desiredDir = toTarget / distToCenter;
                    float maxRad = 160f * Mathf.Deg2Rad * dt;
                    Vector3 tracked = Vector3.RotateTowards(state.AttackDir, desiredDir, maxRad, 0f);
                    tracked.y = 0f;
                    if (tracked.sqrMagnitude > 1e-4f)
                    {
                        state.AttackDir = tracked.normalized;
                        state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
                        state.MoveDir = state.AttackDir;
                        root.rotation = Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
                    }
                }

                // Arrest excess horizontal pass-through speed once Niko reaches the target's physical surface
                if (!attackGroundedWindup && !punchContactBraked)
                {
                    float distToSurface = distToCenter - punchTargetSurfaceRadius;
                    if (distToSurface <= contactLocalOffset.z * 0.88f)
                    {
                        launchHorizSpeed = Mathf.Min(launchHorizSpeed, 1.35f);
                        punchContactBraked = true;
                    }
                }
            }

            // --- PHASE A: Deep grounded power crouch -> explosive super-leap push-off ---
            if (attackGroundedWindup)
            {
                float curFwd = SampleDekuSmashRootForwardMeters(norm);
                float deltaFwd = HasActiveDekuSmashRoot()
                    ? Mathf.Max(0f, curFwd - prevGroundedRootFwd)
                    : (launchHorizSpeed * 0.25f) * dt;
                prevGroundedRootFwd = curFwd;

                moveRoot?.Invoke(state.AttackDir * deltaFwd);
                Vector3 gPos = root != null ? root.position : (before + state.AttackDir * deltaFwd);

                float gFloorY = gPos.y - 25f;
                bool gHasFloor = probeFloor != null && probeFloor(gPos, out gFloorY);
                float dropThresh = cfg != null ? cfg.ledgeDropThreshold : 0.35f;

                if (!attackPivotDustFired && norm >= crouchNorm)
                {
                    attackPivotDustFired = true;
                    rig?.CloakPhysics?.AddCloakGust(0.45f);
                    if (dustVfx != null && gHasFloor)
                    {
                        dustVfx.SpawnBurst(new Vector3(gPos.x, gFloorY, gPos.z), DustBurstKind.Takeoff, state.AttackDir, 0.75f);
                    }
                }

                bool walkedOffEdge = !gHasFloor || gPos.y > gFloorY + dropThresh;
                if (norm >= takeoffNorm || walkedOffEdge)
                {
                    attackGroundedWindup = false;
                    state.AttackTakeoffFired = true;
                    state.Airborne = true;
                    state.AttackAirUsed = true;
                    state.VelY = punchLaunchUpVy;
                    state.AirVel = state.AttackDir * launchHorizSpeed;
                    state.FallPeakY = gPos.y;
                    cameraImpulse?.AddVerticalImpact(0.065f);
                    rig?.CloakPhysics?.AddCloakGust(1.10f);
                    if (dustVfx != null && gHasFloor)
                    {
                        dustVfx.SpawnBurst(new Vector3(gPos.x, gFloorY, gPos.z), DustBurstKind.Takeoff, state.AttackDir, 1.35f);
                    }
                }
                else if (gHasFloor)
                {
                    sampledFloorY = gFloorY;
                    snapRootY?.Invoke(CharacterLocomotionState.Damp(gPos.y, gFloorY, 26f, dt));
                }

                state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
                state.MoveDir = state.AttackDir;
                state.SpeedMeter = deltaFwd / Mathf.Max(1e-4f, dt);
                state.JumpLift = 0f;
                state.AttackWeight = 1f;
                return true;
            }

            // --- PHASE B & C: Flying Knee launch -> 10f high coil -> diagonal downward meteor surge ---
            // On confirmed contact, arrest forward horizontal velocity immediately so Niko stays around the impact area
            // instead of flying forward past the struck enemy. Missed punches retain their normal forward carry & roll.
            bool inConfirmedHold = punchPostImpactPhase == PunchPostImpactPhase.Hold;
            float horizSpd;
            if (inConfirmedHold)
            {
                punchPostImpactHorizSpeed *= Mathf.Exp(-14f * dt);
                horizSpd = punchPostImpactHorizSpeed;
            }
            else
            {
                horizSpd = EvaluateDekuHorizSpeed(norm, launchHorizSpeed, takeoffNorm, contactNorm, landNorm);
            }

            float baseFallG = cfg != null ? cfg.fallGravity : 28f;
            float termVel = cfg != null ? cfg.terminalVel : -18f;
            float hangStart = Mathf.Max(takeoffNorm + 0.12f, contactNorm - 0.24f);
            float hangEnd = Mathf.Min(0.72f, contactNorm + 0.09f);
            float effGravity;

            if (inConfirmedHold)
            {
                // Preserve the impact follow-through silhouette cleanly in place before releasing into downward fall
                effGravity = baseFallG * 0.18f;
                state.VelY = Mathf.Lerp(state.VelY, -0.55f, 1f - Mathf.Exp(-12f * dt));
            }
            else if (norm < hangStart)
            {
                effGravity = baseFallG * 0.72f;
            }
            else if (norm < hangEnd)
            {
                // Natural anime apex hang across high-cocked bow coil & diagonal downward Meteor Smash!
                effGravity = baseFallG * 0.22f;
                state.VelY = Mathf.Lerp(state.VelY, Mathf.Clamp(state.VelY, -0.4f, 0.8f), 1f - Mathf.Exp(-11f * dt));
            }
            else
            {
                // Weighted diagonal post-smash dive carrying seamlessly into FlipKickRecovery roll (missed punches)
                effGravity = baseFallG * 1.38f;
            }

            float dy = CharacterGravityPhysics.IntegrateVertical(state.VelY, effGravity, termVel, dt, out float nextVy);
            state.VelY = nextVy;

            state.AirVel = state.AttackDir * horizSpd;
            Vector3 motion = new(state.AirVel.x * dt, dy, state.AirVel.z * dt);
            CollisionFlags moveFlags = moveRoot != null ? moveRoot(motion) : CollisionFlags.None;
            if ((moveFlags & CollisionFlags.Above) != 0 && state.VelY > 0f)
            {
                state.VelY = 0f;
            }
            if ((moveFlags & CollisionFlags.Sides) != 0)
            {
                launchHorizSpeed = Mathf.Min(launchHorizSpeed, 1.2f);
                punchPostImpactHorizSpeed = 0f;
                state.AirVel = state.AttackDir * (inConfirmedHold ? 0f : launchHorizSpeed);
            }

            Vector3 rootPos = root != null ? root.position : (before + motion);
            Quaternion rootRot = root != null ? root.rotation : Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            state.FallPeakY = Mathf.Max(state.FallPeakY, rootPos.y);

            // Confirmed physical contact check (runs strictly ONCE at contactFrame = 48).
            // Screen Impact, boss heavy stagger, radial pressure wave, bilateral wind, and in-place post-impact
            // downward fall activate ONLY when the fist physically connects with a valid combat target.
            if (!state.AttackImpactFired && norm >= contactNorm)
            {
                state.AttackImpactFired = true;

                Vector3 impactWorld = rootPos + rootRot * contactLocalOffset;
                Vector3? liveHandPos = null;
                if (rig != null && rig.TryGetBone("RightHand", out Transform rightHand) && rightHand != null)
                {
                    liveHandPos = rightHand.position;
                }

                float attackerSpeed = Mathf.Max(state.SpeedMeter, launchHorizSpeed);
                bool hitTarget = CombatImpactTargetResolver.TryResolveStrikeTarget(
                    root,
                    impactWorld,
                    state.AttackDir,
                    liveHandPos,
                    attackerSpeed,
                    DekuContactStrikeRadius,
                    DekuContactForwardReach,
                    DekuContactDownwardSweep,
                    ~0,
                    confirmedHitRendererScratch,
                    out ResolvedCombatImpactTarget target);

                if (hitTarget)
                {
                    state.AttackConfirmedHit = true;
                    state.AttackHitstopT = DekuImpactHitstopSec;

                    Vector3 attackerCenter = rootPos + Vector3.up * 1.05f;
                    if (rig != null && rig.TryGetBone("Spine1", out Transform spine) && spine != null)
                    {
                        attackerCenter = spine.position;
                    }

                    // 1. Dispatch physical knockback + decisive heavy stagger override ONCE to the struck target
                    CombatImpactReactionReport reactionReport = default;
                    float intensity = target.Intensity;
                    if (target.ImpactReceiver != null)
                    {
                        var impactHit = new CombatImpactHit
                        {
                            ContactWorldPos = target.ContactWorldPos,
                            SurfaceNormal = target.SurfaceNormal,
                            ImpactDirection = state.AttackDir,
                            AttackerWorldPos = attackerCenter,
                            ImpulseStrength = intensity,
                            HitstopSec = DekuImpactHitstopSec,
                            AttackerRoot = root,
                            ForceHeavyStaggerOverride = true,
                        };
                        reactionReport = target.ImpactReceiver.ReceiveCombatImpact(in impactHit);
                        if (reactionReport.Accepted)
                        {
                            intensity = Mathf.Clamp(intensity * Mathf.Lerp(0.95f, 1.08f, reactionReport.RecoilWeight01), 0.65f, 1.52f);
                        }
                    }

                    // 2. Engage in-place post-impact follow-through hold -> controlled downward fall
                    punchPostImpactPhase = PunchPostImpactPhase.Hold;
                    punchImpactRootPos = rootPos;
                    punchPostImpactHorizSpeed = Mathf.Min(launchHorizSpeed * 0.10f, 0.72f);
                    launchHorizSpeed = punchPostImpactHorizSpeed;
                    state.AirVel = state.AttackDir * punchPostImpactHorizSpeed;
                    state.VelY = Mathf.Clamp(state.VelY * 0.25f, -0.8f, 0.4f);

                    cameraImpulse?.AddShake(0.46f);
                    cameraImpulse?.AddVerticalImpact(0.145f);
                    rig?.CloakPhysics?.AddCloakGust(1.65f);

                    var confirmedHit = new ConfirmedCombatHit
                    {
                        HitId = ++nextConfirmedHitId,
                        AttackClipId = (int)state.AttackClip,
                        IsSmashPunch = true,
                        AttackerRoot = root,
                        TargetRoot = target.TargetRoot,
                        HitCollider = target.HitCollider,
                        ImpactReceiver = target.ImpactReceiver,
                        AttackerWorldPos = attackerCenter,
                        ContactWorldPos = target.ContactWorldPos,
                        SurfaceNormal = target.SurfaceNormal,
                        ImpactDirection = state.AttackDir,
                        TargetCenterWorld = target.TargetCenterWorld,
                        TargetForward = target.TargetForward,
                        TargetWorldRadius = target.TargetWorldRadius,
                        Intensity = intensity,
                        HitstopSec = DekuImpactHitstopSec,
                        IsBoss = target.IsBoss,
                        TargetWasAttacking = target.TargetWasAttacking,
                        ForceHeavyStaggerOverride = true,
                        TargetRenderers = target.TargetRenderers,
                        ReactionReport = reactionReport,
                    };

                    OnAttackConfirmedHit?.Invoke(confirmedHit);
                    OnAttackImpact?.Invoke(confirmedHit.ContactWorldPos, state.AttackDir);
                    DevLog.Event("Attack", "ConfirmedHit",
                        $"id={confirmedHit.HitId} clip=DekuSmashPunch target={(target.TargetRoot != null ? target.TargetRoot.name : "none")} " +
                        $"boss={target.IsBoss} pos=({target.ContactWorldPos.x:F2},{target.ContactWorldPos.y:F2},{target.ContactWorldPos.z:F2})");
                }
                else
                {
                    // Clean miss: zero hitstop freeze, zero impact VFX, zero boss stagger — retain normal animation & recovery
                    state.AttackConfirmedHit = false;
                    rig?.CloakPhysics?.AddCloakGust(0.55f);
                    OnAttackMissed?.Invoke(state.AttackClip);
                    DevLog.Event("Attack", "Miss",
                        $"clip=DekuSmashPunch frame={contactF} pos=({impactWorld.x:F2},{impactWorld.y:F2},{impactWorld.z:F2})");
                }
            }

            state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
            state.MoveDir = state.AttackDir;
            state.SpeedMeter = horizSpd;
            state.Airborne = true;
            state.AttackWeight = 1f;

            // Real swept floor check on descent
            float tdNorm = Mathf.Min(0.89f, landNorm);
            Vector3 probeOrigin = dy <= 0f
                ? new Vector3(rootPos.x, Mathf.Max(before.y, rootPos.y), rootPos.z)
                : rootPos;
            float floorY = rootPos.y - 25f;
            bool hasFloor = probeFloor != null && probeFloor(probeOrigin, out floorY);
            if (hasFloor)
            {
                sampledFloorY = floorY;
                state.JumpLift = Mathf.Max(0f, rootPos.y - floorY);

                if (rootPos.y < floorY)
                {
                    snapRootY?.Invoke(floorY);
                    rootPos = root != null ? root.position : new Vector3(rootPos.x, floorY, rootPos.z);
                    if (norm < tdNorm && state.VelY < 0f) state.VelY = 0f;
                    state.JumpLift = 0f;
                }
            }
            else
            {
                state.JumpLift = 0f;
            }

            // Confirmed-hit post-impact transition: once the impact follow-through pose (f48..f56) has registered,
            // transition smoothly into a controlled in-place downward fall (never continuing forward into a roll!).
            if (punchPostImpactPhase == PunchPostImpactPhase.Hold)
            {
                bool nearGroundInHold = hasFloor && rootPos.y <= floorY + 0.10f && norm >= contactNorm + 0.05f;
                if (nearGroundInHold)
                {
                    snapRootY?.Invoke(floorY);
                    BeginPunchPostImpactLandedRecovery(rig, root, cameraImpulse, dustVfx, floorY);
                    return true;
                }

                if (norm >= followThroughNorm)
                {
                    punchPostImpactPhase = PunchPostImpactPhase.Falling;
                    punchPostImpactHoldNorm = norm;
                    punchPostImpactFallElapsed = 0f;
                    punchPostImpactHorizSpeed = 0f;
                    state.AirVel = Vector3.zero;
                    state.SpeedMeter = 0f;
                    state.VelY = Mathf.Min(state.VelY, -1.25f);
                    DevLog.Action("Attack", "SmashPunchFallStart",
                        $"root=({rootPos.x:F2},{rootPos.y:F2},{rootPos.z:F2}) holdNorm={norm:F2}");
                }
                return true;
            }

            if (hasFloor)
            {
                bool touchedGround = norm >= tdNorm &&
                    (CharacterGravityPhysics.HasTouchedFloor(before.y, rootPos.y, state.VelY, true, floorY) ||
                     ((moveFlags & CollisionFlags.Below) != 0 && state.VelY <= 0f && rootPos.y <= floorY + 0.08f) ||
                     rootPos.y <= floorY + 0.06f);
                if (touchedGround)
                {
                    snapRootY?.Invoke(floorY);
                    if (TryStartAfterKickRecovery(rig, root, cameraImpulse, dustVfx, floorY))
                    {
                        return true;
                    }
                    FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: false);
                    return false;
                }
            }

            // Hold clean f79 dive-brace pose briefly (up to 0.28s) if nearing ground so higher leaps still shoulder-roll seamlessly!
            float waitPastEnd = state.AttackTimer - dur;
            if (rawRatio < 1f || (hasFloor && (rootPos.y - floorY) < 2.2f && waitPastEnd < MaxLandingWaitSec))
            {
                return true;
            }

            if (hasFloor && rootPos.y <= floorY + 0.16f)
            {
                snapRootY?.Invoke(floorY);
                if (TryStartAfterKickRecovery(rig, root, cameraImpulse, dustVfx, floorY))
                {
                    return true;
                }
                FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: false);
                return false;
            }

            FinishAttackToAirborne(rig, rootPos);
            return false;
        }

        private bool StepPunchPostImpactFall(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY,
            out float sampledFloorY)
        {
            sampledFloorY = root != null ? root.position.y : 0f;
            punchPostImpactFallElapsed += dt;

            // Keep Niko anchored horizontally right around the impact area while falling cleanly downward
            punchPostImpactHorizSpeed *= Mathf.Exp(-16f * dt);
            float baseFallG = cfg != null ? cfg.fallGravity : 28f;
            float termVel = cfg != null ? cfg.terminalVel : -18f;
            float dy = CharacterGravityPhysics.IntegrateVertical(state.VelY, baseFallG * 0.92f, termVel, dt, out float nextVy);
            state.VelY = nextVy;
            state.AirVel = state.AttackDir * punchPostImpactHorizSpeed;

            Vector3 before = root != null ? root.position : Vector3.zero;
            Vector3 motion = new(state.AirVel.x * dt, dy, state.AirVel.z * dt);
            CollisionFlags moveFlags = moveRoot != null ? moveRoot(motion) : CollisionFlags.None;
            Vector3 rootPos = root != null ? root.position : (before + motion);

            state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
            state.MoveDir = state.AttackDir;
            state.SpeedMeter = punchPostImpactHorizSpeed;
            state.Airborne = true;
            state.AttackWeight = 1f;

            Vector3 probeOrigin = new(rootPos.x, Mathf.Max(before.y, rootPos.y), rootPos.z);
            float floorY = rootPos.y - 25f;
            bool hasFloor = probeFloor != null && probeFloor(probeOrigin, out floorY);
            if (hasFloor)
            {
                sampledFloorY = floorY;
                state.JumpLift = Mathf.Max(0f, rootPos.y - floorY);

                bool touchedGround =
                    CharacterGravityPhysics.HasTouchedFloor(before.y, rootPos.y, state.VelY, true, floorY) ||
                    ((moveFlags & CollisionFlags.Below) != 0 && state.VelY <= 0f && rootPos.y <= floorY + 0.08f) ||
                    rootPos.y <= floorY + 0.06f;

                if (touchedGround)
                {
                    snapRootY?.Invoke(floorY);
                    BeginPunchPostImpactLandedRecovery(rig, root, cameraImpulse, dustVfx, floorY);
                    return true;
                }
            }
            else
            {
                state.JumpLift = 0f;
            }

            if (punchPostImpactFallElapsed >= DekuPostImpactMaxFallSec)
            {
                FinishAttackToAirborne(rig, rootPos);
                return false;
            }

            return true;
        }

        private void BeginPunchPostImpactLandedRecovery(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float floorY)
        {
            float impactVy = Mathf.Abs(state.VelY);
            float cushionAmp = Mathf.Clamp(impactVy / 10.5f, 0.72f, 1.28f);

            punchPostImpactPhase = PunchPostImpactPhase.LandedRecovery;
            punchPostImpactHorizSpeed = 0f;
            punchPostImpactLandTimer = 0f;
            punchPostImpactLandClip = library != null && library.GetClip(CharacterClipId.HardLand) != null
                ? CharacterClipId.HardLand
                : (library != null && library.GetClip(CharacterClipId.MediumLand) != null
                    ? CharacterClipId.MediumLand
                    : CharacterClipId.Idle);
            float rawClipDur = library != null
                ? library.GetDuration(punchPostImpactLandClip, DekuPostImpactLandDurSec)
                : DekuPostImpactLandDurSec;
            float animScale = cfg != null ? Mathf.Clamp(cfg.hardLandAnimScale, 0.85f, 1.35f) : 1.05f;
            punchPostImpactLandDur = Mathf.Clamp(rawClipDur / animScale, 0.55f, 1.25f);

            state.Airborne = false;
            state.Falling = false;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            state.SpeedMeter = 0f;
            state.JumpLift = 0f;
            state.AttackWeight = 1f;

            cameraImpulse?.AddVerticalImpact(0.068f * cushionAmp);
            rig?.CloakPhysics?.AddCloakGust(0.62f * cushionAmp);
            if (dustVfx != null && root != null)
            {
                Vector3 landPos = new(root.position.x, floorY, root.position.z);
                dustVfx.SpawnBurst(landPos, DustBurstKind.Land, state.AttackDir, Mathf.Clamp(1.05f * cushionAmp, 0.85f, 1.40f));
            }

            if (poseInertia != null && rig != null)
            {
                poseInertia.CaptureLive(rig);
                poseInertia.Play("medland-in", 0.095f);
            }

            DevLog.Action("Attack", "SmashPunchCollapseLand",
                $"clip={punchPostImpactLandClip} dur={punchPostImpactLandDur:F2}s pos={(root != null ? root.position : Vector3.zero)}");
        }

        private bool StepPunchPostImpactLandedRecovery(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Action<float> snapRootY,
            out float sampledFloorY)
        {
            sampledFloorY = root != null ? root.position.y : 0f;
            punchPostImpactLandTimer += dt;
            float norm = punchPostImpactLandDur > 1e-4f
                ? Mathf.Clamp01(punchPostImpactLandTimer / punchPostImpactLandDur)
                : 1f;

            Vector3 pos = root != null ? root.position : Vector3.zero;
            float floorY = pos.y;
            if (probeFloor != null && probeFloor(pos, out float probedY))
            {
                floorY = probedY;
                sampledFloorY = probedY;
                snapRootY?.Invoke(probedY);
            }

            state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
            state.MoveDir = state.AttackDir;
            state.SpeedMeter = 0f;
            state.Walk = 0f;
            state.Pace = 0f;
            state.Airborne = false;
            state.JumpLift = 0f;
            state.AttackWeight = 1f;

            bool allowMoveExit = norm >= DekuPostImpactLandCancelNorm && liveInput.sqrMagnitude > 0.04f;
            if (norm < 1f && !allowMoveExit)
            {
                return true;
            }

            FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: true);
            return false;
        }

        private void ApplyPunchPostImpactFallOverlay(CharacterRigController rig, Transform root)
        {
            Transform refRoot = root;
            if (refRoot == null && rig.TryGetBone("Hips", out Transform hipsT) && hipsT != null)
            {
                refRoot = hipsT.root;
            }
            Vector3 faceRight = refRoot != null ? refRoot.right : Vector3.Cross(Vector3.up, state.AttackDir).normalized;
            if (faceRight.sqrMagnitude < 1e-4f) faceRight = Vector3.right;
            Vector3 faceForward = refRoot != null ? refRoot.forward : state.AttackDir;
            if (faceForward.sqrMagnitude < 1e-4f) faceForward = Vector3.forward;
            Vector3 worldUp = Vector3.up;

            // Smooth aftermath progression: spent punch recoil easing into balanced downward brace
            float blendIn = Smooth01(punchPostImpactFallElapsed / 0.16f);
            float settleT = Smooth01((punchPostImpactFallElapsed - 0.14f) / 0.30f);
            float spentFade = 1f - settleT * 0.45f;

            // Torso eases back out of the forward lunge with residual right-shoulder follow-through twist
            float torsoPitchRad = Mathf.Lerp(-0.18f, 0.10f, settleT) * blendIn;
            float torsoTwistRad = 0.24f * blendIn * spentFade;
            RotateBoneWorld(rig, "Hips", faceRight, torsoPitchRad * 0.25f);
            RotateBoneWorld(rig, "Spine", faceRight, torsoPitchRad * 0.35f);
            RotateBoneWorld(rig, "Spine1", faceRight, torsoPitchRad * 0.40f);
            RotateBoneWorld(rig, "Spine2", worldUp, torsoTwistRad);
            RotateBoneWorld(rig, "Neck", faceRight, 0.10f * blendIn);
            RotateBoneWorld(rig, "Head", faceRight, 0.14f * blendIn);

            // Spent punching right arm relaxes heavy & downward while left arm opens slightly for balance
            RotateBoneWorld(rig, "RightShoulder", faceForward, -0.10f * blendIn);
            RotateBoneWorld(rig, "RightArm", faceRight, 0.32f * blendIn * spentFade);
            RotateBoneWorld(rig, "RightArm", faceForward, -0.22f * blendIn * spentFade);
            RotateBoneWorld(rig, "RightForeArm", faceRight, 0.18f * blendIn * spentFade);
            RotateBoneWorld(rig, "LeftArm", faceForward, 0.20f * blendIn);
            RotateBoneWorld(rig, "LeftArm", faceRight, 0.14f * blendIn);

            // Legs drop intentionally beneath hips with athletic landing readiness
            float legBrace = 0.16f * blendIn;
            RotateBoneWorld(rig, "LeftUpLeg", faceRight, -legBrace);
            RotateBoneWorld(rig, "RightUpLeg", faceRight, -legBrace * 0.85f);
            RotateBoneWorld(rig, "LeftLeg", faceRight, legBrace * 1.15f);
            RotateBoneWorld(rig, "RightLeg", faceRight, legBrace * 1.15f);
        }

        private static void RotateBoneWorld(CharacterRigController rig, string boneName, Vector3 worldAxis, float rad)
        {
            if (Mathf.Abs(rad) < 1e-5f) return;
            if (!rig.TryGetBone(boneName, out Transform bone) || bone == null) return;
            bone.rotation = Quaternion.AngleAxis(rad * Mathf.Rad2Deg, worldAxis) * bone.rotation;
        }

        private void ResetPunchPostImpactState()
        {
            punchPostImpactPhase = PunchPostImpactPhase.None;
            punchPostImpactHoldNorm = 0f;
            punchPostImpactFallElapsed = 0f;
            punchPostImpactHorizSpeed = 0f;
            punchPostImpactLandTimer = 0f;
            punchPostImpactLandDur = DekuPostImpactLandDurSec;
            punchPostImpactLandClip = CharacterClipId.HardLand;
        }

        private static float EvaluateDekuHorizSpeed(float norm, float launchSpd, float takeoffNorm, float contactNorm, float landNorm)
        {
            float coilEnd = contactNorm - 0.07f;
            float carryEnd = contactNorm + 0.08f;
            if (norm < coilEnd)
            {
                // Taut rubber-band anticipation deceleration during Flying Knee -> 10f high-cocked bow coil!
                float u = Smooth01((norm - takeoffNorm) / Mathf.Max(0.05f, coilEnd - takeoffNorm));
                return launchSpd * Mathf.Lerp(1.04f, 0.56f, u);
            }
            if (norm < carryEnd)
            {
                // Explosive diagonal forward-downward lunge surge through contact & heavy impact carry!
                float u = Smooth01((norm - coilEnd) / Mathf.Max(0.04f, carryEnd - coilEnd));
                return launchSpd * Mathf.Lerp(0.56f, 1.32f, u);
            }
            // Smoothly velocity-match FlipKickRecovery f00's exact authored entry root speed (~7.46 m/s) for zero slide/hitch!
            float r = Smooth01((norm - carryEnd) / Mathf.Max(0.04f, 1f - carryEnd));
            return Mathf.Lerp(launchSpd * 1.32f, 7.46f, r);
        }

        private float SampleDekuSmashRootForwardMeters(float norm)
        {
            Vector2[] rootPts = library?.dekuSmashPunchRoot;
            if (rootPts == null || rootPts.Length == 0) return 0f;
            Vector2 r = CharacterAnimationLibrary.SampleRoot2D(rootPts, norm);
            float scale = library.modelToWorldScale > 0.1f ? library.modelToWorldScale : 2.15501f;
            return r.x * scale;
        }

        private bool HasActiveDekuSmashRoot()
        {
            return library != null && library.dekuSmashPunchRoot != null && library.dekuSmashPunchRoot.Length >= 2;
        }

        private bool StepComboTornadoKick(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            float dt,
            Vector3 liveInput,
            FloorProbeFn probeFloor,
            Func<Vector3, CollisionFlags> moveRoot,
            Action<float> snapRootY,
            out float sampledFloorY)
        {
            sampledFloorY = root != null ? root.position.y : 0f;

            if (state.AttackHitstopT > 0f)
            {
                state.AttackHitstopT = Mathf.Max(0f, state.AttackHitstopT - dt);
                state.AttackWeight = 1f;
                if (probeFloor != null && root != null && probeFloor(root.position, out float hsFloor))
                {
                    sampledFloorY = hsFloor;
                    state.JumpLift = Mathf.Max(0f, root.position.y - hsFloor);
                }
                return true;
            }

            float dur = Mathf.Max(1e-4f, state.AttackDur);
            state.AttackTimer += dt;
            float rawRatio = state.AttackTimer / dur;
            float norm = Mathf.Clamp01(rawRatio);

            GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset);
            float pivotNorm = Mathf.Clamp01(library.comboTornadoKickPivotFrame / (float)lastF);
            float takeoffNorm = Mathf.Clamp01(takeoffF / (float)lastF);
            float contactNorm = Mathf.Clamp01(contactF / (float)lastF);
            float landNorm = Mathf.Clamp01(library.comboTornadoKickLandFrame / (float)lastF);

            Vector3 before = root != null ? root.position : Vector3.zero;

            // --- PHASE A (f00..f18): Deep predatory tiger-crouch CCW pivot -> explosive skyward catapult ---
            if (attackGroundedWindup)
            {
                float curFwd = SampleComboTornadoRootForwardMeters(norm);
                float deltaFwd = HasActiveComboTornadoRoot()
                    ? Mathf.Max(0f, curFwd - prevGroundedRootFwd)
                    : (launchHorizSpeed * 0.55f) * dt;
                prevGroundedRootFwd = curFwd;

                if (deltaFwd > 1e-5f) moveRoot?.Invoke(state.AttackDir * deltaFwd);
                Vector3 gPos = root != null ? root.position : (before + state.AttackDir * deltaFwd);

                float gFloorY = gPos.y - 25f;
                bool gHasFloor = probeFloor != null && probeFloor(gPos, out gFloorY);
                float dropThresh = cfg != null ? cfg.ledgeDropThreshold : 0.35f;

                if (!attackPivotDustFired && norm >= pivotNorm)
                {
                    attackPivotDustFired = true;
                    rig?.CloakPhysics?.AddCloakGust(0.75f);
                    if (dustVfx != null && gHasFloor)
                    {
                        dustVfx.SpawnBurst(new Vector3(gPos.x, gFloorY, gPos.z), DustBurstKind.Takeoff, state.AttackDir, 0.90f);
                    }
                }

                bool walkedOffEdge = !gHasFloor || gPos.y > gFloorY + dropThresh;
                if (norm >= takeoffNorm || walkedOffEdge)
                {
                    attackGroundedWindup = false;
                    state.AttackTakeoffFired = true;
                    state.Airborne = true;
                    state.AttackAirUsed = true;
                    state.VelY = ComboTornadoLaunchUpVy;
                    state.AirVel = state.AttackDir * launchHorizSpeed;
                    state.FallPeakY = gPos.y;
                    cameraImpulse?.AddVerticalImpact(0.055f);
                    rig?.CloakPhysics?.AddCloakGust(1.05f);
                    if (dustVfx != null && gHasFloor)
                    {
                        dustVfx.SpawnBurst(new Vector3(gPos.x, gFloorY, gPos.z), DustBurstKind.Takeoff, state.AttackDir, 1.25f);
                    }
                }
                else if (gHasFloor)
                {
                    sampledFloorY = gFloorY;
                    snapRootY?.Invoke(CharacterLocomotionState.Damp(gPos.y, gFloorY, 26f, dt));
                }

                state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
                state.MoveDir = state.AttackDir;
                state.SpeedMeter = deltaFwd / Mathf.Max(1e-4f, dt);
                state.JumpLift = 0f;
                state.AttackWeight = 1f;
                return true;
            }

            // --- PHASE C (f47..f81): Iconic 3-point wide-lunge fingertip-tripod superhero landing & rise to idle ---
            if (state.AttackLandFired)
            {
                float curFwd = SampleComboTornadoRootForwardMeters(norm);
                float deltaFwd = HasActiveComboTornadoRoot() && !recoveryWallBlocked
                    ? Mathf.Max(0f, curFwd - prevGroundedRootFwd)
                    : 0f;
                prevGroundedRootFwd = curFwd;

                if (deltaFwd > 1e-5f)
                {
                    CollisionFlags landMoveFlags = moveRoot != null ? moveRoot(state.AttackDir * deltaFwd) : CollisionFlags.None;
                    if ((landMoveFlags & CollisionFlags.Sides) != 0)
                    {
                        recoveryWallBlocked = true;
                    }
                }

                Vector3 lPos = root != null ? root.position : (before + state.AttackDir * deltaFwd);
                float lFloorY = lPos.y - 25f;
                bool lHasFloor = probeFloor != null && probeFloor(lPos, out lFloorY);
                float dropThresh = cfg != null ? cfg.ledgeDropThreshold : 0.35f;

                if (!lHasFloor || lPos.y > lFloorY + dropThresh)
                {
                    FinishAttackToAirborne(rig, lPos);
                    return false;
                }

                sampledFloorY = lFloorY;
                snapRootY?.Invoke(lFloorY > lPos.y ? lFloorY : CharacterLocomotionState.Damp(lPos.y, lFloorY, 24f, dt));
                state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
                state.MoveDir = state.AttackDir;
                state.SpeedMeter = deltaFwd / Mathf.Max(1e-4f, dt);
                state.Airborne = false;
                state.JumpLift = 0f;
                state.AttackWeight = 1f;

                if (rawRatio < 1f) return true;

                FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, lFloorY, alreadyLandedVfx: true);
                return false;
            }

            // --- PHASE B (f18..f47): Aerial CCW Tornado Finisher volley & unbroken rotational follow-through ---
            float horizSpd = EvaluateHorizSpeed(norm, launchHorizSpeed, contactNorm);
            float baseFallG = cfg != null ? cfg.fallGravity : 28f;
            float termVel = cfg != null ? cfg.terminalVel : -18f;
            float hangStart = Mathf.Max(takeoffNorm + 0.04f, contactNorm - 0.07f);
            float hangEnd = Mathf.Min(landNorm - 0.04f, contactNorm + 0.10f);
            float effGravity;

            if (norm < hangStart)
            {
                effGravity = baseFallG * 0.86f;
            }
            else if (norm < hangEnd)
            {
                effGravity = baseFallG * 0.22f;
                state.VelY = Mathf.Lerp(state.VelY, Mathf.Clamp(state.VelY, -0.6f, 0.9f), 1f - Mathf.Exp(-12f * dt));
            }
            else
            {
                effGravity = baseFallG * 1.24f;
            }

            float dy = CharacterGravityPhysics.IntegrateVertical(state.VelY, effGravity, termVel, dt, out float nextVy);
            state.VelY = nextVy;
            state.AirVel = state.AttackDir * horizSpd;

            Vector3 motion = new(state.AirVel.x * dt, dy, state.AirVel.z * dt);
            CollisionFlags moveFlags = moveRoot != null ? moveRoot(motion) : CollisionFlags.None;
            if ((moveFlags & CollisionFlags.Above) != 0 && state.VelY > 0f)
            {
                state.VelY = 0f;
            }
            if ((moveFlags & CollisionFlags.Sides) != 0)
            {
                launchHorizSpeed = Mathf.Min(launchHorizSpeed, 1.0f);
                state.AirVel = state.AttackDir * launchHorizSpeed;
                recoveryWallBlocked = true;
            }

            Vector3 rootPos = root != null ? root.position : (before + motion);
            Quaternion rootRot = root != null ? root.rotation : Quaternion.Euler(0f, state.YawRad * Mathf.Rad2Deg, 0f);
            state.FallPeakY = Mathf.Max(state.FallPeakY, rootPos.y);

            if (!state.AttackImpactFired && norm >= contactNorm)
            {
                state.AttackImpactFired = true;
                state.AttackHitstopT = ComboTornadoHitstopSec;

                Vector3 impactWorld = rootPos + rootRot * contactLocalOffset;
                Vector3 resolvedContact = TryResolveAndDispatchKickHit(
                    rig,
                    root,
                    impactWorld,
                    state.AttackClip,
                    ComboTornadoHitstopSec,
                    strikeRadius: 0.72f,
                    forwardReach: 0.92f,
                    downwardSweep: 0.95f,
                    impulseScale: 1.18f,
                    forceHeavyStagger: true);

                cameraImpulse?.AddShake(0.38f);
                cameraImpulse?.AddVerticalImpact(0.12f);
                rig?.CloakPhysics?.AddCloakGust(1.45f);

                OnAttackImpact?.Invoke(resolvedContact, state.AttackDir);
                DevLog.Event("Attack", "Impact", $"clip=ComboTornadoKick frame={contactF} hit={state.AttackConfirmedHit} pos=({resolvedContact.x:F2},{resolvedContact.y:F2},{resolvedContact.z:F2})");
            }

            state.YawRad = Mathf.Atan2(state.AttackDir.x, state.AttackDir.z);
            state.MoveDir = state.AttackDir;
            state.SpeedMeter = horizSpd;
            state.Airborne = true;
            state.AttackWeight = 1f;

            Vector3 probeOrigin = dy <= 0f
                ? new Vector3(rootPos.x, Mathf.Max(before.y, rootPos.y), rootPos.z)
                : rootPos;
            float floorY = rootPos.y - 25f;
            bool hasFloor = probeFloor != null && probeFloor(probeOrigin, out floorY);
            if (hasFloor)
            {
                sampledFloorY = floorY;
                state.JumpLift = Mathf.Max(0f, rootPos.y - floorY);

                if (rootPos.y < floorY)
                {
                    snapRootY?.Invoke(floorY);
                    rootPos = root != null ? root.position : new Vector3(rootPos.x, floorY, rootPos.z);
                    if (norm < landNorm - 0.04f && state.VelY < 0f) state.VelY = 0f;
                    state.JumpLift = 0f;
                }

                bool touchedGround = norm >= landNorm - 0.04f &&
                    (CharacterGravityPhysics.HasTouchedFloor(before.y, rootPos.y, state.VelY, true, floorY) ||
                     ((moveFlags & CollisionFlags.Below) != 0 && state.VelY <= 0f && rootPos.y <= floorY + 0.08f) ||
                     rootPos.y <= floorY + 0.08f);

                if (touchedGround)
                {
                    snapRootY?.Invoke(floorY);
                    state.AttackLandFired = true;
                    state.Airborne = false;
                    state.VelY = 0f;
                    state.AirVel = Vector3.zero;
                    state.JumpLift = 0f;
                    if (norm < landNorm)
                    {
                        state.AttackTimer = landNorm * dur;
                        norm = landNorm;
                    }
                    prevGroundedRootFwd = SampleComboTornadoRootForwardMeters(norm);

                    cameraImpulse?.AddVerticalImpact(0.085f);
                    rig?.CloakPhysics?.AddCloakGust(0.90f);
                    dustVfx?.SpawnBurst(new Vector3(rootPos.x, floorY, rootPos.z), DustBurstKind.Land, state.AttackDir, 1.30f);
                    DevLog.Event("Attack", "ComboTornadoLand", $"norm={norm:F2}");
                    return true;
                }
            }
            else
            {
                state.JumpLift = 0f;
            }

            if (rawRatio < 1f) return true;

            if (hasFloor && rootPos.y <= floorY + 0.16f)
            {
                snapRootY?.Invoke(floorY);
                FinishAttackToGround(rig, root, cameraImpulse, dustVfx, liveInput, floorY, alreadyLandedVfx: false);
                return false;
            }

            FinishAttackToAirborne(rig, rootPos);
            return false;
        }

        private float SampleComboTornadoRootForwardMeters(float norm)
        {
            Vector2[] rootPts = library?.comboTornadoKickRoot;
            if (rootPts == null || rootPts.Length == 0) return 0f;
            Vector2 r = CharacterAnimationLibrary.SampleRoot2D(rootPts, norm);
            float scale = library.modelToWorldScale > 0.1f ? library.modelToWorldScale : 2.15501f;
            return r.x * scale;
        }

        private bool HasActiveComboTornadoRoot()
        {
            return library != null && library.comboTornadoKickRoot != null && library.comboTornadoKickRoot.Length >= 2;
        }

        private Vector3 SimulateComboTornadoTrajectory(Vector3 startPos, Vector3 dir, float launchSpd, float dur, float takeoffNorm, float contactNorm)
        {
            float groundFwd = HasActiveComboTornadoRoot()
                ? Mathf.Max(0f, SampleComboTornadoRootForwardMeters(takeoffNorm) - SampleComboTornadoRootForwardMeters(0f))
                : launchSpd * 0.55f * (takeoffNorm * dur);
            Vector3 takeoffPos = startPos + dir * groundFwd;
            return SimulateAirTrajectoryToNorm(takeoffPos, dir, ComboTornadoLaunchUpVy, launchSpd, dur, takeoffNorm, contactNorm, contactNorm);
        }

        private Vector3 SimulateDekuSmashTrajectory(Vector3 startPos, Vector3 dir, float launchSpd, float dur, float takeoffNorm, float contactNorm, float launchUpVy = DekuLaunchUpVy)
        {
            float groundFwd = HasActiveDekuSmashRoot()
                ? Mathf.Max(0f, SampleDekuSmashRootForwardMeters(takeoffNorm) - SampleDekuSmashRootForwardMeters(0f))
                : launchSpd * 0.25f * (takeoffNorm * dur);
            Vector3 pos = startPos + dir * groundFwd;

            const int steps = 28;
            float spanNorm = Mathf.Max(1e-4f, contactNorm - takeoffNorm);
            float dtStep = (spanNorm * dur) / steps;
            float baseFallG = cfg != null ? cfg.fallGravity : 28f;
            float termVel = cfg != null ? cfg.terminalVel : -18f;
            float hangStart = Mathf.Max(takeoffNorm + 0.12f, contactNorm - 0.24f);
            float landNorm = library != null && library.dekuSmashPunchLastFrame > 0
                ? Mathf.Clamp01(library.dekuSmashPunchLandFrame / (float)library.dekuSmashPunchLastFrame)
                : 74f / 83f;

            float vy = launchUpVy;
            for (int i = 0; i < steps; i++)
            {
                float norm = takeoffNorm + ((i + 0.5f) / steps) * spanNorm;
                float hSpd = EvaluateDekuHorizSpeed(norm, launchSpd, takeoffNorm, contactNorm, landNorm);
                float g = norm < hangStart ? baseFallG * 0.72f : baseFallG * 0.22f;
                if (norm >= hangStart)
                {
                    vy = Mathf.Lerp(vy, Mathf.Clamp(vy, -0.4f, 0.8f), 1f - Mathf.Exp(-11f * dtStep));
                }
                float dy = CharacterGravityPhysics.IntegrateVertical(vy, g, termVel, dtStep, out float nextVy);
                vy = nextVy;
                pos += dir * (hSpd * dtStep);
                pos.y += dy;
            }
            return pos;
        }

        private void GetActiveKickMetrics(out int lastF, out int takeoffF, out int contactF, out Vector3 contactLocalOffset)
        {
            if (IsSmashPunchClip(state.AttackClip))
            {
                lastF = Mathf.Max(1, library.dekuSmashPunchLastFrame);
                takeoffF = Mathf.Clamp(library.dekuSmashPunchTakeoffFrame, 1, lastF - 2);
                contactF = Mathf.Clamp(library.dekuSmashPunchContactFrame, takeoffF + 1, lastF - 1);
                contactLocalOffset = library.dekuSmashPunchContactLocalOffset;
            }
            else if (IsComboTornadoClip(state.AttackClip))
            {
                lastF = Mathf.Max(1, library.comboTornadoKickLastFrame);
                takeoffF = Mathf.Clamp(library.comboTornadoKickTakeoffFrame, 1, lastF - 2);
                contactF = Mathf.Clamp(library.comboTornadoKickContactFrame, takeoffF + 1, lastF - 1);
                contactLocalOffset = library.comboTornadoKickContactLocalOffset;
            }
            else if (IsGroundedAttackClip(state.AttackClip))
            {
                lastF = Mathf.Max(1, library.groundedTornadoKickLastFrame);
                takeoffF = Mathf.Clamp(library.groundedTornadoKickTakeoffFrame, 1, lastF - 2);
                contactF = Mathf.Clamp(library.groundedTornadoKickContactFrame, takeoffF + 1, lastF - 1);
                contactLocalOffset = state.AttackClip == CharacterClipId.GroundedTornadoKickAlt
                    ? library.groundedTornadoKickAltContactLocalOffset
                    : library.groundedTornadoKickContactLocalOffset;
            }
            else
            {
                lastF = Mathf.Max(1, library.runningFlipKickLastFrame);
                takeoffF = Mathf.Clamp(library.runningFlipKickTakeoffFrame, 1, lastF - 2);
                contactF = Mathf.Clamp(library.runningFlipKickContactFrame, 1, lastF - 1);
                contactLocalOffset = state.AttackClip == CharacterClipId.RunningFlipKickAlt
                    ? library.runningFlipKickAltContactLocalOffset
                    : library.runningFlipKickContactLocalOffset;
            }
        }

        private float SampleGroundedKickRootForwardMeters(float norm)
        {
            Vector2[] rootPts = library == null
                ? null
                : (state.AttackClip == CharacterClipId.GroundedTornadoKickAlt && library.groundedTornadoKickAltRoot != null && library.groundedTornadoKickAltRoot.Length >= 2
                    ? library.groundedTornadoKickAltRoot
                    : library.groundedTornadoKickRoot);
            if (rootPts == null || rootPts.Length == 0) return 0f;
            Vector2 r = CharacterAnimationLibrary.SampleRoot2D(rootPts, norm);
            float scale = library.modelToWorldScale > 0.1f ? library.modelToWorldScale : 2.15501f;
            return r.x * scale;
        }

        private bool HasActiveGroundedKickRoot()
        {
            if (library == null) return false;
            if (state.AttackClip == CharacterClipId.GroundedTornadoKickAlt &&
                library.groundedTornadoKickAltRoot != null &&
                library.groundedTornadoKickAltRoot.Length >= 2)
            {
                return true;
            }
            return library.groundedTornadoKickRoot != null && library.groundedTornadoKickRoot.Length >= 2;
        }

        private Vector3 SimulateGroundedToAirTrajectory(Vector3 startPos, Vector3 dir, float launchSpd, float dur, float takeoffNorm, float contactNorm)
        {
            float groundFwd;
            if (HasActiveGroundedKickRoot())
            {
                groundFwd = Mathf.Max(0f, SampleGroundedKickRootForwardMeters(takeoffNorm) - SampleGroundedKickRootForwardMeters(0f));
            }
            else
            {
                groundFwd = launchSpd * 0.78f * (takeoffNorm * dur);
            }
            Vector3 takeoffPos = startPos + dir * groundFwd;
            return SimulateAirTrajectoryToNorm(takeoffPos, dir, GroundedLaunchUpVy, launchSpd, dur, takeoffNorm, contactNorm, contactNorm);
        }

        private Vector3 SimulateAirTrajectoryToNorm(
            Vector3 startPos,
            Vector3 dir,
            float startVy,
            float launchSpd,
            float dur,
            float startNorm,
            float targetNorm,
            float contactNorm)
        {
            const int steps = 28;
            float spanNorm = Mathf.Max(1e-4f, targetNorm - startNorm);
            float dtStep = (spanNorm * dur) / steps;
            float baseFallG = cfg != null ? cfg.fallGravity : 28f;
            float termVel = cfg != null ? cfg.terminalVel : -18f;
            float hangStart = Mathf.Max(0.15f, contactNorm - 0.08f);

            Vector3 pos = startPos;
            float vy = startVy;
            for (int i = 0; i < steps; i++)
            {
                float norm = startNorm + ((i + 0.5f) / steps) * spanNorm;
                float hSpd = EvaluateHorizSpeed(norm, launchSpd, contactNorm);
                float g = norm < hangStart ? baseFallG * 0.88f : baseFallG * 0.24f;
                if (norm >= hangStart)
                {
                    vy = Mathf.Lerp(vy, Mathf.Clamp(vy, -0.8f, 1.0f), 1f - Mathf.Exp(-12f * dtStep));
                }
                float dy = CharacterGravityPhysics.IntegrateVertical(vy, g, termVel, dtStep, out float nextVy);
                vy = nextVy;
                pos += dir * (hSpd * dtStep);
                pos.y += dy;
            }
            return pos;
        }

        private void FinishAttackToGround(
            CharacterRigController rig,
            Transform root,
            CameraImpulseFeedback cameraImpulse,
            FootDustVfx dustVfx,
            Vector3 liveInput,
            float floorY,
            bool alreadyLandedVfx)
        {
            float impactVy = Mathf.Abs(state.VelY);
            state.Attacking = false;
            state.AttackInRecovery = false;
            state.AttackTimer = state.AttackDur;
            state.AttackWeight = 0f;
            state.AttackHitstopT = 0f;
            state.AttackAirUsed = false;
            state.AttackConfirmedHit = false;
            punchLockTarget = null;
            punchContactBraked = false;
            punchLaunchUpVy = DekuLaunchUpVy;
            ResetPunchPostImpactState();
            state.Airborne = false;
            state.Falling = false;
            state.VelY = 0f;
            state.AirVel = Vector3.zero;
            state.JumpLift = 0f;
            state.LandingTier = LandingTier.Normal;

            if (!alreadyLandedVfx)
            {
                float cushionAmp = Mathf.Clamp(impactVy / 12.0f, 0.65f, 1.25f);
                state.LandCushionVel = Mathf.Min(state.LandCushionVel, -0.88f * cushionAmp);
                cameraImpulse?.AddVerticalImpact(0.055f * cushionAmp);
                rig?.CloakPhysics?.AddCloakGust(0.42f * cushionAmp);
                if (dustVfx != null && root != null)
                {
                    Vector3 landPos = new(root.position.x, floorY, root.position.z);
                    dustVfx.SpawnBurst(landPos, DustBurstKind.Land, state.AttackDir, Mathf.Clamp(0.95f * cushionAmp, 0.8f, 1.4f));
                }
            }

            bool hasMove = liveInput.sqrMagnitude > 0.04f;
            if (hasMove && state.SprintIntentActive && !state.LockTargetActive)
            {
                state.GaitEvolved = true;
                state.EvolvedGraceT = 0.28f;
                state.JumpLandGraceT = 0.28f;
                state.GaitLevel = 2f;
                state.GaitTier = LocomotionGaitTier.Sprint;
                state.GaitSprint = true;
                state.GaitMix = 1f;
                state.RunEvolveT = cfg != null ? cfg.sprintEvolveTime : 0.65f;
                state.SpeedMeter = cfg != null ? Mathf.Max(state.SpeedMeter, cfg.sprintSpeed * 0.94f) : state.SpeedMeter;
                state.WasSprinting = true;
            }
            else if (hasMove && state.ShiftHeld && state.LockTargetActive)
            {
                state.DodgeDriveSprintActive = false;
                state.GaitEvolved = false;
                state.EvolvedGraceT = 0f;
                state.JumpLandGraceT = 0.22f;
                state.GaitLevel = 1f;
                state.GaitTier = LocomotionGaitTier.Run;
                state.GaitSprint = false;
                state.GaitMix = 0.5f;
                state.RunEvolveT = 0f;
                state.SpeedMeter = cfg != null ? Mathf.Min(Mathf.Max(state.SpeedMeter, cfg.lockRunSpeed * 0.90f), cfg.lockRunSpeed) : state.SpeedMeter;
                state.WasSprinting = false;
            }
            else if (hasMove)
            {
                state.DodgeDriveSprintActive = false;
                state.GaitEvolved = false;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
                float exitJog = cfg != null ? (state.LockTargetActive ? cfg.lockJogSpeed : cfg.jogSpeed) * 0.85f : 3.4f;
                state.SpeedMeter = exitJog;
                state.WasSprinting = false;
            }
            else
            {
                state.DodgeDriveSprintActive = false;
                state.GaitEvolved = false;
                state.GaitLevel = 0f;
                state.GaitTier = LocomotionGaitTier.Jog;
                state.GaitSprint = false;
                state.GaitMix = 0f;
                state.RunEvolveT = 0f;
                state.SpeedMeter = 0f;
                state.Walk = 0f;
                state.Pace = 0f;
                state.WasSprinting = false;
            }

            if (poseInertia != null && rig != null)
            {
                poseInertia.CaptureLive(rig);
                if (hasMove)
                {
                    CharacterClipId targetClip = state.GaitEvolved ? CharacterClipId.Sprint : CharacterClipId.Jog;
                    LocomotionGaitTier targetTier = state.GaitEvolved ? LocomotionGaitTier.Sprint : LocomotionGaitTier.Jog;
                    poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                    float phase = poseInertia.MatchClipPhase(library, targetClip, tempMatchQuats);
                    strideClock?.SyncStridesFrom(targetTier, phase);
                }
                poseInertia.Play("jump-out", ExitBlendSec);
            }

            DevLog.Action("Attack", "Land", $"clip={state.AttackClip} evolvedKeep={state.GaitEvolved}");
        }

        private void FinishAttackToAirborne(CharacterRigController rig, Vector3 rootPos)
        {
            state.Attacking = false;
            state.AttackInRecovery = false;
            state.AttackTimer = state.AttackDur;
            state.AttackWeight = 0f;
            state.AttackHitstopT = 0f;
            state.AttackConfirmedHit = false;
            punchLockTarget = null;
            punchContactBraked = false;
            punchLaunchUpVy = DekuLaunchUpVy;
            ResetPunchPostImpactState();

            // Seamless airborne handoff into FallRun (AttackAirUsed stays true until touching ground!)
            state.Falling = true;
            state.Airborne = true;
            state.FallTimer = 0f;
            state.FallWeight = 1f;
            state.FallFastMix = 1f;
            state.FallFromGait = 2;
            state.FallStartY = Mathf.Max(state.FallStartY, rootPos.y);
            state.FallPeakY = Mathf.Max(state.FallPeakY, rootPos.y);
            state.FallEntrySpeed = Mathf.Max(state.SpeedMeter, cfg != null ? cfg.runSpeed : 7.6f);

            if (poseInertia != null && rig != null)
            {
                poseInertia.CaptureLive(rig);
                CharacterClipId fallId = state.FallMirror && library.GetClip(CharacterClipId.FallRunMirror) != null
                    ? CharacterClipId.FallRunMirror
                    : CharacterClipId.FallRun;
                poseInertia.ReadLiveMatchQuats(rig, tempMatchQuats);
                float phase = poseInertia.MatchClipPhase(library, fallId, tempMatchQuats);
                state.FallTime = phase * library.GetDuration(fallId, 0.8f);
                poseInertia.Play("jump-out", ExitBlendSec);
            }

            DevLog.Action("Attack", "ExitAirborne", $"clip={state.AttackClip} vy={state.VelY:F2}");
        }

        private static void ResetAnimeBoneScales(CharacterRigController rig)
        {
            if (rig == null) return;
            for (int i = 0; i < DrivenScaleBones.Length; i++)
            {
                if (rig.TryGetBone(DrivenScaleBones[i], out Transform bone) && bone != null)
                {
                    bone.localScale = Vector3.one;
                }
            }
        }

        private static float Smooth01(float t)
        {
            float c = Mathf.Clamp01(t);
            return c * c * (3f - 2f * c);
        }
    }
}
