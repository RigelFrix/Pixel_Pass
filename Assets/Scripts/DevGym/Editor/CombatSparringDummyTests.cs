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

            // Verify all authored full-body 60fps Humanoid combat clips exist on disk
            string[] expectedClips =
            {
                Editor.CombatDummySetupTool.ClipStance1HPath,
                Editor.CombatDummySetupTool.ClipStance2HPath,
                Editor.CombatDummySetupTool.ClipStanceDWPath,
                Editor.CombatDummySetupTool.Clip1HAnimeInwardSlashPath,
                Editor.CombatDummySetupTool.ClipDeflectedRecoilPath,
            };
            for (int i = 0; i < expectedClips.Length; i++)
            {
                Assert.IsTrue(File.Exists(expectedClips[i]), $"Expected full-body combat clip FBX at {expectedClips[i]}");
            }

            Editor.CombatDummySetupTool.BuildAndPlaceInMovementGym(interactive: false);

            GameObject dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.DummyPrefabPath);
            GameObject miorinePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Miorine/Prefabs/Miorine_Sample.prefab");
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(Editor.CombatDummySetupTool.ControllerPath);
            HumanoidNpcCombatConfig npcConfig = AssetDatabase.LoadAssetAtPath<HumanoidNpcCombatConfig>(Editor.CombatDummySetupTool.DefaultNpcConfigPath);

            Assert.IsNotNull(dummyPrefab);
            Assert.IsNotNull(controller);
            Assert.IsNotNull(npcConfig);
            Assert.AreEqual(1, npcConfig.attacks.Count, "Default config must contain our clean single flagship AnimeInwardSlash attack.");
            NpcAttackDefinition flagship = npcConfig.attacks.Find(a => a != null && a.attackId == "AnimeInwardSlash");
            Assert.IsNotNull(flagship, "Default config must include the flagship AnimeInwardSlash attack.");
            Assert.IsTrue(flagship.enableAnimeSquashStretch, "Flagship anime attack must enable solid-bodied Squash & Stretch.");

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
                Assert.AreEqual(1, inst.GetComponents<ICombatImpactReceiver>().Length);

                Assert.IsTrue(mount.ResolveBonesAndSockets(forceRefresh: true));

                // RunedCleaver -> OneHanded guard matching flagship AnimeInwardSlash + SecondaryGrip pommel pose valid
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
