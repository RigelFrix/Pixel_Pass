using EtherealStar.Character;
using UnityEngine;

namespace EtherealStar.Combat
{
    /// <summary>
    /// Pure static anime Squash &amp; Stretch, volume-preserving bone scale, and whip-frame smear
    /// evaluators extracted from <see cref="CharacterAttackController"/> so combat state machines
    /// stay cleanly decoupled from stylized visual kinematics.
    /// </summary>
    public static class CharacterAttackAnimeKinematics
    {
        public static readonly string[] DrivenScaleBones =
        {
            "Hips", "Spine", "Spine1", "Spine2", "Head",
            "RightUpLeg", "RightLeg", "RightFoot",
            "LeftUpLeg", "LeftLeg",
            "LeftArm", "LeftForeArm", "RightArm", "RightForeArm",
        };

        public static readonly Color StrikeSmearSheen = new(0.32f, 0.24f, 0.16f, 1f);
        public static readonly Color DekuSmearSheen = new(0.95f, 0.36f, 0.24f, 1f);

        public static void EvaluateAnimeSquashStretch(float norm, out float bodySy, out float kickLegStretch)
        {
            CharacterAttackController.SegmentedSquashStretch s = EvaluateMidAirSegmentedSquashStretch(norm);
            bodySy = s.PelvisSy * s.SpineSy;
            kickLegStretch = s.RightLegSy;
        }

        public static CharacterAttackController.SegmentedSquashStretch EvaluateMidAirSegmentedSquashStretch(float norm, float contactNorm = 18f / 44f)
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

            return new CharacterAttackController.SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static CharacterAttackController.SegmentedSquashStretch EvaluateGroundedSegmentedSquashStretch(float norm, float takeoffNorm, float contactNorm)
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

            return new CharacterAttackController.SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static CharacterAttackController.SegmentedSquashStretch EvaluateRecoverySegmentedSquashStretch(float norm)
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

            return new CharacterAttackController.SegmentedSquashStretch(pelvisSy, spineSy, legsSy, legsSy, armsSy);
        }

        public static CharacterAttackController.SegmentedSquashStretch EvaluateDekuSmashSegmentedSquashStretch(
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
                float u = Smooth01(n / Mathf.Max(0.04f, crouchPeak));
                pelvisSy = Mathf.Lerp(1.00f, 0.94f, u);
                spineSy = Mathf.Lerp(1.00f, 0.93f, u);
                rLegSy = Mathf.Lerp(1.00f, 0.94f, u);
                lLegSy = Mathf.Lerp(1.00f, 0.94f, u);
                armsSy = Mathf.Lerp(1.00f, 0.97f, u);
            }
            else if (n < takeoffNorm + 0.05f)
            {
                float u = Smooth01((n - crouchPeak) / Mathf.Max(0.04f, (takeoffNorm + 0.05f) - crouchPeak));
                pelvisSy = Mathf.Lerp(0.94f, 1.04f, u);
                spineSy = Mathf.Lerp(0.93f, 1.05f, u);
                rLegSy = Mathf.Lerp(0.94f, 1.09f, u);
                lLegSy = Mathf.Lerp(0.94f, 1.04f, u);
                armsSy = Mathf.Lerp(0.97f, 1.04f, u);
            }
            else if (n < coilEnd)
            {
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
                float u = Smooth01((n - coilEnd) / Mathf.Max(0.04f, carryEnd - coilEnd));
                pelvisSy = Mathf.Lerp(0.95f, 1.04f, u);
                spineSy = Mathf.Lerp(0.96f, 1.06f, u);
                rLegSy = Mathf.Lerp(0.98f, 1.06f, u);
                lLegSy = Mathf.Lerp(0.98f, 1.04f, u);
                armsSy = Mathf.Lerp(0.97f, 1.12f, u);
            }
            else
            {
                float u = Smooth01((n - carryEnd) / Mathf.Max(0.04f, settleEnd - carryEnd));
                pelvisSy = Mathf.Lerp(1.04f, 1.00f, u);
                spineSy = Mathf.Lerp(1.06f, 1.00f, u);
                rLegSy = Mathf.Lerp(1.06f, 1.00f, u);
                lLegSy = Mathf.Lerp(1.04f, 1.00f, u);
                armsSy = Mathf.Lerp(1.12f, 1.00f, u);
            }

            return new CharacterAttackController.SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static CharacterAttackController.SegmentedSquashStretch EvaluateComboKickSegmentedSquashStretch(float norm, float contactNorm, bool isHighKick)
        {
            float n = Mathf.Clamp01(norm);
            float coilEnd = Mathf.Max(0.08f, contactNorm - 0.11f);
            float strikePeak = Mathf.Min(0.55f, contactNorm + 0.03f);
            float followEnd = Mathf.Min(0.68f, strikePeak + 0.15f);
            float settleEnd = Mathf.Min(0.84f, followEnd + 0.14f);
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
                float u = Smooth01((n - followEnd) / Mathf.Max(0.05f, settleEnd - followEnd));
                spineSy = Mathf.Lerp(0.99f, 1.00f, u);
                strikeLegSy = 1.00f;
                armsSy = Mathf.Lerp(1.01f, 1.00f, u);
            }

            return new CharacterAttackController.SegmentedSquashStretch(pelvisSy, spineSy, strikeLegSy, plantLegSy, armsSy);
        }

        public static CharacterAttackController.SegmentedSquashStretch EvaluateComboTornadoSegmentedSquashStretch(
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

            return new CharacterAttackController.SegmentedSquashStretch(pelvisSy, spineSy, rLegSy, lLegSy, armsSy);
        }

        public static void ApplySegmentedBoneScales(CharacterRigController rig, in CharacterAttackController.SegmentedSquashStretch seg)
        {
            SetVolScale(rig, "Hips", seg.PelvisSy);

            float spineSegSy = Mathf.Pow(Mathf.Max(0.85f, seg.SpineSy), 1f / 3f);
            SetVolScale(rig, "Spine", spineSegSy);
            SetVolScale(rig, "Spine1", spineSegSy);
            SetVolScale(rig, "Spine2", spineSegSy);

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

        public static void ResetAnimeBoneScales(CharacterRigController rig)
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

        public static float EvaluateSmearStretch(float norm, float contactNorm, out float weight, out Color sheen)
        {
            sheen = StrikeSmearSheen;
            float start = contactNorm - 0.11f;
            float peak = contactNorm - 0.02f;
            float end = contactNorm + 0.06f;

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

        public static float EvaluatePunchSmearStretch(float norm, float contactNorm, out float weight, out Color sheen)
        {
            sheen = DekuSmearSheen;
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

        private static void SetVolScale(CharacterRigController rig, string boneName, float sy)
        {
            if (!rig.TryGetBone(boneName, out Transform bone) || bone == null) return;
            float clampedY = Mathf.Clamp(sy, 0.90f, 1.13f);
            float sxz = 1f / Mathf.Sqrt(clampedY);
            bone.localScale = new Vector3(sxz, clampedY, sxz);
        }

        private static float Smooth01(float t)
        {
            float c = Mathf.Clamp01(t);
            return c * c * (3f - 2f * c);
        }
    }
}
