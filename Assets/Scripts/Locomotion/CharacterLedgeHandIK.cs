using EtherealStar.Character;
using UnityEngine;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Coordinated two-bone arm &amp; wrist contact IK dedicated exclusively to ledge hanging and
    /// lateral shimmying (<see cref="LedgeHangStage.Hang"/>).
    ///
    /// Animation–IK coordination contract:
    /// - Authored clips in the single-clock PlayableGraph (<see cref="CharacterClipId.ClimbHang"/>,
    ///   <see cref="CharacterClipId.ClimbShimmyLeft"/>/<see cref="CharacterClipId.ClimbShimmyRight"/>, and
    ///   <see cref="CharacterClipId.ClimbHangOneHandL"/>/<see cref="CharacterClipId.ClimbHangOneHandR"/>)
    ///   own all hand release, reaching, shoulder drop, torso lean, and weight transfer motion.
    /// - This IK solver ONLY provides geometry-aware surface contact correction for hands that
    ///   are actively in contact with valid ledge geometry, strictly clamped inside physical
    ///   ledge boundaries:
    ///   * Planted hand on valid ledge -> IK weight blends cleanly to 1.0 to match uneven heights,
    ///     curved edges, corner faces, and physical ledge limits.
    ///   * Releasing hand (one-handed endpoint clip active) -> IK smoothly fades to 0.0 and clears
    ///     its cached offset so it never overrides the authored release pose or pulls toward stale
    ///     targets.
    ///   * Reaching hand (lifted during a shimmy stride) -> IK smoothly fades to 0.0 during the
    ///     lift arc and regains influence as the hand lands on the new ledge position.
    /// - Yields immediately (zero weight) during Grab, PullUp, PushOff, DropOff, Vault, Climbing,
    ///   and all grounded/airborne locomotion.
    /// </summary>
    public sealed class CharacterLedgeHandIK
    {
        private sealed class HandState
        {
            public bool HasTarget;
            public Vector3 SmoothedGripOffset;
            public Vector3 SmoothedWallIn = Vector3.forward;
            public float ContactBlend;
            public float EffectiveIKWeight;
            public float ReleaseWeight;
            public Vector3 LastSolvedTarget;
        }

        private struct HandProbeEval
        {
            public bool HasValidContact;
            public Vector3 AuthHandPos;
            public Vector3 GripOffset;
            public Vector3 WallIn;
            public float ReachContactWeight;
        }

        private readonly HandState leftHand = new();
        private readonly HandState rightHand = new();
        private float activity;

        public float Activity => activity;
        public float LeftIKWeight => leftHand.EffectiveIKWeight;
        public float RightIKWeight => rightHand.EffectiveIKWeight;
        public Vector3 LastLeftTarget => leftHand.LastSolvedTarget;
        public Vector3 LastRightTarget => rightHand.LastSolvedTarget;
        public bool LeftHasContact => leftHand.HasTarget && leftHand.EffectiveIKWeight > 0.05f;
        public bool RightHasContact => rightHand.HasTarget && rightHand.EffectiveIKWeight > 0.05f;
        public bool LeftReleased => leftHand.ReleaseWeight > 0.35f;
        public bool RightReleased => rightHand.ReleaseWeight > 0.35f;
        public float LeftReleaseBlend => leftHand.ReleaseWeight;
        public float RightReleaseBlend => rightHand.ReleaseWeight;

        public void Reset()
        {
            activity = 0f;
            ResetHand(leftHand);
            ResetHand(rightHand);
        }

        private static void ResetHand(HandState hs)
        {
            hs.HasTarget = false;
            hs.SmoothedGripOffset = Vector3.zero;
            hs.SmoothedWallIn = Vector3.forward;
            hs.ContactBlend = 0f;
            hs.EffectiveIKWeight = 0f;
            hs.ReleaseWeight = 0f;
            hs.LastSolvedTarget = Vector3.zero;
        }

        /// <summary>
        /// Analytical two-bone shoulder/elbow/hand IK preserving natural elbow pole orientation
        /// and bounded wrist alignment toward the local ledge surface normal.
        /// </summary>
        public static bool SolveTwoBoneArm(
            Transform upperArm,
            Transform forearm,
            Transform hand,
            Vector3 targetWorld,
            Vector3 poleWorld,
            float weight,
            Vector3 bodyWallIn,
            Vector3 handWallIn,
            float wristAlignWeight = 0.65f)
        {
            if (upperArm == null || forearm == null || hand == null || weight <= 0.001f)
            {
                return false;
            }

            Vector3 S = upperArm.position;
            Vector3 E = forearm.position;
            Vector3 H = hand.position;
            Quaternion origHandRot = hand.rotation;

            float w = Mathf.Clamp01(weight);
            Vector3 T = Vector3.Lerp(H, targetWorld, w);
            if ((T - H).sqrMagnitude < 1e-8f)
            {
                return false;
            }

            float len1 = Vector3.Distance(S, E);
            float len2 = Vector3.Distance(E, H);
            if (len1 < 1e-4f || len2 < 1e-4f)
            {
                return false;
            }

            Vector3 vST = T - S;
            float rawDist = vST.magnitude;
            if (rawDist < 1e-4f) return false;

            float dMin = Mathf.Abs(len1 - len2) + 0.015f;
            float dMax = (len1 + len2) * 0.985f;
            float dist = Mathf.Clamp(rawDist, dMin, dMax);
            Vector3 dirST = vST / rawDist;

            // Blend authored elbow plane with natural downward/outward pole so elbows stay believable
            Vector3 authPole = (E - S) - dirST * Vector3.Dot(E - S, dirST);
            Vector3 hintPole = (poleWorld - S) - dirST * Vector3.Dot(poleWorld - S, dirST);

            Vector3 poleDir;
            if (authPole.sqrMagnitude > 1e-6f && hintPole.sqrMagnitude > 1e-6f)
            {
                poleDir = Vector3.Lerp(hintPole.normalized, authPole.normalized, 0.55f);
                if (poleDir.sqrMagnitude < 1e-6f) poleDir = hintPole.normalized;
                else poleDir.Normalize();
            }
            else if (hintPole.sqrMagnitude > 1e-6f)
            {
                poleDir = hintPole.normalized;
            }
            else if (authPole.sqrMagnitude > 1e-6f)
            {
                poleDir = authPole.normalized;
            }
            else
            {
                return false;
            }

            float cosA = Mathf.Clamp((len1 * len1 + dist * dist - len2 * len2) / (2f * len1 * dist), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            Vector3 desE = S + dirST * (len1 * cosA) + poleDir * (len1 * sinA);
            Vector3 desH = S + dirST * dist;

            // 1. Rotate upper arm so elbow reaches desE
            Vector3 curUpperDir = E - S;
            Vector3 desUpperDir = desE - S;
            if (curUpperDir.sqrMagnitude > 1e-7f && desUpperDir.sqrMagnitude > 1e-7f)
            {
                Quaternion qUpper = Quaternion.FromToRotation(curUpperDir.normalized, desUpperDir.normalized);
                upperArm.rotation = qUpper * upperArm.rotation;
            }

            // 2. Rotate forearm so hand reaches desH
            Vector3 E2 = forearm.position;
            Vector3 H2 = hand.position;
            Vector3 curForeDir = H2 - E2;
            Vector3 desForeDir = desH - E2;
            if (curForeDir.sqrMagnitude > 1e-7f && desForeDir.sqrMagnitude > 1e-7f)
            {
                Quaternion qFore = Quaternion.FromToRotation(curForeDir.normalized, desForeDir.normalized);
                forearm.rotation = qFore * forearm.rotation;
            }

            // 3. Preserve authored wrist grip & apply bounded yaw alignment to local ledge surface normal
            Quaternion alignedHandRot = origHandRot;
            float gripAlign = Mathf.Clamp01(wristAlignWeight * w);
            Vector3 bIn = new Vector3(bodyWallIn.x, 0f, bodyWallIn.z);
            Vector3 hIn = new Vector3(handWallIn.x, 0f, handWallIn.z);
            if (gripAlign > 0.01f && bIn.sqrMagnitude > 1e-4f && hIn.sqrMagnitude > 1e-4f)
            {
                bIn.Normalize();
                hIn.Normalize();
                float yawDiffDeg = Mathf.Clamp(Vector3.SignedAngle(bIn, hIn, Vector3.up), -30f, 30f);
                if (Mathf.Abs(yawDiffDeg) > 0.5f)
                {
                    alignedHandRot = Quaternion.AngleAxis(yawDiffDeg * gripAlign, Vector3.up) * origHandRot;
                }
            }

            hand.rotation = alignedHandRot;
            return true;
        }

        /// <summary>
        /// Evaluates each hand's contact state against actual ledge geometry and applies coordinated
        /// IK contact corrections strictly to hands that are planted on valid surfaces during
        /// <see cref="LedgeHangStage.Hang"/>.
        /// </summary>
        public void Apply(
            CharacterRigController rig,
            Transform rootTransform,
            CharacterLocomotionState state,
            CharacterLocomotionConfig cfg,
            PoseInertiaBridge poseInertia,
            ClimbSurfaceProbe probe,
            float dt)
        {
            if (rig == null || rootTransform == null || state == null || cfg == null || probe == null)
            {
                Reset();
                return;
            }

            // Strictly scoped to ledge hanging & shimmying ONLY — never runs on climbing, pull-up,
            // push-off, grab, drop, vault, or grounded/airborne locomotion.
            bool eligible = cfg.enableLedgeHangHandIK &&
                            cfg.ledgeHandIKWeight > 0.001f &&
                            state.LedgeHanging &&
                            state.LedgeHangStage == LedgeHangStage.Hang &&
                            !state.Climbing &&
                            !state.Vaulting;
            if (!eligible)
            {
                Reset();
                return;
            }

            if (!rig.TryGetBone("LeftArm", out Transform lUpper) || lUpper == null ||
                !rig.TryGetBone("LeftForeArm", out Transform lFore) || lFore == null ||
                !rig.TryGetBone("LeftHand", out Transform lHand) || lHand == null ||
                !rig.TryGetBone("RightArm", out Transform rUpper) || rUpper == null ||
                !rig.TryGetBone("RightForeArm", out Transform rFore) || rFore == null ||
                !rig.TryGetBone("RightHand", out Transform rHand) || rHand == null)
            {
                Reset();
                return;
            }

            float targetActivity = Mathf.Clamp01(cfg.ledgeHandIKWeight);
            if (poseInertia != null && poseInertia.Active && poseInertia.Kind == "climb-in")
            {
                targetActivity *= Mathf.Clamp01(poseInertia.Elapsed / Mathf.Max(0.01f, poseInertia.Duration));
            }
            activity = CharacterLocomotionState.Damp(activity, targetActivity, 14f, dt);
            if (activity < 0.005f)
            {
                leftHand.EffectiveIKWeight = 0f;
                rightHand.EffectiveIKWeight = 0f;
                return;
            }

            Vector3 bodyWallIn = state.LedgeWallIn.sqrMagnitude > 1e-4f
                ? new Vector3(state.LedgeWallIn.x, 0f, state.LedgeWallIn.z).normalized
                : new Vector3(Mathf.Sin(state.LedgeWallYaw), 0f, Mathf.Cos(state.LedgeWallYaw));
            Vector3 bodyWallOut = -bodyWallIn;
            Vector3 bodyRight = ClimbSurfaceProbe.WallRight(bodyWallIn);

            float leftRelW = Mathf.Clamp01(state.LedgeLeftReleaseWeight);
            float rightRelW = Mathf.Clamp01(state.LedgeRightReleaseWeight);
            leftHand.ReleaseWeight = leftRelW;
            rightHand.ReleaseWeight = rightRelW;

            // Evaluate each hand independently; hands currently releasing under the authored one-handed
            // animation skip surface targeting so IK yields cleanly to the authored release pose.
            HandProbeEval lEval = EvaluateHandProbe(-1f, lHand.position, leftRelW, state, cfg, probe, bodyWallIn, bodyWallOut, bodyRight);
            HandProbeEval rEval = EvaluateHandProbe(+1f, rHand.position, rightRelW, state, cfg, probe, bodyWallIn, bodyWallOut, bodyRight);

            SolveHandContact(leftHand, lEval, leftRelW, -1f, lUpper, lFore, lHand, bodyWallIn, bodyWallOut, bodyRight, dt);
            SolveHandContact(rightHand, rEval, rightRelW, +1f, rUpper, rFore, rHand, bodyWallIn, bodyWallOut, bodyRight, dt);
        }

        private static HandProbeEval EvaluateHandProbe(
            float sideSign,
            Vector3 authHandPos,
            float releaseWeight,
            CharacterLocomotionState state,
            CharacterLocomotionConfig cfg,
            ClimbSurfaceProbe probe,
            Vector3 bodyWallIn,
            Vector3 bodyWallOut,
            Vector3 bodyRight)
        {
            HandProbeEval eval = new()
            {
                AuthHandPos = authHandPos,
                WallIn = bodyWallIn,
                ReachContactWeight = 0f,
            };

            // Once the authored one-handed release/idle animation begins taking over this hand,
            // stop generating surface targets immediately so IK never tugs the lowering arm back up.
            if (releaseWeight >= 0.35f)
            {
                eval.HasValidContact = false;
                return eval;
            }

            // Detect authored upward hand lift during a shimmy reach step:
            // fade IK cleanly to 0 while the hand is lifted off the lip so the authored shimmy
            // reach arc moves freely without IK dragging the hand back into the wall.
            float authoredLift = authHandPos.y - (state.LedgeTopY + cfg.ledgeHandIKPalmYOffset);
            float reachContactW = 1f - SmoothStep(0.024f, 0.068f, authoredLift);
            eval.ReachContactWeight = reachContactW;
            if (reachContactW <= 0.01f)
            {
                eval.HasValidContact = false;
                return eval;
            }

            float edgeInset = Mathf.Clamp(cfg.ledgeHandEdgeInset, 0.01f, 0.12f);
            float leftExt = Mathf.Max(0f, state.LedgeLeftExtent);
            float rightExt = Mathf.Max(0f, state.LedgeRightExtent);
            bool inCorner = state.LedgeCornerTransitioning;

            // Physical lateral bounds relative to LedgeLipPos along bodyRight.
            // Only expand past the current face during an active corner transition; whenever hanging
            // on a face (even stopped near an outer corner), strictly constrain targets to real geometry.
            float minLat = inCorner ? -0.65f : -Mathf.Max(0f, leftExt - edgeInset);
            float maxLat = inCorner ? +0.65f : +Mathf.Max(0f, rightExt - edgeInset);
            if (minLat > maxLat)
            {
                float mid = (minLat + maxLat) * 0.5f;
                minLat = mid;
                maxLat = mid;
            }

            // Clamp probe coordinate strictly inside physical ledge boundaries so IK only targets real geometry
            Vector3 lipOrigin = state.LedgeLipPos;
            float authLat = Vector3.Dot(new Vector3(authHandPos.x - lipOrigin.x, 0f, authHandPos.z - lipOrigin.z), bodyRight);
            float clampedLat = Mathf.Clamp(authLat, minLat, maxLat);
            float latShift = clampedLat - authLat;
            Vector3 clampedProbePos = new Vector3(
                authHandPos.x + bodyRight.x * latShift,
                authHandPos.y,
                authHandPos.z + bodyRight.z * latShift);

            bool found = ProbeHandContact(
                clampedProbePos,
                state,
                cfg,
                probe,
                bodyWallIn,
                bodyWallOut,
                out ClimbLedgeHit handHit);

            if (!found)
            {
                eval.HasValidContact = false;
                return eval;
            }

            Vector3 hitIn = new Vector3(handHit.WallIn.x, 0f, handHit.WallIn.z);
            Vector3 desiredWallIn = hitIn.sqrMagnitude > 1e-4f ? hitIn.normalized : bodyWallIn;
            Vector3 hitRight = ClimbSurfaceProbe.WallRight(desiredWallIn);

            Vector3 lipPt = new Vector3(handHit.LipX, handHit.TopY, handHit.LipZ);
            float lateralAlongLip = Vector3.Dot(new Vector3(clampedProbePos.x - lipPt.x, 0f, clampedProbePos.z - lipPt.z), hitRight);
            lateralAlongLip = Mathf.Clamp(lateralAlongLip, -0.22f, 0.22f);

            Vector3 contactTarget = new Vector3(
                lipPt.x + hitRight.x * lateralAlongLip + desiredWallIn.x * cfg.ledgeHandIKLipInset,
                handHit.TopY + cfg.ledgeHandIKPalmYOffset,
                lipPt.z + hitRight.z * lateralAlongLip + desiredWallIn.z * cfg.ledgeHandIKLipInset);

            // Re-enforce strict physical ledge boundary clamp on the final gripping target
            if (!inCorner)
            {
                float targetLat = Vector3.Dot(new Vector3(contactTarget.x - lipOrigin.x, 0f, contactTarget.z - lipOrigin.z), bodyRight);
                float boundedLat = Mathf.Clamp(targetLat, minLat, maxLat);
                float corrLat = boundedLat - targetLat;
                if (Mathf.Abs(corrLat) > 1e-4f)
                {
                    contactTarget.x += bodyRight.x * corrLat;
                    contactTarget.z += bodyRight.z * corrLat;
                }
            }

            // Clamp correction magnitude so outlier surface hits never stretch or distort the arm
            Vector3 rawOff = contactTarget - authHandPos;
            float maxCorr = Mathf.Max(0.05f, cfg.ledgeHandIKMaxCorrection);
            if (rawOff.magnitude > maxCorr)
            {
                rawOff = rawOff.normalized * maxCorr;
            }

            eval.GripOffset = rawOff;
            eval.WallIn = desiredWallIn;
            eval.HasValidContact = true;
            return eval;
        }

        private void SolveHandContact(
            HandState hs,
            in HandProbeEval eval,
            float releaseWeight,
            float sideSign,
            Transform upperArm,
            Transform forearm,
            Transform hand,
            Vector3 bodyWallIn,
            Vector3 bodyWallOut,
            Vector3 bodyRight,
            float dt)
        {
            Vector3 shoulderPos = upperArm.position;
            Vector3 authHandPos = hand.position;

            // Smooth contact weight: combines surface validity, authored reach-lift phase, and crisp
            // release fade-out so IK yields to ClimbHangOneHandL/R well before the arm drops away.
            float releaseKeep = 1f - SmoothStep(0.02f, 0.35f, releaseWeight);
            float targetContact = eval.HasValidContact ? eval.ReachContactWeight * releaseKeep : 0f;
            float dampRate = releaseWeight > 0.08f
                ? 26f
                : (targetContact > hs.ContactBlend ? 16f : 18f);
            hs.ContactBlend = CharacterLocomotionState.Damp(hs.ContactBlend, targetContact, dampRate, dt);
            if (targetContact <= 0.001f && hs.ContactBlend < 0.005f)
            {
                hs.ContactBlend = 0f;
            }

            hs.HasTarget = eval.HasValidContact && releaseKeep > 0.01f;

            // Clear cached offset when contact is lost/released so re-establishing contact never snaps
            // to a stale target, and freeze offset updates once release begins so IK never chases the drop.
            if (eval.HasValidContact && releaseWeight <= 0.15f)
            {
                if (hs.ContactBlend < 0.05f)
                {
                    hs.SmoothedGripOffset = eval.GripOffset;
                }
                else
                {
                    hs.SmoothedGripOffset = Vector3.Lerp(hs.SmoothedGripOffset, eval.GripOffset, 1f - Mathf.Exp(-20f * Mathf.Max(0f, dt)));
                }
            }
            else if (hs.ContactBlend < 0.02f)
            {
                hs.SmoothedGripOffset = Vector3.zero;
            }

            Vector3 prevIn = hs.SmoothedWallIn.sqrMagnitude > 1e-4f ? hs.SmoothedWallIn.normalized : bodyWallIn;
            hs.SmoothedWallIn = Vector3.Slerp(prevIn, eval.WallIn, 1f - Mathf.Exp(-18f * Mathf.Max(0f, dt)));
            if (hs.SmoothedWallIn.sqrMagnitude > 1e-4f) hs.SmoothedWallIn.Normalize();

            float effWeight = activity * hs.ContactBlend;
            hs.EffectiveIKWeight = effWeight;

            if (effWeight < 0.005f)
            {
                hs.LastSolvedTarget = authHandPos;
                return;
            }

            Vector3 solvedTarget = authHandPos + hs.SmoothedGripOffset;
            hs.LastSolvedTarget = solvedTarget;

            Vector3 poleWorld = shoulderPos + bodyRight * (sideSign * 0.34f) + Vector3.down * 0.38f + bodyWallOut * 0.28f;

            SolveTwoBoneArm(
                upperArm,
                forearm,
                hand,
                solvedTarget,
                poleWorld,
                effWeight,
                bodyWallIn,
                hs.SmoothedWallIn,
                wristAlignWeight: 0.65f * eval.ReachContactWeight);
        }

        private static bool ProbeHandContact(
            Vector3 probeHandPos,
            CharacterLocomotionState state,
            CharacterLocomotionConfig cfg,
            ClimbSurfaceProbe probe,
            Vector3 bodyWallIn,
            Vector3 bodyWallOut,
            out ClimbLedgeHit bestHit)
        {
            bestHit = default;
            float maxDy = Mathf.Max(0.08f, cfg.ledgeHandIKMaxHeightDelta);
            float refBaseY = Mathf.Min(state.LedgeBaseY + 0.12f, state.LedgeTopY - 0.65f);

            // 1. Primary probe directly from outside this hand along bodyWallIn
            Vector3 start1 = new Vector3(
                probeHandPos.x + bodyWallOut.x * 0.36f,
                refBaseY,
                probeHandPos.z + bodyWallOut.z * 0.36f);
            if (TryValidHandHit(probe, start1, bodyWallIn, state.LedgeTopY, maxDy, out ClimbLedgeHit h1))
            {
                bestHit = h1;
                return true;
            }

            // 2. Corner fallback: during corner transitions, probe toward the adjacent face or corner vertex
            //    so each hand can independently maintain contact across perpendicular faces.
            if (state.LedgeCornerTransitioning)
            {
                Vector3 nextIn = new Vector3(state.LedgeCornerNextWallIn.x, 0f, state.LedgeCornerNextWallIn.z);
                if (nextIn.sqrMagnitude > 1e-4f)
                {
                    nextIn.Normalize();
                    Vector3 startNext = new Vector3(
                        probeHandPos.x - nextIn.x * 0.36f,
                        refBaseY,
                        probeHandPos.z - nextIn.z * 0.36f);
                    if (TryValidHandHit(probe, startNext, nextIn, state.LedgeTopY, maxDy, out ClimbLedgeHit hNext))
                    {
                        bestHit = hNext;
                        return true;
                    }
                }

                Vector3 toCorner = new Vector3(
                    state.LedgeCornerVertex.x - probeHandPos.x,
                    0f,
                    state.LedgeCornerVertex.z - probeHandPos.z);
                if (toCorner.sqrMagnitude > 1e-4f)
                {
                    toCorner.Normalize();
                    Vector3 startCorner = new Vector3(
                        probeHandPos.x - toCorner.x * 0.25f,
                        refBaseY,
                        probeHandPos.z - toCorner.z * 0.25f);
                    if (TryValidHandHit(probe, startCorner, toCorner, state.LedgeTopY, maxDy, out ClimbLedgeHit hCorner))
                    {
                        bestHit = hCorner;
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool TryValidHandHit(
            ClimbSurfaceProbe probe,
            Vector3 probeStart,
            Vector3 probeDir,
            float refTopY,
            float maxDy,
            out ClimbLedgeHit hit)
        {
            if (probe.ProbeLedge(probeStart, probeDir, out hit, maxDist: 0.95f, minStepH: 0.35f, checkClearance: false) &&
                Mathf.Abs(hit.TopY - refTopY) <= maxDy &&
                hit.Height >= 0.45f)
            {
                return true;
            }

            hit = default;
            return false;
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            if (Mathf.Abs(e1 - e0) < 1e-5f) return x >= e1 ? 1f : 0f;
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }
    }
}
