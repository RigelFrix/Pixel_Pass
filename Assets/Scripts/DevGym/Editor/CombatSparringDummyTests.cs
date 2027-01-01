using System.IO;
using EtherealStar.CameraRig;
using EtherealStar.Combat;
using EtherealStar.Npc;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace EtherealStar.DevGym.Tests
{
    public sealed class CombatSparringDummyTests
    {
        [Test]
        public void CombatDummyXBot_PrefabMatchesMiorineScale_Has2LayerStanceAnimator_AndFullBodyCombatClips()
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.DummyModelPath);
            Assert.IsNotNull(fbx, $"Expected Mixamo X Bot FBX at {Editor.CombatDummySetupTool.DummyModelPath}");

            Avatar avatar = Editor.CombatDummySetupTool.LoadXBotAvatar();
            Assert.IsNotNull(avatar, "CombatDummy_XBot.fbx must generate a Unity Humanoid Avatar.");
            Assert.IsTrue(avatar.isValid && avatar.isHuman, "CombatDummy_XBot Avatar must be valid and Humanoid.");

            // Verify dedicated 2H Odachi Greatsword model and authored full-body 60fps Humanoid combat clips exist on disk
            Assert.IsTrue(File.Exists(Editor.CombatDummySetupTool.OdachiGreatswordModelPath),
                $"Expected dedicated 2H Odachi Greatsword FBX at {Editor.CombatDummySetupTool.OdachiGreatswordModelPath}");

            string[] expectedClips =
            {
                Editor.CombatDummySetupTool.ClipStance1HPath,
                Editor.CombatDummySetupTool.ClipStance2HPath,
                Editor.CombatDummySetupTool.ClipStanceDWPath,
                Editor.CombatDummySetupTool.Clip2HDoubleSpinSlashPath,
                Editor.CombatDummySetupTool.Clip2HChargedPiercePath,
                Editor.CombatDummySetupTool.Clip2HTurnaroundBackSlashPath,
                Editor.CombatDummySetupTool.ClipDeflectedRecoilPath,
            };
            for (int i = 0; i < expectedClips.Length; i++)
            {
                Assert.IsTrue(File.Exists(expectedClips[i]), $"Expected full-body combat clip FBX at {expectedClips[i]}");
            }

            Editor.CombatDummySetupTool.BuildAndPlaceInMovementGym(interactive: false);

            GameObject dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.DummyPrefabPath);
            GameObject odachiPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.OdachiGreatswordPrefabPath);
            GameObject miorinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Miorine/Prefabs/Miorine_Sample.prefab");
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Editor.CombatDummySetupTool.ControllerPath);
            HumanoidNpcCombatConfig npcConfig = AssetDatabase.LoadAssetAtPath<HumanoidNpcCombatConfig>(Editor.CombatDummySetupTool.DefaultNpcConfigPath);

            Assert.IsNotNull(dummyPrefab);
            Assert.IsNotNull(odachiPrefab, "Dedicated 2H OdachiGreatsword prefab must be built.");
            Assert.IsNotNull(controller);
            Assert.IsNotNull(npcConfig);
            Assert.AreEqual(3, npcConfig.attacks.Count, "Default sparring config must disable previous 1H swing and keep 2H DoubleSpinSlash + ChargedPierce + TurnaroundBackSlash active.");
            Assert.IsNull(npcConfig.attacks.Find(a => a != null && a.attackId == "AnimeInwardSlash"),
                "Previous 1H AnimeInwardSlash must be disabled from the default sparring moveset.");

            NpcAttackDefinition doubleSpin = npcConfig.attacks.Find(a => a != null && a.attackId == "DoubleSpinSlash");
            Assert.IsNotNull(doubleSpin, "Default config must include the 2H DoubleSpinSlash attack.");
            Assert.AreEqual(NpcWeaponHandlingStyle.TwoHanded, doubleSpin.handlingStyle);
            Assert.IsFalse(doubleSpin.useTwoHandedGripIk, "Runtime 2H IK constraint must be disabled so authored full-body animation owns arm motion.");
            Assert.AreEqual(2, doubleSpin.hitWindows.Count, "DoubleSpinSlash must define two distinct spin strike windows.");
            Assert.IsFalse(doubleSpin.enableAnimeSquashStretch, "Fluid 720-degree Odachi spin must disable tremble/squash-stretch snapping.");
            Assert.IsFalse(doubleSpin.enableAttackMotionBlur, "CombatDummy must keep mesh crisp (smear disabled in favor of anime speed lines).");
            Assert.IsTrue(doubleSpin.enableAttackSpeedLines, "DoubleSpinSlash must stream anime speed lines along fast Odachi sweeps.");

            NpcAttackDefinition chargedPierce = npcConfig.attacks.Find(a => a != null && a.attackId == "ChargedPierce");
            Assert.IsNotNull(chargedPierce, "Default config must include the 2H ChargedPierce attack.");
            Assert.AreEqual(NpcWeaponHandlingStyle.TwoHanded, chargedPierce.handlingStyle);
            Assert.AreEqual(NpcAttackArchetype.LungingThrust, chargedPierce.archetype);
            Assert.IsTrue(chargedPierce.allowSignedDisplacement, "ChargedPierce must enable signed displacement for coiled back-step -> rocket surge.");
            Assert.IsFalse(chargedPierce.useTwoHandedGripIk, "Runtime 2H IK constraint must stay disabled so authored 2H->1H release & tripod brace play cleanly.");
            Assert.AreEqual(1, chargedPierce.hitWindows.Count, "ChargedPierce must define one sustained lance hit window.");
            Assert.IsFalse(chargedPierce.enableSwordSlashVfx, "Straight piercing lance must not spawn a curved swing slash arc.");
            Assert.IsFalse(chargedPierce.enableAttackMotionBlur, "CombatDummy ChargedPierce must disable mesh smear in favor of speed lines.");
            Assert.IsTrue(chargedPierce.enableAttackSpeedLines && chargedPierce.speedLinesIsBlitzRush, "ChargedPierce must enable full-body blitz speed lines.");
            Assert.IsFalse(chargedPierce.enableBlitzGroundBreak, "ChargedPierce must disable the legacy skid-mark ground break in favor of Wind Move 1.");
            Assert.IsTrue(chargedPierce.enableWindThrustVfx, "ChargedPierce must enable multi-layer Wind Move 1 piercing thrust VFX.");
            Assert.IsTrue(chargedPierce.enableTakeoffRadialWindWave, "ChargedPierce must enable full-scale takeoff radial wind wave at f37.");
            Assert.IsTrue(chargedPierce.enableLandingRadialWindWave, "ChargedPierce must enable flatter landing brake radial wind wave at f49-50.");

            NpcAttackDefinition turnaroundSlash = npcConfig.attacks.Find(a => a != null && a.attackId == "TurnaroundBackSlash");
            Assert.IsNotNull(turnaroundSlash, "Default config must include the 2H TurnaroundBackSlash rear-punish attack.");
            Assert.AreEqual(NpcWeaponHandlingStyle.TwoHanded, turnaroundSlash.handlingStyle);
            Assert.AreEqual(NpcAttackFacingRequirement.RearOrFlank, turnaroundSlash.facingRequirement);
            Assert.IsFalse(turnaroundSlash.useTwoHandedGripIk, "Runtime 2H IK constraint must stay disabled so authored 2H turnaround drives both arms cleanly.");
            Assert.GreaterOrEqual(turnaroundSlash.turnTrackingWindows.Count, 2, "TurnaroundBackSlash must define Sekiro TAE turn-tracking windows.");
            Assert.IsFalse(turnaroundSlash.enableAttackMotionBlur, "CombatDummy TurnaroundBackSlash must disable mesh smear in favor of speed lines.");
            Assert.IsTrue(turnaroundSlash.enableAttackSpeedLines, "TurnaroundBackSlash must stream anime speed lines along the horizontal cleave.");

            for (int i = 0; i < npcConfig.attacks.Count; i++)
            {
                Assert.IsNotNull(npcConfig.attacks[i].overrideClip, $"Attack '{npcConfig.attacks[i].attackId}' must have its authored full-body Humanoid clip wired.");
            }

            // Layer 0: 2D Freeform Directional Locomotion BlendTree + Turns + ActionOverride
            Assert.GreaterOrEqual(controller.layers.Length, 2, "Controller must have Base Layer + Upper-Body CombatStanceLayer.");
            AnimatorStateMachine sm0 = controller.layers[0].stateMachine;
            Assert.AreEqual("Locomotion", sm0.defaultState.name);
            Assert.IsInstanceOf<BlendTree>(sm0.defaultState.motion);
            Assert.GreaterOrEqual(((BlendTree)sm0.defaultState.motion).children.Length, 17);

            // Layer 1: Upper-Body Weapon Stance Guard (1H / 2H / DW)
            Assert.AreEqual("CombatStanceLayer", controller.layers[1].name);
            Assert.IsNotNull(controller.layers[1].avatarMask, "CombatStanceLayer must mask upper body so leg footwork stays untouched.");
            Assert.GreaterOrEqual(controller.layers[1].stateMachine.states.Length, 3);

            GameObject inst = Object.Instantiate(dummyPrefab);
            try
            {
                Transform model = inst.transform.Find("XBot_Model");
                Assert.IsNotNull(model);
                Assert.AreEqual(Editor.CombatDummySetupTool.DummyModelScale, model.localScale.y, 0.001f);
                Assert.AreEqual(0f, model.localPosition.y, 0.0005f);

                CapsuleCollider dummyCapsule = inst.GetComponent<CapsuleCollider>();
                Assert.AreEqual(1.95f, dummyCapsule.height, 0.02f);
                Assert.AreEqual(0.32f, dummyCapsule.radius, 0.02f);
                Assert.AreEqual(0.975f, dummyCapsule.center.y, 0.02f);

                if (miorinePrefab != null)
                {
                    CapsuleCollider miorineCapsule = miorinePrefab.GetComponent<CapsuleCollider>();
                    if (miorineCapsule != null)
                    {
                        Assert.AreEqual(miorineCapsule.height, dummyCapsule.height, 0.05f);
                        Assert.AreEqual(miorineCapsule.radius, dummyCapsule.radius, 0.03f);
                    }
                }

                HumanoidWeaponMount mount = inst.GetComponent<HumanoidWeaponMount>();
                CombatSparringDummyController harness = inst.GetComponent<CombatSparringDummyController>();
                HumanoidNpcBrain brain = inst.GetComponent<HumanoidNpcBrain>();
                Assert.IsNotNull(mount);
                Assert.IsNotNull(harness);
                Assert.IsNotNull(brain);
                Assert.IsNotNull(inst.GetComponent<CameraTargetable>());
                Assert.IsNotNull(inst.GetComponent<EtherealStar.Vfx.CombatSpeedLinesVfx>(), "CombatDummy prefab must carry CombatSpeedLinesVfx.");
                EtherealStar.Vfx.WindMove1Runner dummyWindRunner = inst.GetComponent<EtherealStar.Vfx.WindMove1Runner>();
                Assert.IsNotNull(dummyWindRunner, "CombatDummy prefab must carry WindMove1Runner for ChargedPierce speed blitzes.");
                Assert.IsNotNull(dummyWindRunner.Move1Prefab, "CombatDummy WindMove1Runner must have Move1Prefab wired.");
                Assert.IsNotNull(dummyWindRunner.ShockCollarPrefab, "CombatDummy WindMove1Runner must have ShockCollarPrefab wired.");
                Assert.IsNotNull(dummyWindRunner.GroundFracturePrefab, "CombatDummy WindMove1Runner must have GroundFracturePrefab wired.");
                EtherealStar.Vfx.RadialWindWaveRunner dummyRadialRunner = inst.GetComponent<EtherealStar.Vfx.RadialWindWaveRunner>();
                Assert.IsNotNull(dummyRadialRunner, "CombatDummy prefab must carry RadialWindWaveRunner for takeoff/landing wind waves.");
                Assert.IsNotNull(dummyRadialRunner.RadialWindWavePrefab, "CombatDummy RadialWindWaveRunner must have VFX_AnimeRadialWindWave prefab wired.");
                Assert.IsNull(inst.GetComponent<EtherealStar.Vfx.BlitzGroundBreakVfx>(), "CombatDummy prefab must replace legacy BlitzGroundBreakVfx with WindMove1Runner.");
                Assert.IsNull(inst.GetComponent<EtherealStar.Vfx.NpcAttackMotionBlurVfx>(), "CombatDummy prefab must not attach mesh smear VFX.");
                Assert.AreEqual(1, inst.GetComponents<ICombatImpactReceiver>().Length);

                Assert.IsTrue(mount.ResolveBonesAndSockets(forceRefresh: true));

                // Default OdachiGreatsword -> TwoHanded stance with long 1.35 m blade + lower 2H SecondaryGrip pommel
                Assert.AreEqual(SparringWeaponLoadout.OdachiGreatsword, harness.ActiveLoadout);
                harness.ApplyLoadout(SparringWeaponLoadout.OdachiGreatsword);
                Assert.AreEqual(NpcWeaponHandlingStyle.TwoHanded, brain.PrimaryHandlingStyle);
                Assert.IsTrue(mount.TryGetWeaponBladeSegment(WeaponHandSlot.RightHand, out Vector3 odachiBase, out Vector3 odachiTip));
                Assert.Greater(Vector3.Distance(odachiBase, odachiTip), 1.25f, "Dedicated Odachi Greatsword blade must exceed 1.25 m.");
                Assert.IsTrue(mount.TryGetSecondaryGripWorldPose(WeaponHandSlot.RightHand, out Vector3 odachiSecGrip, out _, out _));
                Assert.Greater(Vector3.Distance(odachiSecGrip, odachiBase), 0.30f, "Odachi SecondaryGrip must sit cleanly along the long 2H tsuka.");

                // RunedCleaver -> OneHanded fallback loadout still works cleanly when cycled
                harness.ApplyLoadout(SparringWeaponLoadout.RunedCleaver);
                Assert.AreEqual(NpcWeaponHandlingStyle.OneHanded, brain.PrimaryHandlingStyle);
                Assert.IsTrue(mount.TryGetWeaponBladeSegment(WeaponHandSlot.RightHand, out Vector3 baseWS, out Vector3 tipWS));
                Assert.Greater(Vector3.Distance(baseWS, tipWS), 0.70f);
                Assert.IsTrue(mount.TryGetSecondaryGripWorldPose(WeaponHandSlot.RightHand, out Vector3 secGrip, out _, out _));
                Assert.Greater(Vector3.Distance(secGrip, baseWS), 0.15f, "SecondaryGrip pommel socket must sit cleanly below crossguard.");

                // DualWield -> DualWield stance with both hands equipped
                harness.ApplyLoadout(SparringWeaponLoadout.DualWield);
                Assert.AreEqual(NpcWeaponHandlingStyle.DualWield, brain.PrimaryHandlingStyle);
                Assert.IsNotNull(mount.EquippedRightWeapon);
                Assert.IsNotNull(mount.EquippedLeftWeapon);

                // Unarmed -> clean unequip
                harness.ApplyLoadout(SparringWeaponLoadout.Unarmed);
                Assert.AreEqual(NpcWeaponHandlingStyle.Unarmed, brain.PrimaryHandlingStyle);
                Assert.IsFalse(mount.HasAnyEquippedWeapon);

                bool initialAi = brain.CombatAiEnabled;
                harness.ToggleSparringAi();
                Assert.AreNotEqual(initialAi, brain.CombatAiEnabled);
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }
    }
}
