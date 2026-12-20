using EtherealStar.Boss.Editor;
using NUnit.Framework;
using EtherealStar.Vfx;
using UnityEngine;
using EtherealStar.Combat;

namespace EtherealStar.Boss.Tests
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

        [Test]
        public void ColossusBoss_ImpactRecoilAndPushback_RespectsArmorMassAndPreservesAI()
        {
            GameObject bossGo = new("ColossusBoss_RecoilTest");
            GameObject spineGo = new("mixamorig:Spine1");
            GameObject headGo = new("mixamorig:Head");
            GameObject hipsGo = new("mixamorig:Hips");
            GameObject playerGo = new("Player_RecoilTest");
            ColossusBossConfig cfg = ScriptableObject.CreateInstance<ColossusBossConfig>();

            try
            {
                hipsGo.transform.SetParent(bossGo.transform, false);
                spineGo.transform.SetParent(hipsGo.transform, false);
                headGo.transform.SetParent(spineGo.transform, false);

                cfg.allowAttackLungeMovement = false;
                cfg.impactPushbackDistance = 1.65f;
                cfg.impactPushbackDecay = 7.5f;
                cfg.idleArmorResistance = 0.18f;
                cfg.activeSwingArmorResistance = 0.62f;

                bossGo.transform.position = Vector3.zero;
                bossGo.transform.rotation = Quaternion.identity;
                playerGo.transform.position = new Vector3(0f, 0f, 2.2f);

                ColossusBossController ctrl = bossGo.AddComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);
                ctrl.Mode = ColossusBossMode.Idle;
                ctrl.StepBoss(0.02f, 0.02f);

                Quaternion spineIdleRot = spineGo.transform.localRotation;
                Quaternion headIdleRot = headGo.transform.localRotation;

                var punchHit = new EtherealStar.Combat.CombatImpactHit
                {
                    ContactWorldPos = new Vector3(0.25f, 1.5f, 0.7f),
                    SurfaceNormal = Vector3.forward,
                    ImpactDirection = Vector3.back,
                    AttackerWorldPos = new Vector3(0f, 1.2f, 2.2f),
                    ImpulseStrength = 1.1f,
                    HitstopSec = 0.072f
                };

                // 1. Idle hit: substantial pushback along force (-Z) + visible torso/head recoil + clean recovery
                var idleReport = ctrl.ReceiveCombatImpact(in punchHit);
                Assert.IsTrue(idleReport.Accepted);
                float maxSpineDelta = 0f;
                float maxHeadDelta = 0f;
                for (int i = 0; i < 40; i++)
                {
                    ctrl.StepBoss(1f / 60f, 0.04f + i * (1f / 60f));
                    maxSpineDelta = Mathf.Max(maxSpineDelta, Quaternion.Angle(spineIdleRot, spineGo.transform.localRotation));
                    maxHeadDelta = Mathf.Max(maxHeadDelta, Quaternion.Angle(headIdleRot, headGo.transform.localRotation));
                }
                float idleDisp = -bossGo.transform.position.z;
                Assert.Greater(idleDisp, 0.55f, $"Idle boss hit must produce noticeable grounded pushback (got {idleDisp:F2}m).");
                Assert.Greater(maxSpineDelta, 6.0f, "Boss torso must visibly recoil on punch contact.");
                Assert.Greater(maxHeadDelta, 10.0f, "Boss head must visibly whip backward on punch contact.");

                for (int i = 0; i < 120; i++)
                {
                    ctrl.StepBoss(1f / 60f, 1.0f + i * (1f / 60f));
                }
                Assert.Less(ctrl.CurrentRecoilIntensity01, 0.08f, "Boss recoil must recover naturally back to idle.");

                // 2. Active committed swing hit (past strike.Commit): hyper-armor cuts pushback, preserves strong recoil, and keeps AI in Punch!
                bossGo.transform.position = Vector3.zero;
                ctrl.Mode = ColossusBossMode.Punch;
                for (int i = 0; i < 35 && !ctrl.IsTargetLockedInSwing; i++)
                {
                    ctrl.StepBoss(0.02f, 3.0f + i * 0.02f);
                }
                Assert.AreEqual(ColossusBossState.Punch, ctrl.ActiveState);
                Assert.IsTrue(ctrl.IsTargetLockedInSwing, "Boss must reach committed active swing before hyper-armor hit.");
                Vector3 swingStartPos = bossGo.transform.position;

                var swingReport = ctrl.ReceiveCombatImpact(in punchHit);
                Assert.IsTrue(swingReport.Accepted);
                Assert.Greater(swingReport.Resistance01, idleReport.Resistance01, "Active swing must carry higher hyper-armor resistance.");
                Assert.GreaterOrEqual(swingReport.RecoilWeight01, 0.50f, "Boss resistance must not eliminate visible upper-body recoil.");

                for (int i = 0; i < 20; i++)
                {
                    ctrl.StepBoss(1f / 60f, 3.80f + i * (1f / 60f));
                }
                float swingDisp = swingStartPos.z - bossGo.transform.position.z;
                Assert.Less(swingDisp, idleDisp * 0.70f, "Hyper-armor during active swing must resist bulk pushback.");
                Assert.AreEqual(ColossusBossState.Punch, ctrl.ActiveState, "Hit recoil must NOT break or cancel boss AI attack pattern.");
            }
            finally
            {
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void ColossusBoss_HeavySmashPunch_TriggersWeightyStaggerSampleIncreasedPushbackAndRecovers()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ColossusBossSetupTool.BossPrefabPath);
            var cfg = UnityEditor.AssetDatabase.LoadAssetAtPath<ColossusBossConfig>(ColossusBossSetupTool.BossConfigPath);
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(cfg);
            Assert.GreaterOrEqual(cfg.impactPushbackDistance, 7.0f, "DefaultColossusBossConfig must use Dragon-Ball-scale titan knockback.");
            Assert.LessOrEqual(cfg.impactPushbackDecay, 3.2f, "DefaultColossusBossConfig must sustain a long foot-scraping skid.");
            Assert.IsTrue(cfg.enableHeavyStagger);
            Assert.IsTrue(cfg.enableGroundSkidVfx);

            // Verify end-of-stagger pose blends cleanly back into Idle with zero snap
            var endStagger = ColossusBossAnimator.ComputeStaggerPose(1f, Vector3.back, 0.25f, 1.08f, 2.5f, 0f);
            var exactIdle = ColossusBossAnimator.ComputePose(ColossusBossState.Idle, 2.5f, 0f);
            Assert.Less(Vector3.Distance(endStagger.HipsPos, exactIdle.HipsPos), 1e-4f);
            Assert.Less(Vector3.Distance(endStagger.Spine1, exactIdle.Spine1), 1e-4f);
            Assert.Less(Vector3.Distance(endStagger.Head, exactIdle.Head), 1e-4f);
            Assert.Less(Vector3.Distance(endStagger.RightUpLeg, exactIdle.RightUpLeg), 1e-4f);

            // Verify Beat 1-3 skid-stagger choreography: torso arch, delayed head whip, low braced crouch & wide plowing legs
            var beat1 = ColossusBossAnimator.ComputeStaggerPose(0.11f, Vector3.back, 0.35f, 1.08f, 0f, 0.9f);
            var beat2Head = ColossusBossAnimator.ComputeStaggerPose(0.17f, Vector3.back, 0.35f, 1.08f, 0.1f, 0.85f);
            var beat2Skid = ColossusBossAnimator.ComputeStaggerPose(0.38f, Vector3.back, 0.35f, 1.08f, 0.4f, 0.70f);
            Assert.Less(beat1.Spine1.x, exactIdle.Spine1.x - 0.18f, "Beat 1 must arch torso visibly backward on frontal punch.");
            Assert.Less(beat2Head.Head.x, exactIdle.Head.x - 0.35f, "Delayed head follow-through must whip backward past torso peak.");
            Assert.Less(beat2Skid.HipsPos.y, exactIdle.HipsPos.y - 0.04f, "Beat 2 ground-skid brace must sink hips low to resist sliding.");
            Assert.Greater(beat2Skid.RightLeg.x, exactIdle.RightLeg.x + 0.35f, "Beat 2 rear catch leg must flex deeply into braced skid.");
            Assert.IsTrue(ColossusBossAnimator.IsStaggerStompFrame(0.52f, 0.56f));

            // Regression: sweep critical stagger timestamps (including sin(pi) boundaries) with live slide speed for zero NaNs
            float[] criticalNorms = { 0f, 0.11f, 0.25f, 0.42f, 0.54f, 0.74f, 0.88f, 0.92f, 0.99f, 1.0f };
            for (int i = 0; i < criticalNorms.Length; i++)
            {
                var p = ColossusBossAnimator.ComputeStaggerPose(criticalNorms[i], Vector3.back, 0.35f, 1.08f, i * 0.1f, 0.80f);
                Assert.IsTrue(float.IsFinite(p.HipsPos.x) && float.IsFinite(p.HipsPos.y) && float.IsFinite(p.HipsPos.z),
                    $"Stagger HipsPos produced NaN/Inf at u={criticalNorms[i]}");
                Assert.IsTrue(float.IsFinite(p.Hips.x) && float.IsFinite(p.Hips.y) && float.IsFinite(p.Hips.z),
                    $"Stagger Hips rot produced NaN/Inf at u={criticalNorms[i]}");
                Assert.IsTrue(float.IsFinite(p.RightUpLeg.x) && float.IsFinite(p.RightLeg.x) && float.IsFinite(p.RightFoot.x),
                    $"Stagger catch leg produced NaN/Inf at u={criticalNorms[i]}");
            }

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject bossGo = Object.Instantiate(prefab);
            GameObject playerGo = new("StaggerTestPlayer");
            try
            {
                floor.transform.localScale = new Vector3(40f, 1f, 40f);
                floor.transform.position = new Vector3(0f, -0.5f, -5f);
                bossGo.transform.localScale = Vector3.one * 1.95f;
                bossGo.transform.position = Vector3.zero;
                bossGo.transform.rotation = Quaternion.identity;
                playerGo.transform.position = new Vector3(0f, 0f, 3.0f);
                Physics.SyncTransforms();

                ColossusBossController ctrl = bossGo.GetComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);
                ctrl.Mode = ColossusBossMode.Idle;
                ctrl.StepBoss(0.02f, 0.02f);

                var nukePunch = new EtherealStar.Combat.CombatImpactHit
                {
                    ContactWorldPos = new Vector3(0.45f, 2.2f, 1.1f),
                    SurfaceNormal = Vector3.forward,
                    ImpactDirection = Vector3.back,
                    AttackerWorldPos = new Vector3(0f, 1.4f, 3.0f),
                    ImpulseStrength = 1.25f,
                    HitstopSec = 0.072f
                };

                var report = ctrl.ReceiveCombatImpact(in nukePunch);
                Assert.IsTrue(report.Accepted);
                Assert.IsTrue(ctrl.IsStaggered, "Heavy Nuke Punch outside committed active-swing hyper-armor must trigger ColossusBossState.Stagger.");
                Assert.AreEqual(ColossusBossState.Stagger, ctrl.ActiveState);

                // Step through knockback skid (t=0.00..1.10s), verifying continuous travel (no teleport!), ground gouges, and lifting rocks
                float maxSingleStep = 0f;
                Vector3 prevPos = bossGo.transform.position;
                float dispAtScreenImpactClear = 0f;
                for (int i = 0; i < 66; i++)
                {
                    ctrl.StepBoss(1f / 60f, 0.04f + i * (1f / 60f));
                    float stepDist = Vector3.Distance(prevPos, bossGo.transform.position);
                    maxSingleStep = Mathf.Max(maxSingleStep, stepDist);
                    prevPos = bossGo.transform.position;
                    if (i == 6) dispAtScreenImpactClear = -bossGo.transform.position.z;
                }
                float dispAfterSkid = -bossGo.transform.position.z;

                Assert.Less(maxSingleStep, 0.55f, "Boss knockback must travel continuously through space, never teleporting.");
                Assert.Greater(dispAfterSkid - dispAtScreenImpactClear, 3.5f,
                    $"Titan pushback must visibly continue skidding far backward after Screen Impact clears (t0.12={dispAtScreenImpactClear:F2}m -> t1.10={dispAfterSkid:F2}m).");
                Assert.Greater(dispAfterSkid, 5.0f,
                    $"Giant boss total knockback on Nuke Punch must be dramatically stronger (got {dispAfterSkid:F2}m).");
                Assert.IsTrue(ctrl.IsStaggered, "Boss must remain in weighty stagger struggle during recovery rather than snapping back immediately.");

                Assert.IsNotNull(ctrl.GroundSkidVfx, "HeavyGroundSkidVfx must activate during knockback skid.");
                Assert.AreEqual(1, ctrl.GroundSkidVfx.ActiveGougeStripCount,
                    "Heavy knockback skid must carve ONE unified continuous ground crater/furrow rather than separate per-foot trails.");
                Assert.GreaterOrEqual(ctrl.GroundSkidVfx.ActiveFurrowMaxWidth, 2.0f,
                    $"Unified giant boss furrow width must span the boss's full plowing stance (got {ctrl.GroundSkidVfx.ActiveFurrowMaxWidth:F2}m).");
                Assert.IsTrue(ctrl.GroundSkidVfx.ActiveFurrowHasBothSideLiftedCubes,
                    "Continuous ground crater must generate lifted 3D ground cube models along BOTH left and right sides.");
                Assert.GreaterOrEqual(ctrl.GroundSkidVfx.ActiveLeftSideCubeCount, 4,
                    "Left crater edge must generate multiple lifted ground cubes along the skid.");
                Assert.GreaterOrEqual(ctrl.GroundSkidVfx.ActiveRightSideCubeCount, 4,
                    "Right crater edge must generate multiple lifted ground cubes along the skid.");
                Assert.GreaterOrEqual(ctrl.GroundSkidVfx.ActiveFurrowMaxLiftedHeight, 0.35f,
                    $"Lifted ground cubes along both crater sides must visibly rise above floor level (got {ctrl.GroundSkidVfx.ActiveFurrowMaxLiftedHeight:F2}m).");
                Assert.GreaterOrEqual(ctrl.GroundSkidVfx.TotalGougePointsRecorded, 8,
                    "Continuous ground furrow must record an elongated trajectory across the skid.");
                Assert.GreaterOrEqual(ctrl.GroundSkidVfx.TotalRocksSpawned, 6,
                    "Plowing through the ground must displace and kick up lifting rocks/debris from the furrow.");
                Assert.Greater(ctrl.GroundSkidVfx.MaxRockElevationObserved, 0.20f,
                    "Displaced rocks must visibly lift upward off the terrain rather than staying flat.");

                // Finish full stagger recovery (~1.75s + margin) -> clean return to Idle
                for (int i = 0; i < 60; i++) ctrl.StepBoss(1f / 60f, 1.20f + i * (1f / 60f));
                Assert.IsFalse(ctrl.IsStaggered, "Boss must cleanly exit Stagger after staggerDuration.");
                Assert.AreEqual(ColossusBossState.Idle, ctrl.ActiveState);
                Assert.Less(ctrl.CurrentRecoilIntensity01, 0.08f, "Boss recoil intensity must settle cleanly after recovery.");
            }
            finally
            {
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(floor);
            }
        }

        [Test]
        public void ColossusBoss_HeavyStaggerOverride_InterruptsActiveSwingWithDecisiveFrame0Pose_ThenRecoversAI()
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(ColossusBossSetupTool.BossPrefabPath);
            var cfg = UnityEditor.AssetDatabase.LoadAssetAtPath<ColossusBossConfig>(ColossusBossSetupTool.BossConfigPath);
            Assert.IsNotNull(prefab);
            Assert.IsNotNull(cfg);
            Assert.IsNotNull(cfg.knockbackSmearPreset,
                "DefaultColossusBossConfig must reference the dedicated KnockbackSmear_SpikyStreak.asset preset.");
            Assert.AreEqual("KnockbackSmear_SpikyStreak", cfg.knockbackSmearPreset.name);
            Assert.IsTrue(cfg.allowHeavyStaggerInterruptDuringSwing,
                "DefaultColossusBossConfig must allow confirmed Nuke Punch heavy stagger to override active swings.");

            // Frame 0 of ComputeStaggerPose must already break decisively out of Idle (never upright idle on frame 0!)
            var frame0Stagger = ColossusBossAnimator.ComputeStaggerPose(0.0f, Vector3.back, 0.35f, 1.08f, 0f, 0.85f);
            var idlePose = ColossusBossAnimator.ComputePose(ColossusBossState.Idle, 0f, 0f);
            Assert.Less(frame0Stagger.Spine1.x, idlePose.Spine1.x - 0.14f,
                "Frame 0 of heavy stagger must immediately arch torso backward instead of starting in Idle.");

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            GameObject bossGo = Object.Instantiate(prefab);
            GameObject playerGo = new("OverrideTestPlayer");
            try
            {
                floor.transform.localScale = new Vector3(40f, 1f, 40f);
                floor.transform.position = new Vector3(0f, -0.5f, -5f);
                bossGo.transform.localScale = Vector3.one * 1.95f;
                bossGo.transform.position = Vector3.zero;
                bossGo.transform.rotation = Quaternion.identity;
                playerGo.transform.position = new Vector3(0f, 0f, 3.20f);
                Physics.SyncTransforms();

                ColossusBossController ctrl = bossGo.GetComponent<ColossusBossController>();
                ctrl.Configure(cfg, null, null);
                var so = new UnityEditor.SerializedObject(ctrl);
                so.FindProperty("playerTarget").objectReferenceValue = playerGo.transform;
                so.ApplyModifiedPropertiesWithoutUndo();

                Transform spineBone = System.Array.Find(bossGo.GetComponentsInChildren<Transform>(),
                    t => t.name.EndsWith("Spine1"));
                Assert.IsNotNull(spineBone);

                // Advance boss into a committed active swing (IsTargetLockedInSwing == true)
                for (int i = 0; i < 45 && !ctrl.IsTargetLockedInSwing; i++)
                {
                    ctrl.StepBoss(0.02f, i * 0.02f);
                }
                Assert.AreEqual(ColossusBossState.Punch, ctrl.ActiveState);
                Assert.IsTrue(ctrl.IsTargetLockedInSwing, "Boss must be mid-committed active swing before override test.");
                Quaternion preHitSpineRot = spineBone.localRotation;

                // Confirmed Nuke Punch with ForceHeavyStaggerOverride = true must interrupt active swing decisively
                var nukeOverrideHit = new EtherealStar.Combat.CombatImpactHit
                {
                    ContactWorldPos = new Vector3(0.35f, 2.2f, 1.2f),
                    SurfaceNormal = Vector3.forward,
                    ImpactDirection = Vector3.back,
                    AttackerWorldPos = new Vector3(0f, 1.4f, 3.1f),
                    ImpulseStrength = 1.22f,
                    HitstopSec = 0.072f,
                    ForceHeavyStaggerOverride = true,
                };

                var report = ctrl.ReceiveCombatImpact(in nukeOverrideHit);
                Assert.IsTrue(report.Accepted);
                Assert.IsTrue(ctrl.IsStaggered, "Confirmed Nuke Punch must override active boss swing into heavy stagger.");
                Assert.IsFalse(ctrl.IsAttacking, "Active boss attack must be cleanly interrupted on heavy stagger override.");
                Assert.AreEqual(ColossusBossState.Stagger, ctrl.ActiveState);
                Assert.Greater(Quaternion.Angle(preHitSpineRot, spineBone.localRotation), 10.0f,
                    "Boss skeleton must immediately snap out of its swing pose on frame 0 rather than blending lazily.");
                Assert.GreaterOrEqual(ctrl.TotalKnockbackSmearTriggers, 1,
                    "Heavy boss knockback must trigger the hand-smear-adapted GPU Bezier knockback smear.");
                Assert.IsNotNull(ctrl.KnockbackSmearVfx);
                Assert.IsTrue(ctrl.KnockbackSmearVfx.IsBound, "KnockbackSmearVfx must bind cleanly to the Boss SkinnedMeshRenderer.");
                Assert.IsTrue(ctrl.KnockbackSmearVfx.HasBoneMatrixTextures, "KnockbackSmearVfx must allocate Curr/Mid/Lag 4x80 GPU bone textures.");

                // Pure velocity responsiveness & bone-region weight checks
                Assert.Greater(KnockbackSmearVfx.ClassifyKnockbackBoneWeight("RightShoulder"),
                    KnockbackSmearVfx.ClassifyKnockbackBoneWeight("RightFoot"),
                    "Upper silhouette bones must smear farther than scraping feet.");
                Assert.Greater(KnockbackSmearVfx.EvaluateVelocityStrength(16f, 2.0f, 16.5f),
                    KnockbackSmearVfx.EvaluateVelocityStrength(5f, 2.0f, 16.5f),
                    "Knockback smear must be strongest during initial launch and taper smoothly as velocity drops.");
                Assert.AreEqual(0f, KnockbackSmearVfx.EvaluateVelocityStrength(0.4f, 2.0f, 16.5f), 1e-5f,
                    "Knockback smear must reach zero cleanly at rest.");

                // Step through stagger skid & recovery -> verify stepped sakuga jitter advances,
                // strong early launch spikes & directional motion blur erupt, then taper & clear cleanly as momentum fades!
                KnockbackSmearSettings resolvedPreset = cfg.ResolveKnockbackSmearSettings();
                Assert.IsTrue(resolvedPreset.MotionBlurEnabled,
                    "Dedicated Boss knockback preset must enable directional motion blur by default.");
                Assert.Greater(resolvedPreset.MotionBlurSpan, 0.5f,
                    "Directional motion blur span must be wide enough to read cleanly during knockback.");

                float initSteppedSeed = ctrl.KnockbackSmearVfx.CurrentSteppedSeed;
                float earlyPeakStretch = 0f;
                float earlyPeakLag = 0f;
                float earlyPeakBlurSpan = 0f;
                float earlyPeakBlurIntensity = 0f;
                float lateSlideStretch = 0f;
                float lateSlideBlurSpan = 0f;
                bool sawSteppedSeedAdvance = false;
                for (int i = 0; i < 120; i++)
                {
                    ctrl.StepBoss(1f / 60f, 1.0f + i * (1f / 60f));
                    if (i >= 6 && i <= 18)
                    {
                        earlyPeakStretch = Mathf.Max(earlyPeakStretch, ctrl.KnockbackSmearVfx.CurrentStretchValue);
                        earlyPeakLag = Mathf.Max(earlyPeakLag, ctrl.KnockbackSmearVfx.CurrentMaxLagDistance);
                        earlyPeakBlurSpan = Mathf.Max(earlyPeakBlurSpan, ctrl.KnockbackSmearVfx.CurrentMotionBlurSpan);
                        earlyPeakBlurIntensity = Mathf.Max(earlyPeakBlurIntensity, ctrl.KnockbackSmearVfx.CurrentMotionBlurIntensity);
                        if (ctrl.KnockbackSmearVfx.CurrentSteppedSeed > initSteppedSeed + 0.5f) sawSteppedSeedAdvance = true;
                    }
                    else if (i >= 45 && i <= 55)
                    {
                        lateSlideStretch = Mathf.Max(lateSlideStretch, ctrl.KnockbackSmearVfx.CurrentStretchValue);
                        lateSlideBlurSpan = Mathf.Max(lateSlideBlurSpan, ctrl.KnockbackSmearVfx.CurrentMotionBlurSpan);
                    }
                }
                Assert.IsTrue(sawSteppedSeedAdvance,
                    "Spiky knockback smear must advance its stepped ~22fps sakuga seed so spikes crackle instead of gliding smoothly.");
                Assert.Greater(earlyPeakStretch, 0.55f,
                    "Spiky smear stretch must surge strongly during initial launch & early knockback flight.");
                Assert.Greater(earlyPeakLag, 1.05f,
                    "Per-bone world-space Bezier lag wake must visibly trail behind the launched Boss.");
                Assert.Greater(earlyPeakBlurSpan, 0.70f,
                    "Directional knockback motion blur span must surge strongly toward the knockback origin on launch release.");
                Assert.Greater(earlyPeakBlurIntensity, 0.45f,
                    "Directional knockback motion blur intensity must be clearly visible during peak knockback launch.");
                Assert.Less(lateSlideStretch, earlyPeakStretch * 0.65f,
                    "Knockback smear stretch must visibly taper as the Boss slows down.");
                Assert.Less(lateSlideBlurSpan, earlyPeakBlurSpan * 0.65f,
                    "Directional motion blur span must smoothly contract back to crisp Boss as knockback slows down.");
                Assert.IsFalse(ctrl.HasActiveKnockbackSmear, "Boss knockback smear must deactivate cleanly once knockback settles.");
                Assert.AreEqual(0f, ctrl.KnockbackSmearVfx.CurrentMotionBlurSpan, 1e-5f,
                    "Directional motion blur span must reset cleanly to 0 at rest.");
                Assert.AreEqual(0f, ctrl.KnockbackSmearVfx.CurrentMotionBlurIntensity, 1e-5f,
                    "Directional motion blur intensity must reset cleanly to 0 at rest.");
                Assert.Less(bossGo.transform.position.z, -4.0f,
                    "Interrupted heavy stagger must still deliver dramatic grounded knockback.");
                Assert.IsFalse(ctrl.IsStaggered, "Boss must exit stagger naturally once staggerDuration completes.");
                Assert.AreNotEqual(ColossusBossState.Stagger, ctrl.ActiveState);

                // Confirm boss AI remains alive and resumes pursuit/attacking toward player after recovery
                for (int i = 0; i < 45; i++)
                {
                    ctrl.StepBoss(1f / 60f, 3.2f + i * (1f / 60f));
                }
                Assert.IsTrue(ctrl.ActiveState == ColossusBossState.Run || ctrl.ActiveState == ColossusBossState.Punch,
                    $"Boss AI must naturally resume active combat after stagger recovery (got {ctrl.ActiveState}).");
            }
            finally
            {
                Object.DestroyImmediate(bossGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(floor);
            }
        }

        [Test]
        public void HeavyGroundSkidVfx_UnifiedContinuousFurrow_GeneratesBothSideLiftedGroundCubes_AndSinksCleanlyAfterFade()
        {
            GameObject actor = new("FurrowTestActor");
            GameObject leftFoot = new("LeftFoot");
            GameObject rightFoot = new("RightFoot");
            leftFoot.transform.SetParent(actor.transform, false);
            rightFoot.transform.SetParent(actor.transform, false);
            leftFoot.transform.localPosition = new Vector3(-0.65f, 0.08f, 0.22f);
            rightFoot.transform.localPosition = new Vector3(0.65f, 0.08f, -0.22f);

            var vfx = new HeavyGroundSkidVfx();
            var settings = new HeavyGroundSkidSettings(
                enabled: true,
                minSpeed: 1.8f,
                markWidth: 1.55f,
                markHoldSec: 0.6f,
                markFadeSec: 0.5f,
                rockSpawnRate: 24f,
                rockSizeScale: 1.0f,
                rockLaunchSpeed: 6.0f,
                liftedCubeHeight: 0.34f);

            HeavyGroundSkidVfx.GroundSampleFunc flatGround = (Vector3 probe, float _, out Vector3 gPos, out Vector3 gNrm) =>
            {
                gPos = new Vector3(probe.x, 0f, probe.z);
                gNrm = Vector3.up;
                return true;
            };

            try
            {
                float dt = 1f / 60f;
                // Simulate 0.65s continuous heavy drag across ~5.5m
                for (int i = 0; i < 40; i++)
                {
                    float speed = Mathf.Lerp(14f, 2.5f, i / 39f);
                    Vector3 vel = Vector3.back * speed;
                    actor.transform.position += vel * dt;
                    vfx.StepAndRender(dt, actor.transform, leftFoot.transform, rightFoot.transform, vel, 1.95f, in settings, flatGround, null, 0);
                }

                Assert.AreEqual(1, vfx.ActiveGougeStripCount, "Continuous slide must emit exactly ONE unified ground crater/furrow.");
                Assert.GreaterOrEqual(vfx.TotalGougePointsRecorded, 10);
                Assert.GreaterOrEqual(vfx.ActiveFurrowMaxWidth, 2.2f);
                Assert.IsTrue(vfx.ActiveFurrowHasBothSideLiftedCubes, "Crater must spawn lifted ground cube models on BOTH left and right sides.");
                Assert.GreaterOrEqual(vfx.ActiveLeftSideCubeCount, 6);
                Assert.GreaterOrEqual(vfx.ActiveRightSideCubeCount, 6);
                Assert.GreaterOrEqual(vfx.ActiveFurrowMaxLiftedHeight, 0.35f);

                // Stop sliding -> spawns front braking rim cubes, seals furrow, holds, and sinks/clears cleanly to zero
                for (int i = 0; i < 160; i++)
                {
                    vfx.StepAndRender(dt, actor.transform, leftFoot.transform, rightFoot.transform, Vector3.zero, 1.95f, in settings, flatGround, null, 0);
                }

                Assert.AreEqual(0, vfx.ActiveGougeStripCount, "Sealed furrow strip must expire cleanly after hold + fade.");
                Assert.AreEqual(0, vfx.ActiveLiftedCubeCount, "Lifted ground cubes must sink and clear cleanly in sync with their parent crater.");
                Assert.AreEqual(0, vfx.ActiveRockCount, "Ballistic rocks must expire cleanly.");
                Assert.AreEqual(0, vfx.ActiveDustCount, "Skid dust wisps must expire cleanly.");
                Assert.IsFalse(vfx.HasActiveEffects);
            }
            finally
            {
                vfx.Dispose();
                Object.DestroyImmediate(actor);
            }
        }
    }
}
