using EtherealStar.CameraRig;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using EtherealStar.Npc;
using EtherealStar.Vfx;
using EtherealStar.Vfx.Editor;
using NUnit.Framework;
using UnityEditor;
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

                // Exercise the anime Squash & Stretch guardrail directly via CreateAnimeInwardSlashDefinition()
                // (disabled from active default roster in favor of dedicated 2H Odachi DoubleSpinSlash)
                NpcAttackDefinition slash = HumanoidNpcCombatConfig.CreateAnimeInwardSlashDefinition();
                Assert.IsNotNull(slash);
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
                NpcAttackDefinition slash = HumanoidNpcCombatConfig.CreateAnimeInwardSlashDefinition();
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

        [Test]
        public void Npc_ExecutesDoubleSpinSlash_WithTwoHitWindows_PerHitSlashVfx_TwoStageLunge_AndCleanRecovery()
        {
            var (npcGo, brain, motor, exec, anim, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            SwordSlashVfx slashVfx = npcGo.AddComponent<SwordSlashVfx>();
            exec.Configure(cfg, motor, anim, null, slashVfx, null);

            GameObject player = new("TestPlayer");
            player.transform.position = new Vector3(0f, 0f, 4.5f);

            try
            {
                brain.SetTarget(player.transform);

                NpcAttackDefinition spin = cfg.attacks.Find(a => a != null && a.attackId == "DoubleSpinSlash");
                Assert.IsNotNull(spin, "Default config must include the 2H DoubleSpinSlash definition.");
                Assert.AreEqual(NpcWeaponHandlingStyle.TwoHanded, spin.handlingStyle);
                Assert.IsFalse(spin.useTwoHandedGripIk);
                Assert.AreEqual(2, spin.hitWindows.Count);

                Assert.IsTrue(exec.TryStartAttack(spin, player.transform));
                Assert.AreEqual(NpcCombatPhase.Anticipation, exec.Phase);

                bool sawHit1Active = false;
                bool sawBetweenHitAnticipation = false;
                bool sawHit2Active = false;
                bool sawRecovery = false;
                float zAfterHit1 = 0f;
                int peakSlashActiveCount = 0;

                for (int i = 0; i < 180; i++)
                {
                    brain.StepNpc(1f / 60f);

                    Vector3 bodyScale = anim.CurrentAnimeBodyScaleMultiplier;
                    float armStretch = anim.CurrentAnimeArmStretchMultiplier;
                    Assert.GreaterOrEqual(bodyScale.y, 0.90f - 0.001f);
                    Assert.LessOrEqual(bodyScale.y, 1.08f + 0.001f);
                    Assert.LessOrEqual(armStretch, 1.13f + 0.001f);

                    if (slashVfx.ActiveSlashCount > peakSlashActiveCount)
                    {
                        peakSlashActiveCount = slashVfx.ActiveSlashCount;
                    }

                    if (exec.Phase == NpcCombatPhase.Active && exec.ActiveHitWindowIndex == 0)
                    {
                        sawHit1Active = true;
                        zAfterHit1 = npcGo.transform.position.z;
                    }
                    else if (sawHit1Active && !sawHit2Active && exec.Phase == NpcCombatPhase.Anticipation)
                    {
                        sawBetweenHitAnticipation = true;
                    }
                    else if (exec.Phase == NpcCombatPhase.Active && exec.ActiveHitWindowIndex == 1)
                    {
                        sawHit2Active = true;
                    }
                    else if (exec.Phase == NpcCombatPhase.Recovery)
                    {
                        sawRecovery = true;
                    }

                    if (!exec.IsBusy && sawRecovery) break;
                }

                brain.StepNpc(1f / 60f);

                Assert.IsTrue(sawHit1Active, "DoubleSpinSlash must enter Active window 0 (Hit 1).");
                Assert.IsTrue(sawBetweenHitAnticipation, "DoubleSpinSlash must re-enter transitional wind-up/re-tracking between Hit 1 and Hit 2.");
                Assert.IsTrue(sawHit2Active, "DoubleSpinSlash must enter Active window 1 (Hit 2).");
                Assert.IsTrue(sawRecovery, "DoubleSpinSlash must enter punishable Recovery phase.");
                Assert.IsFalse(exec.IsBusy, "DoubleSpinSlash must settle cleanly back to idle/spacing.");
                Assert.Greater(peakSlashActiveCount, 0, "Per-hit Main Swing Slash VFX must trigger during DoubleSpinSlash.");
                Assert.Greater(zAfterHit1, 1.0f, "First spin surge must advance NPC forward.");
                Assert.Greater(npcGo.transform.position.z, zAfterHit1 + 1.0f, "Second spin surge must add distinct forward travel beyond Hit 1.");
                Assert.AreEqual(1f, anim.CurrentAnimeBodyScaleMultiplier.y, 0.001f);
                Assert.AreEqual(1f, anim.CurrentAnimeArmStretchMultiplier, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Npc_AttackSpeedLinesAndSmearEnvelope_IsZeroDuringWindupsAndPeaksDuringSwings()
        {
            NpcAttackDefinition spin = HumanoidNpcCombatConfig.CreateDoubleSpinSlashDefinition();
            Assert.IsFalse(spin.enableAttackMotionBlur, "CombatDummy DoubleSpinSlash disables mesh smear in favor of speed lines.");
            Assert.IsTrue(spin.enableAttackSpeedLines, "DoubleSpinSlash must enable anime speed lines by default.");
            Assert.AreEqual(2, spin.hitWindows.Count);

            float EvalSpinBurst(float norm01)
            {
                float env = 0f;
                for (int i = 0; i < spin.hitWindows.Count; i++)
                {
                    NpcHitWindow w = spin.hitWindows[i];
                    float e = NpcAttackMotionBlurVfx.EvaluateBurstEnvelope01(
                        norm01, w.startNorm01, w.endNorm01, spin.speedLinesLeadNorm01, spin.speedLinesTailNorm01);
                    if (e > env) env = e;
                }
                return env;
            }

            // Strictly crisp (0 emission) during Hit 1 anime wind-up hold (f0..f28), mid-air wind-up coil (f52..f70), and zanshin finish (f92..f144)
            Assert.AreEqual(0f, EvalSpinBurst(0.00f), 1e-4f, "Guard start must have zero speed-line emission.");
            Assert.AreEqual(0f, EvalSpinBurst(25f / 144f), 1e-4f, "Anime wind-up hold must stay 100% sharp for deflect readability.");
            Assert.AreEqual(0f, EvalSpinBurst(62f / 144f), 1e-4f, "Mid-air wind-up coil must stay 100% sharp.");
            Assert.AreEqual(0f, EvalSpinBurst(69f / 144f), 1e-4f, "Mid-air cocked peak must stay 100% sharp.");
            Assert.AreEqual(0f, EvalSpinBurst(96f / 144f), 1e-4f, "Zanshin hero finish hold must stay 100% sharp.");

            // Peaks strongly during both active swing bursts (Hit 1 ~f36, Hit 2 ~f79)
            Assert.Greater(EvalSpinBurst(36f / 144f), 0.85f, "Hit 1 fast swing must drive peak anime speed lines.");
            Assert.Greater(EvalSpinBurst(79f / 144f), 0.85f, "Hit 2 horizon cleave must drive peak anime speed lines.");

            // Verify BuildWeaponSmearMesh welds split normals & assigns 8 progressive virtual blade bones (0=hilt..7=tip)
            Mesh dummyBlade = new()
            {
                vertices = new[]
                {
                    new Vector3(-0.02f, -0.35f, 0f),
                    new Vector3(0.02f, -0.35f, 0f),
                    new Vector3(0.00f, 1.50f, 0f)
                },
                normals = new[] { Vector3.left, Vector3.right, Vector3.forward },
                triangles = new[] { 0, 1, 2 }
            };
            Mesh smearBlade = NpcAttackMotionBlurVfx.BuildWeaponSmearMesh(dummyBlade);
            try
            {
                var uv1 = new System.Collections.Generic.List<Vector4>();
                var uv2 = new System.Collections.Generic.List<Vector4>();
                var uv3 = new System.Collections.Generic.List<Vector4>();
                smearBlade.GetUVs(1, uv1);
                smearBlade.GetUVs(2, uv2);
                smearBlade.GetUVs(3, uv3);
                Assert.AreEqual(3, uv1.Count);
                Assert.AreEqual(1f, uv1[0].w, 1e-4f, "Smear activation flag must be 1.0.");
                Assert.AreEqual(0f, uv2[0].x, 1e-4f, "Hilt vertex must map to Bone 0.");
                Assert.AreEqual(NpcAttackMotionBlurVfx.SwordVirtualBoneCount - 1, uv2[2].y, 1e-4f, "Kissaki tip vertex must reach the final virtual blade bone.");
                Assert.AreEqual(1f, uv3[0].x + uv3[0].y, 1e-4f, "Hilt virtual bone weights must sum to 1.0.");
                Assert.AreEqual(1f, uv3[2].x + uv3[2].y, 1e-4f, "Tip virtual bone weights must sum to 1.0.");
                Assert.AreEqual(1f, uv3[2].y, 1e-4f, "Blade tip vertex must carry full weight on the final tip bone.");
            }
            finally
            {
                Object.DestroyImmediate(smearBlade);
                Object.DestroyImmediate(dummyBlade);
            }

            // Verify ComputeClampedArcLagDurationSec gives the blade tip a longer tail than the hilt while preventing twist bow-ties
            var fastSpinHist = new System.Collections.Generic.List<NpcAttackMotionBlurVfx.PoseSample>();
            for (int i = 0; i < 6; i++)
            {
                fastSpinHist.Add(new NpcAttackMotionBlurVfx.PoseSample
                {
                    Pos = Vector3.zero,
                    Rot = Quaternion.Euler(0f, 0f, i * 25f), // 125 deg planar sweep in XY plane over 5 frames
                    Scale = Vector3.one,
                    TimeSec = i * (1f / 60f)
                });
            }
            float hiltLagSec = NpcAttackMotionBlurVfx.ComputeClampedArcLagDurationSec(fastSpinHist, fastSpinHist.Count, 0.060f, 46f, 68f);
            float tipLagSec = NpcAttackMotionBlurVfx.ComputeClampedArcLagDurationSec(fastSpinHist, fastSpinHist.Count, 0.108f, 98f, 68f);
            Assert.AreEqual((46f / 25f) * (1f / 60f), hiltLagSec, 0.002f, "Hilt/hand must clamp tightly to 46 deg.");
            Assert.Greater(tipLagSec, hiltLagSec * 1.4f, "Blade tip must sweep a significantly longer anime tail than the hilt.");
            Assert.LessOrEqual(tipLagSec, (68.5f / 25f) * (1f / 60f), "Anti-twist guard must cap transverse twist cleanly at <= 68 deg.");
        }

        [Test]
        public void Npc_ExecutesChargedPierce_WithCoiledBackStep_SpeedLines_AndWindThrustVfx()
        {
            var (npcGo, brain, motor, exec, _, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            CombatSpeedLinesVfx speedLines = npcGo.AddComponent<CombatSpeedLinesVfx>();
            WindMove1Runner windRunner = npcGo.AddComponent<WindMove1Runner>();
            RadialWindWaveRunner radialRunner = npcGo.AddComponent<RadialWindWaveRunner>();
            speedLines.Configure();
            windRunner.Move1Prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.Move1PrefabPath);
            windRunner.ShockCollarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.ShockCollarPrefabPath);
            windRunner.GroundFracturePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WindMove1SetupTool.GroundFracturePrefabPath);
            GameObject radialPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RadialWindWaveSetupTool.PrefabPath)
                                   ?? RadialWindWaveSetupTool.SetupRadialWindWave(interactive: false);
            radialRunner.Configure(radialPrefab);
            Assert.IsNotNull(windRunner.Move1Prefab, "Expected Wind Move 1 pierce prefab on disk.");
            Assert.IsNotNull(windRunner.ShockCollarPrefab, "Expected Wind Move 1 shock collar prefab on disk.");
            Assert.IsNotNull(windRunner.GroundFracturePrefab, "Expected Wind Move 1 ground fracture prefab on disk.");
            Assert.IsNotNull(radialRunner.RadialWindWavePrefab, "Expected Radial Wind Wave prefab on disk.");
            SpeedBlitzSmearDriver blitzSmear = npcGo.AddComponent<SpeedBlitzSmearDriver>();
            Material blitzSmearMat = AssetDatabase.LoadAssetAtPath<Material>(RadialWindWaveSetupTool.BlitzSmearMaterialPath)
                                  ?? RadialWindWaveSetupTool.EnsureSpeedBlitzSmearMaterial();
            blitzSmear.Configure(blitzSmearMat);
            exec.Configure(cfg, motor, null, null, null, null, null, speedLines, null, windRunner, radialRunner, blitzSmear);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "TestBlitzFloor";
            floor.transform.position = new Vector3(0f, -0.5f, 5f);
            floor.transform.localScale = new Vector3(40f, 1f, 40f);
            floor.layer = 0;

            // Give the player a CharacterController on layer 0 directly in the blitz corridor to prove
            // Wind Move 1 passes cleanly through combat actors instead of clamping early on the player.
            GameObject player = new("TestPlayer");
            player.layer = 0;
            player.transform.position = new Vector3(0f, 0f, 5.5f);
            CharacterController playerCc = player.AddComponent<CharacterController>();
            playerCc.height = 1.8f;
            playerCc.center = new Vector3(0f, 0.9f, 0f);
            Physics.SyncTransforms();

            try
            {
                brain.SetTarget(player.transform);

                NpcAttackDefinition pierce = cfg.attacks.Find(a => a != null && a.attackId == "ChargedPierce");
                Assert.IsNotNull(pierce, "Default config must include the 2H ChargedPierce definition.");
                Assert.AreEqual(NpcWeaponHandlingStyle.TwoHanded, pierce.handlingStyle);
                Assert.AreEqual(NpcAttackArchetype.LungingThrust, pierce.archetype);
                Assert.IsTrue(pierce.isSpecialAbility);
                Assert.IsTrue(pierce.allowSignedDisplacement);
                Assert.IsFalse(pierce.useTwoHandedGripIk);
                Assert.IsFalse(pierce.enableSwordSlashVfx);
                Assert.IsTrue(pierce.enableHitConfirmedSlashVfx);
                Assert.IsFalse(pierce.enableAttackMotionBlur, "ChargedPierce must disable mesh smear in favor of speed lines.");
                Assert.IsTrue(pierce.enableAttackSpeedLines && pierce.speedLinesIsBlitzRush, "ChargedPierce must enable full-body blitz speed lines.");
                Assert.IsFalse(pierce.enableBlitzGroundBreak, "ChargedPierce must disable legacy skid-mark ground break.");
                Assert.IsTrue(pierce.enableWindThrustVfx, "ChargedPierce must enable Wind Move 1 piercing thrust VFX.");
                Assert.IsTrue(pierce.enableTakeoffRadialWindWave, "ChargedPierce must enable f35.5 takeoff radial wind wave.");
                Assert.GreaterOrEqual(pierce.takeoffRadialWindWaveXzScale, 1.08f, "v7 explosive takeoff scale multiplier must be >= 1.08.");
                Assert.IsTrue(pierce.enableLandingRadialWindWave, "ChargedPierce must enable f49.5 landing brake radial wind wave.");
                Assert.LessOrEqual(pierce.landingRadialWindWaveXzScale, 0.70f, "Landing brake ring must remain compact (<= 0.70x) relative to explosive takeoff.");
                Assert.IsTrue(pierce.enableSpeedBlitzSmear, "ChargedPierce must enable localized directional blur & spiky blitz smear.");
                Assert.AreEqual(IncomingAttackDeflectability.HeavyDeflectable, pierce.deflectability);
                Assert.AreEqual(1, pierce.hitWindows.Count);

                // Verify speed-line envelope stays 100% sharp during readable wind-up & held contact impale, peaking on airborne blitz dash
                NpcHitWindow w = pierce.hitWindows[0];
                Assert.AreEqual(NpcHitHand.BothHands, w.hitHand);
                Assert.AreEqual(0f, NpcAttackMotionBlurVfx.EvaluateBurstEnvelope01(14f / 102f, w.startNorm01, w.endNorm01, pierce.speedLinesLeadNorm01, pierce.speedLinesTailNorm01), 1e-4f);
                Assert.AreEqual(0f, NpcAttackMotionBlurVfx.EvaluateBurstEnvelope01(30f / 102f, w.startNorm01, w.endNorm01, pierce.speedLinesLeadNorm01, pierce.speedLinesTailNorm01), 1e-4f);
                Assert.Greater(NpcAttackMotionBlurVfx.EvaluateBurstEnvelope01(44f / 102f, w.startNorm01, w.endNorm01, pierce.speedLinesLeadNorm01, pierce.speedLinesTailNorm01), 0.90f);
                Assert.AreEqual(0f, NpcAttackMotionBlurVfx.EvaluateBurstEnvelope01(64f / 102f, w.startNorm01, w.endNorm01, pierce.speedLinesLeadNorm01, pierce.speedLinesTailNorm01), 1e-4f);

                Assert.IsTrue(exec.TryStartAttack(pierce, player.transform));
                Assert.AreEqual(NpcCombatPhase.Anticipation, exec.Phase);

                float minZ = 0f;
                bool sawActive = false;
                bool sawRecovery = false;
                bool sawDisplacementDodge = false;
                bool triggeredDuringEarlyWindup = false;

                for (int i = 0; i < 210; i++)
                {
                    brain.StepNpc(1f / 60f);
                    exec.StepAttackPresentationVfx(1f / 60f);

                    float z = npcGo.transform.position.z;
                    if (z < minZ) minZ = z;

                    if (i < 30 && (windRunner.TotalTriggeredCount > 0 || radialRunner.TotalTriggeredCount > 0 || speedLines.TotalSpawnedCount > 0 || blitzSmear.TotalBlitzTriggers > 0))
                    {
                        triggeredDuringEarlyWindup = true;
                    }

                    if (exec.Phase == NpcCombatPhase.Active)
                    {
                        sawActive = true;
                        Assert.AreEqual(NpcMovementAuthority.ActionDriven, motor.Authority);
                    }
                    else if (exec.Phase == NpcCombatPhase.Recovery)
                    {
                        sawRecovery = true;
                    }

                    if (!sawDisplacementDodge && brain.TryQueryPerfectDodgeWindow(player.transform.position, 15f, out DodgeThreatInfo threat))
                    {
                        sawDisplacementDodge = threat.RequiresDisplacement;
                    }

                    if (!exec.IsBusy && sawRecovery) break;
                }

                Assert.IsFalse(triggeredDuringEarlyWindup, "Early wind-up frames (f0..f29) must stay 100% crisp with zero premature wind thrust or speed lines.");
                Assert.Less(minZ, -0.40f, "ChargedPierce must step backward during the coiled 2H rail-lance anticipation.");
                Assert.IsTrue(sawActive, "ChargedPierce must enter Active rocket pierce window.");
                Assert.IsTrue(sawRecovery, "ChargedPierce must enter punishable Recovery phase.");
                Assert.IsTrue(sawDisplacementDodge, "ChargedPierce must expose a displacement-requiring Perfect Dodge window.");
                Assert.IsFalse(exec.IsBusy, "ChargedPierce must finish cleanly back into non-busy state.");
                Assert.Greater(npcGo.transform.position.z, 7.5f, "ChargedPierce rocket surge + drift-brake must cover long-range distance.");
                Assert.Greater(speedLines.TotalBlitzSpawnedCount, 10, "ChargedPierce speed blitz must stream anime blitz speed lines.");
                Assert.Greater(speedLines.TotalInkSpawnedCount, 0, "Speed lines must include #0b0b10 dark ink contrast needles.");

                Assert.AreEqual(1, windRunner.TotalTriggeredCount, "ChargedPierce must trigger Wind Move 1 exactly once per thrust.");
                Assert.GreaterOrEqual(windRunner.LastWavefrontTravelDistance, 8.5f,
                    $"Wind Move 1 blitz wavefront must pass through the player collider and span the full ~9.6-10 m thrust corridor (got {windRunner.LastWavefrontTravelDistance:F2} m).");
                Assert.AreEqual(2, windRunner.LastShockRingsSpawned, "Wind Move 1 must emit both staggered traveling 2D vortex rings along the thrust.");
                Assert.GreaterOrEqual(windRunner.LastGroundPlatesSpawned, 5, "Wind Move 1 must spawn its flush Voronoi floor fracture plates.");
                Assert.AreEqual(1, blitzSmear.TotalBlitzTriggers, "ChargedPierce must trigger SpeedBlitzSmearDriver once during supersonic dash travel.");
                Assert.IsFalse(blitzSmear.IsBlitzActive, "SpeedBlitzSmearDriver must snap cleanly back to inactive once ChargedPierce finishes.");
                Assert.AreEqual(0f, blitzSmear.CurrentSmearLength, 1e-4f, "Smear extrusion must reset to 0 after attack completion.");

                Assert.AreEqual(2, radialRunner.TotalTriggeredCount, "ChargedPierce must trigger both the f35.5 takeoff Mach cone and the f49.5 landing brake collar.");
                Assert.Greater(Vector3.Dot(radialRunner.LastSpawnRotation * Vector3.forward, Vector3.forward), 0.99f,
                    "ChargedPierce landing brake wave (+Z skirt) must flare forward along the thrust direction.");
                Assert.AreEqual(pierce.landingRadialWindWaveXzScale, radialRunner.LastSpawnScale.x, 0.01f, "Second radial wind wave must use the compact landing brake vertical ring radius scale.");
                Assert.AreEqual(pierce.landingRadialWindWaveYScale, radialRunner.LastSpawnScale.z, 0.01f, "Second radial wind wave must use the landing brake axial depth scale.");

                // Second cast with landing collar disabled must fire ONLY the takeoff wave (independent toggle proof)
                pierce.enableLandingRadialWindWave = false;
                for (int c = 0; c < 185; c++)
                {
                    exec.StepCombat(1f / 60f, player.transform);
                    exec.StepAttackPresentationVfx(1f / 60f);
                }

                Vector3 secondOrigin = new(10f, 0f, -4f);
                npcGo.transform.SetPositionAndRotation(secondOrigin, Quaternion.identity);
                player.transform.position = secondOrigin + new Vector3(0f, 0f, 11f);
                Physics.SyncTransforms();
                Assert.IsTrue(exec.TryStartAttack(pierce, player.transform), "Second ChargedPierce must start cleanly after cooldown.");

                for (int i = 0; i < 210; i++)
                {
                    brain.StepNpc(1f / 60f);
                    exec.StepAttackPresentationVfx(1f / 60f);
                    if (!exec.IsBusy && i > 60) break;
                }

                Assert.AreEqual(2, windRunner.TotalTriggeredCount, "Second ChargedPierce must fire an independent Wind Move 1 thrust.");
                Assert.AreEqual(3, radialRunner.TotalTriggeredCount, "Disabling enableLandingRadialWindWave must fire only the takeoff radial wave.");
                Assert.Greater(Vector3.Dot(radialRunner.LastSpawnRotation * Vector3.forward, Vector3.forward), 0.99f,
                    "Takeoff 3D anime shock cone (+Z flared skirt) must open FORWARD (+blitzDir) in the direction of the speed blitz.");
                Assert.AreEqual(pierce.takeoffRadialWindWaveXzScale, radialRunner.LastSpawnScale.x, 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void BlitzGroundBreakVfx_StandaloneReuse_CarvesIndependentFurrowsWithoutBridging()
        {
            var (npcGo, brain, motor, exec, _, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            BlitzGroundBreakVfx groundBreak = npcGo.AddComponent<BlitzGroundBreakVfx>();
            groundBreak.Configure(~0, 1.08f);
            exec.Configure(cfg, motor, null, null, null, null, null, null, groundBreak);

            NpcAttackDefinition blitz = cfg.attacks.Find(a => a != null && a.attackId == "ChargedPierce");
            blitz.enableWindThrustVfx = false;
            blitz.enableBlitzGroundBreak = true;

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "TestBlitzReuseFloor";
            floor.transform.position = new Vector3(0f, -0.5f, 5f);
            floor.transform.localScale = new Vector3(30f, 1f, 30f);

            GameObject player = new("TestPlayer");
            player.transform.position = new Vector3(0f, 0f, 11.0f);

            try
            {
                brain.SetTarget(player.transform);
                Assert.IsTrue(exec.TryStartAttack(blitz, player.transform));
                for (int i = 0; i < 210; i++)
                {
                    brain.StepNpc(1f / 60f);
                    exec.StepAttackPresentationVfx(1f / 60f);
                    if (!exec.IsBusy && i > 60) break;
                }

                Assert.GreaterOrEqual(groundBreak.TotalGougeStripsCreated, 1);
                Assert.Greater(groundBreak.TotalLiftedCubesSpawned, 6);
                Assert.Greater(groundBreak.TotalRocksSpawned, 6);

                for (int c = 0; c < 185; c++)
                {
                    exec.StepCombat(1f / 60f, player.transform);
                    exec.StepAttackPresentationVfx(1f / 60f);
                }

                Vector3 secondOrigin = new(10f, 0f, -4f);
                npcGo.transform.SetPositionAndRotation(secondOrigin, Quaternion.identity);
                player.transform.position = secondOrigin + new Vector3(0f, 0f, 11f);
                Assert.IsTrue(exec.TryStartAttack(blitz, player.transform));
                for (int i = 0; i < 210; i++)
                {
                    brain.StepNpc(1f / 60f);
                    exec.StepAttackPresentationVfx(1f / 60f);
                    if (!exec.IsBusy && i > 60) break;
                }

                Assert.GreaterOrEqual(groundBreak.TotalGougeStripsCreated, 2);
                Assert.IsTrue(groundBreak.UnderlyingSkidVfx.TryGetLatestStripBounds(out Vector3 strip2Start, out Vector3 strip2End, out float strip2Len));
                Assert.Less(Vector3.Distance(new Vector3(strip2Start.x, 0f, strip2Start.z), new Vector3(secondOrigin.x, 0f, secondOrigin.z)), 2.2f);
                Assert.Less(strip2Len, 13.5f);
                Assert.Greater(strip2End.z - strip2Start.z, 6.0f);
            }
            finally
            {
                Object.DestroyImmediate(floor);
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Npc_RearTarget_TriggersTurnaroundBackSlash_PivotsOntoPlayer_AndLocksYawDuringActiveCleave()
        {
            var (npcGo, brain, motor, exec, _, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            GameObject player = new("TestPlayer");
            // Engage facing forward first so NPC enters active combat spacing, then flank directly behind (180 deg)
            player.transform.position = new Vector3(0f, 0f, 3.0f);

            try
            {
                brain.SetTarget(player.transform);
                for (int i = 0; i < 6; i++) brain.StepNpc(1f / 60f);

                // Verify TurnaroundBackSlash exists in default 2H Odachi roster with RearOrFlank gating & TAE tracking windows
                NpcAttackDefinition turnaround = cfg.attacks.Find(a => a != null && a.attackId == "TurnaroundBackSlash");
                Assert.IsNotNull(turnaround, "Default 2H Odachi moveset must include TurnaroundBackSlash.");
                Assert.AreEqual(NpcAttackFacingRequirement.RearOrFlank, turnaround.facingRequirement);
                Assert.AreEqual(NpcWeaponHandlingStyle.TwoHanded, turnaround.handlingStyle);
                Assert.GreaterOrEqual(turnaround.turnTrackingWindows.Count, 2, "TurnaroundBackSlash must define Sekiro TAE turn-tracking windows.");
                Assert.IsTrue(turnaround.preferClockwiseTurnOnDirectRear);
                Assert.IsFalse(turnaround.enableAttackMotionBlur);
                Assert.IsTrue(turnaround.enableAttackSpeedLines);

                // Move player directly behind the NPC within melee rear-response range (2.4 m behind = -Z)
                player.transform.position = npcGo.transform.position - npcGo.transform.forward * 2.4f;

                bool triggeredTurnaround = false;
                for (int i = 0; i < 24; i++)
                {
                    brain.StepNpc(1f / 60f);
                    if (exec.IsAttacking && exec.ActiveAttack != null && exec.ActiveAttack.attackId == "TurnaroundBackSlash")
                    {
                        triggeredTurnaround = true;
                        break;
                    }
                }
                Assert.IsTrue(triggeredTurnaround, "Player positioned directly behind an engaged NPC must trigger TurnaroundBackSlash.");

                bool sawActive = false;
                bool sawDodgeWindow = false;
                float yawAtActiveEntry = 0f;
                float maxYawDriftDuringActive = 0f;
                bool teleportedPlayerSideways = false;

                for (int i = 0; i < 120; i++)
                {
                    brain.StepNpc(1f / 60f);

                    if (!sawDodgeWindow && brain.TryQueryPerfectDodgeWindow(player.transform.position, 10f, out _))
                    {
                        sawDodgeWindow = true;
                    }

                    if (exec.Phase == NpcCombatPhase.Active)
                    {
                        if (!sawActive)
                        {
                            sawActive = true;
                            yawAtActiveEntry = npcGo.transform.eulerAngles.y;

                            Vector3 toRearPlayer = player.transform.position - npcGo.transform.position;
                            toRearPlayer.y = 0f;
                            float angleAtRelease = Vector3.Angle(npcGo.transform.forward, toRearPlayer.normalized);
                            Assert.Less(angleAtRelease, 12f, $"540 deg/s TAE turnaround pivot must align NPC onto the rear player before active swing (got {angleAtRelease:F1} deg).");
                        }

                        // Move player sharply sideways mid-swing to prove active cleave hard-locks yaw to 0 deg/s!
                        if (!teleportedPlayerSideways)
                        {
                            teleportedPlayerSideways = true;
                            player.transform.position = npcGo.transform.position + npcGo.transform.right * 2.6f;
                        }

                        float drift = Mathf.Abs(Mathf.DeltaAngle(yawAtActiveEntry, npcGo.transform.eulerAngles.y));
                        if (drift > maxYawDriftDuringActive) maxYawDriftDuringActive = drift;
                    }

                    if (!exec.IsBusy && sawActive) break;
                }

                Assert.IsTrue(sawActive, "TurnaroundBackSlash must pass through Active cleave phase.");
                Assert.IsTrue(sawDodgeWindow, "TurnaroundBackSlash must open a Perfect Dodge / deflectable threat window.");
                Assert.Less(maxYawDriftDuringActive, 0.25f, $"TurnaroundBackSlash must hard-lock yaw to 0 deg/s during active cleave so late dodges stay fair (got {maxYawDriftDuringActive:F2} deg).");
                Assert.IsFalse(exec.IsBusy, "TurnaroundBackSlash must recover cleanly back to idle/spacing.");
            }
            finally
            {
                Object.DestroyImmediate(player);
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(cfg);
            }
        }

        [Test]
        public void Npc_FrontTarget_NeverSelectsRearOnlyTurnaroundBackSlash()
        {
            var (npcGo, brain, _, exec, _, cfg) = CreateTestNpc(Vector3.zero, Quaternion.identity);
            GameObject player = new("TestPlayer");
            player.transform.position = new Vector3(0f, 0f, 2.5f);

            try
            {
                // Disable front-only moves so ONLY TurnaroundBackSlash remains off cooldown — front target must NOT trigger it!
                cfg.attacks.RemoveAll(a => a != null && a.attackId != "TurnaroundBackSlash");
                Assert.AreEqual(1, cfg.attacks.Count);

                brain.SetTarget(player.transform);
                for (int i = 0; i < 120; i++)
                {
                    brain.StepNpc(1f / 60f);
                    Assert.IsFalse(exec.IsAttacking, "RearOrFlank-only TurnaroundBackSlash must never fire against a target standing directly in front.");
                }
            }
            finally
            {
                Object.DestroyImmediate(player);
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
