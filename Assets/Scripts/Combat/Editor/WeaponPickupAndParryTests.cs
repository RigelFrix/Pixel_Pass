using EtherealStar.Combat;
using EtherealStar.Npc;
using NUnit.Framework;
using UnityEngine;

namespace EtherealStar.Combat.Tests
{
    public sealed class WeaponPickupAndParryTests
    {
        private static GameObject BuildMockWeaponPrefab(string name)
        {
            GameObject prefab = new(name);
            GameObject bladeBase = new("BladeBase");
            bladeBase.transform.SetParent(prefab.transform, false);
            bladeBase.transform.localPosition = new Vector3(0f, 0.16f, 0f);

            GameObject bladeTip = new("BladeTip");
            bladeTip.transform.SetParent(prefab.transform, false);
            bladeTip.transform.localPosition = new Vector3(0f, 1.05f, 0f);

            GameObject secGrip = new("SecondaryGrip");
            secGrip.transform.SetParent(prefab.transform, false);
            secGrip.transform.localPosition = new Vector3(0f, -0.13f, 0f);
            return prefab;
        }

        private static WeaponDefinition BuildMockWeaponDef(GameObject prefab, float bladeRadius = 0.095f)
        {
            WeaponDefinition def = ScriptableObject.CreateInstance<WeaponDefinition>();
            def.weaponId = "RunedCleaverSword";
            def.displayName = "Runed Cleaver";
            def.equippedPrefab = prefab;
            def.preferredSlot = WeaponHandSlot.RightHand;
            def.bladeHitRadius = bladeRadius;
            return def;
        }

        private static Transform AddMockRightHandHierarchy(GameObject root, Vector3 handLocalPos, Quaternion handLocalRot)
        {
            GameObject hand = new("RightHand");
            hand.transform.SetParent(root.transform, false);
            hand.transform.localPosition = handLocalPos;
            hand.transform.localRotation = handLocalRot;

            GameObject idx = new("RightHandIndex1");
            idx.transform.SetParent(hand.transform, false);
            idx.transform.localPosition = new Vector3(0.03f, 0.08f, 0.01f);

            GameObject mid = new("RightHandMiddle1");
            mid.transform.SetParent(hand.transform, false);
            mid.transform.localPosition = new Vector3(0.0f, 0.09f, 0.0f);

            GameObject pnk = new("RightHandPinky1");
            pnk.transform.SetParent(hand.transform, false);
            pnk.transform.localPosition = new Vector3(-0.03f, 0.075f, 0.01f);

            GameObject thm = new("RightHandThumb1");
            thm.transform.SetParent(hand.transform, false);
            thm.transform.localPosition = new Vector3(0.04f, 0.04f, 0.03f);
            return hand.transform;
        }

        private static (GameObject playerGo, HumanoidWeaponMount mount, CharacterEquipmentController equip, CharacterParryController parry, CharacterWeaponCombatController combat, ParryConfig parryCfg) CreateTestPlayer(Vector3 pos, Quaternion rot)
        {
            GameObject go = new("TestPlayer");
            go.transform.SetPositionAndRotation(pos, rot);

            // Real humanoid collider so incoming NPC swept blades perform true narrow-phase intersection
            CapsuleCollider cc = go.AddComponent<CapsuleCollider>();
            cc.radius = 0.34f;
            cc.height = 1.95f;
            cc.center = new Vector3(0f, 0.975f, 0f);

            // Minimal Mixamo-compatible hand hierarchy oriented forward so equipped sword sweeps cleanly along +Z
            AddMockRightHandHierarchy(go, new Vector3(0.18f, 1.08f, 0.35f), Quaternion.Euler(0f, -90f, 0f));

            HumanoidWeaponMount mount = go.AddComponent<HumanoidWeaponMount>();
            mount.ResolveBonesAndSockets(forceRefresh: true);

            CharacterEquipmentController equip = go.AddComponent<CharacterEquipmentController>();
            equip.Configure(mount);

            ParryConfig parryCfg = ParryConfig.CreateRuntimeDefault();
            CharacterParryController parry = go.AddComponent<CharacterParryController>();
            parry.Configure(parryCfg, equip, null);

            CharacterWeaponCombatController combat = go.AddComponent<CharacterWeaponCombatController>();
            combat.Configure(equip, parry, null);

            return (go, mount, equip, parry, combat, parryCfg);
        }

        private static (GameObject npcGo, HumanoidNpcBrain brain, HumanoidNpcMotor motor, HumanoidNpcCombatExecutor exec, HumanoidNpcCombatConfig cfg, GameObject mockSwordPrefab) CreateTestNpc(Vector3 pos, Quaternion rot)
        {
            GameObject go = new("TestSparringNpc");
            go.transform.SetPositionAndRotation(pos, rot);

            CapsuleCollider cc = go.AddComponent<CapsuleCollider>();
            cc.radius = 0.34f;
            cc.height = 1.95f;
            cc.center = new Vector3(0f, 0.975f, 0f);

            // Equip a real mock sword on RightHand pointing forward so NPC swings perform real blade-segment sweeps
            AddMockRightHandHierarchy(go, new Vector3(0.18f, 1.08f, 0.35f), Quaternion.Euler(0f, -90f, 0f));
            GameObject mockSword = BuildMockWeaponPrefab("NpcMockSword");
            HumanoidWeaponMount mount = go.AddComponent<HumanoidWeaponMount>();
            mount.ResolveBonesAndSockets(forceRefresh: true);
            mount.Equip(WeaponHandSlot.RightHand, mockSword);

            HumanoidNpcCombatConfig cfg = HumanoidNpcCombatConfig.CreateRuntimeDefault();
            cfg.locomotion.groundLayers = 0;

            HumanoidNpcMotor motor = go.AddComponent<HumanoidNpcMotor>();
            HumanoidNpcAnimationDriver anim = go.AddComponent<HumanoidNpcAnimationDriver>();
            HumanoidNpcCombatExecutor exec = go.AddComponent<HumanoidNpcCombatExecutor>();
            HumanoidNpcBrain brain = go.AddComponent<HumanoidNpcBrain>();

            brain.Configure(cfg, motor, exec, anim);
            brain.EnsureInitialized();
            return (go, brain, motor, exec, cfg, mockSword);
        }

        [Test]
        public void Pickup_CollectsAttachesToHumanoidWeaponMount_RemovesPickup_AndDropsCleanly()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_RunedCleaverSword");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab);
            var (playerGo, mount, equip, _, _, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            GameObject pickupGo = new("Pickup_RunedCleaverSword");
            pickupGo.transform.position = new Vector3(0f, 0f, 1.4f);
            WorldWeaponPickup dropped = null;

            try
            {
                WorldWeaponPickup pickup = pickupGo.AddComponent<WorldWeaponPickup>();
                pickup.Configure(weaponDef, radius: 2.6f, destroyWhenCollected: true);

                Assert.IsFalse(equip.HasEquippedWeapon);
                Assert.AreEqual(pickup, WorldWeaponPickup.FindNearestInRange(playerGo.transform.position),
                    "Nearby world pickup must be detected within interact radius.");

                Assert.IsTrue(equip.TryInteractPickup(), "Player interaction must collect nearby weapon pickup.");
                Assert.IsTrue(equip.HasEquippedWeapon, "Collected weapon must be equipped on CharacterEquipmentController.");
                Assert.IsNotNull(mount.EquippedRightWeapon, "Equipped weapon must attach via existing HumanoidWeaponMount.");
                Assert.AreEqual(mount.RightHandSocket, mount.EquippedRightWeapon.transform.parent,
                    "Weapon instance must be parented cleanly inside RightHandSocket.");
                Assert.IsTrue(pickup == null || pickup.IsCollected,
                    "World pickup must be removed once collected.");

                Assert.IsTrue(equip.TryGetActiveBladeSegment(out Vector3 b0, out Vector3 b1));
                Assert.Greater(Vector3.Distance(b0, b1), 0.5f, "Equipped blade markers must produce valid live blade segment.");

                // Dropping must unequip cleanly and spawn a collectible pickup back in the world
                dropped = equip.DropEquippedWeapon();
                Assert.IsNotNull(dropped, "Dropping equipped weapon must spawn a physical WorldWeaponPickup.");
                Assert.IsFalse(equip.HasEquippedWeapon);
                Assert.IsNull(mount.EquippedRightWeapon);
                Assert.AreEqual(weaponDef, dropped.WeaponDefinition);
                Assert.AreEqual(dropped, WorldWeaponPickup.FindNearestInRange(playerGo.transform.position));
            }
            finally
            {
                if (dropped != null) Object.DestroyImmediate(dropped.gameObject);
                if (pickupGo != null) Object.DestroyImmediate(pickupGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        [Test]
        public void ArmedPlayer_PerformsSwordComboAndHitsNpc_WhileUnarmedPreservesOriginalRouting()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_RunedCleaverSword");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab);
            var (playerGo, _, equip, _, combat, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            var (npcGo, _, _, exec, npcCfg, npcSword) = CreateTestNpc(new Vector3(0f, 0f, 1.35f), Quaternion.Euler(0f, 180f, 0f));

            try
            {
                // Unarmed LMB must return false so existing Nuke Punch / kick combo stays 100% untouched
                Assert.IsFalse(combat.TryHandleEquippedPrimaryAttack(Vector3.forward),
                    "Unarmed player must not hijack primary LMB routing.");

                // Equip weapon and trigger primary LMB sword attack
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward, npcGo.transform));
                Assert.AreEqual(PlayerSwordAttackKind.SlashRightToLeft, combat.ActiveAttack);

                Physics.SyncTransforms();
                for (int i = 0; i < 40; i++)
                {
                    combat.StepWeaponCombat(1f / 60f);
                }

                Assert.GreaterOrEqual(combat.TotalConfirmedHits, 1, "Equipped sword slash must hit NPC receiver via live blade segment.");
                Assert.IsTrue(exec.IsStaggered || exec.CurrentPoise < npcCfg.hitReaction.poiseMax,
                    "Struck NPC must register sword impact reaction.");
            }
            finally
            {
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(npcCfg);
                Object.DestroyImmediate(npcSword);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        [Test]
        public void PerfectParry_DeflectsIncomingAttack_InterruptsNpcIntoDeflectedRecoil_AndUnlocksCounterSlash()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_RunedCleaverSword");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab);
            var (playerGo, _, equip, parry, combat, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            var (npcGo, _, motor, exec, npcCfg, npcSword) = CreateTestNpc(new Vector3(0f, 0f, 1.55f), Quaternion.Euler(0f, 180f, 0f));

            try
            {
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));
                NpcAttackDefinition slash = npcCfg.attacks.Find(a => a.attackId == "AnimeInwardSlash");
                Assert.IsNotNull(slash);
                Assert.AreEqual(IncomingAttackDeflectability.Deflectable, slash.deflectability);

                Assert.IsTrue(exec.TryStartAttack(slash, playerGo.transform));

                // Advance until just before active strike window (startNorm01 = 0.43 -> ~0.56s)
                bool parryTriggered = false;
                for (int i = 0; i < 90; i++)
                {
                    if (!parryTriggered && exec.NormalizedActionProgress01 >= 0.37f)
                    {
                        Assert.IsTrue(parry.TryTriggerParry(), "Armed player must enter PerfectWindow on timed parry input.");
                        Assert.AreEqual(ParryPhase.PerfectWindow, parry.Phase);
                        parryTriggered = true;
                    }

                    parry.StepParry(1f / 60f);
                    exec.StepCombat(1f / 60f, playerGo.transform);

                    if (exec.LastOutcome == "DEFLECTED") break;
                }

                Assert.AreEqual("DEFLECTED", exec.LastOutcome, "Timed parry overlapping contact must register Perfect Deflect.");
                Assert.AreEqual(1, parry.TotalPerfectDeflects);
                Assert.AreEqual(ParryPhase.DeflectedSuccess, parry.Phase);
                Assert.AreEqual(NpcCombatPhase.DeflectedRecoil, exec.Phase,
                    "Deflected NPC attack must be interrupted into dedicated DeflectedRecoil state.");
                Assert.IsTrue(exec.IsStaggered);
                Assert.Greater(motor.KnockbackVelocity.magnitude, 1.0f,
                    "Deflected NPC must receive physical recoil pushback.");

                // Advance past deflectCancelableAfterSec -> player must smoothly cancel into DeflectCounterSlash!
                for (int i = 0; i < 12; i++) parry.StepParry(1f / 60f);
                Assert.IsTrue(parry.CanCancelIntoCounterAttack, "Player must regain counter-attack control promptly after deflect.");
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward, npcGo.transform));
                Assert.AreEqual(PlayerSwordAttackKind.DeflectCounterSlash, combat.ActiveAttack);
            }
            finally
            {
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(npcCfg);
                Object.DestroyImmediate(npcSword);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        [Test]
        public void EarlyAndLateParryInputs_FailToGrantPerfectDeflect()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_RunedCleaverSword");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab);
            var (playerGo, _, equip, parry, _, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            var (npcGo, _, _, exec, npcCfg, npcSword) = CreateTestNpc(new Vector3(0f, 0f, 1.55f), Quaternion.Euler(0f, 180f, 0f));

            try
            {
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));
                NpcAttackDefinition slash = npcCfg.attacks.Find(a => a.attackId == "AnimeInwardSlash");
                Assert.IsNotNull(slash);

                // 1. EARLY PARRY: press at t~0.26s so by contact (~0.56s) perfect window (0.22s) has expired into LateGuardWindow!
                Assert.IsTrue(exec.TryStartAttack(slash, playerGo.transform));
                bool pressedEarly = false;
                for (int i = 0; i < 90; i++)
                {
                    if (!pressedEarly && exec.NormalizedActionProgress01 >= 0.20f)
                    {
                        Assert.IsTrue(parry.TryTriggerParry());
                        pressedEarly = true;
                    }
                    parry.StepParry(1f / 60f);
                    exec.StepCombat(1f / 60f, playerGo.transform);
                    if (!string.IsNullOrEmpty(exec.LastOutcome)) break;
                }

                Assert.AreEqual("LATE_GUARD", exec.LastOutcome, "Early parry whose perfect window expired must downgrade to Late Guard.");
                Assert.AreEqual(0, parry.TotalPerfectDeflects);
                Assert.AreEqual(1, parry.TotalLateGuards);
                Assert.AreNotEqual(NpcCombatPhase.DeflectedRecoil, exec.Phase,
                    "Imperfect late guard must NOT interrupt the attacking NPC.");

                // 2. ANTI-SPAM WINDOW DECAY: repeated rapid whiffs shrink activePerfectWindowSec
                for (int i = 0; i < 60; i++) parry.StepParry(1f / 60f); // settle to Ready
                float baseWin = parryCfg.perfectDeflectWindowSec;

                Assert.IsTrue(parry.TryTriggerParry());
                float firstWin = parry.ActivePerfectWindowSec;
                // Wait for whiff recovery to end (still inside spamResetSec)
                float cycleSec = firstWin + parryCfg.lateGuardWindowSec + parryCfg.whiffRecoverySec + 0.02f;
                int steps = Mathf.CeilToInt(cycleSec * 60f);
                for (int i = 0; i < steps; i++) parry.StepParry(1f / 60f);

                Assert.IsTrue(parry.TryTriggerParry(), "Should allow re-pressing parry once recovery settles.");
                Assert.Less(parry.ActivePerfectWindowSec, baseWin,
                    "Spamming parry after a whiff must narrow the Sekiro perfect deflect window.");
            }
            finally
            {
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(npcCfg);
                Object.DestroyImmediate(npcSword);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        [Test]
        public void PerilousUndeflectableAttack_PiercesParryWindow_AndDoesNotDeflect()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_RunedCleaverSword");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab);
            var (playerGo, _, equip, parry, _, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            var (npcGo, _, _, exec, npcCfg, npcSword) = CreateTestNpc(new Vector3(0f, 0f, 1.75f), Quaternion.Euler(0f, 180f, 0f));

            try
            {
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));
                var perilousSpin = new NpcAttackDefinition
                {
                    attackId = "TestPerilousCleave",
                    handlingStyle = NpcWeaponHandlingStyle.TwoHanded,
                    isSpecialAbility = true,
                    anticipationSec = 0.65f,
                    activeSec = 0.35f,
                    recoverySec = 0.60f,
                    deflectability = IncomingAttackDeflectability.PerilousUndeflectable,
                    hitWindows = new System.Collections.Generic.List<NpcHitWindow>
                    {
                        new() { startNorm01 = 0.38f, endNorm01 = 0.54f, dodgeLeadNorm01 = 0.16f, requiresDodgeDisplacement = true }
                    }
                };
                Assert.AreEqual(IncomingAttackDeflectability.PerilousUndeflectable, perilousSpin.deflectability);

                Assert.IsTrue(exec.TryStartAttack(perilousSpin, playerGo.transform));

                bool parryTriggered = false;
                for (int i = 0; i < 110; i++)
                {
                    if (!parryTriggered && exec.NormalizedActionProgress01 >= 0.34f)
                    {
                        Assert.IsTrue(parry.TryTriggerParry());
                        parryTriggered = true;
                    }
                    parry.StepParry(1f / 60f);
                    exec.StepCombat(1f / 60f, playerGo.transform);
                    if (!string.IsNullOrEmpty(exec.LastOutcome)) break;
                }

                Assert.AreEqual("PERILOUS_HIT", exec.LastOutcome,
                    "Perilous undeflectable special attack must pierce parry instead of deflecting.");
                Assert.AreEqual(0, parry.TotalPerfectDeflects);
                Assert.AreEqual(ParryPhase.WhiffRecovery, parry.Phase);
                Assert.AreNotEqual(NpcCombatPhase.DeflectedRecoil, exec.Phase,
                    "Undeflectable attack must continue cleanly without being interrupted by parry.");
            }
            finally
            {
                Object.DestroyImmediate(npcGo);
                Object.DestroyImmediate(npcCfg);
                Object.DestroyImmediate(npcSword);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        // =========================================================================
        // COLLISION CORRECTNESS REGRESSION TESTS (Swept Blade & False-Positive Fix)
        // =========================================================================

        [Test]
        public void Collision_WeaponSwingThroughTargetCollider_RegistersConfirmedHitWithSurfaceContact()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_ExactHit");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab, bladeRadius: 0.095f);
            var (playerGo, _, equip, _, combat, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            EtherealStar.Vfx.SwordSlashVfx mainSlash = playerGo.AddComponent<EtherealStar.Vfx.SwordSlashVfx>();
            EtherealStar.Vfx.HitConfirmedSlashVfx hitSlash = playerGo.AddComponent<EtherealStar.Vfx.HitConfirmedSlashVfx>();
            combat.Configure(equip, null, null, mainSlash, null, null, null, hitSlash);

            GameObject targetGo = new("ExactHitTarget");
            targetGo.transform.position = new Vector3(0.20f, 0f, 1.35f);
            CapsuleCollider cap = targetGo.AddComponent<CapsuleCollider>();
            cap.radius = 0.30f;
            cap.height = 1.90f;
            cap.center = new Vector3(0f, 0.95f, 0f);
            CombatTargetEntity entity = targetGo.AddComponent<CombatTargetEntity>();
            entity.Configure(CombatFaction.Enemy, health: 100f);

            CombatHitResult captured = default;
            int hitCallbacks = 0;
            combat.OnHitConfirmed += r => { captured = r; hitCallbacks++; };

            try
            {
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward));
                Physics.SyncTransforms();

                for (int i = 0; i < 40; i++)
                {
                    combat.StepWeaponCombat(1f / 60f);
                    Physics.SyncTransforms();
                }

                Assert.AreEqual(1, combat.TotalConfirmedHits);
                Assert.AreEqual(1, hitCallbacks);
                Assert.IsTrue(captured.Accepted);
                Assert.AreEqual(1, mainSlash.TotalSlashesPlayed, "Main Swing Slash must play on swing.");
                Assert.AreEqual(1, hitSlash.TotalHitSlashesPlayed, "Hit-Confirmed Slash must play strictly once on valid contact.");
                Assert.Less(entity.CurrentHealth, 100f);

                // Verify HitPoint lies on the actual target capsule surface (NOT attacker origin)
                Vector3 toContactXZ = new(captured.HitPoint.x - targetGo.transform.position.x, 0f, captured.HitPoint.z - targetGo.transform.position.z);
                Assert.LessOrEqual(toContactXZ.magnitude, cap.radius + 0.04f, "Contact point must lie on actual target surface.");
                Assert.Greater(captured.HitNormal.sqrMagnitude, 0.9f, "Surface normal must be unit length.");
            }
            finally
            {
                Object.DestroyImmediate(targetGo);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        [Test]
        public void Collision_WeaponSwingJustOutsideTargetCollider_DoesNotRegisterHit()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_NearMiss");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab, bladeRadius: 0.095f);
            var (playerGo, _, equip, _, combat, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            EtherealStar.Vfx.SwordSlashVfx mainSlash = playerGo.AddComponent<EtherealStar.Vfx.SwordSlashVfx>();
            EtherealStar.Vfx.HitConfirmedSlashVfx hitSlash = playerGo.AddComponent<EtherealStar.Vfx.HitConfirmedSlashVfx>();
            combat.Configure(equip, null, null, mainSlash, null, null, null, hitSlash);

            // Place target just outside the blade's real physical envelope (blade at x ~ 0.18, r = 0.095; target at x = -0.30, r = 0.30 -> 0.085m air gap!)
            // Under the old 0.44m false-positive radius, this registered a false hit; now it MUST miss!
            GameObject nearTarget = new("NearMissTarget");
            nearTarget.transform.position = new Vector3(-0.32f, 0f, 1.35f);
            CapsuleCollider cap = nearTarget.AddComponent<CapsuleCollider>();
            cap.radius = 0.30f;
            cap.height = 1.90f;
            cap.center = new Vector3(0f, 0.95f, 0f);
            CombatTargetEntity entity = nearTarget.AddComponent<CombatTargetEntity>();
            entity.Configure(CombatFaction.Enemy, health: 100f);

            try
            {
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward));
                Physics.SyncTransforms();

                for (int i = 0; i < 40; i++)
                {
                    combat.StepWeaponCombat(1f / 60f);
                    Physics.SyncTransforms();
                }

                Assert.AreEqual(0, combat.TotalConfirmedHits, "Blade passing just outside collider MUST NOT register a hit.");
                Assert.AreEqual(100f, entity.CurrentHealth, "Near-miss target must take zero damage.");
                Assert.AreEqual(1, mainSlash.TotalSlashesPlayed, "Main Swing Slash must still play on near-miss swing.");
                Assert.AreEqual(0, hitSlash.TotalHitSlashesPlayed, "Hit-Confirmed Slash MUST NOT spawn on near miss.");
            }
            finally
            {
                Object.DestroyImmediate(nearTarget);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        [Test]
        public void Collision_BroadPhaseOverlapWithoutNarrowPhaseIntersection_DoesNotRegisterHit()
        {
            // Place a BoxCollider strictly inside the swept broad-phase bounding sphere of a horizontal blade sweep,
            // yet outside the swept blade capsule volume itself.
            GameObject boxGo = new("BroadPhaseOnlyTarget");
            boxGo.transform.position = new Vector3(0.50f, 1.00f, 0.42f);
            BoxCollider box = boxGo.AddComponent<BoxCollider>();
            box.size = new Vector3(0.40f, 0.40f, 0.40f); // occupies z in [0.22, 0.62]

            try
            {
                Vector3 prevBase = new(0.0f, 1.0f, 0.0f);
                Vector3 prevTip = new(0.9f, 1.0f, 0.0f);
                Vector3 curBase = new(0.1f, 1.0f, 0.05f);
                Vector3 curTip = new(1.0f, 1.0f, 0.05f);
                const float bladeRadius = 0.095f;

                SweptBladeCollisionUtility.ComputeSweptBroadPhaseSphere(
                    hasPrev: true, prevBase, prevTip, curBase, curTip, bladeRadius,
                    out Vector3 bpCenter, out float bpRadius);

                // Prove target IS inside broad-phase sphere!
                Bounds liveBounds = SweptBladeCollisionUtility.ComputeLiveColliderBounds(box);
                float distToBounds = Vector3.Distance(bpCenter, liveBounds.ClosestPoint(bpCenter));
                Assert.Less(distToBounds, bpRadius, "Setup invariant: target must overlap broad-phase sphere.");

                // Narrow-phase MUST reject (z gap = 0.22 - 0.05 = 0.17m > 0.095m blade radius!)
                bool hit = SweptBladeCollisionUtility.TryTestSweptBladeAgainstCollider(
                    box, true, prevBase, prevTip, curBase, curTip, bladeRadius, Vector3.right,
                    out SweptBladeContact contact, out float gap, out _, out _);

                Assert.IsFalse(hit, "Broad-phase overlap without narrow-phase intersection MUST NOT confirm a hit.");
                Assert.IsFalse(contact.Hit);
                Assert.Greater(gap, 0.05f, "Near-miss clearance gap must be positive.");
            }
            finally
            {
                Object.DestroyImmediate(boxGo);
            }
        }

        [Test]
        public void Collision_CompleteMiss_GeneratesMainSwingSlash_NeverHitConfirmedSlash()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_Whiff");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab, bladeRadius: 0.095f);
            var (playerGo, _, equip, _, combat, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            EtherealStar.Vfx.SwordSlashVfx mainSlash = playerGo.AddComponent<EtherealStar.Vfx.SwordSlashVfx>();
            EtherealStar.Vfx.HitConfirmedSlashVfx hitSlash = playerGo.AddComponent<EtherealStar.Vfx.HitConfirmedSlashVfx>();
            combat.Configure(equip, null, null, mainSlash, null, null, null, hitSlash);

            try
            {
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward));

                for (int i = 0; i < 40; i++)
                {
                    combat.StepWeaponCombat(1f / 60f);
                }

                Assert.AreEqual(0, combat.TotalConfirmedHits);
                Assert.AreEqual(1, mainSlash.TotalSlashesPlayed, "Main Swing Slash must play on complete whiff.");
                Assert.AreEqual(0, hitSlash.TotalHitSlashesPlayed, "Hit-Confirmed Slash MUST NOT spawn on complete whiff.");
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        [Test]
        public void Collision_FastWeaponSweep_DoesNotTunnelThroughTargetCollider()
        {
            GameObject targetGo = new("FastSweepTarget");
            targetGo.transform.position = new Vector3(0f, 1.0f, 0f);
            CapsuleCollider cap = targetGo.AddComponent<CapsuleCollider>();
            cap.radius = 0.25f;
            cap.height = 1.80f;
            cap.center = Vector3.zero;

            try
            {
                // Single-frame 3.6m horizontal slash: both prev (x=-1.8) and cur (x=+1.8) are far outside the target!
                Vector3 prevBase = new(-1.8f, 1.0f, -0.45f);
                Vector3 prevTip = new(-1.8f, 1.0f, +0.45f);
                Vector3 curBase = new(+1.8f, 1.0f, -0.45f);
                Vector3 curTip = new(+1.8f, 1.0f, +0.45f);
                const float bladeRadius = 0.095f;

                // Prove neither static endpoint overlaps the target
                Assert.IsFalse(SweptBladeCollisionUtility.TryTestSweptBladeAgainstCollider(
                    cap, false, prevBase, prevTip, prevBase, prevTip, bladeRadius, Vector3.right, out _, out _, out _, out _));
                Assert.IsFalse(SweptBladeCollisionUtility.TryTestSweptBladeAgainstCollider(
                    cap, false, curBase, curTip, curBase, curTip, bladeRadius, Vector3.right, out _, out _, out _, out _));

                // Subdivided swept blade MUST catch the intersection without tunneling!
                bool sweptHit = SweptBladeCollisionUtility.TryTestSweptBladeAgainstCollider(
                    cap, true, prevBase, prevTip, curBase, curTip, bladeRadius, Vector3.right,
                    out SweptBladeContact contact, out _, out _, out _);

                Assert.IsTrue(sweptHit, "Fast swept weapon movement must NOT tunnel through intersecting target.");
                Assert.IsTrue(contact.Hit);
                Assert.Less(contact.ContactPoint.x, 0f, "Contact must register on the -X entry side of the capsule.");
                Assert.Less(contact.SurfaceNormal.x, -0.8f, "Entry surface normal must point toward -X.");
                Assert.Greater(contact.AttackDirection.x, 0.9f, "AttackDirection must capture the real +X sweep motion.");
            }
            finally
            {
                Object.DestroyImmediate(targetGo);
            }
        }

        [Test]
        public void Collision_MultipleChildCollidersOnSingleTarget_GenerateSingleConfirmedHitPerSwing()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_MultiCol");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab, bladeRadius: 0.095f);
            var (playerGo, _, equip, _, combat, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            EtherealStar.Vfx.HitConfirmedSlashVfx hitSlash = playerGo.AddComponent<EtherealStar.Vfx.HitConfirmedSlashVfx>();
            combat.Configure(equip, null, null, null, null, null, null, hitSlash);

            GameObject targetRoot = new("MultiColliderEnemyRoot");
            targetRoot.transform.position = new Vector3(0.20f, 0f, 1.35f);
            CombatTargetEntity entity = targetRoot.AddComponent<CombatTargetEntity>();
            entity.Configure(CombatFaction.Enemy, health: 200f);

            GameObject torso = new("TorsoCol"); torso.transform.SetParent(targetRoot.transform, false);
            BoxCollider c1 = torso.AddComponent<BoxCollider>(); c1.center = new Vector3(0f, 1.15f, 0f); c1.size = new Vector3(0.55f, 0.70f, 0.45f);
            GameObject arm = new("ArmCol"); arm.transform.SetParent(targetRoot.transform, false);
            BoxCollider c2 = arm.AddComponent<BoxCollider>(); c2.center = new Vector3(0.10f, 1.18f, -0.10f); c2.size = new Vector3(0.45f, 0.55f, 0.45f);
            GameObject chest = new("ChestCol"); chest.transform.SetParent(targetRoot.transform, false);
            SphereCollider c3 = chest.AddComponent<SphereCollider>(); c3.center = new Vector3(0f, 1.20f, 0f); c3.radius = 0.35f;

            try
            {
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward));
                Physics.SyncTransforms();

                for (int i = 0; i < 40; i++)
                {
                    combat.StepWeaponCombat(1f / 60f);
                    Physics.SyncTransforms();
                }

                Assert.AreEqual(1, combat.TotalConfirmedHits, "Multiple child colliders across multiple active frames must produce strictly ONE hit per swing.");
                Assert.AreEqual(1, hitSlash.TotalHitSlashesPlayed, "Strictly ONE Hit-Confirmed Slash per target per swing.");
                Assert.AreEqual(175f, entity.CurrentHealth, 0.01f, "Damage must be applied strictly once (200 - 25 = 175).");
            }
            finally
            {
                Object.DestroyImmediate(targetRoot);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }

        [Test]
        public void Collision_BlockedContact_OnlyGeneratesHitSlashWhenEnabled_AndStillRequiresActualContact()
        {
            GameObject weaponPrefab = BuildMockWeaponPrefab("Weapon_BlockTest");
            WeaponDefinition weaponDef = BuildMockWeaponDef(weaponPrefab, bladeRadius: 0.095f);
            var (playerGo, _, equip, _, combat, parryCfg) = CreateTestPlayer(Vector3.zero, Quaternion.identity);
            EtherealStar.Vfx.HitConfirmedSlashVfx hitSlash = playerGo.AddComponent<EtherealStar.Vfx.HitConfirmedSlashVfx>();
            combat.Configure(equip, null, null, null, null, null, null, hitSlash);

            GameObject blocker = new("BlockingTarget");
            blocker.transform.position = new Vector3(0.20f, 0f, 1.35f);
            CapsuleCollider cap = blocker.AddComponent<CapsuleCollider>();
            cap.radius = 0.32f;
            cap.height = 1.90f;
            cap.center = new Vector3(0f, 0.95f, 0f);
            CombatTargetEntity entity = blocker.AddComponent<CombatTargetEntity>();
            entity.Configure(CombatFaction.Enemy, health: 100f, isBlocking: true);

            try
            {
                Assert.IsTrue(equip.EquipWeapon(weaponDef, dropPreviousToWorld: false));

                // 1. Default (SpawnOnBlockedHit = false): genuine blocked contact spawns 0 Hit Slashes
                hitSlash.SpawnOnBlockedHit = false;
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward));
                Physics.SyncTransforms();
                for (int i = 0; i < 45; i++) { combat.StepWeaponCombat(1f / 60f); Physics.SyncTransforms(); }
                Assert.AreEqual(0, combat.TotalConfirmedHits);
                Assert.AreEqual(0, hitSlash.TotalHitSlashesPlayed, "Blocked contact must not spawn Hit Slash when SpawnOnBlockedHit is false.");

                // 2. Enabled (SpawnOnBlockedHit = true): genuine blocked contact spawns 1 Hit Slash
                playerGo.transform.position = Vector3.zero;
                hitSlash.SpawnOnBlockedHit = true;
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward));
                Physics.SyncTransforms();
                for (int i = 0; i < 45; i++) { combat.StepWeaponCombat(1f / 60f); Physics.SyncTransforms(); }
                Assert.AreEqual(0, combat.TotalConfirmedHits, "Blocked contact still deals zero damage and is not an accepted hit.");
                Assert.AreEqual(1, hitSlash.TotalHitSlashesPlayed, "Genuine blocked contact must spawn Hit Slash when explicitly enabled.");

                // 3. Enabled (SpawnOnBlockedHit = true) but swing MISSES blocking target: 0 additional Hit Slashes!
                playerGo.transform.position = Vector3.zero;
                blocker.transform.position = new Vector3(4.0f, 0f, 1.35f);
                Physics.SyncTransforms();
                Assert.IsTrue(combat.TryHandleEquippedPrimaryAttack(Vector3.forward));
                for (int i = 0; i < 45; i++) { combat.StepWeaponCombat(1f / 60f); Physics.SyncTransforms(); }
                Assert.AreEqual(1, hitSlash.TotalHitSlashesPlayed, "Missed swing against a blocking target must NOT spawn blocked Hit Slash.");
            }
            finally
            {
                Object.DestroyImmediate(blocker);
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }
    }
}
