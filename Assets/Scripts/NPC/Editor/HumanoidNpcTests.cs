using EtherealStar.CameraRig;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using EtherealStar.Npc;
using EtherealStar.Vfx;
using NUnit.Framework;
using UnityEngine;

namespace EtherealStar.Npc.Tests
{
    public sealed class HumanoidNpcTests
    {
        private static (GameObject npcGo, HumanoidNpcBrain brain, HumanoidNpcMotor motor, HumanoidNpcCombatExecutor exec, HumanoidNpcAnimationDriver anim, HumanoidNpcCombatConfig cfg) CreateTestNpc(Vector3 pos, Quaternion rot)
        {
            GameObject go = new("TestHumanoidNpc");
            go.transform.SetPositionAndRotation(pos, rot);

            HumanoidNpcCombatConfig cfg = HumanoidNpcCombatConfig.CreateRuntimeDefault();
            // Disable layer raycast dependency in empty EditMode test scenes
            cfg.locomotion.groundLayers = 0;

            HumanoidNpcMotor motor = go.AddComponent<HumanoidNpcMotor>();
            HumanoidNpcAnimationDriver anim = go.AddComponent<HumanoidNpcAnimationDriver>();
            HumanoidNpcCombatExecutor exec = go.AddComponent<HumanoidNpcCombatExecutor>();
            HumanoidNpcBrain brain = go.AddComponent<HumanoidNpcBrain>();

            brain.Configure(cfg, motor, exec, anim);
            brain.EnsureInitialized();
            return (go, brain, motor, exec, anim, cfg);
        }

        [Test]
        public void Npc_ApproachesTarget_MaintainsCombatBand_AndSyncsAnimationToRealizedVelocity()
        {
            var (npcGo, brain, motor, _, anim, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            GameObject player = new("TestPlayer");
            player.transform.position = new Vector3(0f, 0f, 10.5f);

            try
            {
                brain.SetTarget(player.transform);

                // Step ~0.6s: NPC must enter Approach, move forward under MotorDriven authority, and drive MoveZ > 0
                for (int i = 0; i < 36; i++) brain.StepNpc(1f / 60f);

                Assert.AreEqual(NpcAiState.Approach, brain.AiState);
                Assert.AreEqual(NpcMovementAuthority.MotorDriven, motor.Authority);
                Assert.Greater(npcGo.transform.position.z, 1.5f, "NPC must advance toward distant player.");
                Assert.LessOrEqual(motor.PlanarSpeed, cfg.locomotion.sprintSpeed + 0.15f, "Motor speed must not exceed configured sprint cap.");
                Assert.Greater(anim.SmoothedMoveZ, 0.55f, "Forward locomotion blend must match realized forward travel (no sliding).");

                // Continue stepping until inside preferred combat distance band
                bool enteredCombatSpacing = false;
                for (int i = 0; i < 220; i++)
                {
                    brain.StepNpc(1f / 60f);
                    float dist = Vector3.Distance(npcGo.transform.position, player.transform.position);
                    Assert.GreaterOrEqual(dist, cfg.locomotion.personalSpaceRadius - 0.05f, "NPC must never clip inside player personal space.");
                    if (brain.AiState == NpcAiState.CombatSpacing)
                    {
                        enteredCombatSpacing = true;
                        break;
                    }
                }

                Assert.IsTrue(enteredCombatSpacing, "NPC must transition from Approach to deliberate CombatSpacing.");
                float spacingDist = Vector3.Distance(npcGo.transform.position, player.transform.position);
                Assert.LessOrEqual(spacingDist, cfg.locomotion.preferredMaxDistance + 0.6f);
                Assert.GreaterOrEqual(spacingDist, cfg.locomotion.personalSpaceRadius - 0.05f);
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Npc_TurnsNaturallyTowardOffAngleTarget_UsingTurnInPlace()
        {
            var (npcGo, brain, motor, _, _, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            GameObject player = new("TestPlayer");
            // Target placed 115 degrees to the right-rear inside preferred combat range
            player.transform.position = new Vector3(2.8f, 0f, -1.4f);

            try
            {
                brain.SetTarget(player.transform);

                brain.StepNpc(1f / 60f);
                brain.StepNpc(1f / 60f);

                Assert.AreEqual(NpcAiState.TurnInPlace, brain.AiState, "Off-angle stationary NPC should enter TurnInPlace before attacking.");
                Assert.IsTrue(motor.IsTurningInPlace, "Motor must signal TurnInPlace state for Turn01_Left/Right animation.");
                Assert.AreEqual(1, motor.TurnInPlaceDirection, "Target to right-rear should trigger right turn.");

                for (int i = 0; i < 60; i++) brain.StepNpc(1f / 60f);

                Vector3 toTarget = (player.transform.position - npcGo.transform.position).normalized;
                float remainingAngle = Vector3.Angle(npcGo.transform.forward, toTarget);
                Assert.Less(remainingAngle, 15f, "NPC must turn smoothly to face target.");
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Npc_ExecutesAnimeInwardSlash_WithPhases_SquashStretchBounds_ControlledLunge_AndPerfectDodgeWindow()
        {
            var (npcGo, brain, motor, exec, anim, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            GameObject player = new("TestPlayer");
            player.transform.position = new Vector3(0f, 0f, 2.8f);

            try
            {
                brain.SetTarget(player.transform);

                NpcAttackDefinition slash = cfg.attacks.Find(a => a.attackId == "AnimeInwardSlash");
                Assert.IsNotNull(slash, "Default config must include the flagship AnimeInwardSlash definition.");
                Assert.IsTrue(slash.enableAnimeSquashStretch);

                Assert.IsTrue(exec.TryStartAttack(slash, player.transform));
                Assert.AreEqual(NpcCombatPhase.Anticipation, exec.Phase);

                bool sawDodgeWindow = false;
                bool sawActivePhase = false;
                bool sawRecoveryPhase = false;
                bool sawWindupSquash = false;
                bool sawWindupTremble = false;
                bool sawSwingStretch = false;

                for (int i = 0; i < 110; i++)
                {
                    brain.StepNpc(1f / 60f);

                    Vector3 bodyScale = anim.CurrentAnimeBodyScaleMultiplier;
                    float armStretch = anim.CurrentAnimeArmStretchMultiplier;
                    Assert.GreaterOrEqual(bodyScale.y, 0.90f - 0.001f, "Solid-bodied squash must respect >= 0.90 guardrail.");
                    Assert.LessOrEqual(bodyScale.y, 1.08f + 0.001f, "Solid-bodied stretch must respect <= 1.08 guardrail.");
                    Assert.LessOrEqual(armStretch, 1.13f + 0.001f, "Arm whip stretch must respect <= 1.13 guardrail.");

                    if (exec.Phase == NpcCombatPhase.Anticipation && bodyScale.y <= 0.95f) sawWindupSquash = true;
                    if (exec.Phase == NpcCombatPhase.Anticipation && anim.CurrentAnimeWindupTrembleEuler.sqrMagnitude > 0.02f) sawWindupTremble = true;
                    if (exec.Phase == NpcCombatPhase.Active)
                    {
                        sawActivePhase = true;
                        if (armStretch >= 1.04f) sawSwingStretch = true;
                        Assert.AreEqual(NpcMovementAuthority.ActionDriven, motor.Authority);
                    }

                    if (!sawDodgeWindow && brain.TryQueryPerfectDodgeWindow(player.transform.position, 12f, out _))
                    {
                        sawDodgeWindow = true;
                    }
                    if (exec.Phase == NpcCombatPhase.Recovery) sawRecoveryPhase = true;
                    if (!exec.IsBusy && sawRecoveryPhase) break;
                }

                // One extra settle tick to verify Squash & Stretch resets cleanly to 1.0
                brain.StepNpc(1f / 60f);

                Assert.IsTrue(sawDodgeWindow, "AnimeInwardSlash must open an IDodgeableThreat Perfect Dodge window.");
                Assert.IsTrue(sawWindupSquash, "Coiled wind-up must apply solid-bodied squash compression.");
                Assert.IsTrue(sawWindupTremble, "Coiled wind-up hold must apply subtle high-tension micro-tremble.");
                Assert.IsTrue(sawSwingStretch, "Hard swing must apply bounded anime arm stretch.");
                Assert.IsTrue(sawActivePhase, "Attack must pass through Active swing phase.");
                Assert.IsTrue(sawRecoveryPhase, "Attack must pass through punishable Recovery phase.");
                Assert.IsFalse(exec.IsBusy, "Attack must return cleanly to idle/spacing after Recovery.");
                Assert.AreEqual(1f, anim.CurrentAnimeBodyScaleMultiplier.y, 0.001f, "Body scale must reset to 1.0 after attack.");
                Assert.AreEqual(1f, anim.CurrentAnimeArmStretchMultiplier, 0.001f, "Arm stretch must reset to 1.0 after attack.");
                Assert.Greater(npcGo.transform.position.z, 0.8f, "Controlled attack displacement curve must advance NPC forward during lunge.");
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Npc_HeavyImpact_InterruptsActiveAttack_StaggersDisplacesAndRecoversCleanly()
        {
            var (npcGo, brain, motor, exec, _, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            GameObject player = new("TestPlayer");
            player.transform.position = new Vector3(0f, 0f, 2.3f);

            try
            {
                brain.SetTarget(player.transform);

                // Start a melee swing first so we verify heavy hits cleanly interrupt it
                Assert.IsTrue(exec.TryStartAttack(cfg.attacks[0], player.transform));
                brain.StepNpc(1f / 60f);
                Assert.AreEqual(NpcCombatPhase.Anticipation, exec.Phase);

                var heavyHit = new CombatImpactHit
                {
                    ContactWorldPos = new Vector3(0f, 1.2f, 0.3f),
                    SurfaceNormal = Vector3.forward,
                    ImpactDirection = Vector3.back,
                    AttackerWorldPos = player.transform.position,
                    AttackerRoot = player.transform,
                    ImpulseStrength = 1.25f,
                    HitstopSec = 0.072f,
                    ForceHeavyStaggerOverride = true
                };

                CombatImpactReactionReport report = brain.ReceiveCombatImpact(in heavyHit);
                Assert.IsTrue(report.Accepted);
                Assert.Greater(report.AppliedPushbackSpeed, 4.0f);
                Assert.AreEqual(NpcCombatPhase.HeavyStagger, exec.Phase, "Heavy strike must decisively interrupt attack into HeavyStagger.");
                Assert.AreEqual(NpcAiState.Staggered, brain.AiState);
                Assert.AreEqual(NpcMovementAuthority.ImpactKnockback, motor.Authority);

                // Verify camera combat snapshot reflects Recovering during stagger
                Assert.IsTrue(brain.TryGetCameraCombatSnapshot(player.transform.position, out CameraCombatActorSnapshot snap));
                Assert.AreEqual(CameraEnemyAwareness.Recovering, snap.Awareness);

                // Step knockback + stagger duration
                for (int i = 0; i < 45; i++) brain.StepNpc(1f / 60f);
                Assert.Less(npcGo.transform.position.z, -1.2f, "Heavy impact must physically slide NPC backward.");

                // Step recovery to completion
                for (int i = 0; i < 120; i++) brain.StepNpc(1f / 60f);
                Assert.IsFalse(exec.IsStaggered, "NPC must recover cleanly from HeavyStagger back into active combat.");
                Assert.Less(brain.CurrentRecoilIntensity01, 0.12f, "Recoil spring must settle cleanly after recovery.");
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Npc_MultiHitAndSpecialAttackFixtures_ExposeDistinctPerHitDodgeWindows()
        {
            var (npcGo, brain, _, exec, _, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            GameObject player = new("TestPlayer");
            player.transform.position = new Vector3(0f, 0f, 2.8f);

            try
            {
                brain.SetTarget(player.transform);

                // 1. Verify multi-hit attack definitions emit distinct dodgeable AttackIds per window
                var multiHitFixture = new NpcAttackDefinition
                {
                    attackId = "TestMultiHitFlurry",
                    handlingStyle = NpcWeaponHandlingStyle.DualWield,
                    anticipationSec = 0.25f,
                    activeSec = 1.05f,
                    recoverySec = 0.40f,
                    hitWindows = new System.Collections.Generic.List<NpcHitWindow>
                    {
                        new() { startNorm01 = 0.15f, endNorm01 = 0.24f, dodgeLeadNorm01 = 0.12f, hitHand = NpcHitHand.LeftHand },
                        new() { startNorm01 = 0.36f, endNorm01 = 0.45f, dodgeLeadNorm01 = 0.11f, hitHand = NpcHitHand.RightHand },
                        new() { startNorm01 = 0.65f, endNorm01 = 0.76f, dodgeLeadNorm01 = 0.14f, hitHand = NpcHitHand.BothHands }
                    }
                };

                Assert.IsTrue(exec.TryStartAttack(multiHitFixture, player.transform));
                var seenIds = new System.Collections.Generic.HashSet<int>();
                for (int i = 0; i < 130; i++)
                {
                    brain.StepNpc(1f / 60f);
                    if (brain.TryQueryPerfectDodgeWindow(player.transform.position, 10f, out DodgeThreatInfo threat))
                    {
                        seenIds.Add(threat.AttackId);
                        brain.NotifyAttackDodged(threat.AttackId);
                    }
                    if (!exec.IsBusy) break;
                }
                Assert.AreEqual(3, seenIds.Count, "3-beat multi-hit definition must expose 3 distinct per-hit Perfect Dodge windows.");

                // 2. Verify special displacement-dodge multi-window attack fixture
                var specialFixture = new NpcAttackDefinition
                {
                    attackId = "TestSpecialSpin",
                    handlingStyle = NpcWeaponHandlingStyle.TwoHanded,
                    isSpecialAbility = true,
                    useTwoHandedGripIk = true,
                    anticipationSec = 0.65f,
                    activeSec = 0.45f,
                    recoverySec = 0.60f,
                    hitWindows = new System.Collections.Generic.List<NpcHitWindow>
                    {
                        new() { startNorm01 = 0.38f, endNorm01 = 0.49f, dodgeLeadNorm01 = 0.16f, requiresDodgeDisplacement = true },
                        new() { startNorm01 = 0.52f, endNorm01 = 0.64f, dodgeLeadNorm01 = 0.12f, requiresDodgeDisplacement = true }
                    }
                };

                Assert.IsTrue(exec.TryStartAttack(specialFixture, player.transform));
                var spinIds = new System.Collections.Generic.HashSet<int>();
                bool allRequireDisplacement = true;
                for (int i = 0; i < 150; i++)
                {
                    brain.StepNpc(1f / 60f);
                    if (brain.TryQueryPerfectDodgeWindow(player.transform.position, 10f, out DodgeThreatInfo threat))
                    {
                        spinIds.Add(threat.AttackId);
                        if (!threat.RequiresDisplacement) allRequireDisplacement = false;
                        brain.NotifyAttackDodged(threat.AttackId);
                    }
                    if (!exec.IsBusy) break;
                }
                Assert.AreEqual(2, spinIds.Count, "2-window special attack fixture must expose 2 sweeping hit windows.");
                Assert.IsTrue(allRequireDisplacement, "Displacement-dodge special sweeps must flag RequiresDisplacement.");
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Npc_CollisionValidation_FailsClosedWithoutHitboxes_RejectsInvalidAndNearMiss_HitsActualHurtboxSurface()
        {
            var (npcGo, brain, _, exec, _, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);

            // Attach a real mock sword to the NPC so live BladeBase..BladeTip sweep forward along +Z
            GameObject hand = new("RightHand");
            hand.transform.SetParent(npcGo.transform, false);
            hand.transform.localPosition = new Vector3(0.18f, 1.08f, 0.35f);
            hand.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
            GameObject idx = new("RightHandIndex1"); idx.transform.SetParent(hand.transform, false); idx.transform.localPosition = new Vector3(0.03f, 0.08f, 0.01f);
            GameObject mid = new("RightHandMiddle1"); mid.transform.SetParent(hand.transform, false); mid.transform.localPosition = new Vector3(0.0f, 0.09f, 0.0f);
            GameObject pnk = new("RightHandPinky1"); pnk.transform.SetParent(hand.transform, false); pnk.transform.localPosition = new Vector3(-0.03f, 0.075f, 0.01f);
            GameObject thm = new("RightHandThumb1"); thm.transform.SetParent(hand.transform, false); thm.transform.localPosition = new Vector3(0.04f, 0.04f, 0.03f);

            GameObject swordPrefab = new("NpcTestSword");
            GameObject bBase = new("BladeBase"); bBase.transform.SetParent(swordPrefab.transform, false); bBase.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            GameObject bTip = new("BladeTip"); bTip.transform.SetParent(swordPrefab.transform, false); bTip.transform.localPosition = new Vector3(0f, 1.05f, 0f);

            HumanoidWeaponMount mount = npcGo.AddComponent<HumanoidWeaponMount>();
            mount.ResolveBonesAndSockets(forceRefresh: true);
            mount.Equip(WeaponHandSlot.RightHand, swordPrefab);

            SwordSlashVfx mainSlash = npcGo.AddComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitSlash = npcGo.AddComponent<HitConfirmedSlashVfx>();
            brain.Configure(cfg, brain.Motor, exec, brain.AnimationDriver);

            // Target 1: bare Transform with NO CharacterHitboxes and NO Collider -> MUST fail closed (no proximity phantom hit!)
            GameObject bareTarget = new("BareTargetNoCollider");
            bareTarget.transform.position = new Vector3(0.18f, 0f, 1.65f);

            // Target 2: Invulnerable / Dodging targets with real humanoid colliders -> MUST reject!
            GameObject invulnTarget = new("InvulnTarget");
            invulnTarget.transform.position = new Vector3(0.18f, 0f, 1.65f);
            CapsuleCollider invCol = invulnTarget.AddComponent<CapsuleCollider>();
            invCol.radius = 0.34f; invCol.height = 1.95f; invCol.center = new Vector3(0f, 0.975f, 0f);
            invulnTarget.AddComponent<CombatTargetEntity>().Configure(CombatFaction.Player, health: 100f, isInvulnerable: true);

            GameObject dodgingTarget = new("DodgingTarget");
            dodgingTarget.transform.position = new Vector3(0.18f, 0f, 1.65f);
            CapsuleCollider dodgeCol = dodgingTarget.AddComponent<CapsuleCollider>();
            dodgeCol.radius = 0.34f; dodgeCol.height = 1.95f; dodgeCol.center = new Vector3(0f, 0.975f, 0f);
            dodgingTarget.AddComponent<CombatTargetEntity>().Configure(CombatFaction.Player, health: 100f, isDodging: true);

            // Target 3: Real CharacterHitboxes 15-OBB hurtbox rig (Spine1->Neck chest OBB)
            GameObject hurtboxTarget = new("HurtboxPlayerTarget");
            hurtboxTarget.transform.position = new Vector3(0.18f, 0f, 1.85f);
            GameObject hips = new("Hips"); hips.transform.SetParent(hurtboxTarget.transform, false); hips.transform.localPosition = new Vector3(0f, 0.92f, 0f);
            GameObject spine1 = new("Spine1"); spine1.transform.SetParent(hips.transform, false); spine1.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            GameObject neck = new("Neck"); neck.transform.SetParent(spine1.transform, false); neck.transform.localPosition = new Vector3(0f, 0.42f, 0f);
            GameObject head = new("Head"); head.transform.SetParent(neck.transform, false); head.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            GameObject lf = new("LeftFoot"); lf.transform.SetParent(hurtboxTarget.transform, false); lf.transform.localPosition = new Vector3(-0.12f, 0.05f, 0f);
            GameObject rf = new("RightFoot"); rf.transform.SetParent(hurtboxTarget.transform, false); rf.transform.localPosition = new Vector3(0.12f, 0.05f, 0f);
            CharacterHitboxes hb = hurtboxTarget.AddComponent<CharacterHitboxes>();
            hb.RefreshNow();
            hurtboxTarget.AddComponent<CombatTargetEntity>().Configure(CombatFaction.Player, health: 100f);

            CombatHitResult confirmedHit = default;
            exec.OnHitConfirmed += r => confirmedHit = r;

            try
            {
                NpcAttackDefinition slash = cfg.attacks[0];
                Assert.IsFalse(exec.AllowDevProximityFallback, "Dev proximity fallback MUST be OFF by default.");
                Assert.IsFalse(exec.DebugCollisionVisualization, "Collision debug visualization MUST be OFF by default.");

                // 1. Bare target without hitboxes/colliders: fails closed!
                RunSingleNpcAttack(brain, exec, slash, bareTarget.transform, npcGo.transform);
                Assert.AreEqual(0, exec.TotalConfirmedHits, "Missing target hitboxes/colliders must fail closed.");
                Assert.AreEqual(0, hitSlash.TotalHitSlashesPlayed);
                Assert.AreEqual(1, mainSlash.TotalSlashesPlayed, "Main Swing Slash still plays independently.");

                // 2. Invulnerable target: zero confirmed hits, zero Hit Slash
                RunSingleNpcAttack(brain, exec, slash, invulnTarget.transform, npcGo.transform);
                Assert.AreEqual(0, exec.TotalConfirmedHits);
                Assert.AreEqual(0, hitSlash.TotalHitSlashesPlayed);

                // 3. Dodging target: zero confirmed hits, zero Hit Slash
                RunSingleNpcAttack(brain, exec, slash, dodgingTarget.transform, npcGo.transform);
                Assert.AreEqual(0, exec.TotalConfirmedHits);
                Assert.AreEqual(0, hitSlash.TotalHitSlashesPlayed);

                // 4. CharacterHitboxes near miss: disable windup auto-tracking so blade sweeps cleanly past the target's side
                //    (blade at x ~ 0.15, r = 0.105; target chest/head OBB at x = -0.35, halfWidth <= 0.18 -> ~0.21m air gap -> MUST MISS!)
                float savedTracking = slash.windupTurnTrackingDeg;
                slash.windupTurnTrackingDeg = 0f;
                hurtboxTarget.transform.position = new Vector3(-0.35f, 0f, 1.85f);
                RunSingleNpcAttack(brain, exec, slash, hurtboxTarget.transform, npcGo.transform);
                Assert.AreEqual(0, exec.TotalConfirmedHits, "Blade passing outside 15-OBB hurtboxes must NOT register a hit.");
                Assert.AreEqual(0, hitSlash.TotalHitSlashesPlayed);

                // 5. CharacterHitboxes genuine intersection: registers 1 confirmed hit with real OBB surface contact & normal!
                slash.windupTurnTrackingDeg = savedTracking;
                hurtboxTarget.transform.position = new Vector3(0.18f, 0f, 1.85f);
                RunSingleNpcAttack(brain, exec, slash, hurtboxTarget.transform, npcGo.transform);
                Assert.AreEqual(1, exec.TotalConfirmedHits, "Genuine blade intersection with CharacterHitboxes must confirm hit.");
                Assert.AreEqual(1, hitSlash.TotalHitSlashesPlayed, "Hit-Confirmed Slash must fire once on genuine hurtbox hit.");
                Assert.IsTrue(confirmedHit.Accepted);
                Assert.Greater(confirmedHit.HitNormal.sqrMagnitude, 0.9f);
                // Contact point must be near the hurtbox OBB chest/hips surface (within 0.35m of target XZ), NOT at attacker origin!
                Vector2 hitDeltaXZ = new(confirmedHit.HitPoint.x - hurtboxTarget.transform.position.x, confirmedHit.HitPoint.z - hurtboxTarget.transform.position.z);
                Assert.LessOrEqual(hitDeltaXZ.magnitude, 0.30f, "Hurtbox contact point must sit on the actual OBB surface.");
            }
            finally
            {
                Object.DestroyImmediate(bareTarget);
                Object.DestroyImmediate(invulnTarget);
                Object.DestroyImmediate(dodgingTarget);
                Object.DestroyImmediate(hurtboxTarget);
                Object.DestroyImmediate(swordPrefab);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        private static void RunSingleNpcAttack(
            HumanoidNpcBrain brain,
            HumanoidNpcCombatExecutor exec,
            NpcAttackDefinition slash,
            Transform target,
            Transform npcRoot)
        {
            for (int c = 0; c < 120; c++) exec.StepCombat(1f / 60f, target);
            npcRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            brain.SetTarget(target);
            Assert.IsTrue(exec.TryStartAttack(slash, target));
            for (int i = 0; i < 95; i++)
            {
                brain.StepNpc(1f / 60f);
                if (!exec.IsBusy) break;
            }
        }
    }
}
