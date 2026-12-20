using EtherealStar.Character;
using UnityEngine;

namespace EtherealStar.Locomotion
{
    /// <summary>
    /// Post-mixer procedural Neck (35%) + Head (65%) look-at controller with smooth exponential damping:
    /// 1. Lock-On Target Tracking (priority when <see cref="CharacterLocomotionState.LockTargetActive"/> is true):
    ///    Measures Niko's live animated head forward against the 3D lock-on target so the head always
    ///    turns cleanly onto the target (yaw + vertical pitch up/down) even when the lower body faces
    ///    sideways or diagonally along a strafe/run vector.
    /// 2. Approached Ledge Look-At (fallback in free roam when approaching a traversable ledge).
    /// Automatically yields during active traversal, attacks, rolls, landings, and stunts.
    /// </summary>
    public sealed class CharacterHeadAim
    {
        private float curYaw;
        private float curPitch;

        private const float MaxLedgeYawRad = 0.70f;       // ~40 deg
        private const float MaxLedgePitchUpRad = 0.52f;   // ~30 deg up
        private const float MaxLedgePitchDownRad = 0.35f; // ~20 deg down

        private const float MaxLockYawRad = 1.05f;        // ~60 deg corrective neck/head yaw toward target
        private const float MaxLockPitchUpRad = 0.68f;    // ~39 deg up (tall bosses & hovering drones)
        private const float MaxLockPitchDownRad = 0.42f;  // ~24 deg down

        private const float NeckShare = 0.35f;
        private const float HeadShare = 0.65f;

        public void Reset()
        {
            curYaw = 0f;
            curPitch = 0f;
        }

        public void Apply(CharacterRigController rig, Transform rootTransform, CharacterLocomotionState state, float dt)
        {
            if (rig == null || rootTransform == null || state == null) return;

            float targetYaw = 0f;
            float targetPitch = 0f;
            Vector3 pitchAxis = rootTransform.right;

            bool blockedByAction = state.IsInTraversal ||
                                   state.Attacking ||
                                   state.StuntPlaying ||
                                   state.Rolling ||
                                   state.Dodging ||
                                   state.HardLanding ||
                                   state.MediumLanding ||
                                   state.Turning180;

            bool wantLockAim = !blockedByAction && state.LockTargetActive;
            bool wantLedgeAim = !blockedByAction && !wantLockAim && state.ClimbLookWeight > 0.02f;

            if ((wantLockAim || wantLedgeAim) && rig.TryGetBone("Head", out Transform headBone) && headBone != null)
            {
                Vector3 lookTarget = wantLockAim ? state.LockTargetPos : state.ClimbLookTarget;
                Vector3 toTarget = lookTarget - headBone.position;

                if (wantLockAim)
                {
                    Vector3 wantHoriz = Vector3.ProjectOnPlane(toTarget, Vector3.up);
                    float horizLen = wantHoriz.magnitude;
                    if (horizLen > 0.15f)
                    {
                        Vector3 wantDir = wantHoriz / horizLen;
                        Vector3 curHeadHoriz = Vector3.ProjectOnPlane(headBone.forward, Vector3.up);
                        Vector3 refFwd = curHeadHoriz.sqrMagnitude > 1e-4f
                            ? curHeadHoriz.normalized
                            : rootTransform.forward;

                        float rawYaw = Vector3.SignedAngle(refFwd, wantDir, Vector3.up) * Mathf.Deg2Rad;
                        float rawPitch = Mathf.Atan2(toTarget.y, horizLen);
                        targetYaw = Mathf.Clamp(rawYaw, -MaxLockYawRad, MaxLockYawRad);
                        targetPitch = Mathf.Clamp(rawPitch, -MaxLockPitchDownRad, MaxLockPitchUpRad);
                        pitchAxis = Vector3.Cross(Vector3.up, wantDir).normalized;
                        if (pitchAxis.sqrMagnitude < 1e-4f) pitchAxis = rootTransform.right;
                    }
                }
                else
                {
                    Vector3 local = rootTransform.InverseTransformDirection(toTarget);
                    float horiz = Mathf.Sqrt(local.x * local.x + local.z * local.z);
                    if (local.z > 0.15f && horiz > 0.10f)
                    {
                        float rawYaw = Mathf.Atan2(local.x, local.z);
                        float rawPitch = Mathf.Atan2(local.y, horiz);
                        float w = Mathf.Clamp01(state.ClimbLookWeight);
                        targetYaw = Mathf.Clamp(rawYaw, -MaxLedgeYawRad, MaxLedgeYawRad) * w;
                        targetPitch = Mathf.Clamp(rawPitch, -MaxLedgePitchDownRad, MaxLedgePitchUpRad) * w;
                    }
                }
            }

            float dampRate = state.Dodging ? 28f : (wantLockAim ? 16f : (wantLedgeAim ? 10f : 8f));
            curYaw = CharacterLocomotionState.Damp(curYaw, targetYaw, dampRate, dt);
            curPitch = CharacterLocomotionState.Damp(curPitch, targetPitch, dampRate, dt);

            if (Mathf.Abs(curYaw) < 0.002f && Mathf.Abs(curPitch) < 0.002f)
            {
                return;
            }

            Vector3 worldUp = Vector3.up;

            // Unity LH: +yaw around worldUp looks right; -pitch around pitchAxis looks UP
            RotateBone(rig, "Neck", worldUp, curYaw * NeckShare);
            RotateBone(rig, "Neck", pitchAxis, -curPitch * NeckShare);
            RotateBone(rig, "Head", worldUp, curYaw * HeadShare);
            RotateBone(rig, "Head", pitchAxis, -curPitch * HeadShare);
        }

        private static void RotateBone(CharacterRigController rig, string boneName, Vector3 worldAxis, float radians)
        {
            if (Mathf.Abs(radians) <= 1e-5f) return;
            if (!rig.TryGetBone(boneName, out Transform bone) || bone == null || bone.parent == null) return;
            bone.rotation = Quaternion.AngleAxis(radians * Mathf.Rad2Deg, worldAxis) * bone.rotation;
        }
    }
}
