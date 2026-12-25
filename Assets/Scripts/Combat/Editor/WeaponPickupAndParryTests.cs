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

        private static WeaponDefinition BuildMockWeaponDef(GameObject prefab)
        {
            WeaponDefinition def = ScriptableObject.CreateInstance<WeaponDefinition>();
            def.weaponId = "RunedCleaverSword";
            def.displayName = "Runed Cleaver";
            def.equippedPrefab = prefab;
            def.preferredSlot = WeaponHandSlot.RightHand;
            def.bladeHitRadius = 0.45f;
            return def;
        }

        private static (GameObject playerGo, HumanoidWeaponMount mount, CharacterEquipmentController equip, CharacterParryController parry, CharacterWeaponCombatController combat, ParryConfig parryCfg) CreateTestPlayer(Vector3 pos, Quaternion rot)
        {
            GameObject go = new("TestPlayer");
            go.transform.SetPositionAndRotation(pos, rot);

            // Minimal Mixamo-compatible hand hierarchy so HumanoidWeaponMount resolves exact sockets without an FBX asset
            GameObject hand = new("RightHand");
            hand.transform.SetParent(go.transform, false);
            hand.transform.localPosition = new Vector3(0.32f, 1.12f, 0.48f);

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

        private static (GameObject npcGo, HumanoidNpcBrain brain, HumanoidNpcMotor motor, HumanoidNpcCombatExecutor exec, HumanoidNpcCombatConfig cfg) CreateTestNpc(Vector3 pos, Quaternion rot)
        {
            GameObject go = new("TestSparringNpc");
            go.transform.SetPositionAndRotation(pos, rot);

            CapsuleCollider cc = go.AddComponent<CapsuleCollider>();
            cc.radius = 0.34f;
            cc.height = 1.95f;
            cc.center = new Vector3(0f, 0.975f, 0f);

            HumanoidNpcCombatConfig cfg = HumanoidNpcCombatConfig.CreateRuntimeDefault();
            cfg.locomotion.groundLayers = 0;

            HumanoidNpcMotor motor = go.AddComponent<HumanoidNpcMotor>();
            HumanoidNpcAnimationDriver anim = go.AddComponent<HumanoidNpcAnimationDriver>();
            HumanoidNpcCombatExecutor exec = go.AddComponent<HumanoidNpcCombatExecutor>();
            HumanoidNpcBrain brain = go.AddComponent<HumanoidNpcBrain>();

            brain.Configure(cfg, motor, exec, anim);
            brain.EnsureInitialized();
            return (go, brain, motor, exec, cfg);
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
            var (npcGo, _, _, exec, npcCfg) = CreateTestNpc(new Vector3(0f, 0f, 1.35f), Quaternion.Euler(0f, 180f, 0f));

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
            var (npcGo, _, motor, exec, npcCfg) = CreateTestNpc(new Vector3(0f, 0f, 1.55f), Quaternion.Euler(0f, 180f, 0f));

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
            var (npcGo, _, _, exec, npcCfg) = CreateTestNpc(new Vector3(0f, 0f, 1.55f), Quaternion.Euler(0f, 180f, 0f));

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
            var (npcGo, _, _, exec, npcCfg) = CreateTestNpc(new Vector3(0f, 0f, 1.75f), Quaternion.Euler(0f, 180f, 0f));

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
                Object.DestroyImmediate(playerGo);
                Object.DestroyImmediate(weaponPrefab);
                Object.DestroyImmediate(weaponDef);
                Object.DestroyImmediate(parryCfg);
            }
        }
    }
}
