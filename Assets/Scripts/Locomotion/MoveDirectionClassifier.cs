using UnityEngine;

namespace EtherealStar.Locomotion
{
    public struct DirectionEvalResult
    {
        public MoveDirectionKind Kind;
        public bool HasInput;
        public Vector3 InputDir;
        public float TravelDot;
        public float StepDot;
        public bool ArcActive;
        public float ArcSign;
        public Vector3 RefDir;
        public float RefSpeed;
        public bool CommitLive;
        public bool CommitWasFast;
        public bool CommitFromEvolved;
        public float GapSec;
    }

    /// <summary>
    /// Classifies direct 180-degree opposite-key reversals vs gradual curved arcs (A -> W -> D),
    /// manages same-finger W<->S release-gap commit snapshots, and drives curvature-limited
    /// free-roam steering (ported 1:1 from RigelFrix.github.io loco/move-direction.js).
    /// </summary>
    public sealed class MoveDirectionClassifier
    {
        private readonly CharacterLocomotionState state;
        private readonly CharacterLocomotionConfig cfg;
        private readonly PoseInertiaBridge poseInertia;

        private Vector3 lastActiveDir;
        private Vector3 prevAnchorDir;
        private Vector3 commitDir = Vector3.forward;

        private bool hasLastActive;
        private bool hasPrevAnchor;
        private float currentDirHoldT;
        private float neutralGapT;

        private bool directPending;
        private float directTimer;
        private float lastStepDot = 1f;

        private bool arcActive;
        private float arcSign;
        private float arcExpiresT;

        private float commitTimer;
        private float commitSpeed;
        private bool commitWasFast;
        private bool commitFromEvolved;

        public float CommitTimer => commitTimer;
        public float CommitSpeed => commitSpeed;
        public bool CommitWasFast => commitWasFast;
        public bool CommitFromEvolved => commitFromEvolved;
        public bool ArcActive => arcActive;

        /// <summary>
        /// Arc turns and curvature-limited steering only apply at free-roam run/sprint speeds (never in lock-on mode).
        /// </summary>
        public bool IsArcTurnEligible()
        {
            if (state.LockTargetActive) return false;
            return state.SpeedMeter > cfg.jogSpeed + cfg.runGaitEnterOffset || state.Sprint > 0.08f;
        }

        public MoveDirectionClassifier(CharacterLocomotionState locoState, CharacterLocomotionConfig config, PoseInertiaBridge inertia)
        {
            state = locoState;
            cfg = config;
            poseInertia = inertia;
        }

        public void SyncTravel(Vector3 dir)
        {
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            if (flat.sqrMagnitude > 1e-6f)
            {
                lastActiveDir = flat.normalized;
                hasLastActive = true;
            }
            else
            {
                hasLastActive = false;
            }

            hasPrevAnchor = false;
            currentDirHoldT = 0f;
            neutralGapT = 0f;
            directPending = false;
            directTimer = 0f;
            arcActive = false;
            arcSign = 0f;
            arcExpiresT = 0f;
            state.ArcSteering = false;
        }

        public void ArmCommit(Vector3 dir, float speed, bool wasFast, bool fromEvolved)
        {
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            if (flat.sqrMagnitude < 1e-6f) return;
            commitDir = flat.normalized;
            commitTimer = cfg.turn180ReverseGrace;
            commitSpeed = speed;
            commitWasFast = wasFast;
            commitFromEvolved = fromEvolved;
        }

        public void TickCommit(float dt)
        {
            if (commitTimer <= 0f) return;
            commitTimer = Mathf.Max(0f, commitTimer - dt);
            if (commitTimer <= 0f)
            {
                commitSpeed = 0f;
                commitWasFast = false;
                commitFromEvolved = false;
            }
        }

        public void ClearCommit()
        {
            commitTimer = 0f;
            commitSpeed = 0f;
            commitWasFast = false;
            commitFromEvolved = false;
        }

        public void ConsumeDirectReversal()
        {
            directPending = false;
            directTimer = 0f;
        }

        public Vector3 GetReferenceDir()
        {
            if (commitTimer > 0f && (state.Stopping || !state.WasMoving))
            {
                return commitDir;
            }

            Vector3 flat = new Vector3(state.MoveDir.x, 0f, state.MoveDir.z);
            if (flat.sqrMagnitude > 1e-6f)
            {
                return flat.normalized;
            }

            return new Vector3(Mathf.Sin(state.YawRad), 0f, Mathf.Cos(state.YawRad));
        }

        public DirectionEvalResult Evaluate(Vector3 rawInput, float dt)
        {
            Vector3 flatInput = new Vector3(rawInput.x, 0f, rawInput.z);
            bool hasInput = flatInput.sqrMagnitude > 1e-4f;

            if (!hasInput)
            {
                neutralGapT += dt;
                if (neutralGapT > cfg.turn180ReverseGrace)
                {
                    directPending = false;
                    directTimer = 0f;
                    arcActive = false;
                    arcSign = 0f;
                    arcExpiresT = 0f;
                    hasPrevAnchor = false;
                }

                state.DirIntent = MoveDirectionKind.None;
                state.ArcSteering = false;
                return new DirectionEvalResult
                {
                    Kind = MoveDirectionKind.None,
                    HasInput = false,
                    InputDir = Vector3.zero,
                    TravelDot = 0f,
                    StepDot = 1f,
                    ArcActive = false,
                    ArcSign = 0f,
                    RefDir = GetReferenceDir(),
                    RefSpeed = commitTimer > 0f ? Mathf.Max(state.SpeedMeter, commitSpeed) : state.SpeedMeter,
                    CommitLive = commitTimer > 0f,
                    CommitWasFast = commitWasFast,
                    CommitFromEvolved = commitFromEvolved,
                    GapSec = neutralGapT,
                };
            }

            float gapSec = neutralGapT;
            neutralGapT = 0f;
            Vector3 inDir = flatInput.normalized;
            bool allowArc = IsArcTurnEligible();

            if (!hasLastActive)
            {
                lastActiveDir = inDir;
                hasLastActive = true;
                hasPrevAnchor = false;
                currentDirHoldT = 0f;
                lastStepDot = 1f;
            }
            else if (gapSec > cfg.turn180ReverseGrace && !state.WasMoving)
            {
                lastActiveDir = inDir;
                hasPrevAnchor = false;
                currentDirHoldT = 0f;
                directPending = false;
                directTimer = 0f;
                arcActive = false;
                arcSign = 0f;
                arcExpiresT = 0f;
                lastStepDot = 1f;
            }
            else
            {
                float rawStepDot = lastActiveDir.x * inDir.x + lastActiveDir.z * inDir.z;
                if (rawStepDot < cfg.dirChangeDot)
                {
                    float effectiveStepDot = rawStepDot;
                    if (hasPrevAnchor && currentDirHoldT < cfg.dirChordSkewSec)
                    {
                        float prevToLast = prevAnchorDir.x * lastActiveDir.x + prevAnchorDir.z * lastActiveDir.z;
                        float prevToNew = prevAnchorDir.x * inDir.x + prevAnchorDir.z * inDir.z;
                        if (prevToLast > 0.6f && prevToNew <= -0.65f)
                        {
                            effectiveStepDot = prevToNew;
                        }
                    }

                    lastStepDot = effectiveStepDot;
                    if (effectiveStepDot <= cfg.dirDirectReverseDot)
                    {
                        directPending = true;
                        directTimer = cfg.dirDirectWindowSec;
                        arcActive = false;
                        arcSign = 0f;
                        arcExpiresT = 0f;
                    }
                    else if (allowArc)
                    {
                        float crossYaw = inDir.x * lastActiveDir.z - inDir.z * lastActiveDir.x;
                        float stepSign = Mathf.Abs(crossYaw) > 1e-4f ? Mathf.Sign(crossYaw) : 0f;
                        arcActive = true;
                        arcExpiresT = cfg.dirArcHoldSec;
                        if (stepSign != 0f) arcSign = stepSign;
                        directPending = false;
                        directTimer = 0f;
                    }
                    else
                    {
                        arcActive = false;
                        arcSign = 0f;
                        arcExpiresT = 0f;
                        directPending = false;
                        directTimer = 0f;
                    }

                    prevAnchorDir = lastActiveDir;
                    hasPrevAnchor = true;
                    lastActiveDir = inDir;
                    currentDirHoldT = 0f;
                }
                else
                {
                    currentDirHoldT += dt;
                    if (directPending)
                    {
                        directTimer = Mathf.Max(0f, directTimer - dt);
                        if (directTimer <= 0f) directPending = false;
                    }
                }
            }

            if (!allowArc && arcActive)
            {
                arcActive = false;
                arcSign = 0f;
                arcExpiresT = 0f;
            }

            bool useCommitRef = commitTimer > 0f && (state.Stopping || !state.WasMoving || gapSec > 0f);
            Vector3 refDir;
            if (useCommitRef)
            {
                refDir = commitDir;
            }
            else if (state.MoveDir.sqrMagnitude > 1e-6f)
            {
                refDir = new Vector3(state.MoveDir.x, 0f, state.MoveDir.z).normalized;
            }
            else
            {
                refDir = inDir;
            }

            float travelDot = refDir.x * inDir.x + refDir.z * inDir.z;
            float refSpeed = useCommitRef ? Mathf.Max(state.SpeedMeter, commitSpeed) : state.SpeedMeter;

            if (arcActive)
            {
                arcExpiresT = Mathf.Max(0f, arcExpiresT - dt);
                if (travelDot > 0.95f || arcExpiresT <= 0f)
                {
                    arcActive = false;
                    arcSign = 0f;
                    arcExpiresT = 0f;
                }
            }

            MoveDirectionKind kind = MoveDirectionKind.Straight;
            if (directPending && travelDot <= cfg.turn180ReverseDot)
            {
                kind = MoveDirectionKind.Direct180;
            }
            else if (allowArc && (arcActive || travelDot < 0.98f))
            {
                kind = MoveDirectionKind.Arc;
            }

            state.DirIntent = kind;
            state.ArcSteering = arcActive;

            return new DirectionEvalResult
            {
                Kind = kind,
                HasInput = true,
                InputDir = inDir,
                TravelDot = travelDot,
                StepDot = lastStepDot,
                ArcActive = arcActive,
                ArcSign = arcSign,
                RefDir = refDir,
                RefSpeed = refSpeed,
                CommitLive = commitTimer > 0f,
                CommitWasFast = commitWasFast,
                CommitFromEvolved = commitFromEvolved,
                GapSec = gapSec,
            };
        }

        public float StepSteering(Vector3 inputDir, float dt, bool recentMoveGap, in DirectionEvalResult intent, float currentFaceYawRad)
        {
            float desiredYaw = Mathf.Atan2(inputDir.x, inputDir.z);
            float travelYaw = Mathf.Atan2(state.MoveDir.x, state.MoveDir.z);

            if (state.Turning180 || state.Turn180Weight > 0.22f || (poseInertia != null && poseInertia.Active && poseInertia.Kind == "out"))
            {
                state.PathOmega = 0f;
                return travelYaw;
            }

            if ((!state.WasMoving && !recentMoveGap) || state.MoveDir.sqrMagnitude < 0.001f || !IsArcTurnEligible())
            {
                // Walking/jogging steers directly onto input without wide arc U-turns;
                // visual facing rotates smoothly in StepFacingAndLean.
                state.MoveDir = inputDir;
                state.PathOmega = 0f;
                return desiredYaw;
            }

            float yawErr = CharacterLocomotionState.WrapYawRad(desiredYaw - travelYaw);
            if (Mathf.Abs(yawErr) < 0.07f)
            {
                state.MoveDir = new Vector3(Mathf.Sin(desiredYaw), 0f, Mathf.Cos(desiredYaw));
                state.PathOmega = 0f;
                return desiredYaw;
            }

            if (Mathf.Abs(yawErr) > 2.35f)
            {
                float preferredSign = (intent.ArcActive && intent.ArcSign != 0f)
                    ? intent.ArcSign
                    : (Mathf.Abs(state.PathOmega) > 0.4f ? Mathf.Sign(state.PathOmega) : 0f);
                if (preferredSign != 0f)
                {
                    yawErr = preferredSign * Mathf.Abs(yawErr);
                }
                else if (Mathf.Abs(yawErr) > 2.85f)
                {
                    float faceBias = CharacterLocomotionState.WrapYawRad(currentFaceYawRad - travelYaw);
                    if (Mathf.Abs(faceBias) > 0.01f) yawErr = Mathf.Sign(faceBias) * Mathf.Abs(yawErr);
                }
            }

            float turnRadius = Mathf.Lerp(0.42f, 1.30f, state.Sprint);
            float maxOmega = Mathf.Max(6.8f, state.SpeedMeter / Mathf.Max(0.30f, turnRadius));
            float t = Mathf.Clamp01(((1f - state.Turn180Weight) - 0.22f) / (0.55f - 0.22f));
            float steerMul = t * t * (3f - 2f * t);
            float step = Mathf.Clamp(yawErr, -maxOmega * dt, maxOmega * dt) * steerMul;

            travelYaw = CharacterLocomotionState.WrapYawRad(travelYaw + step);
            state.MoveDir = new Vector3(Mathf.Sin(travelYaw), 0f, Mathf.Cos(travelYaw));
            state.PathOmega = dt > 1e-4f ? step / dt : 0f;
            return travelYaw;
        }
    }
}
