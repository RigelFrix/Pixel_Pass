using System;
using EtherealStar.Character;
using UnityEngine;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Grounded two-bone leg + ankle grounding &amp; contact foot-plant IK (anti-float / anti-skate solver)
    /// ported 1:1 from RigelFrix.github.io (loco/foot-ik.js).
    /// Runs ONLY during grounded locomotion / stops / 180-turns and yields completely during jumps,
    /// falls, climbing, rolls, impact landings, and lock-on strafing.
    /// </summary>
    public sealed class CharacterFootIK
    {
        private sealed class LegState
        {
            public bool Locked;
            public float LockX;
            public float LockZ;
            public float OffX;
            public float OffZ;
            public float AnkleRestH = 0.19f;
            public float ToeRestH = 0.045f;
            public float YOffset;
        }

        private readonly LegState leftLeg = new();
        private readonly LegState rightLeg = new();

        private bool calibrated;
        private Transform calibratedRig;
        private float pelvisDrop;
        private float activity;
        private Vector3 lastRootPos;
        private bool hasRootPos;

        public float Activity => activity;

        public void ResetLocks()
        {
            ResetLeg(leftLeg);
            ResetLeg(rightLeg);
            pelvisDrop = 0f;
        }

        private static void ResetLeg(LegState leg)
        {
            leg.Locked = false;
            leg.OffX = 0f;
            leg.OffZ = 0f;
            leg.YOffset = 0f;
        }

        private bool EnsureCalibrated(CharacterRigController rig, float floor, bool moving, CharacterLocomotionState state, float idleWeight)
        {
            if (calibrated && calibratedRig == rig.ArmatureRoot) return true;
            if (!rig.TryGetBone("LeftFoot", out Transform leftFoot) || leftFoot == null) return false;
            if (!rig.TryGetBone("RightFoot", out Transform rightFoot) || rightFoot == null) return false;

            if (!moving && state.Walk < 0.03f && !state.Jumping && !state.Rolling && !state.IsInTraversal && idleWeight > 0.94f)
            {
                float hL = leftFoot.position.y - floor;
                float hR = rightFoot.position.y - floor;
                if (hL > 0.05f && hL < 0.35f) leftLeg.AnkleRestH = hL;
                if (hR > 0.05f && hR < 0.35f) rightLeg.AnkleRestH = hR;

                if (rig.TryGetBone("LeftToeBase", out Transform lt) && lt != null &&
                    rig.TryGetBone("RightToeBase", out Transform rt) && rt != null)
                {
                    float tL = lt.position.y - floor;
                    float tR = rt.position.y - floor;
                    if (tL >= 0.004f && tL < 0.25f) leftLeg.ToeRestH = tL;
                    if (tR >= 0.004f && tR < 0.25f) rightLeg.ToeRestH = tR;
                }

                calibrated = true;
                calibratedRig = rig.ArmatureRoot;
            }

            return calibrated && calibratedRig == rig.ArmatureRoot;
        }

        /// <summary>
        /// Analytical two-bone hip/knee IK preserving original world ankle orientation and enforcing
        /// forward anatomical knee-bend plane (prevents backward hyperextension on straight legs).
        /// </summary>
        public static bool SolveTwoBoneLeg(
            Transform hipBone,
            Transform kneeBone,
            Transform ankleBone,
            Vector3 targetWorld,
            Vector3 forwardDir,
            float weight)
        {
            if (hipBone == null || kneeBone == null || ankleBone == null || weight <= 0.001f)
            {
                return false;
            }

            Vector3 H = hipBone.position;
            Vector3 K = kneeBone.position;
            Vector3 A = ankleBone.position;
            Quaternion origAnkleRot = ankleBone.rotation;

            Vector3 T = Vector3.Lerp(A, targetWorld, Mathf.Clamp01(weight));
            if ((T - A).sqrMagnitude < 1e-8f) return false;

            float len1 = Vector3.Distance(H, K);
            float len2 = Vector3.Distance(K, A);
            if (len1 < 1e-4f || len2 < 1e-4f) return false;

            Vector3 vHA = A - H;
            Vector3 vHT = T - H;
            float dCur = vHA.magnitude;
            float dRaw = vHT.magnitude;
            if (dCur < 1e-4f || dRaw < 1e-4f) return false;

            float dMin = Mathf.Abs(len1 - len2) + 0.003f;
            float dMax = Mathf.Max(dCur, (len1 + len2) * 0.9992f);
            float dTgt = Mathf.Clamp(dRaw, dMin, dMax);

            Vector3 dirHA = vHA / dCur;
            Vector3 dirHT = vHT / dRaw;

            // Anatomical forward knee-hinge axis (+X right when facing +Z and dirHA = -Y in Unity LH)
            Vector3 anatN = Vector3.Cross(forwardDir, dirHA);
            if (anatN.sqrMagnitude < 1e-7f) anatN = Vector3.right;
            else anatN.Normalize();

            Vector3 u1 = K - H;
            Vector3 bendN = Vector3.Cross(u1, vHA);
            float sinBend = bendN.magnitude / Mathf.Max(1e-5f, len1 * dCur);
            if (bendN.sqrMagnitude < 1e-8f)
            {
                bendN = anatN;
            }
            else
            {
                if (Vector3.Dot(bendN, anatN) < 0f) bendN = -bendN;
                float poleW = Mathf.Clamp01((sinBend - 0.05f) / 0.2f);
                bendN = Vector3.Lerp(anatN, bendN.normalized, poleW);
                if (bendN.sqrMagnitude < 1e-7f) bendN = anatN;
                else bendN.Normalize();
            }

            float cosCur = Mathf.Clamp((len1 * len1 + dCur * dCur - len2 * len2) / (2f * len1 * dCur), -1f, 1f);
            float cosTgt = Mathf.Clamp((len1 * len1 + dTgt * dTgt - len2 * len2) / (2f * len1 * dTgt), -1f, 1f);
            float dAlpha = Mathf.Clamp(Mathf.Acos(cosTgt) - Mathf.Acos(cosCur), -0.85f, 0.85f);

            // Negative angle around anatN bends thigh forward toward +Z in Unity LH
            Quaternion qBend = Quaternion.AngleAxis(-dAlpha * Mathf.Rad2Deg, bendN);
            Quaternion qSwing = Quaternion.FromToRotation(dirHA, dirHT);
            Quaternion qHipDelta = qSwing * qBend;
            hipBone.rotation = qHipDelta * hipBone.rotation;

            Vector3 K2 = kneeBone.position;
            Vector3 A2 = ankleBone.position;
            Vector3 dirAK1 = A2 - K2;
            Vector3 Tc = H + dirHT * dTgt;
            Vector3 dirAK2 = Tc - K2;
            if (dirAK1.sqrMagnitude > 1e-7f && dirAK2.sqrMagnitude > 1e-7f)
            {
                Quaternion qKneeDelta = Quaternion.FromToRotation(dirAK1.normalized, dirAK2.normalized);
                kneeBone.rotation = qKneeDelta * kneeBone.rotation;
            }

            ankleBone.rotation = origAnkleRot;
            return true;
        }

        public void Apply(
            CharacterRigController rig,
            Transform rootTransform,
            CharacterLocomotionState state,
            CharacterLocomotionConfig cfg,
            PoseInertiaBridge poseInertia,
            float dt,
            bool moving,
            bool hasLockTarget,
            float floor,
            bool gaitBlending,
            float idleWeight,
            Func<float, float, float, float> sampleGroundAt)
        {
            if (rig == null || rootTransform == null || state == null || cfg == null || sampleGroundAt == null)
            {
                activity = 0f;
                ResetLocks();
                return;
            }

            if (state.Jumping || state.Airborne || state.Falling || state.IsInTraversal ||
                state.HardLanding || state.MediumLanding || state.Rolling || state.Attacking || hasLockTarget)
            {
                activity = 0f;
                ResetLocks();
                return;
            }

            if (!rig.TryGetBone("LeftUpLeg", out Transform lHip) || lHip == null ||
                !rig.TryGetBone("RightUpLeg", out Transform rHip) || rHip == null ||
                !rig.TryGetBone("LeftLeg", out Transform lKnee) || lKnee == null ||
                !rig.TryGetBone("RightLeg", out Transform rKnee) || rKnee == null ||
                !rig.TryGetBone("LeftFoot", out Transform lAnkle) || lAnkle == null ||
                !rig.TryGetBone("RightFoot", out Transform rAnkle) || rAnkle == null)
            {
                activity = 0f;
                ResetLocks();
                return;
            }

            rig.TryGetBone("LeftToeBase", out Transform lToe);
            rig.TryGetBone("RightToeBase", out Transform rToe);

            EnsureCalibrated(rig, floor, moving, state, idleWeight);

            float rawEnv = (moving || state.Stopping || state.Turning180)
                ? 1f
                : Mathf.Clamp01(Mathf.Max((state.Walk - 0.004f) / 0.06f, (state.SpeedMeter - 0.02f) / 0.25f));
            if (poseInertia != null && poseInertia.Active && poseInertia.Kind == "jump-out")
            {
                rawEnv *= Mathf.Clamp01(poseInertia.Elapsed / Mathf.Max(0.01f, poseInertia.Duration));
            }

            float smoothEnv = rawEnv * rawEnv * (3f - 2f * rawEnv);
            activity = CharacterLocomotionState.Damp(activity, smoothEnv, moving ? 22f : 12f, dt);
            if (activity < 0.003f)
            {
                activity = 0f;
                ResetLocks();
                return;
            }

            Vector3 rootPos = rootTransform.position;
            if (!hasRootPos)
            {
                lastRootPos = rootPos;
                hasRootPos = true;
            }
            else if ((lastRootPos - rootPos).sqrMagnitude > 0.64f)
            {
                ResetLocks();
            }
            lastRootPos = rootPos;

            bool inDecel = !moving && !state.Stopping && state.Walk > 0.01f;
            bool walkTrans = state.Walk > 0.01f && state.Walk < 0.98f;
            bool pullActive = inDecel || gaitBlending || walkTrans;
            float transitionUrgency = inDecel ? (0.75f * smoothEnv) : ((gaitBlending || walkTrans) ? 0.68f : 0f);
            float maxPullY = inDecel ? 0.085f : ((gaitBlending || walkTrans) ? 0.075f : 0f);
            bool allowLock = !state.Turning180 && (state.SpeedMeter > 0.15f || inDecel) && activity > 0.1f;

            Vector3 fwd = rootTransform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-5f) fwd = Vector3.forward;
            else fwd.Normalize();

            float needPelvisDrop = 0f;
            Vector3 lTarget = ComputeLegTarget(
                leftLeg, lHip, lKnee, lAnkle, lToe, floor, dt,
                pullActive, maxPullY, transitionUrgency, allowLock, inDecel, smoothEnv,
                state, cfg, sampleGroundAt, ref needPelvisDrop);
            Vector3 rTarget = ComputeLegTarget(
                rightLeg, rHip, rKnee, rAnkle, rToe, floor, dt,
                pullActive, maxPullY, transitionUrgency, allowLock, inDecel, smoothEnv,
                state, cfg, sampleGroundAt, ref needPelvisDrop);

            pelvisDrop = CharacterLocomotionState.Damp(pelvisDrop, needPelvisDrop, 18f, dt);
            if (pelvisDrop > 0.0005f && rig.TryGetBone("Hips", out Transform hips) && hips != null)
            {
                Vector3 hp = hips.position;
                hp.y -= pelvisDrop;
                hips.position = hp;
            }

            float ikWeight = (state.Turning180 ? 0.55f : 0.9f) * activity;
            SolveLegAndToe(leftLeg, lHip, lKnee, lAnkle, lToe, lTarget, fwd, ikWeight, floor, sampleGroundAt);
            SolveLegAndToe(rightLeg, rHip, rKnee, rAnkle, rToe, rTarget, fwd, ikWeight, floor, sampleGroundAt);
        }

        private Vector3 ComputeLegTarget(
            LegState ls,
            Transform hipBone,
            Transform kneeBone,
            Transform ankleBone,
            Transform toeBone,
            float floor,
            float dt,
            bool pullActive,
            float maxPullY,
            float transitionUrgency,
            bool allowLock,
            bool inDecel,
            float smoothEnv,
            CharacterLocomotionState state,
            CharacterLocomotionConfig cfg,
            Func<float, float, float, float> sampleGroundAt,
            ref float needPelvisDrop)
        {
            Vector3 H = hipBone.position;
            Vector3 K = kneeBone.position;
            Vector3 A = ankleBone.position;

            float gY = SampleLocalGround(A.x, A.z, floor, sampleGroundAt);
            float ankleGroundY = gY + ls.AnkleRestH;
            float ankleLift = A.y - ankleGroundY;
            float effLift = ankleLift;

            if (toeBone != null)
            {
                Vector3 toe = toeBone.position;
                float toeGroundY = SampleLocalGround(toe.x, toe.z, floor, sampleGroundAt) + ls.ToeRestH;
                float toeLift = toe.y - toeGroundY;
                float pitchShare = Mathf.Min(0.022f, Mathf.Max(0f, ankleLift - toeLift));
                effLift = Mathf.Min(ankleLift, toeLift + pitchShare);
            }

            float downPull = (pullActive && effLift > 0f && effLift < maxPullY)
                ? -effLift * (1f - effLift / maxPullY) * transitionUrgency
                : 0f;
            ls.YOffset = Mathf.Max(CharacterLocomotionState.Damp(ls.YOffset, downPull, 22f, dt), -Mathf.Max(0f, effLift));
            float upPush = effLift < 0f ? -effLift : 0f;
            float tgtY = A.y + upPush + ls.YOffset;

            float contactW = Mathf.Clamp01(1f - Mathf.Max(0f, effLift) / 0.05f);
            if (!allowLock || contactW < 0.2f)
            {
                ls.Locked = false;
            }
            else if (contactW >= 0.55f && !ls.Locked)
            {
                ls.Locked = true;
                ls.LockX = A.x;
                ls.LockZ = A.z;
            }

            float wantOffX = 0f;
            float wantOffZ = 0f;
            if (ls.Locked)
            {
                float dx = ls.LockX - A.x;
                float dz = ls.LockZ - A.z;
                float dXZ = Mathf.Sqrt(dx * dx + dz * dz);
                if (dXZ > 0.18f)
                {
                    ls.Locked = false;
                }
                else if (dXZ > 1e-5f)
                {
                    float distFade = Mathf.Clamp01(1f - Mathf.Max(0f, dXZ - 0.08f) / 0.10f);
                    float decelLock = Mathf.Clamp01(state.SpeedMeter / 2.2f) * 0.55f * smoothEnv;
                    float lockStrength = (inDecel
                        ? decelLock
                        : Mathf.Clamp(1f - (state.SpeedMeter - cfg.jogSpeed) / 2.8f, 0f, 0.45f)) * contactW * distFade;
                    const float maxPin = 0.055f;
                    float clampScale = dXZ > maxPin ? maxPin / dXZ : 1f;
                    wantOffX = dx * clampScale * lockStrength;
                    wantOffZ = dz * clampScale * lockStrength;
                }
            }

            ls.OffX = CharacterLocomotionState.Damp(ls.OffX, wantOffX, 20f, dt);
            ls.OffZ = CharacterLocomotionState.Damp(ls.OffZ, wantOffZ, 20f, dt);

            Vector3 target = new Vector3(A.x + ls.OffX, tgtY, A.z + ls.OffZ);
            float reachLen = Vector3.Distance(H, K) + Vector3.Distance(K, A);
            float tgtDist = Vector3.Distance(H, target);
            if (tgtDist > reachLen * 0.985f && tgtY < A.y)
            {
                needPelvisDrop = Mathf.Max(needPelvisDrop, Mathf.Min(0.035f, tgtDist - reachLen * 0.985f));
            }

            return target;
        }

        private void SolveLegAndToe(
            LegState ls,
            Transform hipBone,
            Transform kneeBone,
            Transform ankleBone,
            Transform toeBone,
            Vector3 target,
            Vector3 fwd,
            float ikWeight,
            float floor,
            Func<float, float, float, float> sampleGroundAt)
        {
            SolveTwoBoneLeg(hipBone, kneeBone, ankleBone, target, fwd, ikWeight);
            if (toeBone == null) return;

            Vector3 A = ankleBone.position;
            Vector3 toe = toeBone.position;
            float tGY = SampleLocalGround(toe.x, toe.z, floor, sampleGroundAt) + ls.ToeRestH;
            if (toe.y < tGY)
            {
                float needLift = (tGY - toe.y) * Mathf.Min(1f, activity * 1.15f);
                float vx = toe.x - A.x;
                float vz = toe.z - A.z;
                float horizLen = Mathf.Sqrt(vx * vx + vz * vz);
                if (horizLen > 0.02f && needLift > 1e-4f)
                {
                    // Unity LH: positive angle around (-vz, 0, vx) lifts toes upward (+Y)
                    Vector3 axis = new Vector3(-vz / horizLen, 0f, vx / horizLen);
                    float pitchAngle = Mathf.Min(0.38f, Mathf.Asin(Mathf.Clamp(needLift / horizLen, 0f, 0.95f)));
                    ankleBone.rotation = Quaternion.AngleAxis(pitchAngle * Mathf.Rad2Deg, axis) * ankleBone.rotation;
                }
            }
        }

        private static float SampleLocalGround(float x, float z, float fallbackFloor, Func<float, float, float, float> sampleGroundAt)
        {
            float g = sampleGroundAt(x, z, fallbackFloor);
            return Mathf.Abs(g - fallbackFloor) < 0.8f ? g : fallbackFloor;
        }
    }
}
