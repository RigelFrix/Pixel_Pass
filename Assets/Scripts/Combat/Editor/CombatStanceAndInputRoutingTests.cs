using EtherealStar.CameraRig;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.DevGym;
using EtherealStar.DevGym.Editor;
using EtherealStar.Locomotion;
using EtherealStar.ScreenImpact;
using EtherealStar.Vfx;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EtherealStar.Combat.Tests
{
    /// <summary>
    /// Deterministic EditMode regression tests validating:
    /// - Armed / Unarmed combat stance derivation and stale-state cleanup
    /// - Centralized PlayerInputRouter RMB / Alt+RMB / C / UI arbitration
    /// - CameraInputHandler consumption via ICameraOrbitInputSource
    /// - DevGym hotkey collision resolution (Key.B -> Key.Y)
    /// - Player/CombatVfxRig hierarchy organization and child-safe resolution
    /// </summary>
    public sealed class CombatStanceAndInputRoutingTests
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

        private static WeaponDefinition BuildMockWeaponDef(GameObject prefab, string id = "TestBlade")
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

        private sealed class StanceRigFixture : System.IDisposable
        {
            public readonly GameObject PlayerGo;
            public readonly GameObject WeaponPrefabA;
            public readonly GameObject WeaponPrefabB;
            public readonly WeaponDefinition WeaponDefA;
            public readonly WeaponDefinition WeaponDefB;
            public readonly HumanoidWeaponMount Mount;
            public readonly CharacterEquipmentController Equipment;
            public readonly CharacterCombatStanceController Stance;
            public readonly PlayerInputRouter Router;
            public readonly CharacterParryController Parry;
            public readonly CharacterWeaponCombatController WeaponCombat;
            public readonly CharacterCombatCoordinator Coordinator;

            public StanceRigFixture()
            {
                PlayerGo = new GameObject("StanceTestPlayer");
                AddMockRightHandHierarchy(PlayerGo);

                WeaponPrefabA = BuildMockWeaponPrefab("MockBladeA");
                WeaponPrefabB = BuildMockWeaponPrefab("MockBladeB");
                WeaponDefA = BuildMockWeaponDef(WeaponPrefabA, "BladeA");
                WeaponDefB = BuildMockWeaponDef(WeaponPrefabB, "BladeB");

                Mount = PlayerGo.AddComponent<HumanoidWeaponMount>();
                Mount.ResolveBonesAndSockets(forceRefresh: true);

                Equipment = PlayerGo.AddComponent<CharacterEquipmentController>();
                Equipment.Configure(Mount);

                Stance = PlayerGo.AddComponent<CharacterCombatStanceController>();
                Router = PlayerGo.AddComponent<PlayerInputRouter>();
                Parry = PlayerGo.AddComponent<CharacterParryController>();
                WeaponCombat = PlayerGo.AddComponent<CharacterWeaponCombatController>();
                Coordinator = PlayerGo.AddComponent<CharacterCombatCoordinator>();

                ParryConfig cfg = ParryConfig.CreateRuntimeDefault();
                Stance.Configure(Equipment, Parry, WeaponCombat);
                Router.Configure(Stance, blockOverUI: true, useRmbParry: true, altParryKey: Key.C, unarmedRmbDodge: false);
                Parry.Configure(cfg, Equipment, null, Router, Stance);
                WeaponCombat.Configure(Equipment, Parry, null, null, null, null, null, null, Stance);
                Coordinator.Configure(Stance, WeaponCombat, Parry, null);
            }

            public void Dispose()
            {
                CameraOrbitInputRegistry.Clear();
                Object.DestroyImmediate(PlayerGo);
                Object.DestroyImmediate(WeaponPrefabA);
                Object.DestroyImmediate(WeaponPrefabB);
                Object.DestroyImmediate(WeaponDefA);
                Object.DestroyImmediate(WeaponDefB);
            }
        }

        [Test]
        public void Unarmed_RmbStartsCameraOrbit_AndNeverTriggersParry()
        {
            using var fx = new StanceRigFixture();
            Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance);

            var rawPress = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                PointerOverUi = false,
                RmbPressedThisFrame = true,
                RmbHeld = true,
                MouseDeltaX = 12f
            };
            RoutedPlayerInputResult r1 = fx.Router.StepRouting(in rawPress, fx.Stance.CurrentStance);
            Assert.IsTrue(r1.OrbitStartedThisFrame);
            Assert.IsTrue(r1.OrbitActive);
            Assert.AreEqual(12f, r1.OrbitMouseDeltaX, 1e-4f);
            Assert.IsFalse(r1.TriggerParry);
            Assert.IsFalse(fx.Router.ConsumeParryPressed());
            Assert.IsFalse(fx.Parry.TryTriggerParry(), "Unarmed TryTriggerParry must fail closed.");
        }

        [Test]
        public void Armed_RmbTriggersImmediateParryOnPressFrame_AndDoesNotOrbit()
        {
            using var fx = new StanceRigFixture();
            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);

            var rawPress = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                PointerOverUi = false,
                RmbPressedThisFrame = true,
                RmbHeld = true,
                AltHeld = false,
                MouseDeltaX = 18f
            };
            RoutedPlayerInputResult res = fx.Router.StepRouting(in rawPress, fx.Stance.CurrentStance);
            Assert.IsTrue(res.TriggerParry, "Armed RMB must trigger precision parry immediately on press frame.");
            Assert.IsFalse(res.OrbitStartedThisFrame);
            Assert.IsFalse(res.OrbitActive);
            Assert.AreEqual(0f, res.OrbitMouseDeltaX, 1e-4f);

            Assert.IsTrue(fx.Router.ConsumeParryPressed());
            Assert.IsTrue(fx.Parry.TryTriggerParry());
            Assert.AreEqual(ParryPhase.PerfectWindow, fx.Parry.Phase, "Frame 0 after RMB press must already be in PerfectWindow.");
        }

        [Test]
        public void Armed_AltPlusRmbStartsCameraOrbit_AndDoesNotTriggerParry_AndSurvivesAltReleaseMidDrag()
        {
            using var fx = new StanceRigFixture();
            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));

            var pressAltRmb = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                PointerOverUi = false,
                RmbPressedThisFrame = true,
                RmbHeld = true,
                AltHeld = true,
                MouseDeltaX = 8f
            };
            RoutedPlayerInputResult r1 = fx.Router.StepRouting(in pressAltRmb, fx.Stance.CurrentStance);
            Assert.IsTrue(r1.OrbitStartedThisFrame);
            Assert.IsTrue(r1.OrbitActive);
            Assert.IsFalse(r1.TriggerParry);
            Assert.AreEqual(8f, r1.OrbitMouseDeltaX, 1e-4f);

            // Releasing Alt while still holding RMB preserves orbit cleanly until RMB release
            var holdRmbAltReleased = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                PointerOverUi = false,
                RmbPressedThisFrame = false,
                RmbHeld = true,
                AltHeld = false,
                MouseDeltaX = -15f
            };
            RoutedPlayerInputResult r2 = fx.Router.StepRouting(in holdRmbAltReleased, fx.Stance.CurrentStance);
            Assert.IsTrue(r2.OrbitActive);
            Assert.IsFalse(r2.TriggerParry);
            Assert.AreEqual(-15f, r2.OrbitMouseDeltaX, 1e-4f);

            // Releasing RMB ends orbit session
            var releaseRmb = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                PointerOverUi = false,
                RmbPressedThisFrame = false,
                RmbHeld = false,
                AltHeld = false,
                MouseDeltaX = 0f
            };
            RoutedPlayerInputResult r3 = fx.Router.StepRouting(in releaseRmb, fx.Stance.CurrentStance);
            Assert.IsFalse(r3.OrbitActive);
        }

        [Test]
        public void PointerOverUi_BlocksBothRmbParryAndRmbOrbit_InBothStances()
        {
            using var fx = new StanceRigFixture();

            var overUi = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                PointerOverUi = true,
                RmbPressedThisFrame = true,
                RmbHeld = true,
                LmbPressedThisFrame = true,
                MouseDeltaX = 20f
            };

            // Unarmed over UI
            RoutedPlayerInputResult rUnarmed = fx.Router.StepRouting(in overUi, CharacterCombatStance.Unarmed);
            Assert.IsFalse(rUnarmed.OrbitActive);
            Assert.IsFalse(rUnarmed.TriggerParry);
            Assert.IsFalse(rUnarmed.TriggerPrimaryAttack);

            // Armed over UI (without Alt and with Alt)
            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));
            RoutedPlayerInputResult rArmedParry = fx.Router.StepRouting(in overUi, CharacterCombatStance.Armed);
            Assert.IsFalse(rArmedParry.TriggerParry);
            Assert.IsFalse(rArmedParry.OrbitActive);
            Assert.IsFalse(rArmedParry.TriggerPrimaryAttack);

            overUi.AltHeld = true;
            RoutedPlayerInputResult rArmedOrbit = fx.Router.StepRouting(in overUi, CharacterCombatStance.Armed);
            Assert.IsFalse(rArmedOrbit.OrbitActive);
            Assert.IsFalse(rArmedOrbit.TriggerParry);
        }

        [Test]
        public void UnequipOrDropWeapon_TransitionsToUnarmed_AndClearsStaleParryAndSwingState()
        {
            using var fx = new StanceRigFixture();
            CharacterCombatStance lastPrev = CharacterCombatStance.Unarmed;
            CharacterCombatStance lastNext = CharacterCombatStance.Unarmed;
            int changeCount = 0;
            fx.Stance.OnStanceChanged += (p, n) =>
            {
                lastPrev = p;
                lastNext = n;
                changeCount++;
            };

            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));
            Assert.AreEqual(1, changeCount);
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);

            Assert.IsTrue(fx.WeaponCombat.TryHandleEquippedPrimaryAttack(Vector3.forward));
            Assert.IsTrue(fx.WeaponCombat.IsSwinging);
            Assert.IsTrue(fx.Parry.TryTriggerParry());
            Assert.AreEqual(ParryPhase.PerfectWindow, fx.Parry.Phase);

            fx.Equipment.UnequipWithoutDropping();

            Assert.AreEqual(2, changeCount);
            Assert.AreEqual(CharacterCombatStance.Armed, lastPrev);
            Assert.AreEqual(CharacterCombatStance.Unarmed, lastNext);
            Assert.AreEqual(CharacterCombatStance.Unarmed, fx.Stance.CurrentStance);
            Assert.AreEqual(ParryPhase.Ready, fx.Parry.Phase, "Leaving Armed must reset parry back to Ready.");
            Assert.IsFalse(fx.WeaponCombat.IsSwinging, "Leaving Armed must cancel any active weapon swing.");
        }

        [Test]
        public void WeaponSwap_StaysArmedWithoutStaleParryOrBufferedSwing()
        {
            using var fx = new StanceRigFixture();
            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));
            Assert.IsTrue(fx.WeaponCombat.TryHandleEquippedPrimaryAttack(Vector3.forward));
            Assert.IsTrue(fx.Parry.TryTriggerParry());
            Assert.IsTrue(fx.WeaponCombat.IsSwinging);
            Assert.AreEqual(ParryPhase.PerfectWindow, fx.Parry.Phase);

            // Swap to BladeB without spawning world pickup
            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefB, dropPreviousToWorld: false));
            Assert.AreEqual(CharacterCombatStance.Armed, fx.Stance.CurrentStance);
            Assert.AreEqual(fx.WeaponDefB, fx.Equipment.EquippedWeapon);
            Assert.AreEqual(ParryPhase.Ready, fx.Parry.Phase, "Swapping weapons must clear stale parry window.");
            Assert.IsFalse(fx.WeaponCombat.IsSwinging, "Swapping weapons must clear stale/buffered sword swings.");
        }

        [Test]
        public void Armed_RmbParryCancelsActiveSwordSwingRecovery()
        {
            using var fx = new StanceRigFixture();
            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));
            Assert.IsTrue(fx.WeaponCombat.TryHandleEquippedPrimaryAttack(Vector3.forward));
            Assert.IsTrue(fx.WeaponCombat.IsSwinging);

            // Trigger immediate parry via RMB press
            var pressRmb = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                RmbPressedThisFrame = true,
                RmbHeld = true
            };
            Assert.IsTrue(fx.Router.StepRouting(in pressRmb, fx.Stance.CurrentStance).TriggerParry);
            Assert.IsTrue(fx.Parry.TryTriggerParry());
            Assert.IsTrue(fx.Parry.IsInPerfectDeflectWindow);

            // Cancel mirror matching CharacterWeaponCombatController.Update()
            if (fx.WeaponCombat.IsSwinging && fx.Parry.IsInPerfectDeflectWindow)
            {
                fx.WeaponCombat.CancelActiveSwing();
            }
            Assert.IsFalse(fx.WeaponCombat.IsSwinging);
            Assert.AreEqual(ParryPhase.PerfectWindow, fx.Parry.Phase);
        }

        [Test]
        public void LockOn_OrbitInputStillRoutesThroughCameraInputHandler_RespectingStance()
        {
            using var fx = new StanceRigFixture();
            GameObject camGo = new("TestCameraInput");
            try
            {
                CameraInputHandler camInput = camGo.AddComponent<CameraInputHandler>();
                camInput.SetOrbitInputSource(fx.Router);

                // Unarmed RMB routes orbit delta to CameraInputHandler
                var unarmedRmb = new RawPlayerInputSnapshot
                {
                    PointerInsideScreen = true,
                    RmbPressedThisFrame = true,
                    RmbHeld = true,
                    MouseDeltaX = 14f
                };
                fx.Router.StepRouting(in unarmedRmb, CharacterCombatStance.Unarmed);
                camInput.ApplyRoutedOrbitForTest(fx.Router.EvaluateCameraOrbit());
                Assert.IsTrue(camInput.IsOrbitDragging);
                Assert.AreEqual(14f, camInput.MouseOrbitDeltaX, 1e-4f);

                // Armed plain RMB blocks orbit in CameraInputHandler
                Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));
                fx.Router.StepRouting(in unarmedRmb, CharacterCombatStance.Armed);
                camInput.ApplyRoutedOrbitForTest(fx.Router.EvaluateCameraOrbit());
                Assert.IsFalse(camInput.IsOrbitDragging);
                Assert.AreEqual(0f, camInput.MouseOrbitDeltaX, 1e-4f);

                // Armed Alt+RMB restores orbit delta to CameraInputHandler
                unarmedRmb.AltHeld = true;
                fx.Router.StepRouting(in unarmedRmb, CharacterCombatStance.Armed);
                camInput.ApplyRoutedOrbitForTest(fx.Router.EvaluateCameraOrbit());
                Assert.IsTrue(camInput.IsOrbitDragging);
                Assert.AreEqual(14f, camInput.MouseOrbitDeltaX, 1e-4f);
            }
            finally
            {
                Object.DestroyImmediate(camGo);
            }
        }

        [Test]
        public void SecondaryParryKeyC_WorksOnlyWhenArmed_RejectedWhenUnarmed()
        {
            using var fx = new StanceRigFixture();
            var pressC = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                SecondaryParryPressedThisFrame = true
            };

            RoutedPlayerInputResult rUnarmed = fx.Router.StepRouting(in pressC, CharacterCombatStance.Unarmed);
            Assert.IsFalse(rUnarmed.TriggerParry, "Secondary parry key C must be rejected when Unarmed.");

            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));
            RoutedPlayerInputResult rArmed = fx.Router.StepRouting(in pressC, CharacterCombatStance.Armed);
            Assert.IsTrue(rArmed.TriggerParry, "Secondary parry key C must trigger parry when Armed.");
        }

        [Test]
        public void OptionalUnarmedRmbDodge_RespectsToggle_AndNeverOverridesArmedParry()
        {
            using var fx = new StanceRigFixture();
            fx.Router.AllowUnarmedRmbDodge = true;

            var pressRmb = new RawPlayerInputSnapshot
            {
                PointerInsideScreen = true,
                RmbPressedThisFrame = true,
                RmbHeld = true
            };

            RoutedPlayerInputResult rUnarmed = fx.Router.StepRouting(in pressRmb, CharacterCombatStance.Unarmed);
            Assert.IsTrue(rUnarmed.TriggerRmbDodge);
            Assert.IsFalse(rUnarmed.OrbitActive);
            Assert.IsFalse(rUnarmed.TriggerParry);

            Assert.IsTrue(fx.Equipment.EquipWeapon(fx.WeaponDefA, dropPreviousToWorld: false));
            RoutedPlayerInputResult rArmed = fx.Router.StepRouting(in pressRmb, CharacterCombatStance.Armed);
            Assert.IsFalse(rArmed.TriggerRmbDodge, "Optional Unarmed RMB dodge must NEVER override Armed RMB parry.");
            Assert.IsTrue(rArmed.TriggerParry);
        }

        [Test]
        public void DevGymHotkeys_BackflipKeyMovedToY_ZeroCollisionWithDummyDoubleSpinKeyB()
        {
            GameObject playerGo = new("HotkeyTestPlayer");
            try
            {
                CharacterLocomotionController loco = playerGo.AddComponent<CharacterLocomotionController>();
                MovementGymPlayerDebugController dbg = playerGo.AddComponent<MovementGymPlayerDebugController>();

                Assert.AreEqual(Key.Y, loco.TestBackflipKey, "Locomotion fallback backflip key must default to Key.Y.");
                Assert.AreEqual(Key.Y, dbg.BackflipStuntTestKey, "MovementGymPlayerDebugController backflip key must default to Key.Y.");
                Assert.AreEqual(Key.K, dbg.KickComboKey);
                Assert.AreEqual(Key.U, dbg.TornadoKickTestKey);
                Assert.AreEqual(Key.J, dbg.PlainSmashPunchTestKey);
                Assert.IsFalse(loco.EnableInlineDevTestKeys, "Inline dev test polling must default to false.");
                Assert.AreNotEqual(Key.B, dbg.BackflipStuntTestKey, "Backflip hotkey must not collide with Dummy DoubleSpinSlash (Key.B).");
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
            }
        }

        [Test]
        public void CombatVfxRig_OrganizePlayerHierarchy_MovesVfxToChild_KeepsSmearOnRoot_AndResolvesAllRefs()
        {
            GameObject playerGo = new("RigTestPlayer");
            GameObject rigChild = new("NikoRig");
            rigChild.transform.SetParent(playerGo.transform, false);
            rigChild.AddComponent<CharacterRigController>();

            try
            {
                playerGo.AddComponent<CharacterLocomotionController>();
                playerGo.AddComponent<StylizedSkinnedSmear>();
                playerGo.AddComponent<HumanoidWeaponMount>();
                playerGo.AddComponent<CharacterEquipmentController>();
                playerGo.AddComponent<CharacterParryController>();
                playerGo.AddComponent<CharacterWeaponCombatController>();

                // Seed flat VFX components directly on Player root (simulating legacy pre-migration scene)
                playerGo.AddComponent<FootDustVfx>();
                playerGo.AddComponent<SprintWindTearVfx>();
                playerGo.AddComponent<PerfectDodgeVfxDirector>();
                playerGo.AddComponent<FootSkidMarkVfx>();
                playerGo.AddComponent<MeleeImpactVfxDriver>();
                playerGo.AddComponent<CharacterMangaMotionDeformController>();
                playerGo.AddComponent<ParryDeflectionFeedbackVfx>();
                playerGo.AddComponent<SwordSlashVfx>();
                playerGo.AddComponent<HitConfirmedSlashVfx>();
                playerGo.AddComponent<ImpactShockwaveRunner>();
                playerGo.AddComponent<ImpactShockwaveHitDriver>();
                playerGo.AddComponent<ScreenImpactDirector>();

                GameObject vfxRig = PlayerArchitectureSetupTool.OrganizePlayerHierarchy(playerGo, isMovementGym: true);
                Assert.IsNotNull(vfxRig);
                Assert.AreEqual("CombatVfxRig", vfxRig.name);
                Assert.AreEqual(playerGo.transform, vfxRig.transform.parent);

                // Core architecture components live on Player root
                Assert.IsNotNull(playerGo.GetComponent<CharacterCombatStanceController>());
                Assert.IsNotNull(playerGo.GetComponent<PlayerInputRouter>());
                Assert.IsNotNull(playerGo.GetComponent<CharacterCombatCoordinator>());
                Assert.IsNotNull(playerGo.GetComponent<MovementGymPlayerDebugController>());

                // StylizedSkinnedSmear MUST stay on Player root so SkinnedMeshRenderer binding stays intact
                Assert.IsNotNull(playerGo.GetComponent<StylizedSkinnedSmear>());
                Assert.IsNull(vfxRig.GetComponent<StylizedSkinnedSmear>());

                // VFX components moved cleanly off root onto CombatVfxRig
                Assert.IsNull(playerGo.GetComponent<FootDustVfx>());
                Assert.IsNull(playerGo.GetComponent<MeleeImpactVfxDriver>());
                Assert.IsNull(playerGo.GetComponent<CharacterMangaMotionDeformController>());
                Assert.IsNull(playerGo.GetComponent<ImpactShockwaveHitDriver>());
                Assert.IsNull(playerGo.GetComponent<ScreenImpactDirector>());
                Assert.IsNotNull(vfxRig.GetComponent<FootDustVfx>());
                Assert.IsNotNull(vfxRig.GetComponent<SprintWindTearVfx>());
                Assert.IsNotNull(vfxRig.GetComponent<PerfectDodgeVfxDirector>());
                Assert.IsNotNull(vfxRig.GetComponent<FootSkidMarkVfx>());
                Assert.IsNotNull(vfxRig.GetComponent<MeleeImpactVfxDriver>());
                Assert.IsNotNull(vfxRig.GetComponent<CharacterMangaMotionDeformController>());
                Assert.IsNotNull(vfxRig.GetComponent<ParryDeflectionFeedbackVfx>());
                Assert.IsNotNull(vfxRig.GetComponent<SwordSlashVfx>());
                Assert.IsNotNull(vfxRig.GetComponent<HitConfirmedSlashVfx>());
                Assert.IsNotNull(vfxRig.GetComponent<ImpactShockwaveRunner>());
                Assert.IsNotNull(vfxRig.GetComponent<ImpactShockwaveHitDriver>());
                Assert.IsNotNull(vfxRig.GetComponent<ScreenImpactDirector>());

                // Cross-reference resolution checks
                Assert.AreSame(vfxRig.GetComponent<ImpactShockwaveRunner>(), vfxRig.GetComponent<ImpactShockwaveHitDriver>().Runner);
                Assert.AreSame(vfxRig.GetComponent<MeleeImpactVfxDriver>(), playerGo.GetComponent<CharacterCombatCoordinator>().MeleeImpactVfx);
                Assert.AreSame(playerGo.GetComponent<CharacterCombatStanceController>(), playerGo.GetComponent<PlayerInputRouter>().StanceController);
            }
            finally
            {
                Object.DestroyImmediate(playerGo);
            }
        }
    }
}
