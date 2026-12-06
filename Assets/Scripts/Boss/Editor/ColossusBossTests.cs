using NUnit.Framework;
using Stylized.Vfx;
using UnityEngine;

namespace Niko.Boss.Editor
{
    public sealed class ColossusBossTests
    {
        [Test]
        public void ComputePose_PunchCombo_ScalesRightHandDuringHit1AndLeftHandDuringHit2()
        {
            ColossusBossPose windup = ColossusBossAnimator.ComputePose(ColossusBossState.Punch, 0f, 0f, 0.20f, comboHit2: true);
            Assert.AreEqual(0f, windup.RightHandScale, 1e-4f);
            Assert.AreEqual(0f, windup.LeftHandScale, 1e-4f);

            ColossusBossPose hit1Peak = ColossusBossAnimator.ComputePose(ColossusBossState.Punch, 0f, 0f, 0.48f, comboHit2: true);
            Assert.Greater(hit1Peak.RightHandScale, 0.9f, "Right hand must grow during Hit 1 sweep peak.");
            Assert.AreEqual(0f, hit1Peak.LeftHandScale, 1e-4f);

            ColossusBossPose hit2Peak = ColossusBossAnimator.ComputePose(ColossusBossState.Punch, 0f, 0f, 1.13f, comboHit2: true);
            Assert.AreEqual(0f, hit2Peak.RightHandScale, 1e-4f);
            Assert.Greater(hit2Peak.LeftHandScale, 0.9f, "Left hand must grow during Hit 2 sweep peak.");

            ColossusBossPose recovery = ColossusBossAnimator.ComputePose(ColossusBossState.Punch, 0f, 0f, 2.20f, comboHit2: true);
            Assert.AreEqual(0f, recovery.RightHandScale, 1e-4f);
            Assert.AreEqual(0f, recovery.LeftHandScale, 1e-4f);
        }

        [Test]
        public void ComputeSmearScale_ActiveOnlyDuringHighVelocitySwingArcs()
        {
            Assert.AreEqual(0f, ColossusBossController.ComputeSmearScale(0.25f), 1e-4f, "Wind-up must have zero smear.");
            Assert.AreEqual(1f, ColossusBossController.ComputeSmearScale(0.50f), 1e-4f, "Hit 1 sweep must have full smear.");
            Assert.AreEqual(0f, ColossusBossController.ComputeSmearScale(0.85f), 1e-4f, "Between swings must have zero smear.");
            Assert.AreEqual(1f, ColossusBossController.ComputeSmearScale(1.15f), 1e-4f, "Hit 2 sweep must have full smear.");
            Assert.AreEqual(0f, ColossusBossController.ComputeSmearScale(1.60f), 1e-4f, "Recovery must have zero smear.");
        }

        [Test]
        public void ThreeEulerToUnityQuat_PreservesForwardPitchAndMirrorsYawAndRoll()
        {
            // Positive Three.js X pitch (+30 deg) leans +Y forward toward +Z in Unity
            Quaternion pitch = ColossusBossAnimator.ThreeEulerToUnityQuat(30f * Mathf.Deg2Rad, 0f, 0f, yxzOrder: false);
            Vector3 pitchedUp = pitch * Vector3.up;
            Assert.Greater(pitchedUp.z, 0.45f);

            // Positive Three.js Y yaw (+30 deg = turn LEFT) turns +Z toward -X (left in Unity)
            Quaternion yaw = ColossusBossAnimator.ThreeEulerToUnityQuat(0f, 30f * Mathf.Deg2Rad, 0f, yxzOrder: false);
            Vector3 turnedFwd = yaw * Vector3.forward;
            Assert.Less(turnedFwd.x, -0.45f);
        }

        [Test]
        public void BossController_LocksYawDuringActiveSwingAndInitiatesComboInRange()
        {
            GameObject bossGo = new("TestColossusBoss");
            GameObject playerGo = new("TestPlayer");
            ColossusBossConfig cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();
            try
            {
                // Build minimal Hips bone so ColossusBossAnimator binds cleanly
                GameObject hips = new("Hips");
                hips.transform.SetParent(bossGo.transform, false);

                bossGo.transform.position = Vector3.zero;
                playerGo.transform.position = new Vector3(0f, 0f, 3.0f); // inside attackRange = 3.65m

                ColossusBossController ctrl = bossGo.AddComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);

                // Inject playerTarget via serialized field
                UnityEditor.SerializedObject so = new(ctrl);
                so.FindProperty("playerTarget").objectReferenceValue = playerGo.transform;
                so.ApplyModifiedPropertiesWithoutUndo();

                // Step 1: initiates combo from Idle
                ctrl.StepBoss(0.02f, 0.02f);
                Assert.AreEqual(ColossusBossState.Punch, ctrl.ActiveState);

                // Advance into Hit 1 active swing window (0.38..0.65s)
                for (int i = 0; i < 22; i++) ctrl.StepBoss(0.02f, 0.04f + i * 0.02f);
                Assert.IsTrue(ctrl.IsTargetLockedInSwing, "Boss must lock yaw during Hit 1 active swing.");

                float lockedYaw = ctrl.CurrentYawDeg;
                // Player dodges hard to the side (+X) during active swing
                playerGo.transform.position = new Vector3(3.0f, 0f, 0f);
                ctrl.StepBoss(0.02f, 0.50f);
                Assert.AreEqual(lockedYaw, ctrl.CurrentYawDeg, 1e-3f, "Boss must NOT auto-rotate while targetLocked in swing.");
            }
            finally
            {
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void StylizedSkinnedSmear_ClassifiesArmMaskAndLagWeightsMatchingWorldSmear()
        {
            Assert.AreEqual(1.00f, StylizedSkinnedSmear.ClassifyArmMaskWeight("RightHand", out bool r1, out bool l1), 1e-4f);
            Assert.IsTrue(r1 && !l1);
            Assert.AreEqual(0.88f, StylizedSkinnedSmear.ClassifyArmMaskWeight("LeftForeArm", out bool r2, out bool l2), 1e-4f);
            Assert.IsTrue(!r2 && l2);
            Assert.AreEqual(0.55f, StylizedSkinnedSmear.ClassifyArmMaskWeight("RightArm", out _, out _), 1e-4f);
            Assert.AreEqual(0.20f, StylizedSkinnedSmear.ClassifyArmMaskWeight("LeftShoulder", out _, out _), 1e-4f);

            // Non-arm body parts MUST have zero smear mask so torso, head, and legs stay locked
            Assert.AreEqual(0.00f, StylizedSkinnedSmear.ClassifyArmMaskWeight("Hips", out _, out _), 1e-4f);
            Assert.AreEqual(0.00f, StylizedSkinnedSmear.ClassifyArmMaskWeight("Head", out _, out _), 1e-4f);
            Assert.AreEqual(0.00f, StylizedSkinnedSmear.ClassifyArmMaskWeight("LeftUpLeg", out _, out _), 1e-4f);

            // Upper spine twists lag at 1.85x, arms at 1.0x, head/legs at 0.0x
            Assert.AreEqual(1.85f, StylizedSkinnedSmear.ClassifyBoneLagWeight("Spine2"), 1e-4f);
            Assert.AreEqual(1.00f, StylizedSkinnedSmear.ClassifyBoneLagWeight("RightHand"), 1e-4f);
            Assert.AreEqual(0.00f, StylizedSkinnedSmear.ClassifyBoneLagWeight("Head"), 1e-4f);
        }
    }
}
