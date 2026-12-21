using EtherealStar.CameraRig;
using EtherealStar.Combat;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace EtherealStar.DevGym.Tests
{
    public sealed class CombatSparringDummyTests
    {
        [Test]
        public void CombatDummyXBot_FbxAndPrefab_HaveValidHumanoidAvatar_AndWeaponMountSockets()
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.DummyModelPath);
            Assert.IsNotNull(fbx, $"Expected Mixamo X Bot FBX at {Editor.CombatDummySetupTool.DummyModelPath}");

            Avatar avatar = null;
            Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(Editor.CombatDummySetupTool.DummyModelPath);
            for (int i = 0; i < subAssets.Length; i++)
            {
                if (subAssets[i] is Avatar av) { avatar = av; break; }
            }
            Assert.IsNotNull(avatar, "CombatDummy_XBot.fbx must generate a Unity Humanoid Avatar.");
            Assert.IsTrue(avatar.isValid && avatar.isHuman, "CombatDummy_XBot Avatar must be valid and Humanoid.");

            Editor.CombatDummySetupTool.BuildAndPlaceInMovementGym(interactive: false);
            GameObject dummyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.DummyPrefabPath);
            GameObject runedCleaverPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.RunedCleaverPrefabPath);
            GameObject longswordPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.LongswordPrefabPath);
            GameObject xiphosPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Editor.CombatDummySetupTool.XiphosPrefabPath);

            Assert.IsNotNull(dummyPrefab, "CombatDummy_XBot.prefab must be built cleanly.");
            Assert.IsNotNull(runedCleaverPrefab, "Weapon_RunedCleaverSword.prefab must be built cleanly.");
            Assert.IsNotNull(longswordPrefab, "Weapon_Longsword.prefab must be built cleanly.");
            Assert.IsNotNull(xiphosPrefab, "Weapon_XiphosSword.prefab must be built cleanly.");

            GameObject inst = Object.Instantiate(dummyPrefab);
            try
            {
                HumanoidWeaponMount mount = inst.GetComponent<HumanoidWeaponMount>();
                CombatSparringDummyController ctrl = inst.GetComponent<CombatSparringDummyController>();
                CameraTargetable targetable = inst.GetComponent<CameraTargetable>();
                Assert.IsNotNull(mount, "Sparring dummy must have HumanoidWeaponMount.");
                Assert.IsNotNull(ctrl, "Sparring dummy must have CombatSparringDummyController.");
                Assert.IsNotNull(targetable, "Sparring dummy must be Lock-On targetable via CameraTargetable.");

                Assert.IsTrue(mount.ResolveBonesAndSockets(forceRefresh: true));
                Assert.IsNotNull(mount.RightHandSocket, "RightHand anatomical weapon socket must resolve.");
                Assert.IsNotNull(mount.LeftHandSocket, "LeftHand anatomical weapon socket must resolve.");

                // Equip RunedCleaver -> Longsword -> DualWield -> Unarmed cleanly
                ctrl.ApplyLoadout(SparringWeaponLoadout.RunedCleaver);
                Assert.IsNotNull(mount.EquippedRightWeapon);
                Assert.IsNull(mount.EquippedLeftWeapon);
                Assert.IsTrue(mount.TryGetWeaponBladeSegment(WeaponHandSlot.RightHand, out Vector3 baseWS, out Vector3 tipWS));
                Assert.Greater(Vector3.Distance(baseWS, tipWS), 0.70f, "Equipped RunedCleaverSword blade segment must have realistic world length.");

                ctrl.ApplyLoadout(SparringWeaponLoadout.DualWield);
                Assert.IsNotNull(mount.EquippedRightWeapon, "DualWield must equip right-hand sword.");
                Assert.IsNotNull(mount.EquippedLeftWeapon, "DualWield must equip left-hand sword.");

                ctrl.ApplyLoadout(SparringWeaponLoadout.Unarmed);
                Assert.IsFalse(mount.HasAnyEquippedWeapon, "Unarmed loadout must cleanly remove equipped weapons.");
            }
            finally
            {
                Object.DestroyImmediate(inst);
            }
        }

        [Test]
        public void CombatSparringDummy_ReceivesConfirmedImpact_SlidesAndRecoversCleanly()
        {
            GameObject go = new("SparringDummyImpactTest");
            GameObject visual = new("Visual");
            visual.transform.SetParent(go.transform, false);
            try
            {
                var ctrl = go.AddComponent<CombatSparringDummyController>();
                ctrl.ConfigureSetup(null, null, visual.transform, null, null, null, SparringWeaponLoadout.Unarmed);

                var hit = new CombatImpactHit
                {
                    ContactWorldPos = new Vector3(0f, 1.2f, 0.35f),
                    SurfaceNormal = Vector3.forward,
                    ImpactDirection = Vector3.back,
                    AttackerWorldPos = new Vector3(0f, 1.2f, 1.8f),
                    ImpulseStrength = 1.2f,
                    HitstopSec = 0.072f
                };

                var report = ctrl.ReceiveCombatImpact(in hit);
                Assert.IsTrue(report.Accepted);
                Assert.Greater(report.AppliedPushbackSpeed, 4.0f);
                Assert.Greater(ctrl.CurrentRecoilIntensity01, 0.5f);

                for (int i = 0; i < 45; i++) ctrl.StepSparringDummy(1f / 60f);
                Assert.Less(go.transform.position.z, -1.2f, "Dummy must slide visibly backward on heavy hit.");

                for (int i = 0; i < 180; i++) ctrl.StepSparringDummy(1f / 60f);
                Assert.Less(ctrl.CurrentRecoilIntensity01, 0.06f, "Dummy recoil must settle cleanly back to idle stance.");
                Assert.Less(Quaternion.Angle(visual.transform.localRotation, Quaternion.identity), 1.5f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
