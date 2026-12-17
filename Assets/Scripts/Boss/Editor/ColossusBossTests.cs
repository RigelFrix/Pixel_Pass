using NUnit.Framework;
using Stylized.Vfx;
using UnityEngine;

namespace Niko.Boss.Editor
{
    public sealed class ColossusBossTests
    {
        [Test]
        public void MixedDrill_CoversBothHandsRakeStompAndSlam()
        {
            Assert.AreEqual(RegentAttack.HighSweep, RegentStrike.Select(RegentDrill.Mixed, 0, false));
            Assert.AreEqual(RegentAttack.ReturnSweep, RegentStrike.Select(RegentDrill.Mixed, 0, true));
            Assert.AreEqual(RegentAttack.DiagonalRake, RegentStrike.Select(RegentDrill.Mixed, 1, false));
            Assert.AreEqual(RegentAttack.RiftStomp, RegentStrike.Select(RegentDrill.Mixed, 2, false));
            Assert.AreEqual(RegentAttack.ReturnSweep, RegentStrike.Select(RegentDrill.Mixed, 3, false));
            Assert.AreEqual(RegentAttack.OverheadSlam, RegentStrike.Select(RegentDrill.Mixed, 4, true));
        }

        [Test]
        public void DoubleSweep_WhipsThroughCentreAndClearsSmearBetweenHands()
        {
            var cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();
            try
            {
                var right = new RegentStrike(RegentAttack.HighSweep, cfg, true);
                var left = new RegentStrike(RegentAttack.ReturnSweep, cfg, false, true);
                Assert.Less(right.Duration - right.DodgeStart + left.Impact, 1.45f);
                Assert.LessOrEqual(right.Swing, 0.18f);
                Assert.AreEqual(0f, right.SweepAngle(right.Impact), 0.01f);
                Assert.Less(right.SweepAngle(right.Impact + 0.04f), -38f);
                Assert.Greater(left.SweepAngle(left.Impact + 0.04f), 38f);
                Assert.AreEqual(0f, right.Smear(right.Windup));
                Assert.AreEqual(1f, right.Smear(right.Impact));
                Assert.AreEqual(0f, right.Smear(right.Duration));
            }
            finally { Object.DestroyImmediate(cfg); }
        }

        [TestCase(RegentAttack.HighSweep)]
        [TestCase(RegentAttack.ReturnSweep)]
        [TestCase(RegentAttack.DiagonalRake)]
        [TestCase(RegentAttack.OverheadSlam)]
        public void Strike_WindowRequiresCommittedLaneAndEndsInRecovery(RegentAttack kind)
        {
            var cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();
            try
            {
                var beat = new RegentStrike(kind, cfg, false);
                Vector3 front = Vector3.forward * 4f;
                Assert.IsFalse(beat.Threatens(0f, front, 4f));
                Assert.IsTrue(beat.Threatens(beat.DodgeStart, front, 4f));
                Assert.IsFalse(beat.Threatens(beat.Impact, -front, 4f));
                Assert.IsFalse(beat.Threatens(beat.Impact, front * 2f, 4f));
                Assert.IsFalse(beat.Threatens(beat.End + 0.1f, front, 4f));
                Assert.AreEqual(0f, beat.Weight(beat.Duration), 0.001f);
            }
            finally { Object.DestroyImmediate(cfg); }
        }

        [TestCase(RegentDrill.HighOnly, false)]
        [TestCase(RegentDrill.ReturnOnly, false)]
        [TestCase(RegentDrill.RakeOnly, true)]
        [TestCase(RegentDrill.SlamOnly, true)]
        public void RegentPrefab_SweepsThroughStandingTargetOnceAndConsumesPerfectDodge(RegentDrill drill, bool move)
        {
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ColossusBossSetupTool.BossPrefabPath);
            var boss = Object.Instantiate(asset);
            var player = new GameObject("Stationary target");
            var cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();
            try
            {
                var skin = boss.GetComponentInChildren<SkinnedMeshRenderer>();
                Assert.IsNotNull(skin.sharedMaterial);
                Assert.AreEqual("AshenRegent", skin.sharedMaterial.GetTexture("_BaseMap").name);
                boss.transform.localScale = Vector3.one * 1.95f;
                player.transform.position = Vector3.forward * 3.26f;
                cfg.drill = drill;
                var ctrl = boss.GetComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);
                var so = new UnityEditor.SerializedObject(ctrl);
                so.FindProperty("playerTarget").objectReferenceValue = player.transform;
                so.ApplyModifiedPropertiesWithoutUndo();
                var hits = 0;
                ctrl.OnHitPlayer += (_, _) => hits++;
                int id = 0;
                for (int i = 0; i < 420; i++)
                {
                    ctrl.StepBoss(1f/60f, i/60f);
                    if (hits > 0 && ctrl.IsRecovering) break;
                    if (!ctrl.TryQueryPerfectDodgeWindow(player.transform.position, 5f, out var threat)) continue;
                    Assert.AreEqual(move, threat.RequiresDisplacement);
                    if (id == 0)
                    {
                        id = threat.AttackId;
                        ctrl.NotifyAttackDodged(id);
                        Assert.IsFalse(ctrl.TryQueryPerfectDodgeWindow(player.transform.position, 5f, out _));
                    }
                    else
                    {
                        Assert.AreNotEqual(id, threat.AttackId);
                        ctrl.NotifyAttackDodged(id);
                    }
                }
                Assert.Greater(id, 0);
                Assert.AreEqual(1, hits);
            }
            finally
            {
                Object.DestroyImmediate(boss);
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(cfg);
            }
        }

        [TestCase(false, false, 1)]
        [TestCase(true, false, 0)]
        [TestCase(false, true, 0)]
        public void Stomp_FixesGroundAtPlantAndResolvesOnce(bool leave, bool dodge, int expectedHits)
        {
            var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ColossusBossSetupTool.BossPrefabPath);
            var boss = Object.Instantiate(asset);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var player = new GameObject("Rift target");
            var cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();
            try
            {
                boss.transform.localScale = Vector3.one * 1.95f;
                floor.transform.localScale = new Vector3(14f, 1f, 14f);
                floor.transform.position = Vector3.down * 0.5f;
                player.transform.position = Vector3.forward * 3.1f;
                Physics.SyncTransforms();
                cfg.drill = RegentDrill.StompOnly;
                var beat = new RegentStrike(RegentAttack.RiftStomp, cfg, false);
                var ctrl = boss.GetComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);
                var so = new UnityEditor.SerializedObject(ctrl);
                so.FindProperty("playerTarget").objectReferenceValue = player.transform;
                so.ApplyModifiedPropertiesWithoutUndo();
                int hits = 0;
                ctrl.OnHitPlayer += (_, _) => hits++;
                Vector3 mark = player.transform.position;
                bool sawWarning = false;
                for (int frame = 0; frame < 44; frame++)
                {
                    ctrl.StepBoss(0.05f, frame * 0.05f);
                    if (ctrl.PunchTime < beat.Impact) Assert.Zero(hits);
                    if (!ctrl.TryQueryPerfectDodgeWindow(player.transform.position, 5f, out var threat)) continue;
                    Assert.IsTrue(threat.RequiresDisplacement);
                    Assert.Less(Vector3.Distance(mark, threat.ThreatWorldPos), 0.01f);
                    Assert.GreaterOrEqual(ctrl.PunchTime, beat.DodgeStart);
                    sawWarning = true;
                    if (leave) player.transform.position += Vector3.right * 2f;
                    if (dodge) ctrl.NotifyAttackDodged(threat.AttackId);
                    if (leave || dodge) Assert.IsFalse(ctrl.TryQueryPerfectDodgeWindow(player.transform.position, 5f, out _));
                }
                Assert.IsTrue(sawWarning);
                Assert.AreEqual(expectedHits, hits);
                Assert.AreEqual(leave ? "MISS" : dodge ? "PERFECT DODGE" : "HIT", ctrl.Outcome);
            }
            finally
            {
                Object.DestroyImmediate(boss);
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void RegentRig_StompLiftsOneFootAndSweepsProduceRealHandLag()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ColossusBossSetupTool.BossPrefabPath);
            var cfg = UnityEditor.AssetDatabase.LoadAssetAtPath<ColossusBossConfig>(ColossusBossSetupTool.BossConfigPath);
            Assert.IsNotNull(cfg.spikeStone);
            Assert.IsNotNull(cfg.fissureGlow);
            var boss = Object.Instantiate(prefab);
            try
            {
                var rig = new ColossusBossAnimator();
                rig.Bind(boss.transform);
                var feet = boss.GetComponentsInChildren<Transform>();
                var support = System.Array.Find(feet, bone => bone.name.EndsWith("RightFoot"));
                var stomp = new RegentStrike(RegentAttack.RiftStomp, cfg, false);
                rig.ApplyStrike(stomp, stomp.Windup, 0f, 1.8f, 1f, 0.016f, 0f, 0f);
                Vector3 planted = support.position;
                float raised = rig.StompFoot.position.y;
                rig.ApplyStrike(stomp, stomp.ReleaseEnd, 0f, 1.8f, 1f, 0.016f, 0f, 0f);
                Assert.Less(Vector3.Distance(planted, support.position), 0.001f);
                Assert.Greater(raised - rig.StompFoot.position.y, 0.24f);

                var smear = boss.GetComponent<StylizedSkinnedSmear>();
                smear.BindSkeleton();
                Assert.IsTrue(smear.IsBound);
                foreach (var kind in new[] { RegentAttack.HighSweep, RegentAttack.ReturnSweep })
                {
                    var beat = new RegentStrike(kind, cfg, false);
                    rig.ApplyStrike(beat, beat.Windup, 0f, 1.8f, 1f, 0.016f, 0f, 0f);
                    smear.ResetSmear();
                    for (int i = 1; i <= 5; i++)
                    {
                        float t = beat.Windup + beat.Swing * i / 10f;
                        rig.ApplyStrike(beat, t, t, 1.8f, 1f, beat.Swing / 10f, 0f, 0f);
                        smear.StepLag(beat.Swing / 10f, cfg.smearLagWeight, beat.Smear(t),
                            beat.Left ? SmearArmSide.Left : SmearArmSide.Right);
                    }
                    Assert.Greater(smear.LagDistance, 0.15f);
                    smear.ResetSmear();
                    Assert.Zero(smear.LagDistance);
                }
            }
            finally { Object.DestroyImmediate(boss); }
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
                playerGo.transform.position = new Vector3(0f, 0f, 1.85f); // inside melee reach

                ColossusBossController ctrl = bossGo.AddComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);

                // Inject playerTarget via serialized field
                UnityEditor.SerializedObject so = new(ctrl);
                so.FindProperty("playerTarget").objectReferenceValue = playerGo.transform;
                so.ApplyModifiedPropertiesWithoutUndo();

                // Step 1: initiates combo from Idle
                ctrl.StepBoss(0.02f, 0.02f);
                Assert.AreEqual(ColossusBossState.Punch, ctrl.ActiveState);

                // Advance just past the release.
                for (int i = 0; i < 24; i++) ctrl.StepBoss(0.02f, 0.04f + i * 0.02f);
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

        [Test]
        public void BossController_GiantScale_PlantsFeetDuringAttackAndTurnsHeavilyLikeEldenRingGiant()
        {
            GameObject bossGo = new("TestGiantBoss");
            GameObject playerGo = new("TestPlayer");
            ColossusBossConfig cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();
            try
            {
                GameObject hips = new("Hips");
                hips.transform.SetParent(bossGo.transform, false);

                // Match MovementGym giant scale (1.95x)
                bossGo.transform.localScale = Vector3.one * 1.95f;
                bossGo.transform.position = Vector3.zero;
                bossGo.transform.rotation = Quaternion.identity; // facing +Z

                // Player starts BEHIND the giant (-Z) inside giant melee distance (3.0m)
                playerGo.transform.position = new Vector3(0f, 0f, -3.0f);

                ColossusBossController ctrl = bossGo.AddComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);
                UnityEditor.SerializedObject so = new(ctrl);
                so.FindProperty("playerTarget").objectReferenceValue = playerGo.transform;
                so.ApplyModifiedPropertiesWithoutUndo();

                // 1. Player behind giant -> must NOT immediately start Punch; must pivot heavily in place at capped giant angular speed
                for (int i = 0; i < 15; i++) ctrl.StepBoss(0.02f, i * 0.02f); // 0.30s
                Assert.AreEqual(ColossusBossState.Idle, ctrl.ActiveState, "Giant must pivot toward flanking player before swinging.");
                float turnedIn300ms = Mathf.Abs(Mathf.DeltaAngle(0f, ctrl.CurrentYawDeg));
                Assert.Greater(turnedIn300ms, 3f, "Giant must actively pivot toward player behind it.");
                Assert.Less(turnedIn300ms, 28f, "Giant rotation must feel heavy/capped rather than snapping instantly.");

                // 2. Place player directly in front (+Z) at 3.26m (inside 1.95x scaled attackRange ~3.29m) -> starts planted combo
                playerGo.transform.position = new Vector3(0f, 0f, 3.26f);
                for (int i = 0; i < 40 && ctrl.ActiveState != ColossusBossState.Punch; i++)
                {
                    ctrl.StepBoss(0.02f, 0.40f + i * 0.02f);
                }
                Assert.AreEqual(ColossusBossState.Punch, ctrl.ActiveState, "Giant at 1.95x scale must attack inside scaled claw reach (3.26m).");

                Vector3 plantedPos = bossGo.transform.position;
                // The first committed swing stays planted even if the target retreats.
                playerGo.transform.position = new Vector3(4.5f, 0f, 4.0f);
                for (int i = 0; i < 45; i++)
                {
                    ctrl.StepBoss(0.02f, 1.20f + i * 0.02f);
                }
                Vector2 flatDrift = new(bossGo.transform.position.x - plantedPos.x, bossGo.transform.position.z - plantedPos.z);
                Assert.Less(flatDrift.magnitude, 0.01f, "Giant boss must keep its feet planted with zero horizontal sliding while attacking.");
            }
            finally
            {
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(cfg);
            }
        }
    }
}
