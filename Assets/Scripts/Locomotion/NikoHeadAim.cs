using Niko.Character;
using UnityEngine;

namespace Niko.Locomotion
{
    /// <summary>
    /// Subtle post-mixer procedural head/neck look-at for approached climbable ledges
    /// (ported from RigelFrix.github.io loco/head-aim.js).
    /// Splits 35% to Neck and 65% to Head with smooth exponential damping and angle clamps.
    /// Automatically yields during active climb/special moves so authored climb head poses stay untouched.
    /// </summary>
    public sealed class NikoHeadAim
    {
        private float curYaw;
        private float curPitch;

        private const float MaxYawRad = 0.70f;     // ~40 deg
        private const float MaxPitchUpRad = 0.52f; // ~30 deg up
        private const float MaxPitchDownRad = 0.35f; // ~20 deg down
        private const float NeckShare = 0.35f;
        private const float HeadShare = 0.65f;

        public void Reset()
        {
            curYaw = 0f;
            curPitch = 0f;
        }

        public void Apply(NikoRigController rig, Transform rootTransform, NikoLocoState state, float dt)
        {
            if (rig == null || rootTransform == null || state == null) return;

            float targetYaw = 0f;
            float targetPitch = 0f;

            // Active traversal owns head pose; approach head-aim runs while walking, jumping, or falling toward a ledge
            bool wantAim = !state.IsInTraversal &&
                           !state.Attacking &&
                           !state.Rolling &&
                           !state.HardLanding &&
                           !state.MediumLanding &&
                           !state.Turning180 &&
                           state.ClimbLookWeight > 0.02f;

            if (wantAim && rig.TryGetBone("Head", out Transform headBone) && headBone != null)
            {
                Vector3 toTarget = state.ClimbLookTarget - headBone.position;
                Vector3 local = rootTransform.InverseTransformDirection(toTarget);
                float horiz = Mathf.Sqrt(local.x * local.x + local.z * local.z);
                if (local.z > 0.15f && horiz > 0.10f)
                {
                    float rawYaw = Mathf.Atan2(local.x, local.z);
                    float rawPitch = Mathf.Atan2(local.y, horiz);
                    float w = Mathf.Clamp01(state.ClimbLookWeight);
                    targetYaw = Mathf.Clamp(rawYaw, -MaxYawRad, MaxYawRad) * w;
                    targetPitch = Mathf.Clamp(rawPitch, -MaxPitchDownRad, MaxPitchUpRad) * w;
                }
            }

            float dampRate = wantAim ? 10f : 8f;
            curYaw = NikoLocoState.Damp(curYaw, targetYaw, dampRate, dt);
            curPitch = NikoLocoState.Damp(curPitch, targetPitch, dampRate, dt);

            if (Mathf.Abs(curYaw) < 0.002f && Mathf.Abs(curPitch) < 0.002f)
            {
                return;
            }

            Vector3 worldUp = Vector3.up;
            Vector3 faceRight = rootTransform.right;

            // Unity LH: +yaw around worldUp looks right; -pitch around faceRight looks UP
            RotateBone(rig, "Neck", worldUp, curYaw * NeckShare);
            RotateBone(rig, "Neck", faceRight, -curPitch * NeckShare);
            RotateBone(rig, "Head", worldUp, curYaw * HeadShare);
            RotateBone(rig, "Head", faceRight, -curPitch * HeadShare);
        }

        private static void RotateBone(NikoRigController rig, string boneName, Vector3 worldAxis, float radians)
        {
            if (Mathf.Abs(radians) <= 1e-5f) return;
            if (!rig.TryGetBone(boneName, out Transform bone) || bone == null || bone.parent == null) return;
            bone.rotation = Quaternion.AngleAxis(radians * Mathf.Rad2Deg, worldAxis) * bone.rotation;
        }
    }
}
