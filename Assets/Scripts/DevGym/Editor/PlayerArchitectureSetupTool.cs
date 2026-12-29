using System;
using System.IO;
using EtherealStar.Character;
using EtherealStar.Combat;
using EtherealStar.Locomotion;
using EtherealStar.ScreenImpact;
using EtherealStar.Vfx;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace EtherealStar.DevGym.Editor
{
    /// <summary>
    /// Idempotent architectural migration tool organizing player stance/input/coordinator
    /// components on the Player root and moving combat/locomotion VFX components (plus
    /// ScreenImpactDirector) cleanly onto the child <c>Player/CombatVfxRig</c> GameObject
    /// while preserving every serialized Inspector field and keeping <see cref="StylizedSkinnedSmear"/>
    /// on the Player root (so its SkinnedMeshRenderer binding stays intact).
    /// </summary>
    [InitializeOnLoad]
    public static class PlayerArchitectureSetupTool
    {
        public const string CombatVfxRigName = "CombatVfxRig";
        public const string MovementGymScenePath = "Assets/Scenes/MovementGym.unity";
        public const string IslandScenePath = "Assets/Scenes/Island.unity";
        private const string SetupMarkerPath = "Assets/Settings/.player-architecture-v2";
        private const string SessionKey = "PlayerArchitectureSetupTool.V2";

        private static readonly Type[] CombatVfxRigComponentTypes =
        {
            typeof(FootDustVfx),
            typeof(SprintWindTearVfx),
            typeof(PerfectDodgeVfxDirector),
            typeof(FootSkidMarkVfx),
            typeof(MeleeImpactVfxDriver),
            typeof(CharacterMangaMotionDeformController),
            typeof(ParryDeflectionFeedbackVfx),
            typeof(SwordSlashVfx),
            typeof(HitConfirmedSlashVfx),
            typeof(ImpactShockwaveRunner),
            typeof(ImpactShockwaveHitDriver),
            typeof(ScreenImpactDirector),
        };

        static PlayerArchitectureSetupTool()
        {
            if (SessionState.GetBool(SessionKey, false) && File.Exists(SetupMarkerPath))
            {
                return;
            }
            EditorApplication.delayCall += TryAutoMigrateOnce;
        }

        private static void TryAutoMigrateOnce()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            if (File.Exists(SetupMarkerPath))
            {
                SessionState.SetBool(SessionKey, true);
                return;
            }

            RunMigration(interactive: false);
            SessionState.SetBool(SessionKey, true);
        }

        [MenuItem("Tools/Ethereal Star/Architecture/Organize Player Stance, Input & CombatVfxRig")]
        public static void MenuOrganizePlayerArchitecture()
        {
            RunMigration(interactive: true);
        }

        public static GameObject GetOrCreateCombatVfxRig(GameObject playerRoot)
        {
            if (playerRoot == null) return null;
            Transform existing = playerRoot.transform.Find(CombatVfxRigName);
            if (existing != null) return existing.gameObject;

            GameObject rigGo = new GameObject(CombatVfxRigName);
            rigGo.transform.SetParent(playerRoot.transform, false);
            rigGo.transform.localPosition = Vector3.zero;
            rigGo.transform.localRotation = Quaternion.identity;
            rigGo.transform.localScale = Vector3.one;
            return rigGo;
        }

        public static void RunMigration(bool interactive)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            string prevScenePath = activeScene.IsValid() ? activeScene.path : null;

            if (activeScene.isDirty && !interactive)
            {
                Debug.LogWarning("[PlayerArchitectureSetupTool] Active scene has unsaved edits; run Tools -> Ethereal Star -> Architecture -> Organize Player Stance, Input & CombatVfxRig manually when ready.");
                return;
            }

            if (activeScene.isDirty && interactive && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            bool migratedAny = false;
            migratedAny |= MigrateScene(MovementGymScenePath, isMovementGym: true);
            migratedAny |= MigrateScene(IslandScenePath, isMovementGym: false);

            if (!string.IsNullOrEmpty(prevScenePath) &&
                SceneManager.GetActiveScene().path != prevScenePath &&
                File.Exists(prevScenePath))
            {
                EditorSceneManager.OpenScene(prevScenePath, OpenSceneMode.Single);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(SetupMarkerPath) ?? "Assets/Settings");
            File.WriteAllText(SetupMarkerPath, "player-architecture-v2\n");
            AssetDatabase.SaveAssets();

            if (migratedAny)
            {
                Debug.Log("[PlayerArchitectureSetupTool] Player stance/input/coordinator & CombatVfxRig migration complete.");
            }
        }

        private static bool MigrateScene(string scenePath, bool isMovementGym)
        {
            if (!File.Exists(scenePath)) return false;

            Scene active = SceneManager.GetActiveScene();
            Scene scene = (active.IsValid() && active.path == scenePath)
                ? active
                : EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);

            int migratedPlayers = 0;
            bool deactivatedDevGymPickup = false;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                CharacterLocomotionController[] locos = roots[i].GetComponentsInChildren<CharacterLocomotionController>(true);
                for (int j = 0; j < locos.Length; j++)
                {
                    OrganizePlayerHierarchy(locos[j].gameObject, isMovementGym);
                    migratedPlayers++;
                }

                if (isMovementGym)
                {
                    WorldWeaponPickup[] pickups = roots[i].GetComponentsInChildren<WorldWeaponPickup>(true);
                    for (int k = 0; k < pickups.Length; k++)
                    {
                        if (pickups[k] != null &&
                            pickups[k].gameObject.name == CombatDummySetupTool.PickupSceneObjectName &&
                            pickups[k].gameObject.activeSelf)
                        {
                            pickups[k].gameObject.SetActive(false);
                            EditorUtility.SetDirty(pickups[k].gameObject);
                            deactivatedDevGymPickup = true;
                        }
                    }
                }
            }

            if (migratedPlayers > 0 || deactivatedDevGymPickup)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log($"[PlayerArchitectureSetupTool] Organized {migratedPlayers} player actor(s) in {scenePath}.");
                return true;
            }
            return false;
        }

        /// <summary>
        /// Organizes a single player GameObject hierarchy deterministically (callable from both
        /// scene migration and EditMode tests). Leaves <see cref="StylizedSkinnedSmear"/> on the root,
        /// moves all VFX components (and <see cref="ScreenImpactDirector"/>) onto <c>CombatVfxRig</c>
        /// with preserved serialized fields, ensures core stance/input/coordinator components exist on
        /// the root, and re-links cross-references.
        /// </summary>
        public static GameObject OrganizePlayerHierarchy(GameObject playerRoot, bool isMovementGym)
        {
            if (playerRoot == null) return null;

            CharacterLocomotionController loco = playerRoot.GetComponent<CharacterLocomotionController>();
            CharacterRigController rig = playerRoot.GetComponentInChildren<CharacterRigController>(true);
            CharacterEquipmentController equipment = playerRoot.GetComponent<CharacterEquipmentController>();
            CharacterParryController parry = playerRoot.GetComponent<CharacterParryController>();
            CharacterWeaponCombatController weaponCombat = playerRoot.GetComponent<CharacterWeaponCombatController>();

            // 1. Core stance, input router, and combat coordinator on Player root
            CharacterCombatStanceController stance = playerRoot.GetComponent<CharacterCombatStanceController>()
                                                     ?? playerRoot.AddComponent<CharacterCombatStanceController>();
            PlayerInputRouter router = playerRoot.GetComponent<PlayerInputRouter>()
                                       ?? playerRoot.AddComponent<PlayerInputRouter>();
            CharacterCombatCoordinator coordinator = playerRoot.GetComponent<CharacterCombatCoordinator>()
                                                     ?? playerRoot.AddComponent<CharacterCombatCoordinator>();

            MovementGymPlayerDebugController debugCtrl = null;
            if (isMovementGym)
            {
                debugCtrl = playerRoot.GetComponent<MovementGymPlayerDebugController>()
                            ?? playerRoot.AddComponent<MovementGymPlayerDebugController>();
            }

            // 2. Child CombatVfxRig host (StylizedSkinnedSmear intentionally stays on playerRoot!)
            GameObject vfxRig = GetOrCreateCombatVfxRig(playerRoot);

            for (int i = 0; i < CombatVfxRigComponentTypes.Length; i++)
            {
                MoveComponentToChildIfPresentOnRoot(playerRoot, vfxRig, CombatVfxRigComponentTypes[i]);
            }

            // 3. Resolve moved VFX references on the child rig
            FootDustVfx footDust = vfxRig.GetComponent<FootDustVfx>();
            SprintWindTearVfx sprintWind = vfxRig.GetComponent<SprintWindTearVfx>();
            PerfectDodgeVfxDirector perfectDodge = vfxRig.GetComponent<PerfectDodgeVfxDirector>();
            FootSkidMarkVfx footSkid = vfxRig.GetComponent<FootSkidMarkVfx>();
            MeleeImpactVfxDriver meleeImpact = vfxRig.GetComponent<MeleeImpactVfxDriver>();
            CharacterMangaMotionDeformController mangaDeform = vfxRig.GetComponent<CharacterMangaMotionDeformController>();
            ParryDeflectionFeedbackVfx parryVfx = vfxRig.GetComponent<ParryDeflectionFeedbackVfx>();
            SwordSlashVfx swordSlash = vfxRig.GetComponent<SwordSlashVfx>();
            HitConfirmedSlashVfx hitSlash = vfxRig.GetComponent<HitConfirmedSlashVfx>();
            ImpactShockwaveRunner shockwaveRunner = vfxRig.GetComponent<ImpactShockwaveRunner>();
            ImpactShockwaveHitDriver shockwaveHit = vfxRig.GetComponent<ImpactShockwaveHitDriver>();
            ScreenImpactDirector screenImpact = vfxRig.GetComponent<ScreenImpactDirector>();

            // 4. Re-link serialized references cleanly
            if (equipment != null && isMovementGym)
            {
                WeaponDefinition defaultToggleWeapon = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(CombatDummySetupTool.RunedCleaverDefPath);
                equipment.ConfigureDevGymToggleMode(
                    defaultToggleWeapon,
                    allowWorldPickupInput: false,
                    allowDropInput: false,
                    showPickupPrompt: false);
                SerializedObject equipSo = new SerializedObject(equipment);
                if (defaultToggleWeapon != null)
                {
                    SetPropRef(equipSo, "defaultToggleWeapon", defaultToggleWeapon);
                }
                SetPropBool(equipSo, "enableWorldPickupInput", false);
                SetPropBool(equipSo, "enableDropInput", false);
                SetPropBool(equipSo, "showPickupHudPrompt", false);
                equipSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(equipment);
            }

            stance.Configure(equipment, parry, weaponCombat);
            router.Configure(stance, blockOverUI: true, useRmbParry: true, altParryKey: Key.C, unarmedRmbDodge: false, useWeaponToggle: true, toggleKey: Key.Tab);
            coordinator.Configure(stance, weaponCombat, parry, meleeImpact);

            SetObjectRef(stance, "equipment", equipment);
            SetObjectRef(stance, "parryController", parry);
            SetObjectRef(stance, "weaponCombat", weaponCombat);
            EditorUtility.SetDirty(stance);

            SerializedObject routerSo = new SerializedObject(router);
            SetPropRef(routerSo, "stanceController", stance);
            SetPropBool(routerSo, "enableWeaponToggle", true);
            SetPropInt(routerSo, "weaponToggleKey", (int)Key.Tab);
            routerSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(router);

            SetObjectRef(coordinator, "stanceController", stance);
            SetObjectRef(coordinator, "weaponCombat", weaponCombat);
            SetObjectRef(coordinator, "parryController", parry);
            SetObjectRef(coordinator, "meleeImpactVfx", meleeImpact);
            EditorUtility.SetDirty(coordinator);

            if (parry != null)
            {
                SetObjectRef(parry, "equipment", equipment);
                SetObjectRef(parry, "stanceController", stance);
                SetObjectRef(parry, "inputRouter", router);
                SetObjectRef(parry, "feedbackVfx", parryVfx);
                EditorUtility.SetDirty(parry);
            }

            if (weaponCombat != null)
            {
                SetObjectRef(weaponCombat, "equipment", equipment);
                SetObjectRef(weaponCombat, "stanceController", stance);
                SetObjectRef(weaponCombat, "parryController", parry);
                SetObjectRef(weaponCombat, "feedbackVfx", parryVfx);
                SetObjectRef(weaponCombat, "swordSlashVfx", swordSlash);
                SetObjectRef(weaponCombat, "hitSlashVfx", hitSlash);
                EditorUtility.SetDirty(weaponCombat);
            }

            if (loco != null)
            {
                SerializedObject locoSo = new SerializedObject(loco);
                SetPropRef(locoSo, "footDustVfx", footDust);
                SetPropRef(locoSo, "sprintWindTearVfx", sprintWind);
                SetPropRef(locoSo, "perfectDodgeVfx", perfectDodge);
                SetPropRef(locoSo, "footSkidMarkVfx", footSkid);
                SetPropRef(locoSo, "meleeImpactVfx", meleeImpact);
                SetPropRef(locoSo, "mangaMotionDeform", mangaDeform);
                SetPropInt(locoSo, "testBackflipKey", (int)Key.Y);
                SetPropBool(locoSo, "enableInlineDevTestKeys", false);
                SetPropInt(locoSo, "testAttackKey", (int)Key.U);
                SetPropInt(locoSo, "testPunchKey", (int)Key.J);
                SetPropBool(locoSo, "testLmbAnimeImpactPunch", true);
                locoSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(loco);
            }

            if (meleeImpact != null)
            {
                SerializedObject drvSo = new SerializedObject(meleeImpact);
                SetPropRef(drvSo, "locomotion", loco);
                SetPropRef(drvSo, "rigController", rig);
                if (screenImpact != null) SetPropRef(drvSo, "screenImpactDirector", screenImpact);
                drvSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(meleeImpact);
            }

            if (mangaDeform != null)
            {
                SerializedObject mdSo = new SerializedObject(mangaDeform);
                SetPropRef(mdSo, "locomotion", loco);
                SetPropRef(mdSo, "rigController", rig);
                mdSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(mangaDeform);
            }

            if (shockwaveHit != null)
            {
                SerializedObject swSo = new SerializedObject(shockwaveHit);
                SetPropRef(swSo, "locomotion", loco);
                SetPropRef(swSo, "shockwaveRunner", shockwaveRunner);
                swSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(shockwaveHit);
            }

            if (debugCtrl != null)
            {
                debugCtrl.Configure(loco);
                SetObjectRef(debugCtrl, "locomotion", loco);
                EditorUtility.SetDirty(debugCtrl);
            }

            EditorUtility.SetDirty(playerRoot);
            EditorUtility.SetDirty(vfxRig);
            return vfxRig;
        }

        private static void MoveComponentToChildIfPresentOnRoot(GameObject root, GameObject childRig, Type componentType)
        {
            Component rootComp = root.GetComponent(componentType);
            if (rootComp == null) return;

            Component childComp = childRig.GetComponent(componentType);
            if (childComp == null)
            {
                ComponentUtility.CopyComponent(rootComp);
                ComponentUtility.PasteComponentAsNew(childRig);
            }

            UnityEngine.Object.DestroyImmediate(rootComp);
        }

        private static void SetObjectRef(UnityEngine.Object target, string propertyName, UnityEngine.Object value)
        {
            if (target == null) return;
            SerializedObject so = new SerializedObject(target);
            SetPropRef(so, propertyName, value);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetPropRef(SerializedObject so, string propertyName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null) prop.objectReferenceValue = value;
        }

        private static void SetPropInt(SerializedObject so, string propertyName, int value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null) prop.intValue = value;
        }

        private static void SetPropBool(SerializedObject so, string propertyName, bool value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null) prop.boolValue = value;
        }
    }
}
