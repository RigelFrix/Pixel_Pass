using System;
using EtherealStar.CameraRig;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.DevGym;
using EtherealStar.DevGym.Editor;
using EtherealStar.Locomotion;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace EtherealStar.Combat.Tests
{
    /// <summary>
    /// Comprehensive deterministic EditMode regression test suite covering all 20 Dual Combat
    /// Discipline verification scenarios (Unarmed Mobility vs. Armed Defense):
    /// 1-5.  Initial stance, Tab weapon equip/unequip without world pickup, repeated toggle safety, mount parity.
    /// 6-13. Unarmed vs. Armed capability enforcement at actual controller entry points (traversal,
    ///       climbing, vaulting, ledge hang/pull-up/push-off, wall jump, Evolved Sprint, Dodge Drive,
    ///       controlled combat footwork, compact grounded defensive evasions, aerial dodge rejection).
    /// 14-17. Parry, sword attacks, unarmed attacks &amp; aerial counterattack routing + stale-state cleanup.
    /// 18-19. Safe transition during Evolved Sprint / open Dodge Drive + explicit unsafe-state rejection
    ///        with ZERO delayed input queuing.
    /// 20.    DevGym pickup/drop toggle decoupling while preserving reusable WorldWeaponPickup and
    ///        Unarmed Perfect Dodge / Dodge Drive follow-up flow.
    /// </summary>
    public sealed class DualCombatDisciplineTests
    {
        private sealed class MockDodgeThreat : IDodgeableThreat
        {
            public bool WindowOpen = true;
            public int AttackId = 42;
            public Vector3 ThreatWorldPos = new(0f, 1f, 3f);
            public int NotifiedDodgedCount;

            public bool TryQueryPerfectDodgeWindow(Vector3 defenderPos, float maxRange, out DodgeThreatInfo info)
            {
                if (!WindowOpen)
                {
                    info = default;
                    return false;
                }

                info = new DodgeThreatInfo
                {
                    AttackId = AttackId,
                    ThreatWorldPos = ThreatWorldPos,
                    PreferMirrorDodge = false,
                    RequiresDisplacement = false,
                    WindowProgress01 = 0.5f
                };
                return true;
            }

            public void NotifyAttackDodged(int attackId)
            {
                NotifiedDodgedCount++;
            }
        }

        private sealed class MockCounterProjectile : ICounterableProjectileThreat
        {
            public bool TryQueryCounterableProjectile(Vector3 playerPos, float maxRange, out CounterProjectileInfo info)
            {
                info = new CounterProjectileInfo
                {
                    AttackId = 99,
                    Projectile = null,
                    ShooterTransform = null,
                    ShooterAimPoint = playerPos + Vector3.forward * 14f,
                    ProjectileWorldPos = playerPos + Vector3.forward * 2.5f + Vector3.up * 0.4f,
                    ProjectileSurfaceRadius = 0.45f,
                    ReturnSpeed = 24f,
                    WindowProgress01 = 0.4f
                };
                return true;
            }

            public void NotifyProjectileCounterCaught(int attackId) { }
            public void NotifyCounterProjectileHit(int attackId, Vector3 hitPoint) { }
        }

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

        private static WeaponDefinition BuildMockWeaponDef(GameObject prefab, string id = "RunedCleaverSword")
        {
            WeaponDefinition def = ScriptableObject.CreateInstance<WeaponDefinition>();
            def.weaponId = id;
            def.displayName = id;
            def.equippedPrefab = prefab;
            def.preferredSlot = WeaponHandSlot.RightHand;
            def.bladeHitRadius = 0.095f;
            return def;
        }

        private static Transform AddMockRightHandHierarchy(GameObject root)
        {
            GameObject hand = new("RightHand");
            hand.transform.SetParent(root.transform, false);
            hand.transform.localPosition = new Vector3(0.18f, 1.08f, 0.35f);
            hand.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);

            string[] fingers = { "RightHandIndex1", "RightHandMiddle1", "RightHandPinky1", "RightHandThumb1" };
            for (int i = 0; i < fingers.Length; i++)
            {
                GameObject f = new(fingers[i]);
                f.transform.SetParent(hand.transform, false);
            }
            return hand.transform;
        }

        private static CharacterAnimationLibrary BuildMockAnimationLibrary(out AnimationClip sharedClip)
        {
            sharedClip = new AnimationClip { name = "MockClip" };
            AnimationCurve dummy = AnimationCurve.Linear(0f, 0f, 0.8f, 0f);
            sharedClip.SetCurve(string.Empty, typeof(Transform), "localPosition.x", dummy);

            CharacterAnimationLibrary lib = ScriptableObject.CreateInstance<CharacterAnimationLibrary>();
            lib.idle = sharedClip;
            lib.jog = sharedClip;
            lib.run = sharedClip;
            lib.sprint = sharedClip;
            lib.jump = sharedClip;
            lib.jumpIdle = sharedClip;
            lib.jumpWalk = sharedClip;
            lib.roll = sharedClip;
            lib.blockCenter = sharedClip;
            lib.dodgeDuck = sharedClip;
            lib.dodgeDuckAlt = sharedClip;
            lib.dodgeLimbo = sharedClip;
            lib.dodgeStepFwdDiag = sharedClip;
            lib.dodgeSkid = sharedClip;
            lib.dodgeMacaco = sharedClip;
            lib.lockDiveTwistFlip = sharedClip;
            lib.lockPerfectJump = sharedClip;
            lib.lockAirCorkscrew = sharedClip;
            lib.lockAirCorkscrewStart = sharedClip;
            lib.lockAirCorkscrewLand = sharedClip;
            lib.lockAirEvade = sharedClip;
            lib.lowKick = new GroundKickClipData { clip = sharedClip, contactTime = 0.15f, chainTime = 0.25f };
            lib.highKick = new GroundKickClipData { clip = sharedClip, contactTime = 0.15f, chainTime = 0.25f };
            lib.comboTornadoKick = sharedClip;
            lib.groundedTornadoKick = sharedClip;
            lib.runningFlipKick = sharedClip;
            lib.dekuSmashPunch = sharedClip;
            lib.perfectCounterThrow = sharedClip;
            lib.climbGrab = sharedClip;
            lib.climbWallGrab = sharedClip;
            lib.climbHang = sharedClip;
            lib.climbIdle = sharedClip;
            lib.climbWall = sharedClip;
            lib.climbUp = sharedClip;
            lib.climbVault = sharedClip;
            lib.ledgePushOff = sharedClip;
            return lib;
        }

        private sealed class DisciplineRigFixture : IDisposable
        {
            public readonly GameObject PlayerGo;
            public readonly GameObject WeaponPrefab;
            public readonly WeaponDefinition WeaponDef;
            public readonly CharacterLocomotionConfig LocoConfig;
            public readonly CharacterAnimationLibrary AnimLibrary;
            public readonly AnimationClip SharedClip;
            public readonly CharacterLocomotionState LocoState;
            public readonly CharacterLocomotionController LocoController;
            public readonly HumanoidWeaponMount Mount;
            public readonly CharacterEquipmentController Equipment;
            public readonly CharacterCombatStanceController Stance;
            public readonly PlayerInputRouter Router;
            public readonly CharacterParryController Parry;
            public readonly CharacterWeaponCombatController WeaponCombat;
            public readonly CharacterCombatCoordinator Coordinator;
            public readonly PoseInertiaBridge PoseInertia;
            public readonly CharacterStrideClock StrideClock;
            public readonly MoveDirectionClassifier Direction;
            public readonly MoveStopController StopLoco;
            public readonly MoveTurn180Controller TurnLoco;
            public readonly MoveLandingController LandingLoco;
            public readonly MoveJumpController JumpLoco;
            public readonly MoveRollController RollLoco;
            public readonly MoveDodgeController DodgeLoco;
            public readonly CharacterAttackController AttackLoco;
            public readonly ProjectileCounterController CounterLoco;
            public readonly ClimbSurfaceProbe ClimbProbe;
            public readonly LedgeHangController LedgeHangLoco;
            public readonly LedgeVaultController LedgeVaultLoco;
            public readonly ClimbTraversalController ClimbLoco;

            public DisciplineRigFixture()
            {
                PlayerGo = new GameObject("DisciplineTestPlayer");
                AddMockRightHandHierarchy(PlayerGo);

                WeaponPrefab = BuildMockWeaponPrefab("MockRunedCleaver");
                WeaponDef = BuildMockWeaponDef(WeaponPrefab, "RunedCleaverSword");

                LocoConfig = ScriptableObject.CreateInstance<CharacterLocomotionConfig>();
                LocoConfig.enableClimbing = true;
                LocoConfig.enableLedgeHang = true;
                LocoConfig.enableLedgeVault = true;
                LocoConfig.enableLedgePullUp = true;

                AnimLibrary = BuildMockAnimationLibrary(out SharedClip);
                LocoState = new CharacterLocomotionState
                {
                    MoveDir = Vector3.forward,
                    ActiveCapabilities = CombatStanceCapabilities.CreateUnarmedDefault()
                };

                Mount = PlayerGo.AddComponent<HumanoidWeaponMount>();
                Mount.ResolveBonesAndSockets(forceRefresh: true);

                Equipment = PlayerGo.AddComponent<CharacterEquipmentController>();
                Equipment.Configure(Mount, WeaponDef);
                Equipment.ConfigureDevGymToggleMode(WeaponDef, allowWorldPickupInput: false, allowDropInput: false, showPickupPrompt: false);

                Stance = PlayerGo.AddComponent<CharacterCombatStanceController>();
                Router = PlayerGo.AddComponent<PlayerInputRouter>();
                Parry = PlayerGo.AddComponent<CharacterParryController>();
                WeaponCombat = PlayerGo.AddComponent<CharacterWeaponCombatController>();
                Coordinator = PlayerGo.AddComponent<CharacterCombatCoordinator>();
                LocoController = PlayerGo.AddComponent<CharacterLocomotionController>();

                ParryConfig parryCfg = ParryConfig.CreateRuntimeDefault();
                Stance.Configure(Equipment, Parry, WeaponCombat);
                Router.Configure(Stance, blockOverUI: true, useRmbParry: true, altParryKey: Key.C, unarmedRmbDodge: false, useWeaponToggle: true, toggleKey: Key.Tab);
                Parry.Configure(parryCfg, Equipment, null, Router, Stance);
                WeaponCombat.Configure(Equipment, Parry, null, null, null, null, null, null, Stance);
                Coordinator.Configure(Stance, WeaponCombat, Parry, null);
                LocoController.ConfigureTestStateForUnitTest(LocoState, LocoConfig, Stance);

                PoseInertia = new PoseInertiaBridge();
                StrideClock = new CharacterStrideClock(PoseInertia, LocoState, AnimLibrary);
                Direction = new MoveDirectionClassifier(LocoState, LocoConfig, PoseInertia);
                StopLoco = new MoveStopController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StrideClock);
                TurnLoco = new MoveTurn180Controller(LocoState, LocoConfig, AnimLibrary, PoseInertia, StrideClock, Direction);
                LandingLoco = new MoveLandingController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StrideClock);
                JumpLoco = new MoveJumpController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StrideClock, StopLoco, TurnLoco, LandingLoco);
                RollLoco = new MoveRollController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StrideClock, StopLoco, TurnLoco, LandingLoco);
                DodgeLoco = new MoveDodgeController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StopLoco, TurnLoco, LandingLoco, StrideClock);
                AttackLoco = new CharacterAttackController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StrideClock);
                CounterLoco = new ProjectileCounterController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StopLoco, TurnLoco, LandingLoco);

                // Synthetic step/wall height sampler: flat ground at y=0 for z<0.6m, 2.2m wall for z>=0.6m
                ClimbProbe = new ClimbSurfaceProbe((x, z, refY) => z >= 0.6f ? 2.2f : 0f, landingInset: 0.45f, standOff: 0.40f);
                LedgeHangLoco = new LedgeHangController(LocoState, LocoConfig, AnimLibrary, PoseInertia, ClimbProbe, StrideClock, LandingLoco);
                LedgeVaultLoco = new LedgeVaultController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StrideClock, ClimbProbe);
                ClimbLoco = new ClimbTraversalController(LocoState, LocoConfig, AnimLibrary, PoseInertia, StrideClock, ClimbProbe, JumpLoco);
            }

            public RoutedPlayerInputResult PressTab(bool rmbAlsoPressed = false)
            {
                var snap = new RawPlayerInputSnapshot
                {
                    PointerInsideScreen = true,
                    PointerOverUi = false,
                    WeaponTogglePressedThisFrame = true,
                    RmbPressedThisFrame = rmbAlsoPressed,
                    RmbHeld = rmbAlsoPressed
                };
                return Router.StepRoutingWithLiveStance(in snap);
            }

            public void Dispose()
            {
                CameraOrbitInputRegistry.Clear();
                Object.DestroyImmediate(PlayerGo);
                Object.DestroyImmediate(WeaponPrefab);
                Object.DestroyImmediate(WeaponDef);
                Object.DestroyImmediate(LocoConfig);
                Object.DestroyImmediate(AnimLibrary);
                Object.DestroyImmediate(SharedClip);
            }
        }

        private static ClimbLedgeHit BuildSyntheticLedgeHit(float topY = 2.2f, float baseY = 0f)
        {
            return new ClimbLedgeHit
            {
                TopY = topY,
                BaseY = baseY,
                Dy = topY - baseY,
                Height = topY - baseY,
                Dist = 0.65f,
                LipX = 0f,
                LipZ = 0.65f,
                TopX = 0f,
                TopZ = 1.10f,
                WallIn = Vector3.forward,
                WallOut = Vector3.back,
                WallYaw = 0f
            };
        }

        // 1. Player begins in the configured initial stance.
        [Test]
        public void T01_InitialStance_BeginsUnarmedWithUnarmedCapabilities()
        {
            using var fx = new DisciplineRigFixture();

            Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance);
            Assert.IsTrue(fx.Stance.IsUnarmed);
            Assert.IsFalse(fx.Stance.IsArmed);
            Assert.IsFalse(fx.Equipment.HasEquippedWeapon);
            Assert.IsFalse(fx.Mount.HasAnyEquippedWeapon);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canEvolvedSprint);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canDodgeDrive);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canUseUnarmedCombo);
            Assert.IsFalse(fx.LocoState.ActiveCapabilities.canParry);
            Assert.IsFalse(fx.LocoState.ActiveCapabilities.canUseWeaponCombo);
        }

        // 2. Tab equips the configured weapon (and routes same-frame inputs as Armed with zero lag).
        [Test]
        public void T02_TabToggle_EquipsConfiguredWeapon_AndRoutesSameFrameInputsAsArmed()
        {
            using var fx = new DisciplineRigFixture();
            Assert.AreEqual(Key.Tab, fx.Router.WeaponToggleKey);

            RoutedPlayerInputResult res = fx.PressTab(rmbAlsoPressed: true);

            Assert.IsTrue(res.TriggerWeaponToggle);
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);
            Assert.IsTrue(fx.Equipment.HasEquippedWeapon);
            Assert.AreSame(fx.WeaponDef, fx.Equipment.EquippedWeapon);
            Assert.IsTrue(fx.Mount.HasAnyEquippedWeapon);
            Assert.IsFalse(fx.LocoState.ActiveCapabilities.canEvolvedSprint);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canParry);
            Assert.IsTrue(res.TriggerParry, "Same-frame RMB alongside Tab->Armed must already route as Armed parry.");
            Assert.IsFalse(res.OrbitActive);
        }

        // 3. Tab unequips without dropping a physical pickup.
        [Test]
        public void T03_TabToggle_UnequipsWithoutSpawningWorldPickup_AndRestoresUnarmed()
        {
            using var fx = new DisciplineRigFixture();
            int pickupsBefore = WorldWeaponPickup.AllActive.Count;

            fx.PressTab();
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);

            fx.PressTab();
            Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance);
            Assert.IsFalse(fx.Equipment.HasEquippedWeapon);
            Assert.IsNull(fx.Equipment.EquippedWeapon);
            Assert.IsFalse(fx.Mount.HasAnyEquippedWeapon);
            Assert.AreEqual(pickupsBefore, WorldWeaponPickup.AllActive.Count, "Tab unequip must NEVER spawn a WorldWeaponPickup.");
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canEvolvedSprint);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canDodgeDrive);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canLedgeHang);
        }

        // 4. Repeated toggles do not duplicate weapons.
        [Test]
        public void T04_RepeatedTabToggles_NeverDuplicateMountedWeaponInstances()
        {
            using var fx = new DisciplineRigFixture();
            Transform rightSocket = fx.Mount.RightHandSocket;
            Assert.IsNotNull(rightSocket);

            for (int cycle = 0; cycle < 6; cycle++)
            {
                fx.PressTab();
                Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance, $"Cycle {cycle} equip");
                Assert.AreEqual(1, rightSocket.childCount, $"Cycle {cycle} must have exactly 1 mounted weapon instance.");

                fx.PressTab();
                Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance, $"Cycle {cycle} unequip");
                Assert.AreEqual(0, rightSocket.childCount, $"Cycle {cycle} must leave 0 mounted weapon instances.");
            }
        }

        // 5. Weapon mount always has the correct state.
        [Test]
        public void T05_WeaponMount_AlwaysMatchesEquipmentAndStanceState()
        {
            using var fx = new DisciplineRigFixture();

            Assert.IsFalse(fx.Mount.HasAnyEquippedWeapon);
            Assert.IsNull(fx.Mount.EquippedRightWeapon);
            Assert.IsFalse(fx.Equipment.TryGetActiveBladeSegment(out _, out _));

            fx.PressTab();
            Assert.IsTrue(fx.Mount.HasAnyEquippedWeapon);
            Assert.IsNotNull(fx.Mount.EquippedRightWeapon);
            Assert.IsTrue(fx.Equipment.TryGetActiveBladeSegment(out Vector3 b0, out Vector3 b1));
            Assert.Greater(Vector3.Distance(b0, b1), 0.25f);

            fx.PressTab();
            Assert.IsFalse(fx.Mount.HasAnyEquippedWeapon);
            Assert.IsNull(fx.Mount.EquippedRightWeapon);
            Assert.IsFalse(fx.Equipment.TryGetActiveBladeSegment(out _, out _));
        }

        // 6. Unarmed permits existing climbing and traversal.
        [Test]
        public void T06_Unarmed_PermitsTraversalWallJumpAndClimbingCapabilities()
        {
            using var fx = new DisciplineRigFixture();
            CombatStanceCapabilities caps = fx.LocoState.ActiveCapabilities;

            Assert.IsTrue(caps.canClimb);
            Assert.IsTrue(caps.canLedgeHang);
            Assert.IsTrue(caps.canLedgePullUp);
            Assert.IsTrue(caps.canLedgePushOff);
            Assert.IsTrue(caps.canVault);
            Assert.IsTrue(caps.canWallJump);
            Assert.IsTrue(caps.canJump);

            ClimbLedgeHit vaultHit = BuildSyntheticLedgeHit(topY: 0.78f, baseY: 0f);
            Assert.IsTrue(fx.LedgeVaultLoco.StartVault(null, fx.PlayerGo.transform, null, in vaultHit),
                "Unarmed must allow LedgeVaultController.StartVault.");
            fx.LocoState.Vaulting = false;

            ClimbLedgeHit ledgeHit = BuildSyntheticLedgeHit(topY: 2.2f, baseY: 0f);
            Assert.IsTrue(fx.LedgeHangLoco.StartGrab(null, fx.PlayerGo.transform, null, in ledgeHit),
                "Unarmed must allow LedgeHangController.StartGrab.");
            fx.LocoState.LedgeHanging = false;

            ClimbLedgeHit wallHit = BuildSyntheticLedgeHit(topY: 4.5f, baseY: 0f);
            Assert.IsTrue(fx.ClimbLoco.StartWallGrab(null, fx.PlayerGo.transform, null, in wallHit),
                "Unarmed must allow ClimbTraversalController.StartWallGrab.");
        }

        // 7. Armed rejects climbing and traversal at actual controller entry points.
        [Test]
        public void T07_Armed_RejectsClimbingVaultingLedgeHangAndWallJumpAtEntryPoints()
        {
            using var fx = new DisciplineRigFixture();
            fx.PressTab();
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);

            CombatStanceCapabilities caps = fx.LocoState.ActiveCapabilities;
            Assert.IsFalse(caps.canClimb);
            Assert.IsFalse(caps.canLedgeHang);
            Assert.IsFalse(caps.canLedgePullUp);
            Assert.IsFalse(caps.canLedgePushOff);
            Assert.IsFalse(caps.canVault);
            Assert.IsFalse(caps.canWallJump);

            ClimbLedgeHit vaultHit = BuildSyntheticLedgeHit(topY: 0.78f, baseY: 0f);
            ClimbLedgeHit ledgeHit = BuildSyntheticLedgeHit(topY: 2.2f, baseY: 0f);
            ClimbLedgeHit wallHit = BuildSyntheticLedgeHit(topY: 4.5f, baseY: 0f);

            Assert.IsFalse(fx.LedgeVaultLoco.TryAttach(null, fx.PlayerGo.transform, null, Vector3.forward, false, false, true));
            Assert.IsFalse(fx.LedgeVaultLoco.StartVault(null, fx.PlayerGo.transform, null, in vaultHit));
            Assert.IsFalse(fx.LedgeHangLoco.TryAttach(null, fx.PlayerGo.transform, null, Vector3.forward, false, false, true));
            Assert.IsFalse(fx.LedgeHangLoco.StartGrab(null, fx.PlayerGo.transform, null, in ledgeHit));
            Assert.IsFalse(fx.ClimbLoco.TryAttach(null, fx.PlayerGo.transform, null, Vector3.forward, false, false, true));
            Assert.IsFalse(fx.ClimbLoco.StartWallGrab(null, fx.PlayerGo.transform, null, in wallHit));
            Assert.IsFalse(fx.ClimbLoco.StartClimbUp(null, fx.PlayerGo.transform, in ledgeHit, fromWall: false));

            // Even if hypothetically already in hang/climb state, Pull-Up / Push-Off / Wall-Jump are rejected while Armed
            fx.LocoState.LedgeHanging = true;
            fx.LocoState.LedgeHangStage = LedgeHangStage.Hang;
            fx.LocoState.LedgeWallIn = Vector3.forward;
            Assert.IsFalse(fx.LedgeHangLoco.OnJumpPressed(null, fx.PlayerGo.transform, null, Vector3.back), "Armed must reject Ledge Push-Off / Wall-Jump.");
            Assert.IsFalse(fx.LedgeHangLoco.OnJumpPressed(null, fx.PlayerGo.transform, null, Vector3.forward), "Armed must reject Ledge Pull-Up.");
            fx.LocoState.LedgeHanging = false;

            fx.LocoState.Climbing = true;
            fx.LocoState.ClimbMode = ClimbMode.Wall;
            fx.LocoState.ClimbWallIn = Vector3.forward;
            Assert.IsFalse(fx.ClimbLoco.OnJumpPressed(null, fx.PlayerGo.transform, null, Vector3.back, hasLockTarget: false, setRootPos: null), "Armed must reject Wall-Kick jump.");
        }

        // 8. Unarmed permits Evolved Sprint.
        [Test]
        public void T08_Unarmed_PermitsEvolvedSprintAndDodgeDriveEvolution()
        {
            using var fx = new DisciplineRigFixture();
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canEvolvedSprint);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canDodgeDriveSprintEvolution);

            fx.LocoState.Dodging = true;
            fx.LocoState.DodgeMode = DodgeMode.PerfectSkid;
            fx.LocoState.OpenPerfectDodgeFollowUp(fx.LocoConfig.perfectDodgeFollowUpWindow);

            bool evolved = fx.DodgeLoco.CancelIntoEvolvedSprint(null, fx.PlayerGo.transform, Vector3.forward, null, null);
            Assert.IsTrue(evolved, "Unarmed must permit Dodge Drive double-tap into Evolved Sprint.");
            Assert.IsTrue(fx.LocoState.GaitEvolved);
            Assert.IsTrue(fx.LocoState.DodgeDriveSprintActive);
            Assert.GreaterOrEqual(fx.LocoState.SpeedMeter, fx.LocoConfig.sprintSpeed * 0.90f);
        }

        // 9. Armed rejects Evolved Sprint.
        [Test]
        public void T09_Armed_RejectsEvolvedSprintAndDodgeDriveEvolution()
        {
            using var fx = new DisciplineRigFixture();
            fx.PressTab();

            Assert.IsFalse(fx.LocoState.ActiveCapabilities.canEvolvedSprint);
            Assert.IsFalse(fx.LocoState.ActiveCapabilities.canDodgeDriveSprintEvolution);

            fx.LocoState.Dodging = true;
            fx.LocoState.DodgeMode = DodgeMode.DodgeRoll;
            fx.LocoState.PerfectDodgeFollowUpT = 2.0f;

            bool evolved = fx.DodgeLoco.CancelIntoEvolvedSprint(null, fx.PlayerGo.transform, Vector3.forward, null, null);
            Assert.IsFalse(evolved, "Armed must reject Evolved Sprint evolution at the controller entry point.");
            Assert.IsFalse(fx.LocoState.GaitEvolved);
            Assert.IsFalse(fx.LocoState.DodgeDriveSprintActive);
        }

        // 10. Armed rejects Dodge Drive, Perfect Dodge, and Handstand Dive.
        [Test]
        public void T10_Armed_RejectsDodgeDrivePerfectDodgeAndHandstandDive()
        {
            using var fx = new DisciplineRigFixture();
            fx.PressTab();
            Assert.IsFalse(fx.LocoState.ActiveCapabilities.canDodgeDrive);
            Assert.IsFalse(fx.LocoState.ActiveCapabilities.canPerfectDodge);
            Assert.IsFalse(fx.LocoState.ActiveCapabilities.canUseHandstandDive);

            var threat = new MockDodgeThreat();
            string reason = fx.DodgeLoco.RejectReason(
                hasLockTarget: false,
                wantDirectionalStep: true,
                hasIncomingThreat: true,
                incomingAttackId: threat.AttackId,
                out DodgeMode planned);

            Assert.IsNull(reason, "Armed directional Shift should fall back to compact grounded defensive roll, not fail dead.");
            Assert.AreEqual(DodgeMode.DodgeRoll, planned, "Armed must NEVER plan PerfectSkid, DirectionalStep, PerfectDuck, or PerfectMacaco.");

            int perfectEvents = 0;
            fx.DodgeLoco.PerfectDodgeConfirmed += _ => perfectEvents++;
            bool started = fx.DodgeLoco.Request(null, fx.PlayerGo.transform, Vector3.forward * 3f, Vector3.right, false, threat, null, null);
            Assert.IsTrue(started);
            Assert.AreEqual(DodgeMode.DodgeRoll, fx.LocoState.DodgeMode);
            Assert.IsFalse(fx.LocoState.DodgeIsPerfect);
            Assert.IsFalse(fx.LocoState.HasPerfectDodgeFollowUp);
            Assert.AreEqual(0, perfectEvents, "Armed dodge must NEVER fire PerfectDodgeConfirmed.");
            Assert.AreEqual(0, threat.NotifiedDodgedCount);
        }

        // 11. Unarmed retains Dodge Drive, Perfect Dodge, Handstand Dive, and aerial dodges.
        [Test]
        public void T11_Unarmed_RetainsDodgeDrivePerfectDodgeAndAerialChains()
        {
            using var fx = new DisciplineRigFixture();
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canDodgeDrive);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canPerfectDodge);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canAirDodge);
            Assert.IsTrue(fx.LocoState.ActiveCapabilities.canUseHandstandDive);

            var threat = new MockDodgeThreat();
            int perfectEvents = 0;
            fx.DodgeLoco.PerfectDodgeConfirmed += _ => perfectEvents++;

            bool started = fx.DodgeLoco.Request(null, fx.PlayerGo.transform, Vector3.forward * 3f, Vector3.right, false, threat, null, null);
            Assert.IsTrue(started);
            Assert.IsTrue(fx.LocoState.DodgeIsPerfect);
            Assert.IsTrue(fx.LocoState.HasPerfectDodgeFollowUp, "Unarmed Perfect Dodge must open Dodge Drive.");
            Assert.AreEqual(1, perfectEvents);
            Assert.AreEqual(1, threat.NotifiedDodgedCount);

            // With Dodge Drive active and no incoming threat, directional dodge plans Handstand Dive (PerfectMacaco)
            fx.LocoState.Dodging = false;
            string diveReason = fx.DodgeLoco.RejectReason(false, true, false, 0, out DodgeMode divePlanned);
            Assert.IsNull(diveReason);
            Assert.AreEqual(DodgeMode.PerfectMacaco, divePlanned, "Unarmed with active Dodge Drive must retain Handstand Dive.");
        }

        // 12. Armed retains normal walking, controlled combat footwork, and normal jumping.
        [Test]
        public void T12_Armed_RetainsNormalWalkingControlledFootworkAndJump()
        {
            using var fx = new DisciplineRigFixture();
            fx.PressTab();
            CombatStanceCapabilities armed = fx.LocoState.ActiveCapabilities;
            CombatStanceCapabilities unarmed = CombatStanceCapabilities.CreateUnarmedDefault();

            Assert.IsTrue(armed.canRun);
            Assert.IsTrue(armed.canJump);
            Assert.IsNull(fx.JumpLoco.RejectReason(hasLockTarget: false), "Armed must still allow grounded normal jump.");

            float armedWalk = fx.LocoConfig.jogSpeed * armed.walkSpeedMultiplier;
            float armedRun = fx.LocoConfig.runSpeed * armed.runSpeedMultiplier;
            Assert.Greater(armedWalk, 3.0f, "Armed character must not feel stationary.");
            Assert.Less(armedWalk, fx.LocoConfig.jogSpeed * unarmed.walkSpeedMultiplier);
            Assert.Less(armedRun, fx.LocoConfig.turn180SpeedMin, "Armed top footwork speed stays below high-speed 180-stagger threshold.");
            Assert.Greater(armed.accelerationMultiplier, 1.0f);
            Assert.Greater(armed.turnResponsivenessMultiplier, 1.0f);
            Assert.Greater(armed.defensiveResponsivenessMultiplier, 1.0f);
        }

        // 13. Armed retains compact grounded defensive evasions and blocks aerial dodges.
        [Test]
        public void T13_Armed_RetainsCompactGroundedDefensiveEvasions_AndBlocksAerialDodges()
        {
            using var fx = new DisciplineRigFixture();
            fx.PressTab();
            CombatStanceCapabilities armed = fx.LocoState.ActiveCapabilities;

            Assert.IsTrue(armed.canGroundDodge);
            Assert.IsTrue(armed.canFreeRoamRoll);
            Assert.IsFalse(armed.canAirDodge);
            Assert.Less(armed.groundDodgeDistanceMultiplier, 0.75f, "Armed grounded evasion distance must be compact.");

            Assert.IsNull(fx.RollLoco.RejectReason(hasLockTarget: false));
            Assert.IsNull(fx.RollLoco.RejectReason(hasLockTarget: true));

            string blockReason = fx.DodgeLoco.RejectReason(hasLockTarget: true, wantDirectionalStep: false, hasIncomingThreat: false, incomingAttackId: 0, out DodgeMode blockMode);
            Assert.IsNull(blockReason);
            Assert.AreEqual(DodgeMode.CenterBlock, blockMode);

            // Aerial dodge chains & Twist Flip / Perfect Jump are rejected at MoveRollController entry points
            fx.LocoState.Rolling = true;
            fx.LocoState.RollFromLock = true;
            fx.LocoState.RollBranchedFlip = true;
            fx.LocoState.RollDur = 0.8f;
            fx.LocoState.RollTimer = 0.35f;
            Assert.IsFalse(fx.RollLoco.CanChainAirCorkscrew());
            Assert.IsFalse(fx.RollLoco.CanChainFlipToDiveRoll());
            fx.LocoState.RollAirCorkscrew = true;
            Assert.IsFalse(fx.RollLoco.CanChainAirEvade());
            fx.LocoState.Rolling = false;
            Assert.IsFalse(fx.RollLoco.RequestPerfectTwistFlip(null, fx.PlayerGo.transform, Vector3.forward, airbornePerfectDodge: false));
            Assert.IsFalse(fx.RollLoco.RequestPerfectJumpDodge(null, fx.PlayerGo.transform, Vector3.forward * 3f));
        }

        // 14. Parry is available only in the Armed stance.
        [Test]
        public void T14_Parry_AvailableOnlyInArmedStance()
        {
            using var fx = new DisciplineRigFixture();

            var rmb = new RawPlayerInputSnapshot { PointerInsideScreen = true, RmbPressedThisFrame = true, RmbHeld = true };
            var keyC = new RawPlayerInputSnapshot { PointerInsideScreen = true, SecondaryParryPressedThisFrame = true };

            Assert.IsFalse(fx.Router.StepRoutingWithLiveStance(in rmb).TriggerParry);
            Assert.IsFalse(fx.Router.StepRoutingWithLiveStance(in keyC).TriggerParry);
            Assert.IsFalse(fx.Parry.TryTriggerParry(), "Unarmed TryTriggerParry must reject.");

            fx.PressTab();
            Assert.IsTrue(fx.Router.StepRoutingWithLiveStance(in rmb).TriggerParry);
            Assert.IsTrue(fx.Router.StepRoutingWithLiveStance(in keyC).TriggerParry);
            Assert.IsTrue(fx.Parry.TryTriggerParry(), "Armed TryTriggerParry must succeed.");
            Assert.AreEqual(ParryPhase.PerfectWindow, fx.Parry.Phase);
        }

        // 15. Sword attacks are available only in the Armed stance.
        [Test]
        public void T15_SwordAttacks_AvailableOnlyInArmedStance()
        {
            using var fx = new DisciplineRigFixture();

            Assert.IsFalse(fx.WeaponCombat.TryHandleEquippedPrimaryAttack(Vector3.forward), "Unarmed must reject weapon attacks.");

            fx.PressTab();
            CombatPrimaryAttackRoute route = fx.Coordinator.TryHandlePrimaryAttack(
                fx.AttackLoco,
                null,
                fx.PlayerGo.transform,
                Vector3.forward,
                Vector3.forward,
                hasLockTarget: false,
                lockTargetTransform: null,
                targetFocus: Vector3.zero,
                useAnimeImpactPunchMode: true,
                cancelBeforeAttack: null,
                out _);

            Assert.AreEqual(CombatPrimaryAttackRoute.WeaponSlash, route);
            Assert.IsTrue(fx.WeaponCombat.IsSwinging);
        }

        // 16. Unarmed attacks & aerial counterattack are routed in Unarmed and rejected in Armed.
        [Test]
        public void T16_UnarmedAttacksAndAerialCounter_RoutedInUnarmed_RejectedInArmed()
        {
            using var fx = new DisciplineRigFixture();

            bool kickStarted = fx.Coordinator.TryStartKickCombo(fx.AttackLoco, null, fx.PlayerGo.transform, Vector3.forward, null);
            Assert.IsTrue(kickStarted, "Unarmed must start kick combo.");
            Assert.IsTrue(fx.LocoState.Attacking);
            fx.AttackLoco.Cancel(null, null);

            fx.PressTab();
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);
            Assert.IsFalse(fx.Coordinator.TryStartKickCombo(fx.AttackLoco, null, fx.PlayerGo.transform, Vector3.forward, null));
            Assert.IsFalse(fx.AttackLoco.RequestKickCombo(null, fx.PlayerGo.transform, Vector3.forward));
            Assert.AreEqual("stance-disabled", fx.AttackLoco.RejectPunchReason(hasLockTarget: false));
            Assert.IsFalse(fx.AttackLoco.RequestSmashPunch(null, fx.PlayerGo.transform, Vector3.forward, false));
            Assert.AreEqual("stance-disabled", fx.AttackLoco.RejectReason(false));

            fx.LocoState.Airborne = true;
            var proj = new MockCounterProjectile();
            proj.TryQueryCounterableProjectile(fx.PlayerGo.transform.position, 20f, out CounterProjectileInfo projInfo);
            Assert.IsFalse(fx.CounterLoco.TryStart(null, fx.PlayerGo.transform, proj, projInfo, Vector3.right),
                "Armed must reject aerial projectile counterattack at entry point.");
        }

        // 17. Unequipping clears active parry and weapon combat states.
        [Test]
        public void T17_TabUnequip_ClearsActiveParryWindowAndWeaponSwing()
        {
            using var fx = new DisciplineRigFixture();
            fx.PressTab();

            Assert.IsTrue(fx.WeaponCombat.TryHandleEquippedPrimaryAttack(Vector3.forward));
            Assert.IsTrue(fx.WeaponCombat.IsSwinging);
            Assert.IsTrue(fx.Parry.TryTriggerParry());
            Assert.AreEqual(ParryPhase.PerfectWindow, fx.Parry.Phase);

            fx.PressTab();
            Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance);
            Assert.AreEqual(ParryPhase.Ready, fx.Parry.Phase);
            Assert.IsFalse(fx.WeaponCombat.IsSwinging);
        }

        // 18. Equipping during an active incompatible movement state (Evolved Sprint + open Dodge Drive) behaves safely.
        [Test]
        public void T18_TabEquip_DuringEvolvedSprintAndOpenDodgeDrive_SafelyTerminatesBoth()
        {
            using var fx = new DisciplineRigFixture();

            fx.LocoState.GaitEvolved = true;
            fx.LocoState.DodgeDriveSprintActive = true;
            fx.LocoState.RunEvolveT = fx.LocoConfig.sprintEvolveTime;
            fx.LocoState.SpeedMeter = fx.LocoConfig.sprintSpeed;
            fx.LocoState.GaitLevel = 2f;
            fx.LocoState.GaitTier = LocomotionGaitTier.Sprint;
            fx.LocoState.GaitSprint = true;
            fx.LocoState.Sprint = 1f;
            fx.LocoState.WasSprinting = true;
            fx.LocoState.OpenPerfectDodgeFollowUp(fx.LocoConfig.perfectDodgeFollowUpWindow);

            fx.PressTab();

            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);
            Assert.IsFalse(fx.LocoState.GaitEvolved, "Equipping must terminate Evolved Sprint immediately.");
            Assert.IsFalse(fx.LocoState.DodgeDriveSprintActive);
            Assert.AreEqual(0f, fx.LocoState.RunEvolveT, 1e-5f);
            Assert.IsFalse(fx.LocoState.HasPerfectDodgeFollowUp, "Equipping must clear open Dodge Drive immediately.");
            Assert.AreEqual(0f, fx.LocoState.PerfectDodgeFollowUpT, 1e-5f);
            Assert.LessOrEqual(fx.LocoState.SpeedMeter, fx.LocoConfig.runSpeed * fx.LocoState.ActiveCapabilities.runSpeedMultiplier + 1e-3f,
                "SpeedMeter must clamp cleanly to Armed controlled movement cap.");
            Assert.IsFalse(fx.LocoState.Airborne);
        }

        // 19. Unsafe transitions are rejected explicitly without delayed input queuing.
        [Test]
        public void T19_UnsafeTransitions_RejectedExplicitlyWithoutDelayedQueuing()
        {
            using var fx = new DisciplineRigFixture();

            (string label, Action<CharacterLocomotionState> enter, Action<CharacterLocomotionState> exit)[] unsafeStates =
            {
                ("LedgeHanging", s => s.LedgeHanging = true, s => s.LedgeHanging = false),
                ("Vaulting", s => s.Vaulting = true, s => s.Vaulting = false),
                ("Climbing", s => s.Climbing = true, s => s.Climbing = false),
                ("Airborne", s => s.Airborne = true, s => s.Airborne = false),
                ("Jumping", s => s.Jumping = true, s => s.Jumping = false),
                ("Falling", s => s.Falling = true, s => s.Falling = false),
                ("Attacking", s => s.Attacking = true, s => s.Attacking = false),
                ("CounterAttacking", s => s.CounterAttacking = true, s => s.CounterAttacking = false),
                ("HardLanding", s => s.HardLanding = true, s => s.HardLanding = false),
                ("StuntPlaying", s => s.StuntPlaying = true, s => s.StuntPlaying = false),
                ("Rolling", s => s.Rolling = true, s => s.Rolling = false),
                ("Dodging", s => s.Dodging = true, s => s.Dodging = false),
                ("Turning180", s => s.Turning180 = true, s => s.Turning180 = false),
            };

            for (int i = 0; i < unsafeStates.Length; i++)
            {
                var caseDef = unsafeStates[i];
                caseDef.enter(fx.LocoState);

                bool toggled = fx.Stance.TryToggleWeapon();
                Assert.IsFalse(toggled, $"Unsafe state '{caseDef.label}' must reject Tab toggle.");
                Assert.IsNotEmpty(fx.Stance.LastTransitionRejectReason, $"Reject reason required for '{caseDef.label}'.");
                Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance, $"Stance must remain Unarmed during '{caseDef.label}'.");

                // Clear the unsafe state and advance a neutral frame: MUST NOT auto-execute any queued toggle!
                caseDef.exit(fx.LocoState);
                var neutralFrame = new RawPlayerInputSnapshot { PointerInsideScreen = true };
                fx.Router.StepRoutingWithLiveStance(in neutralFrame);
                fx.Stance.RefreshStance();
                Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance,
                    $"Rejected toggle during '{caseDef.label}' must NEVER queue or execute later.");
            }

            // Also verify Armed -> Unarmed rejection during LateGuardRecoil stagger
            fx.PressTab();
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);
            Assert.IsTrue(fx.Parry.TryTriggerParry());
            fx.Parry.StepParry(fx.Parry.Config.perfectDeflectWindowSec + 0.01f);
            Assert.AreEqual(ParryPhase.LateGuardWindow, fx.Parry.Phase);
            var incoming = new IncomingAttackParryQuery
            {
                AttackerRoot = fx.PlayerGo.transform,
                ContactWorldPos = fx.PlayerGo.transform.position + Vector3.forward,
                AttackDirection = Vector3.back,
                Deflectability = IncomingAttackDeflectability.Deflectable,
                ImpactStrength = 1.0f,
                CameraHitShake = 0.1f
            };
            ParryResolutionResult lateRes = fx.Parry.EvaluateIncomingAttack(in incoming);
            Assert.AreEqual(ParryOutcome.LateImperfectGuard, lateRes.Outcome);
            Assert.AreEqual(ParryPhase.LateGuardRecoil, fx.Parry.Phase);

            Assert.IsFalse(fx.Stance.TryToggleWeapon(), "LateGuardRecoil stagger must reject Armed->Unarmed transition.");
            Assert.AreEqual("busy-parry-recoil", fx.Stance.LastTransitionRejectReason);
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);
        }

        // 20. DevGym toggle mode disables E/Q pickup prompts while preserving WorldWeaponPickup & Unarmed Perfect Dodge follow-up flow.
        [Test]
        public void T20_DevGymToggleMode_DisablesPickupDropPrompts_WhilePreservingWorldPickupAndPerfectDodgeFlow()
        {
            using var fx = new DisciplineRigFixture();

            Assert.IsFalse(fx.Equipment.EnableWorldPickupInput);
            Assert.IsFalse(fx.Equipment.EnableDropInput);
            Assert.IsFalse(fx.Equipment.ShowPickupHudPrompt);
            Assert.IsFalse(CombatDummySetupTool.SpawnDevGymWorldPickupInScene);

            GameObject pickupGo = new("ReusablePickupCheck");
            try
            {
                WorldWeaponPickup pickup = pickupGo.AddComponent<WorldWeaponPickup>();
                pickup.Configure(fx.WeaponDef, radius: 3f, destroyWhenCollected: false);
                Assert.IsTrue(pickup.TryCollect(fx.Equipment), "Reusable WorldWeaponPickup.TryCollect must remain functional.");
                Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);

                WorldWeaponPickup dropped = fx.Equipment.DropEquippedWeapon();
                Assert.IsNotNull(dropped, "Reusable DropEquippedWeapon API must remain functional.");
                Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance);
                Object.DestroyImmediate(dropped.gameObject);
            }
            finally
            {
                Object.DestroyImmediate(pickupGo);
            }

            var threat = new MockDodgeThreat();
            CharacterLocomotionController.SpacePerfectDodgeKind neutralSpace = CharacterLocomotionController.ResolveSpacePerfectDodge(
                jumpDodgesUnlocked: true,
                isCurrentlyPerfectDodging: false,
                lastDodgedAttackId: 0,
                hasDirectionInput: false,
                hasPerfectJumpClip: true,
                hasTwistFlipClip: true,
                playerPos: Vector3.zero,
                maxThreatRange: 20f,
                threatSource: threat,
                out _);
            Assert.AreEqual(CharacterLocomotionController.SpacePerfectDodgeKind.PerfectJump, neutralSpace);

            GameObject devPlayer = new("DevGymSetupCheckPlayer");
            try
            {
                devPlayer.AddComponent<CharacterLocomotionController>();
                devPlayer.AddComponent<HumanoidWeaponMount>();
                devPlayer.AddComponent<CharacterEquipmentController>();
                PlayerArchitectureSetupTool.OrganizePlayerHierarchy(devPlayer, isMovementGym: true);

                CharacterEquipmentController devEquip = devPlayer.GetComponent<CharacterEquipmentController>();
                PlayerInputRouter devRouter = devPlayer.GetComponent<PlayerInputRouter>();
                Assert.IsFalse(devEquip.EnableWorldPickupInput);
                Assert.IsFalse(devEquip.EnableDropInput);
                Assert.IsFalse(devEquip.ShowPickupHudPrompt);
                Assert.IsTrue(devRouter.EnableWeaponToggle);
                Assert.AreEqual(Key.Tab, devRouter.WeaponToggleKey);
            }
            finally
            {
                Object.DestroyImmediate(devPlayer);
            }
        }

        // Bonus: Verify custom CombatStanceCapabilityProfile ScriptableObject override & invariant sanitization.
        [Test]
        public void T21_CapabilityProfileAsset_OverridesDefaultsAndEnforcesInvariants()
        {
            using var fx = new DisciplineRigFixture();
            CombatStanceCapabilityProfile customArmed = ScriptableObject.CreateInstance<CombatStanceCapabilityProfile>();
            try
            {
                CombatStanceCapabilities raw = CombatStanceCapabilities.CreateArmedDefault();
                raw.canRun = false;
                raw.canEvolvedSprint = true;
                raw.canParry = false;
                raw.canDeflectCounter = true;
                raw.walkSpeedMultiplier = 0.75f;
                customArmed.SetCapabilities(in raw);

                fx.Stance.ArmedProfile = customArmed;
                fx.PressTab();

                CombatStanceCapabilities active = fx.Stance.ActiveCapabilities;
                Assert.IsFalse(active.canRun);
                Assert.IsFalse(active.canEvolvedSprint, "Sanitized() must enforce !canRun => !canEvolvedSprint.");
                Assert.IsFalse(active.canParry);
                Assert.IsFalse(active.canDeflectCounter, "Sanitized() must enforce !canParry => !canDeflectCounter.");
                Assert.AreEqual(0.75f, active.walkSpeedMultiplier, 1e-4f);
                Assert.IsFalse(fx.Parry.TryTriggerParry(), "Custom profile disabling canParry must block TryTriggerParry even while Armed.");
            }
            finally
            {
                Object.DestroyImmediate(customArmed);
            }
        }

        // 22. Armed with useDirectionalStepDodge=true uses compact grounded step-dodge with zero Perfect Dodge / Dodge Drive / Evolved Sprint leakage.
        [Test]
        public void T22_Armed_WithDirectionalStepDodgeEnabled_UsesCompactGroundedStepDodgeOnly()
        {
            using var fx = new DisciplineRigFixture();
            AnimationClip stepClip = new() { name = "Niko_DodgeStepFwd" };
            try
            {
                stepClip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.Linear(0f, 0.5f, 56f / 60f, 0.5f));
                fx.AnimLibrary.dodgeStepFwd = stepClip;
                fx.AnimLibrary.dodgeStepBack = stepClip;
                fx.AnimLibrary.dodgeStepLeft = stepClip;
                fx.AnimLibrary.dodgeStepRight = stepClip;
                fx.LocoConfig.useDirectionalStepDodge = true;

                fx.PressTab();
                CombatStanceCapabilities armed = fx.LocoState.ActiveCapabilities;
                Assert.IsFalse(armed.canPerfectDodge);
                Assert.IsFalse(armed.canDodgeDrive);
                Assert.IsFalse(armed.canEvolvedSprint);

                var threat = new MockDodgeThreat();
                int perfectEvents = 0;
                fx.DodgeLoco.PerfectDodgeConfirmed += _ => perfectEvents++;

                Assert.IsTrue(fx.DodgeLoco.Request(null, fx.PlayerGo.transform, Vector3.forward * 4f, Vector3.forward, false, threat, null, null));
                Assert.AreEqual(DodgeMode.DirectionalStep, fx.LocoState.DodgeMode,
                    "Armed directional dodge with step-dodge clips enabled must execute grounded DirectionalStep.");
                Assert.IsFalse(fx.LocoState.DodgeIsPerfect);
                Assert.IsFalse(fx.LocoState.HasPerfectDodgeFollowUp);
                Assert.AreEqual(0, perfectEvents, "Armed step-dodge must NEVER fire PerfectDodgeConfirmed.");
                Assert.AreEqual(0, threat.NotifiedDodgedCount);

                // Measure total Armed step-dodge distance (no Shift hold -> full clip travel)
                Vector3 armedTravel = Vector3.zero;
                bool still = true;
                for (int f = 0; f < 65 && still; f++)
                {
                    armedTravel += fx.DodgeLoco.StepHorizontalDelta(null, fx.PlayerGo.transform, 1f / 60f, Vector3.zero, out still);
                }
                float expectedArmedDist = fx.LocoConfig.stepDodgeForwardDist * armed.groundDodgeDistanceMultiplier;
                Assert.AreEqual(expectedArmedDist, armedTravel.magnitude, 0.10f,
                    "Armed directional step-dodge must respect groundDodgeDistanceMultiplier for compact spacing.");

                // Holding Shift + Forward during Armed step-dodge exits into Armed-capped Run, never Evolved Sprint
                fx.LocoState.DodgeStepCooldownT = 0f;
                fx.LocoState.ShiftHeld = true;
                Assert.IsTrue(fx.DodgeLoco.Request(null, fx.PlayerGo.transform, Vector3.forward * 4f, Vector3.forward, false, null, null, null));
                still = true;
                for (int f = 0; f < 56 && still; f++)
                {
                    fx.DodgeLoco.StepHorizontalDelta(null, fx.PlayerGo.transform, 1f / 60f, Vector3.forward, out still);
                }
                Assert.IsFalse(still);
                Assert.IsFalse(fx.LocoState.GaitEvolved, "Armed step-dodge Shift-hold exit must NEVER leak Evolved Sprint.");
                Assert.LessOrEqual(fx.LocoState.SpeedMeter, fx.LocoConfig.runSpeed * armed.runSpeedMultiplier + 0.05f,
                    "Armed step-dodge Shift-hold exit speed must stay within Armed run cap.");
            }
            finally
            {
                Object.DestroyImmediate(stepClip);
            }
        }
    }
}
